using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Discord.WebSocket;
using ICSharpCode.SharpZipLib.BZip2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NosCore.ParserInputGenerator.Downloader;
using NosCore.ParserInputGenerator.Extractor;
using NosCore.ParserInputGenerator.Generator;
using ICSharpCode.SharpZipLib.Tar;

namespace NosCoreBot.Services
{
    public class TimeHandlingService
    {
        private readonly DiscordSocketClient _discord;
        private const ulong ParserFilesChannel = 719772084968095775;
        private readonly Timer _aTimer;
        private readonly IClientDownloader _client;
        private readonly IExtractor _extractor;
        private readonly ILogger<TimeHandlingService> _logger;
        private readonly SemaphoreSlim _running = new(1, 1);
        private ClientManifest _unsavedManifest;

        public TimeHandlingService(IServiceProvider services, IClientDownloader client, IExtractor extractor,
            ILogger<TimeHandlingService> logger)
        {
            _discord = services.GetRequiredService<DiscordSocketClient>();
            _client = client;
            _extractor = extractor;
            _logger = logger;
            _aTimer = new Timer(async _ => await UploadInputFilesAsync(), null, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        }

        // A failed run is logged and tried again an hour later, so it never stops the bot.
        public async Task UploadInputFilesAsync()
        {
            if (!await _running.WaitAsync(0))
            {
                return;
            }

            try
            {
                await PublishInputFilesAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Publishing the parser input files failed");
            }
            finally
            {
                _running.Release();
            }
        }

        public async Task PublishInputFilesAsync()
        {
            if (_discord.GetChannel(ParserFilesChannel) is not SocketTextChannel channel)
            {
                throw new InvalidOperationException($"The bot cannot see channel {ParserFilesChannel}.");
            }

            using var client = new AmazonS3Client(new BasicAWSCredentials(
                Environment.GetEnvironmentVariable("S3_ACCESS_KEY"),
                Environment.GetEnvironmentVariable("S3_SECRET_KEY")), RegionEndpoint.USWest2);

            // Posted by an earlier run that could not save it, so saving it now keeps it from being posted twice.
            if (_unsavedManifest != null)
            {
                await SaveManifestAsync(client, _unsavedManifest);
            }

            var manifest = await _client.DownloadManifest();
            manifest.Entries = manifest.Entries.Select(s =>
            {
                s.File = s.File.Replace('\\', Path.DirectorySeparatorChar);
                return s;
            }).ToArray();
            var fileslist = ParserInputBuilder.Archives.Select(o => $"NostaleData{Path.DirectorySeparatorChar}{o}").ToList();
            manifest.Entries = manifest.Entries.Where(s => fileslist.Contains(s.File)).ToArray();

            var request = new GetObjectRequest
            {
                BucketName = Environment.GetEnvironmentVariable("S3_BUCKET"),
                Key = "clientmanifest.json",
            };
            ClientManifest previousManifest;
            try
            {
                {
                    using var response = await client.GetObjectAsync(request);
                    await using var responseStream = response.ResponseStream;
                    using var reader = new StreamReader(responseStream);
                    previousManifest = JsonConvert.DeserializeObject<ClientManifest>(await reader.ReadToEndAsync());
                }
            }
            // S3 answers Forbidden for a missing object when the key may not list the bucket.
            catch (AmazonS3Exception e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            {
                previousManifest = new ClientManifest()
                {
                    Entries = new Entry[0]
                };
            }

            var previoussha1s = previousManifest.Entries.Select(s => s.Sha1).ToHashSet();
            if (!manifest.Entries.Select(s => s.Sha1).All(s => previoussha1s.Contains(s)))
            {
                var archiveName =
                    $".{Path.DirectorySeparatorChar}output{Path.DirectorySeparatorChar}parser-input-files.tar.bz2";

                await _client.DownloadClientAsync(manifest);
                await Task.WhenAll(fileslist.Select(file =>
                {
                    var rename = file.Contains("NScliData");
                    var dest = file.Contains("NStcData")
                        ? $".{Path.DirectorySeparatorChar}output{Path.DirectorySeparatorChar}parser{Path.DirectorySeparatorChar}map{Path.DirectorySeparatorChar}"
                        : $".{Path.DirectorySeparatorChar}output{Path.DirectorySeparatorChar}parser{Path.DirectorySeparatorChar}";
                    var fileInfo =
                        new FileInfo($".{Path.DirectorySeparatorChar}output{Path.DirectorySeparatorChar}{file}");
                    return _extractor.ExtractAsync(fileInfo, dest, rename);
                }));

                var directoryOfFilesToBeTarred =
                    $".{Path.DirectorySeparatorChar}output{Path.DirectorySeparatorChar}parser";
                var filesInDirectory = Directory.GetFiles(directoryOfFilesToBeTarred, "*.*", SearchOption.AllDirectories);

                if (File.Exists(archiveName))
                {
                    File.Delete(archiveName);
                }

                await Task.Delay(10000);
                {
                    await using var targetStream = new BZip2OutputStream(File.Create(archiveName));
                    using var tarArchive =
                        TarArchive.CreateOutputTarArchive(targetStream, TarBuffer.DefaultBlockFactor);
                    foreach (var file in filesInDirectory)
                    {
                        var entry = TarEntry.CreateEntryFromFile(file);
                        tarArchive.WriteEntry(entry, true);
                    }
                }

                var archive = new FileInfo(archiveName);
                if ((ulong)archive.Length > channel.Guild.MaxUploadLimit)
                {
                    await channel.SendMessageAsync($"<:altz:699420721088168036><:altz:699420721088168036><:altz:699420721088168036>Parser Too Heavy<:altz:699420721088168036><:altz:699420721088168036><:altz:699420721088168036>\n - Size : {archive.Length}");
                }
                else
                {
                    var alq = string.Concat(Enumerable.Repeat("<:altq:699420721130242159>", 20));
                    await channel.SendFileAsync(archiveName, $"{alq}\n<:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651>PARSER FILES GENERATED<:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651><:altp:699420720819732651>\n{alq}");
                }

                _unsavedManifest = manifest;
                await SaveManifestAsync(client, manifest);
            }
        }

        private async Task SaveManifestAsync(AmazonS3Client client, ClientManifest manifest)
        {
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest)));
            await client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = Environment.GetEnvironmentVariable("S3_BUCKET"),
                Key = "clientmanifest.json",
                ContentType = "text/json",
                InputStream = stream
            });
            _unsavedManifest = null;
        }
    }
}
