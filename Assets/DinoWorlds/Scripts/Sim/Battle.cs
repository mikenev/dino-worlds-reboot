using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    public enum Outcome : byte { Running, Win, LoseWipedOut, LoseTimeUp }

    public sealed class Craft
    {
        public int Slot;                                   // index into IsleLayout.ShoreSlots
        public readonly List<DinoKind> Load = new List<DinoKind>();
        public Craft Clone() { var c = new Craft { Slot = Slot }; c.Load.AddRange(Load); return c; }
    }

    /// <summary>The player's pre-raid plan: where craft land and who rides in each.</summary>
    public sealed class Deployment
    {
        public readonly List<Craft> Crafts = new List<Craft>();

        public int Population { get { int n = 0; foreach (var c in Crafts) n += c.Load.Count; return n; } }

        public Deployment Clone() { var d = new Deployment(); foreach (var c in Crafts) d.Crafts.Add(c.Clone()); return d; }

        public int CraftAt(int slot) { for (int i = 0; i < Crafts.Count; i++) if (Crafts[i].Slot == slot) return i; return -1; }

        public bool TryPlaceCraft(IsleLayout isle, int slot)
        {
            if (slot < 0 || slot >= isle.ShoreSlots.Length || CraftAt(slot) >= 0 || Crafts.Count >= Rules.MaxCraft) return false;
            Crafts.Add(new Craft { Slot = slot });
            return true;
        }

        public bool TryAddDino(int craft, DinoKind kind)
        {
            if (craft < 0 || craft >= Crafts.Count) return false;
            if (Crafts[craft].Load.Count >= Rules.CraftCapacity || Population >= Rules.PopulationCap) return false;
            Crafts[craft].Load.Add(kind);
            return true;
        }

        public bool TryRemoveLastDino(int craft)
        {
            if (craft < 0 || craft >= Crafts.Count || Crafts[craft].Load.Count == 0) return false;
            Crafts[craft].Load.RemoveAt(Crafts[craft].Load.Count - 1);
            return true;
        }

        /// <summary>Remove the last dino of the given kind from a craft (the tray's minus button).</summary>
        public bool TryRemoveKind(int craft, DinoKind kind)
        {
            if (craft < 0 || craft >= Crafts.Count) return false;
            var load = Crafts[craft].Load;
            for (int i = load.Count - 1; i >= 0; i--)
                if (load[i] == kind) { load.RemoveAt(i); return true; }
            return false;
        }

        public int Count(DinoKind kind) { int n = 0; foreach (var c in Crafts) foreach (var k in c.Load) if (k == kind) n++; return n; }

        public bool TryRemoveCraft(int craft)
        {
            if (craft < 0 || craft >= Crafts.Count) return false;
            Crafts.RemoveAt(craft);
            return true;
        }

        public bool IsValid(IsleLayout isle)
        {
            if (Crafts.Count == 0 || Crafts.Count > Rules.MaxCraft || Population == 0 || Population > Rules.PopulationCap) return false;
            for (int i = 0; i < Crafts.Count; i++)
            {
                var c = Crafts[i];
                if (c.Slot < 0 || c.Slot >= isle.ShoreSlots.Length || c.Load.Count == 0 || c.Load.Count > Rules.CraftCapacity) return false;
                for (int j = 0; j < i; j++) if (Crafts[j].Slot == c.Slot) return false;
            }
            return true;
        }

        public string Describe()
        {
            var parts = new List<string>();
            foreach (var c in Crafts)
            {
                var s = "slot" + c.Slot + ":";
                foreach (var k in c.Load) s += k == DinoKind.Velociraptor ? "V" : "A";
                parts.Add(s);
            }
            return string.Join(" ", parts.ToArray());
        }
    }

    public sealed class Unit
    {
        public int Id;
        public DinoKind Kind;
        public int Hp, MaxHp;
        public int X, Y;               // milli-tiles
        public int Tile;               // last reached tile index
        public readonly List<int> Path = new List<int>();
        public int PathIdx;
        public int SegProg;
        public int Target = -1;        // structure id
        public int Cooldown;
        public int SpawnTick;
        public bool Spawned, Alive;
        public int RepathWait;
        public int Facing;             // 0..7, cosmetic hint for the view
    }

    public sealed class StructureState
    {
        public StructureDef Def;
        public int Hp, MaxHp;
        public int Cooldown;
        public bool Alive { get { return Hp > 0; } }
        public int CenterX { get { return Def.X * 1000 + Def.Size * 500; } }
        public int CenterY { get { return Def.Y * 1000 + Def.Size * 500; } }
    }

    public enum SimEventType : byte { DinoStrike, TowerShot, HedgePrick, StructureDown, DinoDown, DinoLanded }

    public struct SimEvent
    {
        public SimEventType Type;
        public int Source, Target;     // ids (unit or structure, by type)
        public int Ax, Ay, Bx, By;     // milli-tiles
    }

    /// <summary>
    /// The autonomous fight. Integer-only, fixed-tick, stable iteration order (by id): the same
    /// layout + deployment always produce the same tick-by-tick state.
    /// </summary>
    public sealed class Battle
    {
        public readonly IsleLayout Isle;
        public readonly Deployment Plan;
        public readonly List<Unit> Units = new List<Unit>();
        public readonly StructureState[] Structures;
        public readonly List<SimEvent> Events = new List<SimEvent>();   // events of the latest tick
        public int Tick { get; private set; }
        public Outcome Outcome { get; private set; }
        public int HeartId { get; private set; }

        readonly int[] _tileStructure;
        readonly Pathfinder _pf;
        readonly Func<int, bool> _blocked;
        readonly Func<int, int> _penalty;

        public Battle(IsleLayout isle, Deployment plan)
        {
            if (!plan.IsValid(isle)) throw new ArgumentException("Invalid deployment: " + plan.Describe());
            Isle = isle;
            Plan = plan.Clone();
            _pf = new Pathfinder(isle.Width, isle.Height);
            _tileStructure = new int[isle.Width * isle.Height];
            for (int i = 0; i < _tileStructure.Length; i++) _tileStructure[i] = -1;
            Structures = new StructureState[isle.Structures.Length];
            for (int i = 0; i < Structures.Length; i++)
            {
                var d = isle.Structures[i];
                int hp = Rules.StructureHp(d.Kind);
                Structures[i] = new StructureState { Def = d, Hp = hp, MaxHp = hp, Cooldown = 0 };
                if (d.Kind == StructureKind.RoostHeart) HeartId = i;
                for (int y = d.Y; y < d.Y + d.Size; y++)
                    for (int x = d.X; x < d.X + d.Size; x++)
                        _tileStructure[y * isle.Width + x] = i;
            }
            _blocked = IsBlocked;
            _penalty = Penalty;

            int id = 0;
            for (int c = 0; c < Plan.Crafts.Count; c++)
            {
                var craft = Plan.Crafts[c];
                var slot = isle.ShoreSlots[craft.Slot];
                for (int j = 0; j < craft.Load.Count; j++)
                {
                    var st = Rules.Stats(craft.Load[j]);
                    Units.Add(new Unit
                    {
                        Id = id++, Kind = craft.Load[j], Hp = st.Hp, MaxHp = st.Hp,
                        X = slot.X * 1000 + 500, Y = slot.Y * 1000 + 500, Tile = slot.Y * isle.Width + slot.X,
                        SpawnTick = Rules.LandingDelayTicks + j * Rules.StaggerTicks,
                    });
                }
            }
        }

        public StructureState Heart { get { return Structures[HeartId]; } }
        public bool Finished { get { return Outcome != Outcome.Running; } }
        public float Seconds { get { return Tick / (float)Rules.TickHz; } }

        bool IsBlocked(int i)
        {
            var t = Isle.Tiles[i];
            if (t == TileKind.Water || t == TileKind.Rock) return true;
            int s = _tileStructure[i];
            return s >= 0 && Structures[s].Alive && Structures[s].Def.Kind != StructureKind.SpikeHedge;
        }

        int Penalty(int i)
        {
            int s = _tileStructure[i];
            return (s >= 0 && Structures[s].Alive && Structures[s].Def.Kind == StructureKind.SpikeHedge) ? Rules.HedgePathPenalty : 0;
        }

        int HedgeAt(int i)
        {
            int s = _tileStructure[i];
            return (s >= 0 && Structures[s].Alive && Structures[s].Def.Kind == StructureKind.SpikeHedge) ? s : -1;
        }

        public void Step()
        {
            if (Finished) return;
            Events.Clear();
            Tick++;

            for (int u = 0; u < Units.Count; u++)
            {
                var unit = Units[u];
                if (!unit.Spawned && Tick >= unit.SpawnTick)
                {
                    unit.Spawned = true; unit.Alive = true;
                    Events.Add(new SimEvent { Type = SimEventType.DinoLanded, Source = unit.Id, Ax = unit.X, Ay = unit.Y });
                }
            }

            for (int u = 0; u < Units.Count; u++)
            {
                var unit = Units[u];
                if (unit.Alive) StepUnit(unit);
            }

            for (int s = 0; s < Structures.Length; s++)
            {
                var st = Structures[s];
                if (st.Def.Kind != StructureKind.PeckTower || !st.Alive) continue;
                if (st.Cooldown > 0) { st.Cooldown--; continue; }
                Unit best = null; long bestD = long.MaxValue;
                for (int u = 0; u < Units.Count; u++)
                {
                    var unit = Units[u];
                    if (!unit.Alive) continue;
                    long dx = unit.X - st.CenterX, dy = unit.Y - st.CenterY;
                    long d2 = dx * dx + dy * dy;
                    if (d2 <= Rules.TowerRangeSq && d2 < bestD) { bestD = d2; best = unit; }
                }
                if (best == null) continue;
                st.Cooldown = Rules.TowerCooldown;
                Events.Add(new SimEvent { Type = SimEventType.TowerShot, Source = s, Target = best.Id, Ax = st.CenterX, Ay = st.CenterY, Bx = best.X, By = best.Y });
                DamageUnit(best, Rules.TowerDamage);
            }

            if (!Heart.Alive) Outcome = Outcome.Win;
            else
            {
                bool anyLeft = false;
                for (int u = 0; u < Units.Count; u++) if (!Units[u].Spawned || Units[u].Alive) { anyLeft = true; break; }
                if (!anyLeft) Outcome = Outcome.LoseWipedOut;
                else if (Tick >= Rules.MaxRaidTicks) Outcome = Outcome.LoseTimeUp;
            }
        }

        public void RunToEnd() { while (!Finished) Step(); }

        void DamageUnit(Unit unit, int dmg)
        {
            unit.Hp -= dmg;
            if (unit.Hp <= 0 && unit.Alive)
            {
                unit.Hp = 0; unit.Alive = false;
                Events.Add(new SimEvent { Type = SimEventType.DinoDown, Source = unit.Id, Ax = unit.X, Ay = unit.Y });
            }
        }

        void DamageStructure(int s, int dmg)
        {
            var st = Structures[s];
            if (!st.Alive) return;
            st.Hp -= dmg;
            if (st.Hp <= 0)
            {
                st.Hp = 0;
                Events.Add(new SimEvent { Type = SimEventType.StructureDown, Source = s, Ax = st.CenterX, Ay = st.CenterY });
            }
        }

        int ChooseTarget(Unit unit)
        {
            int best = -1; long bestD = long.MaxValue;
            bool wantTower = unit.Kind == DinoKind.Ankylosaurus;
            for (int pass = 0; pass < 2 && best < 0; pass++)
            {
                for (int s = 0; s < Structures.Length; s++)
                {
                    var st = Structures[s];
                    if (!st.Alive || st.Def.Kind == StructureKind.SpikeHedge) continue;
                    if (pass == 0 && wantTower && st.Def.Kind != StructureKind.PeckTower) continue;
                    long dx = unit.X - st.CenterX, dy = unit.Y - st.CenterY;
                    long d2 = dx * dx + dy * dy;
                    if (d2 < bestD) { bestD = d2; best = s; }
                }
                if (!wantTower) break;
            }
            return best;
        }

        bool IsGoalFor(int tile, int s)
        {
            if (IsBlocked(tile) || HedgeAt(tile) >= 0) return false;
            var d = Structures[s].Def;
            int x = tile % Isle.Width, y = tile / Isle.Width;
            int dx = x < d.X ? d.X - x : (x >= d.X + d.Size ? x - (d.X + d.Size - 1) : 0);
            int dy = y < d.Y ? d.Y - y : (y >= d.Y + d.Size ? y - (d.Y + d.Size - 1) : 0);
            return Math.Max(dx, dy) == 1;
        }

        void Retarget(Unit unit)
        {
            unit.Target = ChooseTarget(unit);
            unit.Path.Clear(); unit.PathIdx = 0;
            if (unit.Target < 0) return;
            int target = unit.Target;
            bool ok = _pf.Find(unit.Tile, _blocked, _penalty, t => IsGoalFor(t, target), unit.Path);
            if (!ok) { unit.Target = -1; unit.RepathWait = 10; }
            // snap back onto the tile centre we are leaving from
            unit.SegProg = 0;
            unit.X = (unit.Tile % Isle.Width) * 1000 + 500;
            unit.Y = (unit.Tile / Isle.Width) * 1000 + 500;
        }

        void StepUnit(Unit unit)
        {
            if (unit.Cooldown > 0) unit.Cooldown--;
            if (unit.Target < 0 || !Structures[unit.Target].Alive)
            {
                if (unit.RepathWait > 0) { unit.RepathWait--; return; }
                Retarget(unit);
                if (unit.Target < 0) return;
            }
            var stats = Rules.Stats(unit.Kind);

            if (unit.PathIdx < unit.Path.Count)
            {
                int next = unit.Path[unit.PathIdx];
                int hedge = HedgeAt(next);
                int nx = (next % Isle.Width) * 1000 + 500, ny = (next / Isle.Width) * 1000 + 500;
                int cx = (unit.Tile % Isle.Width) * 1000 + 500, cy = (unit.Tile / Isle.Width) * 1000 + 500;
                unit.Facing = FacingOf(nx - cx, ny - cy);
                if (hedge >= 0)
                {
                    if (unit.Cooldown == 0)
                    {
                        unit.Cooldown = stats.Cooldown;
                        var h = Structures[hedge];
                        Events.Add(new SimEvent { Type = SimEventType.HedgePrick, Source = unit.Id, Target = hedge, Ax = unit.X, Ay = unit.Y, Bx = h.CenterX, By = h.CenterY });
                        DamageStructure(hedge, stats.Damage);
                        DamageUnit(unit, Rules.HedgeThorns);
                    }
                    return;
                }
                int segLen = (nx != cx && ny != cy) ? 1414 : 1000;
                unit.SegProg += stats.Speed;
                if (unit.SegProg >= segLen)
                {
                    unit.SegProg -= segLen;
                    unit.Tile = next;
                    unit.PathIdx++;
                    if (unit.PathIdx >= unit.Path.Count) unit.SegProg = 0;
                    else if (HedgeAt(unit.Path[unit.PathIdx]) >= 0) unit.SegProg = 0;
                    if (unit.PathIdx < unit.Path.Count && unit.SegProg > 0)
                    {
                        // carry leftover progress into the next segment
                        int n2 = unit.Path[unit.PathIdx];
                        int n2x = (n2 % Isle.Width) * 1000 + 500, n2y = (n2 / Isle.Width) * 1000 + 500;
                        int len2 = (n2x != nx && n2y != ny) ? 1414 : 1000;
                        if (unit.SegProg >= len2) unit.SegProg = len2 - 1;
                        unit.X = nx + (int)((long)(n2x - nx) * unit.SegProg / len2);
                        unit.Y = ny + (int)((long)(n2y - ny) * unit.SegProg / len2);
                        return;
                    }
                    unit.X = nx; unit.Y = ny;
                }
                else
                {
                    unit.X = cx + (int)((long)(nx - cx) * unit.SegProg / segLen);
                    unit.Y = cy + (int)((long)(ny - cy) * unit.SegProg / segLen);
                }
                return;
            }

            // arrived next to the target
            var tgt = Structures[unit.Target];
            unit.Facing = FacingOf(tgt.CenterX - unit.X, tgt.CenterY - unit.Y);
            if (unit.Cooldown == 0)
            {
                unit.Cooldown = stats.Cooldown;
                Events.Add(new SimEvent { Type = SimEventType.DinoStrike, Source = unit.Id, Target = unit.Target, Ax = unit.X, Ay = unit.Y, Bx = tgt.CenterX, By = tgt.CenterY });
                DamageStructure(unit.Target, stats.Damage * stats.StructureDamagePct / 100);
            }
        }

        static int FacingOf(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return 0;
            int sx = Math.Sign(dx), sy = Math.Sign(dy);
            long ax = Math.Abs((long)dx), ay = Math.Abs((long)dy);
            if (ax * 5 < ay * 2) sx = 0; else if (ay * 5 < ax * 2) sy = 0;
            // 0=N 1=NE 2=E 3=SE 4=S 5=SW 6=W 7=NW
            if (sx == 0) return sy > 0 ? 0 : 4;
            if (sy == 0) return sx > 0 ? 2 : 6;
            if (sx > 0) return sy > 0 ? 1 : 3;
            return sy > 0 ? 7 : 5;
        }

        /// <summary>Hash of the full simulation state; equal hashes mean identical battles.</summary>
        public ulong StateHash()
        {
            var h = new Fnv64();
            h.Add(Tick); h.Add((int)Outcome);
            foreach (var u in Units)
            {
                h.Add(u.Id); h.Add((int)u.Kind); h.Add(u.Hp); h.Add(u.X); h.Add(u.Y); h.Add(u.Tile);
                h.Add(u.Target); h.Add(u.PathIdx); h.Add(u.SegProg); h.Add(u.Cooldown); h.Add(u.Alive ? 1 : 0); h.Add(u.Spawned ? 1 : 0);
            }
            foreach (var s in Structures) { h.Add(s.Hp); h.Add(s.Cooldown); }
            return h.Value;
        }

        public int StructuresDestroyed(bool includeHedges)
        {
            int n = 0;
            foreach (var s in Structures) if (!s.Alive && (includeHedges || s.Def.Kind != StructureKind.SpikeHedge)) n++;
            return n;
        }

        public int DinosAlive { get { int n = 0; foreach (var u in Units) if (u.Alive || !u.Spawned) n++; return n; } }
    }
}
