using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    /// <summary>Home roost buildings. The home roost is never attacked; it is only built and upgraded.</summary>
    public enum BuildingKind : byte { RoostHeart, Hatchery, AmberPit, Workshop, Nest }

    public sealed class Building
    {
        public int Id;
        public BuildingKind Kind;
        public int Level;          // 1..MaxLevel
        public int X, Y;           // bottom-left cell on the home grid
        public int W { get { return Roost.WidthOf(Kind); } }    // cells along x
        public int H { get { return Roost.DepthOf(Kind); } }    // cells along y
    }

    public struct RaidReward
    {
        public int Amber, Shards;
        public bool FirstClear, Win;
        public int AmberLostToCap;
    }

    public enum SpendResult : byte { Ok, NotEnoughAmber, NotEnoughShards, MaxLevel, NeedsWorkshop, Locked, NoRoom, Blocked, Limit, Unknown }

    /// <summary>
    /// The player's home roost and wallet: Amber (buildings) and Bone Shards (dinosaur levels).
    /// Every spend is instant (no timers). Engine-free and deterministic so the economy is unit-testable.
    /// </summary>
    public sealed class Roost
    {
        public const int GridW = 10, GridH = 7;   // home build grid, one 2 m DW_Home_Tile per cell
        public const int StartAmber = 400, StartShards = 20;
        public const int MaxNests = 4;

        public int Amber { get; private set; }
        public int Shards { get; private set; }
        public readonly List<Building> Buildings = new List<Building>();
        public readonly int[] DinoLevel = new int[Rules.SpeciesCount];
        public readonly bool[] Cleared = new bool[IsleLayout.IsleCount];
        public int Wins, Losses, Spends;
        int _nextId;

        public Roost()
        {
            Amber = StartAmber; Shards = StartShards;
            for (int i = 0; i < DinoLevel.Length; i++) DinoLevel[i] = 1;
            Add(BuildingKind.RoostHeart, 4, 2);
            Add(BuildingKind.Hatchery, 1, 3);
        }

        Building Add(BuildingKind k, int x, int y)
        {
            var b = new Building { Id = _nextId++, Kind = k, Level = 1, X = x, Y = y };
            Buildings.Add(b);
            return b;
        }

        /// <summary>Footprints follow Art Dev's home kit (one home cell = one 2 m DW_Home_Tile): Roost Heart 3x3, Workshop 3x2, Hatchery and Amber Pit 2x2, Nest 1x1.</summary>
        public static int WidthOf(BuildingKind k) { return k == BuildingKind.RoostHeart || k == BuildingKind.Workshop ? 3 : k == BuildingKind.Nest ? 1 : 2; }
        public static int DepthOf(BuildingKind k) { return k == BuildingKind.RoostHeart ? 3 : k == BuildingKind.Nest ? 1 : 2; }

        public static int MaxLevel(BuildingKind k)
        {
            switch (k) { case BuildingKind.Hatchery: return 3; case BuildingKind.AmberPit: return 3; case BuildingKind.Workshop: return 2; default: return 1; }
        }

        public static string NameOf(BuildingKind k)
        {
            switch (k)
            {
                case BuildingKind.RoostHeart: return "Roost Heart";
                case BuildingKind.Hatchery: return "Hatchery";
                case BuildingKind.AmberPit: return "Amber Pit";
                case BuildingKind.Workshop: return "Workshop";
                default: return "Nest";
            }
        }

        /// <summary>Amber to build a new building of this kind (-1: cannot be built).</summary>
        public static int BuildCost(BuildingKind k)
        {
            switch (k) { case BuildingKind.AmberPit: return 200; case BuildingKind.Workshop: return 350; case BuildingKind.Nest: return 60; default: return -1; }
        }

        /// <summary>Amber to go from level to level+1 (-1 at max).</summary>
        public static int UpgradeCost(BuildingKind k, int level)
        {
            if (level >= MaxLevel(k)) return -1;
            switch (k)
            {
                case BuildingKind.Hatchery: return level == 1 ? 450 : 1000;
                case BuildingKind.AmberPit: return level == 1 ? 400 : 900;
                case BuildingKind.Workshop: return 700;
                default: return -1;
            }
        }

        /// <summary>Bone Shards to raise a species from level to level+1 (-1 at max).</summary>
        public static int DinoUpgradeCost(int level) { return level >= Rules.MaxDinoLevel ? -1 : level == 1 ? 30 : 80; }

        public Building Find(BuildingKind k) { foreach (var b in Buildings) if (b.Kind == k) return b; return null; }
        public Building ById(int id) { foreach (var b in Buildings) if (b.Id == id) return b; return null; }
        public int LevelOf(BuildingKind k) { var b = Find(k); return b == null ? 0 : b.Level; }
        public int CountOf(BuildingKind k) { int n = 0; foreach (var b in Buildings) if (b.Kind == k) n++; return n; }

        public int HatcheryLevel { get { return LevelOf(BuildingKind.Hatchery); } }
        public int WorkshopLevel { get { return LevelOf(BuildingKind.Workshop); } }
        public int AmberPitLevel { get { return LevelOf(BuildingKind.AmberPit); } }

        /// <summary>Amber storage: 1000 without an Amber Pit, +1500 per pit level.</summary>
        public int AmberCap { get { return 1000 + 1500 * AmberPitLevel; } }

        /// <summary>Flock space per raid: 12 / 14 / 16 by Hatchery level.</summary>
        /// <summary>Hatchery levels add 2 each and every Nest adds 1, up to what four full landing craft can carry (16).</summary>
        public int PopulationCap { get { return Math.Min(Rules.MaxCraft * Rules.CraftSpace, Rules.StarterPopulationCap + 2 * (Math.Max(1, HatcheryLevel) - 1) + CountOf(BuildingKind.Nest)); } }

        /// <summary>Velociraptor and Ankylosaurus from the start; Dilophosaurus hatches at Hatchery 2, Tyrannosaurus at 3.</summary>
        public static int HatcheryLevelFor(DinoKind k)
        {
            switch (k) { case DinoKind.Dilophosaurus: return 2; case DinoKind.Tyrannosaurus: return 3; default: return 1; }
        }

        public bool IsHatched(DinoKind k) { return HatcheryLevel >= HatcheryLevelFor(k); }

        /// <summary>Dino level 2 needs a Workshop, level 3 needs Workshop level 2.</summary>
        public static int WorkshopLevelFor(int targetDinoLevel) { return targetDinoLevel - 1; }

        public Roster MakeRoster()
        {
            var r = new Roster { PopulationCap = PopulationCap };
            for (int i = 0; i < Rules.SpeciesCount; i++) { r.Unlocked[i] = IsHatched((DinoKind)i); r.Level[i] = DinoLevel[i]; }
            return r;
        }

        public bool IsleUnlocked(int isle) { return isle == 0 || (isle > 0 && isle < Cleared.Length && Cleared[isle - 1]); }

        // ---------------------------------------------------------------- grid

        public bool InGrid(int x, int y, int w, int h) { return x >= 0 && y >= 0 && x + w <= GridW && y + h <= GridH; }

        public Building At(int x, int y)
        {
            foreach (var b in Buildings) if (x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H) return b;
            return null;
        }

        public bool Fits(int x, int y, int w, int h, int ignoreId)
        {
            if (!InGrid(x, y, w, h)) return false;
            foreach (var b in Buildings)
            {
                if (b.Id == ignoreId) continue;
                if (x < b.X + b.W && x + w > b.X && y < b.Y + b.H && y + h > b.Y) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- spends (all instant)

        public SpendResult CheckBuild(BuildingKind k, int x, int y)
        {
            int cost = BuildCost(k);
            if (cost < 0) return SpendResult.Unknown;
            if (k == BuildingKind.Nest ? CountOf(k) >= MaxNests : CountOf(k) >= 1) return SpendResult.Limit;
            int w = WidthOf(k), h = DepthOf(k);
            if (!Fits(x, y, w, h, -1)) return InGrid(x, y, w, h) ? SpendResult.Blocked : SpendResult.NoRoom;
            if (Amber < cost) return SpendResult.NotEnoughAmber;
            return SpendResult.Ok;
        }

        public SpendResult TryBuild(BuildingKind k, int x, int y)
        {
            var r = CheckBuild(k, x, y);
            if (r != SpendResult.Ok) return r;
            Amber -= BuildCost(k);
            Add(k, x, y);
            Spends++;
            return SpendResult.Ok;
        }

        public SpendResult CheckUpgrade(int id)
        {
            var b = ById(id);
            if (b == null) return SpendResult.Unknown;
            int cost = UpgradeCost(b.Kind, b.Level);
            if (cost < 0) return SpendResult.MaxLevel;
            if (Amber < cost) return SpendResult.NotEnoughAmber;
            return SpendResult.Ok;
        }

        public SpendResult TryUpgrade(int id)
        {
            var r = CheckUpgrade(id);
            if (r != SpendResult.Ok) return r;
            var b = ById(id);
            Amber -= UpgradeCost(b.Kind, b.Level);
            b.Level++;
            Spends++;
            return SpendResult.Ok;
        }

        public SpendResult TryMove(int id, int x, int y)
        {
            var b = ById(id);
            if (b == null) return SpendResult.Unknown;
            if (!Fits(x, y, b.W, b.H, id)) return InGrid(x, y, b.W, b.H) ? SpendResult.Blocked : SpendResult.NoRoom;
            b.X = x; b.Y = y;
            return SpendResult.Ok;
        }

        public SpendResult CheckDinoUpgrade(DinoKind k)
        {
            if (!IsHatched(k)) return SpendResult.Locked;
            int lv = DinoLevel[(int)k];
            int cost = DinoUpgradeCost(lv);
            if (cost < 0) return SpendResult.MaxLevel;
            if (WorkshopLevel < WorkshopLevelFor(lv + 1)) return SpendResult.NeedsWorkshop;
            if (Shards < cost) return SpendResult.NotEnoughShards;
            return SpendResult.Ok;
        }

        public SpendResult TryUpgradeDino(DinoKind k)
        {
            var r = CheckDinoUpgrade(k);
            if (r != SpendResult.Ok) return r;
            Shards -= DinoUpgradeCost(DinoLevel[(int)k]);
            DinoLevel[(int)k]++;
            Spends++;
            return SpendResult.Ok;
        }

        /// <summary>Find the first free spot for a footprint, scanning rows from the bottom (for the UI's default placement).</summary>
        public bool FirstFree(BuildingKind k, out int fx, out int fy)
        {
            for (int y = 0; y < GridH; y++)
                for (int x = 0; x < GridW; x++)
                    if (Fits(x, y, WidthOf(k), DepthOf(k), -1)) { fx = x; fy = y; return true; }
            fx = fy = -1;
            return false;
        }

        // ---------------------------------------------------------------- raid loot

        /// <summary>Win: the isle's full Amber and Shard payout (+50% on the first clear). Loss: a few consolation Shards, no Amber.</summary>
        public static RaidReward RewardFor(IsleInfo isle, Outcome outcome, int defensesDown, bool firstClear)
        {
            if (outcome == Outcome.Win)
            {
                int a = isle.LootAmber, s = isle.LootShards;
                if (firstClear) { a += a / 2; s += s / 2; }
                return new RaidReward { Win = true, FirstClear = firstClear, Amber = a, Shards = s };
            }
            return new RaidReward { Win = false, Amber = 0, Shards = Math.Min(20, 4 + 3 * defensesDown) };
        }

        public RaidReward ApplyRaid(int isle, Outcome outcome, int defensesDown)
        {
            bool first = outcome == Outcome.Win && !Cleared[isle];
            var r = RewardFor(IsleLayout.InfoOf(isle), outcome, defensesDown, first);
            int room = Math.Max(0, AmberCap - Amber);
            int got = Math.Min(room, r.Amber);
            r.AmberLostToCap = r.Amber - got;
            r.Amber = got;
            Amber += got;
            Shards += r.Shards;
            if (outcome == Outcome.Win) { Cleared[isle] = true; Wins++; } else Losses++;
            return r;
        }

        /// <summary>
        /// QA and tests only: shape the roost so MakeRoster() fields exactly this roster (Hatchery level from the species and
        /// flock space, Workshop from the highest dino level, every species at its level). Wallet and clears are untouched.
        /// </summary>
        public void QaMatch(Roster r)
        {
            Buildings.RemoveAll(b => b.Kind == BuildingKind.Nest);   // nests add flock space: the roster's cap comes from the Hatchery alone
            int hatch = Math.Max(1, (r.PopulationCap - Rules.StarterPopulationCap) / 2 + 1);
            int top = 1;
            for (int i = 0; i < Rules.SpeciesCount; i++)
            {
                if (r.Unlocked[i]) hatch = Math.Max(hatch, HatcheryLevelFor((DinoKind)i));
                top = Math.Max(top, r.Level[i]);
                DinoLevel[i] = Math.Max(1, Math.Min(Rules.MaxDinoLevel, r.Level[i]));
            }
            Find(BuildingKind.Hatchery).Level = Math.Min(MaxLevel(BuildingKind.Hatchery), hatch);
            int ws = WorkshopLevelFor(top);
            if (ws > 0)
            {
                var w = Find(BuildingKind.Workshop);
                if (w == null) { int x, y; if (FirstFree(BuildingKind.Workshop, out x, out y)) w = Add(BuildingKind.Workshop, x, y); }
                if (w != null) w.Level = Math.Min(MaxLevel(BuildingKind.Workshop), ws);
            }
        }

        /// <summary>QA and tests only: set the wallet directly.</summary>
        public void Grant(int amber, int shards) { Amber = Math.Min(AmberCap, Math.Max(0, amber)); Shards = Math.Max(0, shards); }

        public ulong Hash()
        {
            var h = new Fnv64();
            h.Add(Amber); h.Add(Shards); h.Add(Wins); h.Add(Losses);
            foreach (var b in Buildings) { h.Add(b.Id); h.Add((int)b.Kind); h.Add(b.Level); h.Add(b.X); h.Add(b.Y); }
            foreach (var l in DinoLevel) h.Add(l);
            foreach (var c in Cleared) h.Add(c ? 1 : 0);
            return h.Value;
        }
    }

    public enum GameScreen : byte { Home, Map, Raid }

    /// <summary>
    /// The whole M2 loop, engine-free: Home roost -> isle map -> raid (deploy, autonomous fight, result) -> loot -> Home.
    /// The reward for a raid is applied exactly once, when its result arrives.
    /// </summary>
    public sealed class Campaign
    {
        public readonly Roost Roost = new Roost();
        public GameScreen Screen { get; private set; }
        public RaidSession Raid { get; private set; }
        public int IsleId { get; private set; } = -1;
        public RaidReward LastReward { get; private set; }
        public bool RewardApplied { get; private set; }
        readonly Deployment[] _plans = new Deployment[IsleLayout.IsleCount];

        public bool OpenMap() { if (Screen != GameScreen.Home) return false; Screen = GameScreen.Map; return true; }
        public bool CloseMap() { if (Screen != GameScreen.Map) return false; Screen = GameScreen.Home; return true; }

        /// <summary>Start deploying on an unlocked isle with the roost's current roster; the last plan used there is restored.</summary>
        public bool BeginRaid(int isle)
        {
            if (Screen == GameScreen.Raid || isle < 0 || isle >= IsleLayout.IsleCount || !Roost.IsleUnlocked(isle)) return false;
            IsleId = isle;
            Raid = new RaidSession(IsleLayout.ById(isle), Roost.MakeRoster());
            if (_plans[isle] != null) Raid.SetPlan(_plans[isle]);
            RewardApplied = false;
            Screen = GameScreen.Raid;
            return true;
        }

        public bool StartBattle(IList<BattleInput> replay = null)
        {
            if (Screen != GameScreen.Raid || !(replay != null ? Raid.StartReplay(replay) : Raid.Start())) return false;
            _plans[IsleId] = Raid.Plan.Clone();
            RewardApplied = false;
            return true;
        }

        /// <summary>One fixed sim tick; pays out the reward the moment the battle ends.</summary>
        public void Step()
        {
            if (Screen != GameScreen.Raid || Raid.Phase != RaidPhase.Battle) return;
            Raid.Step();
            if (Raid.Phase == RaidPhase.Result && !RewardApplied)
            {
                LastReward = Roost.ApplyRaid(IsleId, Raid.Battle.Outcome, Raid.Battle.DefensesDestroyed);
                RewardApplied = true;
            }
        }

        public bool Retry()
        {
            if (Screen != GameScreen.Raid || Raid.Phase != RaidPhase.Result) return false;
            Raid.Retry();
            RewardApplied = false;
            return true;
        }

        /// <summary>Back to the roost from deployment or the result screen (never mid-battle: no retreat orders).</summary>
        public bool ReturnHome()
        {
            if (Screen == GameScreen.Raid && Raid.Phase == RaidPhase.Battle) return false;
            if (Screen == GameScreen.Raid && Raid.Phase == RaidPhase.Deploy) _plans[IsleId] = Raid.Plan.Clone();
            Screen = GameScreen.Home;
            Raid = null;
            return true;
        }

        public Deployment KeptPlan(int isle) { return _plans[isle]; }

        /// <summary>QA only (?qa&amp;isle=N&amp;preset=...): mark earlier isles cleared and shape the roost to the preset's roster.</summary>
        public void QaPrepare(int isle, Roster roster)
        {
            for (int i = 0; i < isle && i < Roost.Cleared.Length; i++) Roost.Cleared[i] = true;
            if (roster != null) Roost.QaMatch(roster);
        }
    }
}
