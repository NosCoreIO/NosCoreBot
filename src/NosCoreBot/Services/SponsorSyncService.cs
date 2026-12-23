using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Discord;
using Discord.WebSocket;
using Microsoft.Extensions.Logging;
using Timer = System.Timers.Timer;

namespace NosCoreBot.Services;

public class SponsorSyncService
{
    public static readonly (string Name, int MinimumCents, Color Color)[] Tiers =
    {
        ("Legendary Supporter", 5000, Color.Gold),
        ("Gold Supporter", 1000, Color.Orange),
        ("Supporter", 300, Color.Blue)
    };

    private const string TopSponsorRole = "Top Sponsor";

    private readonly DiscordSocketClient _discord;
    private readonly SponsorService _sponsors;
    private readonly ILogger<SponsorSyncService> _logger;
    private readonly SemaphoreSlim _runLock = new(1, 1);
    private readonly Timer _timer = new(TimeSpan.FromMinutes(15).TotalMilliseconds);

    public SponsorSyncService(DiscordSocketClient discord, SponsorService sponsors,
        ILogger<SponsorSyncService> logger)
    {
        _discord = discord;
        _sponsors = sponsors;
        _logger = logger;
        _timer.Elapsed += async (_, _) => await TickAsync();
    }

    public void Start()
    {
        _timer.Start();
    }

    private async Task TickAsync()
    {
        if (!SponsorService.IsConfigured)
        {
            return;
        }

        try
        {
            await RunAsync(ShouldPublish);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Sponsor sync failed");
        }
    }

    private static bool ShouldPublish(SponsorState state)
    {
        var reportHour = int.TryParse(Environment.GetEnvironmentVariable("SPONSOR_REPORT_HOUR"), out var hour)
            ? hour
            : 9;
        return DateTime.UtcNow.Hour == reportHour && state.LastReportUtc?.Date != DateTime.UtcNow.Date;
    }

    public async Task<SponsorState> RunAsync(Func<SponsorState, bool> shouldPublish)
    {
        await _runLock.WaitAsync();
        try
        {
            var fetched = await _sponsors.FetchAsync();
            var state = await _sponsors.MutateAsync(current =>
            {
                current.Snapshot = SponsorService.ApplyLifetimeFloor(current, fetched);
                current.RoleMembers.UnionWith(WantedRoles(current).Keys);
            });

            var guild = GetGuild()
                ?? throw new InvalidOperationException("SPONSOR_GUILD_ID is unset or the bot is not in that server");
            try
            {
                if (shouldPublish(state))
                {
                    await PublishAsync(guild, state);
                }
            }
            finally
            {
                await SyncRolesAsync(guild, state);
            }

            return state;
        }
        finally
        {
            _runLock.Release();
        }
    }

    // The day is claimed before posting, so a failed save can never post the same day twice.
    private async Task PublishAsync(SocketGuild guild, SponsorState state)
    {
        if (!ulong.TryParse(Environment.GetEnvironmentVariable("SPONSOR_CHANNEL_ID"), out var channelId)
            || guild.GetTextChannel(channelId) is not { } channel)
        {
            throw new InvalidOperationException("SPONSOR_CHANNEL_ID is unset or not a text channel in the server");
        }

        await _sponsors.MutateAsync(current => current.LastReportUtc = DateTime.UtcNow);
        try
        {
            await channel.SendMessageAsync(embed: BuildEmbed(state.Snapshot));
        }
        catch
        {
            await _sponsors.MutateAsync(current => current.LastReportUtc = state.LastReportUtc);
            throw;
        }

        _logger.LogInformation("Posted the sponsor leaderboard with {Count} entries", state.Snapshot.Count);
    }

    private SocketGuild GetGuild()
    {
        return ulong.TryParse(Environment.GetEnvironmentVariable("SPONSOR_GUILD_ID"), out var guildId)
            ? _discord.GetGuild(guildId)
            : null;
    }

    public static IEnumerable<string> LinkMessages(IReadOnlyDictionary<string, ulong> links)
    {
        var message = new StringBuilder();
        foreach (var line in links.Select(link => $"`{link.Key}` -> <@{link.Value}>\n"))
        {
            if (message.Length + line.Length > DiscordConfig.MaxMessageSize)
            {
                yield return message.ToString();
                message.Clear();
            }

            message.Append(line);
        }

        if (message.Length > 0)
        {
            yield return message.ToString();
        }
    }

    public static Embed BuildEmbed(IReadOnlyList<SponsorEntry> snapshot)
    {
        var builder = new EmbedBuilder()
            .WithTitle("Sponsor Leaderboard")
            .WithColor(Color.Gold)
            .WithFooter("Sponsors who chose to stay private are listed as Anonymous. "
                + "GitHub totals are estimated from tier and start date.")
            .WithCurrentTimestamp();

        if (snapshot.Count == 0)
        {
            builder.WithDescription("No sponsors yet. Be the first: https://github.com/sponsors/0Lucifer0");
            return builder.Build();
        }

        var lines = snapshot.Take(25).Select((entry, index) =>
        {
            var medal = index switch
            {
                0 => "🥇",
                1 => "🥈",
                2 => "🥉",
                _ => "✨"
            };
            var monthly = entry.MonthlyCents > 0 ? $" · {SponsorService.Money(entry.MonthlyCents)}/mo" : "";
            return $"{medal} **{SponsorService.DisplayName(entry)}** — {SponsorService.Money(entry.LifetimeCents)}"
                + $" total{monthly} · {entry.Platform}";
        });

        builder.WithDescription(string.Join('\n', lines));
        return builder.Build();
    }

    public static Dictionary<ulong, HashSet<string>> WantedRoles(SponsorState state)
    {
        var topSponsor = state.Snapshot.FirstOrDefault(entry => entry.IsActive);
        var wantedByMember = new Dictionary<ulong, HashSet<string>>();

        foreach (var entry in state.Snapshot)
        {
            if (!state.Links.TryGetValue(entry.Key, out var discordId))
            {
                continue;
            }

            var wanted = new HashSet<string>();
            var earned = Tiers.FirstOrDefault(tier => entry.MonthlyCents >= tier.MinimumCents).Name;
            if (earned != null)
            {
                wanted.Add(earned);
            }

            if (topSponsor != null && entry.Key == topSponsor.Key)
            {
                wanted.Add(TopSponsorRole);
            }

            if (wanted.Count == 0)
            {
                continue;
            }

            if (wantedByMember.TryGetValue(discordId, out var already))
            {
                already.UnionWith(wanted);
            }
            else
            {
                wantedByMember[discordId] = wanted;
            }
        }

        return wantedByMember;
    }

    private async Task SyncRolesAsync(SocketGuild guild, SponsorState state)
    {
        var roles = await EnsureRolesAsync(guild);
        var wantedByMember = WantedRoles(state);
        var cleared = new List<ulong>();
        var failures = new List<Exception>();

        foreach (var memberId in state.RoleMembers)
        {
            var isWanted = wantedByMember.TryGetValue(memberId, out var wanted);
            try
            {
                if (guild.GetUser(memberId) is not { } member)
                {
                    continue;
                }

                await ApplyRolesAsync(member, roles, wanted ?? new HashSet<string>());
                if (!isWanted)
                {
                    cleared.Add(memberId);
                }
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (cleared.Count > 0)
        {
            await _sponsors.MutateAsync(current => current.RoleMembers.ExceptWith(cleared));
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("The roles of some sponsors could not be updated", failures);
        }
    }

    private static async Task ApplyRolesAsync(SocketGuildUser member, Dictionary<string, IRole> roles,
        HashSet<string> wanted)
    {
        foreach (var (name, role) in roles)
        {
            var hasRole = member.Roles.Any(memberRole => memberRole.Id == role.Id);
            if (wanted.Contains(name) && !hasRole)
            {
                await member.AddRoleAsync(role);
            }
            else if (!wanted.Contains(name) && hasRole)
            {
                await member.RemoveRoleAsync(role);
            }
        }
    }

    private static async Task<Dictionary<string, IRole>> EnsureRolesAsync(SocketGuild guild)
    {
        var roles = new Dictionary<string, IRole>();
        foreach (var (name, _, color) in Tiers.Append((TopSponsorRole, 0, Color.Purple)))
        {
            var role = guild.Roles.FirstOrDefault(guildRole => guildRole.Name == name)
                ?? (IRole)await guild.CreateRoleAsync(name, color: color, isHoisted: true, isMentionable: false);
            roles[name] = role;
        }

        return roles;
    }
}
