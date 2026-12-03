using System.Collections.Generic;
using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    static class T
    {
        public static IEnumerable<int> Isles() { for (int i = 0; i < IsleLayout.IsleCount; i++) yield return i; }

        public static IEnumerable<TestCaseData> PresetCases()
        {
            foreach (var e in Presets.All()) yield return new TestCaseData(e.Isle, e.Name).SetName("Isle" + e.Isle + "_" + e.Name);
        }

        public static Presets.Entry P(int isle, string name) { var e = Presets.Find(isle, name); Assert.IsTrue(e.HasValue, "preset " + isle + "/" + name); return e.Value; }

        public static Battle Run(Presets.Entry e) { var b = new Battle(IsleLayout.ById(e.Isle), e.Plan, e.Roster); b.RunToEnd(); return b; }
    }

    public class LayoutTests
    {
        [TestCaseSource(typeof(T), nameof(T.Isles))]
        public void EveryIsleIsFixedAndHandDesigned(int id)
        {
            var a = IsleLayout.ById(id);
            var b = IsleLayout.ById(id);
            Assert.AreEqual(a.LayoutHash(), b.LayoutHash());
            Assert.AreEqual(1, a.Count(StructureKind.RoostHeart));
            Assert.That(a.DefenseCount, Is.InRange(6, 14), "readable defense count");
            Assert.GreaterOrEqual(a.ShoreSlots.Length, 8);
            int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
            foreach (var slot in a.ShoreSlots)
            {
                bool touchesWater = false;
                for (int k = 0; k < 4; k++)
                    if (a.InBounds(slot.X + dx[k], slot.Y + dy[k]) && a.At(slot.X + dx[k], slot.Y + dy[k]) == TileKind.Water) touchesWater = true;
                Assert.IsTrue(touchesWater, "shore slot " + slot + " must touch water");
            }
            // every beach can reach the heart (hedges can be chewed through, rocks and water cannot)
            for (int s = 0; s < a.ShoreSlots.Length; s++)
            {
                var plan = Presets.Make(s, "V");
                var battle = new Battle(a, plan, Roster.All());
                for (int t = 0; t < 30; t++) battle.Step();
                Assert.GreaterOrEqual(battle.Units[0].Target, 0, "slot " + s + " found a path");
            }
            Assert.AreNotEqual(IsleLayout.ById((id + 1) % IsleLayout.IsleCount).LayoutHash(), a.LayoutHash(), "isles differ");
        }

        [Test]
        public void TheFourIslesUseTheWholeDefenseKit()
        {
            var kinds = new HashSet<StructureKind>();
            for (int i = 0; i < IsleLayout.IsleCount; i++) foreach (var s in IsleLayout.ById(i).Structures) kinds.Add(s.Kind);
            CollectionAssert.IsSupersetOf(kinds, new[] { StructureKind.RoostHeart, StructureKind.PeckTower, StructureKind.FanSpitter, StructureKind.BoulderNest, StructureKind.SpikeHedge });
            var caldera = IsleLayout.EmberCaldera();
            foreach (StructureKind k in System.Enum.GetValues(typeof(StructureKind))) Assert.Greater(caldera.Count(k), 0, "Caldera has " + k);
            Assert.AreEqual(0, IsleLayout.DriftwoodCove().Count(StructureKind.BoulderNest), "Shore 1 stays a starter isle");
        }

        [TestCaseSource(typeof(T), nameof(T.Isles))]
        public void SceneryVariesButIsCosmeticOnly(int id)
        {
            var isle = IsleLayout.ById(id);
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
            var e = T.P(id, "strong");
            var r1 = new Battle(IsleLayout.ById(id), e.Plan, e.Roster); r1.RunToEnd();
            Scenery.Generate(isle, 42);
            var r2 = new Battle(isle, e.Plan, e.Roster); r2.RunToEnd();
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
        [TestCaseSource(typeof(T), nameof(T.PresetCases))]
        public void SameDeploymentGivesIdenticalBattleEveryTick(int isle, string preset)
        {
            var e = T.P(isle, preset);
            List<ulong> reference = null;
            for (int run = 0; run < 3; run++)
            {
                var b = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster);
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

        [TestCaseSource(typeof(T), nameof(T.Isles))]
        public void DifferentDeploymentsGiveDifferentBattles(int isle)
        {
            var hashes = new HashSet<ulong>();
            int n = 0;
            foreach (var e in Presets.All()) if (e.Isle == isle) { hashes.Add(T.Run(e).StateHash()); n++; }
            Assert.AreEqual(n, hashes.Count);
            Assert.GreaterOrEqual(n, 3);
        }

        [Test]
        public void LevelsChangeTheBattleDeterministically()
        {
            var e = T.P(0, "strong");
            var l1 = new Battle(IsleLayout.DriftwoodCove(), e.Plan, Roster.ForHatchery(1, 1)); l1.RunToEnd();
            var l2a = new Battle(IsleLayout.DriftwoodCove(), e.Plan, Roster.ForHatchery(1, 2)); l2a.RunToEnd();
            var l2b = new Battle(IsleLayout.DriftwoodCove(), e.Plan, Roster.ForHatchery(1, 2)); l2b.RunToEnd();
            Assert.AreNotEqual(l1.StateHash(), l2a.StateHash());
            Assert.AreEqual(l2a.StateHash(), l2b.StateHash());
            Assert.Less(l2a.Tick, l1.Tick, "a levelled flock wins faster");
        }
    }

    public class OutcomeTests
    {
        [TestCaseSource(typeof(T), nameof(T.PresetCases))]
        public void PresetRaidsEndAsTunedAndInTheRaidWindow(int isle, string preset)
        {
            var e = T.P(isle, preset);
            var b = T.Run(e);
            Assert.AreEqual(e.Expect, b.Outcome, e.Plan.Describe());
            if (preset == "rush")
                Assert.Less(b.Seconds, 60f, "a tiny flock loses fast instead of dragging (QA M1 note 3)");
            else
                Assert.That(b.Seconds, Is.InRange(40f, 150f), "M3: shorter raids, " + b.Seconds + "s");
            if (b.Outcome == Outcome.Win) { Assert.AreEqual(0, b.Heart.Hp); Assert.Less(b.DinosAlive, b.Units.Count, "a win still costs dinos"); }
            else Assert.Greater(b.Heart.Hp, 0);
        }

        [Test]
        public void RaidClockEndsAtTwoThirty()
        {
            var b = T.Run(T.P(0, "short"));
            Assert.AreEqual(Outcome.LoseTimeUp, b.Outcome);
            Assert.AreEqual(Rules.MaxRaidTicks, b.Tick);
            Assert.AreEqual(150 * Rules.TickHz, Rules.MaxRaidTicks, "M3 faster feel: the 3:00 clock is now 2:30");
        }

        [Test]
        public void AFlockThatHitsNothingFor25SecondsHasStalled()
        {
            var isle = IsleLayout.Custom("Long Spit", new[]
            {
                "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
                "~s,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,RR~",
                "~~,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,RR~",
                "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            }, 5000);
            var b = new Battle(isle, Presets.Make(0, "A"), Roster.Starter());
            b.RunToEnd();
            Assert.AreEqual(Outcome.LoseStalled, b.Outcome);
            Assert.AreEqual(Rules.LandingDelayTicks + Rules.StallTicks, b.Tick);
            Assert.AreEqual(5000, b.Heart.Hp);
        }

        [Test]
        public void RoostHeartIsTheOnlyWinCondition()
        {
            var e = T.P(2, "strong");
            var b = new Battle(IsleLayout.ById(2), e.Plan, e.Roster);
            while (!b.Finished)
            {
                b.Step();
                if (b.Heart.Alive) Assert.AreNotEqual(Outcome.Win, b.Outcome);
            }
            Assert.AreEqual(Outcome.Win, b.Outcome);
        }

        /// <summary>M3 goal 1: most sensible full flocks win Driftwood (QA's M2 harness measured 12/177 = 6%).</summary>
        [Test]
        public void DriftwoodIsGentleOnQasHarness()
        {
            var r = Balance.QaNearFull(0);
            Assert.AreEqual(177, r.Plans, "same generator and filter as QA's M2 harness");
            Assert.GreaterOrEqual(r.Percent, 50, r.Wins + "/" + r.Plans);
            Assert.That(r.WinMedianTicks / Rules.TickHz, Is.InRange(60, 130), "wins are quicker than M2's ~2:40");
        }

        /// <summary>Difficulty ramps across the isles, and on no isle is the result a foregone conclusion.</summary>
        [Test]
        public void DifficultyRampsAcrossTheIsles()
        {
            int last = 101;
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var r = Balance.FullFlock(i, 200);
                Assert.Greater(r.Plans, 50, "isle " + i + " plans");
                Assert.Less(r.Percent, last, "isle " + i + " is harder than the one before (" + r.Wins + "/" + r.Plans + ")");
                Assert.That(r.Percent, Is.InRange(10, 85), "isle " + i + " is neither trivial nor hopeless");
                last = r.Percent;
            }
            // choices still matter: an all-tank flock cannot finish the Driftwood heart in time
            var tanks = new Battle(IsleLayout.DriftwoodCove(), Presets.Make(0, "AA", 1, "AA", 2, "AA"), Roster.Starter()); tanks.RunToEnd();
            Assert.AreNotEqual(Outcome.Win, tanks.Outcome);
        }
    }

    public class SpeciesAndDefenseTests
    {
        [Test]
        public void FourSpeciesWithDistinctRoles()
        {
            var v = Rules.Stats(DinoKind.Velociraptor); var a = Rules.Stats(DinoKind.Ankylosaurus);
            var d = Rules.Stats(DinoKind.Dilophosaurus); var t = Rules.Stats(DinoKind.Tyrannosaurus);
            Assert.Greater(v.Speed, d.Speed); Assert.Greater(d.Speed, a.Speed); Assert.Greater(a.Speed, t.Speed);
            Assert.Greater(t.Hp, a.Hp); Assert.Greater(a.Hp, d.Hp); Assert.Greater(d.Hp, v.Hp);
            Assert.Greater(d.Range, Rules.Defense(StructureKind.PeckTower).Range, "Dilophosaurus out-ranges a Peck Tower");
            Assert.AreEqual(0, v.Range); Assert.AreEqual(0, t.Range);
            Assert.AreEqual(TargetPref.Nearest, v.Pref); Assert.AreEqual(TargetPref.Defenses, a.Pref);
            Assert.AreEqual(TargetPref.Defenses, d.Pref); Assert.AreEqual(TargetPref.Heart, t.Pref);
            Assert.AreEqual(1, v.Space); Assert.AreEqual(4, t.Space);
            var v3 = Rules.Stats(DinoKind.Velociraptor, 3);
            Assert.AreEqual(v.Hp * 150 / 100, v3.Hp); Assert.AreEqual(v.Damage * 150 / 100, v3.Damage);
            for (int k = 0; k < Rules.SpeciesCount; k++) { DinoKind back; Assert.IsTrue(Rules.TryKindFromLetter(Rules.Letter((DinoKind)k), out back)); Assert.AreEqual((DinoKind)k, back); }
        }

        [Test]
        public void DilophosaurusSpitsFromRangeAndTyrannosaurusGoesForTheHeart()
        {
            var e = T.P(2, "strong");
            var b = new Battle(IsleLayout.ById(2), e.Plan, e.Roster);
            int spits = 0; bool trexAtHeart = false;
            while (!b.Finished)
            {
                b.Step();
                foreach (var u in b.Units)
                    if (u.Kind == DinoKind.Tyrannosaurus && u.Alive && u.Target >= 0 && b.Structures[u.Target].Def.Kind == StructureKind.RoostHeart) trexAtHeart = true;
                foreach (var ev in b.Events)
                    if (ev.Type == SimEventType.DinoSpit)
                    {
                        spits++;
                        long dx = ev.Ax - ev.Bx, dy = ev.Ay - ev.By;
                        Assert.Greater(dx * dx + dy * dy, 1500L * 1500L, "spits from a distance, not in melee");
                        Assert.AreEqual(DinoKind.Dilophosaurus, b.Units[ev.Source].Kind);
                    }
            }
            Assert.Greater(spits, 10);
            Assert.IsTrue(trexAtHeart);
        }

        [Test]
        public void FanSpitterSplashesRaptorClusters()
        {
            var isle = IsleLayout.CoralShallows();
            var b = new Battle(isle, Presets.Make(0, "VVVV", 1, "VVVV", 2, "VVVV"), Roster.ForHatchery(2, 1));
            int maxHit = 0, fans = 0;
            var sp = Rules.Defense(StructureKind.FanSpitter).Splash;
            while (!b.Finished)
            {
                b.Step();
                foreach (var ev in b.Events)
                {
                    if (ev.Type != SimEventType.FanSpit) continue;
                    fans++;
                    int hit = 0;
                    foreach (var u in b.Units) { long dx = u.X - ev.Bx, dy = u.Y - ev.By; if (u.Spawned && dx * dx + dy * dy <= (long)sp * sp) hit++; }
                    if (hit > maxHit) maxHit = hit;
                }
            }
            Assert.Greater(fans, 5);
            Assert.GreaterOrEqual(maxHit, 3, "one spit catches a cluster");
        }

        [Test]
        public void BoulderNestLobsSlowShotsAtTanksAndHeavies()
        {
            var e = T.P(2, "strong");
            var b = new Battle(IsleLayout.ById(2), e.Plan, e.Roster);
            var launched = new Dictionary<int, int>();
            int heavyTargets = 0, launches = 0, impacts = 0;
            var flight = Rules.Defense(StructureKind.BoulderNest).Flight;
            while (!b.Finished)
            {
                b.Step();
                foreach (var ev in b.Events)
                {
                    if (ev.Type == SimEventType.BoulderLaunch)
                    {
                        launches++;
                        var k = b.Units[ev.Target].Kind;
                        if (k == DinoKind.Ankylosaurus || k == DinoKind.Tyrannosaurus) heavyTargets++;
                        launched[b.Tick] = launched.ContainsKey(b.Tick) ? launched[b.Tick] + 1 : 1;
                    }
                    if (ev.Type == SimEventType.BoulderImpact)
                    {
                        impacts++;
                        Assert.IsTrue(launched.ContainsKey(b.Tick - flight), "impact lands " + flight + " ticks after launch");
                    }
                }
            }
            Assert.Greater(launches, 3);
            Assert.GreaterOrEqual(impacts, launches - 2);
            Assert.Greater(heavyTargets * 2, launches, "mostly aimed at tanks and heavies");
        }

        [Test]
        public void PeckTowersShootHedgesPrickAndDinosStrikeBack()
        {
            var b = new Battle(IsleLayout.DriftwoodCove(), T.P(0, "strong").Plan, Roster.Starter());
            int shots = 0, strikes = 0, pricks = 0;
            while (!b.Finished)
            {
                b.Step();
                foreach (var e in b.Events)
                {
                    if (e.Type == SimEventType.TowerShot) shots++;
                    if (e.Type == SimEventType.DinoStrike) strikes++;
                    if (e.Type == SimEventType.HedgePrick) pricks++;
                }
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
            var s = new RaidSession(IsleLayout.DriftwoodCove(), Roster.Starter());
            Assert.AreEqual(RaidPhase.Deploy, s.Phase);
            Assert.IsFalse(s.Start(), "cannot start with nothing deployed");
            Assert.AreEqual(StartRefusal.NoCraft, s.WhyNotStart());

            // build the Shore 1 'strong' preset by hand through the same API the UI uses
            foreach (int slot in new[] { 0, 1, 2 })
            {
                Assert.IsTrue(s.ClickShoreSlot(slot));
                if (slot == 0) Assert.AreEqual(StartRefusal.EmptyCraft, s.WhyNotStart());
                Assert.IsTrue(s.AddDino(DinoKind.Ankylosaurus));
                Assert.IsTrue(s.AddDino(DinoKind.Velociraptor));
                Assert.IsTrue(s.AddDino(DinoKind.Velociraptor));
            }
            Assert.AreEqual(StartRefusal.None, s.WhyNotStart());
            Assert.AreEqual(T.P(0, "strong").Plan.Describe(), s.Plan.Describe());
            Assert.IsTrue(s.Start());
            Assert.AreEqual(RaidPhase.Battle, s.Phase);

            // no mid-battle commands: every deployment edit is refused once the fight starts
            Assert.IsFalse(s.ClickShoreSlot(5));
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
            Assert.AreEqual(T.P(0, "strong").Plan.Describe(), s.Plan.Describe(), "retry keeps the last plan for tweaking");

            Assert.IsTrue(s.Start());
            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(first, s.Battle.StateHash(), "replaying the same plan after retry is identical");
            Assert.AreEqual(2, s.Attempts);
        }

        [Test]
        public void LoseThenRetryWithABetterPlanWins()
        {
            var s = new RaidSession(IsleLayout.DriftwoodCove(), Roster.Starter());
            s.SetPlan(T.P(0, "weak").Plan);
            Assert.IsTrue(s.Start());
            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(Outcome.LoseWipedOut, s.Battle.Outcome);
            s.Retry();
            Assert.AreEqual(RaidPhase.Deploy, s.Phase);
            s.ClearPlan();
            Assert.AreEqual(0, s.Plan.Population);
            s.SetPlan(T.P(0, "strong").Plan);
            Assert.IsTrue(s.Start());
            while (s.Phase == RaidPhase.Battle) s.Step();
            Assert.AreEqual(Outcome.Win, s.Battle.Outcome);
        }

        [Test]
        public void FlockSpaceCraftSpaceAndSpeciesLimitsAreEnforced()
        {
            var isle = IsleLayout.DriftwoodCove();
            var s = new RaidSession(isle, Roster.Starter());
            Assert.AreEqual(Deployment.AddResult.NoCraft, s.CheckAdd(DinoKind.Velociraptor));
            Assert.IsTrue(s.ClickShoreSlot(0));
            Assert.IsTrue(s.ClickShoreSlot(0), "clicking an existing craft selects it");
            Assert.AreEqual(1, s.Plan.Crafts.Count);
            Assert.AreEqual(Deployment.AddResult.Locked, s.CheckAdd(DinoKind.Dilophosaurus), "not hatched yet");
            Assert.IsFalse(s.AddDino(DinoKind.Tyrannosaurus));
            Assert.IsTrue(s.AddDino(DinoKind.Ankylosaurus)); // 2 space
            Assert.IsTrue(s.AddDino(DinoKind.Velociraptor)); // 3
            Assert.IsTrue(s.AddDino(DinoKind.Velociraptor)); // 4
            Assert.AreEqual(Deployment.AddResult.CraftFull, s.CheckAdd(DinoKind.Velociraptor));
            Assert.IsTrue(s.ClickShoreSlot(1)); Assert.IsTrue(s.ClickShoreSlot(2)); Assert.IsTrue(s.ClickShoreSlot(3));
            Assert.IsFalse(s.ClickShoreSlot(4), "max craft");
            Assert.AreEqual(StartRefusal.EmptyCraft, s.WhyNotStart());
            for (int c = 1; c < 3; c++) { Assert.IsTrue(s.SelectCraft(c)); Assert.IsTrue(s.AddDino(DinoKind.Ankylosaurus)); Assert.IsTrue(s.AddDino(DinoKind.Ankylosaurus)); }
            Assert.AreEqual(12, s.Plan.Space);
            Assert.IsTrue(s.SelectCraft(3));
            Assert.AreEqual(Deployment.AddResult.FlockFull, s.CheckAdd(DinoKind.Velociraptor), "12 flock space at Hatchery 1");
            Assert.IsTrue(s.SelectCraft(2)); Assert.IsTrue(s.RemoveDino());
            Assert.IsTrue(s.SelectCraft(3)); Assert.IsTrue(s.AddDino(DinoKind.Velociraptor));
            Assert.IsTrue(s.CanStart);
            Assert.IsTrue(s.RemoveSelectedCraft());
            Assert.AreEqual(3, s.Plan.Crafts.Count);
            Assert.IsTrue(s.SelectCraft(0));
            Assert.IsFalse(s.RemoveDino(DinoKind.Dilophosaurus));
            Assert.IsTrue(s.RemoveDino(DinoKind.Velociraptor));
            Assert.IsFalse(s.SelectCraft(7));
            Assert.IsFalse(s.ClickShoreSlot(-1));
            Assert.IsFalse(s.ClickShoreSlot(isle.ShoreSlots.Length));

            // two Tyrannosaurus per raid at most, and a T fills a whole craft
            var full = new RaidSession(IsleLayout.PinecrestRidge(), Roster.ForHatchery(3, 1));
            for (int i = 0; i < 3; i++) { Assert.IsTrue(full.ClickShoreSlot(i)); if (i < 2) Assert.IsTrue(full.AddDino(DinoKind.Tyrannosaurus)); }
            Assert.AreEqual(Deployment.AddResult.KindLimit, full.CheckAdd(DinoKind.Tyrannosaurus));
            Assert.IsTrue(full.AddDino(DinoKind.Dilophosaurus));
            Assert.IsTrue(full.SelectCraft(0));
            Assert.AreEqual(Deployment.AddResult.CraftFull, full.CheckAdd(DinoKind.Velociraptor));
        }
    }
}
