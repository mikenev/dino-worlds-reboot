using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Owns the raid session and its views. The battle advances only in fixed 1/10 s sim ticks drawn from
    /// an accumulator; frame rate changes how many ticks run per frame, never what a tick does.
    /// </summary>
    public sealed class GameController : MonoBehaviour
    {
        [Header("Look")]
        public Material BaseMaterial;
        public Light Sun;
        public GameObject RaptorModel;          // Art Dev's DW_Velociraptor.fbx
        public GameObject AnkyloModel;          // Art Dev's DW_Ankylosaurus.fbx
        public Texture2D RaptorCard, AnkyloCard;
        public Font TitleFont;                  // Luckiest Guy
        public Font BodyFont;                   // Baloo 2
        public Mesh CubeMesh, SphereMesh, CylinderMesh;  // built-in primitives, serialized by BuildWeb
        [Header("Audio")]
        public AudioClip Music;                 // home_roost_loop.ogg
        public AudioClip CraftSplash, RaptorChirp, TowerPeck;
        [Range(0, 1)] public float MusicVolume = 0.45f;
        [Range(0, 1)] public float SfxVolume = 0.8f;

        public RaidSession Session { get; private set; }
        public bool Paused { get; private set; }
        public bool QaMode { get; private set; }
        public float SimSpeed = 1f;              // >1 only via ?qa&speed=N (spectating fast-forward for tests)
        public uint ScenerySeed { get; private set; }

        CameraRig _rig;
        Camera _cam;
        IsleView _isleView;
        Transform _battleRoot;
        readonly List<StructureView> _structureViews = new List<StructureView>();
        readonly List<DinoView> _dinoViews = new List<DinoView>();
        readonly List<CraftView> _craftViews = new List<CraftView>();
        readonly List<Shot> _shots = new List<Shot>();
        readonly Stack<GameObject> _shotPool = new Stack<GameObject>();
        AudioSource _music, _sfx;
        float _lastPeck = -9, _lastChirp = -9, _lastSplash = -9;
        float _acc;
        string _toast = "";
        float _toastT;
        RaidPhase _lastPhase = (RaidPhase)255;
        int _lastLoggedTen = -1;
        bool _autoStart;
        Vector2Int _framedFor;
        DinoKind _focusKind = DinoKind.Velociraptor;

        struct Shot { public GameObject Go; public Vector3 A, B; public float T, Dur; public bool Spark; }

        void Awake()
        {
            if (BaseMaterial == null) BaseMaterial = new Material(Shader.Find("Standard")); // tests build the rig without the scene
            Toy.Init(BaseMaterial, CubeMesh, SphereMesh, CylinderMesh);
            _cam = Camera.main;
            _rig = _cam.GetComponent<CameraRig>();
            if (_rig == null) _rig = _cam.gameObject.AddComponent<CameraRig>();
            CameraRig.SetupLens(_cam);
            if (FindAnyObjectByType<AudioListener>() == null) _cam.gameObject.AddComponent<AudioListener>();
            _cam.backgroundColor = Toy.DeepWater;
            _cam.clearFlags = CameraClearFlags.SolidColor;

            _music = gameObject.AddComponent<AudioSource>();
            _music.loop = true; _music.playOnAwake = false; _music.volume = MusicVolume; _music.clip = Music;
            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.playOnAwake = false; _sfx.volume = SfxVolume;

            Session = new RaidSession(IsleLayout.SunscaleCove());
            _isleView = new IsleView(Session.Isle, transform);
            ParseUrl(Application.absoluteURL);
            if (ScenerySeed == 0) ScenerySeed = (uint)(DateTime.Now.Ticks & 0x7FFFFFFF) | 1u; // cosmetic only
            if (QaMode) Debug.Log("DW:QA mode speed=" + SimSpeed.ToString(CultureInfo.InvariantCulture) + " scenery=" + ScenerySeed + " plan=" + Session.Plan.Describe());
            _isleView.BuildScenery(ScenerySeed);
            RebuildBattleViews();
        }

        void Start()
        {
            if (_music.clip != null) _music.Play(); // WebGL starts audio after the first click/key
            FrameIsle();
        }

        /// <summary>Default view: the style-frame camera on the isle centre, nudged so every shore ring sits above the tray.</summary>
        void FrameIsle()
        {
            _framedFor = new Vector2Int(Screen.width, Screen.height);
            var isle = Session.Isle;
            var focus = new Vector3(isle.Width * 0.5f, 0, isle.Height * 0.5f + 0.6f);
            _rig.ResetView(focus, 38f);
            float trayTop = Screen.height - (TrayHeight + 64f) * UiScale; // clear of the tray and its card tooltip
            for (int guard = 0; guard < 60; guard++)
            {
                float lowest = 0;
                for (int i = 0; i < isle.ShoreSlots.Length; i++) lowest = Mathf.Max(lowest, SlotScreenPoint(i).y);
                if (lowest <= trayTop) break;
                focus.z -= 0.25f;
                _rig.ResetView(focus, _rig.Distance);
            }
            if (QaMode) QaLogSlots();
        }

        void ParseUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            int hash = url.IndexOf('#');
            if (hash >= 0) url = url.Substring(0, hash);
            int q = url.IndexOf('?');
            if (q < 0) return;
            var args = new Dictionary<string, string>();
            foreach (var part in url.Substring(q + 1).Split('&'))
            {
                if (part.Length == 0) continue;
                var kv = part.Split('=');
                args[Unescape(kv[0])] = kv.Length > 1 ? Unescape(kv[1]) : "";
            }
            string v;
            if (!args.TryGetValue("qa", out v) || v == "0" || v == "false") return;   // every hook below is QA-only
            QaMode = true;
            if (args.TryGetValue("scenery", out v)) { uint s; if (uint.TryParse(v, out s)) ScenerySeed = s; }
            if (args.TryGetValue("speed", out v)) { float f; if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) SimSpeed = Mathf.Clamp(f, 0.25f, 40f); }
            if (args.TryGetValue("preset", out v)) { var d = Presets.ByName(v); if (d != null) Session.SetPlan(d); }
            if (args.TryGetValue("autostart", out v)) _autoStart = v != "0";
        }

        static string Unescape(string s)
        {
            try { return Uri.UnescapeDataString(s); } catch (Exception) { return s; }
        }

        /// <summary>Test entry point (PlayMode tests and QA).</summary>
        public void ConfigureForTest(Deployment plan, float speed, uint scenery)
        {
            QaMode = true;
            SimSpeed = speed;
            ScenerySeed = scenery;
            _isleView.BuildScenery(scenery);
            if (Session.Phase != RaidPhase.Deploy) Retry();
            Session.SetPlan(plan);
            RebuildBattleViews();
        }

        // ------------------------------------------------------------------ flow

        public bool StartRaid()
        {
            if (!Session.Start()) { Toast(Session.Plan.Population == 0 ? "Place a landing craft on a shore ring, then add dinos." : "Every craft needs at least one dino."); return false; }
            Paused = false;
            _acc = 0;
            _lastLoggedTen = -1;
            RebuildBattleViews();
            Toast("Raid launched! The flock fights on its own now.");
            return true;
        }

        public void Retry()
        {
            Session.Retry();
            Paused = false;
            _lastLoggedTen = -1;
            RebuildBattleViews();
            Toast("Back on the beach. Adjust your craft and press Start.");
        }

        void Toast(string s) { _toast = s; _toastT = 3.5f; }

        void RebuildBattleViews()
        {
            if (_battleRoot != null) Destroy(_battleRoot.gameObject);
            _battleRoot = new GameObject("Battle").transform;
            _battleRoot.SetParent(transform, false);
            _structureViews.Clear(); _dinoViews.Clear(); _craftViews.Clear();
            _shots.Clear(); _shotPool.Clear();   // shot objects live under _battleRoot

            StructureState[] structures;
            if (Session.Battle != null) structures = Session.Battle.Structures;
            else
            {
                // deploy preview: fresh, full-HP structures from the fixed layout
                var isle = Session.Isle;
                structures = new StructureState[isle.Structures.Length];
                for (int i = 0; i < structures.Length; i++)
                {
                    int hp = Rules.StructureHp(isle.Structures[i].Kind);
                    structures[i] = new StructureState { Def = isle.Structures[i], Hp = hp, MaxHp = hp };
                }
            }
            foreach (var st in structures) _structureViews.Add(new StructureView(st, _battleRoot));
            foreach (var c in Session.Plan.Crafts) _craftViews.Add(new CraftView(Session.Isle, c, _battleRoot));
            if (Session.Battle != null)
                foreach (var u in Session.Battle.Units) _dinoViews.Add(new DinoView(u, _battleRoot, u.Kind == DinoKind.Velociraptor ? RaptorModel : AnkyloModel));
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_framedFor.x != Screen.width || _framedFor.y != Screen.height) { if (Session.Phase == RaidPhase.Deploy) FrameIsle(); else _framedFor = new Vector2Int(Screen.width, Screen.height); }
            HandleInput();

            if (Session.Phase == RaidPhase.Battle && !Paused)
            {
                _acc += Mathf.Min(dt, 0.25f) * SimSpeed;
                const float tickLen = 1f / Rules.TickHz;
                int guard = 0;
                while (_acc >= tickLen && Session.Phase == RaidPhase.Battle && guard++ < 120)
                {
                    _acc -= tickLen;
                    Session.Step();
                    var b = Session.Battle;
                    for (int i = 0; i < _dinoViews.Count; i++) _dinoViews[i].OnTick(b.Units[i]);
                    ConsumeEvents(b);
                }
            }

            var battle = Session.Battle;
            float alpha = Mathf.Clamp01(_acc * Rules.TickHz);
            if (battle != null)
            {
                for (int i = 0; i < _structureViews.Count; i++) _structureViews[i].Sync(battle.Structures[i], dt);
                for (int i = 0; i < _dinoViews.Count; i++) _dinoViews[i].Render(battle.Units[i], Session.Phase == RaidPhase.Battle ? alpha : 1f, dt);
            }
            for (int i = 0; i < _craftViews.Count; i++)
            {
                _craftViews[i].Bob(Time.time);
                bool loaded = battle == null;
                if (!loaded) { var c = Session.Plan.Crafts[i]; loaded = battle.Tick < Rules.LandingDelayTicks + (c.Load.Count - 1) * Rules.StaggerTicks; }
                _craftViews[i].SetCargoVisible(loaded);
            }
            _isleView.SetDeployMode(Session.Phase == RaidPhase.Deploy, Session.Plan, Session.SelectedCraft);
            UpdateShots(dt);
            if (_toastT > 0) _toastT -= dt;

            if (Session.Phase != _lastPhase)
            {
                _lastPhase = Session.Phase;
                if (QaMode)
                {
                    Debug.Log("DW:PHASE " + Session.Phase);
                    if (Session.Phase == RaidPhase.Result)
                        Debug.Log("DW:RESULT outcome=" + battle.Outcome + " ticks=" + battle.Tick + " seconds=" + battle.Seconds.ToString("0.0", CultureInfo.InvariantCulture)
                                  + " hash=" + battle.StateHash().ToString("x16") + " plan=" + Session.Plan.Describe());
                }
                if (Session.Phase == RaidPhase.Deploy && _autoStart) { _autoStart = false; StartRaid(); }
            }
            if (QaMode && battle != null && Session.Phase == RaidPhase.Battle)
            {
                int sec = battle.Tick / Rules.TickHz;
                if (sec / 10 != _lastLoggedTen)
                {
                    _lastLoggedTen = sec / 10;
                    Debug.Log("DW:TICK t=" + sec + " heart=" + battle.Heart.Hp + " dinos=" + battle.DinosAlive + " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("0", CultureInfo.InvariantCulture));
                }
            }
        }

        void ConsumeEvents(Battle b)
        {
            foreach (var e in b.Events)
            {
                switch (e.Type)
                {
                    case SimEventType.TowerShot:
                        _structureViews[e.Source].FaceTowards(Toy.World(e.Bx, e.By));
                        SpawnShot(Toy.World(e.Ax, e.Ay, 1.35f), Toy.World(e.Bx, e.By, 0.4f), 0.18f, false);
                        Sfx(TowerPeck, ref _lastPeck, 0.09f, 0.55f);
                        break;
                    case SimEventType.DinoStrike:
                    case SimEventType.HedgePrick:
                        if (e.Source < _dinoViews.Count) _dinoViews[e.Source].Hop();
                        _structureViews[e.Target].Punch();
                        SpawnShot(Toy.World(e.Bx, e.By, 0.6f), Toy.World(e.Bx, e.By, 0.6f), 0.15f, true);
                        if (b.Units[e.Source].Kind == DinoKind.Velociraptor) Sfx(RaptorChirp, ref _lastChirp, 1.4f, 0.5f);
                        break;
                    case SimEventType.DinoLanded:
                    {
                        var u = b.Units[e.Source];
                        if (u.SpawnTick == Rules.LandingDelayTicks) Sfx(CraftSplash, ref _lastSplash, 0.12f, 1f);
                        if (u.Kind == DinoKind.Velociraptor) Sfx(RaptorChirp, ref _lastChirp, 0.3f, 0.8f);
                        break;
                    }
                }
            }
        }

        void Sfx(AudioClip clip, ref float last, float minGap, float vol)
        {
            if (clip == null || _sfx == null || clip.loadState != AudioDataLoadState.Loaded) return;
            float now = Time.unscaledTime;
            if (now - last < minGap) return;
            last = now;
            _sfx.PlayOneShot(clip, vol);
        }

        void SpawnShot(Vector3 a, Vector3 b, float dur, bool spark)
        {
            if (_shots.Count > 80) return;
            GameObject go = _shotPool.Count > 0 ? _shotPool.Pop() : Toy.Part(PrimitiveType.Sphere, _battleRoot, Toy.Beak, a, Vector3.one * 0.16f);
            go.GetComponent<MeshRenderer>().sharedMaterial = Toy.Mat(spark ? Toy.Spark : Toy.Beak);
            go.SetActive(true);
            go.transform.position = a;
            _shots.Add(new Shot { Go = go, A = a, B = b, T = 0, Dur = dur, Spark = spark });
        }

        void UpdateShots(float dt)
        {
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                var s = _shots[i];
                s.T += dt;
                float k = Mathf.Clamp01(s.T / s.Dur);
                if (s.Go == null) { _shots.RemoveAt(i); continue; }
                if (s.Spark) { s.Go.transform.position = s.A; s.Go.transform.localScale = Vector3.one * (0.15f + 0.35f * k); }
                else { s.Go.transform.position = Vector3.Lerp(s.A, s.B, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.4f; s.Go.transform.localScale = Vector3.one * 0.16f; }
                if (k >= 1f) { s.Go.SetActive(false); _shotPool.Push(s.Go); _shots.RemoveAt(i); }
                else _shots[i] = s;
            }
        }

        // ------------------------------------------------------------------ input

        void HandleInput()
        {
            switch (Session.Phase)
            {
                case RaidPhase.Deploy:
                    if (Input.GetMouseButtonDown(0) && !PointerOverUi()) ClickWorld(Input.mousePosition);
                    if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) AddDino(DinoKind.Velociraptor);
                    if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) AddDino(DinoKind.Ankylosaurus);
                    if (Input.GetKeyDown(KeyCode.Backspace)) { if (Session.RemoveDino()) RefreshCraft(); }
                    if (Input.GetKeyDown(KeyCode.Delete)) RemoveCraft();
                    if (Input.GetKeyDown(KeyCode.Tab) && Session.Plan.Crafts.Count > 0) Session.SelectCraft((Session.SelectedCraft + 1) % Session.Plan.Crafts.Count);
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) StartRaid();
                    break;
                case RaidPhase.Battle:
                    // Spectate only: pause just pauses, it never opens orders.
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) Paused = !Paused;
                    break;
                case RaidPhase.Result:
                    if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Retry();
                    break;
            }
        }

        Vector3 GroundPoint(Vector3 screen)
        {
            var ray = _cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return new Vector3(-999, 0, -999);
            float t = -ray.origin.y / ray.direction.y;
            return ray.origin + ray.direction * t;
        }

        public bool ClickWorld(Vector3 screen)
        {
            var p = GroundPoint(screen);
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.z);
            int slot = NearestSlot(p, 0.9f);
            if (slot < 0)
            {
                if (Session.Isle.InBounds(x, y) && Session.Isle.At(x, y) != TileKind.Water) Toast("Landing craft can only beach on the glowing shore rings.");
                return false;
            }
            int before = Session.Plan.Crafts.Count;
            if (!Session.ClickShoreSlot(slot)) { Toast("All " + Rules.MaxCraft + " landing craft are placed. Pull one to move it."); return false; }
            if (Session.Plan.Crafts.Count > before)
            {
                RebuildBattleViews();
                Sfx(CraftSplash, ref _lastSplash, 0.12f, 0.9f);
                Toast("Craft placed. Add dinos: 1 = Velociraptor, 2 = Ankylosaurus.");
            }
            return true;
        }

        int NearestSlot(Vector3 p, float maxDist)
        {
            int best = -1; float bestD = maxDist * maxDist;
            for (int i = 0; i < Session.Isle.ShoreSlots.Length; i++)
            {
                var s = Session.Isle.ShoreSlots[i];
                float dx = p.x - (s.X + 0.5f), dz = p.z - (s.Y + 0.5f);
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public Vector2 SlotScreenPoint(int slot)
        {
            var s = Session.Isle.ShoreSlots[slot];
            return GuiPoint(Toy.TileCenter(s.X, s.Y));
        }

        Vector2 GuiPoint(Vector3 world)
        {
            var sp = _cam.WorldToScreenPoint(world);
            return new Vector2(sp.x, Screen.height - sp.y); // top-left origin, like IMGUI and the browser
        }

        void QaLogSlots()
        {
            for (int i = 0; i < Session.Isle.ShoreSlots.Length; i++)
            {
                var p = SlotScreenPoint(i);
                Debug.Log("DW:SLOT " + i + " " + (p.x / Screen.width).ToString("0.0000", CultureInfo.InvariantCulture) + " " + (p.y / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture));
            }
        }

        void AddDino(DinoKind k)
        {
            _focusKind = k;
            if (Session.SelectedCraft < 0) { Toast("Click a shore ring to place a landing craft first."); return; }
            if (!Session.AddDino(k))
            {
                Toast(Session.Plan.Population >= Rules.PopulationCap ? "Flock is full (" + Rules.PopulationCap + " dinos)." : "This craft is full (" + Rules.CraftCapacity + " dinos).");
                return;
            }
            RefreshCraft();
        }

        void RemoveKind(DinoKind k)
        {
            _focusKind = k;
            if (Session.RemoveDino(k)) { RefreshCraft(); return; }
            // nothing of that kind on the selected craft: take it from the last craft that has one
            for (int i = Session.Plan.Crafts.Count - 1; i >= 0; i--)
                if (Session.Plan.Crafts[i].Load.Contains(k)) { Session.SelectCraft(i); Session.RemoveDino(k); RefreshCraft(); return; }
        }

        void RemoveCraft() { if (Session.RemoveSelectedCraft()) RebuildBattleViews(); }

        void RefreshCraft()
        {
            for (int i = 0; i < _craftViews.Count && i < Session.Plan.Crafts.Count; i++) _craftViews[i].SetLoad(Session.Plan.Crafts[i]);
        }

        // ------------------------------------------------------------------ UI (IMGUI, styled after DW_DeployTray_UIMock.png)

        const float TrayHeight = 150f;
        static readonly Color Navy = new Color(0.10f, 0.13f, 0.27f, 0.94f);
        static readonly Color NavyLine = new Color(0.95f, 0.96f, 1f);
        static readonly Color Gold = new Color(1f, 0.80f, 0.20f);
        static readonly Color Orange = new Color(1f, 0.55f, 0.15f);
        static readonly Color Ink = new Color(0.10f, 0.12f, 0.24f);
        static readonly Color LockedGrey = new Color(0.30f, 0.33f, 0.42f);

        float UiScale { get { return Mathf.Max(0.7f, Mathf.Min(Screen.height / 720f, Screen.width / 1280f)); } }

        GUIStyle _panel, _pill, _cardRaptor, _cardAnky, _cardLocked, _cardSel, _btnStart, _btnRound, _btnRetry, _chipOn, _chipOff, _chipSel, _badge, _keyPill, _barBack, _barFillStyle;
        GUIStyle _hTitle, _hSmall, _hBig, _hCard, _hStart, _body, _bodyInk, _bodySmall, _bodyCenter, _tagCoral, _tagOrange;
        Texture2D _ring;
        float _uiScaleBuilt;
        readonly List<Texture2D> _uiTextures = new List<Texture2D>();
        readonly List<Rect> _uiRects = new List<Rect>();

        bool PointerOverUi()
        {
            var m = Input.mousePosition;
            var p = new Vector2(m.x, Screen.height - m.y);
            foreach (var r in _uiRects) if (r.Contains(p)) return true;
            return false;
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
            var st = new GUIStyle { font = f, fontSize = Mathf.Max(8, size), alignment = a, wordWrap = wrap, richText = false, clipping = TextClipping.Overflow };
            st.normal.textColor = c;
            return st;
        }

        void EnsureStyles()
        {
            float s = UiScale;
            if (_panel != null && Mathf.Approximately(s, _uiScaleBuilt)) return;
            _uiScaleBuilt = s;
            foreach (var t in _uiTextures) if (t != null) Destroy(t);
            _uiTextures.Clear();
            int R(float v) { return Mathf.Max(2, Mathf.RoundToInt(v * s)); }
            _panel = Box(Navy, NavyLine, R(16), R(3));
            _pill = Box(Color.white, Ink, R(16), R(2));
            _cardRaptor = Box(new Color(0.86f, 0.95f, 0.72f), new Color(0.75f, 0.80f, 0.92f), R(12), R(3));
            _cardAnky = Box(new Color(0.76f, 0.82f, 0.94f), new Color(0.75f, 0.80f, 0.92f), R(12), R(3));
            _cardSel = Box(new Color(0, 0, 0, 0), Gold, R(14), R(5));
            _cardLocked = Box(LockedGrey, new Color(0.55f, 0.58f, 0.68f), R(12), R(3));
            _btnStart = Box(Orange, Color.white, R(18), R(4));
            _btnRetry = Box(Orange, Color.white, R(16), R(4));
            _btnRound = Box(Ink, Color.white, R(13), R(2));
            _chipOn = Box(Gold, Gold, R(7), R(1));
            _chipSel = Box(Gold, Color.white, R(7), R(3));
            _chipOff = Box(new Color(0.22f, 0.26f, 0.42f), new Color(0.5f, 0.55f, 0.7f), R(7), R(2));
            _badge = Box(Toy.Coral, Color.white, R(15), R(2));
            _keyPill = Box(Ink, Color.white, R(8), R(2));
            _barBack = Box(new Color(0.05f, 0.07f, 0.15f), Color.white, R(7), R(2));
            _barFillStyle = Box(Color.white, Color.white, R(6), 0);   // tinted with GUI.color at draw time
            _tagCoral = Box(Toy.Coral, Color.white, R(12), R(3));
            _tagOrange = Box(Orange, Color.white, R(12), R(3));
            _ring = Rounded(R(40), R(20) - 1, new Color(0, 0, 0, 0), new Color(0.85f, 0.88f, 0.95f), R(5));

            _hTitle = Text(TitleFont, R(26), Gold);
            _hSmall = Text(TitleFont, R(16), Gold);
            _hBig = Text(TitleFont, R(56), Gold, TextAnchor.MiddleCenter);
            _hCard = Text(TitleFont, R(15), Ink, TextAnchor.MiddleCenter);
            _hStart = Text(TitleFont, R(30), Color.white, TextAnchor.MiddleCenter);
            _body = Text(BodyFont, R(16), Color.white);
            _bodyInk = Text(BodyFont, R(16), Ink, TextAnchor.MiddleCenter);
            _bodySmall = Text(BodyFont, R(12), new Color(0.82f, 0.86f, 0.95f), TextAnchor.MiddleCenter);
            _bodyCenter = Text(BodyFont, R(17), Color.white, TextAnchor.UpperCenter, true);
        }

        void OnGUI()
        {
            EnsureStyles();
            if (Event.current.type == EventType.Layout) _uiRects.Clear();
            float s = UiScale;
            var b = Session.Battle;

            // raid name plate (top left)
            var plate = new Rect(14 * s, 12 * s, 330 * s, 70 * s);
            Panel(plate, _panel);
            GUI.Label(new Rect(plate.x + 16 * s, plate.y + 6 * s, plate.width, 34 * s), "RAID \u00b7 SHORE 1", _hTitle);
            GUI.Label(new Rect(plate.x + 16 * s, plate.y + 40 * s, plate.width, 24 * s), Session.Isle.Name + " \u00b7 enemy roost", _body);

            // hint strip (top centre)
            string hint = Session.Phase == RaidPhase.Deploy ? "Click the glowing shore to place a landing craft"
                : Session.Phase == RaidPhase.Battle ? (Paused ? "Paused. Esc resumes." : "The flock fights on its own. No orders. Esc pauses.")
                : (b.Outcome == Outcome.Win ? "Roost Heart smashed!" : "Read the base, redeploy, try again.");
            if (_toastT > 0 && !string.IsNullOrEmpty(_toast)) hint = _toast;
            float hw = Mathf.Min(560 * s, _bodyInk.CalcSize(new GUIContent(hint)).x + 40 * s);
            var strip = new Rect(Screen.width * 0.5f - hw * 0.5f + 60 * s, 18 * s, hw, 36 * s);
            Panel(strip, _pill);
            GUI.Label(strip, hint, _bodyInk);

            if (Session.Phase == RaidPhase.Deploy) { DrawWorldTags(s); DrawDeployTray(s); }
            else if (Session.Phase == RaidPhase.Battle) DrawBattleHud(s, b);
            else DrawResult(s, b);
        }

        void Panel(Rect r, GUIStyle st)
        {
            if (Event.current.type == EventType.Repaint) st.Draw(r, false, false, false, false);
            if (Event.current.type == EventType.Layout || Event.current.type == EventType.Repaint) { if (!_uiRects.Contains(r)) _uiRects.Add(r); }
        }

        bool Button(Rect r, GUIStyle st, string label, GUIStyle text)
        {
            Panel(r, st);
            bool hover = r.Contains(Event.current.mousePosition);
            if (hover && Event.current.type == EventType.Repaint) { var old = GUI.color; GUI.color = new Color(1, 1, 1, 0.18f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old; }
            if (!string.IsNullOrEmpty(label)) GUI.Label(r, label, text);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hover) { Event.current.Use(); return true; }
            return false;
        }

        void Tag(Vector3 world, string text, GUIStyle bg, float s)
        {
            var p = GuiPoint(world);
            float w = _hCard.CalcSize(new GUIContent(text)).x + 28 * s;
            var r = new Rect(p.x - w * 0.5f, p.y - 34 * s, w, 30 * s);
            if (Event.current.type == EventType.Repaint) bg.Draw(r, false, false, false, false);
            GUI.Label(r, text, Text(TitleFont, Mathf.RoundToInt(15 * s), Color.white, TextAnchor.MiddleCenter));
        }

        void DrawWorldTags(float s)
        {
            // Roost Heart tag always; Peck Tower tag on the tower nearest the pointer
            var mp = Input.mousePosition;
            var ground = GroundPoint(mp);
            StructureView nearTower = null; float best = 9f;
            foreach (var v in _structureViews)
            {
                if (v.Kind == StructureKind.RoostHeart) Tag(v.Go.transform.position + Vector3.up * v.LabelHeight, "ROOST HEART", _tagOrange, s);
                else if (v.Kind == StructureKind.PeckTower)
                {
                    var d = v.Go.transform.position - ground; d.y = 0;
                    if (d.sqrMagnitude < best) { best = d.sqrMagnitude; nearTower = v; }
                }
            }
            if (nearTower != null) Tag(nearTower.Go.transform.position + Vector3.up * nearTower.LabelHeight, "PECK TOWER", _tagCoral, s);
            // numbered badges over placed craft
            for (int i = 0; i < Session.Plan.Crafts.Count; i++)
            {
                var sl = Session.Isle.ShoreSlots[Session.Plan.Crafts[i].Slot];
                var p = GuiPoint(Toy.TileCenter(sl.X, sl.Y, 0.2f));
                var r = new Rect(p.x - 14 * s, p.y - 44 * s, 28 * s, 28 * s);
                if (Event.current.type == EventType.Repaint) (i == Session.SelectedCraft ? _chipSel : _btnRound).Draw(r, false, false, false, false);
                GUI.Label(r, (i + 1).ToString(), Text(TitleFont, Mathf.RoundToInt(15 * s), i == Session.SelectedCraft ? Ink : Color.white, TextAnchor.MiddleCenter));
            }
        }

        void DrawDeployTray(float s)
        {
            float h = TrayHeight * s;
            var r = new Rect(14 * s, Screen.height - h - 12 * s, Screen.width - 28 * s, h);
            Panel(r, _panel);
            float pad = 14 * s;

            // landing craft chips + flock bar
            float x = r.x + pad, y = r.y + pad;
            GUI.Label(new Rect(x, y, 200 * s, 22 * s), "LANDING CRAFT", _hSmall);
            for (int i = 0; i < Rules.MaxCraft; i++)
            {
                var chip = new Rect(x + i * 40 * s, y + 28 * s, 34 * s, 26 * s);
                bool placed = i < Session.Plan.Crafts.Count;
                var st = !placed ? _chipOff : (i == Session.SelectedCraft ? _chipSel : _chipOn);
                if (Button(chip, st, placed ? (i + 1).ToString() : "+", Text(TitleFont, Mathf.RoundToInt(15 * s), placed ? Ink : new Color(0.7f, 0.75f, 0.9f), TextAnchor.MiddleCenter)))
                {
                    if (placed) Session.SelectCraft(i); else Toast("Click a glowing shore ring to beach another craft.");
                }
            }
            GUI.Label(new Rect(x, y + 64 * s, 90 * s, 22 * s), "FLOCK", _hSmall);
            GUI.Label(new Rect(x + 70 * s, y + 64 * s, 92 * s, 22 * s), Session.Plan.Population + "/" + Rules.PopulationCap, Text(TitleFont, Mathf.RoundToInt(16 * s), Color.white, TextAnchor.MiddleRight));
            var bar = new Rect(x, y + 92 * s, 162 * s, 16 * s);
            Panel(bar, _barBack);
            float f = Session.Plan.Population / (float)Rules.PopulationCap;
            if (f > 0 && Event.current.type == EventType.Repaint) DrawTinted(_barFillStyle, Toy.BarGood, new Rect(bar.x + 3 * s, bar.y + 3 * s, Mathf.Max(10 * s, (bar.width - 6 * s) * f), bar.height - 6 * s), false, false, false, false);
            if (Session.SelectedCraft >= 0)
            {
                if (Button(new Rect(x, y + 112 * s, 162 * s, 16 * s), _keyPill, "PULL CRAFT " + (Session.SelectedCraft + 1) + "  (DEL)", Text(BodyFont, Mathf.RoundToInt(11 * s), Color.white, TextAnchor.MiddleCenter))) RemoveCraft();
            }

            // dino cards
            float cw = 136 * s, ch = h - 2 * pad + 4 * s, cx = r.x + 200 * s, cy = r.y + pad - 2 * s;
            DinoCard(new Rect(cx, cy, cw, ch), DinoKind.Velociraptor, s);
            DinoCard(new Rect(cx + cw + 12 * s, cy, cw, ch), DinoKind.Ankylosaurus, s);
            LockedCard(new Rect(cx + 2 * (cw + 12 * s), cy, cw, ch), "HATCHERY LV 2", s);
            LockedCard(new Rect(cx + 3 * (cw + 12 * s), cy, cw, ch), "HATCHERY LV 3", s);

            // start
            float sw = Mathf.Min(220 * s, r.xMax - pad - (cx + 4 * (cw + 12 * s)));
            var start = new Rect(r.xMax - pad - sw, r.y + pad, sw, h - 2 * pad);
            bool can = Session.CanStart;
            var old = GUI.color;
            if (!can) GUI.color = new Color(1, 1, 1, 0.55f);
            if (Button(start, _btnStart, null, _hStart) && can) StartRaid();
            GUI.Label(new Rect(start.x, start.y + 10 * s, start.width, start.height * 0.55f), "START RAID", _hStart);
            var key = new Rect(start.center.x - 40 * s, start.yMax - 34 * s, 80 * s, 22 * s);
            if (Event.current.type == EventType.Repaint) _keyPill.Draw(key, false, false, false, false);
            GUI.Label(key, "SPACE", Text(TitleFont, Mathf.RoundToInt(12 * s), Color.white, TextAnchor.MiddleCenter));
            GUI.color = old;
        }

        void DinoCard(Rect r, DinoKind kind, float s)
        {
            bool raptor = kind == DinoKind.Velociraptor;
            Panel(r, raptor ? _cardRaptor : _cardAnky);
            if (_focusKind == kind && Event.current.type == EventType.Repaint) _cardSel.Draw(new Rect(r.x - 4 * s, r.y - 4 * s, r.width + 8 * s, r.height + 8 * s), false, false, false, false);
            var img = raptor ? RaptorCard : AnkyloCard;
            var imgRect = new Rect(r.x + 6 * s, r.y + 6 * s, r.width - 12 * s, r.height - 50 * s);
            if (img != null) GUI.DrawTexture(imgRect, img, ScaleMode.ScaleToFit);
            else if (Event.current.type == EventType.Repaint) { var o = GUI.color; GUI.color = raptor ? Toy.Raptor : Toy.Ankylo; GUI.DrawTexture(new Rect(imgRect.center.x - 24 * s, imgRect.center.y - 18 * s, 48 * s, 36 * s), Texture2D.whiteTexture); GUI.color = o; }
            var nameBand = new Rect(r.x + 4 * s, r.yMax - 42 * s, r.width - 8 * s, 38 * s);
            if (Event.current.type == EventType.Repaint) { var o = GUI.color; GUI.color = raptor ? new Color(0.55f, 0.82f, 0.30f) : new Color(0.55f, 0.65f, 0.82f); _barFillStyle.Draw(nameBand, false, false, false, false); GUI.color = o; }
            GUI.Label(new Rect(nameBand.x, nameBand.y + 2 * s, nameBand.width, 20 * s), raptor ? "VELOCIRAPTOR" : "ANKYLOSAURUS", _hCard);
            GUI.Label(new Rect(nameBand.x, nameBand.y + 20 * s, nameBand.width, 16 * s), raptor ? "FAST SWARM \u00b7 KEY 1" : "TANK \u00b7 KEY 2", Text(BodyFont, Mathf.RoundToInt(11 * s), Ink, TextAnchor.MiddleCenter));
            int count = Session.Plan.Count(kind);
            if (count > 0)
            {
                var badge = new Rect(r.xMax - 26 * s, r.y - 8 * s, 34 * s, 30 * s);
                if (Event.current.type == EventType.Repaint) _badge.Draw(badge, false, false, false, false);
                GUI.Label(badge, "x" + count, Text(TitleFont, Mathf.RoundToInt(14 * s), Color.white, TextAnchor.MiddleCenter));
            }
            var plusStyle = Text(TitleFont, Mathf.RoundToInt(18 * s), Color.white, TextAnchor.MiddleCenter);
            if (Button(new Rect(r.x + 6 * s, nameBand.y - 30 * s, 26 * s, 26 * s), _btnRound, "-", plusStyle)) RemoveKind(kind);
            if (Button(new Rect(r.xMax - 32 * s, nameBand.y - 30 * s, 26 * s, 26 * s), _btnRound, "+", plusStyle)) AddDino(kind);
            if (r.Contains(Event.current.mousePosition) && Event.current.type == EventType.Repaint) _focusKind = kind;
            if (_focusKind == kind)
            {
                string blurb = raptor ? "Targets: whatever is nearest" : "Targets: nearest Peck Tower first";
                float w = _bodyInk.CalcSize(new GUIContent(blurb)).x + 28 * s;
                var tip = new Rect(r.center.x - w * 0.5f, r.y - 46 * s, w, 32 * s);
                Panel(tip, _pill);
                GUI.Label(tip, blurb, _bodyInk);
            }
        }

        void LockedCard(Rect r, string label, float s)
        {
            Panel(r, _cardLocked);
            if (_ring != null)
            {
                // a simple padlock: ring top as the shackle, rounded block as the body
                var shackle = new Rect(r.center.x - 15 * s, r.y + 18 * s, 30 * s, 30 * s);
                GUI.DrawTextureWithTexCoords(new Rect(shackle.x, shackle.y, shackle.width, shackle.height * 0.5f), _ring, new Rect(0, 0.5f, 1, 0.5f));
                if (Event.current.type == EventType.Repaint) _chipOff.Draw(new Rect(r.center.x - 20 * s, r.y + 33 * s, 40 * s, 30 * s), false, false, false, false);
            }
            GUI.Label(new Rect(r.x, r.yMax - 46 * s, r.width, 22 * s), "LOCKED", Text(TitleFont, Mathf.RoundToInt(16 * s), new Color(0.85f, 0.88f, 0.95f), TextAnchor.MiddleCenter));
            GUI.Label(new Rect(r.x, r.yMax - 26 * s, r.width, 18 * s), label, _bodySmall);
        }

        void DrawTinted(GUIStyle st, Color c, Rect r, bool a, bool b2, bool c2, bool d)
        {
            var o = GUI.color; GUI.color = c; st.Draw(r, a, b2, c2, d); GUI.color = o;
        }

        void OnDestroy()
        {
            foreach (var t in _uiTextures) if (t != null) Destroy(t);
            _uiTextures.Clear();
        }

        static string Clock(Battle b)
        {
            int left = Mathf.Max(0, Rules.MaxRaidTicks - b.Tick) / Rules.TickHz;
            return (left / 60) + ":" + (left % 60).ToString("00");
        }

        void DrawBattleHud(float s, Battle b)
        {
            // top-right counters: raid clock and dinos left
            var clock = new Rect(Screen.width - 14 * s - 150 * s, 12 * s, 150 * s, 44 * s);
            Panel(clock, _panel);
            GUI.Label(clock, Clock(b), Text(TitleFont, Mathf.RoundToInt(26 * s), Color.white, TextAnchor.MiddleCenter));
            var dinos = new Rect(clock.x - 12 * s - 190 * s, 12 * s, 190 * s, 44 * s);
            Panel(dinos, _panel);
            GUI.Label(dinos, "DINOS " + b.DinosAlive + "/" + b.Units.Count, Text(TitleFont, Mathf.RoundToInt(20 * s), Toy.BarGood, TextAnchor.MiddleCenter));

            // Roost Heart bar (bottom centre)
            var r = new Rect(Screen.width * 0.5f - 260 * s, Screen.height - 74 * s, 520 * s, 60 * s);
            Panel(r, _panel);
            GUI.Label(new Rect(r.x + 16 * s, r.y + 4 * s, 260 * s, 24 * s), "ROOST HEART", Text(TitleFont, Mathf.RoundToInt(17 * s), Orange));
            GUI.Label(new Rect(r.x, r.y + 4 * s, r.width - 16 * s, 24 * s), b.Heart.Hp + " / " + b.Heart.MaxHp + "   \u00b7   DEFENSES DOWN " + b.StructuresDestroyed(false), Text(BodyFont, Mathf.RoundToInt(14 * s), Color.white, TextAnchor.MiddleRight));
            var bar = new Rect(r.x + 14 * s, r.y + 32 * s, r.width - 28 * s, 18 * s);
            if (Event.current.type == EventType.Repaint)
            {
                _barBack.Draw(bar, false, false, false, false);
                float f = b.Heart.Hp / (float)b.Heart.MaxHp;
                if (f > 0) { var o = GUI.color; GUI.color = Toy.Coral; _barFillStyle.Draw(new Rect(bar.x + 3 * s, bar.y + 3 * s, Mathf.Max(10 * s, (bar.width - 6 * s) * f), bar.height - 6 * s), false, false, false, false); GUI.color = o; }
            }
        }

        void DrawResult(float s, Battle b)
        {
            float w = 540 * s, h = 270 * s;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            Panel(r, _panel);
            bool win = b.Outcome == Outcome.Win;
            var big = new GUIStyle(_hBig); big.normal.textColor = win ? Gold : Toy.Coral;
            GUI.Label(new Rect(r.x, r.y + 18 * s, w, 70 * s), win ? "VICTORY!" : "RAID FAILED", big);
            string why = win ? "The Roost Heart is smashed." : b.Outcome == Outcome.LoseTimeUp ? "Time ran out before the Roost Heart fell." : "Every dino in the flock was knocked out.";
            int secs = b.Tick / Rules.TickHz;
            GUI.Label(new Rect(r.x + 20 * s, r.y + 96 * s, w - 40 * s, 60 * s),
                why + "\nRaid time " + (secs / 60) + ":" + (secs % 60).ToString("00") + "   \u00b7   Defenses down " + b.StructuresDestroyed(false) + "   \u00b7   Dinos left " + b.DinosAlive, _bodyCenter);
            var btn = new Rect(r.x + w * 0.5f - 130 * s, r.yMax - 82 * s, 260 * s, 60 * s);
            if (Button(btn, _btnRetry, "RETRY  (R)", Text(TitleFont, Mathf.RoundToInt(26 * s), Color.white, TextAnchor.MiddleCenter))) Retry();
        }
    }
}
