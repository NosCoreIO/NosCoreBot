using System.Linq;
using System.Threading.Tasks;
using Discord.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NosCoreBot.Modules;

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
        public async Task ModerationCommandsAskForAPermission(string name)
        {
            var service = new CommandService();
            await service.AddModulesAsync(typeof(HelpModule).Assembly,
                new ServiceCollection().AddSingleton(service).BuildServiceProvider());

            var commands = service.Commands.Where(command => command.Aliases.Contains(name)).ToList();

            Assert.IsNotEmpty(commands);
            Assert.IsTrue(commands.All(command => command.Preconditions.Any(p => p is RequireUserPermissionAttribute)));
        }
    }
}
