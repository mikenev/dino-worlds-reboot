using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    /// <summary>
    /// Player-facing readings of a layout and a finished battle (M3 goals 2 and 3): which shores are safe landings,
    /// what each defense threatens, and why a raid was lost. Pure functions of sim state; never feed back into it.
    /// </summary>
    public static class Insight
    {
        public enum Landing : byte { Good, Fair, Risky }

        public struct SlotThreat
        {
            public int Slot;
            public int Peck, Fan, Boulder;           // distinct defenses covering the approach (landing + first tiles walked)
            public int Total { get { return Peck + Fan + Boulder; } }
            public int Exposure;                     // sum over the walk to the Heart of defenses covering each tile
            public int PathTiles;                    // walk length to the Roost Heart
            public int HeartTiles { get { return PathTiles; } }
            public Landing Rating;                   // measured survival grade (IsleInfo.Landings), else relative exposure
        }

        public const int ApproachTiles = 8;        // "where you land" = the landing tile and the first tiles walked

        public static bool Covers(StructureDef d, int x, int y, int margin)
        {
            var ds = Rules.Defense(d.Kind);
            long cx = d.X * 1000 + d.Size * 500, cy = d.Y * 1000 + d.Size * 500;
            long dx = x - cx, dy = y - cy;
            long r = ds.Range + margin;
            return dx * dx + dy * dy <= r * r;
        }

        static readonly Dictionary<ulong, SlotThreat[]> _cache = new Dictionary<ulong, SlotThreat[]>();

        public static SlotThreat AtSlot(IsleLayout isle, int slot) { return AllSlots(isle)[slot]; }

        /// <summary>Every shore of an isle, rated by how much fire a heart-bound walk from it takes (cached per layout).</summary>
        public static SlotThreat[] AllSlots(IsleLayout isle)
        {
            ulong key = isle.LayoutHash();
            SlotThreat[] a;
            if (_cache.TryGetValue(key, out a)) return a;
            a = new SlotThreat[isle.ShoreSlots.Length];
            var path = new List<int>();
            for (int i = 0; i < a.Length; i++)
            {
                var b = new Battle(isle, Presets.Make(i, "V"), Roster.Starter());
                var p = isle.ShoreSlots[i];
                int start = p.Y * isle.Width + p.X;
                b.PathToHeart(start, path);
                path.Insert(0, start);
                var t = new SlotThreat { Slot = i, PathTiles = path.Count };
                var seen = new HashSet<int>();
                for (int k = 0; k < path.Count; k++)
                {
                    int x = (path[k] % isle.Width) * 1000 + 500, y = (path[k] / isle.Width) * 1000 + 500;
                    foreach (var d in isle.Structures)
                    {
                        if (!Rules.IsDefense(d.Kind) || !Covers(d, x, y, 0)) continue;
                        t.Exposure++;
                        if (k <= ApproachTiles && seen.Add(d.Id))
                        {
                            if (d.Kind == StructureKind.PeckTower) t.Peck++;
                            else if (d.Kind == StructureKind.FanSpitter) t.Fan++;
                            else t.Boulder++;
                        }
                    }
                }
                a[i] = t;
            }
            int min = int.MaxValue, max = int.MinValue;
            foreach (var t in a) { min = Math.Min(min, t.Exposure); max = Math.Max(max, t.Exposure); }
            for (int i = 0; i < a.Length; i++)
            {
                int e = a[i].Exposure;
                string m = isle.Info.Landings;
                if (m != null && m.Length == a.Length)
                    a[i].Rating = m[i] == 'G' ? Landing.Good : m[i] == 'R' ? Landing.Risky : Landing.Fair;
                else
                    a[i].Rating = max == min || e * 3 <= min * 2 + max ? Landing.Good : e * 3 >= min + max * 2 ? Landing.Risky : Landing.Fair;
            }
            _cache[key] = a;
            return a;
        }

        /// <summary>Short threat line for a defense (deploy-screen labels).</summary>
        public static string ThreatLine(StructureKind k)
        {
            switch (k)
            {
                case StructureKind.PeckTower: return "PECK TOWER \u00b7 pecks one dino \u00b7 " + Tiles(Rules.Defense(k).Range) + " tiles";
                case StructureKind.FanSpitter: return "FAN SPITTER \u00b7 splashes raptor packs \u00b7 " + Tiles(Rules.Defense(k).Range) + " tiles";
                case StructureKind.BoulderNest: return "BOULDER NEST \u00b7 lobs at tanks \u00b7 " + Tiles(Rules.Defense(k).MinRange) + "-" + Tiles(Rules.Defense(k).Range) + " tiles";
                case StructureKind.SpikeHedge: return "SPIKE HEDGE \u00b7 pricks dinos that chew through";
                default: return "ROOST HEART \u00b7 smash it to win";
            }
        }

        static string Tiles(int milli) { int t = (milli + 50) / 100; return (t / 10) + (t % 10 != 0 ? "." + t % 10 : ""); }

        public static string Plural(int n, string one) { return n == 1 ? "a " + one : n + " " + one + "s"; }

        public static string DescribeCover(int peck, int fan, int boulder)
        {
            var parts = new List<string>();
            if (peck > 0) parts.Add(Plural(peck, "Peck Tower"));
            if (fan > 0) parts.Add(Plural(fan, "Fan Spitter"));
            if (boulder > 0) parts.Add(Plural(boulder, "Boulder Nest"));
            if (parts.Count == 0) return "no defenses";
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.GetRange(0, parts.Count - 1).ToArray()) + " and " + parts[parts.Count - 1];
        }

        public struct LossReport
        {
            public string Reason, Tip;
            public int Craft;               // craft the reason is about (-1 none), 0-based
        }

        /// <summary>Why a finished raid was lost, plus one tip. Win: empty report.</summary>
        public static LossReport Explain(Battle b)
        {
            var r = new LossReport { Craft = -1 };
            if (!b.Finished || b.Outcome == Outcome.Win) return r;
            int heartPct = b.Heart.MaxHp > 0 ? (b.Heart.Hp * 100 + b.Heart.MaxHp - 1) / b.Heart.MaxHp : 0;
            int alive = 0; foreach (var u in b.Units) if (u.Alive) alive++;

            if (b.Outcome == Outcome.LoseTimeUp)
            {
                r.Reason = "Ran out of time: the Roost Heart still had " + heartPct + "% left.";
                r.Tip = alive * 2 >= b.Units.Count
                    ? "Your flock was alive but slow. Tap the Roost Heart mid-raid to Rally the flock onto it."
                    : "Bring more Velociraptors for damage, and Rally onto the Heart once the towers near it fall.";
                return r;
            }
            if (b.Outcome == Outcome.LoseStalled)
            {
                r.Reason = "Your flock stopped making progress for " + Rules.StallTicks / Rules.TickHz + " s.";
                r.Tip = "Land closer to the Roost Heart, or tap a building to Rally the flock onto it.";
                return r;
            }

            // wiped out: was it the landing? find the craft that lost the most dinos soon after landing
            int worst = -1, worstQuick = 0;
            for (int c = 0; c < b.Plan.Crafts.Count; c++)
            {
                int quick = 0, n = 0;
                foreach (var u in b.Units)
                {
                    if (u.Craft != c) continue;
                    n++;
                    if (!u.Alive && u.Spawned && u.DeathTick - u.SpawnTick <= QuickDeathTicks) quick++;
                }
                if (n > 0 && quick * 2 >= n && quick > worstQuick) { worst = c; worstQuick = quick; }
            }
            if (worst >= 0)
            {
                var t = AtSlot(b.Isle, b.Plan.Crafts[worst].Slot);
                if (t.Total >= 2 || t.Rating == Landing.Risky && t.Total >= 1)
                {
                    r.Craft = worst;
                    r.Reason = "Your craft at shore " + b.Isle.ShoreNumber(b.Plan.Crafts[worst].Slot) + " landed into " + DescribeCover(t.Peck, t.Fan, t.Boulder) + ".";
                    r.Tip = "Pick a green landing ring: dinos landed there survive best. Red rings lose the most dinos early.";
                    return r;
                }
            }

            // otherwise: which kind of defense did the most work
            var kills = new int[5];
            int dead = 0;
            foreach (var u in b.Units)
            {
                if (u.Alive || !u.Spawned) continue;
                dead++;
                if (u.KilledBy >= 0) kills[(int)b.Structures[u.KilledBy].Def.Kind]++;
            }
            int top = 1;
            for (int k = 1; k < kills.Length; k++) if (kills[k] > kills[top]) top = k;
            var kind = (StructureKind)top;
            r.Reason = PluralName(kind) + " knocked out " + kills[top] + " of your " + b.Units.Count + " dinos.";
            r.Tip = TipFor(kind);
            return r;
        }

        public const int QuickDeathTicks = 20 * Rules.TickHz;

        static string PluralName(StructureKind k)
        {
            switch (k)
            {
                case StructureKind.PeckTower: return "Peck Towers";
                case StructureKind.FanSpitter: return "Fan Spitters";
                case StructureKind.BoulderNest: return "Boulder Nests";
                default: return "Spike Hedges";
            }
        }

        public static string TipFor(StructureKind k)
        {
            switch (k)
            {
                case StructureKind.PeckTower: return "Peck Towers hit one dino at a time: lead with Ankylosaurs to soak the pecks.";
                case StructureKind.FanSpitter: return "Fan Spitters splash raptor packs: mix in tanks, or land away from them.";
                case StructureKind.BoulderNest: return "Boulder Nests can't hit point-blank: rush them with raptors, or Rally onto them.";
                default: return "Hedges prick dinos that chew through: Rally onto a building past the gap instead.";
            }
        }
    }
}
