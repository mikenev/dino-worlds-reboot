using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Owns the engine-free Campaign (home roost, isle map, raids) and every view. A raid advances only in fixed 1/10 s sim
    /// ticks drawn from an accumulator; frame rate and spectate speed change how many ticks run per frame, never what a tick does.
    /// Split across GameController.cs (flow + frame), .Input.cs (mouse, touch, keys) and .Ui.cs (IMGUI screens).
    /// </summary>
    public sealed partial class GameController : MonoBehaviour
    {
        [Header("Look")]
        public Material BaseMaterial;
        public Light Sun;
        public Font TitleFont;                  // Luckiest Guy
        public Font BodyFont;                   // Baloo 2
        public Mesh CubeMesh, SphereMesh, CylinderMesh;  // built-in primitives, serialized by BuildWeb
        public ArtKit Art = new ArtKit();
        [Header("Audio")]
        public AudioKit Sound = new AudioKit();
        [Range(0, 1)] public float MasterVolume = 0.9f;

        public Campaign Game { get; private set; }
        public RaidSession Session { get { return Game.Raid; } }
        public GameScreen ScreenNow { get { return Game.Screen; } }
        public bool Paused { get; private set; }
        public bool QaMode { get; private set; }
        public float SimSpeed = 1f;              // >1 only via ?qa&speed=N (fast-forward for tests)
        public int SpectateSpeed { get; private set; } = 1;   // x1 / x2 view toggle; ticks stay identical
        public uint ScenerySeed { get; private set; }
        public string LastRefusal { get; private set; } = "";
        public CameraRig Rig { get { return _rig; } }

        CameraRig _rig;
        Camera _cam;
        HomeView _home;
        IsleView _isleView;
        int _isleViewFor = -1;
        Transform _raidRoot, _battleRoot;
        readonly List<StructureView> _structureViews = new List<StructureView>();
        readonly List<DinoView> _dinoViews = new List<DinoView>();
        readonly List<CraftView> _craftViews = new List<CraftView>();
        Fx _fx;
        AudioSource _musicHome, _musicBattle, _sfx;
        float _acc;
        string _toast = "";
        float _toastT;
        readonly ResultGate _gate = new ResultGate();
        RaidPhase _lastPhase = (RaidPhase)255;
        GameScreen _lastScreen = (GameScreen)255;
        ulong _lastEcon;
        int _lastLoggedTen = -1;
        bool _autoStart;
#pragma warning disable 0649   // the ?qa fields are only assigned in editor / DW_QA builds
        int _qaIsle = -1;
        string _qaPreset;
#pragma warning restore 0649
        Vector2Int _framedFor;
        float _startShake;
        float _duck = 1f;
        readonly Dictionary<AudioClip, float> _lastPlayed = new Dictionary<AudioClip, float>();
        Action<Vector3> _onDartArrive;

        void Awake()
        {
            if (BaseMaterial == null) BaseMaterial = new Material(Shader.Find("Standard")); // tests build the rig without the scene
            Toy.Init(BaseMaterial, CubeMesh, SphereMesh, CylinderMesh);
            Input.simulateMouseWithTouches = false;   // touches are read directly; no double handling via emulated mouse
            _cam = Camera.main;
            _rig = _cam.GetComponent<CameraRig>();
            if (_rig == null) _rig = _cam.gameObject.AddComponent<CameraRig>();
            CameraRig.SetupLens(_cam);
            if (FindAnyObjectByType<AudioListener>() == null) _cam.gameObject.AddComponent<AudioListener>();
            _cam.backgroundColor = Toy.DeepWater;
            _cam.clearFlags = CameraClearFlags.SolidColor;

            // loops stream in the background: the clip is only handed to its source once loaded (no "length of sound" warnings)
            _musicHome = MakeSource(null, true, 0.45f);
            _musicBattle = MakeSource(null, true, 0f);
            _sfx = MakeSource(null, false, 1f);
            _onDartArrive = OnDartArrive;

            Game = new Campaign();
            _home = new HomeView(transform, Art);
            _raidRoot = new GameObject("Raid").transform;
            _raidRoot.SetParent(transform, false);
            _fx = new Fx(_raidRoot);
            ParseUrl(Application.absoluteURL);
            if (ScenerySeed == 0) ScenerySeed = (uint)(DateTime.Now.Ticks & 0x7FFFFFFF) | 1u; // cosmetic only
            if (QaMode) Debug.Log("DW:QA mode speed=" + SimSpeed.ToString(CultureInfo.InvariantCulture) + " scenery=" + ScenerySeed);
            if (_qaIsle >= 0) QaJump(_qaIsle, _qaPreset);
            SyncScreenObjects();
        }

        AudioSource MakeSource(AudioClip clip, bool loop, float vol)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.clip = clip; s.volume = vol * MasterVolume;
            return s;
        }

        void Start()
        {
            ResetCamera();
        }

        /// <summary>?qa hooks exist only in the editor and in QA builds (scripting define DW_QA, BuildWeb.BuildQa); the shipped
        /// WebGL build compiles them out, so ?qa&amp;grant=... does nothing there (QA M2 note 4).</summary>
        public const bool QaHooksBuilt =
#if DW_QA || UNITY_EDITOR
            true;
#else
            false;
#endif

        void ParseUrl(string url)
        {
#if DW_QA || UNITY_EDITOR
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
            if (args.TryGetValue("grant", out v))
            {
                var ab = v.Split(',');
                int a, s;
                if (ab.Length == 2 && int.TryParse(ab[0], out a) && int.TryParse(ab[1], out s)) Game.Roost.Grant(a, s);
            }
            if (args.TryGetValue("isle", out v)) { int i; if (int.TryParse(v, out i)) _qaIsle = Mathf.Clamp(i, 0, IsleLayout.IsleCount - 1); }
            if (args.TryGetValue("preset", out v)) { _qaPreset = v; if (_qaIsle < 0) _qaIsle = 0; }
            if (args.TryGetValue("autostart", out v)) _autoStart = v != "0";
            if (args.TryGetValue("replay", out v) && v.Length > 0 && v != "-")
            {
                try { _qaReplay = InputLog.Parse(v); }
                catch (FormatException) { Debug.Log("DW:QA bad replay log"); }
            }
#endif
        }

        List<BattleInput> _qaReplay;

        static string Unescape(string s)
        {
            try { return Uri.UnescapeDataString(s); } catch (Exception) { return s; }
        }

        /// <summary>QA/test: unlock the way to an isle, shape the roost to a preset's roster and open its deployment with that plan.</summary>
        public bool QaJump(int isle, string preset)
        {
            var e = string.IsNullOrEmpty(preset) ? null : Presets.Find(isle, preset);
            Game.QaPrepare(isle, e.HasValue ? e.Value.Roster : null);
            if (Game.Screen == GameScreen.Raid && !Game.ReturnHome()) return false;
            if (!BeginRaid(isle)) return false;
            if (e.HasValue) { Session.SetPlan(e.Value.Plan); RebuildBattleViews(); }
            if (QaMode) Debug.Log("DW:QA jump isle=" + isle + " preset=" + (preset ?? "-") + " plan=" + Session.Plan.Describe());
            return true;
        }

        /// <summary>Test entry point (PlayMode tests).</summary>
        public void ConfigureForTest(int isle, string preset, float speed, uint scenery)
        {
            QaMode = true;
            SimSpeed = speed;
            ScenerySeed = scenery;
            if (Game.Screen == GameScreen.Raid && Session.Phase == RaidPhase.Result) Retry();
            if (Game.Screen == GameScreen.Raid) ReturnHome();
            QaJump(isle, preset);
        }

        // ------------------------------------------------------------------ flow

        public bool OpenMap()
        {
            if (!Game.OpenMap()) return false;
            Selected = null; Moving = false;
            Sfx(Sound.CraftSplash, 0.2f, 0.5f);
            return true;
        }

        public bool CloseMap() { return Game.CloseMap(); }

        public bool BeginRaid(int isle)
        {
            if (Game.Screen == GameScreen.Home) Game.OpenMap();
            if (!Game.BeginRaid(isle))
            {
                if (isle >= 0 && isle < IsleLayout.IsleCount && !Game.Roost.IsleUnlocked(isle)) Toast("Clear " + IsleLayout.InfoOf(isle - 1).Name + " first to unlock this isle.");
                return false;
            }
            if (_isleViewFor != isle)
            {
                if (_isleView != null) Destroy(_isleView.Root.gameObject);
                _isleView = new IsleView(Session.Isle, _raidRoot, Art);
                _isleViewFor = isle;
            }
            _isleView.BuildScenery(ScenerySeed ^ (uint)(isle * 7919));
            Paused = false; SpectateSpeed = 1;
            _gate.Hide();
            RebuildBattleViews();
            SyncScreenObjects();
            ResetCamera();
            Toast(Session.Plan.Crafts.Count > 0 ? "Your last plan here is loaded. Tweak it or press START." : "Beach a craft on a shore ring. Green rings: most dinos survive the landing.");
            return true;
        }

        public bool StartRaid()
        {
            if (Game.Screen != GameScreen.Raid) return false;
            var why = Session.WhyNotStart();
            var replay = why == StartRefusal.None ? _qaReplay : null;   // QA: replay a recorded rally log once
            if (why != StartRefusal.None || !Game.StartBattle(replay))
            {
                LastRefusal = RefusalText(why);
                Toast(LastRefusal);
                _startShake = 0.6f;
                if (QaMode) Debug.Log("DW:REFUSED " + why);
                return false;
            }
            _qaReplay = null;
            Paused = false;
            _acc = 0;
            _lastLoggedTen = -1;
            RebuildBattleViews();
            _rallyHinted = false;
            if (QaMode && replay != null) Debug.Log("DW:QA replay inputs=" + InputLog.Format(replay));
            Toast("Raid launched! Once the flock lands, tap a target to RALLY them onto it.");
            return true;
        }

        static string RefusalText(StartRefusal why)
        {
            switch (why)
            {
                case StartRefusal.NoCraft: return "Can't start yet: beach a landing craft on a shore ring first.";
                case StartRefusal.EmptyCraft: return "Can't start yet: every landing craft needs at least one dino.";
                case StartRefusal.OverCap: return "Can't start yet: the flock is over its space.";
                case StartRefusal.NotDeploying: return "The raid is already under way.";
                default: return "Can't start yet.";
            }
        }

        public bool Retry()
        {
            if (Game.Screen != GameScreen.Raid || !Game.Retry()) return false;
            Paused = false; SpectateSpeed = 1;   // QA M2 note 8: x2 never carries into the next raid
            _lastLoggedTen = -1;
            _gate.Hide();
            RebuildBattleViews();
            ResetCamera();   // QA M1: Retry used to keep a panned/zoomed camera
            Toast("Back on the beach. Adjust your craft and press START.");
            return true;
        }

        public bool ReturnHome()
        {
            if (!Game.ReturnHome()) return false;
            Paused = false; SpectateSpeed = 1; _leaveArmedUntil = -1f;
            _toast = ""; _toastT = 0f;   // M4: "Leave this raid?" (or any raid toast) must not follow you home
            _resultFor = -1; _noteFor = -1;   // the next raid's result text is rebuilt (Attempts restarts at 1)
            _gate.Hide();
            ClearBattleViews();
            SyncScreenObjects();
            ResetCamera();
            return true;
        }

        public void TogglePause()
        {
            if (Game.Screen != GameScreen.Raid || Session.Phase != RaidPhase.Battle) { Paused = false; return; }
            Paused = !Paused;
            if (QaMode) Debug.Log("DW:PAUSE " + (Paused ? 1 : 0));
        }

        public void ToggleSpectateSpeed() { SpectateSpeed = SpectateSpeed == 1 ? 2 : 1; }

        void Toast(string s) { _toast = s; _toastT = 3.5f; }

        void SyncScreenObjects()
        {
            bool raid = Game.Screen == GameScreen.Raid;
            if (_home.Root.gameObject.activeSelf == raid) _home.Root.gameObject.SetActive(!raid);
            if (_raidRoot.gameObject.activeSelf != raid) _raidRoot.gameObject.SetActive(raid);
        }

        /// <summary>Default view for the current screen (C / Home key, on Retry, on screen change). Never leaves the isle.</summary>
        public void ResetCamera()
        {
            _framedFor = new Vector2Int(Screen.width, Screen.height);
            if (Game.Screen != GameScreen.Raid)
            {
                _rig.Bounds = Framing.Box(-1f, Roost.GridW + 1f, -2f, Roost.GridH + 1f);
                _rig.ResetView(new Vector3(Roost.GridW * 0.5f, 0, Roost.GridH * 0.5f - 1.2f), 21f);
            }
            else
            {
                var isle = Session.Isle;
                _rig.Bounds = Framing.Land(isle, 1.5f);
                var focus = new Vector3(isle.Width * 0.5f, 0, isle.Height * 0.5f + 0.6f);
                _rig.ResetView(focus, 38f);
                // every shore ring (its whole tap area) and its badge must sit between the title plate and the tray's info row
                // (M4: the south rings used to slip under the info row / REMOVE CRAFT button, so taps there missed): nudge, then zoom out
                float u = UiScale;
                float infoTop = DeployInfoRowTop(u) - 6f * u;
                float top = (Compact ? 56f : 82f) * u + 50f * u;
                int lastDir = 0;   // agy M4: a 0.25 nudge can flip "too low" into "too high" forever; when the nudge reverses, zoom out instead
                for (int guard = 0; guard < 160; guard++)
                {
                    float lowest = 0, highest = float.MaxValue, left = float.MaxValue, right = 0;
                    for (int i = 0; i < isle.ShoreSlots.Length; i++)
                    {
                        var sp = SlotScreenPoint(i);
                        var sl = isle.ShoreSlots[i];
                        float ringLow = GuiPoint(Toy.TileCenter(sl.X, sl.Y) + new Vector3(0, 0, -SlotTapRadius)).y;   // south edge of the tap area
                        lowest = Mathf.Max(lowest, Mathf.Max(sp.y, ringLow)); highest = Mathf.Min(highest, sp.y);
                        left = Mathf.Min(left, sp.x); right = Mathf.Max(right, sp.x);
                    }
                    bool low = lowest > infoTop, high = highest < top, side = left < 24f * u || right > Screen.width - 24f * u;
                    if (!low && !high && !side) break;
                    float dist = _rig.Distance;
                    int dir = low ? -1 : high ? 1 : 0;
                    if ((low && high) || side || (dir != 0 && lastDir != 0 && dir != lastDir)) { if (dist >= Framing.MaxDistance - 0.01f) break; dist += 1f; lastDir = 0; }
                    else { focus.z += 0.25f * dir; lastDir = dir; }
                    _rig.ResetView(focus, dist);
                }
                if (QaMode) QaLogSlots();
            }
            if (QaMode) Debug.Log("DW:CAM reset focus=" + _rig.Focus.x.ToString("0.00", CultureInfo.InvariantCulture) + "," + _rig.Focus.z.ToString("0.00", CultureInfo.InvariantCulture) + " dist=" + _rig.Distance.ToString("0.0", CultureInfo.InvariantCulture));
        }

        void ClearBattleViews()
        {
            if (_battleRoot != null) Destroy(_battleRoot.gameObject);
            _battleRoot = null;
            _structureViews.Clear(); _dinoViews.Clear(); _craftViews.Clear();
            _fx.Clear();
        }

        void RebuildBattleViews()
        {
            ClearBattleViews();
            if (Game.Screen != GameScreen.Raid) return;
            _battleRoot = new GameObject("Battle").transform;
            _battleRoot.SetParent(_raidRoot, false);
            StructureState[] structures;
            if (Session.Battle != null) structures = Session.Battle.Structures;
            else
            {
                var isle = Session.Isle;
                structures = new StructureState[isle.Structures.Length];
                for (int i = 0; i < structures.Length; i++)
                {
                    int hp = isle.Structures[i].Kind == StructureKind.RoostHeart ? isle.Info.HeartHp : Rules.StructureHp(isle.Structures[i].Kind);
                    structures[i] = new StructureState { Def = isle.Structures[i], Hp = hp, MaxHp = hp };
                }
            }
            foreach (var st in structures) _structureViews.Add(new StructureView(st, _battleRoot, Art, Session.Isle));
            foreach (var c in Session.Plan.Crafts) _craftViews.Add(new CraftView(Session.Isle, c, _battleRoot));
            if (Session.Battle != null)
            {
                var perCraft = new int[Rules.MaxCraft];
                foreach (var u in Session.Battle.Units)
                {
                    int idx = u.Craft >= 0 && u.Craft < perCraft.Length ? perCraft[u.Craft]++ : 0;
                    _dinoViews.Add(new DinoView(u, idx, _battleRoot, Art));
                }
            }
        }

        // ------------------------------------------------------------------ frame

        float TickRate { get { return SimSpeed * SpectateSpeed; } }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            if (_framedFor.x != Screen.width || _framedFor.y != Screen.height)
            {
                if (Game.Screen != GameScreen.Raid || Session.Phase == RaidPhase.Deploy) ResetCamera();
                else _framedFor = new Vector2Int(Screen.width, Screen.height);
            }
            HandleInput(now);
            if (Portrait && Game.Screen == GameScreen.Raid && Session.Phase == RaidPhase.Battle && !Paused) { TogglePause(); if (QaMode) Debug.Log("DW:PAUSE portrait"); }

            bool inRaid = Game.Screen == GameScreen.Raid;
            if (inRaid && Session.Phase == RaidPhase.Battle && !Paused)
            {
                _acc += Mathf.Min(dt, 0.25f) * TickRate;
                const float tickLen = 1f / Rules.TickHz;
                int guard = 0;
                while (_acc >= tickLen && Session.Phase == RaidPhase.Battle && guard++ < 160)
                {
                    _acc -= tickLen;
                    Game.Step();
                    var b = Session.Battle;
                    for (int i = 0; i < _dinoViews.Count; i++) _dinoViews[i].OnTick(b.Units[i]);
                    ConsumeEvents(b);
                }
            }

            if (inRaid)
            {
                var battle = Session.Battle;
                float alpha = Mathf.Clamp01(_acc * Rules.TickHz);
                if (battle != null)
                {
                    for (int i = 0; i < _structureViews.Count; i++) _structureViews[i].Sync(battle.Structures[i], dt);
                    for (int i = 0; i < _dinoViews.Count; i++) _dinoViews[i].Render(battle.Units[i], Session.Phase == RaidPhase.Battle && !Paused ? alpha : 1f, Paused ? 0f : dt, now);
                }
                for (int i = 0; i < _craftViews.Count; i++)
                {
                    _craftViews[i].Bob(now);
                    bool loaded = battle == null;
                    if (!loaded) { var c = Session.Plan.Crafts[i]; loaded = battle.Tick < Rules.LandingDelayTicks + (c.Load.Count - 1) * Rules.StaggerTicks; }
                    _craftViews[i].SetCargoVisible(loaded);
                }
                _isleView.SetDeployMode(Session.Phase == RaidPhase.Deploy, Session.Plan, Session.SelectedCraft);
                if (!Paused) _fx.Update(dt);
                if (Session.Phase == RaidPhase.Result && !_gate.Showing) OnResult(now);
            }
            else
            {
                _home.Sync(Game.Roost);
                _home.SetSelection(Selected);
                _home.Animate(dt);
                UpdateHomeGhost();
            }
            if (_toastT > 0) _toastT -= dt;
            if (_startShake > 0) _startShake -= dt;
            UpdateMusic(dt);
            QaLogs();
        }

        void OnResult(float now)
        {
            _gate.Show(now);
            var b = Session.Battle;
            bool win = b.Outcome == Outcome.Win;
            _duck = 0.25f;
            Sfx(win ? Sound.WinSting : Sound.LoseSting, 0.5f, 0.8f);
            _lootSfxAt = now + 0.9f;
            _lootSfxStage = 0;
        }

        float _lootSfxAt; int _lootSfxStage = 2;

        // M3 goal 5: the battle bed sits under the combat SFX. Measured with Tools/qa/audio_levels.py (loudest 100 ms of each clip
        // at its in-game volume vs the battle loop's RMS): before, peck hits -8.2 dB and hedge crunch -4.2 dB under the bed.
        public const float BattleMusicVolume = 0.25f;
        const float LandingCallGap = 0.15f;
        float _lastLandingCall = -1f;
        // M4 mix: peck hit + hedge crunch clips were reshaped (+3 dB presence, +4 dB, limited); the shot/launch layers came down so busy fights stay under -1 dBTP
        public const float PeckShotVolume = 0.7f, PeckHitVolume = 1f, HedgeVolume = 1f, FanVolume = 0.75f, BoulderShotVolume = 0.7f, BoulderHitVolume = 0.8f;

        void StartWhenLoaded(AudioSource src, AudioClip clip)
        {
            if (src.isPlaying || clip == null) return;
            if (clip.loadState == AudioDataLoadState.Unloaded) { clip.LoadAudioData(); return; }
            if (clip.loadState != AudioDataLoadState.Loaded) return;
            src.clip = clip;
            src.Play();
            if (QaMode) Debug.Log("DW:MUSIC start " + clip.name);
        }

        void UpdateMusic(float dt)
        {
            bool raid = Game.Screen == GameScreen.Raid;
            if (_duck < 1f) _duck = Mathf.Min(1f, _duck + dt * 0.18f);
            float home = raid ? 0f : 0.45f;
            float battle = raid ? BattleMusicVolume * _duck : 0f;
            _musicHome.volume = Mathf.MoveTowards(_musicHome.volume, home * MasterVolume, dt * 0.6f);
            _musicBattle.volume = Mathf.MoveTowards(_musicBattle.volume, battle * MasterVolume, dt * 0.6f);
            StartWhenLoaded(_musicHome, Sound.HomeLoop);    // WebGL starts audio after the first click/key
            StartWhenLoaded(_musicBattle, Sound.BattleLoop);
            if (_lootSfxStage < 2 && Time.unscaledTime >= _lootSfxAt && Game.Screen == GameScreen.Raid && Game.RewardApplied)
            {
                var r = Game.LastReward;
                if (_lootSfxStage == 0 && r.Amber > 0) Sfx(Sound.AmberPickup, 0.1f, 0.7f);
                if (_lootSfxStage == 1 && r.Shards > 0) Sfx(Sound.ShardPickup, 0.1f, 0.7f);
                _lootSfxStage++;
                _lootSfxAt = Time.unscaledTime + 0.45f;
            }
        }

        Vector3 StructurePoint(int id, float h)
        {
            var s = Session.Battle.Structures[id];
            return Toy.World(s.CenterX, s.CenterY, h);
        }

        void OnDartArrive(Vector3 p) { Sfx(Sound.PeckHit, 0.09f, PeckHitVolume); }

        void ConsumeEvents(Battle b)
        {
            float sp = Mathf.Max(1f, TickRate);
            foreach (var e in b.Events)
            {
                switch (e.Type)
                {
                    case SimEventType.TowerShot:
                        _structureViews[e.Source].FaceTowards(Toy.World(e.Bx, e.By));
                        _structureViews[e.Source].Recoil();
                        _fx.Dart(Toy.World(e.Ax, e.Ay, 1.6f), Toy.World(e.Bx, e.By, 0.45f), 0.18f / sp, _onDartArrive);
                        Sfx(Sound.PeckShot, 0.09f, PeckShotVolume);
                        break;
                    case SimEventType.FanSpit:
                        _structureViews[e.Source].FaceTowards(Toy.World(e.Bx, e.By));
                        _structureViews[e.Source].Recoil();
                        _fx.Spray(Toy.World(e.Ax, e.Ay, 0.9f), Toy.World(e.Bx, e.By, 0.15f), Rules.Defense(StructureKind.FanSpitter).Splash / 1000f, 0.3f / sp);
                        Sfx(Sound.FanShot, 0.12f, FanVolume);
                        break;
                    case SimEventType.BoulderLaunch:
                        _structureViews[e.Source].FaceTowards(Toy.World(e.Bx, e.By));
                        _structureViews[e.Source].Recoil();
                        _fx.Boulder(Toy.World(e.Ax, e.Ay, 1.2f), Toy.World(e.Bx, e.By, 0.2f), Rules.Defense(StructureKind.BoulderNest).Flight / (float)Rules.TickHz / sp);
                        Sfx(Sound.BoulderShot, 0.15f, BoulderShotVolume);
                        break;
                    case SimEventType.BoulderImpact:
                        _fx.Ring(Toy.World(e.Bx, e.By), Rules.Defense(StructureKind.BoulderNest).Splash / 1000f, Toy.Dust, 0.35f / sp);
                        Sfx(Sound.BoulderImpact, 0.12f, BoulderHitVolume); _rig.Shake(0.18f);
                        break;
                    case SimEventType.DinoSpit:
                        if (e.Source < _dinoViews.Count)
                        {
                            _dinoViews[e.Source].Hop();
                            _fx.Spit(_dinoViews[e.Source].MouthPoint, StructurePoint(e.Target, 0.8f), 0.3f / sp);
                        }
                        if (e.Target < _structureViews.Count) _structureViews[e.Target].Punch();
                        Sfx(Sound.DiloCall, 1.6f, 0.45f);
                        break;
                    case SimEventType.DinoStrike:
                    case SimEventType.HedgePrick:
                        if (e.Source < _dinoViews.Count) _dinoViews[e.Source].Hop();
                        if (e.Target < _structureViews.Count) _structureViews[e.Target].Punch();
                        _fx.Spark(Toy.World(e.Bx, e.By, 0.6f), sp, b.Units[e.Source].Kind == DinoKind.Tyrannosaurus ? 0.95f : 0.6f);
                        if (e.Type == SimEventType.HedgePrick) Sfx(Sound.HedgeCrunch, 0.25f, HedgeVolume);
                        else SpeciesCall(b.Units[e.Source].Kind, 1.4f, 0.45f);
                        break;
                    case SimEventType.StructureDown:
                    {
                        var st = b.Structures[e.Source];
                        var p = Toy.World(st.CenterX, st.CenterY);
                        if (st.Def.Kind == StructureKind.RoostHeart) { _fx.Ring(p, 2.6f, Toy.HeartGlow, 0.8f); Sfx(Sound.RoostCrack, 0.1f, 0.9f); _rig.Shake(1f); }
                        else
                        {
                            _fx.Puff(p + Vector3.up * 0.5f, Toy.Dust, 1.4f, 0.55f);
                            _fx.Ring(p, 1.4f, Toy.Dust, 0.45f);
                            if (st.Def.Kind != StructureKind.SpikeHedge) { _rig.Shake(0.55f); Sfx(Sound.BoulderImpact, 0.1f, 0.8f); }
                        }
                        break;
                    }
                    case SimEventType.Rally:
                    {
                        var at = Toy.World(e.Ax, e.Ay);
                        var to = Toy.World(e.Bx, e.By);
                        _fx.Ring(at, 1.2f, Gold, 0.5f);
                        _fx.Ring(to, 2.4f, Gold, 0.8f);
                        if (e.Target >= 0 && e.Target < _structureViews.Count) _structureViews[e.Target].Punch();   // M5: Target -1 = no focus, a sprint around the tap
                        Sfx(Sound.TRexCall, 0.2f, 1f);
                        _rig.Shake(0.35f);
                        if (QaMode) Debug.Log("DW:RALLY tick=" + b.Tick + " at=" + e.Ax + "," + e.Ay + " target=" + e.Target + " kind=" + (e.Target >= 0 ? b.Structures[e.Target].Def.Kind.ToString() : "None") + " inputs=" + InputLog.Format(b.Inputs));
                        break;
                    }
                    case SimEventType.DinoDown:
                        if (e.Source < _dinoViews.Count) _fx.Puff(_dinoViews[e.Source].Position + Vector3.up * 0.3f, Toy.Dust, 0.5f, 0.4f);
                        break;
                    case SimEventType.DinoLanded:
                    {
                        var u = b.Units[e.Source];
                        if (u.SpawnTick == Rules.LandingDelayTicks) Sfx(Sound.CraftSplash, 0.12f, 1f);
                        // M4 mix: one landing call per 0.15 s across species (a full craft landing stacked 4 calls + splash past 0 dBFS)
                        if (Time.unscaledTime - _lastLandingCall >= LandingCallGap) { _lastLandingCall = Time.unscaledTime; SpeciesCall(u.Kind, 0.3f, 0.75f); }
                        break;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Rally Call (M3 goal 4)

        bool _rallyHinted;

        /// <summary>Tap/click on the isle mid-battle: rally the flock onto the structure nearest that point.</summary>
        public bool RallyAtScreen(Vector3 screen)
        {
            var p = GroundPoint(screen);
            return RallyAtWorld(p.x, p.z);
        }

        public bool RallyAtWorld(float x, float z)
        {
            if (Game.Screen != GameScreen.Raid || Session.Phase != RaidPhase.Battle || Paused) return false;
            var b = Session.Battle;
            if (b.Replaying) { Toast("Replaying a recorded raid: rallies come from the log."); return false; }
            if (!b.RallyReady)
            {
                int left = (b.RallyCooldownLeft + Rules.TickHz - 1) / Rules.TickHz;
                Toast(b.Tick < Rules.LandingDelayTicks + Rules.RallyFirstTicks ? "Rally is ready a moment after the flock lands." : "Rally recharging: " + left + " s.");
                return false;
            }
            int mx = Mathf.FloorToInt(x * 1000f), my = Mathf.FloorToInt(z * 1000f);   // M4: no clamping: a sea tap stays in the sea
            var why = b.WhyNotRally(mx, my);
            if (why != RallyRefusal.None)
            {
                // refused taps never spend the cooldown
                if (QaMode) Debug.Log("DW:RALLY-REFUSED " + why + " tick=" + b.Tick + " at=" + mx + "," + my);
                if (why == RallyRefusal.HeartGuarded) Toast("The Heart is guarded: knock out " + b.DefensesBeforeHeartRally + " more " + (b.DefensesBeforeHeartRally == 1 ? "defense" : "defenses") + ", then rally onto it.");
                else if (why == RallyRefusal.OffLand) Toast("Tap land or a defense to rally: the sea doesn't count.");
                return false;
            }
            if (!Session.Rally(mx, my)) return false;
            if (QaMode) Debug.Log("DW:RALLY-QUEUED tick=" + b.Tick + " at=" + mx + "," + my);
            return true;
        }

        /// <summary>Keyboard: E rallies onto the Roost Heart.</summary>
        public bool RallyOnHeart()
        {
            if (Game.Screen != GameScreen.Raid || Session.Battle == null) return false;
            var h = Session.Battle.Heart;
            return RallyAtWorld(h.CenterX / 1000f, h.CenterY / 1000f);
        }

        void SpeciesCall(DinoKind k, float gap, float vol)
        {
            switch (k)
            {
                case DinoKind.Velociraptor: Sfx(Sound.RaptorChirp, gap, vol * 0.95f); break;
                case DinoKind.Ankylosaurus: Sfx(Sound.AnkyloCall, gap, vol); break;
                case DinoKind.Dilophosaurus: Sfx(Sound.DiloCall, gap, vol); break;
                default: Sfx(Sound.TRexCall, gap, vol); break;
            }
        }

        /// <summary>One-shot with a per-clip minimum gap so busy fights don't stack the same sample.</summary>
        void Sfx(AudioClip clip, float minGap, float vol)
        {
            if (clip == null || _sfx == null || clip.loadState != AudioDataLoadState.Loaded) return;
            float now = Time.unscaledTime, last;
            if (_lastPlayed.TryGetValue(clip, out last) && now - last < minGap) return;
            _lastPlayed[clip] = now;
            _sfx.PlayOneShot(clip, vol * MasterVolume);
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
                var sl = Session.Isle.ShoreSlots[i];
                float ringLow = GuiPoint(Toy.TileCenter(sl.X, sl.Y) + new Vector3(0, 0, -SlotTapRadius)).y;
                Debug.Log("DW:SLOT " + i + " " + (p.x / Screen.width).ToString("0.0000", CultureInfo.InvariantCulture) + " " + (p.y / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture)
                          + " n=" + Session.Isle.ShoreNumber(i) + " grade=" + Session.Isle.Info.Landings[i] + " low=" + (ringLow / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture)
                          + " info=" + (DeployInfoRowTop(UiScale) / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture)
                          + " badge=" + (p.x / Screen.width).ToString("0.0000", CultureInfo.InvariantCulture) + "," + ((p.y - 32f * UiScale) / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture));
            }
        }

        /// <summary>M4 smoke: on-screen points of every defense and of open sea (3x3 water), for rally and sea-tap checks.</summary>
        void QaLogTargets(Battle battle)
        {
            string F(float v) { return v.ToString("0.0000", CultureInfo.InvariantCulture); }
            for (int id = 0; id < battle.Structures.Length; id++)
            {
                var st = battle.Structures[id];
                if (!st.Alive || !Rules.IsDefense(st.Def.Kind)) continue;
                var p = GuiPoint(Toy.World(st.CenterX, st.CenterY));
                if (p.x > 0 && p.x < Screen.width && p.y > 0 && p.y < Screen.height) Debug.Log("DW:DEF " + id + " " + st.Def.Kind + " " + F(p.x / Screen.width) + " " + F(p.y / Screen.height));
            }
            var isle = battle.Isle; float best = float.MaxValue; Vector2 sea = Vector2.zero;
            for (int y = 1; y < isle.Height - 1; y++)
                for (int x = 1; x < isle.Width - 1; x++)
                {
                    bool open = true;
                    for (int dy = -1; dy <= 1 && open; dy++) for (int dx = -1; dx <= 1 && open; dx++) open = isle.At(x + dx, y + dy) == TileKind.Water;
                    if (!open) continue;
                    var p = GuiPoint(Toy.TileCenter(x, y));
                    float fx = p.x / Screen.width, fy = p.y / Screen.height;
                    if (fx < 0.1f || fx > 0.9f || fy < 0.15f || fy > 0.7f) continue;
                    float d = Mathf.Abs(fx - 0.5f) + Mathf.Abs(fy - 0.42f);
                    if (d < best) { best = d; sea = new Vector2(fx, fy); }
                }
            if (best < float.MaxValue) Debug.Log("DW:SEA " + F(sea.x) + " " + F(sea.y));
            // open land with nothing to focus (M5 fallback rally), near the middle of the screen
            float bl = float.MaxValue; Vector2 land = Vector2.zero;
            for (int y = 1; y < isle.Height - 1; y++)
                for (int x = 1; x < isle.Width - 1; x++)
                {
                    if (isle.At(x, y) == TileKind.Water) continue;
                    if (battle.FocusAt(x * 1000 + 500, y * 1000 + 500) >= 0) continue;
                    var p = GuiPoint(Toy.TileCenter(x, y));
                    float fx = p.x / Screen.width, fy = p.y / Screen.height;
                    if (fx < 0.1f || fx > 0.9f || fy < 0.15f || fy > 0.7f) continue;
                    float d = Mathf.Abs(fx - 0.5f) + Mathf.Abs(fy - 0.45f);
                    if (d < bl) { bl = d; land = new Vector2(fx, fy); }
                }
            if (bl < float.MaxValue) Debug.Log("DW:LAND " + F(land.x) + " " + F(land.y));
        }

        void QaLogs()
        {
            if (!QaMode) return;
            if (Game.Screen != _lastScreen)
            {
                _lastScreen = Game.Screen;
                Debug.Log("DW:SCREEN " + Game.Screen + (Game.Screen == GameScreen.Raid ? " isle=" + Game.IsleId : "") + " toast=" + (_toastT > 0 && !string.IsNullOrEmpty(_toast) ? _toast.Replace(' ', '_') : "-"));
                if (Game.Screen != GameScreen.Raid) _lastPhase = (RaidPhase)255;
            }
            ulong econ = Game.Roost.Hash();
            if (econ != _lastEcon)
            {
                _lastEcon = econ;
                var r = Game.Roost;
                Debug.Log("DW:ECON amber=" + r.Amber + " cap=" + r.AmberCap + " shards=" + r.Shards + " hatch=" + r.HatcheryLevel + " workshop=" + r.WorkshopLevel + " pit=" + r.AmberPitLevel
                          + " nests=" + r.CountOf(BuildingKind.Nest) + " lv=" + r.DinoLevel[0] + r.DinoLevel[1] + r.DinoLevel[2] + r.DinoLevel[3] + " cap=" + r.PopulationCap
                          + " cleared=" + (r.Cleared[0] ? 1 : 0) + (r.Cleared[1] ? 1 : 0) + (r.Cleared[2] ? 1 : 0) + (r.Cleared[3] ? 1 : 0) + " hash=" + econ.ToString("x16"));
            }
            if (Game.Screen != GameScreen.Raid) return;
            var battle = Session.Battle;
            if (Session.Phase != _lastPhase)
            {
                _lastPhase = Session.Phase;
                Debug.Log("DW:PHASE " + Session.Phase);
                if (Session.Phase == RaidPhase.Result)
                    Debug.Log("DW:RESULT isle=" + Game.IsleId + " outcome=" + battle.Outcome + " ticks=" + battle.Tick + " seconds=" + battle.Seconds.ToString("0.0", CultureInfo.InvariantCulture)
                              + " hash=" + battle.StateHash().ToString("x16") + " amber=" + Game.LastReward.Amber + " shards=" + Game.LastReward.Shards + " first=" + (Game.LastReward.FirstClear ? 1 : 0)
                              + " plan=" + Session.Plan.Describe() + " inputs=" + (battle.Inputs.Count > 0 ? InputLog.Format(battle.Inputs) : "-")
                              + " reason=" + (Insight.Explain(battle).Reason ?? "-"));
                if (Session.Phase == RaidPhase.Battle)
                {
                    var hp = GuiPoint(Toy.World(battle.Heart.CenterX, battle.Heart.CenterY));
                    Debug.Log("DW:HEART " + (hp.x / Screen.width).ToString("0.0000", CultureInfo.InvariantCulture) + " " + (hp.y / Screen.height).ToString("0.0000", CultureInfo.InvariantCulture));
                    QaLogTargets(battle);
                }
                if (Session.Phase == RaidPhase.Deploy && _autoStart) { _autoStart = false; StartRaid(); }
            }
            if (battle != null && Session.Phase == RaidPhase.Battle)
            {
                int sec = battle.Tick / Rules.TickHz;
                if (sec / 10 != _lastLoggedTen)
                {
                    _lastLoggedTen = sec / 10;
                    Debug.Log("DW:TICK t=" + sec + " heart=" + battle.Heart.Hp + " dinos=" + battle.DinosAlive + " fx=" + _fx.Live + " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("0", CultureInfo.InvariantCulture));
                }
            }
        }
    }
}
