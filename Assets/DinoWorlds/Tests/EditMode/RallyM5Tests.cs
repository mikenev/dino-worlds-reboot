using System.Collections.Generic;
using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>M5: the Rally Call is focus fire: dinos in range switch to the tapped tower or Heart, stay on it for the whole window and hit it harder.</summary>
    public class RallyM5Tests
    {
        static Battle Ready(int isle, string preset = "strong")
        {
            var e = T.P(isle, preset);
            var b = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster);
            while (!b.RallyReady) b.Step();
            return b;
        }

        static int IdOf(Battle b, StructureState st) { return System.Array.IndexOf(b.Structures, st); }

        /// <summary>A land tile centre (milli-tiles) with nothing worth focusing near it.</summary>
        static bool EmptyLand(Battle b, out int x, out int y)
        {
            for (int ty = 1; ty < b.Isle.Height - 1; ty++)
                for (int tx = 1; tx < b.Isle.Width - 1; tx++)
                {
                    if (b.Isle.At(tx, ty) == TileKind.Water) continue;
                    x = tx * 1000 + 500; y = ty * 1000 + 500;
                    if (b.FocusAt(x, y) < 0 && b.WhyNotRally(x, y) == RallyRefusal.None) return true;
                }
            x = y = 0; return false;
        }

        [Test]
        public void ATapOnATowerFocusesItAndLocksTheDinosInRangeForTheWholeWindow()
        {
            var b = Ready(0);
            var d = RallyReplayTests.FirstDefense(b); int id = IdOf(b, d);
            int tap = b.Tick;
            // a tap 1.2 tiles off the tower's centre still focuses it
            Assert.AreEqual(id, b.FocusAt(d.CenterX + 800, d.CenterY - 900));
            Assert.IsTrue(b.Rally(d.CenterX + 800, d.CenterY - 900));
            b.Step();
            Assert.AreEqual(tap + 1, b.Tick);
            Assert.AreEqual(id, b.RallyTarget);
            Assert.AreEqual(tap + 1 + Rules.RallyTicks, b.RallyUntil, "the window is " + Rules.RallyTicks + " ticks");
            int locked = 0, outside = 0;
            foreach (var u in b.Units)
            {
                if (!u.Alive) continue;
                if (u.Rallied) { locked++; Assert.AreEqual(id, u.Target); }
                else outside++;
            }
            Assert.Greater(locked, 0);
            // everyone who was rallied keeps the tower as their target until it falls or the window closes
            var rallied = new List<Unit>(); foreach (var u in b.Units) if (u.Alive && u.Rallied) rallied.Add(u);
            while (b.Tick < b.RallyUntil - 1 && b.Structures[id].Alive && !b.Finished)
            {
                b.Step();
                foreach (var u in rallied) if (u.Alive && b.Structures[id].Alive && b.Tick < b.RallyUntil) Assert.AreEqual(id, u.Target, "unit " + u.Id + " at tick " + b.Tick);
            }
            Assert.IsTrue(b.Rallying == (b.Structures[id].Alive && b.Tick < b.RallyUntil));
            while (b.Tick < tap + 1 + Rules.RallyTicks + 1 && !b.Finished) b.Step();
            Assert.IsFalse(b.RallyActive, "the window closes");
            foreach (var u in b.Units) Assert.IsFalse(u.Rallied, "nobody stays rallied after the window");
        }

        [Test]
        public void OnlyDinosInRangeOfTheFocusAnswerTheCall()
        {
            var b = Ready(2);
            // pick the defense farthest from the flock's centre so some dinos are out of range
            long cx = 0, cy = 0; int n = 0;
            foreach (var u in b.Units) if (u.Alive) { cx += u.X; cy += u.Y; n++; }
            cx /= n; cy /= n;
            StructureState far = null; long best = -1;
            foreach (var st in b.Structures)
            {
                if (!st.Alive || !Rules.IsDefense(st.Def.Kind)) continue;
                long d2 = (st.CenterX - cx) * (st.CenterX - cx) + (st.CenterY - cy) * (st.CenterY - cy);
                if (d2 > best) { best = d2; far = st; }
            }
            Assert.IsTrue(b.Rally(far.CenterX, far.CenterY)); b.Step();
            long r2 = (long)Rules.RallyRangeMilli * Rules.RallyRangeMilli;
            foreach (var u in b.Units)
            {
                if (!u.Alive) continue;
                long d2 = (u.X - far.CenterX) * (long)(u.X - far.CenterX) + (u.Y - far.CenterY) * (long)(u.Y - far.CenterY);
                Assert.AreEqual(d2 <= r2, u.Rallied, "unit " + u.Id);
            }
        }

        [Test]
        public void FocusFireHitsTheTargetHarderThanNoRally()
        {
            var plain = Ready(0); var rally = Ready(0);
            var d = RallyReplayTests.FirstDefense(rally); int id = IdOf(rally, d);
            Assert.IsTrue(rally.Rally(d.CenterX, d.CenterY));
            int until = rally.Tick + 1 + Rules.RallyTicks;
            while (rally.Tick < until && !rally.Finished) { rally.Step(); plain.Step(); }
            Assert.Less(rally.Structures[id].Hp, plain.Structures[id].Hp, "the focused tower is weaker after the window than without a rally");
            Assert.Greater(Rules.RallyFocusDamagePct, 0);
        }

        [Test]
        public void ATapWithNothingToFocusStillRalliesAroundThatPoint()
        {
            var b = Ready(1);
            int x, y;
            Assert.IsTrue(EmptyLand(b, out x, out y), "land with nothing to focus exists");
            Assert.AreEqual(RallyRefusal.None, b.WhyNotRally(x, y));
            Assert.IsTrue(b.Rally(x, y)); b.Step();
            Assert.AreEqual(1, b.Inputs.Count, "recorded");
            Assert.IsFalse(b.RallyReady, "the cooldown is spent");
            Assert.AreEqual(-1, b.RallyTarget, "no focus");
            Assert.IsFalse(b.Rallying);
            Assert.IsTrue(b.RallyActive, "but the window is open");
            var plain = Ready(1); plain.Step();
            // the fallback does not make dinos switch targets
            for (int i = 0; i < b.Units.Count; i++) if (b.Units[i].Alive && plain.Units[i].Alive) Assert.AreEqual(plain.Units[i].Target, b.Units[i].Target, "unit " + i + " keeps its own target");
            b.RunToEnd();
            Assert.AreNotEqual(Outcome.Running, b.Outcome);
        }

        [Test]
        public void TheGuardAndTheRefusalsStillApplyUnderFocusFire()
        {
            var b = Ready(1);
            Assert.AreEqual(RallyRefusal.HeartGuarded, b.WhyNotRally(b.Heart.CenterX, b.Heart.CenterY));
            Assert.AreEqual(RallyRefusal.HeartGuarded, b.WhyNotRally(b.Heart.CenterX + 1500, b.Heart.CenterY), "a tap near the guarded Heart is refused too");
            Assert.AreEqual(RallyRefusal.OffLand, b.WhyNotRally(0, 0));
            Assert.IsFalse(b.Rally(b.Heart.CenterX, b.Heart.CenterY));
            b.Step();
            Assert.IsTrue(b.RallyReady); Assert.AreEqual(0, b.Inputs.Count);
            foreach (var st in b.Structures) if (Rules.IsDefense(st.Def.Kind)) st.Hp = 0;
            Assert.IsFalse(b.HeartGuarded);
            Assert.IsTrue(b.Rally(b.Heart.CenterX, b.Heart.CenterY)); b.Step();
            Assert.AreEqual(b.HeartId, b.RallyTarget, "the open Heart takes focus fire");
        }

        [Test]
        public void FocusAndFallbackRalliesReplayToTheSameHashTickForTick()
        {
            for (int isle = 0; isle < IsleLayout.IsleCount; isle++)
            {
                var e = T.P(isle, "strong");
                var live = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster);
                var hashes = new List<ulong>(); bool fallbackDone = false;
                while (!live.Finished)
                {
                    if (live.RallyReady)
                    {
                        int x, y;
                        if (!fallbackDone && EmptyLand(live, out x, out y)) { live.Rally(x, y); fallbackDone = true; }
                        else if (!live.HeartGuarded) live.Rally(live.Heart.CenterX, live.Heart.CenterY);
                        else { var d = RallyReplayTests.FirstDefense(live); if (d != null) live.Rally(d.CenterX, d.CenterY); }
                    }
                    live.Step(); hashes.Add(live.StateHash());
                }
                Assert.GreaterOrEqual(live.Inputs.Count, 2, "isle " + isle);
                var replay = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster, InputLog.Parse(InputLog.Format(live.Inputs)));
                int i = 0;
                while (!replay.Finished) { replay.Step(); Assert.AreEqual(hashes[i], replay.StateHash(), "isle " + isle + " tick " + replay.Tick); i++; }
                Assert.AreEqual(hashes.Count, i);
                Assert.AreEqual(live.Outcome, replay.Outcome);
            }
        }

        [Test]
        public void TheLosingPresetsStillDoNotFlipToWins()
        {
            foreach (var e in Presets.All())
            {
                if (e.Expect == Outcome.Win) continue;
                var b = Balance.PlayHeartRally(IsleLayout.ById(e.Isle), e.Plan, e.Roster);
                Assert.AreNotEqual(Outcome.Win, b.Outcome, "isle " + e.Isle + " " + e.Name);
            }
        }
    }
}
