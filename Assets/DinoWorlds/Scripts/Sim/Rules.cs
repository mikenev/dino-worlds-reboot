namespace DinoWorlds.Sim
{
    public enum DinoKind : byte { Velociraptor, Ankylosaurus }

    /// <summary>
    /// All tuning in integers. Distances are in milli-tiles (1000 = one tile), time in sim ticks.
    /// </summary>
    public static class Rules
    {
        public const int TickHz = 10;                  // fixed timestep: 10 sim ticks per second
        public const int MaxRaidTicks = 240 * TickHz;   // 4:00 raid clock, then the raid is lost
        public const int MaxCraft = 4;
        public const int CraftCapacity = 3;
        public const int PopulationCap = MaxCraft * CraftCapacity; // 12
        public const int LandingDelayTicks = 8;         // craft beach, then dinos hop out
        public const int StaggerTicks = 4;              // between dinos from the same craft

        public struct DinoStats
        {
            public int Hp, Damage, Cooldown, Speed, StructureDamagePct;
            public string Blurb;
        }

        public static DinoStats Stats(DinoKind k)
        {
            switch (k)
            {
                case DinoKind.Velociraptor:
                    return new DinoStats { Hp = 200, Damage = 8, Cooldown = 6, Speed = 240, StructureDamagePct = 100,
                        Blurb = "Fast, fragile. Claws the nearest building." };
                default:
                    return new DinoStats { Hp = 1300, Damage = 12, Cooldown = 12, Speed = 110, StructureDamagePct = 100,
                        Blurb = "Slow, tough. Heads for the nearest Peck Tower and soaks its fire." };
            }
        }

        public static int StructureHp(StructureKind k)
        {
            switch (k)
            {
                case StructureKind.RoostHeart: return 9000;
                case StructureKind.PeckTower: return 1500;
                default: return 320; // Spike Hedge
            }
        }

        // Peck Tower
        public const int TowerRange = 4500;            // milli-tiles, centre to centre
        public const long TowerRangeSq = (long)TowerRange * TowerRange;
        public const int TowerDamage = 22;
        public const int TowerCooldown = 7;

        // Spike Hedge: blocks paths; each strike against it pricks the attacker back.
        public const int HedgeThorns = 4;
        public const int HedgePathPenalty = 140;       // path cost to plough through a hedge tile (a step costs 10)
    }
}
