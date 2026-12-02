using System;
using System.Collections.Generic;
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
        public Material BaseMaterial;
        public Light Sun;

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
        float _acc;
        string _toast = "";
        float _toastT;
        RaidPhase _lastPhase = (RaidPhase)255;
        int _lastLoggedSecond = -1;
        bool _autoStart;

        struct Shot { public GameObject Go; public Vector3 A, B; public float T, Dur; public bool Spark; }

        void Awake()
        {
            if (BaseMaterial == null) BaseMaterial = new Material(Shader.Find("Standard")); // tests build the rig without the scene
            Toy.Init(BaseMaterial);
            _cam = Camera.main;
            _rig = _cam.GetComponent<CameraRig>();
            if (_rig == null) _rig = _cam.gameObject.AddComponent<CameraRig>();
            _cam.backgroundColor = Toy.DeepWater;
            _cam.clearFlags = CameraClearFlags.SolidColor;

            Session = new RaidSession(IsleLayout.SunscaleCove());
            _isleView = new IsleView(Session.Isle, transform);
            ParseUrl(Application.absoluteURL);
            if (ScenerySeed == 0) ScenerySeed = (uint)(DateTime.Now.Ticks & 0x7FFFFFFF) | 1u; // cosmetic only
            _isleView.BuildScenery(ScenerySeed);
            _rig.ResetView(new Vector3(Session.Isle.Width * 0.5f, 0, Session.Isle.Height * 0.5f - 1.5f), 26f);
            RebuildBattleViews();
            if (QaMode) QaLogSlots();
        }

        void ParseUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            int q = url.IndexOf('?');
            if (q < 0) return;
            var args = new Dictionary<string, string>();
            foreach (var part in url.Substring(q + 1).Split('&'))
            {
                var kv = part.Split('=');
                args[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
            }
            if (!args.ContainsKey("qa")) return;      // every hook below is QA-only
            QaMode = true;
            string v;
            if (args.TryGetValue("scenery", out v)) { uint s; if (uint.TryParse(v, out s)) ScenerySeed = s; }
            if (args.TryGetValue("speed", out v)) { float f; if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) SimSpeed = Mathf.Clamp(f, 0.25f, 40f); }
            if (args.TryGetValue("preset", out v)) { var d = Presets.ByName(v); if (d != null) Session.SetPlan(d); }
            if (args.TryGetValue("autostart", out v)) _autoStart = v != "0";
            Debug.Log("DW:QA mode speed=" + SimSpeed + " scenery=" + ScenerySeed + " plan=" + Session.Plan.Describe());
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
            RebuildBattleViews();
            Toast("Raid launched! The flock fights on its own now.");
            return true;
        }

        public void Retry()
        {
            Session.Retry();
            Paused = false;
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
            foreach (var s in _shots) if (s.Go != null) Destroy(s.Go);
            _shots.Clear(); _shotPool.Clear();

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
                foreach (var u in Session.Battle.Units) _dinoViews.Add(new DinoView(u, _battleRoot));
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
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
                _craftViews[i].SetCargoVisible(battle == null || battle.Tick < Rules.LandingDelayTicks);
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
                        Debug.Log("DW:RESULT outcome=" + battle.Outcome + " ticks=" + battle.Tick + " seconds=" + battle.Seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                                  + " hash=" + battle.StateHash().ToString("x16") + " plan=" + Session.Plan.Describe());
                }
                if (Session.Phase == RaidPhase.Deploy && _autoStart) { _autoStart = false; StartRaid(); }
            }
            if (QaMode && battle != null && Session.Phase == RaidPhase.Battle)
            {
                int sec = battle.Tick / Rules.TickHz;
                if (sec / 10 != _lastLoggedSecond)
                {
                    _lastLoggedSecond = sec / 10;
                    Debug.Log("DW:TICK t=" + sec + " heart=" + battle.Heart.Hp + " dinos=" + battle.DinosAlive + " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("0"));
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
                        SpawnShot(Toy.World(e.Ax, e.Ay, 1.45f), Toy.World(e.Bx, e.By, 0.4f), 0.18f, false);
                        break;
                    case SimEventType.DinoStrike:
                    case SimEventType.HedgePrick:
                        if (e.Source < _dinoViews.Count) _dinoViews[e.Source].Hop();
                        _structureViews[e.Target].Punch();
                        SpawnShot(Toy.World(e.Bx, e.By, 0.6f), Toy.World(e.Bx, e.By, 0.6f), 0.15f, true);
                        break;
                }
            }
        }

        void SpawnShot(Vector3 a, Vector3 b, float dur, bool spark)
        {
            if (_shots.Count > 80) return;
            GameObject go = _shotPool.Count > 0 ? _shotPool.Pop() : Toy.Part(PrimitiveType.Sphere, _battleRoot, spark ? Toy.Spark : Toy.Beak, a, Vector3.one * 0.16f);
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
                    if (Input.GetKeyDown(KeyCode.Tab) && Session.Plan.Crafts.Count > 0) Session.SelectedCraft = (Session.SelectedCraft + 1) % Session.Plan.Crafts.Count;
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) StartRaid();
                    break;
                case RaidPhase.Battle:
                    // Spectate only: pause just pauses, it never opens orders.
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) Paused = !Paused;
                    break;
                case RaidPhase.Result:
                    if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) Retry();
                    break;
            }
        }

        public bool ClickWorld(Vector3 screen)
        {
            var ray = _cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            var p = ray.origin + ray.direction * t;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.z);
            int slot = NearestSlot(p, 0.9f);
            if (slot < 0)
            {
                if (Session.Isle.InBounds(x, y) && Session.Isle.At(x, y) != TileKind.Water) Toast("Landing craft can only beach on the glowing shore rings.");
                return false;
            }
            int before = Session.Plan.Crafts.Count;
            if (!Session.ClickShoreSlot(slot)) { Toast("All " + Rules.MaxCraft + " landing craft are placed. Delete one to move it."); return false; }
            if (Session.Plan.Crafts.Count > before) { RebuildBattleViews(); Toast("Craft placed. Add dinos: 1 = Velociraptor, 2 = Ankylosaurus."); }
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
            var sp = _cam.WorldToScreenPoint(Toy.TileCenter(s.X, s.Y));
            return new Vector2(sp.x, Screen.height - sp.y); // top-left origin, like the browser
        }

        void QaLogSlots()
        {
            _rig.Apply();
            for (int i = 0; i < Session.Isle.ShoreSlots.Length; i++)
            {
                var p = SlotScreenPoint(i);
                Debug.Log("DW:SLOT " + i + " " + (p.x / Screen.width).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + " " + (p.y / Screen.height).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        void AddDino(DinoKind k)
        {
            if (Session.SelectedCraft < 0) { Toast("Click a shore ring to place a landing craft first."); return; }
            if (!Session.AddDino(k))
            {
                Toast(Session.Plan.Population >= Rules.PopulationCap ? "Flock is full (" + Rules.PopulationCap + " dinos)." : "This craft is full (" + Rules.CraftCapacity + " dinos).");
                return;
            }
            RefreshCraft();
        }

        void RemoveCraft() { if (Session.RemoveSelectedCraft()) RebuildBattleViews(); }

        void RefreshCraft()
        {
            for (int i = 0; i < _craftViews.Count && i < Session.Plan.Crafts.Count; i++) _craftViews[i].SetLoad(Session.Plan.Crafts[i]);
        }

        // ------------------------------------------------------------------ UI (IMGUI placeholder, chunky + high contrast)

        GUIStyle _panel, _title, _body, _button, _small, _big;
        float _uiScale;
        readonly List<Rect> _uiRects = new List<Rect>();

        bool PointerOverUi()
        {
            var m = Input.mousePosition;
            var p = new Vector2(m.x, Screen.height - m.y);
            foreach (var r in _uiRects) if (r.Contains(p)) return true;
            return false;
        }

        void EnsureStyles()
        {
            float s = Mathf.Max(0.75f, Screen.height / 720f);
            if (_panel != null && Mathf.Approximately(s, _uiScale)) return;
            _uiScale = s;
            var bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0.08f, 0.10f, 0.16f, 0.86f)); bg.Apply();
            var btn = new Texture2D(1, 1); btn.SetPixel(0, 0, new Color(1f, 0.82f, 0.25f)); btn.Apply();
            var btnHover = new Texture2D(1, 1); btnHover.SetPixel(0, 0, new Color(1f, 0.9f, 0.5f)); btnHover.Apply();
            _panel = new GUIStyle { normal = { background = bg }, padding = new RectOffset((int)(12 * s), (int)(12 * s), (int)(10 * s), (int)(10 * s)) };
            _title = new GUIStyle { fontSize = (int)(26 * s), fontStyle = FontStyle.Bold, normal = { textColor = Color.white }, wordWrap = true };
            _big = new GUIStyle(_title) { fontSize = (int)(44 * s), alignment = TextAnchor.MiddleCenter };
            _body = new GUIStyle { fontSize = (int)(17 * s), normal = { textColor = new Color(0.92f, 0.94f, 1f) }, wordWrap = true };
            _small = new GUIStyle(_body) { fontSize = (int)(14 * s) };
            _button = new GUIStyle
            {
                fontSize = (int)(18 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                normal = { background = btn, textColor = new Color(0.15f, 0.1f, 0.05f) },
                hover = { background = btnHover, textColor = new Color(0.15f, 0.1f, 0.05f) },
                active = { background = btnHover, textColor = Color.black },
                padding = new RectOffset(6, 6, 4, 4),
            };
        }

        void OnGUI()
        {
            EnsureStyles();
            if (Event.current.type == UnityEngine.EventType.Layout) _uiRects.Clear();
            float s = _uiScale;
            var b = Session.Battle;

            // top bar
            var top = new Rect(10 * s, 10 * s, 430 * s, 74 * s);
            Track(top);
            GUI.Box(top, GUIContent.none, _panel);
            GUI.Label(new Rect(top.x + 12 * s, top.y + 6 * s, top.width - 24 * s, 34 * s), "Dino Worlds - " + Session.Isle.Name, _title);
            string sub = Session.Phase == RaidPhase.Deploy ? "Deploy: " + Session.Plan.Crafts.Count + "/" + Rules.MaxCraft + " craft, " + Session.Plan.Population + "/" + Rules.PopulationCap + " dinos"
                : Session.Phase == RaidPhase.Battle ? Clock(b) + "   Roost Heart " + b.Heart.Hp + "/" + b.Heart.MaxHp + "   Dinos " + b.DinosAlive + (Paused ? "   PAUSED" : "")
                : "Raid over";
            GUI.Label(new Rect(top.x + 12 * s, top.y + 42 * s, top.width - 24 * s, 26 * s), sub, _body);

            if (Session.Phase == RaidPhase.Deploy) DrawDeployTray(s);
            else if (Session.Phase == RaidPhase.Battle) DrawBattleHud(s, b);
            else DrawResult(s, b);

            if (_toastT > 0 && !string.IsNullOrEmpty(_toast))
            {
                var r = new Rect(Screen.width * 0.5f - 300 * s, 96 * s, 600 * s, 40 * s);
                GUI.Box(r, GUIContent.none, _panel);
                GUI.Label(new Rect(r.x + 10 * s, r.y + 8 * s, r.width - 20 * s, r.height), _toast, new GUIStyle(_body) { alignment = TextAnchor.UpperCenter });
            }
        }

        void Track(Rect r) { if (Event.current.type == UnityEngine.EventType.Layout || Event.current.type == UnityEngine.EventType.Repaint) { if (!_uiRects.Contains(r)) _uiRects.Add(r); } }

        static string Clock(Battle b)
        {
            int left = Mathf.Max(0, Rules.MaxRaidTicks - b.Tick) / Rules.TickHz;
            return "Time " + (left / 60) + ":" + (left % 60).ToString("00");
        }

        void DrawDeployTray(float s)
        {
            float w = 760 * s, h = 150 * s;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height - h - 10 * s, w, h);
            Track(r);
            GUI.Box(r, GUIContent.none, _panel);
            int sel = Session.SelectedCraft;
            string head = sel >= 0 ? "Craft " + (sel + 1) + " selected (" + Session.Plan.Crafts[sel].Load.Count + "/" + Rules.CraftCapacity + ")" : "Click a glowing shore ring to beach a landing craft";
            GUI.Label(new Rect(r.x + 14 * s, r.y + 8 * s, w - 28 * s, 26 * s), head, _body);

            float bw = 170 * s, bh = 52 * s, y = r.y + 40 * s, x = r.x + 14 * s;
            if (GUI.Button(new Rect(x, y, bw, bh), new GUIContent("1  Velociraptor", Rules.Stats(DinoKind.Velociraptor).Blurb), _button)) AddDino(DinoKind.Velociraptor);
            x += bw + 8 * s;
            if (GUI.Button(new Rect(x, y, bw, bh), new GUIContent("2  Ankylosaurus", Rules.Stats(DinoKind.Ankylosaurus).Blurb), _button)) AddDino(DinoKind.Ankylosaurus);
            x += bw + 8 * s;
            if (GUI.Button(new Rect(x, y, 110 * s, bh), new GUIContent("Undo dino", "Backspace"), _button)) { if (Session.RemoveDino()) RefreshCraft(); }
            x += 118 * s;
            if (GUI.Button(new Rect(x, y, 110 * s, bh), new GUIContent("Pull craft", "Delete"), _button)) RemoveCraft();
            x += 118 * s;
            var startStyle = new GUIStyle(_button) { fontSize = (int)(22 * s) };
            GUI.enabled = Session.CanStart;
            if (GUI.Button(new Rect(x, y, r.xMax - x - 14 * s, bh), new GUIContent("START", "Space"), startStyle)) StartRaid();
            GUI.enabled = true;
            string tip = GUI.tooltip;
            GUI.Label(new Rect(r.x + 14 * s, y + bh + 8 * s, w - 28 * s, 44 * s),
                string.IsNullOrEmpty(tip) ? "Right/middle-drag or WASD to pan, wheel to zoom. Tab cycles craft. Red rings show Peck Tower range. After START there are no orders." : tip, _small);
        }

        void DrawBattleHud(float s, Battle b)
        {
            float w = 420 * s;
            var r = new Rect(Screen.width - w - 10 * s, 10 * s, w, 74 * s);
            Track(r);
            GUI.Box(r, GUIContent.none, _panel);
            GUI.Label(new Rect(r.x + 12 * s, r.y + 8 * s, w - 24 * s, 30 * s), "Autonomous fight - no orders", _body);
            GUI.Label(new Rect(r.x + 12 * s, r.y + 36 * s, w - 24 * s, 30 * s), "Esc pauses. Pan/zoom to spectate. Defenses down: " + b.StructuresDestroyed(false), _small);
            float f = b.Heart.Hp / (float)b.Heart.MaxHp;
            var bar = new Rect(Screen.width * 0.5f - 200 * s, Screen.height - 40 * s, 400 * s, 22 * s);
            GUI.Box(bar, GUIContent.none, _panel);
            var tex = Texture2D.whiteTexture;
            var old = GUI.color; GUI.color = Toy.HeartEgg;
            GUI.DrawTexture(new Rect(bar.x + 3, bar.y + 3, (bar.width - 6) * f, bar.height - 6), tex);
            GUI.color = old;
        }

        void DrawResult(float s, Battle b)
        {
            float w = 520 * s, h = 250 * s;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            Track(r);
            GUI.Box(r, GUIContent.none, _panel);
            bool win = b.Outcome == Outcome.Win;
            GUI.Label(new Rect(r.x, r.y + 14 * s, w, 60 * s), win ? "VICTORY!" : "RAID FAILED", _big);
            string why = win ? "The Roost Heart is smashed." : b.Outcome == Outcome.LoseTimeUp ? "Time ran out before the Roost Heart fell." : "Every dino in the flock was knocked out.";
            int secs = b.Tick / Rules.TickHz;
            GUI.Label(new Rect(r.x + 20 * s, r.y + 84 * s, w - 40 * s, 60 * s),
                why + "\nRaid time " + (secs / 60) + ":" + (secs % 60).ToString("00") + "   Defenses down " + b.StructuresDestroyed(false) + "   Dinos left " + b.DinosAlive,
                new GUIStyle(_body) { alignment = TextAnchor.UpperCenter });
            if (GUI.Button(new Rect(r.x + w * 0.5f - 130 * s, r.yMax - 76 * s, 260 * s, 56 * s), "RETRY  (R)", new GUIStyle(_button) { fontSize = (int)(22 * s) })) Retry();
        }
    }
}
