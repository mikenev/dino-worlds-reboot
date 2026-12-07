using System.Runtime.InteropServices;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    public sealed partial class GameController
    {
        // Home selection state (view-only; spends go through Roost)
        public Building Selected { get; private set; }
        public bool Moving { get; private set; }
        DinoKind _focusKind = DinoKind.Velociraptor;

        readonly TouchGestures _gestures = new TouchGestures();
        readonly TouchMouseFilter _mouseFilter = new TouchMouseFilter();
        readonly TouchGestures.Finger[] _fingers = new TouchGestures.Finger[4];
        Vector2 _hoverGui = new Vector2(-1, -1);   // last pointer position, GUI coords (top-left origin)
        bool _hoverValid, _touchMoved, _touchPinched;
        int _qaFingers, _qaTouches;

        // a click/tap that landed on UI this frame, consumed by the matching Button during the next Repaint
        bool _uiClick;
        Vector2 _uiClickPos;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int DW_TouchInit();
        [DllImport("__Internal")] static extern int DW_TouchRead([Out] float[] buf, int maxEvents);
        [DllImport("__Internal")] static extern float DW_DevicePixelRatio();
        [DllImport("__Internal")] static extern int DW_IsTouchDevice();
        static bool RealTimeTouch { get { return true; } }
#else
        static int DW_TouchInit() { return 0; }
        static int DW_TouchRead(float[] buf, int maxEvents) { return 0; }
        static float DW_DevicePixelRatio() { return 1f; }
        static int DW_IsTouchDevice() { return 0; }
        static bool RealTimeTouch { get { return false; } }
#endif
        readonly RealTimeTaps _rtTaps = new RealTimeTaps();
        readonly float[] _rtBuf = new float[5 * 64];
        // taps finished in one slow frame are handed out one per frame, so each UI tap gets its own OnGUI pass (agy M3 review)
        readonly System.Collections.Generic.Queue<Vector2> _rtPending = new System.Collections.Generic.Queue<Vector2>();
        bool _rtReady, _touchSeen;

        /// <summary>WebGL: taps come from the page's real-clock touch log; pan and pinch still come from Unity's touches.</summary>
        void ReadRealTimeTaps()
        {
            if (!RealTimeTouch) return;
            if (!_rtReady) { _rtReady = DW_TouchInit() == 1; if (!_rtReady) return; }
            _rtTaps.MaxMove = 14f * Dpr;   // canvas pixels: 14 CSS px
            int n;
            while ((n = DW_TouchRead(_rtBuf, 64)) > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    int o = i * 5;
                    if ((int)_rtBuf[o] != RealTimeTaps.Reset) _touchSeen = true;   // a reset is not a touch (agy M3 re-review)
                    if (QaMode) Debug.Log("DW:RT " + (int)_rtBuf[o] + " id=" + (int)_rtBuf[o + 1] + " ms=" + Mathf.RoundToInt(_rtBuf[o + 2]) + " at=" + Mathf.RoundToInt(_rtBuf[o + 3]) + "," + Mathf.RoundToInt(_rtBuf[o + 4]) + " down=" + _rtTaps.FingersDown);
                    RealTimeTaps.Tap tap;
                    if (!_rtTaps.Feed((int)_rtBuf[o], (int)_rtBuf[o + 1], _rtBuf[o + 2], _rtBuf[o + 3], _rtBuf[o + 4], out tap)) continue;
                    if (QaMode) Debug.Log("DW:TAP " + Mathf.RoundToInt(tap.X) + " " + Mathf.RoundToInt(Screen.height - tap.Y) + " ms=" + Mathf.RoundToInt(tap.Ms) + " clock=real");
                    _mouseFilter.OnTouch(Time.unscaledTime);
                    if (_rtPending.Count >= 8) _rtPending.Dequeue();
                    _rtPending.Enqueue(new Vector2(tap.X, tap.Y));
                }
                if (n < 64) break;
            }
            if (Portrait) { _rtPending.Clear(); return; }   // the turn-sideways overlay swallows taps
            if (_rtPending.Count > 0 && !_uiClick)
            {
                var p = _rtPending.Dequeue();
                PointerClick(new Vector2(p.x, Screen.height - p.y), new Vector3(p.x, p.y, 0), true);
            }
        }

        void HandleInput(float now)
        {
            ReadRealTimeTaps();
            if (Portrait) { _gestures.Cancel(); _touchMoved = _touchPinched = false; return; }   // no pan, pinch, clicks or keys behind the overlay
            // ---- touch first (QA M2: touch controls). Emulated mouse is off; mouse is also ignored briefly after touch.
            int n = 0;
            bool liftedUnseen = false, canceled = false; float liftX = 0f, liftY = 0f;
            for (int i = 0; i < Input.touchCount && n < _fingers.Length; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended && !_gestures.InSession && Input.touchCount == 1) { liftedUnseen = true; liftX = t.position.x; liftY = t.position.y; }
                if (t.phase == TouchPhase.Canceled) { canceled = true; continue; }   // OS took the touch: never a tap
                if (t.phase == TouchPhase.Ended) continue;
                _fingers[n++] = new TouchGestures.Finger { Id = t.fingerId, X = t.position.x, Y = t.position.y };
            }
            if (Input.touchCount > 0) { _mouseFilter.OnTouch(now); _touchSeen = true; }
            if (canceled) _gestures.Cancel();
            bool wasSession = _gestures.InSession, wasDrag = _gestures.Dragging;
            _gestures.TapMaxMove = 14f * Mathf.Max(1f, Screen.dpi > 0 ? Screen.dpi / 160f : 1f);
            var g = _gestures.Update(now, _fingers, n, liftedUnseen, liftX, liftY);
            if (QaMode && (n != _qaFingers || Input.touchCount != _qaTouches))
            {
                _qaFingers = n; _qaTouches = Input.touchCount;
                Debug.Log("DW:TOUCH t=" + now.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " down=" + n + " raw=" + Input.touchCount + (Input.touchCount > 0 ? " phase=" + Input.GetTouch(0).phase : "") + " sess=" + (wasSession ? 1 : 0) + " drag=" + (wasDrag ? 1 : 0) + " tap=" + (g.Tap ? 1 : 0) + " unseen=" + (liftedUnseen ? 1 : 0) + " dragNow=" + (_gestures.Dragging ? 1 : 0) + " pos=" + (n > 0 ? Mathf.RoundToInt(_fingers[0].X) + "," + Mathf.RoundToInt(_fingers[0].Y) : "-"));
            }
            if (g.Active)
            {
                _hoverGui = new Vector2(_fingers[0].X, Screen.height - _fingers[0].Y); _hoverValid = true;
                if (g.PanX != 0f || g.PanY != 0f) _rig.PanPixels(new Vector3(g.PanX, g.PanY, 0));   // includes one-finger pan left over from a pinch
                if (_gestures.Dragging || n >= 2) _touchMoved = true;
                if (n >= 2 && Mathf.Abs(g.Pinch - 1f) > 0.0001f) _rig.ZoomBy(g.Pinch);
                if (n >= 2) _touchPinched = true;
            }
            else if (_touchMoved)
            {
                _rig.Apply();
                if (QaMode) Debug.Log("DW:CAM gesture " + (_touchPinched ? "pinch" : "drag") + " focus=" + _rig.Focus.x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "," + _rig.Focus.z.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " dist=" + _rig.Distance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                _touchMoved = _touchPinched = false;
            }
            if (_rtReady) g.Tap = false;   // WebGL: the real-clock reader above owns taps
            if (g.Tap && QaMode) Debug.Log("DW:TAP " + Mathf.RoundToInt(g.TapX) + " " + Mathf.RoundToInt(Screen.height - g.TapY) + " clock=frame");
            if (g.Tap) PointerClick(new Vector2(g.TapX, Screen.height - g.TapY), new Vector3(g.TapX, g.TapY, 0), true);

            // ---- mouse
            if (_mouseFilter.MouseAllowed(now) && Input.touchCount == 0)
            {
                var m = Input.mousePosition;
                _hoverGui = new Vector2(m.x, Screen.height - m.y); _hoverValid = true;
                if (Input.GetMouseButtonDown(0)) PointerClick(_hoverGui, m, false);
            }

            // ---- keys
            if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.Home)) ResetCamera();
            switch (Game.Screen)
            {
                case GameScreen.Home:
                    if (Input.GetKeyDown(KeyCode.M) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) OpenMap();
                    if (Input.GetKeyDown(KeyCode.Escape)) { Selected = null; Moving = false; }
                    if (Input.GetKeyDown(KeyCode.U) && Selected != null) UpgradeSelected();
                    break;
                case GameScreen.Map:
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace)) CloseMap();
                    for (int i = 0; i < IsleLayout.IsleCount; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) BeginRaid(i);
                    break;
                case GameScreen.Raid:
                    RaidKeys(now);
                    break;
            }
        }

        void RaidKeys(float now)
        {
            switch (Session.Phase)
            {
                case RaidPhase.Deploy:
                    for (int k = 0; k < Rules.SpeciesCount; k++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k)) AddDino((DinoKind)k);
                    if (Input.GetKeyDown(KeyCode.Backspace)) { if (Session.RemoveDino()) RefreshCraft(); }
                    if (Input.GetKeyDown(KeyCode.Delete)) RemoveCraft();
                    if (Input.GetKeyDown(KeyCode.Tab) && Session.Plan.Crafts.Count > 0) Session.SelectCraft((Session.SelectedCraft + 1) % Session.Plan.Crafts.Count);
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) StartRaid();
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.H)) LeaveDeploy();
                    break;
                case RaidPhase.Battle:
                    // spectate only: pause pauses, it never opens orders
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) TogglePause();
                    if (Input.GetKeyDown(KeyCode.F)) ToggleSpectateSpeed();
                    if (Input.GetKeyDown(KeyCode.E)) RallyOnHeart();
                    break;
                case RaidPhase.Result:
                    if (Input.GetKeyDown(KeyCode.R)) HandleResultKey(ResultGate.Key.Retry);
                    if (Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.Escape)) HandleResultKey(ResultGate.Key.Home);
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) HandleResultKey(ResultGate.Key.Confirm);
                    break;
            }
        }

        float _leaveArmedUntil = -1f;
        const float SlotTapRadius = 0.9f;   // tiles: a tap this close to a shore ring picks it
        public const float LeaveConfirmWindow = 2.5f;
        public bool LeaveArmed { get { return Time.unscaledTime < _leaveArmedUntil; } }

        /// <summary>Esc / H / HOME on the deploy screen: the first press asks, a second press within 2.5 s goes home (QA M2 note 7).</summary>
        public bool LeaveDeploy()
        {
            if (Game.Screen != GameScreen.Raid || Session.Phase != RaidPhase.Deploy) return false;
            if (LeaveArmed) { _leaveArmedUntil = -1f; return ReturnHome(); }
            _leaveArmedUntil = Time.unscaledTime + LeaveConfirmWindow;
            Toast("Leave this raid? Press HOME (or Esc / H) again to go home.");
            if (QaMode) Debug.Log("DW:LEAVE armed");
            return false;
        }

        /// <summary>Result-screen keys go through the gate: Space/Enter are ignored, R/H only after a short beat (QA M1 note 5).</summary>
        public bool HandleResultKey(ResultGate.Key k)
        {
            if (Game.Screen != GameScreen.Raid || Session.Phase != RaidPhase.Result) return false;
            float now = Time.unscaledTime;
            if (_gate.AcceptRetry(k, now)) return Retry();
            if (_gate.AcceptHome(k, now)) return ReturnHome();
            return false;
        }

        public bool ResultReady { get { return _gate.Ready(Time.unscaledTime); } }

        void PointerClick(Vector2 gui, Vector3 screen, bool touch)
        {
            if (PointerOverUi(gui)) { _uiClick = true; _uiClickPos = gui; return; }
            if (Game.Screen == GameScreen.Raid)
            {
                if (Session.Phase == RaidPhase.Deploy) ClickWorld(screen);
                else if (Session.Phase == RaidPhase.Battle) RallyAtScreen(screen);
            }
            else if (Game.Screen == GameScreen.Home) ClickHome(screen);
        }

        bool PointerOverUi(Vector2 gui)
        {
            for (int i = 0; i < _uiRectCount; i++) if (_uiRectsLast[i].Contains(gui)) return true;
            return false;
        }

        Vector3 GroundPoint(Vector3 screen)
        {
            var ray = _cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return new Vector3(-999, 0, -999);
            float t = -ray.origin.y / ray.direction.y;
            return ray.origin + ray.direction * t;
        }

        // ------------------------------------------------------------------ raid deployment

        public bool ClickWorld(Vector3 screen)
        {
            if (Game.Screen != GameScreen.Raid || Session.Phase != RaidPhase.Deploy) return false;
            var p = GroundPoint(screen);
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.z);
            // M5: the number badge floats above its ring, so a click on the badge itself places the craft too
            // ...but badges overlap the ring above them, so whichever centre (ring or badge) is nearer the click wins
            var gui = new Vector2(screen.x, Screen.height - screen.y);
            int slot = NearestSlot(p, SlotTapWorldRadius());
            float ringD = slot >= 0 ? (SlotScreenPoint(slot) - gui).sqrMagnitude : float.MaxValue;
            int bSlot = BadgeAt(gui, out float badgeD);
            if (bSlot >= 0 && badgeD < ringD) slot = bSlot;
            if (slot < 0)
            {
                if (Session.Isle.InBounds(x, y) && Session.Isle.At(x, y) != TileKind.Water) Toast("Landing craft can only beach on the glowing shore rings.");
                return false;
            }
            return ClickSlot(slot);
        }

        public bool ClickSlot(int slot)
        {
            int before = Session.Plan.Crafts.Count;
            if (!Session.ClickShoreSlot(slot)) { Toast("All " + Rules.MaxCraft + " landing craft are placed. Remove one to move it."); return false; }
            if (Session.Plan.Crafts.Count > before)
            {
                RebuildBattleViews();
                Sfx(Sound.CraftSplash, 0.12f, 0.9f);
                var t = Insight.AtSlot(Session.Isle, slot);
                Toast("Shore " + Session.Isle.ShoreNumber(slot) + ": " + (t.Rating == Insight.Landing.Good ? "GOOD" : t.Rating == Insight.Landing.Fair ? "FAIR" : "RISKY") + " landing" + (t.Total > 0 ? ", near " + Insight.DescribeCover(t.Peck, t.Fan, t.Boulder) : "") + ". Add dinos (keys 1-4).");
            }
            return true;
        }

        /// <summary>The open shore slot whose number badge contains a GUI-space point (top-left origin), else -1.</summary>
        int BadgeAt(Vector2 gui, out float bestD)
        {
            float s = UiScale; int best = -1; bestD = float.MaxValue;
            for (int i = 0; i < Session.Isle.ShoreSlots.Length; i++)
            {
                if (Session.Plan.CraftAt(i) >= 0) continue;
                var p = SlotScreenPoint(i);
                var r = new Rect(p.x - 13 * s, p.y - 44 * s, 26 * s, 24 * s);
                r.xMin -= 4 * s; r.xMax += 4 * s; r.yMin -= 4 * s; r.yMax += 4 * s;
                if (!r.Contains(gui)) continue;
                float d = (r.center - gui).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>0.9 tile, or about 14 UI px when the view is zoomed far out (phones), capped so neighbouring rings never overlap.</summary>
        float SlotTapWorldRadius()
        {
            float worldPerPx = 2f * _rig.Distance * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            return Mathf.Clamp(14f * UiScale * worldPerPx, SlotTapRadius, 1.4f);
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

        public bool AddDino(DinoKind k)
        {
            _focusKind = k;
            var r = Session.CheckAdd(k);
            switch (r)
            {
                case Deployment.AddResult.NoCraft: Toast("Tap a shore ring to place a landing craft first."); return false;
                case Deployment.AddResult.Locked: Toast(Rules.Name(k) + " hatches at Hatchery level " + Roost.HatcheryLevelFor(k) + ". Upgrade it at home."); return false;
                case Deployment.AddResult.CraftFull: Toast("This craft is full (" + Rules.CraftSpace + " space). Place another craft."); return false;
                case Deployment.AddResult.FlockFull: Toast("Flock space is full (" + Session.Roster.PopulationCap + "). A bigger Hatchery or another Nest holds more."); return false;
                case Deployment.AddResult.KindLimit: Toast("At most " + Rules.MaxPerRaid(k) + " " + Rules.Name(k) + " per raid."); return false;
            }
            if (!Session.AddDino(k)) return false;
            SpeciesCall(k, 0.15f, 0.5f);
            RefreshCraft();
            return true;
        }

        public void RemoveKind(DinoKind k)
        {
            _focusKind = k;
            if (Session.RemoveDino(k)) { RefreshCraft(); return; }
            for (int i = Session.Plan.Crafts.Count - 1; i >= 0; i--)
                if (Session.Plan.Crafts[i].Load.Contains(k)) { Session.SelectCraft(i); Session.RemoveDino(k); RefreshCraft(); return; }
        }

        void RemoveCraft() { if (Session.RemoveSelectedCraft()) RebuildBattleViews(); }

        void RefreshCraft()
        {
            for (int i = 0; i < _craftViews.Count && i < Session.Plan.Crafts.Count; i++) _craftViews[i].SetLoad(Session.Plan.Crafts[i]);
        }

        // ------------------------------------------------------------------ home roost

        int _ghostX = -99, _ghostY = -99;

        void FootprintAt(Vector3 screen, int w, int h, out int x0, out int y0)
        {
            var p = GroundPoint(screen);
            x0 = Mathf.FloorToInt(p.x - (w - 1) * 0.5f);
            y0 = Mathf.FloorToInt(p.z - (h - 1) * 0.5f);
        }

        void UpdateHomeGhost()
        {
            if (!Moving || Selected == null || !_hoverValid || PointerOverUi(_hoverGui)) { _home.SetGhost(false, 0, 0, 0, 0, false); return; }
            var screen = new Vector3(_hoverGui.x, Screen.height - _hoverGui.y, 0);
            int x, y;
            FootprintAt(screen, Selected.W, Selected.H, out x, out y);
            _ghostX = x; _ghostY = y;
            _home.SetGhost(true, x, y, Selected.W, Selected.H, Game.Roost.Fits(x, y, Selected.W, Selected.H, Selected.Id));
        }

        public bool ClickHome(Vector3 screen)
        {
            if (Game.Screen != GameScreen.Home) return false;
            if (Moving && Selected != null)
            {
                int x, y;
                FootprintAt(screen, Selected.W, Selected.H, out x, out y);
                var r = Game.Roost.TryMove(Selected.Id, x, y);
                if (r == SpendResult.Ok) { Moving = false; Sfx(Sound.CraftSplash, 0.1f, 0.4f); Toast(Roost.NameOf(Selected.Kind) + " moved."); return true; }
                Toast(r == SpendResult.NoRoom ? "That spot is off the build grid." : "Something is already there.");
                return false;
            }
            var p = GroundPoint(screen);
            var b = Game.Roost.At(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
            Selected = b;
            return b != null;
        }

        public void SelectBuilding(Building b) { Selected = b; Moving = false; }

        public SpendResult BuildNew(BuildingKind k)
        {
            int x, y;
            if (!Game.Roost.FirstFree(k, out x, out y)) { Toast("No free room on the grid. Move something first."); return SpendResult.NoRoom; }
            var r = Game.Roost.TryBuild(k, x, y);
            if (r == SpendResult.Ok)
            {
                Selected = Game.Roost.Buildings[Game.Roost.Buildings.Count - 1];
                Moving = true;
                Sfx(Sound.AmberPickup, 0.1f, 0.55f);
                Toast(Roost.NameOf(k) + " built! Tap a spot to place it, or keep it where it is.");
            }
            else Toast(SpendText(r, k));
            return r;
        }

        public SpendResult UpgradeSelected()
        {
            if (Selected == null) return SpendResult.Unknown;
            int before = Game.Roost.HatcheryLevel;
            var r = Game.Roost.TryUpgrade(Selected.Id);
            if (r == SpendResult.Ok)
            {
                Sfx(Sound.AmberPickup, 0.1f, 0.6f);
                string extra = "";
                if (Selected.Kind == BuildingKind.Hatchery && Game.Roost.HatcheryLevel != before)
                    extra = Game.Roost.HatcheryLevel == 2 ? " Dilophosaurus hatched!" : Game.Roost.HatcheryLevel == 3 ? " Tyrannosaurus hatched!" : "";
                Toast(Roost.NameOf(Selected.Kind) + " is now level " + Selected.Level + "." + extra);
                if (Selected.Kind == BuildingKind.Hatchery) SpeciesCall(Game.Roost.HatcheryLevel == 3 ? DinoKind.Tyrannosaurus : DinoKind.Dilophosaurus, 0.1f, 0.7f);
            }
            else Toast(SpendText(r, Selected.Kind));
            return r;
        }

        public SpendResult UpgradeDino(DinoKind k)
        {
            var r = Game.Roost.TryUpgradeDino(k);
            if (r == SpendResult.Ok) { Sfx(Sound.ShardPickup, 0.1f, 0.65f); SpeciesCall(k, 0.1f, 0.6f); Toast(Rules.Name(k) + " trained to level " + Game.Roost.DinoLevel[(int)k] + "."); }
            else if (r == SpendResult.NeedsWorkshop) Toast(Game.Roost.WorkshopLevel == 0 ? "Build a Workshop to train dinos." : "Level 3 training needs Workshop level 2.");
            else if (r == SpendResult.Locked) Toast(Rules.Name(k) + " hatches at Hatchery level " + Roost.HatcheryLevelFor(k) + ".");
            else Toast(SpendText(r, BuildingKind.Workshop));
            return r;
        }

        public void ToggleMove() { if (Selected != null) Moving = !Moving; }

        static string SpendText(SpendResult r, BuildingKind k)
        {
            switch (r)
            {
                case SpendResult.NotEnoughAmber: return "Not enough Amber. Raid an isle for more.";
                case SpendResult.NotEnoughShards: return "Not enough Bone Shards. Raids pay Shards, even lost ones.";
                case SpendResult.MaxLevel: return Roost.NameOf(k) + " is at its top level.";
                case SpendResult.Limit: return k == BuildingKind.Nest ? "All " + Roost.MaxNests + " nests are built." : "You already have a " + Roost.NameOf(k) + ".";
                case SpendResult.NoRoom: return "No free room on the grid.";
                case SpendResult.Blocked: return "Something is already there.";
                default: return "Can't do that.";
            }
        }
    }
}
