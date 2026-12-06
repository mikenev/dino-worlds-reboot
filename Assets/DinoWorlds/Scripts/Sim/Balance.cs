using System;
using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    /// <summary>
    /// Plan-variation harness (tests and tuning). Two measures of "how many sensible plans win":
    /// - QaNearFull: QA's M2 harness, verbatim (LCG seed 4242, 1500 random plans of 1-4 craft with 1-5 random dinos,
    ///   kept if valid; a plan counts as near-full when it carries at least cap-2 dinos). M2 Driftwood: 12/177 = 6%.
    /// - FullFlock: 2-4 craft on random distinct slots, each craft filled with random unlocked species until the craft or
    ///   the flock is full (flock space at least cap-2). Covers the later isles, where QA's generator rarely fills the cap.
    /// </summary>
    public static class Balance
    {
        public struct Result
        {
            public int Plans, Wins;
            public int WinMedianTicks, LossMedianTicks;
            public int Percent { get { return Plans == 0 ? 0 : 100 * Wins / Plans; } }
        }

        /// <summary>The roster a player is expected to bring to each isle (Hatchery and Workshop progress).</summary>
        public static Roster ReferenceRoster(int isle)
        {
            switch (isle)
            {
                case 0: return Roster.Starter();
                case 1: return Roster.ForHatchery(2, 1);
                case 2: return Roster.ForHatchery(3, 2);
                default: return Roster.ForHatchery(3, 3);
            }
        }

        public static Result QaNearFull(int isleId, int iterations = 1500)
        {
            var isle = IsleLayout.ById(isleId); var ro = ReferenceRoster(isleId);
            uint seed = 4242;
            Func<int, int> rnd = n => { seed = seed * 1664525u + 1013904223u; return (int)((seed >> 8) % (uint)n); };
            var wins = new List<int>(); var losses = new List<int>();
            for (int it = 0; it < iterations; it++)
            {
                var d = new Deployment(); int crafts = 1 + rnd(4); var used = new HashSet<int>();
                for (int c = 0; c < crafts; c++)
                {
                    int slot, g = 0;
                    do { slot = rnd(isle.ShoreSlots.Length); } while (!used.Add(slot) && g++ < 100);
                    if (!d.TryPlaceCraft(isle, slot)) continue;
                    int cnt = 1 + rnd(5);
                    for (int j = 0; j < cnt; j++) { var k = (DinoKind)rnd(4); if (!ro.Has(k)) k = DinoKind.Velociraptor; d.TryAddDino(d.Crafts.Count - 1, k, ro); }
                }
                if (!d.IsValid(isle, ro)) continue;
                var b = new Battle(isle, d, ro); b.RunToEnd();
                if (d.Population >= ro.PopulationCap - 2) (b.IsWin ? wins : losses).Add(b.Tick);
            }
            return Summarise(wins, losses);
        }

        public static Result FullFlock(int isleId, int iterations = 400, uint seed = 777)
        {
            var isle = IsleLayout.ById(isleId); var ro = ReferenceRoster(isleId);
            Func<int, int> rnd = n => { seed = seed * 1664525u + 1013904223u; return (int)((seed >> 8) % (uint)n); };
            var kinds = new List<DinoKind>();
            for (int k = 0; k < Rules.SpeciesCount; k++) if (ro.Has((DinoKind)k)) kinds.Add((DinoKind)k);
            var wins = new List<int>(); var losses = new List<int>();
            for (int it = 0; it < iterations; it++)
            {
                var d = new Deployment(); int crafts = 2 + rnd(3); var used = new HashSet<int>();
                for (int c = 0; c < crafts; c++)
                {
                    int slot, g = 0;
                    do { slot = rnd(isle.ShoreSlots.Length); } while (!used.Add(slot) && g++ < 100);
                    d.TryPlaceCraft(isle, slot);
                }
                for (int c = 0; c < d.Crafts.Count; c++) for (int t = 0; t < 12; t++) d.TryAddDino(c, kinds[rnd(kinds.Count)], ro);
                for (int c = 0; c < d.Crafts.Count; c++) for (int t = 0; t < 4; t++) d.TryAddDino(c, DinoKind.Velociraptor, ro);
                bool ok = true; foreach (var c in d.Crafts) if (c.Load.Count == 0) ok = false;
                if (!ok || !d.IsValid(isle, ro) || d.Space < ro.PopulationCap - 2) continue;
                var b = new Battle(isle, d, ro); b.RunToEnd();
                (b.IsWin ? wins : losses).Add(b.Tick);
            }
            return Summarise(wins, losses);
        }

        /// <summary>Per shore: the share of a craft's dinos still standing 20 s after landing, over random full-flock plans.
        /// This is what the deploy hints grade (good / fair / risky landings).</summary>
        public static int[] LandingSurvival(int isleId, int iterations = 600, uint seed = 99)
        {
            var isle = IsleLayout.ById(isleId); var ro = ReferenceRoster(isleId);
            Func<int, int> rnd = n => { seed = seed * 1664525u + 1013904223u; return (int)((seed >> 8) % (uint)n); };
            var kinds = new List<DinoKind>();
            for (int k = 0; k < Rules.SpeciesCount; k++) if (ro.Has((DinoKind)k)) kinds.Add((DinoKind)k);
            int ns = isle.ShoreSlots.Length; var landed = new int[ns]; var stood = new int[ns];
            for (int it = 0; it < iterations; it++)
            {
                var d = new Deployment(); int crafts = 2 + rnd(3); var used = new HashSet<int>();
                for (int c = 0; c < crafts; c++)
                {
                    int slot, g = 0;
                    do { slot = rnd(ns); } while (!used.Add(slot) && g++ < 100);
                    d.TryPlaceCraft(isle, slot);
                }
                for (int c = 0; c < d.Crafts.Count; c++) for (int t = 0; t < 12; t++) d.TryAddDino(c, kinds[rnd(kinds.Count)], ro);
                for (int c = 0; c < d.Crafts.Count; c++) for (int t = 0; t < 4; t++) d.TryAddDino(c, DinoKind.Velociraptor, ro);
                bool ok = true; foreach (var c in d.Crafts) if (c.Load.Count == 0) ok = false;
                if (!ok || !d.IsValid(isle, ro) || d.Space < ro.PopulationCap - 2) continue;
                var b = new Battle(isle, d, ro);
                while (!b.Finished && b.Tick < Rules.LandingDelayTicks + Insight.QuickDeathTicks + 4 * Rules.StaggerTicks) b.Step();
                foreach (var u in b.Units)
                {
                    int s = d.Crafts[u.Craft].Slot;
                    if (!u.Spawned) continue;
                    landed[s]++;
                    if (u.Alive || u.DeathTick - u.SpawnTick > Insight.QuickDeathTicks) stood[s]++;
                }
            }
            var pct = new int[ns];
            for (int s = 0; s < ns; s++) pct[s] = landed[s] > 0 ? 100 * stood[s] / landed[s] : 100;
            return pct;
        }

        /// <summary>M4 rally guardrails: the same random full-flock plans played without a rally and with a Heart rally
        /// whenever one is accepted (the policy QA used). Win counts and median win ticks for both.</summary>
        public struct RallyCompare { public int Plans, Wins, RallyWins, MedianWinTicks, MedianRallyWinTicks; }

        public static Battle PlayHeartRally(IsleLayout isle, Deployment plan, Roster roster)
        {
            var b = new Battle(isle, plan, roster);
            while (!b.Finished) { if (b.RallyReady) b.Rally(b.Heart.CenterX, b.Heart.CenterY); b.Step(); }
            return b;
        }

        public static RallyCompare HeartRally(int isleId, int iterations = 400, uint seed = 777)
        {
            var isle = IsleLayout.ById(isleId); var ro = ReferenceRoster(isleId);
            Func<int, int> rnd = n => { seed = seed * 1664525u + 1013904223u; return (int)((seed >> 8) % (uint)n); };
            var kinds = new List<DinoKind>();
            for (int k = 0; k < Rules.SpeciesCount; k++) if (ro.Has((DinoKind)k)) kinds.Add((DinoKind)k);
            var r = new RallyCompare(); var t0 = new List<int>(); var t1 = new List<int>();
            for (int it = 0; it < iterations; it++)
            {
                var d = new Deployment(); int crafts = 2 + rnd(3); var used = new HashSet<int>();
                for (int c = 0; c < crafts; c++) { int slot, g = 0; do { slot = rnd(isle.ShoreSlots.Length); } while (!used.Add(slot) && g++ < 100); d.TryPlaceCraft(isle, slot); }
                for (int c = 0; c < d.Crafts.Count; c++) for (int t = 0; t < 12; t++) d.TryAddDino(c, kinds[rnd(kinds.Count)], ro);
                for (int c = 0; c < d.Crafts.Count; c++) for (int t = 0; t < 4; t++) d.TryAddDino(c, DinoKind.Velociraptor, ro);
                bool ok = true; foreach (var c in d.Crafts) if (c.Load.Count == 0) ok = false;
                if (!ok || !d.IsValid(isle, ro) || d.Space < ro.PopulationCap - 2) continue;
                r.Plans++;
                var a = new Battle(isle, d, ro); a.RunToEnd();
                if (a.IsWin) { r.Wins++; t0.Add(a.Tick); }
                var h = PlayHeartRally(isle, d, ro);
                if (h.IsWin) { r.RallyWins++; t1.Add(h.Tick); }
            }
            t0.Sort(); t1.Sort();
            r.MedianWinTicks = t0.Count > 0 ? t0[t0.Count / 2] : 0;
            r.MedianRallyWinTicks = t1.Count > 0 ? t1[t1.Count / 2] : 0;
            return r;
        }

        public const int GoodLandingPct = 85, RiskyLandingPct = 70, WorstShoreGapPct = 5;

        /// <summary>G when at least 85% of a shore's dinos survive their first 20 s, R below 70%, F between. M4: the isle's
        /// single worst shore is also R when it is clearly the worst (at least 5 points under the isle's median), so a
        /// gentle isle still shows which landing to avoid.</summary>
        public static string Grades(int[] survival)
        {
            var g = new char[survival.Length];
            for (int i = 0; i < g.Length; i++) g[i] = survival[i] >= GoodLandingPct ? 'G' : survival[i] < RiskyLandingPct ? 'R' : 'F';
            if (g.Length > 2)
            {
                var sorted = (int[])survival.Clone(); Array.Sort(sorted);
                int median = sorted[sorted.Length / 2], worst = 0;
                for (int i = 1; i < g.Length; i++) if (survival[i] < survival[worst]) worst = i;
                if (survival[worst] <= median - WorstShoreGapPct) g[worst] = 'R';
            }
            return new string(g);
        }

        static Result Summarise(List<int> wins, List<int> losses)
        {
            wins.Sort(); losses.Sort();
            return new Result
            {
                Plans = wins.Count + losses.Count, Wins = wins.Count,
                WinMedianTicks = wins.Count > 0 ? wins[wins.Count / 2] : 0,
                LossMedianTicks = losses.Count > 0 ? losses[losses.Count / 2] : 0,
            };
        }
    }
}
