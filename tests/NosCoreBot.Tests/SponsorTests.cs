using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NosCoreBot.Services;

namespace NosCoreBot.Tests
{
    [TestClass]
    public class SponsorTests
    {
        private static SponsorEntry Entry(string id, bool isActive, int monthlyCents, int lifetimeCents,
            bool isPublic = true)
        {
            return new SponsorEntry("github", id, id, isPublic, isActive, monthlyCents, lifetimeCents);
        }

        private static SponsorFetch Fetched(SponsorEntry[] entries, params string[] unreadPlatforms)
        {
            return new SponsorFetch(entries.ToList(), unreadPlatforms.ToHashSet());
        }

        [TestMethod]
        public void APlatformThatCouldNotBeReadKeepsItsLastSponsors()
        {
            var state = new SponsorState { Snapshot = { Entry("alice", true, 1000, 3000) } };

            var entries = SponsorService.ApplyLifetimeFloor(state, Fetched(new SponsorEntry[0], "github"));

            Assert.AreEqual("github:alice", entries.Single().Key);
            Assert.IsTrue(entries.Single().IsActive);
        }

        [TestMethod]
        public void ASponsorWhoIsGoneFromAReadPlatformIsDropped()
        {
            var state = new SponsorState { Snapshot = { Entry("alice", true, 1000, 3000) } };

            Assert.IsEmpty(SponsorService.ApplyLifetimeFloor(state, Fetched(new SponsorEntry[0])));
        }

        [TestMethod]
        public void ALinkTypedWithOtherCapitalsStillMatches()
        {
            Assert.AreEqual(SponsorEntry.KeyOf("GitHub", "Alice"), Entry("alice", true, 0, 0).Key);
        }

        [TestMethod]
        public void ActiveSponsorTotalGrowsWithTheFetchedValue()
        {
            var state = new SponsorState { Lifetime = { ["github:alice"] = 3000 } };

            var entries = SponsorService.ApplyLifetimeFloor(state, Fetched(new[] { Entry("alice", true, 1000, 9000) }));

            Assert.AreEqual(9000, entries[0].LifetimeCents);
            Assert.AreEqual(9000, state.Lifetime["github:alice"]);
        }

        [TestMethod]
        public void ActiveSponsorTotalNeverShrinks()
        {
            var state = new SponsorState { Lifetime = { ["github:alice"] = 9000 } };

            var entries = SponsorService.ApplyLifetimeFloor(state, Fetched(new[] { Entry("alice", true, 1000, 3000) }));

            Assert.AreEqual(9000, entries[0].LifetimeCents);
        }

        [TestMethod]
        public void EndedSponsorshipKeepsTheTotalItStoppedAt()
        {
            var state = new SponsorState { Lifetime = { ["github:bob"] = 2000 } };

            var entries = SponsorService.ApplyLifetimeFloor(state, Fetched(new[] { Entry("bob", false, 0, 7000) }));

            Assert.AreEqual(2000, entries[0].LifetimeCents);
            Assert.AreEqual(2000, state.Lifetime["github:bob"]);
        }

        [TestMethod]
        public void UnknownEndedSponsorshipFallsBackToTheFetchedTotal()
        {
            var state = new SponsorState();

            var entries = SponsorService.ApplyLifetimeFloor(state, Fetched(new[] { Entry("carol", false, 0, 4200) }));

            Assert.AreEqual(4200, entries[0].LifetimeCents);
        }

        [TestMethod]
        public void EntriesAreRankedByTotal()
        {
            var state = new SponsorState();

            var entries = SponsorService.ApplyLifetimeFloor(state, Fetched(new[]
            {
                Entry("small", true, 300, 600),
                Entry("big", true, 5000, 50000),
                Entry("middle", true, 1000, 12000)
            }));

            CollectionAssert.AreEqual(new List<string> { "big", "middle", "small" },
                entries.ConvertAll(entry => entry.Id));
        }

        [TestMethod]
        public void PrivateSponsorsAreAnonymisedInTheLeaderboard()
        {
            var embed = SponsorSyncService.BuildEmbed(new[]
            {
                Entry("public-one", true, 1000, 12000),
                Entry("private-one", true, 5000, 50000, false)
            });

            StringAssert.Contains(embed.Description, "public-one");
            StringAssert.Contains(embed.Description, "Anonymous");
            Assert.IsFalse(embed.Description.Contains("private-one"));
        }

        [TestMethod]
        public void PatreonNamesStayAnonymousUnlessTheSettingShowsThem()
        {
            var embed = SponsorSyncService.BuildEmbed(new[]
            {
                new SponsorEntry("patreon", "1", "patron-one", true, true, 1000, 12000)
            });

            Assert.IsFalse(embed.Description.Contains("patron-one"));
        }

        [TestMethod]
        public void ALinkedSponsorEarnsTheTierOfTheMonthlyAmount()
        {
            var state = new SponsorState
            {
                Links = { ["github:big"] = 1, ["github:small"] = 2, ["github:ended"] = 3 },
                Snapshot =
                {
                    Entry("ended", false, 0, 90000),
                    Entry("big", true, 5000, 50000),
                    Entry("small", true, 300, 600),
                    Entry("unlinked", true, 300, 300)
                }
            };

            var wanted = SponsorSyncService.WantedRoles(state);

            CollectionAssert.AreEquivalent(new ulong[] { 1, 2 }, wanted.Keys.ToArray());
            CollectionAssert.AreEquivalent(new[] { "Legendary Supporter", "Top Sponsor" }, wanted[1].ToArray());
            CollectionAssert.AreEquivalent(new[] { "Supporter" }, wanted[2].ToArray());
        }

        [TestMethod]
        public void ALongLinkListIsSplitIntoMessagesDiscordAccepts()
        {
            var links = Enumerable.Range(0, 200)
                .ToDictionary(index => $"github:sponsor-with-a-long-name-{index}", index => (ulong)index);

            var messages = SponsorSyncService.LinkMessages(links).ToList();

            Assert.IsTrue(messages.All(message => message.Length <= 2000));
            Assert.AreEqual(200, messages.Sum(message => message.Count(character => character == '\n')));
        }

        [TestMethod]
        public void AnEmptyLeaderboardInvitesSponsors()
        {
            var embed = SponsorSyncService.BuildEmbed(new SponsorEntry[0]);

            StringAssert.Contains(embed.Description, "github.com/sponsors");
        }

        [TestMethod]
        public void AmountsAreRenderedAsWholeDollars()
        {
            Assert.AreEqual("$50", SponsorService.Money(5000));
            Assert.AreEqual("$3", SponsorService.Money(300));
        }
    }
}
