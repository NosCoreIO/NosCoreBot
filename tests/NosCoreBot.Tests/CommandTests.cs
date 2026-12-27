using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Discord.Commands;
using Discord.WebSocket;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NosCoreBot.Modules;
using NosCoreBot.Services;

namespace NosCoreBot.Tests
{
    [TestClass]
    public class CommandTests
    {
        [TestMethod]
        [DataRow("add-points")]
        [DataRow("leaderboard")]
        [DataRow("clear")]
        [DataRow("delete-message")]
        [DataRow("contributor")]
        [DataRow("role-add")]
        [DataRow("role-remove")]
        [DataRow("reset-i18n")]
        [DataRow("link-sponsor")]
        [DataRow("unlink-sponsor")]
        [DataRow("sponsor-links")]
        [DataRow("sponsor-sync")]
        public async Task ModerationCommandsAskForAPermission(string name)
        {
            var service = new CommandService();
            await using var services = new ServiceCollection()
                .AddLogging()
                .AddHttpClient()
                .AddSingleton(service)
                .AddSingleton<DiscordSocketClient>()
                .AddSingleton<SponsorService>()
                .AddSingleton<SponsorSyncService>()
                .AddSingleton<HttpClient>()
                .BuildServiceProvider();
            await service.AddModulesAsync(typeof(HelpModule).Assembly, services);

            var commands = service.Commands.Where(command => command.Aliases.Contains(name)).ToList();

            Assert.IsNotEmpty(commands);
            Assert.IsTrue(commands.All(command => command.Preconditions.Any(p => p is RequireUserPermissionAttribute)));
        }
    }
}
