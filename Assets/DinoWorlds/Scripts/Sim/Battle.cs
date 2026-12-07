using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    public enum Outcome : byte { Running, Win, LoseWipedOut, LoseTimeUp, LoseStalled }

    /// <summary>Which species the player can field and at what level, plus the flock space cap (from the roost).</summary>
    public sealed class Roster
    {
        public readonly bool[] Unlocked = new bool[Rules.SpeciesCount];
        public readonly int[] Level = new int[Rules.SpeciesCount];
        public int PopulationCap;

        public Roster() { for (int i = 0; i < Level.Length; i++) Level[i] = 1; PopulationCap = Rules.StarterPopulationCap; }

        /// <summary>A new roost: Velociraptor and Ankylosaurus at level 1, 12 flock space.</summary>
        public static Roster Starter()
        {
            var r = new Roster();
            r.Unlocked[(int)DinoKind.Velociraptor] = true;
            r.Unlocked[(int)DinoKind.Ankylosaurus] = true;
            return r;
        }

        /// <summary>Every species at one level (tests, QA presets).</summary>
        public static Roster All(int level = 1, int cap = Rules.MaxPopulationCap)
        {
            var r = new Roster { PopulationCap = cap };
            for (int i = 0; i < Rules.SpeciesCount; i++) { r.Unlocked[i] = true; r.Level[i] = level; }
            return r;
        }

        /// <summary>What a roost with this Hatchery level fields, every species at one level (QA presets, tests).</summary>
        public static Roster ForHatchery(int hatchery, int level)
        {
            var r = new Roster { PopulationCap = Rules.StarterPopulationCap + 2 * (hatchery - 1) };
            for (int i = 0; i < Rules.SpeciesCount; i++) { r.Unlocked[i] = Roost.HatcheryLevelFor((DinoKind)i) <= hatchery; r.Level[i] = level; }
            return r;
        }

        public bool Has(DinoKind k) { return Unlocked[(int)k]; }
        public int LevelOf(DinoKind k) { return Level[(int)k]; }

        public Roster Clone()
        {
            var r = new Roster { PopulationCap = PopulationCap };
            Array.Copy(Unlocked, r.Unlocked, Unlocked.Length);
            Array.Copy(Level, r.Level, Level.Length);
            return r;
        }
    }

    public sealed class Craft
    {
        public int Slot;                                   // index into IsleLayout.ShoreSlots
        public readonly List<DinoKind> Load = new List<DinoKind>();
        public Craft Clone() { var c = new Craft { Slot = Slot }; c.Load.AddRange(Load); return c; }
        public int Space { get { int n = 0; foreach (var k in Load) n += Rules.Space(k); return n; } }
    }

    /// <summary>The player's pre-raid plan: where craft land and who rides in each.</summary>
    public sealed class Deployment
    {
        public readonly List<Craft> Crafts = new List<Craft>();

        /// <summary>Number of dinos.</summary>
        public int Population { get { int n = 0; foreach (var c in Crafts) n += c.Load.Count; return n; } }

        /// <summary>Flock space used (Velociraptor 1, Ankylosaurus 2, Dilophosaurus 2, Tyrannosaurus 4).</summary>
        public int Space { get { int n = 0; foreach (var c in Crafts) n += c.Space; return n; } }

        public Deployment Clone() { var d = new Deployment(); foreach (var c in Crafts) d.Crafts.Add(c.Clone()); return d; }

        public int CraftAt(int slot) { for (int i = 0; i < Crafts.Count; i++) if (Crafts[i].Slot == slot) return i; return -1; }

        public bool TryPlaceCraft(IsleLayout isle, int slot)
        {
            if (slot < 0 || slot >= isle.ShoreSlots.Length || CraftAt(slot) >= 0 || Crafts.Count >= Rules.MaxCraft) return false;
            Crafts.Add(new Craft { Slot = slot });
            return true;
        }

        public enum AddResult : byte { Ok, NoCraft, Locked, CraftFull, FlockFull, KindLimit }

        public AddResult CheckAdd(int craft, DinoKind kind, Roster roster)
        {
            if (craft < 0 || craft >= Crafts.Count) return AddResult.NoCraft;
            if (!roster.Has(kind)) return AddResult.Locked;
            int s = Rules.Space(kind);
            if (Crafts[craft].Space + s > Rules.CraftSpace) return AddResult.CraftFull;
            if (Space + s > roster.PopulationCap) return AddResult.FlockFull;
            if (Count(kind) >= Rules.MaxPerRaid(kind)) return AddResult.KindLimit;
            return AddResult.Ok;
        }

        public bool TryAddDino(int craft, DinoKind kind, Roster roster)
        {
            if (CheckAdd(craft, kind, roster) != AddResult.Ok) return false;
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

        public bool IsValid(IsleLayout isle, Roster roster)
        {
            if (Crafts.Count == 0 || Crafts.Count > Rules.MaxCraft || Population == 0 || Space > roster.PopulationCap) return false;
            for (int i = 0; i < Crafts.Count; i++)
            {
                var c = Crafts[i];
                if (c.Slot < 0 || c.Slot >= isle.ShoreSlots.Length || c.Load.Count == 0 || c.Space > Rules.CraftSpace) return false;
                foreach (var k in c.Load) if (!roster.Has(k)) return false;
                for (int j = 0; j < i; j++) if (Crafts[j].Slot == c.Slot) return false;
            }
            for (int k = 0; k < Rules.SpeciesCount; k++) if (Count((DinoKind)k) > Rules.MaxPerRaid((DinoKind)k)) return false;
            return true;
        }

        public string Describe()
        {
            var parts = new List<string>();
            foreach (var c in Crafts)
            {
                var s = "slot" + c.Slot + ":";
                foreach (var k in c.Load) s += Rules.Letter(k);
                parts.Add(s);
            }
            return string.Join(" ", parts.ToArray());
        }
    }

    public sealed class Unit
    {
        public int Id;
        public DinoKind Kind;
        public int Level;
        public Rules.DinoStats Stats;  // derived from Kind + Level
        public int Hp, MaxHp;
        public int X, Y;               // milli-tiles
        public int Tile;               // last reached tile index
        public readonly List<int> Path = new List<int>();
        public int PathIdx;
        public int SegProg;
        public int Target = -1;        // structure id
        public int Cooldown;
        public int SpawnTick;
        public int Craft;              // index of the craft it rode in
        public bool Spawned, Alive;
        public int RepathWait;
        public int Facing;             // 0..7, cosmetic hint for the view
        public int KilledBy = -1;      // structure id that dealt the last blow (loss reports)
        public int DeathTick;
        public bool Rallied;           // M5: inside the Rally Call (focus fire or sprint) until it ends
    }

    public sealed class StructureState
    {
        public StructureDef Def;
        public int Hp, MaxHp;
        public int Cooldown;
        public int Kills, DamageDealt;  // loss reports: which defenses did the work
        public bool Alive { get { return Hp > 0; } }
        public int CenterX { get { return Def.X * 1000 + Def.Size * 500; } }
        public int CenterY { get { return Def.Y * 1000 + Def.Size * 500; } }
    }

    /// <summary>A lobbed Boulder Nest shot in flight. It lands where its target is at impact time.</summary>
    public struct Boulder
    {
        public int Source, Target, ImpactTick, Damage;
        public int X, Y;               // last known target position
    }

    public enum SimEventType : byte { DinoStrike, TowerShot, HedgePrick, StructureDown, DinoDown, DinoLanded, DinoSpit, FanSpit, BoulderLaunch, BoulderImpact, Rally }

    public struct SimEvent
    {
        public SimEventType Type;
        public int Source, Target;     // ids (unit or structure, by type)
        public int Ax, Ay, Bx, By;     // milli-tiles
    }

    /// <summary>The one mid-battle action (M3): Rally Call pulls the whole flock onto the structure nearest a point.</summary>
    public enum InputKind : byte { Rally }

    /// <summary>Why a rally tap was refused (M4: refused taps never spend the cooldown).</summary>
    public enum RallyRefusal : byte { None, NotReady, OffLand, NoTarget, HeartGuarded }

    /// <summary>A player input, stamped with the sim tick it takes effect on. A battle is fully reproduced by
    /// (layout, deployment, roster, input log).</summary>
    public struct BattleInput
    {
        public int Tick;
        public InputKind Kind;
        public int X, Y;               // milli-tiles
        public override string ToString() { return Tick + ":R:" + X + "," + Y; }
    }

    /// <summary>Text form of an input log ("120:R:12500,8300;340:R:..."), for QA logs and replays.</summary>
    public static class InputLog
    {
        public static string Format(IList<BattleInput> inputs)
        {
            var parts = new string[inputs.Count];
            for (int i = 0; i < inputs.Count; i++) parts[i] = inputs[i].ToString();
            return string.Join(";", parts);
        }

        public static List<BattleInput> Parse(string text)
        {
            var list = new List<BattleInput>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (var part in text.Split(';'))
            {
                var f = part.Split(':');
                if (f.Length != 3 || f[1] != "R") throw new FormatException("bad input '" + part + "'");
                var xy = f[2].Split(',');
                if (xy.Length != 2) throw new FormatException("bad input '" + part + "'");
                list.Add(new BattleInput { Tick = int.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture), Kind = InputKind.Rally,
                    X = int.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), Y = int.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture) });
            }
            return list;
        }
    }

    /// <summary>
    /// The autonomous fight. Integer-only, fixed-tick, stable iteration order (by id): the same
    /// layout + deployment + roster always produce the same tick-by-tick state.
    /// </summary>
    public sealed class Battle
    {
        public readonly IsleLayout Isle;
        public readonly Deployment Plan;
        public readonly Roster Roster;
        public readonly List<Unit> Units = new List<Unit>();
        public readonly StructureState[] Structures;
        public readonly List<Boulder> Boulders = new List<Boulder>();
        public readonly List<SimEvent> Events = new List<SimEvent>();   // events of the latest tick
        public int Tick { get; private set; }
        public Outcome Outcome { get; private set; }
        public int HeartId { get; private set; }
        public int LastDamageTick { get; private set; }

        // ---- Rally Call (M3 goal 4): the only mid-battle input, recorded as a tick-stamped log
        public readonly List<BattleInput> Inputs = new List<BattleInput>();   // applied so far, in order
        readonly List<BattleInput> _replay;                                    // a log to replay (null for a live battle)
        int _replayIdx;
        public int RallyTarget { get; private set; } = -1;                     // structure the flock is pulled to
        public int RallyUntil { get; private set; }                            // rally sprint lasts until this tick
        public int RallyReadyTick { get; private set; } = Rules.LandingDelayTicks + Rules.RallyFirstTicks;
        public int RallyX { get; private set; }
        public int RallyY { get; private set; }
        public bool Replaying { get { return _replay != null; } }
        public bool RallyReady { get { return !Finished && !Replaying && Tick >= RallyReadyTick; } }
        public int RallyCooldownLeft { get { return Math.Max(0, RallyReadyTick - Tick); } }
        /// <summary>M5: a rally window is open (focus fire on RallyTarget, or a sprint around RallyX/RallyY when RallyTarget is -1).</summary>
        public bool RallyActive { get { return Tick < RallyUntil; } }
        public int RallyTicksLeft { get { return Math.Max(0, RallyUntil - Tick); } }
        public bool Rallying { get { return Tick < RallyUntil && RallyTarget >= 0 && Structures[RallyTarget].Alive; } }

        readonly int[] _tileStructure;
        readonly Pathfinder _pf;
        readonly Func<int, bool> _blocked;
        readonly Func<int, int> _penalty;
        readonly Func<int, bool> _goal;
        int _goalTarget;
        long _goalRangeSq;

        /// <summary>Replay a recorded battle: the inputs are applied on their ticks and live rallies are refused.</summary>
        public Battle(IsleLayout isle, Deployment plan, Roster roster, IList<BattleInput> replay) : this(isle, plan, roster)
        {
            _replay = new List<BattleInput>(replay);
            for (int i = 1; i < _replay.Count; i++)
                if (_replay[i].Tick <= _replay[i - 1].Tick) throw new ArgumentException("input log must be in tick order");
        }

        public Battle(IsleLayout isle, Deployment plan, Roster roster = null)
        {
            Roster = roster != null ? roster.Clone() : Roster.All();
            if (!plan.IsValid(isle, Roster)) throw new ArgumentException("Invalid deployment: " + plan.Describe());
            Isle = isle;
            Plan = plan.Clone();
            _pf = new Pathfinder(isle.Width, isle.Height);
            _tileStructure = new int[isle.Width * isle.Height];
            for (int i = 0; i < _tileStructure.Length; i++) _tileStructure[i] = -1;
            Structures = new StructureState[isle.Structures.Length];
            for (int i = 0; i < Structures.Length; i++)
            {
                var d = isle.Structures[i];
                int hp = d.Kind == StructureKind.RoostHeart && isle.Info.HeartHp > 0 ? isle.Info.HeartHp : Rules.StructureHp(d.Kind);
                Structures[i] = new StructureState { Def = d, Hp = hp, MaxHp = hp, Cooldown = 0 };
                if (d.Kind == StructureKind.RoostHeart) HeartId = i;
                for (int y = d.Y; y < d.Y + d.Size; y++)
                    for (int x = d.X; x < d.X + d.Size; x++)
                        _tileStructure[y * isle.Width + x] = i;
            }
            _blocked = IsBlocked;
            _penalty = Penalty;
            _goal = IsGoal;

            int id = 0;
            for (int c = 0; c < Plan.Crafts.Count; c++)
            {
                var craft = Plan.Crafts[c];
                var slot = isle.ShoreSlots[craft.Slot];
                for (int j = 0; j < craft.Load.Count; j++)
                {
                    var kind = craft.Load[j];
                    int lv = Roster.LevelOf(kind);
                    var st = Rules.Stats(kind, lv);
                    Units.Add(new Unit
                    {
                        Id = id++, Kind = kind, Level = lv, Stats = st, Hp = st.Hp, MaxHp = st.Hp, Craft = c,
                        X = slot.X * 1000 + 500, Y = slot.Y * 1000 + 500, Tile = slot.Y * isle.Width + slot.X,
                        SpawnTick = Rules.LandingDelayTicks + j * Rules.StaggerTicks,
                    });
                }
            }
        }

        public StructureState Heart { get { return Structures[HeartId]; } }
        public bool Finished { get { return Outcome != Outcome.Running; } }
        public float Seconds { get { return Tick / (float)Rules.TickHz; } }
        public bool IsWin { get { return Outcome == Outcome.Win; } }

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
            if (Tick == RallyUntil)
            {
                // the call is over: the rallied dinos go back to choosing their own targets
                for (int u = 0; u < Units.Count; u++)
                {
                    var ru = Units[u];
                    if (!ru.Rallied) continue;
                    ru.Rallied = false;
                    if (ru.Alive && RallyTarget >= 0 && ru.Target == RallyTarget) { ru.Target = -1; ru.RepathWait = 0; }
                }
            }
            if (_replay != null)
                while (_replayIdx < _replay.Count && _replay[_replayIdx].Tick <= Tick) ApplyInput(_replay[_replayIdx++]);
            else if (_pendingSet) { _pendingSet = false; var inp = _pending; inp.Tick = Tick; ApplyInput(inp); }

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
                if (!st.Alive || !Rules.IsDefense(st.Def.Kind)) continue;
                if (st.Cooldown > 0) { st.Cooldown--; continue; }
                switch (st.Def.Kind)
                {
                    case StructureKind.PeckTower: FirePeck(s, st); break;
                    case StructureKind.FanSpitter: FireFan(s, st); break;
                    case StructureKind.BoulderNest: FireBoulder(s, st); break;
                }
            }

            LandBoulders();

            if (!Heart.Alive) Outcome = Outcome.Win;
            else
            {
                bool anyLeft = false;
                for (int u = 0; u < Units.Count; u++) if (!Units[u].Spawned || Units[u].Alive) { anyLeft = true; break; }
                if (!anyLeft) Outcome = Outcome.LoseWipedOut;
                else if (Tick - Math.Max(LastDamageTick, Rules.LandingDelayTicks) >= Rules.StallTicks) Outcome = Outcome.LoseStalled;
                else if (Tick >= Rules.MaxRaidTicks) Outcome = Outcome.LoseTimeUp;
            }
        }

        public void RunToEnd() { while (!Finished) Step(); }

        BattleInput _pending; bool _pendingSet;

        /// <summary>Live Rally Call at a point (milli-tiles). It takes effect on the next tick and is recorded in Inputs.
        /// Refused while cooling down, before the craft land, after the end, or when replaying.</summary>
        public bool Rally(int x, int y)
        {
            if (_pendingSet || WhyNotRally(x, y) != RallyRefusal.None) return false;
            _pending = new BattleInput { Kind = InputKind.Rally, X = x, Y = y };
            _pendingSet = true;
            return true;
        }

        void ApplyInput(BattleInput inp)
        {
            if (Tick < RallyReadyTick) return;                 // a log can't cheat the cooldown
            if (TapRefusal(inp.X, inp.Y) != RallyRefusal.None) return;   // ...or rally from the sea / onto a guarded Heart
            int target = FocusAt(inp.X, inp.Y);          // -1: nothing worth focusing, rally around the point instead
            Inputs.Add(inp);
            RallyTarget = target; RallyX = inp.X; RallyY = inp.Y;
            RallyUntil = Tick + Rules.RallyTicks;
            RallyReadyTick = Tick + Rules.RallyCooldownTicks;
            int ax = target >= 0 ? Structures[target].CenterX : inp.X, ay = target >= 0 ? Structures[target].CenterY : inp.Y;
            Events.Add(new SimEvent { Type = SimEventType.Rally, Source = -1, Target = target, Ax = inp.X, Ay = inp.Y, Bx = ax, By = ay });
            long r2 = (long)Rules.RallyRangeMilli * Rules.RallyRangeMilli;
            for (int u = 0; u < Units.Count; u++)
            {
                var unit = Units[u];
                unit.Rallied = false;
                if (!unit.Alive || !unit.Spawned || Dist2(unit.X, unit.Y, ax, ay) > r2) continue;
                unit.Rallied = true;
                if (target >= 0 && unit.Target != target) { unit.Target = -1; unit.RepathWait = 0; }   // switch to the focus this tick
            }
        }

        /// <summary>Insight helper: the path a heart-bound dino would take from a tile on the untouched isle.</summary>
        public bool PathToHeart(int fromTile, List<int> path)
        {
            _goalTarget = HeartId; _goalRangeSq = 0;
            path.Clear();
            return _pf.Find(fromTile, _blocked, _penalty, _goal, path);
        }

        /// <summary>Why a live rally at (x, y) would be refused right now; None means it would be accepted.</summary>
        public RallyRefusal WhyNotRally(int x, int y)
        {
            if (!RallyReady) return RallyRefusal.NotReady;
            return TapRefusal(x, y);
        }

        /// <summary>M4: only a tap on a land tile counts (sea, beyond the isle: ignored), it rallies onto the nearest
        /// structure, and the Roost Heart only once enough of its defenses are down.</summary>
        RallyRefusal TapRefusal(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Isle.Width * 1000 || y >= Isle.Height * 1000) return RallyRefusal.OffLand;
            if (Isle.At(x / 1000, y / 1000) == TileKind.Water) return RallyRefusal.OffLand;
            if (FocusAt(x, y) == HeartId && HeartGuarded) return RallyRefusal.HeartGuarded;
            return RallyRefusal.None;   // M5: a land tap with nothing to focus still rallies around that point
        }

        /// <summary>Defenses still to knock out before the Heart answers a rally (0 = open).</summary>
        public int DefensesBeforeHeartRally
        {
            get
            {
                int all = 0, down = 0;
                for (int s = 0; s < Structures.Length; s++)
                {
                    if (!Rules.IsDefense(Structures[s].Def.Kind)) continue;
                    all++; if (!Structures[s].Alive) down++;
                }
                int need = (all * Rules.RallyHeartOpensAtDefensesDownPct + 99) / 100;
                return Math.Max(0, need - down);
            }
        }

        public bool HeartGuarded { get { return DefensesBeforeHeartRally > 0; } }

        /// <summary>The structure a rally at (x, y) would pull the flock onto (-1: none).</summary>
        public int RallyTargetAt(int x, int y) { return FocusAt(x, y); }

        /// <summary>M5: the defense or Heart a tap at (x, y) focuses: the nearest one whose edge is within RallyFocusTapMilli (-1: none).</summary>
        public int FocusAt(int x, int y)
        {
            int best = -1; long bestD = long.MaxValue;
            for (int s = 0; s < Structures.Length; s++)
            {
                var st = Structures[s];
                if (!st.Alive || st.Def.Kind == StructureKind.SpikeHedge) continue;
                long reach = Rules.RallyFocusTapMilli + st.Def.Size * 500;
                long d2 = Dist2(x, y, st.CenterX, st.CenterY);
                if (d2 <= reach * reach && d2 < bestD) { bestD = d2; best = s; }
            }
            return best;
        }

        int NearestStructureTo(int x, int y)
        {
            int best = -1; long bestD = long.MaxValue;
            for (int s = 0; s < Structures.Length; s++)
            {
                var st = Structures[s];
                if (!st.Alive || st.Def.Kind == StructureKind.SpikeHedge) continue;
                long d2 = Dist2(x, y, st.CenterX, st.CenterY);
                if (d2 < bestD) { bestD = d2; best = s; }
            }
            return best;
        }

        int Scaled(int dmg) { int p = Isle.Info.DefensePct; return p > 0 ? Math.Max(1, dmg * p / 100) : dmg; }

        static long Dist2(int ax, int ay, int bx, int by) { long dx = ax - bx, dy = ay - by; return dx * dx + dy * dy; }

        void FirePeck(int s, StructureState st)
        {
            var ds = Rules.Defense(st.Def.Kind);
            long r2 = (long)ds.Range * ds.Range;
            Unit best = null; long bestD = long.MaxValue;
            for (int u = 0; u < Units.Count; u++)
            {
                var unit = Units[u];
                if (!unit.Alive) continue;
                long d2 = Dist2(unit.X, unit.Y, st.CenterX, st.CenterY);
                if (d2 <= r2 && d2 < bestD) { bestD = d2; best = unit; }
            }
            if (best == null) return;
            st.Cooldown = ds.Cooldown;
            Events.Add(new SimEvent { Type = SimEventType.TowerShot, Source = s, Target = best.Id, Ax = st.CenterX, Ay = st.CenterY, Bx = best.X, By = best.Y });
            DamageUnit(best, Scaled(ds.Damage), s);
        }

        /// <summary>Fan Spitter: aims at the dino with the most Velociraptors around it, splashing everyone near the impact.</summary>
        void FireFan(int s, StructureState st)
        {
            var ds = Rules.Defense(st.Def.Kind);
            long r2 = (long)ds.Range * ds.Range, sp2 = (long)ds.Splash * ds.Splash;
            Unit best = null; int bestScore = -1; long bestD = long.MaxValue;
            for (int u = 0; u < Units.Count; u++)
            {
                var unit = Units[u];
                if (!unit.Alive) continue;
                long d2 = Dist2(unit.X, unit.Y, st.CenterX, st.CenterY);
                if (d2 > r2) continue;
                int score = 0;
                for (int v = 0; v < Units.Count; v++)
                {
                    var o = Units[v];
                    if (o.Alive && o.Kind == DinoKind.Velociraptor && Dist2(o.X, o.Y, unit.X, unit.Y) <= sp2) score++;
                }
                if (score > bestScore || (score == bestScore && d2 < bestD)) { bestScore = score; bestD = d2; best = unit; }
            }
            if (best == null) return;
            st.Cooldown = ds.Cooldown;
            int cx = best.X, cy = best.Y;
            Events.Add(new SimEvent { Type = SimEventType.FanSpit, Source = s, Target = best.Id, Ax = st.CenterX, Ay = st.CenterY, Bx = cx, By = cy });
            for (int v = 0; v < Units.Count; v++)
            {
                var o = Units[v];
                if (o.Alive && Dist2(o.X, o.Y, cx, cy) <= sp2) DamageUnit(o, Scaled(ds.Damage), s);
            }
        }

        /// <summary>Boulder Nest: lobs a slow boulder at tanks and heavies first; cannot hit point-blank.</summary>
        void FireBoulder(int s, StructureState st)
        {
            var ds = Rules.Defense(st.Def.Kind);
            long r2 = (long)ds.Range * ds.Range, min2 = (long)ds.MinRange * ds.MinRange;
            Unit best = null; bool bestHeavy = false; long bestD = long.MaxValue;
            for (int u = 0; u < Units.Count; u++)
            {
                var unit = Units[u];
                if (!unit.Alive) continue;
                long d2 = Dist2(unit.X, unit.Y, st.CenterX, st.CenterY);
                if (d2 > r2 || d2 < min2) continue;
                bool heavy = unit.Kind == DinoKind.Ankylosaurus || unit.Kind == DinoKind.Tyrannosaurus;
                if ((heavy && !bestHeavy) || (heavy == bestHeavy && d2 < bestD)) { best = unit; bestHeavy = heavy; bestD = d2; }
            }
            if (best == null) return;
            st.Cooldown = ds.Cooldown;
            Boulders.Add(new Boulder { Source = s, Target = best.Id, ImpactTick = Tick + ds.Flight, Damage = Scaled(ds.Damage), X = best.X, Y = best.Y });
            Events.Add(new SimEvent { Type = SimEventType.BoulderLaunch, Source = s, Target = best.Id, Ax = st.CenterX, Ay = st.CenterY, Bx = best.X, By = best.Y });
        }

        void LandBoulders()
        {
            for (int i = 0; i < Boulders.Count; i++)
            {
                var b = Boulders[i];
                var t = Units[b.Target];
                if (t.Alive) { b.X = t.X; b.Y = t.Y; Boulders[i] = b; }
            }
            int k = 0;
            while (k < Boulders.Count)
            {
                var b = Boulders[k];
                if (b.ImpactTick > Tick) { k++; continue; }
                Boulders.RemoveAt(k);
                var ds = Rules.Defense(StructureKind.BoulderNest);
                long sp2 = (long)ds.Splash * ds.Splash;
                Events.Add(new SimEvent { Type = SimEventType.BoulderImpact, Source = b.Source, Target = b.Target, Bx = b.X, By = b.Y });
                for (int v = 0; v < Units.Count; v++)
                {
                    var o = Units[v];
                    if (!o.Alive) continue;
                    if (o.Id == b.Target || Dist2(o.X, o.Y, b.X, b.Y) <= sp2) DamageUnit(o, o.Id == b.Target ? b.Damage : b.Damage / 2, b.Source);
                }
            }
        }

        void DamageUnit(Unit unit, int dmg, int source)
        {
            if (!unit.Alive) return;
            int dealt = Math.Min(dmg, unit.Hp);
            unit.Hp -= dmg;
            if (source >= 0) Structures[source].DamageDealt += dealt;
            if (unit.Hp <= 0)
            {
                unit.Hp = 0; unit.Alive = false;
                unit.KilledBy = source; unit.DeathTick = Tick;
                if (source >= 0) Structures[source].Kills++;
                Events.Add(new SimEvent { Type = SimEventType.DinoDown, Source = unit.Id, Ax = unit.X, Ay = unit.Y });
            }
        }

        void DamageStructure(int s, int dmg)
        {
            var st = Structures[s];
            if (!st.Alive) return;
            st.Hp -= dmg;
            LastDamageTick = Tick;
            if (st.Hp <= 0)
            {
                st.Hp = 0;
                Events.Add(new SimEvent { Type = SimEventType.StructureDown, Source = s, Ax = st.CenterX, Ay = st.CenterY });
            }
        }

        int ChooseTarget(Unit unit)
        {
            if (unit.Rallied && Rallying) return RallyTarget;
            var pref = unit.Stats.Pref;
            int best = -1; long bestD = long.MaxValue;
            for (int pass = 0; pass < 2 && best < 0; pass++)
            {
                bool filter = pass == 0 && pref != TargetPref.Nearest;
                for (int s = 0; s < Structures.Length; s++)
                {
                    var st = Structures[s];
                    if (!st.Alive || st.Def.Kind == StructureKind.SpikeHedge) continue;
                    if (filter)
                    {
                        if (pref == TargetPref.Defenses && !Rules.IsDefense(st.Def.Kind)) continue;
                        if (pref == TargetPref.Heart && st.Def.Kind != StructureKind.RoostHeart) continue;
                    }
                    long d2 = Dist2(unit.X, unit.Y, st.CenterX, st.CenterY);
                    if (d2 < bestD) { bestD = d2; best = s; }
                }
            }
            return best;
        }

        bool IsGoal(int tile)
        {
            if (IsBlocked(tile) || HedgeAt(tile) >= 0) return false;
            var d = Structures[_goalTarget].Def;
            int x = tile % Isle.Width, y = tile / Isle.Width;
            if (_goalRangeSq > 0)
            {
                var st = Structures[_goalTarget];
                return Dist2(x * 1000 + 500, y * 1000 + 500, st.CenterX, st.CenterY) <= _goalRangeSq;
            }
            int dx = x < d.X ? d.X - x : (x >= d.X + d.Size ? x - (d.X + d.Size - 1) : 0);
            int dy = y < d.Y ? d.Y - y : (y >= d.Y + d.Size ? y - (d.Y + d.Size - 1) : 0);
            return Math.Max(dx, dy) == 1;
        }

        void Retarget(Unit unit)
        {
            unit.Target = ChooseTarget(unit);
            unit.Path.Clear(); unit.PathIdx = 0;
            if (unit.Target < 0) return;
            _goalTarget = unit.Target;
            _goalRangeSq = (long)unit.Stats.Range * unit.Stats.Range;
            bool ok = _pf.Find(unit.Tile, _blocked, _penalty, _goal, unit.Path);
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
            var stats = unit.Stats;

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
                        DamageUnit(unit, Rules.HedgeThorns, hedge);
                    }
                    return;
                }
                int segLen = (nx != cx && ny != cy) ? 1414 : 1000;
                unit.SegProg += unit.Rallied && Tick < RallyUntil ? stats.Speed * Rules.RallySpeedPct / 100 : stats.Speed;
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

            // arrived next to (or in range of) the target
            var tgt = Structures[unit.Target];
            unit.Facing = FacingOf(tgt.CenterX - unit.X, tgt.CenterY - unit.Y);
            if (unit.Cooldown == 0)
            {
                unit.Cooldown = stats.Cooldown;
                Events.Add(new SimEvent { Type = stats.Range > 0 ? SimEventType.DinoSpit : SimEventType.DinoStrike, Source = unit.Id, Target = unit.Target, Ax = unit.X, Ay = unit.Y, Bx = tgt.CenterX, By = tgt.CenterY });
                int dmg = stats.Damage * stats.StructureDamagePct / 100;
                if (unit.Rallied && Rallying && unit.Target == RallyTarget) dmg = dmg * (100 + Rules.RallyFocusDamagePct) / 100;   // M5 focus fire
                DamageStructure(unit.Target, dmg);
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
            h.Add(Tick); h.Add((int)Outcome); h.Add(LastDamageTick);
            h.Add(RallyTarget); h.Add(RallyUntil); h.Add(RallyReadyTick); h.Add(Inputs.Count);
            foreach (var u in Units)
            {
                h.Add(u.Id); h.Add((int)u.Kind); h.Add(u.Level); h.Add(u.Hp); h.Add(u.X); h.Add(u.Y); h.Add(u.Tile);
                h.Add(u.Target); h.Add(u.PathIdx); h.Add(u.SegProg); h.Add(u.Cooldown); h.Add(u.Alive ? 1 : 0); h.Add(u.Spawned ? 1 : 0); if (u.Rallied) h.Add(7);
            }
            foreach (var s in Structures) { h.Add(s.Hp); h.Add(s.Cooldown); }
            foreach (var b in Boulders) { h.Add(b.Source); h.Add(b.Target); h.Add(b.ImpactTick); h.Add(b.X); h.Add(b.Y); }
            return h.Value;
        }

        public int StructuresDestroyed(bool includeHedges)
        {
            int n = 0;
            foreach (var s in Structures) if (!s.Alive && (includeHedges || s.Def.Kind != StructureKind.SpikeHedge)) n++;
            return n;
        }

        public int DefensesDestroyed { get { int n = 0; foreach (var s in Structures) if (!s.Alive && Rules.IsDefense(s.Def.Kind)) n++; return n; } }

        public int DinosAlive { get { int n = 0; foreach (var u in Units) if (u.Alive || !u.Spawned) n++; return n; } }
    }
}
