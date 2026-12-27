using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NosCoreBot.Modules;

namespace NosCoreBot.Tests
{
    [TestClass]
    public class LeaderboardTests
    {
        [TestMethod]
        public void EachMemberHasALineOfTheirOwn()
        {
            var embed = Leaderboard.Build(Users(Leaderboard.Size));

            var lines = embed.Fields.SelectMany(field => field.Value.Split('\n')).ToList();
            Assert.HasCount(Leaderboard.Size, lines);
            for (var i = 0; i < lines.Count; i++)
            {
                Assert.Contains($"**member{i + 1}**", lines[i]);
            }
        }

        [TestMethod]
        public void AnEmptyLeaderboardSaysSo()
        {
            var embed = Leaderboard.Build([]);

            Assert.IsEmpty(embed.Fields);
            Assert.IsFalse(string.IsNullOrEmpty(embed.Description));
        }

        private static List<(int Rank, User User)> Users(int count) => Enumerable.Range(1, count)
            .Select(rank => (rank, new User
            {
                Username = $"member{rank}",
                Points = new Dictionary<PointType, int> { [PointType.ContributionPoint] = 100 - rank }
            }))
            .ToList();
    }
}
