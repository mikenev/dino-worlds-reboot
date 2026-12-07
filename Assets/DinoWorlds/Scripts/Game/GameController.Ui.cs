using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>
    /// IMGUI screens styled after DW_DeployTray_UIMock.png. Buttons are drawn by hand and fire from one shared pointer click
    /// (mouse or touch tap), so touch never depends on emulated mouse events. Styles and changing strings are cached so the
    /// HUD does not allocate every frame (QA M1).
    /// </summary>
    public sealed partial class GameController
    {
        const float TrayHeight = 150f;
        static readonly Color Navy = new Color(0.10f, 0.13f, 0.27f, 0.94f);
        static readonly Color NavyLine = new Color(0.95f, 0.96f, 1f);
        static readonly Color Gold = new Color(1f, 0.80f, 0.20f);
        static readonly Color Orange = new Color(1f, 0.55f, 0.15f);
        static readonly Color Ink = new Color(0.10f, 0.12f, 0.24f);
        static readonly Color LockedGrey = new Color(0.30f, 0.33f, 0.42f);
        static readonly Color Mint = new Color(0.45f, 0.88f, 0.30f);
        static readonly Color PlayerBlue = new Color(0.18f, 0.53f, 0.94f);
        static readonly Color Dim = new Color(0.05f, 0.07f, 0.15f, 0.62f);
        static readonly Color SoftWhite = new Color(0.86f, 0.89f, 0.97f);

        float _dpr = 1f, _dprAt = -9f;
        int _touchDevice = -1;

        /// <summary>A phone: touch hardware and a small screen in CSS pixels (QA M2: the UI was tiny on a phone).</summary>
        bool PhoneLayout
        {
            get
            {
                if (_touchDevice < 0) _touchDevice = DW_IsTouchDevice();
                if (!(_touchSeen || _touchDevice == 1 || Application.isMobilePlatform)) return false;
                return Mathf.Min(Screen.width, Screen.height) / Dpr < 600f;
            }
        }

        float Dpr
        {
            get
            {
                if (Time.unscaledTime - _dprAt > 1f) { _dprAt = Time.unscaledTime; _dpr = Mathf.Clamp(DW_DevicePixelRatio(), 1f, 4f); }
                return _dpr;
            }
        }

        /// <summary>Desktop: the 1280x720 design scaled to the window. Phone: sized in CSS pixels so a 390 px tall landscape
        /// phone gets about 0.9 of the desktop layout per CSS pixel (buttons ~50 CSS px), not 0.5.</summary>
        float UiScale
        {
            get
            {
                if (PhoneLayout)
                {
                    float d = Dpr, cssW = Screen.width / d, cssH = Screen.height / d;
                    return d * Mathf.Clamp(Mathf.Min(cssH / 400f, cssW / 960f), 0.62f, 1.15f);
                }
                return Mathf.Max(0.62f, Mathf.Min(Screen.height / 720f, Screen.width / 1280f));
            }
        }

        /// <summary>Little vertical room (a landscape phone): drop optional panels.</summary>
        bool Compact { get { return Screen.height / UiScale < 560f; } }

        // ---- style cache (one GUIStyle per font/size/colour/anchor/wrap, built once per UI scale)
        struct StyleKey : IEquatable<StyleKey>
        {
            public int Font, Size, Anchor; public uint Rgba; public bool Wrap;
            public bool Equals(StyleKey o) { return Font == o.Font && Size == o.Size && Anchor == o.Anchor && Rgba == o.Rgba && Wrap == o.Wrap; }
            public override bool Equals(object o) { return o is StyleKey && Equals((StyleKey)o); }
            public override int GetHashCode() { unchecked { return ((Font * 397 ^ Size) * 397 ^ Anchor) * 397 ^ (int)Rgba ^ (Wrap ? 1 : 0); } }
        }
        readonly Dictionary<StyleKey, GUIStyle> _textStyles = new Dictionary<StyleKey, GUIStyle>();

        GUIStyle _panel, _pill, _card, _cardSel, _cardLocked, _btnOrange, _btnBlue, _btnInk, _btnGrey, _btnGreen, _barBack, _barFill, _chip, _dimStyle;
        Texture2D _white;
        float _uiScaleBuilt;
        readonly List<Texture2D> _uiTextures = new List<Texture2D>();

        // ---- rects that block world clicks: filled during Repaint, read by Update on the next frame
        const int MaxRects = 160;
        readonly Rect[] _uiRectsNow = new Rect[MaxRects], _uiRectsLast = new Rect[MaxRects];
        int _uiRectNow, _uiRectCount;
        // ---- buttons drawn this repaint (QA: DW:UI id centre-x centre-y as fractions of the screen)
        readonly string[] _btnIds = new string[MaxRects];
        readonly Rect[] _btnRects = new Rect[MaxRects];
        readonly bool[] _btnOn = new bool[MaxRects];
        int _btnCount;
        int _uiSignature;
        readonly GUIContent _content = new GUIContent();

        // ---- cached strings
        readonly CachedPair _amberText = new CachedPair((a, c) => a + " / " + c);
        readonly CachedInt _shardText = new CachedInt(v => v.ToString(CultureInfo.InvariantCulture));
        // M5: the HUD and the result screen both show ELAPSED time against the limit ("1:23 / 2:30")
        readonly CachedInt _clockText = new CachedInt(s => (s / 60) + ":" + (s % 60).ToString("00") + " / " + (Rules.MaxRaidTicks / Rules.TickHz / 60) + ":" + (Rules.MaxRaidTicks / Rules.TickHz % 60).ToString("00"));
        readonly CachedPair _dinosText = new CachedPair((a, b) => "DINOS " + a + "/" + b);
        readonly CachedPair _heartText = new CachedPair((hp, down) => hp + "   \u00b7   DEFENSES DOWN " + down);
        // M4: SPACE (what the craft and the flock cap count) and DINOS (heads) are named apart; "FLOCK 12/12" next to "DINOS 9/9" read like 3 went missing
        readonly CachedPair _craftInfo = new CachedPair((c, sp) => "CRAFT " + ((c >> 8) & 0xff) + "/" + Rules.MaxCraft + "  \u00b7  THIS CRAFT " + (c & 0xff) + "/" + Rules.CraftSpace + "  \u00b7  SPACE " + (sp >> 8) + "/" + (sp & 0xff) + " (" + (c >> 16) + (c >> 16 == 1 ? " DINO)" : " DINOS)"));
        readonly CachedInt[] _countText = { new CachedInt(v => "x" + v), new CachedInt(v => "x" + v), new CachedInt(v => "x" + v), new CachedInt(v => "x" + v) };
        static readonly string[] LevelText = { "Lv0", "Lv1", "Lv2", "Lv3", "Lv4" };
        readonly Dictionary<int, string> _costText = new Dictionary<int, string>();
        string _plateTitle = "", _plateSub = "";
        int _plateFor = -2;
        readonly CachedInt _resultLoot = new CachedInt(v => "+" + v);
        readonly CachedInt _resultShards = new CachedInt(v => "+" + v);
        string _resultWhy = "", _resultTip = "", _resultNote = "";
        int _noteFor = -1, _noteLost = -1;
        int _resultFor = -1;

        string Cost(int v, string unit)
        {
            int key = v * 8 + (unit == "amber" ? 1 : unit == "shards" ? 2 : unit == "train" ? 3 : 4);
            string s;
            if (!_costText.TryGetValue(key, out s))
            {
                s = unit == "train" ? "TRAIN \u00b7 " + v + " shards" : unit.Length == 0 ? v.ToString(CultureInfo.InvariantCulture) : v + " " + unit;
                _costText[key] = s;
            }
            return s;
        }

        Texture2D Rounded(int size, int radius, Color fill, Color border, int borderPx)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float outer = Mathf.Clamp01(radius - d + 0.5f);
                    float inner = Mathf.Clamp01(radius - borderPx - d + 0.5f);
                    var c = Color.Lerp(border, fill, inner);
                    c.a *= outer;
                    px[y * size + x] = c;
                }
            t.SetPixels(px); t.Apply();
            _uiTextures.Add(t);
            return t;
        }

        GUIStyle Box(Color fill, Color border, int radius, int borderPx)
        {
            int size = radius * 2 + 4;
            return new GUIStyle { normal = { background = Rounded(size, radius, fill, border, borderPx) }, border = new RectOffset(radius + 1, radius + 1, radius + 1, radius + 1) };
        }

        GUIStyle Text(Font f, int size, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool wrap = false)
        {
            var key = new StyleKey { Font = f != null ? f.GetInstanceID() : 0, Size = Mathf.Max(8, size), Anchor = (int)a, Rgba = Pack(c), Wrap = wrap };
            GUIStyle st;
            if (_textStyles.TryGetValue(key, out st)) return st;
            st = new GUIStyle { font = f, fontSize = key.Size, alignment = a, wordWrap = wrap, richText = false, clipping = TextClipping.Overflow };
            st.normal.textColor = c;
            _textStyles[key] = st;
            return st;
        }

        static uint Pack(Color c)
        {
            Color32 k = c;
            return (uint)(k.r << 24 | k.g << 16 | k.b << 8 | k.a);
        }

        GUIStyle T(float px, Color c, TextAnchor a = TextAnchor.MiddleLeft) { return Text(TitleFont, Mathf.RoundToInt(px * UiScale), c, a); }
        GUIStyle B(float px, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool wrap = false) { return Text(BodyFont, Mathf.RoundToInt(px * UiScale), c, a, wrap); }

        void EnsureStyles()
        {
            float s = UiScale;
            if (_panel != null && Mathf.Approximately(s, _uiScaleBuilt)) return;
            _uiScaleBuilt = s;
            foreach (var t in _uiTextures) if (t != null) Destroy(t);
            _uiTextures.Clear();
            _textStyles.Clear();
            int R(float v) { return Mathf.Max(2, Mathf.RoundToInt(v * s)); }
            _panel = Box(Navy, NavyLine, R(16), R(3));
            _pill = Box(Color.white, Ink, R(16), R(2));
            _card = Box(new Color(0.94f, 0.96f, 1f), new Color(0.75f, 0.80f, 0.92f), R(12), R(3));
            _cardSel = Box(new Color(0, 0, 0, 0), Gold, R(14), R(5));
            _cardLocked = Box(LockedGrey, new Color(0.55f, 0.58f, 0.68f), R(12), R(3));
            _btnOrange = Box(Orange, Color.white, R(16), R(4));
            _btnBlue = Box(PlayerBlue, Color.white, R(14), R(3));
            _btnGreen = Box(new Color(0.30f, 0.70f, 0.28f), Color.white, R(14), R(3));
            _btnInk = Box(Ink, Color.white, R(13), R(2));
            _btnGrey = Box(new Color(0.40f, 0.43f, 0.52f), new Color(0.7f, 0.72f, 0.8f), R(14), R(3));
            _chip = Box(Gold, Color.white, R(8), R(2));
            _barBack = Box(new Color(0.05f, 0.07f, 0.15f), Color.white, R(7), R(2));
            _barFill = Box(Color.white, Color.white, R(6), 0);
            _white = new Texture2D(2, 2); var w = new Color[4]; for (int i = 0; i < 4; i++) w[i] = Color.white; _white.SetPixels(w); _white.Apply(); _uiTextures.Add(_white);
            _dimStyle = new GUIStyle { normal = { background = _white } };
        }

        void OnDestroy()
        {
            foreach (var t in _uiTextures) if (t != null) Destroy(t);
            _uiTextures.Clear();
        }

        // ------------------------------------------------------------------ drawing helpers

        bool Repaint { get { return Event.current.type == EventType.Repaint; } }

        void Block(Rect r) { if (Repaint && _uiRectNow < MaxRects) _uiRectsNow[_uiRectNow++] = r; }

        void Panel(Rect r, GUIStyle st) { Block(r); if (Repaint) st.Draw(r, false, false, false, false); }

        void Tinted(Rect r, GUIStyle st, Color c) { if (!Repaint) return; var o = GUI.color; GUI.color = c; st.Draw(r, false, false, false, false); GUI.color = o; }

        void Label(Rect r, string s, GUIStyle st) { if (Repaint) st.Draw(r, TempContent(s), false, false, false, false); }

        GUIContent TempContent(string s) { _content.text = s; _content.image = null; return _content; }

        float TextWidth(string s, GUIStyle st) { return st.CalcSize(TempContent(s)).x; }

        void Icon(Rect r, Texture2D t, Color fallback)
        {
            if (!Repaint) return;
            if (t != null) GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
            else Tinted(r, _chip, fallback);
        }

        /// <summary>A hand-drawn button: fires once on a click/tap inside it (mouse or touch), during Repaint.</summary>
        bool Button(string id, Rect r, GUIStyle bg, string label, GUIStyle text, bool enabled = true, float shake = 0f)
        {
            if (shake > 0) r.x += Mathf.Sin(Time.unscaledTime * 60f) * 6f * UiScale * Mathf.Clamp01(shake * 2f);
            Block(r);
            if (!Repaint) return false;
            if (_btnCount < MaxRects) { _btnIds[_btnCount] = id; _btnRects[_btnCount] = r; _btnOn[_btnCount] = enabled; _btnCount++; }
            bool hover = _hoverValid && r.Contains(_hoverGui);
            var o = GUI.color;
            if (!enabled) GUI.color = new Color(0.75f, 0.75f, 0.8f, 0.85f);
            else if (hover) GUI.color = new Color(1.08f, 1.08f, 1.08f, 1f);
            bg.Draw(r, false, false, false, false);
            GUI.color = o;
            if (label != null) text.Draw(r, TempContent(label), false, false, false, false);
            if (_uiClick && r.Contains(_uiClickPos))
            {
                _uiClick = false;
                return true;   // disabled buttons still fire so their handler can explain why
            }
            return false;
        }

        void Wallet(Rect r)
        {
            float s = UiScale;
            Panel(r, _panel);
            var roost = Game.Roost;
            float ic = r.height - 12 * s;
            Icon(new Rect(r.x + 10 * s, r.y + 6 * s, ic, ic), Art.IconAmber, Gold);
            bool full = roost.Amber >= roost.AmberCap;
            Label(new Rect(r.x + 16 * s + ic, r.y, r.width * 0.5f, r.height), _amberText.Get(roost.Amber, roost.AmberCap), T(18, full ? Toy.Coral : Gold));
            AmberFullChip(new Rect(r.x, r.yMax + 6 * s, r.width, 26 * s));
            float mid = r.x + r.width * 0.58f;
            Icon(new Rect(mid, r.y + 6 * s, ic, ic), Art.IconShards, SoftWhite);
            Label(new Rect(mid + ic + 6 * s, r.y, r.width * 0.4f, r.height), _shardText.Get(roost.Shards), T(18, SoftWhite));
        }

        /// <summary>M5: the storage-full warning lives in the HUD too, not only on the result screen (loot over the cap is lost).</summary>
        void AmberFullChip(Rect r)
        {
            bool full = Game.Roost.Amber >= Game.Roost.AmberCap;
            if (QaMode && Repaint && full != _qaAmberFull) { _qaAmberFull = full; Debug.Log("DW:AMBER-FULL " + (full ? 1 : 0)); }
            if (!full) return;
            if (Repaint) { Tinted(r, _chip, Gold); B(13, Ink, TextAnchor.MiddleCenter).Draw(r, TempContent("AMBER STORAGE FULL \u00b7 extra loot is lost"), false, false, false, false); }
        }
        bool _qaAmberFull;

        void Plate(string title, string sub)
        {
            float s = UiScale;
            if (Compact)
            {
                // short screens: one line, so the isle's shore rings have room
                var small = new Rect(14 * s, 10 * s, 300 * s, 42 * s);
                Panel(small, _panel);
                Label(new Rect(small.x + 14 * s, small.y, small.width, small.height), title, T(20, Gold));
                return;
            }
            var plate = new Rect(14 * s, 12 * s, 380 * s, 70 * s);
            Panel(plate, _panel);
            Label(new Rect(plate.x + 16 * s, plate.y + 4 * s, plate.width, 36 * s), title, T(24, Gold));
            Label(new Rect(plate.x + 16 * s, plate.y + 38 * s, plate.width - 24 * s, 24 * s), sub, B(14, Color.white));
        }

        void Toasts()
        {
            if (_toastT <= 0 || string.IsNullOrEmpty(_toast)) return;
            float s = UiScale;
            var st = B(16, Ink, TextAnchor.MiddleCenter);
            float w = Mathf.Min(Screen.width - 40 * s, TextWidth(_toast, st) + 40 * s);
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, (Compact ? 58 : 92) * s, w, 40 * s);
            var o = GUI.color; GUI.color = new Color(1, 1, 1, Mathf.Clamp01(_toastT * 2f));
            if (Repaint) { _pill.Draw(r, false, false, false, false); st.Draw(r, TempContent(_toast), false, false, false, false); }
            GUI.color = o;
        }

        // ------------------------------------------------------------------ OnGUI

        void OnGUI()
        {
            EnsureStyles();
            if (Repaint) { _uiRectNow = 0; _btnCount = 0; }
            if (Portrait) DrawRotate();
            else switch (Game.Screen)
            {
                case GameScreen.Home: DrawHome(); break;
                case GameScreen.Map: DrawHome(); DrawMap(); break;
                default: DrawRaid(); break;
            }
            Toasts();
            if (Repaint)
            {
                Array.Copy(_uiRectsNow, _uiRectsLast, _uiRectNow);
                _uiRectCount = _uiRectNow;
                _uiClick = false;   // a click that hit no button this frame is dropped
                if (QaMode) QaLogUi();
            }
        }

        void QaLogUi()
        {
            int sig = 17;
            for (int i = 0; i < _btnCount; i++)
                unchecked { sig = sig * 31 + _btnIds[i].GetHashCode(); sig = sig * 31 + (int)(_btnRects[i].center.x / 4) * 7 + (int)(_btnRects[i].center.y / 4); sig = sig * 3 + (_btnOn[i] ? 1 : 0); }
            if (sig == _uiSignature) return;
            _uiSignature = sig;
            for (int i = 0; i < _btnCount; i++)
            {
                var c = _btnRects[i].center;
                Debug.Log("DW:UI " + _btnIds[i] + " " + (c.x / Screen.width).ToString("0.0000", CultureInfo.InvariantCulture) + " " + (c.y / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture) + " " + (_btnOn[i] ? 1 : 0));
            }
            Debug.Log("DW:UI-END " + Game.Screen + " " + _btnCount + " scale=" + UiScale.ToString("0.00", CultureInfo.InvariantCulture) + " dpr=" + Dpr.ToString("0.##", CultureInfo.InvariantCulture) + " phone=" + (PhoneLayout ? 1 : 0) + " screen=" + Screen.width + "x" + Screen.height);
        }

        // ------------------------------------------------------------------ HOME

        static readonly BuildingKind[] Buildable = { BuildingKind.AmberPit, BuildingKind.Workshop, BuildingKind.Nest };
        static readonly string[] BuildIds = { "home.build.AmberPit", "home.build.Workshop", "home.build.Nest" };
        static readonly string[] TrainIds = { "home.train.V", "home.train.A", "home.train.D", "home.train.T" };
        static readonly string[] AddIds = { "raid.add.V", "raid.add.A", "raid.add.D", "raid.add.T" };
        static readonly string[] SubIds = { "raid.sub.V", "raid.sub.A", "raid.sub.D", "raid.sub.T" };
        static readonly string[] CardIds = { "raid.card.V", "raid.card.A", "raid.card.D", "raid.card.T" };
        static readonly string[] IsleIds = { "map.isle0", "map.isle1", "map.isle2", "map.isle3" };

        Texture2D CardArt(DinoKind k)
        {
            switch (k) { case DinoKind.Velociraptor: return Art.CardRaptor; case DinoKind.Ankylosaurus: return Art.CardAnkylo; case DinoKind.Dilophosaurus: return Art.CardDilo; default: return Art.CardTRex; }
        }

        void DrawHome()
        {
            float s = UiScale;
            var roost = Game.Roost;
            Plate("HOME ROOST", Moving ? "Tap a free spot on the grid to move it." : "Build, train your flock, then RAID!");
            Wallet(new Rect(Screen.width - 14 * s - 300 * s, 12 * s, 300 * s, 46 * s));

            // level tags over buildings
            if (Game.Screen == GameScreen.Home)
                foreach (var b in roost.Buildings)
                {
                    if (b.Kind == BuildingKind.Nest || b.Kind == BuildingKind.RoostHeart) continue;
                    var p = GuiPoint(_home.LabelPoint(b));
                    var r = new Rect(p.x - 24 * s, p.y - 14 * s, 48 * s, 24 * s);
                    if (Repaint) { _chip.Draw(r, false, false, false, false); T(14, Ink, TextAnchor.MiddleCenter).Draw(r, TempContent(LevelText[Mathf.Clamp(b.Level, 0, 4)]), false, false, false, false); }
                }

            if (Game.Screen != GameScreen.Home) return;
            CameraHelp(s);
            if (Selected != null) DrawBuildingPanel(Selected);

            // bottom tray: BUILD | FLOCK | RAID
            float trayH = TrayHeight * s;
            float y = Screen.height - trayH - 12 * s;
            float buildW = 200 * s, cardW = 124 * s, raidW = 170 * s, gap = 12 * s;
            float total = buildW + 4 * (cardW + 8 * s) + raidW + gap * 2 + 28 * s;
            float x = Mathf.Max(8 * s, Screen.width * 0.5f - total * 0.5f);
            var tray = new Rect(x, y, total, trayH);
            Panel(tray, _panel);
            Label(new Rect(tray.x + 14 * s, tray.y + 4 * s, 200 * s, 22 * s), "BUILD", T(15, Gold));
            for (int i = 0; i < Buildable.Length; i++)
            {
                var k = Buildable[i];
                var r = new Rect(tray.x + 12 * s, tray.y + 28 * s + i * 38 * s, buildW - 8 * s, 34 * s);
                bool limit = k == BuildingKind.Nest ? roost.CountOf(k) >= Roost.MaxNests : roost.CountOf(k) >= 1;
                bool can = !limit && roost.Amber >= Roost.BuildCost(k);
                if (Button(BuildIds[i], r, can ? _btnBlue : _btnGrey, null, null, can)) BuildNew(k);
                Label(new Rect(r.x + 10 * s, r.y, r.width, r.height), BuildName(k), T(14, Color.white));
                Label(new Rect(r.x, r.y, r.width - 10 * s, r.height), limit ? "BUILT" : Cost(Roost.BuildCost(k), "amber"), B(13, limit ? SoftWhite : Gold, TextAnchor.MiddleRight));
            }
            float fx = tray.x + buildW + gap + 8 * s;
            Label(new Rect(fx, tray.y + 4 * s, 300 * s, 22 * s), "FLOCK", T(15, Gold));
            for (int k = 0; k < Rules.SpeciesCount; k++)
            {
                var r = new Rect(fx + k * (cardW + 8 * s), tray.y + 28 * s, cardW, trayH - 38 * s);
                FlockCard(r, (DinoKind)k);
            }
            var raid = new Rect(tray.xMax - raidW - 12 * s, tray.y + 18 * s, raidW, trayH - 36 * s);
            if (Button("home.raid", raid, _btnOrange, "RAID!", T(34, Color.white, TextAnchor.MiddleCenter))) OpenMap();
            Label(new Rect(raid.x, raid.yMax - 26 * s, raid.width, 22 * s), "pick an isle (M)", B(12, Color.white, TextAnchor.MiddleCenter));
        }

        static string BuildName(BuildingKind k)
        {
            switch (k) { case BuildingKind.AmberPit: return "AMBER PIT"; case BuildingKind.Workshop: return "WORKSHOP"; default: return "NEST"; }
        }

        void FlockCard(Rect r, DinoKind k)
        {
            float s = UiScale;
            var roost = Game.Roost;
            bool hatched = roost.IsHatched(k);
            if (!hatched)
            {
                Panel(r, _cardLocked);
                Label(new Rect(r.x, r.y + 8 * s, r.width, 22 * s), ShortName(k), T(14, SoftWhite, TextAnchor.MiddleCenter));
                Label(new Rect(r.x, r.y + 34 * s, r.width, 22 * s), "LOCKED", T(16, SoftWhite, TextAnchor.MiddleCenter));
                Label(new Rect(r.x, r.yMax - 30 * s, r.width, 22 * s), k == DinoKind.Dilophosaurus ? "Hatchery Lv2" : "Hatchery Lv3", B(12, SoftWhite, TextAnchor.MiddleCenter));
                return;
            }
            Panel(r, _card);
            var art = CardArt(k);
            if (art != null && Repaint) GUI.DrawTexture(new Rect(r.x + 6 * s, r.y + 4 * s, r.width - 12 * s, r.height * 0.5f), art, ScaleMode.ScaleAndCrop);
            Label(new Rect(r.x, r.y + r.height * 0.5f + 2 * s, r.width, 18 * s), ShortName(k), T(13, Ink, TextAnchor.MiddleCenter));
            int lv = roost.DinoLevel[(int)k];
            var tag = new Rect(r.xMax - 40 * s, r.y + 6 * s, 34 * s, 20 * s);
            if (Repaint) { _chip.Draw(tag, false, false, false, false); T(12, Ink, TextAnchor.MiddleCenter).Draw(tag, TempContent(LevelText[lv]), false, false, false, false); }
            int cost = Roost.DinoUpgradeCost(lv);
            var btn = new Rect(r.x + 6 * s, r.yMax - 30 * s, r.width - 12 * s, 26 * s);
            var check = roost.CheckDinoUpgrade(k);
            if (cost < 0) Label(btn, "MAX LEVEL", B(12, Ink, TextAnchor.MiddleCenter));
            else
            {
                string label = check == SpendResult.NeedsWorkshop ? WorkshopNeedText(roost, lv) : Cost(cost, "train");
                if (QaMode && Repaint && _qaCardText[(int)k] != label) { _qaCardText[(int)k] = label; Debug.Log("DW:CARD " + k + " " + label); }
                if (Button(TrainIds[(int)k], btn, check == SpendResult.Ok ? _btnGreen : _btnGrey, label, B(12, Color.white, TextAnchor.MiddleCenter), check == SpendResult.Ok)) UpgradeDino(k);
            }
        }

        readonly string[] _qaCardText = new string[4];

        /// <summary>M4: say what to do. "NEEDS WORKSHOP" on a fresh roost read like the dino itself was locked.</summary>
        static string WorkshopNeedText(Roost roost, int level)
        {
            int need = Roost.WorkshopLevelFor(level + 1);
            return roost.WorkshopLevel <= 0 ? "BUILD A WORKSHOP" : "WORKSHOP LV" + need;
        }

        static string ShortName(DinoKind k)
        {
            switch (k) { case DinoKind.Velociraptor: return "RAPTOR"; case DinoKind.Ankylosaurus: return "ANKYLO"; case DinoKind.Dilophosaurus: return "DILO"; default: return "T. REX"; }
        }

        static readonly string[] _nestText = new string[Rules.MaxCraft * Rules.CraftSpace + 1];
        static string NestText(int cap)   // cached: OnGUI asks every frame
        {
            int max = Rules.MaxCraft * Rules.CraftSpace;
            if (cap >= max) cap = max;
            if (cap < 0) cap = 0;
            return _nestText[cap] ?? (_nestText[cap] = cap >= max ? "+1 flock space. The flock is at its max (" + max + "): four full craft." : "+1 flock space for your raids (flock now " + cap + ", max " + max + ").");
        }

        static string BuildingEffect(Roost r, Building b)
        {
            switch (b.Kind)
            {
                case BuildingKind.RoostHeart: return "Your home. Nobody raids it: this is a PvE campaign.";
                case BuildingKind.Hatchery: return b.Level == 1 ? "Flock space +0 (Nests add 1 each). Level 2 hatches Dilophosaurus (+2 space)." : b.Level == 2 ? "Flock space +2. Level 3 hatches Tyrannosaurus (+2 space)." : "Flock space +4. Every species hatched.";
                case BuildingKind.AmberPit: return b.Level < 3 ? "Stores more Amber (+1500 per level)." : "Amber storage maxed.";
                case BuildingKind.Workshop: return b.Level == 1 ? "Trains dinos to level 2. Level 2 trains to level 3." : "Trains dinos up to level 3.";
                case BuildingKind.Nest: return NestText(r.PopulationCap);
                default: return "";
            }
        }

        void DrawBuildingPanel(Building b)
        {
            float s = UiScale;
            var roost = Game.Roost;
            var r = new Rect(Screen.width - 14 * s - 300 * s, Mathf.Max(70 * s, Mathf.Min((roost.Amber >= roost.AmberCap ? 96 : 70) * s, Screen.height - 162 * s - 196 * s - 4 * s)), 300 * s, 196 * s);   // clear of the storage-full chip, never under the bottom tray (agy 2)
            Panel(r, _panel);
            Label(new Rect(r.x + 16 * s, r.y + 8 * s, r.width, 30 * s), Roost.NameOf(b.Kind), T(22, Gold));
            Label(new Rect(r.x, r.y + 8 * s, r.width - 16 * s, 30 * s), LevelText[Mathf.Clamp(b.Level, 0, 4)], T(18, Color.white, TextAnchor.MiddleRight));
            Label(new Rect(r.x + 16 * s, r.y + 40 * s, r.width - 32 * s, 54 * s), BuildingEffect(roost, b), B(13, Color.white, TextAnchor.UpperLeft, true));
            int cost = Roost.UpgradeCost(b.Kind, b.Level);
            var up = new Rect(r.x + 14 * s, r.y + 100 * s, r.width - 28 * s, 40 * s);
            if (cost >= 0)
            {
                bool can = roost.Amber >= cost;
                if (Button("home.upgrade", up, can ? _btnOrange : _btnGrey, null, null, can)) UpgradeSelected();
                Label(new Rect(up.x + 12 * s, up.y, up.width, up.height), "UPGRADE", T(18, Color.white));
                Label(new Rect(up.x, up.y, up.width - 12 * s, up.height), Cost(cost, "amber"), B(14, Color.white, TextAnchor.MiddleRight));
            }
            else Label(up, "TOP LEVEL", T(16, SoftWhite, TextAnchor.MiddleCenter));
            var mv = new Rect(r.x + 14 * s, r.yMax - 48 * s, (r.width - 40 * s) * 0.5f, 36 * s);
            if (Button("home.move", mv, Moving ? _btnGreen : _btnBlue, Moving ? "PLACING..." : "MOVE", T(15, Color.white, TextAnchor.MiddleCenter))) ToggleMove();
            var cl = new Rect(mv.xMax + 12 * s, mv.y, mv.width, mv.height);
            if (Button("home.close", cl, _btnInk, "CLOSE", T(15, Color.white, TextAnchor.MiddleCenter))) { Selected = null; Moving = false; }
        }

        // ------------------------------------------------------------------ MAP

        void DrawMap()
        {
            float s = UiScale;
            if (Repaint) { var o = GUI.color; GUI.color = Dim; _dimStyle.Draw(new Rect(0, 0, Screen.width, Screen.height), false, false, false, false); GUI.color = o; }
            Block(new Rect(0, 0, Screen.width, Screen.height));
            bool compact = Compact;
            Label(new Rect(0, (compact ? 10 : 90) * s, Screen.width, 50 * s), "CHOOSE AN ISLE TO RAID", T(compact ? 30 : 36, Gold, TextAnchor.MiddleCenter));
            float cw = Mathf.Min(270 * s, (Screen.width - 60 * s) / 4f - 12 * s), ch = 330 * s;
            float total = 4 * cw + 3 * 14 * s;
            float x0 = Screen.width * 0.5f - total * 0.5f, y0 = Mathf.Max((compact ? 66 : 150) * s, Screen.height * 0.5f - ch * 0.5f + 20 * s);
            var roost = Game.Roost;
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var info = IsleLayout.InfoOf(i);
                var r = new Rect(x0 + i * (cw + 14 * s), y0, cw, ch);
                bool open = roost.IsleUnlocked(i);
                Panel(r, open ? _panel : _cardLocked);
                Label(new Rect(r.x + 14 * s, r.y + 10 * s, r.width, 24 * s), IsleLabel(i), T(16, open ? Orange : SoftWhite));
                Label(new Rect(r.x + 14 * s, r.y + 34 * s, r.width - 20 * s, 34 * s), info.Name, T(22, open ? Gold : SoftWhite));
                Label(new Rect(r.x + 14 * s, r.y + 72 * s, r.width - 28 * s, 90 * s), info.Blurb, B(14, Color.white, TextAnchor.UpperLeft, true));
                Label(new Rect(r.x + 14 * s, r.y + 170 * s, r.width, 22 * s), "LOOT", T(14, Gold));
                float ic = 24 * s;
                Icon(new Rect(r.x + 14 * s, r.y + 196 * s, ic, ic), Art.IconAmber, Gold);
                Label(new Rect(r.x + 20 * s + ic, r.y + 196 * s, 90 * s, ic), Cost(info.LootAmber, ""), T(16, Gold));
                Icon(new Rect(r.x + r.width * 0.52f, r.y + 196 * s, ic, ic), Art.IconShards, SoftWhite);
                Label(new Rect(r.x + r.width * 0.52f + ic + 6 * s, r.y + 196 * s, 90 * s, ic), Cost(info.LootShards, ""), T(16, SoftWhite));
                string status = roost.Cleared[i] ? "CLEARED" : open ? "FIRST CLEAR +50%" : "LOCKED";
                Label(new Rect(r.x + 14 * s, r.y + 228 * s, r.width, 22 * s), status, B(13, roost.Cleared[i] ? Mint : open ? Gold : SoftWhite));
                var btn = new Rect(r.x + 14 * s, r.yMax - 62 * s, r.width - 28 * s, 48 * s);
                if (Button(IsleIds[i], btn, open ? _btnOrange : _btnGrey, open ? "RAID" : "LOCKED", T(22, Color.white, TextAnchor.MiddleCenter), open)) BeginRaid(i);
            }
            var back = new Rect(Screen.width - 14 * s - 150 * s, 12 * s, 150 * s, 46 * s);
            if (Button("map.back", back, _btnInk, "BACK", T(20, Color.white, TextAnchor.MiddleCenter))) CloseMap();
        }

        // ------------------------------------------------------------------ RAID

        void DrawRaid()
        {
            float s = UiScale;
            var b = Session.Battle;
            if (_plateFor != Game.IsleId)
            {
                _plateFor = Game.IsleId;
                var info = Session.Isle.Info;
                _plateTitle = "RAID \u00b7 " + IsleLabel(Game.IsleId);
                _plateSub = info.Name + "  \u00b7  Smash the Roost Heart";
            }
            Plate(_plateTitle, _plateSub);

            if (Session.Phase == RaidPhase.Deploy)
            {
                Wallet(new Rect(Screen.width - 14 * s - 300 * s - 12 * s - 130 * s, 12 * s, 300 * s, 46 * s));
                var home = new Rect(Screen.width - 14 * s - 130 * s, 12 * s, 130 * s, 46 * s);
                // HOME clears the raid session: stop drawing this screen at once (agy M2 review)
                bool armed = LeaveArmed;
                if (Button("raid.home", home, armed ? _btnOrange : _btnInk, armed ? "SURE?" : "HOME", T(20, Color.white, TextAnchor.MiddleCenter)) && LeaveDeploy()) return;
                DrawDeployHints(s);
                DrawTray(s);
                DrawCraftTags(s);
            }
            else
            {
                DrawBattleHud(s, b);
                if (Session.Phase == RaidPhase.Result) DrawResult(s, b);
                else if (Paused) DrawPause(s);
            }
            if (Session == null || Game.Screen != GameScreen.Raid) return;   // result HOME just left the raid
            if (Session.Phase != RaidPhase.Result) CameraHelp(s);
        }

        /// <summary>Re-centre button (touch has no C key) and the camera controls hint.</summary>
        void CameraHelp(float s)
        {
            var r = Compact ? new Rect(14 * s + 300 * s + 10 * s, 10 * s, 120 * s, 42 * s) : new Rect(14 * s, 92 * s, 120 * s, 40 * s);
            if (Button("cam.reset", r, _btnInk, "RE-CENTRE", T(14, Color.white, TextAnchor.MiddleCenter))) ResetCamera();
            if (!Compact) Label(new Rect(14 * s, r.yMax + 4 * s, 420 * s, 20 * s), "Drag / WASD pan \u00b7 pinch / wheel zoom \u00b7 C re-centre", B(12, new Color(1, 1, 1, 0.8f)));
        }

        void DrawCraftTags(float s)
        {
            // pills over placed craft carry the SHORE number (same as the ring badges, numbered in order along the beaches)
            for (int i = 0; i < Session.Plan.Crafts.Count; i++)
            {
                int slot = Session.Plan.Crafts[i].Slot;
                var p = SlotScreenPoint(slot);
                var r = new Rect(p.x - 15 * s, p.y - 56 * s, 30 * s, 30 * s);
                if (Button(i == 0 ? "raid.craft0" : i == 1 ? "raid.craft1" : i == 2 ? "raid.craft2" : "raid.craft3", r, i == Session.SelectedCraft ? _chip : _btnInk, ShoreNumber(slot), T(15, i == Session.SelectedCraft ? Ink : Color.white, TextAnchor.MiddleCenter)))
                    Session.SelectCraft(i);
            }
        }

        static string[] _isleLabels;
        static string IsleLabel(int i)
        {
            if (_isleLabels == null) { _isleLabels = new string[IsleLayout.IsleCount]; for (int k = 0; k < _isleLabels.Length; k++) _isleLabels[k] = IsleLayout.InfoOf(k).Label; }
            return _isleLabels[i];
        }

        static readonly string[] ShoreNumbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "20" };
        /// <summary>The number shown for a slot: its place along the beaches (M4), not its scan-order id.</summary>
        string ShoreNumber(int slot) { return ShoreNumbers[Mathf.Clamp(Session.Isle.ShoreNumber(slot) - 1, 0, ShoreNumbers.Length - 1)]; }

        /// <summary>Top of the deploy info row (CRAFT / SPACE pill, REMOVE CRAFT, legend) above the tray.</summary>
        float DeployInfoRowTop(float s) { return Screen.height - TrayHeight * s - (Compact ? 8 : 30) * s - 34 * s; }

        // ------------------------------------------------------------------ deploy hints (M3 goal 2)

        static readonly string[] GradeText = { "GOOD", "FAIR", "RISKY" };
        readonly Dictionary<int, string> _defLabels = new Dictionary<int, string>();

        static string ShortThreat(StructureKind k)
        {
            var d = Rules.Defense(k);
            string r = (d.Range / 1000f).ToString("0.#", CultureInfo.InvariantCulture);
            switch (k)
            {
                case StructureKind.PeckTower: return "PECK " + r + " \u00b7 1 at a time";
                case StructureKind.FanSpitter: return "FAN " + r + " \u00b7 splash";
                case StructureKind.BoulderNest: return "BOULDER " + (d.MinRange / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + "-" + r + " \u00b7 big hits";
                default: return "";
            }
        }

        void DrawDeployHints(float s)
        {
            var isle = Session.Isle;
            var grades = Insight.AllSlots(isle);
            // shore badges: number + measured grade colour on every open ring
            for (int i = 0; i < grades.Length; i++)
            {
                if (Session.Plan.CraftAt(i) >= 0) continue;
                var p = SlotScreenPoint(i);
                var r = new Rect(p.x - 13 * s, p.y - 44 * s, 26 * s, 24 * s);
                if (Repaint) { Tinted(r, _chip, Toy.LandingColor(grades[i].Rating)); T(14, Ink, TextAnchor.MiddleCenter).Draw(r, TempContent(ShoreNumber(i)), false, false, false, false); }
            }
            // defense tags: kind + range in tiles (the dashed rings show the reach). M5: zoomed far out (phones) the full text
            // overlapped, so use the short form there and nudge any tag that still collides.
            bool farOut = _rig.Distance > 44f;
            _tagRects.Clear();
            foreach (var d in isle.Structures)
            {
                if (!Rules.IsDefense(d.Kind)) continue;
                string t;
                int key = (int)d.Kind + (farOut ? 16 : 0);
                if (!_defLabels.TryGetValue(key, out t)) { t = ShortThreat(d.Kind); if (farOut) { int dot = t.IndexOf(" \u00b7"); if (dot > 0) t = t.Substring(0, dot); } _defLabels[key] = t; }
                var p = GuiPoint(Toy.World(d.X * 1000 + d.Size * 500, d.Y * 1000 + d.Size * 500, 2.2f));
                var st = B(12, Color.white, TextAnchor.MiddleCenter);
                float w = TextWidth(t, st) + 14 * s;
                var r = new Rect(p.x - w * 0.5f, p.y - 11 * s, w, 22 * s);
                for (int guard = 0; guard < 12; guard++)
                {
                    bool hit = false;
                    for (int i = 0; i < _tagRects.Count && !hit; i++) hit = r.Overlaps(_tagRects[i]);
                    if (!hit) break;
                    r.y -= 24 * s;   // stack upward until it is clear
                }
                _tagRects.Add(r);
                if (Repaint) { Tinted(r, _chip, d.Kind == StructureKind.FanSpitter ? Toy.RangeFan * 0.8f : d.Kind == StructureKind.BoulderNest ? Toy.RangeBoulder * 0.8f : Toy.Coral); st.Draw(r, TempContent(t), false, false, false, false); }
            }
            if (QaMode && Repaint) QaLogTags();
        }
        readonly List<Rect> _tagRects = new List<Rect>();
        string _qaTags;
        void QaLogTags()
        {
            int over = 0; float minH = float.MaxValue;
            for (int i = 0; i < _tagRects.Count; i++) { minH = Mathf.Min(minH, _tagRects[i].height / UiScale); for (int j = i + 1; j < _tagRects.Count; j++) if (_tagRects[i].Overlaps(_tagRects[j])) over++; }
            string line = "DW:TAGS n=" + _tagRects.Count + " overlap=" + over + " h=" + (_tagRects.Count > 0 ? minH.ToString("0") : "-") + " dist=" + _rig.Distance.ToString("0");
            if (line != _qaTags) { _qaTags = line; Debug.Log(line); }
        }

        void DrawTray(float s)
        {
            float trayH = TrayHeight * s;
            float cardW = 128 * s, startW = 200 * s;
            float total = 4 * (cardW + 10 * s) + startW + 40 * s;
            float x = Mathf.Max(8 * s, Screen.width * 0.5f - total * 0.5f);
            var tray = new Rect(x, Screen.height - trayH - (Compact ? 8 : 30) * s, total, trayH);
            Panel(tray, _panel);
            var plan = Session.Plan;
            int sel = Session.SelectedCraft;
            int selSpace = sel >= 0 && sel < plan.Crafts.Count ? plan.Crafts[sel].Space : 0;
            string info = _craftInfo.Get(plan.Population << 16 | plan.Crafts.Count << 8 | selSpace, plan.Space << 8 | Session.Roster.PopulationCap);
            var infoSt = B(14, Ink, TextAnchor.MiddleCenter);
            var infoR = new Rect(tray.x + 10 * s, tray.y - 34 * s, TextWidth(info, infoSt) + 28 * s, 28 * s);
            if (Repaint) { _pill.Draw(infoR, false, false, false, false); infoSt.Draw(infoR, TempContent(info), false, false, false, false); }
            bool hasSel = sel >= 0 && sel < plan.Crafts.Count;
            var pull = new Rect(infoR.xMax + 8 * s, infoR.y, 150 * s, infoR.height);
            if (Button("raid.pull", pull, hasSel ? _btnInk : _btnGrey, "REMOVE CRAFT", T(13, Color.white, TextAnchor.MiddleCenter), hasSel) && hasSel) RemoveCraft();
            // landing legend (draw only: never blocks a tap on a ring)
            var lg = new Rect(pull.xMax + 8 * s, infoR.y, tray.xMax - pull.xMax - 8 * s, infoR.height);
            if (Repaint && lg.width > 200 * s)
            {
                _pill.Draw(lg, false, false, false, false);
                float gx = lg.x + 10 * s;
                T(12, Ink).Draw(new Rect(gx, lg.y, 90 * s, lg.height), TempContent("LANDINGS"), false, false, false, false);
                gx += 78 * s;
                for (int g = 0; g < 3; g++)
                {
                    Tinted(new Rect(gx, lg.center.y - 7 * s, 14 * s, 14 * s), _chip, Toy.LandingColor((Insight.Landing)g));
                    B(12, Ink).Draw(new Rect(gx + 17 * s, lg.y, 60 * s, lg.height), TempContent(GradeText[g]), false, false, false, false);
                    gx += (g == 2 ? 0 : 66) * s;
                }
            }
            for (int k = 0; k < Rules.SpeciesCount; k++)
                RaidCard(new Rect(tray.x + 14 * s + k * (cardW + 10 * s), tray.y + 12 * s, cardW, trayH - 24 * s), (DinoKind)k, s);
            var start = new Rect(tray.xMax - startW - 14 * s, tray.y + 16 * s, startW, trayH - 32 * s);
            bool can = Session.CanStart;
            if (Button("raid.start", start, can ? _btnOrange : _btnGrey, "START", T(34, Color.white, TextAnchor.MiddleCenter), can, _startShake)) StartRaid();
            Label(new Rect(start.x, start.yMax - 26 * s, start.width, 22 * s), "Space / Enter", B(12, Color.white, TextAnchor.MiddleCenter));
        }

        static string[] _tips;
        static string TipText(DinoKind kind)
        {
            if (_tips == null) { _tips = new string[Rules.SpeciesCount]; for (int i = 0; i < _tips.Length; i++) _tips[i] = Rules.Stats((DinoKind)i).Role + "  \u00b7  " + Rules.Stats((DinoKind)i).Blurb; }
            return _tips[(int)kind];
        }

        void RaidCard(Rect r, DinoKind kind, float s)
        {
            var ro = Session.Roster;
            int k = (int)kind;
            if (!ro.Has(kind))
            {
                Panel(r, _cardLocked);
                Label(new Rect(r.x, r.y + 10 * s, r.width, 22 * s), ShortName(kind), T(15, SoftWhite, TextAnchor.MiddleCenter));
                Label(new Rect(r.x, r.y + 40 * s, r.width, 24 * s), "LOCKED", T(18, SoftWhite, TextAnchor.MiddleCenter));
                Label(new Rect(r.x, r.yMax - 28 * s, r.width, 20 * s), kind == DinoKind.Dilophosaurus ? "Hatchery Lv2" : "Hatchery Lv3", B(12, SoftWhite, TextAnchor.MiddleCenter));
                if (Button(CardIds[k], new Rect(r.x, r.y, r.width, r.height * 0.6f), _cardSel, null, null, false)) AddDino(kind);
                return;
            }
            Panel(r, _card);
            var art = CardArt(kind);
            var artRect = new Rect(r.x + 6 * s, r.y + 6 * s, r.width - 12 * s, r.height * 0.52f);
            if (art != null && Repaint) GUI.DrawTexture(artRect, art, ScaleMode.ScaleAndCrop);
            else if (Repaint) Tinted(artRect, _chip, Toy.SpeciesColor(kind));
            if (Button(CardIds[k], artRect, _cardSel, null, null)) AddDino(kind);
            int count = Session.Plan.Count(kind);
            var tag = new Rect(r.x + 8 * s, r.y + 8 * s, 34 * s, 22 * s);
            if (Repaint) { _chip.Draw(tag, false, false, false, false); T(13, Ink, TextAnchor.MiddleCenter).Draw(tag, TempContent(LevelText[ro.LevelOf(kind)]), false, false, false, false); }
            if (count > 0) Label(new Rect(r.xMax - 44 * s, r.y + 8 * s, 36 * s, 22 * s), _countText[k].Get(count), T(16, Ink, TextAnchor.MiddleRight));
            var band = new Rect(r.x, r.y + r.height * 0.56f, r.width, 22 * s);
            Label(band, ShortName(kind), T(15, Ink, TextAnchor.MiddleCenter));
            var plus = T(18, Color.white, TextAnchor.MiddleCenter);
            if (Button(SubIds[k], new Rect(r.x + 6 * s, r.yMax - 32 * s, 34 * s, 26 * s), _btnInk, "-", plus)) RemoveKind(kind);
            if (Button(AddIds[k], new Rect(r.xMax - 40 * s, r.yMax - 32 * s, 34 * s, 26 * s), _btnInk, "+", plus)) AddDino(kind);
            if (_hoverValid && r.Contains(_hoverGui)) _focusKind = kind;
            if (_focusKind == kind && !Compact)   // short screens: the tip would cover the shore rings
            {
                string blurb = TipText(kind);
                var st = B(14, Ink, TextAnchor.MiddleCenter);
                float w = TextWidth(blurb, st) + 28 * s;
                var tip = new Rect(Mathf.Clamp(r.center.x - w * 0.5f, 4, Screen.width - w - 4), r.y - 84 * s, w, 30 * s);
                if (Repaint) { _pill.Draw(tip, false, false, false, false); st.Draw(tip, TempContent(blurb), false, false, false, false); }
            }
        }

        void DrawBattleHud(float s, Battle b)
        {
            var clock = new Rect(Screen.width - 14 * s - 140 * s, 12 * s, 140 * s, 46 * s);
            Panel(clock, _panel);
            {
                // M5: elapsed time against the limit in both the battle and the result clock (QA M4 note: one was a countdown, one elapsed)
                int secs = Mathf.Min(b.Tick, Rules.MaxRaidTicks) / Rules.TickHz;
                int left = (Mathf.Max(0, Rules.MaxRaidTicks - b.Tick) + Rules.TickHz - 1) / Rules.TickHz;
                Label(new Rect(clock.x + 10 * s, clock.y + 2 * s, clock.width, 16 * s), "TIME", B(11, Gold));
                Label(new Rect(clock.x, clock.y + 8 * s, clock.width, clock.height - 8 * s), _clockText.Get(secs), T(22, Session.Phase != RaidPhase.Result && left <= 15 ? Toy.Coral : Color.white, TextAnchor.MiddleCenter));
            }
            var dinos = new Rect(clock.x - 10 * s - 170 * s, 12 * s, 170 * s, 46 * s);
            AmberFullChip(new Rect(dinos.xMax - 300 * s, dinos.yMax + 6 * s, 300 * s, 26 * s));
            Panel(dinos, _panel);
            Label(dinos, _dinosText.Get(b.DinosAlive, b.Units.Count), T(19, Toy.BarGood, TextAnchor.MiddleCenter));
            if (Session.Phase == RaidPhase.Battle)
            {
                var pause = new Rect(clock.x, clock.yMax + 10 * s, 64 * s, 46 * s);
                if (Button("raid.pause", pause, _btnInk, Paused ? ">" : "II", T(22, Color.white, TextAnchor.MiddleCenter))) TogglePause();
                var speed = new Rect(pause.xMax + 12 * s, pause.y, 64 * s, 46 * s);
                if (Button("raid.speed", speed, SpectateSpeed == 2 ? _btnOrange : _btnInk, SpectateSpeed == 2 ? "x2" : "x1", T(20, Color.white, TextAnchor.MiddleCenter))) ToggleSpectateSpeed();
            }
            if (Session.Phase == RaidPhase.Battle) DrawRallyHud(s, b);
            var r = new Rect(Screen.width * 0.5f - 260 * s, Screen.height - 74 * s, 520 * s, 60 * s);
            Panel(r, _panel);
            Label(new Rect(r.x + 16 * s, r.y + 4 * s, 260 * s, 24 * s), "ROOST HEART", T(17, Orange));
            Label(new Rect(r.x, r.y + 4 * s, r.width - 16 * s, 24 * s), _heartText.Get(b.Heart.Hp, b.DefensesDestroyed), B(14, Color.white, TextAnchor.MiddleRight));
            var bar = new Rect(r.x + 14 * s, r.y + 32 * s, r.width - 28 * s, 18 * s);
            if (Repaint)
            {
                _barBack.Draw(bar, false, false, false, false);
                float f = b.Heart.Hp / (float)b.Heart.MaxHp;
                if (f > 0) Tinted(new Rect(bar.x + 3 * s, bar.y + 3 * s, Mathf.Max(10 * s, (bar.width - 6 * s) * f), bar.height - 6 * s), _barFill, Toy.Coral);
            }
        }

        readonly CachedInt _elapsedText = new CachedInt(v => (v / 60) + ":" + (v % 60).ToString("00"));
        readonly CachedInt _rallyText = new CachedInt(v => "RALLY IN " + v + " s");

        int _qaFocusUntil = -1;
        static string FocusName(StructureKind k)
        {
            switch (k) { case StructureKind.PeckTower: return "PECK TOWER"; case StructureKind.FanSpitter: return "FAN SPITTER"; case StructureKind.BoulderNest: return "BOULDER NEST"; default: return "ROOST HEART"; }
        }

        /// <summary>Rally status above the Heart bar, and a pulsing marker on the rally target.</summary>
        void DrawRallyHud(float s, Battle b)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            var r = new Rect(Screen.width * 0.5f - 170 * s, Screen.height - 74 * s - 48 * s, 340 * s, 40 * s);
            if (b.Replaying) { Panel(r, _panel); Label(r, "REPLAY", T(18, SoftWhite, TextAnchor.MiddleCenter)); return; }
            if (b.Rallying)
            {
                // M5 focus fire: the target gets a pulsing gold frame and a FOCUS FIRE tag for the whole window
                var t = b.Structures[b.RallyTarget];
                int left = (b.RallyTicksLeft + Rules.TickHz - 1) / Rules.TickHz;
                if (QaMode && Repaint && _qaFocusUntil != b.RallyUntil) { _qaFocusUntil = b.RallyUntil; Debug.Log("DW:FOCUS-MARKER kind=" + t.Def.Kind + " until=" + b.RallyUntil + " tick=" + b.Tick); }
                Panel(r, _btnOrange);
                Label(r, "FOCUS FIRE \u00b7 " + FocusName(t.Def.Kind) + " \u00b7 " + left + " s", T(19, Color.white, TextAnchor.MiddleCenter));
                var p = GuiPoint(Toy.World(t.CenterX, t.CenterY, 1.2f));
                float half = (t.Def.Size * 0.5f + 0.9f) * 34f * s * (Mathf.Min(1f, 38f / Mathf.Max(16f, _rig.Distance)) + 0.15f) * (0.94f + 0.12f * pulse);
                half = Mathf.Clamp(half, 26f * s, 120f * s);
                float th = Mathf.Max(3f, 4f * s);
                if (Repaint)
                {
                    var o2 = GUI.color; GUI.color = Gold; var w = Texture2D.whiteTexture;
                    GUI.DrawTexture(new Rect(p.x - half, p.y - half, half * 2, th), w); GUI.DrawTexture(new Rect(p.x - half, p.y + half - th, half * 2, th), w);
                    GUI.DrawTexture(new Rect(p.x - half, p.y - half, th, half * 2), w); GUI.DrawTexture(new Rect(p.x + half - th, p.y - half, th, half * 2), w);
                    GUI.color = o2;
                }
                var m = new Rect(p.x - 52 * s, p.y - half - 30 * s - pulse * 5 * s, 104 * s, 26 * s);
                if (Repaint) { Tinted(m, _chip, Gold); T(15, Ink, TextAnchor.MiddleCenter).Draw(m, TempContent("FOCUS FIRE"), false, false, false, false); }
            }
            else if (b.RallyActive)
            {
                int left = (b.RallyTicksLeft + Rules.TickHz - 1) / Rules.TickHz;
                Panel(r, _btnOrange);
                Label(r, b.RallyTarget >= 0 ? "RALLY OVER \u00b7 TARGET DOWN" : "RALLY! THE FLOCK SPRINTS \u00b7 " + left + " s", T(18, Color.white, TextAnchor.MiddleCenter));
                if (b.RallyTarget < 0)
                {
                    var p = GuiPoint(Toy.World(b.RallyX, b.RallyY, 0.2f));
                    float half = 28f * s * (0.94f + 0.12f * pulse);
                    var m = new Rect(p.x - half, p.y - half * 0.6f, half * 2, half * 1.2f);
                    if (Repaint) { _chip.Draw(m, false, false, false, false); T(13, Ink, TextAnchor.MiddleCenter).Draw(m, TempContent("RALLY"), false, false, false, false); }
                }
            }
            else if (b.RallyReady)
            {
                var o = GUI.color;
                if (Repaint) GUI.color = new Color(1, 1, 1, 0.75f + 0.25f * pulse);
                Panel(r, _btnGreen);
                Label(r, _touchSeen ? "RALLY READY \u00b7 tap a defense" : "RALLY READY \u00b7 click a defense", T(17, Color.white, TextAnchor.MiddleCenter));
                GUI.color = o;
                if (!_rallyHinted)
                {
                    _rallyHinted = true;
                    Toast((_touchSeen ? "RALLY is ready: tap a defense" : "RALLY is ready: click a defense") + " to FOCUS FIRE: the dinos near it all switch to it and hit it " + Rules.RallyFocusDamagePct + "% harder for " + Rules.RallyTicks / Rules.TickHz + " s. The Roost Heart opens to a rally once half its defenses are down" + (_touchSeen ? "." : " (E = Heart)."));
                    if (QaMode) Debug.Log("DW:RALLY-READY tick=" + b.Tick);
                }
            }
            else
            {
                Panel(r, _panel);
                int left = (b.RallyCooldownLeft + Rules.TickHz - 1) / Rules.TickHz;
                Label(r, _rallyText.Get(left), T(17, SoftWhite, TextAnchor.MiddleCenter));
            }
        }

        /// <summary>A phone held upright: the layout needs landscape, so ask to turn it (battles pause, see Update).</summary>
        bool Portrait { get { return PhoneLayout && Screen.height > Screen.width; } }

        void DrawRotate()
        {
            var all = new Rect(0, 0, Screen.width, Screen.height);
            Block(all);   // every tap lands on this overlay, none reach the world
            if (Repaint) { var o = GUI.color; GUI.color = Dim; _dimStyle.Draw(all, false, false, false, false); GUI.color = o; }
            float s = UiScale, w = Screen.width - 32f * Dpr;
            var r = new Rect(16f * Dpr, Screen.height * 0.5f - 120 * s, w, 240 * s);
            Panel(r, _panel);
            Label(new Rect(r.x, r.y + 20 * s, r.width, 90 * s), "TURN YOUR PHONE\nSIDEWAYS", T(34, Gold, TextAnchor.MiddleCenter));
            Label(new Rect(r.x + 16 * s, r.y + 120 * s, r.width - 32 * s, 100 * s), "Dino Worlds plays in landscape. A raid pauses until you turn back.", B(17, Color.white, TextAnchor.MiddleCenter, true));
        }

        void DrawPause(float s)
        {
            if (Repaint) { var o = GUI.color; GUI.color = Dim; _dimStyle.Draw(new Rect(0, 0, Screen.width, Screen.height), false, false, false, false); GUI.color = o; }
            var r = new Rect(Screen.width * 0.5f - 230 * s, Screen.height * 0.5f - 110 * s, 460 * s, 220 * s);
            Panel(r, _panel);
            Label(new Rect(r.x, r.y + 16 * s, r.width, 60 * s), "PAUSED", T(52, Gold, TextAnchor.MiddleCenter));
            Label(new Rect(r.x + 20 * s, r.y + 80 * s, r.width - 40 * s, 40 * s), "The flock waits. Your Rally Call keeps its cooldown.", B(15, Color.white, TextAnchor.MiddleCenter, true));
            var btn = new Rect(r.center.x - 120 * s, r.yMax - 76 * s, 240 * s, 56 * s);
            if (Button("pause.resume", btn, _btnOrange, "RESUME  (P)", T(24, Color.white, TextAnchor.MiddleCenter))) TogglePause();
        }

        string NextIsleText()
        {
            int n = Game.IsleId + 1;
            return n < IsleLayout.IsleCount ? IsleLayout.InfoOf(n).Name + " is open." : "every isle is cleared. Try a smaller flock!";
        }

        void DrawResult(float s, Battle b)
        {
            float w = 620 * s, h = 380 * s;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            Panel(r, _panel);
            bool win = b.Outcome == Outcome.Win;
            Label(new Rect(r.x, r.y + 14 * s, w, 70 * s), win ? "VICTORY!" : "RAID FAILED", T(56, win ? Gold : Toy.Coral, TextAnchor.MiddleCenter));
            if (_resultFor != Session.Attempts)
            {
                _resultFor = Session.Attempts;
                int secs = b.Tick / Rules.TickHz;
                var rep = Insight.Explain(b);
                string why = win ? "The Roost Heart is smashed!" : rep.Reason;
                _resultTip = win ? (b.Inputs.Count > 0 ? "Rallies used: " + b.Inputs.Count + ". Next isle: " + NextIsleText() : "Next isle: " + NextIsleText()) : "TIP: " + rep.Tip;
                _resultWhy = why + "\nRaid time " + (secs / 60) + ":" + (secs % 60).ToString("00") + "   \u00b7   Defenses down " + b.DefensesDestroyed + "   \u00b7   Dinos left " + b.DinosAlive;
            }
            Label(new Rect(r.x + 20 * s, r.y + 84 * s, w - 40 * s, 52 * s), _resultWhy, B(16, Color.white, TextAnchor.UpperCenter, true));
            var tipR = new Rect(r.x + 24 * s, r.y + 138 * s, w - 48 * s, 46 * s);
            if (Repaint) { Tinted(tipR, _chip, win ? new Color(0.30f, 0.70f, 0.28f) : Gold); B(14, Ink, TextAnchor.MiddleCenter, true).Draw(new Rect(tipR.x + 8 * s, tipR.y, tipR.width - 16 * s, tipR.height), TempContent(_resultTip), false, false, false, false); }
            var loot = Game.LastReward;
            float ic = 34 * s, ly = r.y + 196 * s;
            Icon(new Rect(r.x + w * 0.5f - 170 * s, ly, ic, ic), Art.IconAmber, Gold);
            Label(new Rect(r.x + w * 0.5f - 170 * s + ic + 8 * s, ly, 120 * s, ic), _resultLoot.Get(loot.Amber), T(26, Gold));
            Icon(new Rect(r.x + w * 0.5f + 20 * s, ly, ic, ic), Art.IconShards, SoftWhite);
            Label(new Rect(r.x + w * 0.5f + 20 * s + ic + 8 * s, ly, 120 * s, ic), _resultShards.Get(loot.Shards), T(26, SoftWhite));
            if (_noteFor != Session.Attempts || _noteLost != loot.AmberLostToCap)
            {
                // QA M2 note 6: a first clear no longer hides the storage-full warning
                _noteFor = Session.Attempts; _noteLost = loot.AmberLostToCap;
                _resultNote = loot.FirstClear && loot.AmberLostToCap > 0 ? "FIRST CLEAR +50%!  But Amber storage is full: " + loot.AmberLostToCap + " lost. Upgrade the Amber Pit."
                            : loot.FirstClear ? "FIRST CLEAR BONUS +50%!" : loot.AmberLostToCap > 0 ? "Amber storage full: " + loot.AmberLostToCap + " lost. Build or upgrade an Amber Pit." : win ? "Loot added to your roost." : "Consolation Bone Shards.";
            }
            Label(new Rect(r.x, ly + ic + 6 * s, w, 24 * s), _resultNote, B(14, loot.FirstClear && loot.AmberLostToCap == 0 ? Mint : loot.AmberLostToCap > 0 ? Gold : SoftWhite, TextAnchor.MiddleCenter));
            bool ready = _gate.Ready(Time.unscaledTime);
            var retry = new Rect(r.x + w * 0.5f - 250 * s, r.yMax - 76 * s, 240 * s, 58 * s);
            if (Button("result.retry", retry, ready ? _btnOrange : _btnGrey, "RETRY  (R)", T(24, Color.white, TextAnchor.MiddleCenter), ready) && ready) Retry();
            var home = new Rect(r.x + w * 0.5f + 10 * s, r.yMax - 76 * s, 240 * s, 58 * s);
            if (Button("result.home", home, ready ? _btnBlue : _btnGrey, "HOME  (H)", T(24, Color.white, TextAnchor.MiddleCenter), ready) && ready) ReturnHome();
        }
    }
}
