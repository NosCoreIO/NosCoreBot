using System;
using System.Globalization;
using System.Threading.Tasks;
using Discord.Commands;

namespace NosCoreBot.Precondition;

public class RequireSponsorGuildAttribute : PreconditionAttribute
{
    public override Task<PreconditionResult> CheckPermissionsAsync(ICommandContext context, CommandInfo command,
        IServiceProvider services)
    {
        var isSponsorGuild = context.Guild != null
            && context.Guild.Id.ToString(CultureInfo.InvariantCulture)
                == Environment.GetEnvironmentVariable("SPONSOR_GUILD_ID");
        return Task.FromResult(isSponsorGuild
            ? PreconditionResult.FromSuccess()
            : PreconditionResult.FromError("This command only works in the server set by SPONSOR_GUILD_ID."));
    }
}
