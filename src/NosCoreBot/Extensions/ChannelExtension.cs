using System.Collections.Generic;
using System.Threading.Tasks;
using Discord;

namespace NosCoreBot.Extensions
{
    //https://github.com/Yucked/Krypts/blob/master/DiscordExtensions.cs
    public static class ChannelExtension
    {
        public static async Task<ITextChannel> CloneChannelAsync(this ITextChannel channel)
        {
            var guild = channel.Guild;
            var newChannel = await guild.CreateTextChannelAsync(channel.Name,
                x =>
                {
                    x.Topic = channel.Topic;
                    x.IsNsfw = channel.IsNsfw;
                    x.Position = channel.Position;
                    x.CategoryId = channel.CategoryId;
                    x.SlowModeInterval = channel.SlowModeInterval;
                    x.PermissionOverwrites = new Optional<IEnumerable<Overwrite>>(channel.PermissionOverwrites);
                });

            var hooks = await channel.GetWebhooksAsync();
            foreach (var hook in hooks)
            {
                await hook.ModifyAsync(param => param.ChannelId = newChannel.Id);
            }

            await channel.DeleteAsync();
            return newChannel;
        }
    }
}
