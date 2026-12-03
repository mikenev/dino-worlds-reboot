using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DinoWorlds.Game;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>Drives the real GameController + views (fast-forwarded) through win, retry and lose.</summary>
    public class GameFlowPlayTests
    {
        GameObject _cam, _root;
        readonly System.Collections.Generic.List<string> _errors = new System.Collections.Generic.List<string>();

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

        IEnumerator RunToResult(GameController gc, float timeout)
        {
            float t = 0;
            while (gc.Session.Phase == RaidPhase.Battle && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
        }

        [UnityTest]
        public IEnumerator WinRetryReplayAndLoseThroughTheController()
        {
            var gc = _root.AddComponent<GameController>();
            yield return null;
            Assert.AreEqual(RaidPhase.Deploy, gc.Session.Phase);
            Assert.IsFalse(gc.StartRaid(), "start needs a deployment");

            gc.ConfigureForTest(Presets.Strong(), 40f, 7);
            Assert.IsTrue(gc.StartRaid());
            yield return RunToResult(gc, 120f);
            Assert.AreEqual(RaidPhase.Result, gc.Session.Phase);
            Assert.AreEqual(Outcome.Win, gc.Session.Battle.Outcome);

            var pure = new Battle(IsleLayout.SunscaleCove(), Presets.Strong());
            pure.RunToEnd();
            Assert.AreEqual(pure.StateHash(), gc.Session.Battle.StateHash(), "frame-driven battle must match the pure sim");

            gc.Retry();
            Assert.AreEqual(RaidPhase.Deploy, gc.Session.Phase);
            yield return null;

            // different cosmetic scenery, same plan, same result
            gc.ConfigureForTest(Presets.Strong(), 25f, 123456);
            Assert.IsTrue(gc.StartRaid());
            yield return RunToResult(gc, 120f);
            Assert.AreEqual(pure.StateHash(), gc.Session.Battle.StateHash());

            gc.Retry();
            gc.ConfigureForTest(Presets.Weak(), 40f, 7);
            Assert.IsTrue(gc.StartRaid());
            yield return RunToResult(gc, 120f);
            Assert.AreEqual(RaidPhase.Result, gc.Session.Phase);
            Assert.AreEqual(Outcome.LoseWipedOut, gc.Session.Battle.Outcome);
            gc.Retry();
            Assert.AreEqual(RaidPhase.Deploy, gc.Session.Phase);
            // the controller's DW: QA lines are plain logs; any error or exception fails the test
            Assert.IsEmpty(_errors, string.Join("\n", _errors));
        }
    }
}
