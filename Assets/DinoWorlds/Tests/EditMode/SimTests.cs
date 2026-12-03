using System.Collections.Generic;
using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    public class LayoutTests
    {
        [Test]
        public void IsleLayoutIsFixedAndHandDesigned()
        {
            var a = IsleLayout.SunscaleCove();
            var b = IsleLayout.SunscaleCove();
            Assert.AreEqual(a.LayoutHash(), b.LayoutHash());
            int hearts = 0, towers = 0, hedges = 0;
            foreach (var s in a.Structures)
            {
                if (s.Kind == StructureKind.RoostHeart) hearts++;
                else if (s.Kind == StructureKind.PeckTower) towers++;
                else hedges++;
            }
            Assert.AreEqual(1, hearts);
            Assert.AreEqual(6, towers);
            Assert.Greater(hedges, 10);
            Assert.AreEqual(10, a.ShoreSlots.Length);
            foreach (var slot in a.ShoreSlots)
            {
                bool touchesWater = false;
                int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
                for (int k = 0; k < 4; k++)
                    if (a.InBounds(slot.X + dx[k], slot.Y + dy[k]) && a.At(slot.X + dx[k], slot.Y + dy[k]) == TileKind.Water) touchesWater = true;
                Assert.IsTrue(touchesWater, "shore slot " + slot + " must touch water");
            }
        }

        [Test]
        public void SceneryVariesButIsCosmeticOnly()
        {
            var isle = IsleLayout.SunscaleCove();
            ulong layout = isle.LayoutHash();
            var p1 = Scenery.Generate(isle, 1);
            var p2 = Scenery.Generate(isle, 987654321);
            Assert.Greater(p1.Count, 5);
            CollectionAssert.AreNotEqual(Describe(p1), Describe(p2), "scenery seeds should look different");
            foreach (var list in new[] { p1, p2 })
                foreach (var p in list)
                {
                    var t = isle.At(p.X, p.Y);
                    Assert.IsTrue(t == TileKind.Grass || t == TileKind.Sand, "prop on blocked tile");
                    Assert.AreEqual(-1, isle.SlotIndexAt(p.X, p.Y), "prop on a shore slot");
                    foreach (var s in isle.Structures)
                        Assert.IsFalse(p.X >= s.X && p.X < s.X + s.Size && p.Y >= s.Y && p.Y < s.Y + s.Size, "prop on a structure");
                }
            Assert.AreEqual(layout, isle.LayoutHash(), "scenery must not touch the layout");
            // The sim never reads scenery, so a raid on a 'different-looking' visit is identical.
            var r1 = new Battle(IsleLayout.SunscaleCove(), Presets.Strong()); r1.RunToEnd();
            Scenery.Generate(isle, 42);
            var r2 = new Battle(isle, Presets.Strong()); r2.RunToEnd();
            Assert.AreEqual(r1.StateHash(), r2.StateHash());
        }

        static List<string> Describe(List<Scenery.Prop> props)
        {
            var l = new List<string>();
            foreach (var p in props) l.Add(p.Kind + ":" + p.X + "," + p.Y + ":" + p.OffX + "," + p.OffY);
            return l;
        }
    }

    public class DeterminismTests
    {
        static IEnumerable<string> PresetNames() { return new[] { "strong", "weak", "rush", "short" }; }

        [TestCaseSource(nameof(PresetNames))]
        public void SameDeploymentGivesIdenticalBattleEveryTick(string preset)
        {
            var isle = IsleLayout.SunscaleCove();
            List<ulong> reference = null;
            for (int run = 0; run < 5; run++)
            {
                var b = new Battle(isle, Presets.ByName(preset));
                var trace = new List<ulong>();
                while (!b.Finished) { b.Step(); trace.Add(b.StateHash()); }
                if (reference == null) reference = trace;
                else
                {
                    Assert.AreEqual(reference.Count, trace.Count, "run " + run + " length differs");
                    for (int i = 0; i < trace.Count; i++)
                        Assert.AreEqual(reference[i], trace[i], "run " + run + " diverged at tick " + (i + 1));
                }
            }
        }

        [Test]
        public void FreshIsleInstancesGiveTheSameOutcome()
        {
            var a = new Battle(IsleLayout.SunscaleCove(), Presets.Strong()); a.RunToEnd();
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Strong()); b.RunToEnd();
            Assert.AreEqual(a.Outcome, b.Outcome);
            Assert.AreEqual(a.Tick, b.Tick);
            Assert.AreEqual(a.StateHash(), b.StateHash());
        }

        [Test]
        public void DifferentDeploymentsGiveDifferentBattles()
        {
            var isle = IsleLayout.SunscaleCove();
            var hashes = new HashSet<ulong>();
            foreach (var p in PresetNames()) { var b = new Battle(isle, Presets.ByName(p)); b.RunToEnd(); hashes.Add(b.StateHash()); }
            Assert.AreEqual(4, hashes.Count);
            // moving one craft one slot over changes the battle
            var m1 = new Battle(isle, Presets.Make(4, "AVV", 5, "AVV")); m1.RunToEnd();
            var m2 = new Battle(isle, Presets.Make(4, "AVV", 6, "AVV")); m2.RunToEnd();
            Assert.AreNotEqual(m1.StateHash(), m2.StateHash());
        }

        [Test]
        public void CraftOrderAndLoadOrderAreHonouredDeterministically()
        {
            var isle = IsleLayout.SunscaleCove();
            var a = new Battle(isle, Presets.Make(4, "AVV", 5, "VVA")); a.RunToEnd();
            var b = new Battle(isle, Presets.Make(4, "AVV", 5, "VVA")); b.RunToEnd();
            Assert.AreEqual(a.StateHash(), b.StateHash());
        }
    }

    public class OutcomeTests
    {
        [Test]
        public void StrongDeploymentWinsInTwoToFourMinutes()
        {
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Strong());
            b.RunToEnd();
            Assert.AreEqual(Outcome.Win, b.Outcome);
            Assert.AreEqual(0, b.Heart.Hp);
            Assert.That(b.Seconds, Is.InRange(120f, 240f), "raid length " + b.Seconds + "s");
            Assert.Less(b.DinosAlive, Rules.PopulationCap, "a winning raid should still cost some dinos");
        }

        [Test]
        public void WeakDeploymentIsWipedOutWithinTheRaidWindow()
        {
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Weak());
            b.RunToEnd();
            Assert.AreEqual(Outcome.LoseWipedOut, b.Outcome);
            Assert.Greater(b.Heart.Hp, 0);
            Assert.AreEqual(0, b.DinosAlive);
            Assert.That(b.Seconds, Is.InRange(120f, 240f), "raid length " + b.Seconds + "s");
        }

        [Test]
        public void RushIsWipedOutQuickly()
        {
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Rush());
            b.RunToEnd();
            Assert.AreEqual(Outcome.LoseWipedOut, b.Outcome);
        }

        [Test]
        public void RaidClockEndsAStalledRaidAtFourMinutes()
        {
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Short());
            b.RunToEnd();
            Assert.AreEqual(Outcome.LoseTimeUp, b.Outcome);
            Assert.AreEqual(Rules.MaxRaidTicks, b.Tick);
            Assert.Greater(b.DinosAlive, 0);
        }

        [Test]
        public void RoostHeartIsTheOnlyWinCondition()
        {
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Strong());
            while (!b.Finished)
            {
                b.Step();
                if (b.Heart.Alive) Assert.AreNotEqual(Outcome.Win, b.Outcome);
            }
            Assert.AreEqual(Outcome.Win, b.Outcome);
        }

        [Test]
        public void PeckTowersShootAndDinosStrikeBack()
        {
            var b = new Battle(IsleLayout.SunscaleCove(), Presets.Strong());
            int shots = 0, strikes = 0;
            while (!b.Finished)
            {
                b.Step();
                foreach (var e in b.Events) { if (e.Type == SimEventType.TowerShot) shots++; if (e.Type == SimEventType.DinoStrike) strikes++; }
            }
            Assert.Greater(shots, 50);
            Assert.Greater(strikes, 50);
        }
    }

    public class RaidFlowTests
    {
        [Test]
        public void DeployStartBattleResultRetry()
        {
            var s = new RaidSession(IsleLayout.SunscaleCove());
            Assert.AreEqual(RaidPhase.Deploy, s.Phase);
            Assert.IsFalse(s.Start(), "cannot start with nothing deployed");

            // build Presets.Strong() by hand through the same API the UI uses
            int[] slots = { 4, 5, 6, 3 };
            foreach (int slot in slots)
            {
                Assert.IsTrue(s.ClickShoreSlot(slot));
                Assert.IsTrue(s.AddDino(DinoKind.Ankylosaurus));
                Assert.IsTrue(s.AddDino(DinoKind.Velociraptor));
                Assert.IsTrue(s.AddDino(DinoKind.Velociraptor));
            }
            Assert.AreEqual(Presets.Strong().Describe(), s.Plan.Describe());
            Assert.IsTrue(s.Start());
            Assert.AreEqual(RaidPhase.Battle, s.Phase);

            // no mid-battle commands: every deployment edit is refused once the fight starts
            Assert.IsFalse(s.ClickShoreSlot(0));
            Assert.IsFalse(s.AddDino(DinoKind.Velociraptor));
            Assert.IsFalse(s.RemoveDino());
            Assert.IsFalse(s.RemoveDino(DinoKind.Ankylosaurus));
            Assert.IsFalse(s.SelectCraft(0));
            Assert.IsFalse(s.RemoveSelectedCraft());
            Assert.IsFalse(s.Start());

            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(RaidPhase.Result, s.Phase);
            Assert.AreEqual(Outcome.Win, s.Battle.Outcome);
            ulong first = s.Battle.StateHash();

            s.Retry();
            Assert.AreEqual(RaidPhase.Deploy, s.Phase);
            Assert.IsNull(s.Battle);
            Assert.AreEqual(Presets.Strong().Describe(), s.Plan.Describe(), "retry keeps the last plan for tweaking");

            Assert.IsTrue(s.Start());
            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(first, s.Battle.StateHash(), "replaying the same plan after retry is identical");
            Assert.AreEqual(2, s.Attempts);
        }

        [Test]
        public void LoseThenRetryWithABetterPlanWins()
        {
            var s = new RaidSession(IsleLayout.SunscaleCove());
            s.SetPlan(Presets.Weak());
            Assert.IsTrue(s.Start());
            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(Outcome.LoseWipedOut, s.Battle.Outcome);
            s.Retry();
            Assert.AreEqual(RaidPhase.Deploy, s.Phase);
            s.ClearPlan();
            Assert.AreEqual(0, s.Plan.Population);
            s.SetPlan(Presets.Strong());
            Assert.IsTrue(s.Start());
            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(Outcome.Win, s.Battle.Outcome);
        }

        [Test]
        public void DeploymentLimitsAreEnforced()
        {
            var isle = IsleLayout.SunscaleCove();
            var s = new RaidSession(isle);
            Assert.IsTrue(s.ClickShoreSlot(0));
            Assert.IsTrue(s.ClickShoreSlot(0), "clicking an existing craft selects it");
            Assert.AreEqual(1, s.Plan.Crafts.Count);
            for (int i = 0; i < Rules.CraftCapacity; i++) Assert.IsTrue(s.AddDino(DinoKind.Velociraptor));
            Assert.IsFalse(s.AddDino(DinoKind.Velociraptor), "craft capacity");
            Assert.IsTrue(s.ClickShoreSlot(1)); Assert.IsTrue(s.ClickShoreSlot(2)); Assert.IsTrue(s.ClickShoreSlot(3));
            Assert.IsFalse(s.ClickShoreSlot(4), "max craft");
            Assert.IsFalse(s.CanStart, "empty craft blocks start");
            for (int c = 1; c < 4; c++) { Assert.IsTrue(s.SelectCraft(c)); for (int i = 0; i < Rules.CraftCapacity; i++) Assert.IsTrue(s.AddDino(DinoKind.Ankylosaurus)); }
            Assert.AreEqual(Rules.PopulationCap, s.Plan.Population);
            Assert.IsTrue(s.CanStart);
            Assert.IsTrue(s.RemoveDino());
            Assert.IsTrue(s.RemoveSelectedCraft());
            Assert.AreEqual(3, s.Plan.Crafts.Count);
            Assert.IsTrue(s.SelectCraft(0));
            Assert.IsFalse(s.RemoveDino(DinoKind.Ankylosaurus), "craft 0 carries only raptors");
            Assert.IsTrue(s.RemoveDino(DinoKind.Velociraptor));
            Assert.AreEqual(2, s.Plan.Crafts[0].Load.Count);
            Assert.IsFalse(s.SelectCraft(7));
            Assert.IsFalse(s.ClickShoreSlot(-1));
            Assert.IsFalse(s.ClickShoreSlot(isle.ShoreSlots.Length));
        }
    }
}
