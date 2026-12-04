using NUnit.Framework;
using DinoWorlds.Game;

namespace DinoWorlds.Tests
{
    /// <summary>M3 goal 6: taps are judged on the browser's real clock, not Unity's frame times.</summary>
    public class RealTimeTapTests
    {
        static bool Feed(RealTimeTaps t, int type, int id, float ms, float x, float y) { RealTimeTaps.Tap tap; return t.Feed(type, id, ms, x, y, out tap); }

        [Test]
        public void AShortPressIsATapAtItsStartPoint()
        {
            var t = new RealTimeTaps();
            Assert.IsFalse(Feed(t, RealTimeTaps.Start, 1, 1000f, 200f, 300f));
            RealTimeTaps.Tap tap;
            Assert.IsTrue(t.Feed(RealTimeTaps.End, 1, 1250f, 203f, 298f, out tap));
            Assert.AreEqual(200f, tap.X); Assert.AreEqual(300f, tap.Y); Assert.AreEqual(250f, tap.Ms, 0.01f);
            Assert.AreEqual(0, t.FingersDown);
        }

        [Test]
        public void SlowFramesDoNotMatterOnlyTheRealPressLength()
        {
            // a 250 ms press is a tap even if Unity only saw one frame every 600 ms (QA M2: presses >= 250 ms dropped at 3-6 fps)
            var t = new RealTimeTaps();
            Feed(t, RealTimeTaps.Start, 7, 0f, 50f, 50f);
            Assert.IsTrue(Feed(t, RealTimeTaps.End, 7, 250f, 50f, 50f));
            Feed(t, RealTimeTaps.Start, 8, 1000f, 50f, 50f);
            Assert.IsFalse(Feed(t, RealTimeTaps.End, 8, 1000f + t.MaxMs + 1f, 50f, 50f), "a long press is not a tap");
        }

        [Test]
        public void DragsPinchesAndCancelsAreNotTaps()
        {
            var t = new RealTimeTaps();
            Feed(t, RealTimeTaps.Start, 1, 0f, 0f, 0f);
            Feed(t, RealTimeTaps.Move, 1, 50f, 40f, 0f);
            Feed(t, RealTimeTaps.Move, 1, 80f, 1f, 0f);   // came back, but it was a drag
            Assert.IsFalse(Feed(t, RealTimeTaps.End, 1, 100f, 1f, 0f));

            Feed(t, RealTimeTaps.Start, 2, 200f, 0f, 0f);
            Feed(t, RealTimeTaps.Start, 3, 220f, 100f, 0f);
            Assert.IsFalse(Feed(t, RealTimeTaps.End, 3, 260f, 100f, 0f), "second finger of a pinch");
            Assert.IsFalse(Feed(t, RealTimeTaps.End, 2, 280f, 0f, 0f), "first finger of a pinch");

            Feed(t, RealTimeTaps.Start, 4, 400f, 0f, 0f);
            Assert.IsFalse(Feed(t, RealTimeTaps.Cancel, 4, 450f, 0f, 0f));
            Assert.IsFalse(Feed(t, RealTimeTaps.End, 4, 460f, 0f, 0f), "an end after a cancel is ignored");
            Assert.AreEqual(0, t.FingersDown);

            Feed(t, RealTimeTaps.Start, 5, 600f, 9f, 9f);
            Assert.IsTrue(Feed(t, RealTimeTaps.End, 5, 700f, 9f, 9f), "taps work again after a pinch");
        }

        [Test]
        public void AResetForgetsAFingerWhoseTouchEndNeverArrived()
        {
            // agy M3 review: a lost touchend (OS gesture, app switch) used to leave a finger down forever, so every later
            // press looked like a pinch. The page sends Reset before a lone finger's touchstart and on blur / hidden.
            var t = new RealTimeTaps();
            Feed(t, RealTimeTaps.Start, 1, 0f, 10f, 10f);   // its end is never seen
            Feed(t, RealTimeTaps.Reset, 0, 5000f, 0f, 0f);
            Assert.AreEqual(0, t.FingersDown);
            Feed(t, RealTimeTaps.Start, 2, 5000f, 20f, 20f);
            Assert.IsTrue(Feed(t, RealTimeTaps.End, 2, 5100f, 20f, 20f), "the next press is a tap again");
        }
    }
}
