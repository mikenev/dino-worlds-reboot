using System.Collections.Generic;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Taps judged on the browser's own clock (M3 goal 6, QA M2 note 1). The WebGL page records touchstart / touchmove /
    /// touchend / touchcancel with performance.now() and the touch position; this class turns that stream into taps, so a
    /// short press counts however slowly Unity's frames arrive. One finger, at most MaxMs real milliseconds, moved at most
    /// MaxMove pixels. Any second finger during the press (a pinch) or a cancel means no tap. A Reset event (sent when the
    /// page sees a lone finger go down, or loses focus) forgets fingers whose touchend never arrived.
    /// </summary>
    public sealed class RealTimeTaps
    {
        public const int Start = 0, Move = 1, End = 2, Cancel = 3, Reset = 4;
        public float MaxMs = 450f;
        public float MaxMove = 14f;

        public struct Tap { public float X, Y, Ms; }

        struct Down { public int Id; public float T, X, Y; public bool Moved; }
        readonly List<Down> _down = new List<Down>();
        bool _multi;

        public int FingersDown { get { return _down.Count; } }

        int Find(int id) { for (int i = 0; i < _down.Count; i++) if (_down[i].Id == id) return i; return -1; }

        /// <summary>Feed one browser touch event. Returns true and fills tap when it completes a tap.</summary>
        public bool Feed(int type, int id, float tMs, float x, float y, out Tap tap)
        {
            tap = default(Tap);
            int i = Find(id);
            switch (type)
            {
                case Start:
                    if (i >= 0) _down.RemoveAt(i);
                    if (_down.Count > 0) _multi = true;
                    _down.Add(new Down { Id = id, T = tMs, X = x, Y = y });
                    return false;
                case Move:
                    if (i < 0) return false;
                    var d = _down[i];
                    if (Far(d, x, y)) { d.Moved = true; _down[i] = d; }
                    return false;
                case End:
                {
                    if (i < 0) return false;
                    var e = _down[i];
                    _down.RemoveAt(i);
                    bool ok = !_multi && !e.Moved && !Far(e, x, y) && tMs - e.T <= MaxMs && tMs >= e.T;
                    if (_down.Count == 0) _multi = false;
                    if (!ok) return false;
                    tap = new Tap { X = e.X, Y = e.Y, Ms = tMs - e.T };
                    return true;
                }
                case Reset:   // the page saw no other finger on the screen (or lost focus): forget stale fingers
                    _down.Clear(); _multi = false;
                    return false;
                default:
                    if (i >= 0) _down.RemoveAt(i);
                    if (_down.Count == 0) _multi = false;
                    return false;
            }
        }

        bool Far(Down d, float x, float y) { float dx = x - d.X, dy = y - d.Y; return dx * dx + dy * dy > MaxMove * MaxMove; }
    }
}
