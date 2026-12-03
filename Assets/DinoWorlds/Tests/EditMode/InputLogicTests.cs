using NUnit.Framework;
using DinoWorlds.Game;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    public class TouchGestureTests
    {
        static TouchGestures.Finger[] F(params float[] xy)
        {
            var f = new TouchGestures.Finger[xy.Length / 2];
            for (int i = 0; i < f.Length; i++) f[i] = new TouchGestures.Finger { Id = i, X = xy[i * 2], Y = xy[i * 2 + 1] };
            return f;
        }

        [Test]
        public void AShortStillTouchIsATap()
        {
            var g = new TouchGestures();
            Assert.IsFalse(g.Update(0f, F(100, 200), 1).Tap);
            Assert.IsFalse(g.Update(0.1f, F(104, 203), 1).Tap);
            var r = g.Update(0.2f, F(), 0);
            Assert.IsTrue(r.Tap);
            Assert.AreEqual(104f, r.TapX); Assert.AreEqual(203f, r.TapY);
            Assert.IsFalse(g.Update(0.3f, F(), 0).Tap, "one tap per touch");
        }

        [Test]
        public void ASlowReleaseFrameStillCountsAsATap()
        {
            // WebGL on a slow device: the frame that sees the finger lift can arrive late
            var g = new TouchGestures();
            g.Update(0f, F(50, 60), 1);
            g.Update(0.05f, F(50, 60), 1);
            Assert.IsTrue(g.Update(0.9f, F(), 0).Tap);
        }

        [Test]
        public void ATapThatBeganAndEndedInOneFrameStillCounts()
        {
            var g = new TouchGestures();
            var r = g.Update(0f, F(), 0, true, 40f, 70f);
            Assert.IsTrue(r.Tap); Assert.AreEqual(40f, r.TapX); Assert.AreEqual(70f, r.TapY);
            Assert.IsFalse(g.Update(0.1f, F(), 0, false, 0f, 0f).Tap, "only once");
            // a lift that ends a tracked drag is not an extra tap
            g.Update(1f, F(10, 10), 1);
            g.Update(1.05f, F(90, 10), 1);
            Assert.IsFalse(g.Update(1.1f, F(), 0, true, 90f, 10f).Tap);
        }

        [Test]
        public void ACancelledTouchIsNotATap()
        {
            var g = new TouchGestures();
            g.Update(0f, F(10, 10), 1);
            g.Cancel();
            Assert.IsFalse(g.Update(0.1f, F(), 0).Tap);
        }

        [Test]
        public void ALongPressOrADragIsNotATap()
        {
            var g = new TouchGestures();
            g.Update(0f, F(100, 100), 1);
            g.Update(0.3f, F(100, 100), 1);
            g.Update(0.6f, F(100, 100), 1);
            Assert.IsFalse(g.Update(0.65f, F(), 0).Tap, "held too long");
            // two slow frames (WebGL reports the lift a frame late) is still a tap
            g.Update(1f, F(100, 100), 1);
            g.Update(1.7f, F(100, 100), 1);
            Assert.IsTrue(g.Update(1.75f, F(), 0).Tap, "slow-frame tap");
            g.Update(2f, F(100, 100), 1);
            var r = g.Update(2.05f, F(160, 100), 1);
            Assert.IsTrue(g.Dragging);
            Assert.AreEqual(60f, r.PanX);
            r = g.Update(2.1f, F(170, 90), 1);
            Assert.AreEqual(10f, r.PanX); Assert.AreEqual(-10f, r.PanY);
            Assert.IsFalse(g.Update(2.15f, F(), 0).Tap);
        }

        [Test]
        public void TwoFingersPinchAndPanWithoutJumping()
        {
            var g = new TouchGestures();
            g.Update(0f, F(100, 100), 1);
            var r = g.Update(0.05f, F(100, 100, 200, 100), 2);
            Assert.AreEqual(1f, r.Pinch, "the first two-finger frame only anchors");
            r = g.Update(0.1f, F(50, 100, 250, 100), 2);
            Assert.AreEqual(2f, r.Pinch, 1e-4);
            Assert.AreEqual(0f, r.PanX, 1e-4);
            r = g.Update(0.15f, F(60, 120, 260, 120), 2);
            Assert.AreEqual(10f, r.PanX, 1e-4); Assert.AreEqual(20f, r.PanY, 1e-4);
            r = g.Update(0.2f, F(260, 120), 1);
            Assert.AreEqual(0f, r.PanX, "lifting one finger does not jump the camera");
            Assert.IsFalse(g.Update(0.25f, F(), 0).Tap, "a pinch never ends in a tap");
        }
    }

    public class ScreenInputTests
    {
        [Test]
        public void ResultScreenIgnoresSpaceEnterAndWaitsBeforeRetry()
        {
            var gate = new ResultGate();
            Assert.IsFalse(gate.AcceptRetry(ResultGate.Key.Retry, 0f), "not showing");
            gate.Show(10f);
            gate.Show(10.5f);
            Assert.IsFalse(gate.AcceptRetry(ResultGate.Key.Confirm, 20f), "Space/Enter never retry");
            Assert.IsFalse(gate.AcceptRetry(ResultGate.Key.Retry, 10.5f), "too soon after the result appears");
            Assert.IsTrue(gate.AcceptRetry(ResultGate.Key.Retry, 10f + ResultGate.Delay));
            Assert.IsTrue(gate.AcceptHome(ResultGate.Key.Home, 11f));
            gate.Hide();
            Assert.IsFalse(gate.Ready(99f));
        }

        [Test]
        public void MouseEventsRightAfterATouchAreIgnored()
        {
            var f = new TouchMouseFilter();
            Assert.IsTrue(f.MouseAllowed(0f));
            f.OnTouch(5f);
            Assert.IsFalse(f.MouseAllowed(5.3f));
            Assert.IsTrue(f.MouseAllowed(5f + TouchMouseFilter.Window + 0.01f));
        }

        [Test]
        public void HudTextOnlyRebuildsWhenTheNumberChanges()
        {
            var c = new CachedInt(v => "AMBER " + v);
            var a = c.Get(400);
            for (int i = 0; i < 100; i++) Assert.AreSame(a, c.Get(400));
            Assert.AreEqual(1, c.Rebuilds);
            Assert.AreEqual("AMBER 401", c.Get(401));
            Assert.AreEqual(2, c.Rebuilds);
            var p = new CachedPair((x, y) => x + "/" + y);
            var s = p.Get(3, 9);
            Assert.AreSame(s, p.Get(3, 9));
            Assert.AreEqual("3/8", p.Get(3, 8));
        }

        [Test]
        public void CameraFocusIsClampedToEachIsle()
        {
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var isle = IsleLayout.ById(i);
                var b = Framing.Land(isle, 2f);
                Assert.Greater(b.MinX, -2.1f); Assert.Less(b.MaxX, isle.Width + 2.1f);
                float x = -500, z = 900;
                Framing.Clamp(b, ref x, ref z);
                Assert.AreEqual(b.MinX, x); Assert.AreEqual(b.MaxZ, z);
                var inc = Framing.Include(b, b.MinX - 3, b.MinZ - 1);
                Assert.AreEqual(b.MinX - 3, inc.MinX);
            }
            Assert.AreEqual(Framing.MaxDistance, Framing.ClampDistance(400));
            Assert.AreEqual(Framing.MinDistance, Framing.ClampDistance(1));
        }
    }
}
