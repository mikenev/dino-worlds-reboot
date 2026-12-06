using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    public enum TileKind : byte { Water, Sand, Grass, Rock }

    /// <summary>Enemy isle pieces. Order is the stable id order (heart first, hedges last).</summary>
    public enum StructureKind : byte { RoostHeart, PeckTower, FanSpitter, BoulderNest, SpikeHedge }

    public struct StructureDef
    {
        public int Id;
        public StructureKind Kind;
        public int X, Y;      // bottom-left tile
        public int Size;      // footprint is Size x Size tiles
    }

    /// <summary>Static facts about one fixed isle: its difficulty band and the loot a win pays.</summary>
    public struct IsleInfo
    {
        public int Id;
        public string Name, Band, Blurb;
        public int BandNumber;           // "SHORE 1", "RIDGE 1" ...
        public int LootAmber, LootShards;
        public int HeartHp;              // tougher Roost Hearts on later isles
        public string Landings;          // per shore G/F/R, measured by Balance.LandingSurvival (pinned by a test)
        public int DefensePct;           // defense damage scale (M3 difficulty ramp: gentle first isle); 0 means 100
        public string Label { get { return Band.ToUpperInvariant() + " " + BandNumber; } }
    }

    /// <summary>
    /// A fixed, hand-designed enemy isle. The layout (terrain, structures, shore slots) never changes;
    /// only cosmetic scenery in the view layer may vary.
    /// </summary>
    public sealed class IsleLayout
    {
        public readonly string Name;
        public readonly IsleInfo Info;
        public readonly int Width, Height;
        public readonly TileKind[] Tiles;
        public readonly StructureDef[] Structures;
        public readonly Int2[] ShoreSlots;

        IsleLayout(IsleInfo info, string[] rowsNorthToSouth)
        {
            Info = info;
            Name = info.Name;
            Height = rowsNorthToSouth.Length;
            Width = rowsNorthToSouth[0].Length;
            Tiles = new TileKind[Width * Height];
            var structures = new List<StructureDef>();
            var slots = new List<Int2>();
            bool heartPlaced = false;
            for (int row = 0; row < Height; row++)
            {
                string line = rowsNorthToSouth[row];
                if (line.Length != Width) throw new ArgumentException("Row " + row + " has length " + line.Length + ", expected " + Width);
                int y = Height - 1 - row;
                for (int x = 0; x < Width; x++)
                {
                    char c = line[x];
                    TileKind t;
                    switch (c)
                    {
                        case '~': t = TileKind.Water; break;
                        case '.': t = TileKind.Sand; break;
                        case 's': t = TileKind.Sand; slots.Add(new Int2(x, y)); break;
                        case '#': t = TileKind.Rock; break;
                        default: t = TileKind.Grass; break;
                    }
                    Tiles[y * Width + x] = t;
                    if (c == 'T') structures.Add(new StructureDef { Kind = StructureKind.PeckTower, X = x, Y = y, Size = 1 });
                    else if (c == 'F') structures.Add(new StructureDef { Kind = StructureKind.FanSpitter, X = x, Y = y, Size = 1 });
                    else if (c == 'B') structures.Add(new StructureDef { Kind = StructureKind.BoulderNest, X = x, Y = y, Size = 1 });
                    else if (c == 'H') structures.Add(new StructureDef { Kind = StructureKind.SpikeHedge, X = x, Y = y, Size = 1 });
                    else if (c == 'R' && !heartPlaced)
                    {
                        // 'R' marks a 2x2 block; the first R read (top-left, north) defines it.
                        heartPlaced = true;
                        structures.Add(new StructureDef { Kind = StructureKind.RoostHeart, X = x, Y = y - 1, Size = 2 });
                    }
                }
            }
            if (!heartPlaced) throw new ArgumentException("Isle has no Roost Heart");
            // Stable ids: heart first, then each defense kind, then hedges, each in scan order.
            structures.Sort((a, b) =>
            {
                int k = ((int)a.Kind).CompareTo((int)b.Kind);
                if (k != 0) return k;
                int ay = -a.Y, by = -b.Y;
                if (ay != by) return ay.CompareTo(by);
                return a.X.CompareTo(b.X);
            });
            for (int i = 0; i < structures.Count; i++) { var s = structures[i]; s.Id = i; structures[i] = s; }
            Structures = structures.ToArray();
            ShoreSlots = slots.ToArray();
            ShoreNumbers = BeachOrder(ShoreSlots, Width, Height);
        }

        /// <summary>1-based shore number of each slot, in order along the beaches (M4): counter-clockwise from the north,
        /// so the north beach east to west, the west beach north to south, the south beach west to east, then the east
        /// beach south to north. Slot ids (presets, logs, grades) keep their scan order; only the number shown changes.</summary>
        public readonly int[] ShoreNumbers;

        public int ShoreNumber(int slot) { return slot >= 0 && slot < ShoreNumbers.Length ? ShoreNumbers[slot] : slot + 1; }

        /// <summary>Which beach a slot is on: 0 north, 1 west, 2 south, 3 east.</summary>
        public static int BeachOf(Int2 p, int width, int height)
        {
            if (p.Y * 4 >= height * 3) return 0;
            if (p.Y * 4 < height) return 2;
            return p.X * 2 < width ? 1 : 3;
        }

        static int[] BeachOrder(Int2[] slots, int width, int height)
        {
            var order = new int[slots.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                int sa = BeachOf(slots[a], width, height), sb = BeachOf(slots[b], width, height);
                if (sa != sb) return sa.CompareTo(sb);
                switch (sa)
                {
                    case 0: return slots[b].X.CompareTo(slots[a].X);   // north: east to west
                    case 1: return slots[b].Y.CompareTo(slots[a].Y);   // west: north to south
                    case 2: return slots[a].X.CompareTo(slots[b].X);   // south: west to east
                    default: return slots[a].Y.CompareTo(slots[b].Y);  // east: south to north
                }
            });
            var num = new int[slots.Length];
            for (int n = 0; n < order.Length; n++) num[order[n]] = n + 1;
            return num;
        }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
        public TileKind At(int x, int y) { return Tiles[y * Width + x]; }

        public int SlotIndexAt(int x, int y)
        {
            for (int i = 0; i < ShoreSlots.Length; i++) if (ShoreSlots[i].X == x && ShoreSlots[i].Y == y) return i;
            return -1;
        }

        public int Count(StructureKind k) { int n = 0; foreach (var s in Structures) if (s.Kind == k) n++; return n; }

        public int DefenseCount { get { int n = 0; foreach (var s in Structures) if (Rules.IsDefense(s.Kind)) n++; return n; } }

        /// <summary>Stable hash of the layout itself (terrain + structures + slots).</summary>
        public ulong LayoutHash()
        {
            var h = new Fnv64();
            h.Add(Width); h.Add(Height);
            foreach (var t in Tiles) h.Add((int)t);
            foreach (var s in Structures) { h.Add(s.Id); h.Add((int)s.Kind); h.Add(s.X); h.Add(s.Y); h.Add(s.Size); }
            foreach (var s in ShoreSlots) { h.Add(s.X); h.Add(s.Y); }
            return h.Value;
        }

        // Legend: ~ water, . sand, s shore landing slot (sand), , grass, # rock,
        //         T Peck Tower, F Fan Spitter, B Boulder Nest, H Spike Hedge, R Roost Heart (2x2). North is the top row.
        static readonly string[] DriftwoodCoveRows =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~,,,,,,,,,,,,,,~~~~~~~~",
            "~~~~~~~,,,,,,,,,,,,,,,,,,,,~~~~~",
            "~~~~~,,,,,,,,,,,,,,,,,,,,,,,,~~~",
            "~~~~,,,,,##,,,,,,T,,,,,,,,,,,,~~",
            "~~~,,,,,,##,,,,HHHHHHHHH,,,T,,~~",
            "~~~.,,,,,,,,,,,H,T,,,,,H,,,,,,~~",
            "~~s.,,,,,,,,,T,H,,,RR,,H,,,,,,~~",
            "~~..,,,,,,,,,,,,,,,RR,,H,,,,,,~~",
            "~~s.,,,,,,,,,,,H,,,,,,,H,T,,,,~~",
            "~~..,,,,#,,,,,,HHHH,,HHH,,,,,,~~",
            "~~s.,,,,#,,,,,,,,,,,,,,,,,,,,,~~",
            "~~..,,,,,,,,,T,,,,,,,,,,,,#,,,~~",
            "~~~.,,,,,,,,,,,,,HHHHHH,,,#,,,~~",
            "~~~.,,,,,,##,,,,,,,,,,,,,,,,,~~~",
            "~~~~.,,,,,,,,,,,,,,,,T,,,,,,,~~~",
            "~~~~.,,,,,,,,,,,,,,,,,,,,,,,.~~~",
            "~~~~~..,,,,,,,,,,,,,,,,,,,,..~~~",
            "~~~~~~......................~~~~",
            "~~~~~~.s..s..s..s..s..s..s..~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        static readonly string[] CoralShallowsRows =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~,,,,,,,,,,,~~~~~~~~~~",
            "~~~~~~~~,,,,,,,,,,,,,,,,,~~~~~~~",
            "~~~~~~,,,,,,,,T,,,,,,,,,,,~~~~~~",
            "~~~~~,,,,##,,,,,,,,,,,,,,,,.~~~~",
            "~~~~,,,,,##,,HHHHHHHH,,,,,,.s~~~",
            "~~~~,,,,,,,,,H,,,,,,H,,F,,,..~~~",
            "~~~,,,,F,,,,,H,,RR,,H,,,,,,.s~~~",
            "~~~,,,,,,,,,,H,,RR,,H,,,,,,..~~~",
            "~~~,,,,,,,,,,H,,,,,,H,,T,,,.s~~~",
            "~~~,,,,,,,,,,HHH,,HHH,,,,,,..~~~",
            "~~~,,T,,,,,,,,,,,,,,,,,,#,,.s~~~",
            "~~~,,,,,,,,,,,,,,,,,,,,,#,,..~~~",
            "~~~~,,,,,,,,,,T,,,,,,,F,,,.s~~~~",
            "~~~~,,,,,,,,,,,,,,,,,,,,,,..~~~~",
            "~~~~~,,,,,,,,,,,,,,,,,,,,,.~~~~~",
            "~~~~~~..,,,,,,,,,,,,,,,,..~~~~~~",
            "~~~~~~~...................~~~~~~",
            "~~~~~~~~s..s..s..s..s..s.~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        static readonly string[] PinecrestRidgeRows =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~,,,,,,,,,,,,,,,,~~~~~~~",
            "~~~~~~,,,,,,,,,,,,,,,,,,,,,~~~~~",
            "~~~~,,,,,,,,,,,B,,,,,,,,,,,,~~~~",
            "~~~,,,,,,,T,,,,,,,,,,,,T,,,,,~~~",
            "~~.,,,,,,,,,,HHH,,,,HHH,,,,,,,~~",
            "~s.,,,,,,,,,,H,,,RR,,,H,,,,,,,~~",
            "~~.,,,,,,,,,,H,,,RR,,,H,,,B,,,~~",
            "~s.,,,,,,F,,,H,,,,,,,,H,,,,,,,~~",
            "~~.,,,,,,,,,,HHHH,,HHHH,,,,,,,~~",
            "~s.,,,,,,,,,,,,,,,,,,,,,,,,,,,~~",
            "~~.,,,####,,,,,####,,,,,####,,~~",
            "~s.,,,####,,F,,####,,T,,####,,~~",
            "~~.,,,,,,,,,,,,,,,,,,,,,,,,,,,~~",
            "~~~.,,,,,,,,,,,,,,,,,,,,,,,,,~~~",
            "~~~~.,,,,,,,,,,,,,,,,,,,,,,,.~~~",
            "~~~~~..,,,,,,,,,,,,,,,,,,,,..~~~",
            "~~~~~~......................~~~~",
            "~~~~~~.s..s..s..s..s..s..s..~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        static readonly string[] EmberCalderaRows =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~.s..s..s.~~~~~~~~~~~",
            "~~~~~~~~,,,,,,,,,,,,,,,,,~~~~~~~",
            "~~~~~,,,,,,T,,,,,,,,,,B,,,,~~~~~",
            "~~~~,,,,,,,,,,,,,,,,,,,,,,,,~~~~",
            "~~~,,,,,########,,#######,,,,~~~",
            "~~~,,,,,#,,,,,,,,,,,,,,,#,,,,.~~",
            "~~~,,T,,#,,F,,HHHHHH,,,,#,,,,s~~",
            "~~~,,,,,#,,,,,H,,,,H,,T,#,,,,.~~",
            "~~.,,,,,,,,,,,H,RR,H,,,,,,,,,s~~",
            "~s.,,,,,,,,,,,H,RR,H,,,,,,,,,.~~",
            "~~.,,,,,#,,B,,H,,,,H,,,,#,F,,s~~",
            "~s.,,,,,#,,,,,HH,,HH,,,,#,,,,.~~",
            "~~.,,,,,#,,,,,,,,,,,,F,,#,,,,~~~",
            "~s.,,,,,########,,#######,,,,~~~",
            "~~~,,,,,,,,,,,,,,,,,,,,,,,,,,~~~",
            "~~~~,,,,,T,,,,,,,,,,,,,T,,,,~~~~",
            "~~~~~..,,,,,,,,,,,,,,,,,,,..~~~~",
            "~~~~~~......................~~~~",
            "~~~~~~~..s..s..s..s..s..s..~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        public const int IsleCount = 4;

        static readonly IsleInfo[] Infos =
        {
            new IsleInfo { Id = 0, Landings = "GFGGGRGGGG", HeartHp = 3200, DefensePct = 55, Name = "Driftwood Cove", Band = "Shore", BandNumber = 1, LootAmber = 400, LootShards = 30,
                Blurb = "Peck Towers and a hedge ring. Two beaches." },
            new IsleInfo { Id = 1, Landings = "FFRFFRFFFGG", HeartHp = 4500, DefensePct = 75, Name = "Coral Shallows", Band = "Shore", BandNumber = 2, LootAmber = 550, LootShards = 40,
                Blurb = "Fan Spitters punish raptor swarms. South and east beaches." },
            new IsleInfo { Id = 2, Landings = "RRGGGGGGFFF", HeartHp = 6000, DefensePct = 90, Name = "Pinecrest Ridge", Band = "Ridge", BandNumber = 1, LootAmber = 800, LootShards = 60,
                Blurb = "A rock ridge with three passes. Boulder Nests hunt tanks." },
            new IsleInfo { Id = 3, Landings = "FRFRRFRFFRRRGGF", HeartHp = 7000, DefensePct = 100, Name = "Ember Caldera", Band = "Caldera", BandNumber = 1, LootAmber = 1200, LootShards = 90,
                Blurb = "A walled crater with every defense. Beaches on all sides." },
        };

        public static IsleInfo InfoOf(int id) { return Infos[id]; }

        /// <summary>The four fixed enemy isles of M2, by id (0..3). The home roost is never a battle map.</summary>
        public static IsleLayout ById(int id)
        {
            switch (id)
            {
                case 0: return new IsleLayout(Infos[0], DriftwoodCoveRows);
                case 1: return new IsleLayout(Infos[1], CoralShallowsRows);
                case 2: return new IsleLayout(Infos[2], PinecrestRidgeRows);
                case 3: return new IsleLayout(Infos[3], EmberCalderaRows);
                default: throw new ArgumentOutOfRangeException("id");
            }
        }

        /// <summary>A hand-written test isle (EditMode tests only; never a raid target in the game).</summary>
        public static IsleLayout Custom(string name, string[] rowsNorthToSouth, int heartHp)
        {
            return new IsleLayout(new IsleInfo { Id = -1, Name = name, Band = "Test", BandNumber = 0, HeartHp = heartHp }, rowsNorthToSouth);
        }

        public static IsleLayout DriftwoodCove() { return ById(0); }
        public static IsleLayout CoralShallows() { return ById(1); }
        public static IsleLayout PinecrestRidge() { return ById(2); }
        public static IsleLayout EmberCaldera() { return ById(3); }
    }

    public struct Int2
    {
        public int X, Y;
        public Int2(int x, int y) { X = x; Y = y; }
        public override string ToString() { return "(" + X + "," + Y + ")"; }
    }

    public struct Fnv64
    {
        ulong _h;
        bool _init;
        public ulong Value { get { return _init ? _h : 14695981039346656037UL; } }
        public void Add(int v)
        {
            if (!_init) { _h = 14695981039346656037UL; _init = true; }
            unchecked
            {
                for (int i = 0; i < 4; i++)
                {
                    _h ^= (byte)(v >> (i * 8));
                    _h *= 1099511628211UL;
                }
            }
        }
        public void Add(long v) { Add((int)v); Add((int)(v >> 32)); }
    }
}
