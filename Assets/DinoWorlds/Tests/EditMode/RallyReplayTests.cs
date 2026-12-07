using System.Collections.Generic;
using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>M3 goal 4: Rally Call is a tick-stamped input in the sim; an input log replays the battle exactly.</summary>
    public class RallyReplayTests
    {
        static Battle Strong(int isle) { var e = T.P(isle, "strong"); return new Battle(IsleLayout.ById(isle), e.Plan, e.Roster); }

        static readonly int FirstReady = Rules.LandingDelayTicks + Rules.RallyFirstTicks;

        /// <summary>Centre of the first live defense (a valid rally point on land).</summary>
        public static StructureState FirstDefense(Battle b)
        {
            foreach (var st in b.Structures) if (st.Alive && Rules.IsDefense(st.Def.Kind)) return st;
            return null;
        }

        /// <summary>One call at a fixed tick, then whenever ready: the Heart once it opens, else the first live defense.</summary>
        static List<ulong> PlayLive(Battle b, int extraAt, int ex, int ey)
        {
            var hashes = new List<ulong>();
            while (!b.Finished)
            {
                if (b.Tick == extraAt) b.Rally(ex, ey);
                else if (b.RallyReady && b.Tick > extraAt)
                {
                    if (!b.HeartGuarded) b.Rally(b.Heart.CenterX, b.Heart.CenterY);
                    else { var d = FirstDefense(b); if (d != null) b.Rally(d.CenterX, d.CenterY); }
                }
                b.Step();
                hashes.Add(b.StateHash());
            }
            return hashes;
        }

        [Test]
        public void ReplayingTheInputLogReproducesTheBattleTickForTick()
        {
            for (int isle = 0; isle < IsleLayout.IsleCount; isle++)
            {
                var live = Strong(isle);
                var d0 = FirstDefense(live);
                var liveHashes = PlayLive(live, FirstReady + 3, d0.CenterX + 300, d0.CenterY - 200);
                Assert.Greater(live.Inputs.Count, 1, "isle " + isle + " recorded rallies");
                var e = T.P(isle, "strong");
                var replay = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster, live.Inputs);
                int i = 0;
                while (!replay.Finished) { replay.Step(); Assert.AreEqual(liveHashes[i], replay.StateHash(), "isle " + isle + " tick " + replay.Tick); i++; }
                Assert.AreEqual(liveHashes.Count, i);
                Assert.AreEqual(live.Outcome, replay.Outcome);
                Assert.AreEqual(InputLog.Format(live.Inputs), InputLog.Format(replay.Inputs), "the replay applies the same log");
            }
        }

        [Test]
        public void InputLogRoundTripsThroughTextAndReplaysToTheSameHash()
        {
            var live = Strong(0);
            var d0 = FirstDefense(live);
            PlayLive(live, FirstReady, d0.CenterX, d0.CenterY);
            string text = InputLog.Format(live.Inputs);
            StringAssert.Contains(":R:", text);
            var parsed = InputLog.Parse(text);
            Assert.AreEqual(text, InputLog.Format(parsed));
            var e = T.P(0, "strong");
            var replay = new Battle(IsleLayout.ById(0), e.Plan, e.Roster, parsed); replay.RunToEnd();
            Assert.AreEqual(live.StateHash(), replay.StateHash());
            Assert.AreEqual(0, InputLog.Parse("").Count);
            Assert.Throws<System.FormatException>(() => InputLog.Parse("12:X:1,2"));
        }

        [Test]
        public void ARallyChangesTheBattleAndPullsTheFlockToTheNearestStructure()
        {
            var plain = Strong(0); plain.RunToEnd();
            var b = Strong(0);
            while (!b.RallyReady) b.Step();
            var d = FirstDefense(b);
            int id = System.Array.IndexOf(b.Structures, d);
            Assert.IsTrue(b.Rally(d.CenterX + 200, d.CenterY - 300));
            Assert.IsFalse(b.Rally(d.CenterX, d.CenterY), "one call at a time");
            b.Step();
            Assert.AreEqual(id, b.RallyTarget);
            Assert.IsTrue(b.Rallying);
            int answered = 0;
            foreach (var u in b.Units) if (u.Alive && u.Rallied) { Assert.AreEqual(id, u.Target, "unit " + u.Id + " answers the call"); answered++; }
            Assert.Greater(answered, 0);
            b.RunToEnd();
            Assert.AreNotEqual(plain.StateHash(), b.StateHash());
        }

        [Test]
        public void RallyHasACooldownAndCannotBeCheatedByALog()
        {
            var b = Strong(0);
            var d = FirstDefense(b);
            int dx = d.CenterX, dy = d.CenterY;
            Assert.IsFalse(b.Rally(dx, dy), "not before the flock has landed");
            while (!b.RallyReady) b.Step();
            Assert.AreEqual(FirstReady, b.Tick);
            Assert.IsTrue(b.Rally(dx, dy)); b.Step();
            int used = b.Tick;
            Assert.IsFalse(b.RallyReady);
            Assert.AreEqual(Rules.RallyCooldownTicks, b.RallyCooldownLeft);
            while (b.Tick < used + Rules.RallyTicks) { Assert.IsTrue(b.Rallying || !b.Structures[b.RallyTarget].Alive); b.Step(); }
            Assert.IsFalse(b.Rallying, "the call lasts " + Rules.RallyTicks + " ticks");
            // a forged log that rallies inside the cooldown is ignored on replay
            var e = T.P(0, "strong");
            var forged = new List<BattleInput>
            {
                new BattleInput { Tick = 20, Kind = InputKind.Rally, X = dx, Y = dy },              // before the first call is ready: ignored
                new BattleInput { Tick = FirstReady, Kind = InputKind.Rally, X = dx, Y = dy },      // first legal call
                new BattleInput { Tick = FirstReady + 1, Kind = InputKind.Rally, X = dx, Y = dy },  // inside the cooldown: ignored
            };
            var r = new Battle(IsleLayout.ById(0), e.Plan, e.Roster, forged); r.RunToEnd();
            Assert.AreEqual(1, r.Inputs.Count);
            Assert.AreEqual(FirstReady, r.Inputs[0].Tick);
            Assert.IsFalse(r.Rally(1000, 1000), "a replay takes no live input");
            Assert.Throws<System.ArgumentException>(() => new Battle(IsleLayout.ById(0), e.Plan, e.Roster,
                new List<BattleInput> { new BattleInput { Tick = 50 }, new BattleInput { Tick = 40 } }));
        }

        [Test]
        public void AHeartRallyNoLongerTurnsTheShortPresetsTimeoutIntoAWin()
        {
            // M3's x1.4 / 5 s / 25 s rally on the Heart won this; M4 guards the Heart until half its defenses are down
            var e = T.P(0, "short");
            var plain = new Battle(IsleLayout.ById(0), e.Plan, e.Roster); plain.RunToEnd();
            Assert.AreEqual(Outcome.LoseTimeUp, plain.Outcome);
            var b = Balance.PlayHeartRally(IsleLayout.ById(0), e.Plan, e.Roster);
            Assert.AreNotEqual(Outcome.Win, b.Outcome, "a rally must not carry a plan that cannot reach the Heart");
        }

        [TestCase(0, "short", "63:R:19975,13970")]    // M3 desktop click on the Heart, WebGL smoke 2026-12-03
        [TestCase(0, "strong", "91:R:20001,14000")]   // M3 phone tap on the Heart
        public void M3HeartRallyLogsAreRefusedUnderTheM4Rules(int isle, string preset, string log)
        {
            // too early for the 10 s first call, and the Heart is guarded at that point: the replay applies nothing
            var e = Presets.Find(isle, preset).Value;
            var plain = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster); plain.RunToEnd();
            var b = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster, InputLog.Parse(log));
            b.RunToEnd();
            Assert.AreEqual(0, b.Inputs.Count);
            Assert.AreEqual(plain.Outcome, b.Outcome);
        }

        [TestCase(0, "short", "146:R:17477,17461", "636e84a7758863d7", Outcome.LoseTimeUp)]   // same click, an earlier run (browser tick differs)
        [TestCase(0, "strong", "122:R:15471,7494", "964c2786576a810c", Outcome.Win)]         // same fallback tap, an earlier run
        [TestCase(0, "short", "148:R:17477,17461", "cd955c3a194981ee", Outcome.LoseTimeUp)]   // M5 desktop click on a Peck Tower (focus fire), WebGL smoke 2026-12-06
        [TestCase(0, "strong", "115:R:15471,7494", "8b58b04a40a90bcc", Outcome.Win)]         // M5 click on empty land: the no-target fallback sprint, WebGL smoke 2026-12-06
        public void RalliesRecordedInTheBrowserReplayToTheBrowsersHash(int isle, string preset, string log, string hash, Outcome outcome)
        {
            var e = Presets.Find(isle, preset).Value;
            var b = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster, InputLog.Parse(log));
            b.RunToEnd();
            Assert.AreEqual(outcome, b.Outcome);
            Assert.AreEqual(hash, b.StateHash().ToString("x16"));
            Assert.AreEqual(log, InputLog.Format(b.Inputs));
        }
    }
}
