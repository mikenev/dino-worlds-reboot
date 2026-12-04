using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    public enum RaidPhase : byte { Deploy, Battle, Result }

    /// <summary>Why Start was refused (shown to the player; QA M1 note: refusals need feedback).</summary>
    public enum StartRefusal : byte { None, NotDeploying, NoCraft, EmptyCraft, OverCap }

    /// <summary>
    /// Deploy -> Start -> autonomous Battle -> Result -> Retry (back to Deploy, same isle, plan kept).
    /// Engine-free so the whole flow is unit-testable.
    /// </summary>
    public sealed class RaidSession
    {
        public readonly IsleLayout Isle;
        public readonly Roster Roster;
        public RaidPhase Phase { get; private set; }
        public Deployment Plan { get; private set; }
        public Battle Battle { get; private set; }
        public int Attempts { get; private set; }
        public int SelectedCraft { get; private set; } = -1;

        public RaidSession(IsleLayout isle, Roster roster = null)
        {
            Isle = isle;
            Roster = roster != null ? roster.Clone() : Roster.Starter();
            Plan = new Deployment();
            Phase = RaidPhase.Deploy;
        }

        public bool CanStart { get { return Phase == RaidPhase.Deploy && Plan.IsValid(Isle, Roster); } }

        public StartRefusal WhyNotStart()
        {
            if (Phase != RaidPhase.Deploy) return StartRefusal.NotDeploying;
            if (Plan.Crafts.Count == 0) return StartRefusal.NoCraft;
            foreach (var c in Plan.Crafts) if (c.Load.Count == 0) return StartRefusal.EmptyCraft;
            if (!Plan.IsValid(Isle, Roster)) return StartRefusal.OverCap;
            return StartRefusal.None;
        }

        // --- deployment edits (only allowed before Start) ---
        public bool ClickShoreSlot(int slot)
        {
            if (Phase != RaidPhase.Deploy) return false;
            int existing = Plan.CraftAt(slot);
            if (existing >= 0) { SelectedCraft = existing; return true; }
            if (!Plan.TryPlaceCraft(Isle, slot)) return false;
            SelectedCraft = Plan.Crafts.Count - 1;
            return true;
        }

        public Deployment.AddResult CheckAdd(DinoKind kind)
        {
            if (Phase != RaidPhase.Deploy) return Deployment.AddResult.NoCraft;
            return Plan.CheckAdd(SelectedCraft, kind, Roster);
        }

        public bool AddDino(DinoKind kind) { return Phase == RaidPhase.Deploy && Plan.TryAddDino(SelectedCraft, kind, Roster); }
        public bool RemoveDino() { return Phase == RaidPhase.Deploy && Plan.TryRemoveLastDino(SelectedCraft); }
        public bool RemoveDino(DinoKind kind) { return Phase == RaidPhase.Deploy && Plan.TryRemoveKind(SelectedCraft, kind); }

        public bool SelectCraft(int craft)
        {
            if (Phase != RaidPhase.Deploy || craft < 0 || craft >= Plan.Crafts.Count) return false;
            SelectedCraft = craft;
            return true;
        }

        public bool RemoveSelectedCraft()
        {
            if (Phase != RaidPhase.Deploy || !Plan.TryRemoveCraft(SelectedCraft)) return false;
            SelectedCraft = Plan.Crafts.Count - 1;
            return true;
        }

        public void ClearPlan()
        {
            if (Phase != RaidPhase.Deploy) return;
            Plan = new Deployment();
            SelectedCraft = -1;
        }

        /// <summary>Replace the plan (QA presets, a kept plan from an earlier visit). Dinos the roster cannot field are dropped.</summary>
        public void SetPlan(Deployment plan)
        {
            if (Phase != RaidPhase.Deploy) return;
            var p = new Deployment();
            foreach (var c in plan.Crafts)
            {
                if (!p.TryPlaceCraft(Isle, c.Slot)) continue;
                foreach (var k in c.Load) p.TryAddDino(p.Crafts.Count - 1, k, Roster);
            }
            Plan = p;
            SelectedCraft = Plan.Crafts.Count - 1;
        }

        // --- raid flow ---
        public bool Start()
        {
            if (!CanStart) return false;
            Battle = new Battle(Isle, Plan, Roster);
            Phase = RaidPhase.Battle;
            Attempts++;
            return true;
        }

        /// <summary>Advance one fixed sim tick. No player input reaches the battle.</summary>
        public void Step()
        {
            if (Phase != RaidPhase.Battle) return;
            Battle.Step();
            if (Battle.Finished) Phase = RaidPhase.Result;
        }

        /// <summary>The one mid-battle action: a Rally Call at a point on the isle (milli-tiles), recorded in Battle.Inputs.</summary>
        public bool Rally(int x, int y) { return Phase == RaidPhase.Battle && Battle.Rally(x, y); }

        /// <summary>QA/tests: start this plan as a replay of a recorded input log (live rallies are refused).</summary>
        public bool StartReplay(IList<BattleInput> log)
        {
            if (!CanStart) return false;
            Battle = new Battle(Isle, Plan, Roster, log);
            Phase = RaidPhase.Battle;
            Attempts++;
            return true;
        }

        /// <summary>Instant retry: back to deployment on the same isle with the last plan kept for tweaking.</summary>
        public void Retry()
        {
            if (Phase == RaidPhase.Deploy) return;
            Battle = null;
            Phase = RaidPhase.Deploy;
            SelectedCraft = Plan.Crafts.Count - 1;
        }
    }

    /// <summary>Preset deployments, used by tests and the ?qa hooks.</summary>
    public static class Presets
    {
        /// <summary>Make(slot, "AVV", slot, "DD", ...): V Velociraptor, A Ankylosaurus, D Dilophosaurus, T Tyrannosaurus.</summary>
        public static Deployment Make(params object[] slotsAndLoads)
        {
            var d = new Deployment();
            for (int i = 0; i + 1 < slotsAndLoads.Length; i += 2)
            {
                var c = new Craft { Slot = (int)slotsAndLoads[i] };
                foreach (char ch in (string)slotsAndLoads[i + 1]) { DinoKind k; if (Rules.TryKindFromLetter(ch, out k)) c.Load.Add(k); }
                d.Crafts.Add(c);
            }
            return d;
        }

        public struct Entry
        {
            public int Isle;
            public string Name;
            public Roster Roster;
            public Deployment Plan;
            public Outcome Expect;
        }

        static Entry E(int isle, string name, Roster roster, Outcome expect, params object[] plan)
        {
            return new Entry { Isle = isle, Name = name, Roster = roster, Plan = Make(plan), Expect = expect };
        }

        /// <summary>Per-isle reference raids (tuned in the sim harness; tests pin their outcomes).</summary>
        public static Entry[] All()
        {
            var shore1 = Roster.Starter();
            var shore2 = Roster.ForHatchery(2, 1);
            var ridge = Roster.ForHatchery(3, 2);
            var caldera = Roster.ForHatchery(3, 3);
            return new[]
            {
                // Driftwood Cove (M3: gentle first isle): most full flocks win; a half flock or an all-tank flock does not.
                E(0, "strong", shore1, Outcome.Win, 0, "AVV", 1, "AVV", 2, "AVV"),
                E(0, "weak", shore1, Outcome.LoseWipedOut, 0, "AV", 1, "AV"),
                E(0, "rush", shore1, Outcome.LoseWipedOut, 0, "VVV", 1, "VVV"),
                E(0, "short", shore1, Outcome.LoseTimeUp, 3, "AV", 4, "AV", 5, "AV"),
                // Coral Shallows, Hatchery 2: Dilophosaurus spit clears the Peck Towers from range.
                E(1, "strong", shore2, Outcome.Win, 0, "AD", 1, "AD", 2, "AD", 3, "VV"),
                E(1, "weak", shore2, Outcome.LoseTimeUp, 0, "AD", 1, "AD"),
                E(1, "rush", shore2, Outcome.LoseWipedOut, 1, "DD"),
                // Pinecrest Ridge, Hatchery 3, level 2 flock.
                E(2, "strong", ridge, Outcome.Win, 0, "T", 1, "AVV", 2, "DD", 4, "VVVV"),
                E(2, "weak", ridge, Outcome.LoseWipedOut, 0, "T", 8, "AVV", 9, "DD", 10, "VVVV"),
                E(2, "rush", ridge, Outcome.LoseWipedOut, 0, "T"),
                // Ember Caldera, Hatchery 3, level 3 flock: same craft, raptors on the east gap win; on the west they do not.
                E(3, "strong", caldera, Outcome.Win, 0, "T", 1, "AVV", 4, "DD", 7, "VVVV"),
                E(3, "weak", caldera, Outcome.LoseWipedOut, 0, "T", 1, "AVV", 2, "DD", 3, "VVVV"),
                E(3, "rush", caldera, Outcome.LoseWipedOut, 0, "DD", 1, "DD"),
            };
        }

        public static Entry? Find(int isle, string name)
        {
            foreach (var e in All()) if (e.Isle == isle && e.Name == name) return e;
            return null;
        }

        public static Deployment ByName(string name) { var e = Find(0, name); return e.HasValue ? e.Value.Plan : null; }
    }

    /// <summary>
    /// Cosmetic scenery (palms, pebbles, flowers). Placed only on open grass/sand tiles away from the
    /// layout, never blocks anything and is never read by the battle sim.
    /// </summary>
    public static class Scenery
    {
        public struct Prop { public int Kind, X, Y, OffX, OffY, Scale; }

        public static List<Prop> Generate(IsleLayout isle, uint seed)
        {
            var props = new List<Prop>();
            uint s = seed == 0 ? 0x9E3779B9u : seed;
            for (int y = 0; y < isle.Height; y++)
                for (int x = 0; x < isle.Width; x++)
                {
                    var t = isle.At(x, y);
                    if (t != TileKind.Grass && t != TileKind.Sand) continue;
                    if (isle.SlotIndexAt(x, y) >= 0) continue;
                    bool nearStructure = false;
                    foreach (var st in isle.Structures)
                        if (x >= st.X - 1 && x <= st.X + st.Size && y >= st.Y - 1 && y <= st.Y + st.Size) { nearStructure = true; break; }
                    if (nearStructure) continue;
                    s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                    if (s % 100 >= 9) continue;
                    int kind = (int)((s >> 8) % 3);
                    if (t == TileKind.Sand) kind = 1;
                    props.Add(new Prop { Kind = kind, X = x, Y = y, OffX = (int)((s >> 12) % 500) - 250, OffY = (int)((s >> 20) % 500) - 250, Scale = 70 + (int)((s >> 4) % 60) });
                }
            return props;
        }
    }
}
