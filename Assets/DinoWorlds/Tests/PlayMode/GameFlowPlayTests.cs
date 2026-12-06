using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DinoWorlds.Game;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>Drives the real GameController + views (fast-forwarded): home spends, the map, raids on every isle, results, retry.</summary>
    public class GameFlowPlayTests
    {
        GameObject _cam, _root;
        readonly List<string> _errors = new List<string>();

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errors.Add(type + ": " + msg);
        }

        [SetUp]
        public void SetUp()
        {
            _cam = new GameObject("Main Camera") { tag = "MainCamera" };
            _cam.AddComponent<Camera>();
            _cam.AddComponent<CameraRig>();
            _root = new GameObject("Game");
            _errors.Clear();
            Application.logMessageReceived += OnLog;
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= OnLog;
            Object.Destroy(_root);
            Object.Destroy(_cam);
        }

        static IEnumerator RunToResult(GameController gc, float timeout)
        {
            float t = 0;
            while (gc.Session.Phase == RaidPhase.Battle && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
        }

        static IEnumerator Wait(float seconds)
        {
            float t = 0;
            while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        }

        [UnityTest]
        public IEnumerator HomeSpendRaidLootRetryAndBackHome()
        {
            var gc = _root.AddComponent<GameController>();
            yield return null;
            Assert.AreEqual(GameScreen.Home, gc.ScreenNow);
            int amber = gc.Game.Roost.Amber;
            Assert.AreEqual(SpendResult.Ok, gc.BuildNew(BuildingKind.Workshop));
            Assert.AreEqual(amber - Roost.BuildCost(BuildingKind.Workshop), gc.Game.Roost.Amber);
            Assert.IsTrue(gc.Moving, "a new building can be placed right away");
            yield return null;

            Assert.IsTrue(gc.OpenMap());
            Assert.IsFalse(gc.BeginRaid(1), "Shore 2 is locked until Shore 1 is cleared");
            Assert.IsTrue(gc.BeginRaid(0));
            Assert.AreEqual(GameScreen.Raid, gc.ScreenNow);
            yield return null;
            Assert.IsFalse(gc.StartRaid(), "start needs a deployment");
            StringAssert.Contains("landing craft", gc.LastRefusal, "a refused START says why (QA M1 note 4)");

            var strong = Presets.Find(0, "strong").Value;
            gc.Session.SetPlan(strong.Plan);
            gc.SimSpeed = 40f;
            Assert.IsTrue(gc.StartRaid());
            yield return RunToResult(gc, 60f);
            Assert.AreEqual(RaidPhase.Result, gc.Session.Phase);
            Assert.AreEqual(Outcome.Win, gc.Session.Battle.Outcome);
            var pure = new Battle(IsleLayout.DriftwoodCove(), strong.Plan, Roster.Starter());
            pure.RunToEnd();
            Assert.AreEqual(pure.StateHash(), gc.Session.Battle.StateHash(), "frame-driven battle must match the pure sim");
            Assert.IsTrue(gc.Game.RewardApplied);
            Assert.Greater(gc.Game.LastReward.Amber, 0);

            // QA M1 note 5: mashing Space/Enter must not skip the result; Retry waits a beat
            Assert.IsFalse(gc.HandleResultKey(ResultGate.Key.Confirm));
            Assert.IsFalse(gc.HandleResultKey(ResultGate.Key.Retry), "too soon");
            Assert.AreEqual(RaidPhase.Result, gc.Session.Phase);
            yield return Wait(ResultGate.Delay + 0.1f);
            Assert.IsFalse(gc.HandleResultKey(ResultGate.Key.Confirm), "Space/Enter still ignored");
            // pan/zoom away, then Retry resets the camera (QA M1 note 1)
            gc.Rig.Focus = new Vector3(-50, 0, -50); gc.Rig.Distance = 99; gc.Rig.Apply();
            Assert.LessOrEqual(gc.Rig.Distance, Framing.MaxDistance, "zoom is clamped");
            Assert.Greater(gc.Rig.Focus.x, -2f, "focus is clamped to the isle");
            Assert.IsTrue(gc.HandleResultKey(ResultGate.Key.Retry));
            Assert.AreEqual(RaidPhase.Deploy, gc.Session.Phase);
            Assert.AreEqual(38f, gc.Rig.Distance, 0.01f, "Retry resets the camera");
            Assert.AreEqual(strong.Plan.Describe(), gc.Session.Plan.Describe());

            int amberAfter = gc.Game.Roost.Amber;
            Assert.IsTrue(gc.ReturnHome());
            Assert.AreEqual(GameScreen.Home, gc.ScreenNow);
            Assert.AreEqual(amberAfter, gc.Game.Roost.Amber);
            Assert.IsTrue(gc.Game.Roost.IsleUnlocked(1));
            yield return null;
            Assert.IsEmpty(_errors, string.Join("\n", _errors));
        }

        [UnityTest]
        public IEnumerator EveryIsleRaidMatchesThePureSimThroughTheController()
        {
            var gc = _root.AddComponent<GameController>();
            yield return null;
            for (int isle = 0; isle < IsleLayout.IsleCount; isle++)
                foreach (var name in new[] { "strong", "rush" })
                {
                    var e = Presets.Find(isle, name).Value;
                    gc.ConfigureForTest(isle, name, 40f, (uint)(isle * 101 + 7));
                    yield return null;
                    Assert.AreEqual(GameScreen.Raid, gc.ScreenNow);
                    Assert.AreEqual(e.Plan.Describe(), gc.Session.Plan.Describe());
                    Assert.IsTrue(gc.StartRaid(), isle + "/" + name);
                    yield return RunToResult(gc, 60f);
                    Assert.AreEqual(RaidPhase.Result, gc.Session.Phase, isle + "/" + name);
                    var pure = new Battle(IsleLayout.ById(isle), e.Plan, e.Roster);
                    pure.RunToEnd();
                    Assert.AreEqual(e.Expect, gc.Session.Battle.Outcome, isle + "/" + name);
                    Assert.AreEqual(pure.StateHash(), gc.Session.Battle.StateHash(), isle + "/" + name);
                }
            Assert.IsEmpty(_errors, string.Join("\n", _errors));
        }

        [UnityTest]
        public IEnumerator PauseFreezesTheSimAndSpectateSpeedKeepsItIdentical()
        {
            var gc = _root.AddComponent<GameController>();
            yield return null;
            gc.ConfigureForTest(2, "strong", 4f, 99);
            Assert.IsTrue(gc.StartRaid());
            yield return Wait(0.5f);
            gc.TogglePause();
            Assert.IsTrue(gc.Paused);
            int tick = gc.Session.Battle.Tick;
            yield return Wait(0.4f);
            Assert.AreEqual(tick, gc.Session.Battle.Tick, "paused: no ticks");
            gc.TogglePause();
            gc.ToggleSpectateSpeed();
            Assert.AreEqual(2, gc.SpectateSpeed);
            gc.SimSpeed = 20f;
            yield return RunToResult(gc, 60f);
            var e = Presets.Find(2, "strong").Value;
            var pure = new Battle(IsleLayout.ById(2), e.Plan, e.Roster); pure.RunToEnd();
            Assert.AreEqual(pure.StateHash(), gc.Session.Battle.StateHash(), "speed and pause never change the battle");
            Assert.IsFalse(gc.Paused);
            Assert.IsEmpty(_errors, string.Join("\n", _errors));
        }

        [UnityTest]
        public IEnumerator ARallyMidBattleIsLoggedAndReplaysToTheSameHash()
        {
            var gc = _root.AddComponent<GameController>();
            yield return null;
            gc.ConfigureForTest(0, "short", 12f, 5);
            gc.ToggleSpectateSpeed();
            Assert.IsTrue(gc.StartRaid());
            Assert.IsFalse(gc.RallyOnHeart(), "not before the flock lands");
            float t = 0;
            while (!gc.Session.Battle.RallyReady && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            // M4: the Heart is guarded at first and a sea tap is ignored; neither spends the cooldown
            Assert.IsFalse(gc.RallyOnHeart(), "the Heart is guarded until half its defenses are down");
            Assert.IsFalse(gc.RallyAtWorld(0.5f, 0.5f), "a sea tap does not rally");
            Assert.IsTrue(gc.Session.Battle.RallyReady, "refused taps keep the cooldown");
            StructureState def = null;
            foreach (var st in gc.Session.Battle.Structures) if (st.Alive && Rules.IsDefense(st.Def.Kind)) { def = st; break; }
            Assert.IsTrue(gc.RallyAtWorld(def.CenterX / 1000f, def.CenterY / 1000f));
            t = 0;
            while (gc.Session.Battle.Inputs.Count == 0 && t < 5f) { t += Time.unscaledDeltaTime; yield return null; }   // applied on the next sim tick
            Assert.AreEqual(1, gc.Session.Battle.Inputs.Count, "the rally is stamped with its tick");
            Assert.IsTrue(gc.Session.Battle.Rallying || gc.Session.Battle.Tick >= gc.Session.Battle.RallyUntil);
            Assert.IsFalse(gc.RallyAtWorld(def.CenterX / 1000f, def.CenterY / 1000f), "cooling down");
            gc.SimSpeed = 40f;
            yield return RunToResult(gc, 60f);
            var b = gc.Session.Battle;
            var e = Presets.Find(0, "short").Value;
            var log = InputLog.Parse(InputLog.Format(b.Inputs));
            var replay = new Battle(IsleLayout.ById(0), e.Plan, e.Roster, log);
            replay.RunToEnd();
            Assert.AreEqual(b.StateHash(), replay.StateHash(), "the logged rally replays tick for tick");
            Assert.AreEqual(b.Outcome, replay.Outcome);

            // x2 never carries into the next raid (QA M2 note 8)
            yield return Wait(ResultGate.Delay + 0.1f);
            Assert.IsTrue(gc.HandleResultKey(ResultGate.Key.Retry));
            Assert.AreEqual(1, gc.SpectateSpeed);
            // Esc / H / HOME on the deploy screen asks first (QA M2 note 7)
            Assert.IsFalse(gc.LeaveDeploy());
            Assert.AreEqual(GameScreen.Raid, gc.ScreenNow);
            Assert.IsTrue(gc.LeaveArmed);
            Assert.IsTrue(gc.LeaveDeploy());
            Assert.AreEqual(GameScreen.Home, gc.ScreenNow);
            Assert.IsEmpty(_errors, string.Join("\n", _errors));
        }
    }
}
