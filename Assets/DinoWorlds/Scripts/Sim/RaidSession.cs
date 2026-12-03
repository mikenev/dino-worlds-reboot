using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    public enum RaidPhase : byte { Deploy, Battle, Result }

    /// <summary>
    /// Deploy -> Start -> autonomous Battle -> Result -> Retry (back to Deploy, same isle, plan kept).
    /// Engine-free so the whole flow is unit-testable.
    /// </summary>
    public sealed class RaidSession
    {
        public readonly IsleLayout Isle;
        public RaidPhase Phase { get; private set; }
        public Deployment Plan { get; private set; }
        public Battle Battle { get; private set; }
        public int Attempts { get; private set; }
        public int SelectedCraft { get; private set; } = -1;

        public RaidSession(IsleLayout isle)
        {
            Isle = isle;
            Plan = new Deployment();
            Phase = RaidPhase.Deploy;
        }

        public bool CanStart { get { return Phase == RaidPhase.Deploy && Plan.IsValid(Isle); } }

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

        public bool AddDino(DinoKind kind) { return Phase == RaidPhase.Deploy && Plan.TryAddDino(SelectedCraft, kind); }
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

        public void SetPlan(Deployment plan)
        {
            if (Phase != RaidPhase.Deploy) return;
            Plan = plan.Clone();
            SelectedCraft = Plan.Crafts.Count - 1;
        }

        // --- raid flow ---
        public bool Start()
        {
            if (!CanStart) return false;
            Battle = new Battle(Isle, Plan);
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
        public static Deployment Make(params object[] slotsAndLoads)
        {
            var d = new Deployment();
            for (int i = 0; i + 1 < slotsAndLoads.Length; i += 2)
            {
                var c = new Craft { Slot = (int)slotsAndLoads[i] };
                foreach (char ch in (string)slotsAndLoads[i + 1]) c.Load.Add(ch == 'A' ? DinoKind.Ankylosaurus : DinoKind.Velociraptor);
                d.Crafts.Add(c);
            }
            return d;
        }

        /// <summary>A sensible full deployment: tanks lead on the east beach, raptors follow.</summary>
        public static Deployment Strong() { return Make(4, "AVV", 5, "AVV", 6, "AVV", 3, "AVV"); }

        /// <summary>An under-strength raid from the west beach that runs out of dinos.</summary>
        public static Deployment Weak() { return Make(0, "AVV", 1, "AVV", 2, "AVV"); }

        /// <summary>A tiny raptor rush that is wiped out quickly.</summary>
        public static Deployment Rush() { return Make(3, "VVV", 4, "VVV"); }

        /// <summary>Two balanced craft: survives but cannot finish before the raid clock runs out.</summary>
        public static Deployment Short() { return Make(4, "AVV", 5, "AVV"); }

        public static Deployment ByName(string name)
        {
            switch (name)
            {
                case "strong": return Strong();
                case "weak": return Weak();
                case "rush": return Rush();
                case "short": return Short();
                default: return null;
            }
        }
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
