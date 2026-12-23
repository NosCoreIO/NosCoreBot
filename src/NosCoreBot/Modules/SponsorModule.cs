using System.Threading.Tasks;
using Discord;
using Discord.Commands;
using Discord.WebSocket;
using NosCoreBot.Precondition;
using NosCoreBot.Services;

namespace NosCoreBot.Modules;

public class SponsorModule : ModuleBase<SocketCommandContext>
{
    private readonly SponsorService _sponsors;
    private readonly SponsorSyncService _sync;

    public SponsorModule(SponsorService sponsors, SponsorSyncService sync)
    {
        _sponsors = sponsors;
        _sync = sync;
    }

    [Command("sponsors")]
    [Name("sponsors")]
    [Summary("show the sponsor leaderboard")]
    public async Task ShowSponsors()
    {
        var state = await _sponsors.LoadStateAsync();
        await ReplyAsync("", false, SponsorSyncService.BuildEmbed(state.Snapshot));
    }

    [Command("link-sponsor")]
    [Name("link-sponsor <user> <platform> <id>")]
    [Summary("link a discord member to a sponsor account so they get their role")]
    [RequireSponsorGuild]
    [RequireUserPermission(GuildPermission.ManageRoles)]
    public async Task LinkSponsor(SocketGuildUser user, string platform, string id)
    {
        var key = SponsorEntry.KeyOf(platform, id);
        await _sponsors.MutateAsync(state => state.Links[key] = user.Id);
        await ReplyAsync($"Linked {user.Mention} to `{key}`. Roles apply on the next sync.");
    }

    [Command("unlink-sponsor")]
    [Name("unlink-sponsor <platform> <id>")]
    [Summary("remove a sponsor account link")]
    [RequireSponsorGuild]
    [RequireUserPermission(GuildPermission.ManageRoles)]
    public async Task UnlinkSponsor(string platform, string id)
    {
        var key = SponsorEntry.KeyOf(platform, id);
        var removed = false;
        await _sponsors.MutateAsync(state => removed = state.Links.Remove(key));
        await ReplyAsync(removed ? $"Unlinked `{key}`." : $"No link for `{key}`.");
    }

    [Command("sponsor-sync")]
    [Name("sponsor-sync")]
    [Summary("refresh sponsors, post the leaderboard and apply roles now")]
    [RequireSponsorGuild]
    [RequireUserPermission(GuildPermission.ManageRoles)]
    public async Task SyncNow()
    {
        if (!SponsorService.IsConfigured)
        {
            await ReplyAsync("No funding platform is configured.");
            return;
        }

        var state = await _sync.RunAsync(_ => true);
        await ReplyAsync($"Synced {state.Snapshot.Count} sponsors.");
    }

    [Command("sponsor-links")]
    [Name("sponsor-links")]
    [Summary("send you the sponsor account links in private")]
    [RequireSponsorGuild]
    [RequireUserPermission(GuildPermission.ManageRoles)]
    public async Task ShowLinks()
    {
        var state = await _sponsors.LoadStateAsync();
        if (state.Links.Count == 0)
        {
            await ReplyAsync("No sponsor links yet.");
            return;
        }

        foreach (var message in SponsorSyncService.LinkMessages(state.Links))
        {
            await Context.User.SendMessageAsync(message);
        }

        await ReplyAsync("Sent you the sponsor links in private.");
    }
}
