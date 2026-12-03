using System.Collections.Generic;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>Per-isle look, after Art Dev's DW_M2_Isles_Overview.png. Terrain is built in code; props are Art Dev's meshes.</summary>
    public sealed class IsleTheme
    {
        public Color Grass, GrassAlt, Sand, Shallows, Deep, Foam;
        public GameObject[] Props = new GameObject[3];   // Scenery kinds 0, 1, 2
        public float[] PropScale = { 1f, 1f, 1f };
        public GameObject SandProp;                      // replaces kind 1 when it lands on sand (driftwood on the cove)
        public GameObject Rock; public float RockScale = 0.45f;
        public GameObject Offshore; public float OffshoreScale = 0.34f; public int OffshoreCount;
        public GameObject Shallow; public float ShallowScale = 0.55f; public int ShallowCount;

        public static IsleTheme For(int isleId, ArtKit a)
        {
            var t = new IsleTheme { Grass = Toy.Grass, GrassAlt = Toy.GrassAlt, Sand = Toy.Sand, Shallows = Toy.Water, Deep = Toy.DeepWater, Foam = Toy.Foam };
            switch (isleId)
            {
                case 1: // Shore 2 - Coral Shallows: pink-sand lagoon, coral in the shallows, sea stacks offshore
                    t.Sand = new Color(0.95f, 0.82f, 0.76f);
                    t.Grass = new Color(0.52f, 0.82f, 0.32f); t.GrassAlt = new Color(0.49f, 0.79f, 0.30f);
                    t.Shallows = new Color(0.50f, 0.84f, 0.82f);
                    t.Props[0] = a.ShorePalm; t.Props[1] = a.ShoreBush; t.Props[2] = a.ShoreBush; t.PropScale[2] = 0.8f;
                    t.SandProp = a.CoralClump;
                    t.Rock = a.ShoreRock;
                    t.Offshore = a.CoralSeaStack; t.OffshoreCount = 5;
                    t.Shallow = a.CoralClump; t.ShallowCount = 10;
                    break;
                case 2: // Ridge 1 - Pinecrest Ridge: pines, ferns, cliff rock
                    t.Grass = new Color(0.42f, 0.74f, 0.28f); t.GrassAlt = new Color(0.39f, 0.70f, 0.26f);
                    t.Props[0] = a.RidgePine; t.Props[1] = a.RidgeFern; t.Props[2] = a.RidgeFern; t.PropScale[1] = 1.2f;
                    t.Rock = a.RidgeCliff; t.RockScale = 0.3f;
                    t.Offshore = a.ShoreRock; t.OffshoreCount = 3; t.OffshoreScale = 0.5f;
                    break;
                case 3: // Caldera 1 - Ember Caldera: terracotta ground, ash shore, basalt rim, steam vents and amber
                    t.Grass = new Color(0.87f, 0.58f, 0.38f); t.GrassAlt = new Color(0.84f, 0.55f, 0.36f);
                    t.Sand = new Color(0.58f, 0.55f, 0.60f);
                    t.Shallows = new Color(0.42f, 0.72f, 0.76f);
                    t.Props[0] = a.CalderaSteamVent; t.Props[1] = a.CalderaAmber; t.Props[2] = a.CalderaBasalt; t.PropScale[2] = 0.7f;
                    t.Rock = a.CalderaBasalt; t.RockScale = 0.4f;
                    t.Offshore = a.CalderaBasalt; t.OffshoreCount = 4; t.OffshoreScale = 0.45f;
                    break;
                default: // Shore 1 - Driftwood Cove: palms, beach rocks, bushes, driftwood on the sand
                    t.Props[0] = a.ShorePalm; t.Props[1] = a.ShoreRock; t.Props[2] = a.ShoreBush;
                    t.PropScale[1] = 0.8f;
                    t.SandProp = a.ShoreDriftwood;
                    t.Rock = a.ShoreRock;
                    t.Offshore = a.ShoreRock; t.OffshoreCount = 3; t.OffshoreScale = 0.5f;
                    break;
            }
            return t;
        }
    }

    /// <summary>Static isle visuals: terrain, shore slots, scenery, defense range discs.</summary>
    public sealed class IsleView
    {
        public readonly Transform Root;
        readonly IsleLayout _isle;
        readonly IsleTheme _theme;
        readonly List<GameObject> _slotOpen = new List<GameObject>();
        readonly List<GameObject> _slotPlaced = new List<GameObject>();
        readonly List<MeshRenderer> _slotPlacedRenderers = new List<MeshRenderer>();
        readonly List<GameObject> _rangeRings = new List<GameObject>();
        readonly int[] _slotState;
        Transform _scenery;
        bool? _lastDeploying;

        public IsleView(IsleLayout isle, Transform parent, ArtKit art)
        {
            _isle = isle;
            _theme = IsleTheme.For(isle.Info.Id, art);
            Root = new GameObject("Isle_" + isle.Name).transform;
            Root.SetParent(parent, false);
            _slotState = new int[isle.ShoreSlots.Length];
            for (int i = 0; i < _slotState.Length; i++) _slotState[i] = -99;

            var water = new BoxBatch(); var deep = new BoxBatch(); var foam = new BoxBatch();
            var sand = new BoxBatch(); var grass = new BoxBatch(); var grassAlt = new BoxBatch();
            deep.Add(new Vector3(isle.Width * 0.5f, -0.45f, isle.Height * 0.5f), new Vector3(isle.Width + 90, 0.2f, isle.Height + 90));
            for (int y = 0; y < isle.Height; y++)
                for (int x = 0; x < isle.Width; x++)
                {
                    var c = new Vector3(x + 0.5f, 0, y + 0.5f);
                    var t = isle.At(x, y);
                    if (t == TileKind.Water)
                    {
                        if (NearLand(x, y, 3)) water.Add(c + new Vector3(0, -0.3f, 0), new Vector3(1, 0.1f, 1));
                        if (NearLand(x, y, 1)) foam.Add(c + new Vector3(0, -0.24f, 0), new Vector3(1, 0.04f, 1));
                        continue;
                    }
                    switch (t)
                    {
                        case TileKind.Sand: sand.Add(c + new Vector3(0, -0.1f, 0), new Vector3(1, 0.2f, 1)); break;
                        case TileKind.Rock:
                            grass.Add(c + new Vector3(0, -0.15f, 0), new Vector3(1, 0.3f, 1));
                            int yaw = ((x * 37 + y * 53) % 4) * 90 + (x * 13 + y * 7) % 30;
                            if (_theme.Rock != null) Toy.Model(_theme.Rock, Root, _theme.RockScale, c + new Vector3(0, 0.08f, 0), yaw);
                            else Toy.Part(PrimitiveType.Sphere, Root, Toy.Rock, c + new Vector3(0, 0.22f, 0), new Vector3(0.95f, 0.6f, 0.9f), new Vector3(0, yaw, 0));
                            break;
                        default:
                            ((x + y) % 2 == 0 ? grass : grassAlt).Add(c + new Vector3(0, -0.15f, 0), new Vector3(1, 0.3f, 1));
                            break;
                    }
                }
            deep.Build("DeepSea", Root, _theme.Deep);
            water.Build("Shallows", Root, _theme.Shallows);
            foam.Build("Foam", Root, _theme.Foam);
            sand.Build("Sand", Root, _theme.Sand);
            grass.Build("Grass", Root, _theme.Grass);
            grassAlt.Build("GrassAlt", Root, _theme.GrassAlt);

            for (int i = 0; i < isle.ShoreSlots.Length; i++)
            {
                var s = isle.ShoreSlots[i];
                var open = new GameObject("ShoreSlotOpen" + i).transform;
                open.SetParent(Root, false);
                open.localPosition = Toy.TileCenter(s.X, s.Y, 0.03f);
                var dash = new BoxBatch();
                DashedRing(dash, 0.42f, 12, 0.18f, 0.06f);
                dash.Add(new Vector3(0, 0.02f, 0), new Vector3(0.3f, 0.03f, 0.08f));
                dash.Add(new Vector3(0, 0.02f, 0), new Vector3(0.08f, 0.03f, 0.3f));
                var grade = Toy.LandingColor(Insight.AllSlots(isle)[i].Rating);
                dash.Build("Ring", open, grade);
                Toy.Part(PrimitiveType.Cylinder, open, Color.Lerp(grade, Color.black, 0.18f), new Vector3(0, -0.005f, 0), new Vector3(0.5f, 0.01f, 0.5f));
                _slotOpen.Add(open.gameObject);
                var placed = Toy.Part(PrimitiveType.Cylinder, Root, Toy.SlotPlaced, Toy.TileCenter(s.X, s.Y, 0.04f), new Vector3(0.9f, 0.04f, 0.9f));
                Toy.Part(PrimitiveType.Cylinder, placed.transform, Toy.BarBack, new Vector3(0, -0.4f, 0), new Vector3(1.1f, 0.5f, 1.1f));
                placed.name = "ShoreSlotPlaced" + i;
                _slotPlaced.Add(placed);
                _slotPlacedRenderers.Add(placed.GetComponent<MeshRenderer>());
            }

            // range discs for every defense, colour-coded by kind (Boulder Nests also show their blind spot)
            foreach (var st in isle.Structures)
            {
                if (!Rules.IsDefense(st.Kind)) continue;
                var d = Rules.Defense(st.Kind);
                var ring = new GameObject("RangeRing" + st.Id).transform;
                ring.SetParent(Root, false);
                ring.localPosition = new Vector3(st.X + st.Size * 0.5f, 0.08f, st.Y + st.Size * 0.5f);
                var dash = new BoxBatch();
                float r = d.Range / 1000f;
                DashedRing(dash, r, Mathf.RoundToInt(r * 8f), 0.5f, 0.11f);
                Color col = st.Kind == StructureKind.FanSpitter ? Toy.RangeFan : st.Kind == StructureKind.BoulderNest ? Toy.RangeBoulder : Toy.Range;
                dash.Build("Dashes", ring, col);
                if (d.MinRange > 0)
                {
                    var inner = new BoxBatch();
                    DashedRing(inner, d.MinRange / 1000f, 12, 0.3f, 0.08f);
                    inner.Build("MinRange", ring, Toy.RangeMin);
                }
                _rangeRings.Add(ring.gameObject);
            }
        }

        bool NearLand(int x, int y, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                    if (_isle.InBounds(x + dx, y + dy) && _isle.At(x + dx, y + dy) != TileKind.Water) return true;
            return false;
        }

        public static void DashedRing(BoxBatch batch, float radius, int dashes, float dashLen, float width)
        {
            for (int k = 0; k < dashes; k++)
            {
                float a = k * Mathf.PI * 2 / dashes;
                var p = new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                batch.Add(p, new Vector3(width, 0.03f, dashLen), Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0));
            }
        }

        /// <summary>Cosmetic set dressing only: the seed changes looks, never the layout or the battle.</summary>
        public void BuildScenery(uint seed)
        {
            if (_scenery != null) Object.Destroy(_scenery.gameObject);
            _scenery = new GameObject("Scenery").transform;
            _scenery.SetParent(Root, false);
            foreach (var p in Scenery.Generate(_isle, seed))
            {
                var pos = new Vector3(p.X + 0.5f + p.OffX / 1000f, 0.1f, p.Y + 0.5f + p.OffY / 1000f);
                float s = p.Scale / 100f;
                float yaw = (p.OffX * 7 + p.OffY * 3) % 360;
                int kind = Mathf.Clamp(p.Kind, 0, 2);
                var model = _theme.Props[kind];
                float k = _theme.PropScale[kind];
                if (_theme.SandProp != null && kind == 1 && _isle.At(p.X, p.Y) == TileKind.Sand) { model = _theme.SandProp; k = 1f; }
                if (model != null) { Toy.Model(model, _scenery, ArtKit.IsleKitScale * s * k, pos, yaw); continue; }
                Fallback(kind, pos, s, yaw);
            }
            // offshore stacks and shallow-water coral, picked from the seed (visual only, never on a slot's approach)
            var rng = new System.Random((int)(seed ^ 0x5bd1e995u) & 0x7fffffff);
            Scatter(rng, _theme.Offshore, _theme.OffshoreScale, _theme.OffshoreCount, 2, 4, -0.3f);
            Scatter(rng, _theme.Shallow, _theme.ShallowScale, _theme.ShallowCount, 1, 2, -0.35f);
        }

        void Scatter(System.Random rng, GameObject model, float scale, int count, int minDist, int maxDist, float y)
        {
            if (model == null || count <= 0) return;
            int placed = 0;
            for (int guard = 0; guard < 400 && placed < count; guard++)
            {
                int x = rng.Next(_isle.Width), z = rng.Next(_isle.Height);
                if (_isle.At(x, z) != TileKind.Water) continue;
                if (NearLand(x, z, minDist - 1) || !NearLand(x, z, maxDist)) continue;
                bool nearSlot = false;
                foreach (var s in _isle.ShoreSlots) if (Mathf.Abs(s.X - x) <= 2 && Mathf.Abs(s.Y - z) <= 2) nearSlot = true;
                if (nearSlot) continue;
                Toy.Model(model, _scenery, scale * (0.8f + 0.4f * (float)rng.NextDouble()), new Vector3(x + 0.5f, y, z + 0.5f), rng.Next(360));
                placed++;
            }
        }

        void Fallback(int kind, Vector3 pos, float s, float yaw)
        {
            var prop = new GameObject("Prop").transform;
            prop.SetParent(_scenery, false);
            prop.localPosition = pos;
            prop.localScale = Vector3.one * s;
            prop.localEulerAngles = new Vector3(0, yaw, 0);
            if (kind == 0)
            {
                Toy.Part(PrimitiveType.Cylinder, prop, Toy.Trunk, new Vector3(0.1f, 0.8f, 0), new Vector3(0.14f, 0.8f, 0.14f), new Vector3(0, 0, -8));
                Toy.Part(PrimitiveType.Sphere, prop, Toy.Leaf, new Vector3(0.22f, 1.6f, 0), new Vector3(0.9f, 0.2f, 0.9f));
            }
            else if (kind == 1) Toy.Part(PrimitiveType.Sphere, prop, Toy.Rock, new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.2f, 0.3f));
            else Toy.Part(PrimitiveType.Sphere, prop, Toy.Bush, new Vector3(0, 0.12f, 0), new Vector3(0.5f, 0.34f, 0.45f));
        }

        public void SetDeployMode(bool deploying, Deployment plan, int selectedCraft)
        {
            for (int i = 0; i < _slotOpen.Count; i++)
            {
                int craft = plan.CraftAt(i);
                int state = !deploying ? -2 : craft < 0 ? -1 : craft == selectedCraft ? 1 : 0;
                if (state == _slotState[i]) continue;   // no per-frame churn
                _slotState[i] = state;
                _slotOpen[i].SetActive(state == -1);
                _slotPlaced[i].SetActive(state >= 0);
                if (state >= 0) _slotPlacedRenderers[i].sharedMaterial = Toy.Mat(state == 1 ? Toy.SlotSelected : Toy.SlotPlaced);
            }
            if (_lastDeploying != deploying)
            {
                _lastDeploying = deploying;
                foreach (var r in _rangeRings) r.SetActive(deploying);
            }
        }
    }

    /// <summary>Visual for one enemy structure. Uses Art Dev's M2 defense meshes; primitives only if one is missing.</summary>
    public sealed class StructureView
    {
        public readonly GameObject Go;
        public readonly StructureKind Kind;
        readonly Transform _body, _bar, _barFill;
        float _punch, _recoil;
        bool _down;

        public StructureView(StructureState st, Transform parent, ArtKit art, IsleLayout isle)
        {
            Kind = st.Def.Kind;
            var d = st.Def;
            Go = new GameObject(Kind + "_" + d.Id);
            Go.transform.SetParent(parent, false);
            Go.transform.localPosition = new Vector3(d.X + d.Size * 0.5f, 0, d.Y + d.Size * 0.5f);
            _body = new GameObject("Body").transform;
            _body.SetParent(Go.transform, false);
            // meshes face +Z (north); turrets start turned to the south beaches, toward the camera
            if (Kind != StructureKind.RoostHeart && Kind != StructureKind.SpikeHedge) _body.localEulerAngles = new Vector3(0, 180f, 0);
            GameObject model = null;
            switch (Kind)
            {
                case StructureKind.RoostHeart: model = art.Heart; break;
                case StructureKind.PeckTower: model = art.Peck; break;
                case StructureKind.FanSpitter: model = art.Fan; break;
                case StructureKind.BoulderNest: model = art.Boulder; break;
                default: model = art.Hedge; break;
            }
            if (Kind == StructureKind.SpikeHedge)
            {
                // modular tile, 1.45 m per segment along local X: two segments per tile, turned to follow the hedge run
                bool alongX = IsHedge(isle, d.X - 1, d.Y) || IsHedge(isle, d.X + 1, d.Y);
                bool alongY = IsHedge(isle, d.X, d.Y - 1) || IsHedge(isle, d.X, d.Y + 1);
                float yaw = alongY && !alongX ? 90f : 0f;
                if (model != null)
                {
                    var holder = new GameObject("Segments").transform;
                    holder.SetParent(_body, false);
                    holder.localEulerAngles = new Vector3(0, yaw, 0);
                    Toy.Model(model, holder, ArtKit.IsleKitScale, new Vector3(-0.25f, 0, 0));
                    Toy.Model(model, holder, ArtKit.IsleKitScale, new Vector3(0.25f, 0, 0));
                    if (alongX && alongY) Toy.Model(model, _body, ArtKit.IsleKitScale, Vector3.zero, 90f); // corner post
                }
                else FallbackHedge();
            }
            else if (model != null)
            {
                Toy.Model(model, _body, ArtKit.IsleKitScale, Vector3.zero);
            }
            else FallbackStructure();

            if (Kind != StructureKind.SpikeHedge)
            {
                float h = Kind == StructureKind.RoostHeart ? 2.5f : Kind == StructureKind.PeckTower ? 2.4f : 1.8f;
                float w = Kind == StructureKind.RoostHeart ? 1.8f : 0.9f;
                _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, h, 0), new Vector3(w, 0.12f, 0.14f), new Vector3(-38, 0, 0)).transform;
                _barFill = Toy.Part(PrimitiveType.Cube, _bar, Toy.BarEnemy, new Vector3(0, 0, -0.6f), new Vector3(1f, 1.2f, 0.2f)).transform;
                _bar.gameObject.SetActive(false);
            }
        }

        static bool IsHedge(IsleLayout isle, int x, int y)
        {
            foreach (var s in isle.Structures) if (s.Kind == StructureKind.SpikeHedge && s.X == x && s.Y == y) return true;
            return false;
        }

        void FallbackStructure()
        {
            switch (Kind)
            {
                case StructureKind.RoostHeart:
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Nest, new Vector3(0, 0.3f, 0), new Vector3(1.7f, 0.3f, 1.7f));
                    Toy.Part(PrimitiveType.Sphere, _body, Toy.HeartEgg, new Vector3(0, 0.95f, 0), new Vector3(0.9f, 1.1f, 0.9f));
                    break;
                case StructureKind.PeckTower:
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.TowerStalk, new Vector3(0, 0.6f, 0), new Vector3(0.38f, 0.6f, 0.38f));
                    Toy.Part(PrimitiveType.Sphere, _body, Toy.TowerHead, new Vector3(0, 1.35f, 0), new Vector3(0.62f, 0.62f, 0.62f));
                    Toy.Part(PrimitiveType.Cube, _body, Toy.Beak, new Vector3(0, 1.3f, 0.38f), new Vector3(0.16f, 0.16f, 0.36f));
                    break;
                case StructureKind.FanSpitter:
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Stone, new Vector3(0, 0.2f, 0), new Vector3(0.9f, 0.2f, 0.9f));
                    Toy.Part(PrimitiveType.Sphere, _body, Toy.FanHead, new Vector3(0, 0.6f, 0), new Vector3(0.7f, 0.45f, 0.6f));
                    Toy.Part(PrimitiveType.Cube, _body, Toy.Coral, new Vector3(0, 0.75f, -0.2f), new Vector3(0.95f, 0.6f, 0.06f));
                    break;
                default:
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Stone, new Vector3(0, 0.2f, 0), new Vector3(0.9f, 0.2f, 0.9f));
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Nest, new Vector3(0, 0.45f, 0), new Vector3(0.75f, 0.2f, 0.75f));
                    Toy.Part(PrimitiveType.Sphere, _body, Toy.BoulderGrey, new Vector3(0, 0.7f, 0), Vector3.one * 0.4f);
                    break;
            }
        }

        void FallbackHedge()
        {
            Toy.Part(PrimitiveType.Sphere, _body, Toy.Hedge, new Vector3(0, 0.38f, 0), new Vector3(0.95f, 0.75f, 0.95f));
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI * 2 / 6;
                Toy.Part(PrimitiveType.Cube, _body, Toy.Spike, new Vector3(Mathf.Cos(a) * 0.4f, 0.55f, Mathf.Sin(a) * 0.4f), new Vector3(0.07f, 0.28f, 0.07f));
            }
        }

        public float LabelHeight { get { return Kind == StructureKind.RoostHeart ? 2.9f : 2.4f; } }

        public void Punch() { _punch = 1f; }
        public void Recoil() { _recoil = 1f; }

        public void FaceTowards(Vector3 world)
        {
            if (Kind == StructureKind.RoostHeart || Kind == StructureKind.SpikeHedge) return;
            var d = world - Go.transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.001f) _body.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        public void Sync(StructureState st, float dt)
        {
            if (!st.Alive)
            {
                if (!_down)
                {
                    _down = true;
                    _body.gameObject.SetActive(false);
                    if (_bar != null) _bar.gameObject.SetActive(false);
                    var rubble = new GameObject("Rubble").transform;
                    rubble.SetParent(Go.transform, false);
                    float s = st.Def.Size;
                    Toy.Part(PrimitiveType.Sphere, rubble, Toy.Rubble, new Vector3(0, 0.05f, 0), new Vector3(0.8f * s, 0.2f, 0.7f * s));
                    Toy.Part(PrimitiveType.Cube, rubble, Toy.Rubble, new Vector3(0.2f * s, 0.12f, -0.1f), new Vector3(0.25f, 0.2f, 0.25f), new Vector3(10, 30, 15));
                    if (Kind == StructureKind.RoostHeart)
                        Toy.Part(PrimitiveType.Sphere, rubble, Toy.HeartEgg, new Vector3(-0.3f, 0.15f, 0.2f), new Vector3(0.5f, 0.25f, 0.4f), new Vector3(0, 0, 30));
                }
                return;
            }
            _punch = Mathf.Max(0, _punch - dt * 7f);
            _recoil = Mathf.Max(0, _recoil - dt * 4f);
            float k = 1f + 0.2f * _punch * _punch;   // M3: punchier hits
            _body.localScale = new Vector3(k, (1f / k) * (1f - 0.08f * _recoil), k);
            if (_barFill != null)
            {
                float f = st.Hp / (float)st.MaxHp;
                _barFill.localScale = new Vector3(f, 1.2f, 0.2f);
                _barFill.localPosition = new Vector3(-(1f - f) * 0.5f, 0, -0.6f);
                bool show = f < 0.999f;
                if (_bar.gameObject.activeSelf != show) _bar.gameObject.SetActive(show);
            }
        }
    }

    /// <summary>
    /// Visual for one dinosaur, interpolated between fixed sim ticks. Art Dev's static meshes at one shared scale, a
    /// role-coloured disc underneath and a small fixed formation offset so a craft's dinos don't stack on one tile (QA M1).
    /// </summary>
    public sealed class DinoView
    {
        public readonly GameObject Go;
        public readonly DinoKind Kind;
        readonly Transform _body, _bar, _barFill, _disc;
        readonly MeshRenderer _barFillRenderer;
        readonly Vector3 _offset;
        Vector3 _prev, _cur;
        float _yaw, _hop, _deathT;
        bool _dead, _barShown;
        Color _barColor;

        public static float BarHeight(DinoKind k)
        {
            switch (k) { case DinoKind.Velociraptor: return 1.15f; case DinoKind.Ankylosaurus: return 1.0f; case DinoKind.Dilophosaurus: return 1.45f; default: return 1.95f; }
        }

        public static float DiscSize(DinoKind k) { return k == DinoKind.Tyrannosaurus ? 1.1f : k == DinoKind.Ankylosaurus ? 0.9f : 0.7f; }

        /// <summary>Spread a craft's load on a small sunflower pattern (visual only; the sim position is the centre).</summary>
        public static Vector3 FormationOffset(int indexInCraft, DinoKind k)
        {
            if (indexInCraft == 0) return Vector3.zero;
            float a = indexInCraft * 2.39996f;
            float r = 0.22f + 0.08f * Mathf.Sqrt(indexInCraft);
            if (k == DinoKind.Tyrannosaurus) r *= 0.5f;
            return new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
        }

        public DinoView(Unit u, int indexInCraft, Transform parent, ArtKit art)
        {
            Kind = u.Kind;
            Go = new GameObject(u.Kind + "_" + u.Id);
            Go.transform.SetParent(parent, false);
            _body = new GameObject("Body").transform;
            _body.SetParent(Go.transform, false);
            _offset = FormationOffset(indexInCraft, u.Kind);
            GameObject model = u.Kind == DinoKind.Velociraptor ? art.Raptor : u.Kind == DinoKind.Ankylosaurus ? art.Ankylo : u.Kind == DinoKind.Dilophosaurus ? art.Dilo : art.TRex;
            if (model != null) Toy.Model(model, _body, ArtKit.DinoScale, Vector3.zero);
            else BuildFallback(u.Kind);
            float disc = DiscSize(u.Kind);
            _disc = Toy.Part(PrimitiveType.Cylinder, Go.transform, Toy.SpeciesColor(u.Kind), new Vector3(0, 0.02f, 0), new Vector3(disc, 0.012f, disc)).transform;
            float barY = BarHeight(u.Kind), barW = u.Kind == DinoKind.Tyrannosaurus ? 0.95f : 0.65f;
            _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, barY, 0), new Vector3(barW, 0.08f, 0.08f), new Vector3(-38, 0, 0)).transform;
            _barFill = Toy.Part(PrimitiveType.Cube, _bar, Toy.BarGood, new Vector3(0, 0, -0.6f), new Vector3(1f, 1.2f, 0.2f)).transform;
            _barFillRenderer = _barFill.GetComponent<MeshRenderer>();
            _barColor = Toy.BarGood;
            _bar.gameObject.SetActive(false);
            _cur = _prev = Toy.World(u.X, u.Y) + _offset;
            Go.SetActive(false);
        }

        void BuildFallback(DinoKind k)
        {
            var c = Toy.SpeciesColor(k);
            float s = k == DinoKind.Tyrannosaurus ? 1.6f : k == DinoKind.Ankylosaurus ? 1.3f : 1f;
            Toy.Part(PrimitiveType.Sphere, _body, c, new Vector3(0, 0.38f * s, 0), new Vector3(0.32f, 0.3f, 0.55f) * s);
            Toy.Part(PrimitiveType.Sphere, _body, c, new Vector3(0, 0.6f * s, 0.3f * s), new Vector3(0.22f, 0.2f, 0.3f) * s);
            if (k == DinoKind.Dilophosaurus) Toy.Part(PrimitiveType.Cube, _body, Toy.Gold, new Vector3(0, 0.78f, 0.3f), new Vector3(0.04f, 0.14f, 0.22f));
        }

        public void OnTick(Unit u)
        {
            _prev = _cur;
            _cur = Toy.World(u.X, u.Y) + _offset;
        }

        public void Hop() { _hop = 1f; }

        public Vector3 Position { get { return Go.transform.position; } }
        public Vector3 MouthPoint { get { return Go.transform.position + Vector3.up * BarHeight(Kind) * 0.7f + Quaternion.Euler(0, _yaw, 0) * Vector3.forward * 0.4f; } }

        public void Render(Unit u, float alpha, float dt, float now)
        {
            if (!u.Spawned) { if (Go.activeSelf) Go.SetActive(false); return; }
            if (!u.Alive)
            {
                if (_dead) return;
                _deathT += dt;
                float k = Mathf.Clamp01(1f - _deathT * 2f);
                _body.localScale = new Vector3(1f, Mathf.Max(0.05f, k), 1f);
                _body.localEulerAngles = new Vector3(0, _yaw, 90f * (1f - k));
                if (_barShown) { _bar.gameObject.SetActive(false); _barShown = false; }
                _disc.localScale = new Vector3(DiscSize(Kind) * k, 0.012f, DiscSize(Kind) * k);
                if (k <= 0f) { Go.SetActive(false); _dead = true; }
                return;
            }
            if (!Go.activeSelf) { Go.SetActive(true); _prev = _cur; }
            var p = Vector3.Lerp(_prev, _cur, alpha);
            _hop = Mathf.Max(0, _hop - dt * 5f);
            bool moving = (_cur - _prev).sqrMagnitude > 1e-6f;
            float gait = Kind == DinoKind.Velociraptor ? 14f : Kind == DinoKind.Dilophosaurus ? 11f : Kind == DinoKind.Ankylosaurus ? 7f : 6f;
            float amp = Kind == DinoKind.Velociraptor ? 0.07f : Kind == DinoKind.Dilophosaurus ? 0.06f : 0.035f;
            float bob = moving ? Mathf.Abs(Mathf.Sin(now * gait + u.Id)) * amp : 0f;
            float tilt = moving ? Mathf.Sin(now * gait * 0.5f + u.Id) * (amp * 70f) : 0f;
            Go.transform.position = p;
            _body.localPosition = new Vector3(0, bob + _hop * 0.18f, 0);
            float targetYaw = u.Facing * 45f;
            _yaw = Mathf.LerpAngle(_yaw, targetYaw, Mathf.Clamp01(dt * 12f));
            _body.localEulerAngles = new Vector3(-_hop * 14f + (moving ? 4f : 0f), _yaw, tilt);
            float f = u.Hp / (float)u.MaxHp;
            _barFill.localScale = new Vector3(f, 1.2f, 0.2f);
            _barFill.localPosition = new Vector3(-(1f - f) * 0.5f, 0, -0.6f);
            var want = f > 0.35f ? Toy.BarGood : Toy.BarLow;
            if (want != _barColor) { _barColor = want; _barFillRenderer.sharedMaterial = Toy.Mat(want); }
            bool show = f < 0.999f;
            if (show != _barShown) { _barShown = show; _bar.gameObject.SetActive(show); }
        }
    }

    /// <summary>Landing craft bobbing just offshore of its slot, with tiny species-coloured load markers.</summary>
    public sealed class CraftView
    {
        public readonly GameObject Go;
        readonly Transform _cargo;
        readonly float _phase;
        bool _cargoShown = true;

        public CraftView(IsleLayout isle, Craft craft, Transform parent)
        {
            var s = isle.ShoreSlots[craft.Slot];
            Vector3 dir;
            if (s.Y > 0 && isle.At(s.X, s.Y - 1) == TileKind.Water) dir = Vector3.back;
            else if (s.X > 0 && isle.At(s.X - 1, s.Y) == TileKind.Water) dir = Vector3.left;
            else if (s.X + 1 < isle.Width && isle.At(s.X + 1, s.Y) == TileKind.Water) dir = Vector3.right;
            else dir = Vector3.forward;
            Go = new GameObject("Craft_slot" + craft.Slot);
            Go.transform.SetParent(parent, false);
            Go.transform.position = Toy.TileCenter(s.X, s.Y) + dir * 0.9f + new Vector3(0, -0.15f, 0);
            Go.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
            Toy.Part(PrimitiveType.Cube, Go.transform, Toy.Craft, new Vector3(0, 0.05f, 0), new Vector3(0.8f, 0.28f, 1.0f));
            Toy.Part(PrimitiveType.Cube, Go.transform, Toy.Trunk, new Vector3(0, 0.22f, 0.45f), new Vector3(0.76f, 0.1f, 0.12f), new Vector3(-30, 0, 0));
            Toy.Part(PrimitiveType.Cylinder, Go.transform, Toy.Trunk, new Vector3(0, 0.6f, -0.3f), new Vector3(0.05f, 0.4f, 0.05f));
            Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarGood, new Vector3(0.14f, 0.82f, -0.3f), new Vector3(0.28f, 0.2f, 0.02f), new Vector3(0, 90, 0));
            _cargo = new GameObject("Cargo").transform;
            _cargo.SetParent(Go.transform, false);
            _phase = craft.Slot * 0.7f;
            SetLoad(craft);
        }

        public void SetLoad(Craft craft)
        {
            for (int i = _cargo.childCount - 1; i >= 0; i--) Object.Destroy(_cargo.GetChild(i).gameObject);
            for (int i = 0; i < craft.Load.Count; i++)
            {
                var k = craft.Load[i];
                var pos = new Vector3((i - (craft.Load.Count - 1) * 0.5f) * 0.24f, 0.32f, 0.05f);
                float sz = k == DinoKind.Tyrannosaurus ? 0.34f : k == DinoKind.Ankylosaurus ? 0.22f : 0.17f;
                Toy.Part(k == DinoKind.Ankylosaurus ? PrimitiveType.Cube : PrimitiveType.Sphere, _cargo, Toy.SpeciesColor(k), pos, new Vector3(sz, sz * 1.1f, sz));
            }
        }

        public void SetCargoVisible(bool on) { if (_cargoShown != on) { _cargoShown = on; _cargo.gameObject.SetActive(on); } }

        public void Bob(float t)
        {
            var p = Go.transform.position;
            p.y = -0.15f + Mathf.Sin(t * 2f + _phase) * 0.04f;
            Go.transform.position = p;
        }
    }
}
