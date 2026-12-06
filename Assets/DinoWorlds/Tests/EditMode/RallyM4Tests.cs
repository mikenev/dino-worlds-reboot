using System.Collections.Generic;
using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>M4: the Rally Call ignores taps that aren't on land, guards the Heart, and no longer halves raids.</summary>
    public class RallyM4Tests
    {
        static Battle ReadyStrong(int isle)
        {
            var e = T.P(isle, "strong");
            var b = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster);
            while (!b.RallyReady) b.Step();
            return b;
        }

        static void AssertRefusedAndUnspent(Battle b, int x, int y, RallyRefusal why, string what)
        {
            Assert.AreEqual(why, b.WhyNotRally(x, y), what);
            Assert.IsFalse(b.Rally(x, y), what);
            int tick = b.Tick;
            b.Step();
            Assert.AreEqual(0, b.Inputs.Count, what + ": nothing recorded");
            Assert.IsTrue(b.RallyReady, what + ": the cooldown is not spent");
            Assert.AreEqual(tick + 1, b.Tick);
        }

        [Test]
        public void SeaTapsAndTapsOffTheIsleAreIgnoredAndKeepTheCooldown()
        {
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var b = ReadyStrong(i);
                var isle = b.Isle;
                // a sea tile inside the map, next to a beach (where a mis-tap lands)
                int sx = -1, sy = -1;
                foreach (var slot in isle.ShoreSlots)
                {
                    for (int dy = -1; dy <= 1 && sx < 0; dy++) for (int dx = -1; dx <= 1 && sx < 0; dx++)
                    {
                        int x = slot.X + dx, y = slot.Y + dy;
                        if (isle.InBounds(x, y) && isle.At(x, y) == TileKind.Water) { sx = x; sy = y; }
                    }
                    if (sx >= 0) break;
                }
                Assert.GreaterOrEqual(sx, 0, isle.Name + " has sea beside a shore");
                AssertRefusedAndUnspent(b, sx * 1000 + 500, sy * 1000 + 500, RallyRefusal.OffLand, isle.Name + " sea tap");
                AssertRefusedAndUnspent(b, -400, 3000, RallyRefusal.OffLand, isle.Name + " west of the map");
                AssertRefusedAndUnspent(b, isle.Width * 1000 + 10, 3000, RallyRefusal.OffLand, isle.Name + " east of the map");
                AssertRefusedAndUnspent(b, 3000, isle.Height * 1000, RallyRefusal.OffLand, isle.Name + " north of the map");
                // a land tap (on a defense) still works and then spends the cooldown
                var d = RallyReplayTests.FirstDefense(b);
                Assert.AreEqual(RallyRefusal.None, b.WhyNotRally(d.CenterX, d.CenterY));
                Assert.IsTrue(b.Rally(d.CenterX, d.CenterY));
                b.Step();
                Assert.AreEqual(1, b.Inputs.Count);
                Assert.IsFalse(b.RallyReady);
                Assert.AreEqual(RallyRefusal.NotReady, b.WhyNotRally(d.CenterX, d.CenterY));
            }
        }

        [Test]
        public void AForgedSeaTapInALogIsIgnoredOnReplay()
        {
            var e = T.P(0, "strong");
            var isle = IsleLayout.ById(0);
            int ready = Rules.LandingDelayTicks + Rules.RallyFirstTicks;
            var log = new List<BattleInput> { new BattleInput { Tick = ready, Kind = InputKind.Rally, X = 500, Y = 500 } };   // (0,0) is sea
            Assert.AreEqual(TileKind.Water, isle.At(0, 0));
            var r = new Battle(isle, e.Plan, e.Roster, log); r.RunToEnd();
            var plain = new Battle(isle, e.Plan, e.Roster); plain.RunToEnd();
            Assert.AreEqual(0, r.Inputs.Count);
            Assert.AreEqual(plain.StateHash() == r.StateHash(), true, "an ignored input changes nothing");
        }

        [Test]
        public void TheHeartOpensToARallyOnceHalfItsDefensesAreDown()
        {
            var b = ReadyStrong(1);
            int all = b.Isle.DefenseCount;
            Assert.AreEqual((all + 1) / 2, b.DefensesBeforeHeartRally);
            AssertRefusedAndUnspent(b, b.Heart.CenterX, b.Heart.CenterY, RallyRefusal.HeartGuarded, "guarded Heart");
            int downed = 0;
            foreach (var st in b.Structures)
            {
                if (!b.HeartGuarded) break;
                if (st.Alive && Rules.IsDefense(st.Def.Kind)) { st.Hp = 0; downed++; }
            }
            Assert.AreEqual((all + 1) / 2, downed);
            Assert.AreEqual(0, b.DefensesBeforeHeartRally);
            Assert.IsTrue(b.Rally(b.Heart.CenterX, b.Heart.CenterY), "open once half the defenses are down");
            b.Step();
            Assert.AreEqual(b.HeartId, b.RallyTarget);
        }

        [Test]
        public void AHeartRallyNeitherHalvesRaidsNorCarriesWeakPlans()
        {
            // QA M3: a Heart rally raised win rates by 22-38 points, halved win times and won the short / weak presets.
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var c = Balance.HeartRally(i);
                string name = IsleLayout.InfoOf(i).Name;
                int pct0 = 100 * c.Wins / c.Plans, pct1 = 100 * c.RallyWins / c.Plans;
                Assert.LessOrEqual(pct1, pct0 + 10, name + ": Heart rally win rate " + pct1 + "% vs " + pct0 + "% without");
                Assert.GreaterOrEqual(c.MedianRallyWinTicks * 100, c.MedianWinTicks * 75, name + ": median win " + c.MedianRallyWinTicks + " vs " + c.MedianWinTicks + " ticks");
                foreach (var e in Presets.All())
                {
                    if (e.Isle != i || e.Expect == Outcome.Win) continue;
                    var b = Balance.PlayHeartRally(IsleLayout.ById(i), e.Plan, e.Roster);
                    Assert.AreNotEqual(Outcome.Win, b.Outcome, name + " " + e.Name + " must not win because of a rally");
                }
                // a single craft of 4 raptors: a rally adds no win the craft could not get anyway
                var isle = IsleLayout.ById(i); var ro = Balance.ReferenceRoster(i);
                for (int s = 0; s < isle.ShoreSlots.Length; s++)
                {
                    var d = new Deployment();
                    if (!d.TryPlaceCraft(isle, s)) continue;
                    for (int t = 0; t < 4; t++) d.TryAddDino(0, DinoKind.Velociraptor, ro);
                    var plain = new Battle(isle, d, ro); plain.RunToEnd();
                    var h = Balance.PlayHeartRally(isle, d, ro);
                    if (h.IsWin) Assert.IsTrue(plain.IsWin, name + " shore slot " + s + ": 4 raptors win only with a rally");
                }
            }
        }
    }
}
