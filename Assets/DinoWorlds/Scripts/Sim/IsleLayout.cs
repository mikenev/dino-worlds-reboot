using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    public enum TileKind : byte { Water, Sand, Grass, Rock }

    public enum StructureKind : byte { RoostHeart, PeckTower, SpikeHedge }

    public struct StructureDef
    {
        public int Id;
        public StructureKind Kind;
        public int X, Y;      // bottom-left tile
        public int Size;      // footprint is Size x Size tiles
    }

    /// <summary>
    /// A fixed, hand-designed enemy isle. The layout (terrain, structures, shore slots) never changes;
    /// only cosmetic scenery in the view layer may vary.
    /// </summary>
    public sealed class IsleLayout
    {
        public readonly string Name;
        public readonly int Width, Height;
        public readonly TileKind[] Tiles;
        public readonly StructureDef[] Structures;
        public readonly Int2[] ShoreSlots;

        IsleLayout(string name, string[] rowsNorthToSouth)
        {
            Name = name;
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
            // Stable ids: heart first, then towers, then hedges, each in scan order.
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
        }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
        public TileKind At(int x, int y) { return Tiles[y * Width + x]; }

        public int SlotIndexAt(int x, int y)
        {
            for (int i = 0; i < ShoreSlots.Length; i++) if (ShoreSlots[i].X == x && ShoreSlots[i].Y == y) return i;
            return -1;
        }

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
        //         T Peck Tower, H Spike Hedge, R Roost Heart (2x2). North is the top row.
        static readonly string[] SunscaleCoveRows =
        {
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~,,,,,,,,,,,,,,~~~~~~~~",
            "~~~~~~~,,,,,,,,,,,,,,,,,,,,~~~~~",
            "~~~~~,,,,,,,,,,,,,,,,,,,,,,,,~~~",
            "~~~~,,,,,##,,,,,,T,,,,,,,,,,,,~~",
            "~~~,,,,,,##,,,,HHHHHHHHH,,,T,,~~",
            "~~~.,,,,,,,,,,,H,,,,,,,H,,,,,,~~",
            "~~s.,,,,,,,,,T,H,,,RR,,H,,,,,,~~",
            "~~..,,,,,,,,,,,,,,,RR,,H,,,,,,~~",
            "~~s.,,,,,,,,,,,H,,,,,,,H,T,,,,~~",
            "~~..,,,,#,,,,,,HHHH,,HHH,,,,,,~~",
            "~~s.,,,,#,,,,,,,,,,,,,,,,,,,,,~~",
            "~~..,,,,,,,,,T,,,,,,,,,,,,#,,,~~",
            "~~~.,,,,,,,,,,,,,HHHHHH,,,#,,,~~",
            "~~~.,,,,,,##,,,,,,,,,,,,,,,,,~~~",
            "~~~~.,,,,,,,,,,,,,,,T,,,,,,,,~~~",
            "~~~~.,,,,,,,,,,,,,,,,,,,,,,,.~~~",
            "~~~~~..,,,,,,,,,,,,,,,,,,,,..~~~",
            "~~~~~~......................~~~~",
            "~~~~~~.s..s..s..s..s..s..s..~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
            "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        };

        /// <summary>M1's single fixed enemy isle.</summary>
        public static IsleLayout SunscaleCove() { return new IsleLayout("Sunscale Cove", SunscaleCoveRows); }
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
