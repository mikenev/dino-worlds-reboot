namespace DinoWorlds.Sim
{
    /// <summary>The four species (design doc roles: swarm, tank, ranged, heavy). Order is the stable id order.</summary>
    public enum DinoKind : byte { Velociraptor, Ankylosaurus, Dilophosaurus, Tyrannosaurus }

    /// <summary>What a species walks to first. Everything falls back to "nearest building".</summary>
    public enum TargetPref : byte { Nearest, Defenses, Heart }

    /// <summary>
    /// All tuning in integers. Distances are in milli-tiles (1000 = one tile), time in sim ticks.
    /// </summary>
    public static class Rules
    {
        public const int TickHz = 10;                   // fixed timestep: 10 sim ticks per second
        public const int MaxRaidTicks = 150 * TickHz;   // M3: shorter raids (was 3:00)
        public const int StallTicks = 25 * TickHz;      // no structure damaged for 25 s after landing: the flock has stalled, raid lost
        public const int MaxCraft = 4;
        // Rally Call (M3): pull the flock onto one structure; they sprint while the call lasts
        // M4: toned down (was 5 s first / 5 s call / 25 s cooldown / x1.4) so a rally helps without halving raids
        public const int RallyFirstTicks = 10 * TickHz;    // first call ready 10 s after landing
        public const int RallyTicks = 5 * TickHz;          // M5: focus fire + sprint for 5 s, then the flock picks its own targets again
        public const int RallyCooldownTicks = 30 * TickHz;
        public const int RallySpeedPct = 120;
        /// <summary>M4: the Roost Heart answers a rally only once this share of its defenses is down (a finisher, not a shortcut).</summary>
        public const int RallyHeartOpensAtDefensesDownPct = 50;
        // M5 focus fire: a tap within RallyFocusTapMilli (plus half the structure's size) of a defense or the Heart focuses it;
        // dinos within RallyRangeMilli of the focus switch to it, sprint, and hit it RallyFocusDamagePct harder until the call ends.
        public const int RallyFocusTapMilli = 2000;
        public const int RallyRangeMilli = 12000;
        public const int RallyFocusDamagePct = 50;
        public const int CraftSpace = 4;                // flock space per landing craft
        public const int StarterPopulationCap = 12;     // flock space at Hatchery level 1 (raised by Hatchery levels)
        public const int MaxPopulationCap = 16;
        public const int LandingDelayTicks = 8;         // craft beach, then dinos hop out
        public const int StaggerTicks = 4;              // between dinos from the same craft
        public const int SpeciesCount = 4;
        public const int MaxDinoLevel = 3;

        public struct DinoStats
        {
            public int Hp, Damage, Cooldown, Speed, Range, StructureDamagePct, Space;
            public TargetPref Pref;
            public string Name, Role, Blurb;
        }

        /// <summary>Level 1..3; each level adds 25% HP and damage (paid with Bone Shards at the roost).</summary>
        public static DinoStats Stats(DinoKind k, int level = 1)
        {
            DinoStats s;
            switch (k)
            {
                case DinoKind.Velociraptor:
                    s = new DinoStats { Hp = 200, Damage = 14, Cooldown = 6, Speed = 240, Range = 0, StructureDamagePct = 100, Space = 1, Pref = TargetPref.Nearest,
                        Name = "Velociraptor", Role = "FAST SWARM", Blurb = "Targets: whatever is nearest" };
                    break;
                case DinoKind.Ankylosaurus:
                    s = new DinoStats { Hp = 1300, Damage = 24, Cooldown = 12, Speed = 110, Range = 0, StructureDamagePct = 100, Space = 2, Pref = TargetPref.Defenses,
                        Name = "Ankylosaurus", Role = "TANK", Blurb = "Targets: nearest defense first" };
                    break;
                case DinoKind.Dilophosaurus:
                    s = new DinoStats { Hp = 420, Damage = 36, Cooldown = 14, Speed = 170, Range = 4800, StructureDamagePct = 100, Space = 2, Pref = TargetPref.Defenses,
                        Name = "Dilophosaurus", Role = "RANGED", Blurb = "Targets: defenses, spitting from range" };
                    break;
                default:
                    s = new DinoStats { Hp = 1900, Damage = 45, Cooldown = 16, Speed = 95, Range = 0, StructureDamagePct = 100, Space = 4, Pref = TargetPref.Heart,
                        Name = "Tyrannosaurus", Role = "HEAVY", Blurb = "Targets: the Roost Heart first" };
                    break;
            }
            if (level < 1) level = 1;
            if (level > MaxDinoLevel) level = MaxDinoLevel;
            int pct = 100 + 25 * (level - 1);
            s.Hp = s.Hp * pct / 100;
            s.Damage = s.Damage * pct / 100;
            return s;
        }

        public static int Space(DinoKind k) { return Stats(k).Space; }

        /// <summary>Most of one species per raid (only the Tyrannosaurus is limited: two per raid).</summary>
        public static string Name(DinoKind k) { return Stats(k).Name; }

        public static int MaxPerRaid(DinoKind k) { return k == DinoKind.Tyrannosaurus ? 2 : 99; }

        public static char Letter(DinoKind k)
        {
            switch (k) { case DinoKind.Velociraptor: return 'V'; case DinoKind.Ankylosaurus: return 'A'; case DinoKind.Dilophosaurus: return 'D'; default: return 'T'; }
        }

        public static bool TryKindFromLetter(char c, out DinoKind k)
        {
            switch (c)
            {
                case 'V': k = DinoKind.Velociraptor; return true;
                case 'A': k = DinoKind.Ankylosaurus; return true;
                case 'D': k = DinoKind.Dilophosaurus; return true;
                case 'T': k = DinoKind.Tyrannosaurus; return true;
                default: k = DinoKind.Velociraptor; return false;
            }
        }

        public static bool IsDefense(StructureKind k) { return k == StructureKind.PeckTower || k == StructureKind.FanSpitter || k == StructureKind.BoulderNest; }

        public static int StructureHp(StructureKind k)
        {
            switch (k)
            {
                case StructureKind.RoostHeart: return 7000;  // per-isle value in IsleInfo.HeartHp
                case StructureKind.PeckTower: return 1500;
                case StructureKind.FanSpitter: return 1300;
                case StructureKind.BoulderNest: return 2000;
                default: return 320; // Spike Hedge
            }
        }

        public struct DefenseStats { public int Range, MinRange, Damage, Cooldown, Splash, Flight; }

        public static DefenseStats Defense(StructureKind k)
        {
            switch (k)
            {
                case StructureKind.PeckTower: return new DefenseStats { Range = 4500, Damage = 24, Cooldown = 7 };
                // cone of spit that splashes clusters; prefers the target with the most Velociraptors around it
                case StructureKind.FanSpitter: return new DefenseStats { Range = 3600, Damage = 15, Cooldown = 11, Splash = 1400 };
                // slow lobbed boulder: lands Flight ticks later, prefers tanks and heavies, cannot hit point-blank
                case StructureKind.BoulderNest: return new DefenseStats { Range = 6500, MinRange = 1600, Damage = 180, Cooldown = 30, Splash = 800, Flight = 9 };
                default: return new DefenseStats();
            }
        }

        // Spike Hedge: blocks paths; each strike against it pricks the attacker back.
        public const int HedgeThorns = 4;
        public const int HedgePathPenalty = 140;       // path cost to plough through a hedge tile (a step costs 10)

        // M1 names kept for readers of old tests/docs
        public const int TowerRange = 4500;
        public const long TowerRangeSq = (long)TowerRange * TowerRange;
    }
}
