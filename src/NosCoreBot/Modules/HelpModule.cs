using Discord;
using Discord.Commands;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace NosCoreBot.Modules
{
    public class HelpModule : ModuleBase<SocketCommandContext>
    {
        private readonly CommandService _service;

        public HelpModule(CommandService service)
        {
            _service = service;
        }

        [Command("help")]
        [Name("help")]
        public async Task HelpAsync()
        {
            var lines = new List<string> { "These are the commands you can use" };
            foreach (var cmd in _service.Commands.Where(c => !string.IsNullOrWhiteSpace(c.Summary)))
            {
                var result = await cmd.CheckPreconditionsAsync(Context);
                if (result.IsSuccess)
                {
                    lines.Add($"`/{cmd.Name}` {cmd.Summary}");
                }
            }

            var builder = new EmbedBuilder()
            {
                Color = new Color(114, 137, 218),
                Description = string.Join('\n', lines)
            };

            await ReplyAsync("", false, builder.Build());
        }

        [Command("help")]
        [Name("help <name>")]
        public async Task HelpAsync(string command)
        {
            var result = _service.Search(Context, command);

            if (!result.IsSuccess)
            {
                await ReplyAsync($"Sorry, I couldn't find a command like **{command}**.", allowedMentions: AllowedMentions.None);
                return;
            }
            
            var builder = new EmbedBuilder()
            {
                Color = new Color(114, 137, 218),
                Description = $"Here are some commands like **{command}**"
            };

            foreach (var match in result.Commands)
            {
                var cmd = match.Command;

                builder.AddField(x =>
                {
                    x.Name = string.Join(", ", cmd.Aliases);
                    x.Value = $"Parameters: {string.Join(", ", cmd.Parameters.Select(p => p.Name))}\n" +
                        $"Summary: {cmd.Summary}";
                    x.IsInline = false;
                });
            }

            await ReplyAsync("", false, builder.Build());
        }
    }
}