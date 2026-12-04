using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    public class RoostEconomyTests
    {
        [Test]
        public void NewRoostStartsSmallWithTwoSpecies()
        {
            var r = new Roost();
            Assert.AreEqual(Roost.StartAmber, r.Amber);
            Assert.AreEqual(Roost.StartShards, r.Shards);
            Assert.AreEqual(1, r.HatcheryLevel);
            Assert.AreEqual(0, r.WorkshopLevel);
            Assert.AreEqual(12, r.PopulationCap);
            Assert.AreEqual(1000, r.AmberCap);
            var ro = r.MakeRoster();
            Assert.IsTrue(ro.Has(DinoKind.Velociraptor)); Assert.IsTrue(ro.Has(DinoKind.Ankylosaurus));
            Assert.IsFalse(ro.Has(DinoKind.Dilophosaurus)); Assert.IsFalse(ro.Has(DinoKind.Tyrannosaurus));
            Assert.IsTrue(r.IsleUnlocked(0));
            for (int i = 1; i < IsleLayout.IsleCount; i++) Assert.IsFalse(r.IsleUnlocked(i));
            Assert.AreEqual(Roost.BuildCost(BuildingKind.Workshop) <= Roost.StartAmber, true, "a Workshop is affordable on day one (no soft lock)");
        }

        [Test]
        public void BuildsAndUpgradesAreInstantAndPaidInAmber()
        {
            var r = new Roost();
            Assert.AreEqual(SpendResult.Blocked, r.TryBuild(BuildingKind.Workshop, 6, 4), "the Roost Heart is in the way");
            Assert.AreEqual(SpendResult.NoRoom, r.TryBuild(BuildingKind.Workshop, 8, 0), "off the grid (3 wide)");
            Assert.AreEqual(SpendResult.Ok, r.TryBuild(BuildingKind.Workshop, 7, 0));
            Assert.AreEqual(Roost.StartAmber - 350, r.Amber);
            Assert.AreEqual(1, r.WorkshopLevel);
            Assert.AreEqual(SpendResult.Limit, r.CheckBuild(BuildingKind.Workshop, 0, 0), "one Workshop");
            Assert.AreEqual(SpendResult.NotEnoughAmber, r.TryBuild(BuildingKind.AmberPit, 0, 0));
            r.Grant(990, 0);
            Assert.AreEqual(SpendResult.Ok, r.TryBuild(BuildingKind.AmberPit, 0, 0));
            Assert.AreEqual(2500, r.AmberCap);
            r.Grant(2500, 0);
            Assert.AreEqual(SpendResult.Ok, r.TryUpgrade(r.Find(BuildingKind.AmberPit).Id));
            Assert.AreEqual(4000, r.AmberCap);
            for (int i = 0; i < Roost.MaxNests; i++) { int x, y; Assert.IsTrue(r.FirstFree(BuildingKind.Nest, out x, out y)); Assert.AreEqual(SpendResult.Ok, r.TryBuild(BuildingKind.Nest, x, y)); }
            Assert.AreEqual(SpendResult.Limit, r.CheckBuild(BuildingKind.Nest, 9, 6));
            Assert.AreEqual(SpendResult.Unknown, r.CheckBuild(BuildingKind.Hatchery, 0, 5), "only one Hatchery, never built");
            Assert.AreEqual(SpendResult.MaxLevel, r.CheckUpgrade(r.Find(BuildingKind.RoostHeart).Id));
        }

        [Test]
        public void BuildingsMoveFreelyOnTheGrid()
        {
            var r = new Roost();
            var hatch = r.Find(BuildingKind.Hatchery);
            ulong before = r.Hash();
            Assert.AreEqual(SpendResult.Blocked, r.TryMove(hatch.Id, 5, 4), "cannot overlap the Roost Heart");
            Assert.AreEqual(SpendResult.NoRoom, r.TryMove(hatch.Id, 9, 6));
            Assert.AreEqual(before, r.Hash(), "a refused move changes nothing");
            Assert.AreEqual(SpendResult.Ok, r.TryMove(hatch.Id, 1, 4), "may overlap its own old footprint");
            Assert.AreEqual(SpendResult.Ok, r.TryMove(hatch.Id, 0, 0));
            Assert.AreEqual(Roost.StartAmber, r.Amber, "moving is free");
            Assert.AreSame(hatch, r.At(1, 1));
            Assert.IsNull(r.At(2, 4));
        }

        [Test]
        public void HatcheryHatchesDilophosaurusThenTyrannosaurusAndGrowsTheFlock()
        {
            var r = new Roost();
            var hatch = r.Find(BuildingKind.Hatchery);
            Assert.AreEqual(SpendResult.Locked, r.CheckDinoUpgrade(DinoKind.Dilophosaurus));
            r.Grant(450, 0);
            Assert.AreEqual(SpendResult.Ok, r.TryUpgrade(hatch.Id));
            Assert.AreEqual(14, r.PopulationCap);
            Assert.IsTrue(r.MakeRoster().Has(DinoKind.Dilophosaurus));
            Assert.IsFalse(r.MakeRoster().Has(DinoKind.Tyrannosaurus));
            Assert.AreEqual(SpendResult.NotEnoughAmber, r.TryUpgrade(hatch.Id));
            r.Grant(1000, 0);
            Assert.AreEqual(SpendResult.Ok, r.TryUpgrade(hatch.Id));
            Assert.AreEqual(16, r.PopulationCap);
            var ro = r.MakeRoster();
            for (int k = 0; k < Rules.SpeciesCount; k++) Assert.IsTrue(ro.Has((DinoKind)k), "all four species");
            Assert.AreEqual(16, ro.PopulationCap);
            Assert.AreEqual(SpendResult.MaxLevel, r.CheckUpgrade(hatch.Id));
        }

        [Test]
        public void NestsRaiseTheFlockCapUpToFourFullCraft()
        {
            var r = new Roost();
            r.Grant(5000, 0);
            for (int i = 0; i < Roost.MaxNests; i++)
            {
                int x, y;
                Assert.IsTrue(r.FirstFree(BuildingKind.Nest, out x, out y));
                Assert.AreEqual(SpendResult.Ok, r.TryBuild(BuildingKind.Nest, x, y));
                Assert.AreEqual(12 + i + 1, r.PopulationCap);
                Assert.AreEqual(12 + i + 1, r.MakeRoster().PopulationCap);
            }
            Assert.AreEqual(SpendResult.Ok, r.TryUpgrade(r.Find(BuildingKind.Hatchery).Id));
            Assert.AreEqual(Rules.MaxCraft * Rules.CraftSpace, r.PopulationCap, "never more than four full craft can carry");
        }

        [Test]
        public void DinoLevelsCostBoneShardsAndNeedTheWorkshop()
        {
            var r = new Roost();
            Assert.AreEqual(SpendResult.NeedsWorkshop, r.CheckDinoUpgrade(DinoKind.Velociraptor));
            Assert.AreEqual(SpendResult.Ok, r.TryBuild(BuildingKind.Workshop, 7, 0));
            Assert.AreEqual(SpendResult.NotEnoughShards, r.CheckDinoUpgrade(DinoKind.Velociraptor), "20 shards < 30");
            r.Grant(r.Amber, 30);
            Assert.AreEqual(SpendResult.Ok, r.TryUpgradeDino(DinoKind.Velociraptor));
            Assert.AreEqual(0, r.Shards);
            Assert.AreEqual(2, r.MakeRoster().LevelOf(DinoKind.Velociraptor));
            r.Grant(r.Amber, 500);
            Assert.AreEqual(SpendResult.NeedsWorkshop, r.CheckDinoUpgrade(DinoKind.Velociraptor), "level 3 needs Workshop 2");
            r.Grant(700, 500);
            Assert.AreEqual(SpendResult.Ok, r.TryUpgrade(r.Find(BuildingKind.Workshop).Id));
            Assert.AreEqual(SpendResult.Ok, r.TryUpgradeDino(DinoKind.Velociraptor));
            Assert.AreEqual(420, r.Shards);
            Assert.AreEqual(SpendResult.MaxLevel, r.CheckDinoUpgrade(DinoKind.Velociraptor));
            Assert.AreEqual(Rules.Stats(DinoKind.Velociraptor, 3).Hp, new Battle(IsleLayout.DriftwoodCove(), Presets.Make(0, "V"), r.MakeRoster()).Units[0].MaxHp);
        }

        [Test]
        public void LootIsPaidByIsleWithAFirstClearBonusAndClampedToStorage()
        {
            var info = IsleLayout.InfoOf(0);
            var first = Roost.RewardFor(info, Outcome.Win, 7, true);
            var again = Roost.RewardFor(info, Outcome.Win, 7, false);
            Assert.AreEqual(info.LootAmber * 3 / 2, first.Amber); Assert.AreEqual(info.LootShards * 3 / 2, first.Shards);
            Assert.AreEqual(info.LootAmber, again.Amber);
            var loss = Roost.RewardFor(info, Outcome.LoseWipedOut, 2, false);
            Assert.AreEqual(0, loss.Amber); Assert.AreEqual(10, loss.Shards);
            Assert.AreEqual(20, Roost.RewardFor(info, Outcome.LoseTimeUp, 9, false).Shards, "consolation capped");
            for (int i = 1; i < IsleLayout.IsleCount; i++)
                Assert.Greater(IsleLayout.InfoOf(i).LootAmber, IsleLayout.InfoOf(i - 1).LootAmber, "harder isles pay more");

            var r = new Roost();
            r.Grant(900, 0);
            var got = r.ApplyRaid(0, Outcome.Win, 5);
            Assert.AreEqual(100, got.Amber); Assert.AreEqual(500, got.AmberLostToCap);
            Assert.AreEqual(1000, r.Amber);
            Assert.IsTrue(r.Cleared[0]); Assert.IsTrue(r.IsleUnlocked(1)); Assert.IsFalse(r.IsleUnlocked(2));
        }
    }

    public class CampaignTests
    {
        static void Fight(Campaign c) { while (c.Raid.Phase == RaidPhase.Battle) c.Step(); }

        [Test]
        public void HomeMapRaidLootHomeLoopPaysOnceAndUnlocksTheNextIsle()
        {
            var c = new Campaign();
            Assert.AreEqual(GameScreen.Home, c.Screen);
            Assert.IsFalse(c.BeginRaid(1), "Shore 2 is locked");
            Assert.IsTrue(c.OpenMap());
            Assert.AreEqual(GameScreen.Map, c.Screen);
            Assert.IsTrue(c.BeginRaid(0));
            Assert.AreEqual(GameScreen.Raid, c.Screen);
            Assert.IsFalse(c.StartBattle(), "nothing deployed");
            c.Raid.SetPlan(Presets.Find(0, "strong").Value.Plan);
            Assert.IsTrue(c.StartBattle());
            Assert.IsFalse(c.ReturnHome(), "no retreat mid-battle");
            int amber = c.Roost.Amber, shards = c.Roost.Shards;
            Fight(c);
            Assert.AreEqual(Outcome.Win, c.Raid.Battle.Outcome);
            Assert.IsTrue(c.RewardApplied);
            Assert.IsTrue(c.LastReward.FirstClear);
            Assert.AreEqual(System.Math.Min(c.Roost.AmberCap, amber + 600), c.Roost.Amber);
            Assert.AreEqual(shards + 45, c.Roost.Shards);
            for (int i = 0; i < 20; i++) c.Step();
            Assert.AreEqual(shards + 45, c.Roost.Shards, "reward applied exactly once");
            Assert.IsTrue(c.Roost.IsleUnlocked(1));

            // retry the same isle: no first-clear bonus the second time
            Assert.IsTrue(c.Retry());
            Assert.IsTrue(c.StartBattle());
            Fight(c);
            Assert.IsFalse(c.LastReward.FirstClear);
            Assert.AreEqual(shards + 45 + 30, c.Roost.Shards);
            Assert.AreEqual(2, c.Roost.Wins);

            Assert.IsTrue(c.ReturnHome());
            Assert.AreEqual(GameScreen.Home, c.Screen);
            Assert.IsNull(c.Raid);
            Assert.IsTrue(c.OpenMap());
            Assert.IsTrue(c.BeginRaid(0));
            Assert.AreEqual(Presets.Find(0, "strong").Value.Plan.Describe(), c.Raid.Plan.Describe(), "the last plan for an isle is kept");
        }

        [Test]
        public void ALossPaysConsolationShardsAndTheHomeIsNeverAttacked()
        {
            var c = new Campaign();
            ulong buildings = BuildingsHash(c.Roost);
            Assert.IsTrue(c.BeginRaid(0));
            c.Raid.SetPlan(Presets.Find(0, "rush").Value.Plan);
            Assert.IsTrue(c.StartBattle());
            Fight(c);
            Assert.AreNotEqual(Outcome.Win, c.Raid.Battle.Outcome);
            Assert.AreEqual(Roost.StartAmber, c.Roost.Amber, "no amber for a loss, and none taken");
            Assert.AreEqual(Roost.StartShards + c.LastReward.Shards, c.Roost.Shards);
            Assert.Greater(c.LastReward.Shards, 0);
            Assert.IsFalse(c.Roost.IsleUnlocked(1));
            Assert.AreEqual(buildings, BuildingsHash(c.Roost), "PvE only: nothing ever damages the home roost");
            Assert.IsTrue(c.ReturnHome());
        }

        [Test]
        public void ProgressionReachesEveryIsleWithAllFourSpecies()
        {
            var c = new Campaign();
            string[] plans = { "strong", "strong", "strong", "strong" };
            for (int isle = 0; isle < IsleLayout.IsleCount; isle++)
            {
                var e = Presets.Find(isle, plans[isle]).Value;
                // spend into the preset's roster the way a player would: Hatchery, Workshop, then levels
                c.Roost.Grant(c.Roost.AmberCap, 1000);
                if (c.Roost.AmberPitLevel == 0) Assert.AreEqual(SpendResult.Ok, c.Roost.TryBuild(BuildingKind.AmberPit, 0, 0));
                if (c.Roost.WorkshopLevel == 0) Assert.AreEqual(SpendResult.Ok, c.Roost.TryBuild(BuildingKind.Workshop, 7, 0));
                c.Roost.Grant(c.Roost.AmberCap, 1000);
                int needHatch = 1; for (int k = 0; k < Rules.SpeciesCount; k++) if (e.Roster.Unlocked[k]) needHatch = System.Math.Max(needHatch, Roost.HatcheryLevelFor((DinoKind)k));
                while (c.Roost.HatcheryLevel < needHatch) { c.Roost.Grant(c.Roost.AmberCap, 1000); Assert.AreEqual(SpendResult.Ok, c.Roost.TryUpgrade(c.Roost.Find(BuildingKind.Hatchery).Id)); }
                int needLv = e.Roster.Level[0];
                while (c.Roost.WorkshopLevel < needLv - 1) { c.Roost.Grant(c.Roost.AmberCap, 1000); Assert.AreEqual(SpendResult.Ok, c.Roost.TryUpgrade(c.Roost.Find(BuildingKind.Workshop).Id)); }
                for (int k = 0; k < Rules.SpeciesCount; k++)
                    while (c.Roost.IsHatched((DinoKind)k) && c.Roost.DinoLevel[k] < needLv) Assert.AreEqual(SpendResult.Ok, c.Roost.TryUpgradeDino((DinoKind)k));
                Assert.IsTrue(c.Roost.IsleUnlocked(isle), "isle " + isle);
                Assert.IsTrue(c.OpenMap());
                Assert.IsTrue(c.BeginRaid(isle));
                c.Raid.SetPlan(e.Plan);
                Assert.AreEqual(e.Plan.Describe(), c.Raid.Plan.Describe(), "the roost's roster can field the preset");
                Assert.IsTrue(c.StartBattle());
                Fight(c);
                Assert.AreEqual(Outcome.Win, c.Raid.Battle.Outcome, "isle " + isle);
                Assert.IsTrue(c.ReturnHome());
            }
            for (int i = 0; i < IsleLayout.IsleCount; i++) Assert.IsTrue(c.Roost.Cleared[i]);
        }

        [Test]
        public void StartIsRefusedWithAReason()
        {
            var s = new RaidSession(IsleLayout.DriftwoodCove(), Roster.Starter());
            Assert.AreEqual(StartRefusal.NoCraft, s.WhyNotStart());
            s.ClickShoreSlot(3);
            Assert.AreEqual(StartRefusal.EmptyCraft, s.WhyNotStart());
            s.AddDino(DinoKind.Velociraptor);
            Assert.AreEqual(StartRefusal.None, s.WhyNotStart());
            s.Start();
            Assert.AreEqual(StartRefusal.NotDeploying, s.WhyNotStart());
            // a plan that no longer fits the roster (e.g. a kept plan with a locked species) is trimmed, not started
            var t = new RaidSession(IsleLayout.DriftwoodCove(), Roster.Starter());
            t.SetPlan(Presets.Make(0, "DD", 1, "AV"));
            Assert.AreEqual("slot0: slot1:AV", t.Plan.Describe(), "the landing spot stays, the locked dinos go");
            Assert.AreEqual(StartRefusal.EmptyCraft, t.WhyNotStart());
        }

        static ulong BuildingsHash(Roost r)
        {
            var h = new Fnv64();
            foreach (var b in r.Buildings) { h.Add(b.Id); h.Add((int)b.Kind); h.Add(b.Level); h.Add(b.X); h.Add(b.Y); }
            return h.Value;
        }
    }
}

namespace DinoWorlds.Tests
{
    public class QaHookTests
    {
        [Test]
        public void QaPrepareShapesTheRoostToEachPresetRoster()
        {
            foreach (var e in Presets.All())
            {
                var c = new Campaign();
                c.QaPrepare(e.Isle, e.Roster);
                var ro = c.Roost.MakeRoster();
                for (int k = 0; k < Rules.SpeciesCount; k++)
                {
                    Assert.AreEqual(e.Roster.Unlocked[k], ro.Unlocked[k], e.Isle + "/" + e.Name + " species " + k);
                    if (ro.Unlocked[k]) Assert.AreEqual(e.Roster.Level[k], ro.Level[k]);
                }
                Assert.AreEqual(e.Roster.PopulationCap, ro.PopulationCap);
                Assert.IsTrue(c.BeginRaid(e.Isle));
                c.Raid.SetPlan(e.Plan);
                Assert.IsTrue(c.StartBattle());
                while (c.Raid.Phase == RaidPhase.Battle) c.Step();
                var pure = new Battle(IsleLayout.ById(e.Isle), e.Plan, e.Roster); pure.RunToEnd();
                Assert.AreEqual(pure.StateHash(), c.Raid.Battle.StateHash(), "campaign raid == pure sim");
            }
        }
    }
}
