using System;
using System.Linq;
using Discord;
using Discord.Commands;
using System.Threading.Tasks;
using Discord.WebSocket;
using NosCoreBot.Extensions;

namespace NosCoreBot.Modules
{
    public class PublicModule : ModuleBase<SocketCommandContext>
    {
        // Discord refuses the whole request when one message is older than two weeks.
        private static readonly TimeSpan BulkDeleteLimit = TimeSpan.FromDays(14) - TimeSpan.FromMinutes(1);

        [Command("delete-message")]
        [Name("delete-message <amount>")]
        [Summary("Deletes a specified amount of messages")]
        [RequireUserPermission(GuildPermission.ManageMessages)]
        [RequireBotPermission(GuildPermission.ManageMessages)]
        public async Task Delete(int amount)
        {
            if (amount < 1)
            {
                await ReplyAsync("The amount must be at least 1.");
                return;
            }

            var messages = (await Context.Channel.GetMessagesAsync(amount + 1).FlattenAsync()).ToList();
            var deletable = messages.Where(m => DateTimeOffset.UtcNow - m.Timestamp < BulkDeleteLimit).ToList();
            await ((SocketTextChannel)Context.Channel).DeleteMessagesAsync(deletable);
            if (deletable.Count < messages.Count)
            {
                await ReplyAsync($"{messages.Count - deletable.Count} messages are too old to delete in bulk (two weeks is the limit) and can only be deleted by hand.");
            }
        }

        [Command("clear")]
        [Name("clear")]
        [Summary("clear all messages")]
        [RequireUserPermission(GuildPermission.Administrator)]
        [RequireBotPermission(GuildPermission.Administrator)]
        public async Task Clear()
        {
            if (Context.Channel is not ITextChannel channel || channel is IThreadChannel or IVoiceChannel)
            {
                await ReplyAsync("Only a text channel can be cleared.");
                return;
            }

            await channel.CloneChannelAsync();
        }
    }
}
