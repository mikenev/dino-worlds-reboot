using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>M3 goals 2 and 3: deploy hints and readable losses.</summary>
    public class InsightTests
    {
        [Test]
        public void EveryShoreGetsALandingRatingAndTheIslesOfferSafeAndRiskyOnes()
        {
            int good = 0, risky = 0;
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var isle = IsleLayout.ById(i);
                var all = Insight.AllSlots(isle);
                Assert.AreEqual(isle.ShoreSlots.Length, all.Length);
                foreach (var t in all)
                {
                    Assert.Greater(t.HeartTiles, 0);
                    if (t.Rating == Insight.Landing.Good) good++;
                    if (t.Rating == Insight.Landing.Risky) risky++;
                }
            }
            Assert.Greater(good, 0); Assert.Greater(risky, 0, "the hints have something to warn about");
        }

        [Test]
        public void LandingGradesMatchTheMeasuredSurvival()
        {
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var isle = IsleLayout.ById(i);
                string measured = Balance.Grades(Balance.LandingSurvival(i));
                Assert.AreEqual(measured, isle.Info.Landings, isle.Info.Name + ": re-run Balance.LandingSurvival and update IsleInfo.Landings");
                var all = Insight.AllSlots(isle);
                for (int s = 0; s < all.Length; s++)
                    Assert.AreEqual(measured[s] == 'G' ? Insight.Landing.Good : measured[s] == 'R' ? Insight.Landing.Risky : Insight.Landing.Fair, all[s].Rating);
            }
            StringAssert.Contains("R", IsleLayout.ById(0).Info.Landings, "M4: Driftwood flags its clearly-worst shore");
        }

        [Test]
        public void DefensesHaveThreatLines()
        {
            foreach (StructureKind k in System.Enum.GetValues(typeof(StructureKind))) Assert.IsNotEmpty(Insight.ThreatLine(k));
            StringAssert.Contains("4.5 tiles", Insight.ThreatLine(StructureKind.PeckTower));
            Assert.AreEqual("2 Peck Towers and a Fan Spitter", Insight.DescribeCover(2, 1, 0));
            Assert.AreEqual("a Peck Tower, 2 Fan Spitters and a Boulder Nest", Insight.DescribeCover(1, 2, 1));
        }

        [Test]
        public void ATimeoutSaysSoAndSuggestsARally()
        {
            var b = T.Run(T.P(0, "short"));
            var r = Insight.Explain(b);
            StringAssert.StartsWith("Ran out of time", r.Reason);
            StringAssert.Contains("%", r.Reason);
            StringAssert.Contains("Rally", r.Tip);
        }

        [Test]
        public void EveryLossHasAReasonAndATipAndAWinHasNone()
        {
            foreach (var e in Presets.All())
            {
                var b = T.Run(e);
                var r = Insight.Explain(b);
                if (b.Outcome == Outcome.Win) { Assert.IsNull(r.Reason, e.Name); continue; }
                Assert.IsNotEmpty(r.Reason, e.Isle + " " + e.Name);
                Assert.IsNotEmpty(r.Tip, e.Isle + " " + e.Name);
            }
        }

        [Test]
        public void ACraftLandedUnderSeveralDefensesIsNamed()
        {
            // find a risky slot on some isle and land a lone raptor craft there
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var isle = IsleLayout.ById(i);
                foreach (var t in Insight.AllSlots(isle))
                {
                    if (t.Rating != Insight.Landing.Risky) continue;
                    var b = new Battle(isle, Presets.Make(t.Slot, "VVV"), Roster.Starter()); b.RunToEnd();
                    if (b.Outcome != Outcome.LoseWipedOut) continue;
                    var r = Insight.Explain(b);
                    if (r.Craft != 0) continue;
                    StringAssert.StartsWith("Your craft at shore " + isle.ShoreNumber(t.Slot) + " landed into ", r.Reason);
                    StringAssert.Contains("green", r.Tip);
                    return;
                }
            }
            Assert.Fail("no risky landing produced a landing-blame report");
        }

        [Test]
        public void KillsAreAttributedToTheDefenseThatDealtTheLastBlow()
        {
            var b = T.Run(T.P(0, "rush"));
            int attributed = 0, dead = 0;
            foreach (var u in b.Units) if (!u.Alive && u.Spawned) { dead++; if (u.KilledBy >= 0) attributed++; }
            Assert.Greater(dead, 0);
            Assert.AreEqual(dead, attributed);
            int kills = 0; foreach (var s in b.Structures) kills += s.Kills;
            Assert.AreEqual(dead, kills);
        }
    }
}
