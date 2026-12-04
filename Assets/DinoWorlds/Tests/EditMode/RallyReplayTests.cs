using System.Collections.Generic;
using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>M3 goal 4: Rally Call is a tick-stamped input in the sim; an input log replays the battle exactly.</summary>
    public class RallyReplayTests
    {
        static Battle Strong(int isle) { var e = T.P(isle, "strong"); return new Battle(IsleLayout.ById(isle), e.Plan, e.Roster); }

        /// <summary>Rally on the heart whenever ready, plus one call at a fixed tick; returns per-tick hashes.</summary>
        static List<ulong> PlayLive(Battle b, int extraAt, int ex, int ey)
        {
            var hashes = new List<ulong>();
            while (!b.Finished)
            {
                if (b.Tick == extraAt) b.Rally(ex, ey);
                else if (b.RallyReady && b.Tick > extraAt) b.Rally(b.Heart.CenterX, b.Heart.CenterY);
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
                var liveHashes = PlayLive(live, 80, 15000, 12000);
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
            PlayLive(live, 60, 9000, 9000);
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
            Assert.IsTrue(b.Rally(b.Heart.CenterX + 200, b.Heart.CenterY - 300));
            Assert.IsFalse(b.Rally(b.Heart.CenterX, b.Heart.CenterY), "one call at a time");
            b.Step();
            Assert.AreEqual(b.HeartId, b.RallyTarget);
            Assert.IsTrue(b.Rallying);
            foreach (var u in b.Units) if (u.Alive) Assert.AreEqual(b.HeartId, u.Target, "unit " + u.Id + " answers the call");
            b.RunToEnd();
            Assert.AreNotEqual(plain.StateHash(), b.StateHash());
        }

        [Test]
        public void RallyHasACooldownAndCannotBeCheatedByALog()
        {
            var b = Strong(0);
            Assert.IsFalse(b.Rally(5000, 5000), "not before the flock has landed");
            while (!b.RallyReady) b.Step();
            Assert.AreEqual(Rules.LandingDelayTicks + Rules.RallyFirstTicks, b.Tick);
            Assert.IsTrue(b.Rally(5000, 5000)); b.Step();
            int used = b.Tick;
            Assert.IsFalse(b.RallyReady);
            Assert.AreEqual(Rules.RallyCooldownTicks, b.RallyCooldownLeft);
            while (b.Tick < used + Rules.RallyTicks) { Assert.IsTrue(b.Rallying || !b.Structures[b.RallyTarget].Alive); b.Step(); }
            Assert.IsFalse(b.Rallying, "the call lasts " + Rules.RallyTicks + " ticks");
            // a forged log that rallies inside the cooldown is ignored on replay
            var e = T.P(0, "strong");
            var forged = new List<BattleInput>
            {
                new BattleInput { Tick = 20, Kind = InputKind.Rally, X = 5000, Y = 5000 },   // before landing + 5 s: ignored
                new BattleInput { Tick = 60, Kind = InputKind.Rally, X = 5000, Y = 5000 },   // first legal call
                new BattleInput { Tick = 61, Kind = InputKind.Rally, X = 9000, Y = 9000 },   // inside the cooldown: ignored
            };
            var r = new Battle(IsleLayout.ById(0), e.Plan, e.Roster, forged); r.RunToEnd();
            Assert.AreEqual(1, r.Inputs.Count);
            Assert.AreEqual(60, r.Inputs[0].Tick);
            Assert.IsFalse(r.Rally(1000, 1000), "a replay takes no live input");
            Assert.Throws<System.ArgumentException>(() => new Battle(IsleLayout.ById(0), e.Plan, e.Roster,
                new List<BattleInput> { new BattleInput { Tick = 50 }, new BattleInput { Tick = 40 } }));
        }

        [Test]
        public void AWellAimedRallyTurnsATimeoutIntoAWin()
        {
            var e = T.P(0, "short");
            var plain = new Battle(IsleLayout.ById(0), e.Plan, e.Roster); plain.RunToEnd();
            Assert.AreEqual(Outcome.LoseTimeUp, plain.Outcome);
            var b = new Battle(IsleLayout.ById(0), e.Plan, e.Roster);
            while (!b.Finished) { if (b.RallyReady) b.Rally(b.Heart.CenterX, b.Heart.CenterY); b.Step(); }
            Assert.AreEqual(Outcome.Win, b.Outcome, "rallying the heart breaks the stalemate");
            Assert.Less(b.Tick, plain.Tick);
        }

        [TestCase(0, "short", "63:R:19975,13970", "3e0c4d78a64378a5", Outcome.Win)]    // desktop click, WebGL smoke 2026-12-03
        [TestCase(0, "strong", "91:R:20001,14000", "efadf289a448125b", Outcome.Win)]  // phone tap, WebGL smoke 2026-12-03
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
