using System;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Engine-free touch gesture reader. Feed it the fingers that are down each frame (screen pixels) and it reports
    /// a tap (one finger, short, barely moved), a one- or two-finger pan and a two-finger pinch. Nothing here touches the sim.
    /// </summary>
    public sealed class TouchGestures
    {
        public struct Finger { public int Id; public float X, Y; }

        public struct Result
        {
            public bool Tap; public float TapX, TapY;
            public float PanX, PanY;     // pixels moved this frame by the gesture centre
            public float Pinch;          // finger spread ratio this frame (1 = no change, >1 = fingers apart = zoom in)
            public bool Active;          // a finger is down
        }

        public float TapMaxMove = 14f;   // px (scaled by the caller for DPI)
        public float TapMaxTime = 0.45f; // s

        int _count, _framesDown;
        float _startX, _startY, _startT, _lastT, _lastX, _lastY, _lastSpread;
        float _lastCx, _lastCy;
        bool _dragging, _multi, _session;

        public bool Dragging { get { return _dragging; } }
        public bool InSession { get { return _session; } }

        /// <summary>The OS cancelled a touch (system gesture, call): end the session without a tap.</summary>
        public void Cancel() { _session = _dragging = _multi = false; _count = 0; }

        public Result Update(float time, Finger[] fingers, int count) { return Update(time, fingers, count, false, 0f, 0f); }

        /// <param name="liftedUnseen">a finger went down and up inside one frame (slow frame or fast tap), lifted at (liftX, liftY)</param>
        public Result Update(float time, Finger[] fingers, int count, bool liftedUnseen, float liftX, float liftY)
        {
            var r = new Result { Pinch = 1f, Active = count > 0 };
            if (count == 0 && !_session && liftedUnseen)
            {
                r.Tap = true; r.TapX = liftX; r.TapY = liftY;
                return r;
            }
            if (count == 0)
            {
                // Timed to the last frame the finger was seen down. Unity WebGL also reports the lift a frame late, so on a
                // slow device (a few fps) a still touch seen for at most 2 frames is still a tap whatever the clock says.
                if (_session && !_dragging && !_multi && (_lastT - _startT <= TapMaxTime || _framesDown <= 2))
                {
                    r.Tap = true; r.TapX = _lastX; r.TapY = _lastY;
                }
                _session = _dragging = _multi = false;
                _count = 0;
                return r;
            }

            if (!_session)
            {
                _session = true; _dragging = false; _multi = false; _framesDown = 0;
                _startX = _lastX = fingers[0].X; _startY = _lastY = fingers[0].Y; _startT = time;
            }
            _lastT = time;
            _framesDown++;

            if (count == 1)
            {
                float x = fingers[0].X, y = fingers[0].Y;
                if (_count >= 2) { _lastX = x; _lastY = y; }          // a finger lifted: re-anchor, no jump
                float dx = x - _startX, dy = y - _startY;
                if (!_dragging && !_multi && dx * dx + dy * dy > TapMaxMove * TapMaxMove) _dragging = true;
                if (_dragging || _multi) { r.PanX = x - _lastX; r.PanY = y - _lastY; }
                _lastX = x; _lastY = y;
            }
            else
            {
                float cx = (fingers[0].X + fingers[1].X) * 0.5f, cy = (fingers[0].Y + fingers[1].Y) * 0.5f;
                float sx = fingers[0].X - fingers[1].X, sy = fingers[0].Y - fingers[1].Y;
                float spread = (float)Math.Sqrt(sx * sx + sy * sy);
                if (!_multi || _count < 2) { _multi = true; _lastCx = cx; _lastCy = cy; _lastSpread = spread; }
                r.PanX = cx - _lastCx; r.PanY = cy - _lastCy;
                if (_lastSpread > 1f && spread > 1f) r.Pinch = spread / _lastSpread;
                _lastCx = cx; _lastCy = cy; _lastSpread = spread;
                _lastX = cx; _lastY = cy;
            }
            _count = count;
            return r;
        }
    }

    /// <summary>The result screen ignores Space/Enter (QA M1: mashing skipped it) and only retries after a short beat.</summary>
    public sealed class ResultGate
    {
        public const float Delay = 0.75f;
        float _shownAt = -1f;

        public void Show(float now) { if (_shownAt < 0) _shownAt = now; }
        public void Hide() { _shownAt = -1f; }
        public bool Showing { get { return _shownAt >= 0; } }
        public bool Ready(float now) { return _shownAt >= 0 && now - _shownAt >= Delay; }

        public enum Key { Other, Retry, Confirm, Home }

        /// <summary>Only an explicit Retry (R or the button) after the delay retries; Confirm keys (Space/Enter) do nothing here.</summary>
        public bool AcceptRetry(Key k, float now) { return k == Key.Retry && Ready(now); }
        public bool AcceptHome(Key k, float now) { return k == Key.Home && Ready(now); }
    }

    /// <summary>Browsers send emulated mouse events after a touch; ignore the mouse for a moment after any touch so a tap is not handled twice.</summary>
    public sealed class TouchMouseFilter
    {
        public const float Window = 0.8f;
        float _lastTouch = -99f;
        public void OnTouch(float now) { _lastTouch = now; }
        public bool MouseAllowed(float now) { return now - _lastTouch > Window; }
    }

    /// <summary>Caches a formatted string for an int so the HUD allocates only when the number changes (QA M1: per-frame GC).</summary>
    public sealed class CachedInt
    {
        readonly Func<int, string> _format;
        int _value = int.MinValue;
        string _text = "";
        public int Rebuilds { get; private set; }
        public CachedInt(Func<int, string> format) { _format = format; }
        public string Get(int v)
        {
            if (v != _value || Rebuilds == 0) { _value = v; _text = _format(v); Rebuilds++; }
            return _text;
        }
    }

    /// <summary>Two ints (e.g. "12 / 16").</summary>
    public sealed class CachedPair
    {
        readonly Func<int, int, string> _format;
        int _a = int.MinValue, _b = int.MinValue;
        string _text = "";
        public int Rebuilds { get; private set; }
        public CachedPair(Func<int, int, string> format) { _format = format; }
        public string Get(int a, int b)
        {
            if (a != _a || b != _b || Rebuilds == 0) { _a = a; _b = b; _text = _format(a, b); Rebuilds++; }
            return _text;
        }
    }

    /// <summary>Camera framing limits: the focus stays over land (plus a margin) so the isle can never be lost off-screen.</summary>
    public static class Framing
    {
        public struct Bounds { public float MinX, MaxX, MinZ, MaxZ; }

        public static Bounds Land(IsleLayout isle, float margin)
        {
            int minX = isle.Width, maxX = -1, minY = isle.Height, maxY = -1;
            for (int y = 0; y < isle.Height; y++)
                for (int x = 0; x < isle.Width; x++)
                    if (isle.At(x, y) != TileKind.Water)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
            return new Bounds { MinX = minX - margin, MaxX = maxX + 1 + margin, MinZ = minY - margin, MaxZ = maxY + 1 + margin };
        }

        public static Bounds Box(float minX, float maxX, float minZ, float maxZ) { return new Bounds { MinX = minX, MaxX = maxX, MinZ = minZ, MaxZ = maxZ }; }

        /// <summary>Also keeps the default framing focus reachable even if it sits outside the land box (it is nudged for the tray).</summary>
        public static Bounds Include(Bounds b, float x, float z)
        {
            return new Bounds { MinX = Math.Min(b.MinX, x), MaxX = Math.Max(b.MaxX, x), MinZ = Math.Min(b.MinZ, z), MaxZ = Math.Max(b.MaxZ, z) };
        }

        public static void Clamp(Bounds b, ref float x, ref float z)
        {
            x = x < b.MinX ? b.MinX : x > b.MaxX ? b.MaxX : x;
            z = z < b.MinZ ? b.MinZ : z > b.MaxZ ? b.MaxZ : z;
        }

        public const float MinDistance = 16f, MaxDistance = 74f;   // M4: a phone-sized deploy view needs to zoom out far enough to fit every shore ring above the tray
        public static float ClampDistance(float d) { return d < MinDistance ? MinDistance : d > MaxDistance ? MaxDistance : d; }
    }
}
