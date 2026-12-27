using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Discord;
using Discord.Commands;
using System.Threading.Tasks;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Discord.WebSocket;
using Newtonsoft.Json;

namespace NosCoreBot.Modules
{
    public enum PointType
    {
        DonationPoint,
        TranslationPoint,
        ContributionPoint,
        PacketPoint
    }

    public class User
    {
        public string Username { get; set; }

        public Dictionary<PointType, int> Points { get; set; }

        public int Get(PointType type) => Points.GetValueOrDefault(type);

        public int Score => Get(PointType.ContributionPoint) * 10 + Get(PointType.DonationPoint) * 5
            + Get(PointType.PacketPoint) * 5 + Get(PointType.TranslationPoint);
    }

    public class PointModule : ModuleBase<SocketCommandContext>
    {
        private async Task<List<User>> DownloadUsers()
        {
            var request = new GetObjectRequest
            {
                BucketName = Environment.GetEnvironmentVariable("S3_BUCKET"),
                Key = "contribution.json",
            };
            using var client = new AmazonS3Client(new BasicAWSCredentials(
                Environment.GetEnvironmentVariable("S3_ACCESS_KEY"),
                Environment.GetEnvironmentVariable("S3_SECRET_KEY")), RegionEndpoint.USWest2);
            using GetObjectResponse response = await client.GetObjectAsync(request);
            await using Stream responseStream = response.ResponseStream;
            using StreamReader reader = new StreamReader(responseStream);
            return JsonConvert.DeserializeObject<List<User>>(reader.ReadToEnd());
        }

        private async Task UploadUsers(List<User> users)
        {
            using var client = new AmazonS3Client(new BasicAWSCredentials(
                Environment.GetEnvironmentVariable("S3_ACCESS_KEY"),
                Environment.GetEnvironmentVariable("S3_SECRET_KEY")), RegionEndpoint.USWest2);
            var emptyfile = JsonConvert.SerializeObject(users);
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(emptyfile));
            var putRequest = new PutObjectRequest
            {
                BucketName = Environment.GetEnvironmentVariable("S3_BUCKET"),
                Key = "contribution.json",
                ContentType = "text/json",
                InputStream = stream
            };

            await client.PutObjectAsync(putRequest);
        }


        [Command("add-points")]
        [Name("add-points <user> <type> <amount>")]
        [Summary("add points to a user")]
        [RequireUserPermission(GuildPermission.ManageMessages)]
        [RequireBotPermission(GuildPermission.ManageMessages)]
        public async Task AddPoints(SocketGuildUser user, PointType type, int amount)
        {
            var points = await InitializeUser(user);
            var userinfo = points.FirstOrDefault(s => s.Username == user.Username);
            userinfo.Points[type] = userinfo.Get(type) + amount;
            await UploadUsers(points);
            await ShowLeaderboard(user);
        }

        public async Task<List<User>> InitializeUser(SocketGuildUser user)
        {
            var users = await DownloadUsers();
            var userinfo = users.FirstOrDefault(s => s.Username == user.Username);
            if (userinfo == null)
            {
                userinfo = new User
                {
                    Username = user.Username,
                    Points = new Dictionary<PointType, int>
                    {
                        {PointType.DonationPoint, 0 },
                        {PointType.TranslationPoint, 0 },
                        {PointType.ContributionPoint, 0 },
                        {PointType.PacketPoint, 0 }
                    }
                };
                users.Add(userinfo);
            }

            return users;
        }

        [Command("info-points")]
        [Name("info-points")]
        [Summary("show points")]
        [RequireBotPermission(GuildPermission.Administrator)]
        public async Task ShowPoints()
        {
            await ShowLeaderboard((SocketGuildUser)Context.User);
        }

        [Command("leaderboard")]
        [Name("leaderboard <user?>")]
        [Summary("show leaderboard")]
        [RequireUserPermission(GuildPermission.Administrator)]
        [RequireBotPermission(GuildPermission.Administrator)]
        public async Task ShowLeaderboard(SocketGuildUser user = null)
        {
            var users = (user == null ? await DownloadUsers() : await InitializeUser(user)).OrderByDescending(s => s.Score).ToList();
            var ranked = users.Select((s, index) => (Rank: index + 1, User: s));
            var shown = user == null ? ranked.Take(Leaderboard.Size) : ranked.Where(s => s.User.Username == user.Username);
            await ReplyAsync("", false, Leaderboard.Build(shown.ToList()));
        }
    }
}
