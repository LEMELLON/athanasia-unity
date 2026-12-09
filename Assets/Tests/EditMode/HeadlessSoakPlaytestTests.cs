using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using NUnit.Framework;

namespace Athanasia.Tests.EditMode
{
    using Board = Athanasia.Core.Models.Board;

    [TestFixture]
    public class HeadlessSoakPlaytestTests
    {
        [Test]
        public void HeadlessSoak_100SeededMatches_CompleteWithZeroStuckOrInvariantViolations()
        {
            MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
            Board board = BoardAdapter.BuildBoard(map);

            SoakSimulationReport report = HeadlessMatchSimulator.RunSoak(
                board,
                matchCount: 100,
                baseSeed: 1000,
                maxStepsPerMatch: 4000,
                minPlayers: 4,
                maxPlayers: 7);

            Assert.AreEqual(100, report.MatchesRun);
            Assert.AreEqual(0, report.StuckCount, "No matches should get stuck.");
            Assert.AreEqual(
                0,
                report.InvariantViolations.Count,
                "Invariant violations: " + string.Join("\n", report.InvariantViolations));
            Assert.AreEqual(100, report.CompletedMatches, "All 100 seeded matches must reach GAME_OVER.");
            Assert.IsTrue(report.AllPassed);
        }
    }
}
