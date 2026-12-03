using System.Collections.Generic;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>Static isle visuals: terrain, shore slots, scenery, tower range rings.</summary>
    public sealed class IsleView
    {
        public readonly Transform Root;
        readonly IsleLayout _isle;
        readonly List<GameObject> _slotOpen = new List<GameObject>();
        readonly List<GameObject> _slotPlaced = new List<GameObject>();
        readonly List<MeshRenderer> _slotPlacedRenderers = new List<MeshRenderer>();
        readonly List<GameObject> _rangeRings = new List<GameObject>();
        Transform _scenery;
        bool? _lastDeploying;

        public IsleView(IsleLayout isle, Transform parent)
        {
            _isle = isle;
            Root = new GameObject("Isle").transform;
            Root.SetParent(parent, false);

            var water = new BoxBatch(); var deep = new BoxBatch(); var foam = new BoxBatch();
            var sand = new BoxBatch(); var grass = new BoxBatch(); var grassAlt = new BoxBatch();
            // deep sea skirt well past the grid so the camera never sees the edge
            deep.Add(new Vector3(isle.Width * 0.5f, -0.45f, isle.Height * 0.5f), new Vector3(isle.Width + 80, 0.2f, isle.Height + 80));
            for (int y = 0; y < isle.Height; y++)
                for (int x = 0; x < isle.Width; x++)
                {
                    var c = new Vector3(x + 0.5f, 0, y + 0.5f);
                    var t = isle.At(x, y);
                    if (t == TileKind.Water)
                    {
                        // turquoise shallows ring around the isle, a white foam lip where it meets sand
                        if (NearLand(x, y, 3)) water.Add(c + new Vector3(0, -0.3f, 0), new Vector3(1, 0.1f, 1));
                        if (NearLand(x, y, 1)) foam.Add(c + new Vector3(0, -0.24f, 0), new Vector3(1, 0.04f, 1));
                        continue;
                    }
                    switch (t)
                    {
                        case TileKind.Sand: sand.Add(c + new Vector3(0, -0.1f, 0), new Vector3(1, 0.2f, 1)); break;
                        case TileKind.Rock:
                            grass.Add(c + new Vector3(0, -0.05f, 0), new Vector3(1, 0.3f, 1));
                            // rounded boulders like the style frame (layout blockers, not cosmetic)
                            Toy.Part(PrimitiveType.Sphere, Root, Toy.Rock, c + new Vector3(0, 0.22f, 0), new Vector3(0.95f, 0.6f, 0.9f), new Vector3(0, (x * 37 + y * 53) % 360, 0));
                            Toy.Part(PrimitiveType.Sphere, Root, Toy.Stone, c + new Vector3(0.28f, 0.12f, -0.25f), new Vector3(0.36f, 0.26f, 0.34f));
                            break;
                        default:
                            ((x + y) % 2 == 0 ? grass : grassAlt).Add(c + new Vector3(0, -0.05f, 0), new Vector3(1, 0.3f, 1));
                            break;
                    }
                }
            deep.Build("DeepSea", Root, Toy.DeepWater);
            water.Build("Shallows", Root, Toy.Water);
            foam.Build("Foam", Root, Toy.Foam);
            sand.Build("Sand", Root, Toy.Sand);
            grass.Build("Grass", Root, Toy.Grass);
            grassAlt.Build("GrassAlt", Root, Toy.GrassAlt);

            for (int i = 0; i < isle.ShoreSlots.Length; i++)
            {
                var s = isle.ShoreSlots[i];
                // open spot: dashed white ring; placed craft: chunky yellow pad
                var open = new GameObject("ShoreSlotOpen" + i).transform;
                open.SetParent(Root, false);
                open.localPosition = Toy.TileCenter(s.X, s.Y, 0.03f);
                var dash = new BoxBatch();
                DashedRing(dash, 0.42f, 12, 0.18f, 0.06f);
                dash.Add(new Vector3(0, 0.02f, 0), new Vector3(0.3f, 0.03f, 0.08f));
                dash.Add(new Vector3(0, 0.02f, 0), new Vector3(0.08f, 0.03f, 0.3f));
                dash.Build("Ring", open, Toy.Slot);
                _slotOpen.Add(open.gameObject);
                var placed = Toy.Part(PrimitiveType.Cylinder, Root, Toy.SlotPlaced, Toy.TileCenter(s.X, s.Y, 0.04f), new Vector3(0.9f, 0.04f, 0.9f));
                Toy.Part(PrimitiveType.Cylinder, placed.transform, Toy.BarBack, new Vector3(0, -0.4f, 0), new Vector3(1.1f, 0.5f, 1.1f));
                placed.name = "ShoreSlotPlaced" + i;
                _slotPlaced.Add(placed);
                _slotPlacedRenderers.Add(placed.GetComponent<MeshRenderer>());
            }

            foreach (var st in isle.Structures)
            {
                if (st.Kind != StructureKind.PeckTower) continue;
                var ring = new GameObject("RangeRing" + st.Id).transform;
                ring.SetParent(Root, false);
                ring.localPosition = new Vector3(st.X + 0.5f, 0.08f, st.Y + 0.5f);
                var dash = new BoxBatch();
                DashedRing(dash, Rules.TowerRange / 1000f, 36, 0.5f, 0.11f);
                dash.Build("Dashes", ring, Toy.Range);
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

        static void DashedRing(BoxBatch batch, float radius, int dashes, float dashLen, float width)
        {
            for (int k = 0; k < dashes; k++)
            {
                float a = k * Mathf.PI * 2 / dashes;
                var p = new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                batch.Add(p, new Vector3(width, 0.03f, dashLen), Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0));
            }
        }

        public void BuildScenery(uint seed)
        {
            if (_scenery != null) Object.Destroy(_scenery.gameObject);
            _scenery = new GameObject("Scenery").transform;
            _scenery.SetParent(Root, false);
            foreach (var p in Scenery.Generate(_isle, seed))
            {
                var pos = new Vector3(p.X + 0.5f + p.OffX / 1000f, 0.1f, p.Y + 0.5f + p.OffY / 1000f);
                float s = p.Scale / 100f;
                var prop = new GameObject("Prop").transform;
                prop.SetParent(_scenery, false);
                prop.localPosition = pos;
                prop.localScale = Vector3.one * s;
                prop.localEulerAngles = new Vector3(0, (p.OffX * 7 + p.OffY * 3) % 360, 0);
                switch (p.Kind)
                {
                    case 0: // palm: leaning trunk + leaf fan
                        Toy.Part(PrimitiveType.Cylinder, prop, Toy.Trunk, new Vector3(0.1f, 0.8f, 0), new Vector3(0.14f, 0.8f, 0.14f), new Vector3(0, 0, -8));
                        for (int k = 0; k < 5; k++)
                            Toy.Part(PrimitiveType.Cube, prop, Toy.Leaf, new Vector3(0.22f, 1.62f, 0), new Vector3(0.9f, 0.04f, 0.26f), new Vector3(0, k * 72f, -18)).transform.localPosition =
                                new Vector3(0.22f + Mathf.Cos(k * 72f * Mathf.Deg2Rad) * 0.35f, 1.58f, -Mathf.Sin(k * 72f * Mathf.Deg2Rad) * 0.35f);
                        break;
                    case 1: // pebbles
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Rock, new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.2f, 0.3f));
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Stone, new Vector3(0.24f, 0.03f, 0.14f), new Vector3(0.16f, 0.1f, 0.14f));
                        break;
                    default: // round bush with a flower
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Bush, new Vector3(0, 0.12f, 0), new Vector3(0.5f, 0.34f, 0.45f));
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Bush, new Vector3(0.22f, 0.08f, 0.1f), new Vector3(0.32f, 0.24f, 0.3f));
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Flower, new Vector3(-0.05f, 0.3f, -0.05f), new Vector3(0.09f, 0.09f, 0.09f));
                        break;
                }
            }
        }

        public void SetDeployMode(bool deploying, Deployment plan, int selectedCraft)
        {
            for (int i = 0; i < _slotOpen.Count; i++)
            {
                int craft = plan.CraftAt(i);
                _slotOpen[i].SetActive(deploying && craft < 0);
                _slotPlaced[i].SetActive(deploying && craft >= 0);
                if (craft >= 0) _slotPlacedRenderers[i].sharedMaterial = Toy.Mat(craft == selectedCraft ? Toy.SlotSelected : Toy.SlotPlaced);
            }
            if (_lastDeploying != deploying)
            {
                _lastDeploying = deploying;
                foreach (var r in _rangeRings) r.SetActive(deploying);
            }
        }
    }

    /// <summary>Visual for one structure (Roost Heart, Peck Tower, Spike Hedge).</summary>
    public sealed class StructureView
    {
        public readonly GameObject Go;
        public readonly StructureKind Kind;
        readonly Transform _body, _head, _bar, _barFill;
        float _punch;
        bool _down;

        public StructureView(StructureState st, Transform parent)
        {
            Kind = st.Def.Kind;
            var d = st.Def;
            Go = new GameObject(Kind + "_" + d.Id);
            Go.transform.SetParent(parent, false);
            Go.transform.localPosition = new Vector3(d.X + d.Size * 0.5f, 0, d.Y + d.Size * 0.5f);
            _body = new GameObject("Body").transform;
            _body.SetParent(Go.transform, false);
            switch (Kind)
            {
                case StructureKind.RoostHeart:
                    // glowing amber egg in a twig nest on a stone plinth, coral faction band + flag
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Stone, new Vector3(0, 0.1f, 0), new Vector3(2.0f, 0.1f, 2.0f));
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Nest, new Vector3(0, 0.32f, 0), new Vector3(1.7f, 0.14f, 1.7f));
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * Mathf.PI * 2 / 12;
                        Toy.Part(PrimitiveType.Sphere, _body, k % 2 == 0 ? Toy.Nest : Toy.NestDark, new Vector3(Mathf.Cos(a) * 0.72f, 0.5f, Mathf.Sin(a) * 0.72f), new Vector3(0.42f, 0.26f, 0.3f), new Vector3(0, -a * Mathf.Rad2Deg, 0));
                    }
                    _head = Toy.Part(PrimitiveType.Sphere, _body, Toy.HeartEgg, new Vector3(0, 0.95f, 0), new Vector3(0.9f, 1.1f, 0.9f)).transform;
                    Toy.Part(PrimitiveType.Cylinder, _head, Toy.Coral, new Vector3(0, -0.05f, 0), new Vector3(1.02f, 0.06f, 1.02f));
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.HeartGlow, new Vector3(-0.18f, 0.2f, -0.3f), new Vector3(0.25f, 0.3f, 0.2f));
                    for (int k = 0; k < 3; k++)
                    {
                        float a = (k * 120f + 30f) * Mathf.Deg2Rad;
                        Toy.Part(PrimitiveType.Cube, _body, Toy.Crest, new Vector3(Mathf.Cos(a) * 0.6f, 0.75f, Mathf.Sin(a) * 0.6f), new Vector3(0.12f, 0.3f, 0.12f), new Vector3(0, 45, 20));
                    }
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Trunk, new Vector3(-0.55f, 1.3f, 0.65f), new Vector3(0.05f, 1.1f, 0.05f));
                    Toy.Part(PrimitiveType.Cube, _body, Toy.Coral, new Vector3(-0.3f, 2.15f, 0.65f), new Vector3(0.5f, 0.3f, 0.03f));
                    break;
                case StructureKind.PeckTower:
                    // coral bird-head turret on a rock pedestal, yellow beak, orange crest
                    Toy.Part(PrimitiveType.Sphere, _body, Toy.Stone, new Vector3(0, 0.12f, 0), new Vector3(0.95f, 0.4f, 0.95f));
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.TowerStalk, new Vector3(0, 0.6f, 0), new Vector3(0.38f, 0.4f, 0.38f));
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.CoralDark, new Vector3(0, 0.95f, 0), new Vector3(0.44f, 0.04f, 0.44f));
                    _head = new GameObject("Head").transform;
                    _head.SetParent(_body, false);
                    _head.localPosition = new Vector3(0, 1.35f, 0);
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.TowerHead, Vector3.zero, new Vector3(0.62f, 0.62f, 0.62f));
                    Toy.Part(PrimitiveType.Cube, _head, Toy.Beak, new Vector3(0, -0.08f, 0.38f), new Vector3(0.16f, 0.16f, 0.36f), new Vector3(20, 0, 45));
                    Toy.Part(PrimitiveType.Sphere, _head, Color.white, new Vector3(0.15f, 0.1f, 0.24f), Vector3.one * 0.16f);
                    Toy.Part(PrimitiveType.Sphere, _head, Color.white, new Vector3(-0.15f, 0.1f, 0.24f), Vector3.one * 0.16f);
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.Eye, new Vector3(0.16f, 0.1f, 0.31f), Vector3.one * 0.07f);
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.Eye, new Vector3(-0.16f, 0.1f, 0.31f), Vector3.one * 0.07f);
                    for (int k = 0; k < 3; k++)
                        Toy.Part(PrimitiveType.Cube, _head, Toy.Crest, new Vector3(0, 0.34f, -0.1f + k * 0.12f), new Vector3(0.06f, 0.24f, 0.1f), new Vector3(-20 + k * 20, 0, 0));
                    break;
                default:
                    // round spiky bush
                    Toy.Part(PrimitiveType.Sphere, _body, Toy.Hedge, new Vector3(0, 0.38f, 0), new Vector3(0.95f, 0.75f, 0.95f));
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * Mathf.PI * 2 / 6;
                        Toy.Part(PrimitiveType.Cube, _body, Toy.Spike, new Vector3(Mathf.Cos(a) * 0.4f, 0.55f, Mathf.Sin(a) * 0.4f), new Vector3(0.07f, 0.28f, 0.07f), new Vector3(Mathf.Sin(a) * 35f, 0, -Mathf.Cos(a) * 35f));
                    }
                    Toy.Part(PrimitiveType.Cube, _body, Toy.Spike, new Vector3(0, 0.8f, 0), new Vector3(0.07f, 0.26f, 0.07f));
                    break;
            }
            if (Kind != StructureKind.SpikeHedge)
            {
                float h = Kind == StructureKind.RoostHeart ? 2.5f : 2.0f;
                float w = Kind == StructureKind.RoostHeart ? 1.8f : 0.9f;
                _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, h, 0), new Vector3(w, 0.12f, 0.14f), new Vector3(-38, 0, 0)).transform;
                _barFill = Toy.Part(PrimitiveType.Cube, _bar, Toy.BarEnemy, new Vector3(0, 0, -0.6f), new Vector3(1f, 1.2f, 0.2f)).transform;
                _bar.gameObject.SetActive(false); // shown once damaged
            }
        }

        public float LabelHeight { get { return Kind == StructureKind.RoostHeart ? 2.9f : 2.4f; } }

        public void Punch() { _punch = 1f; }

        public void FaceTowards(Vector3 world)
        {
            if (Kind != StructureKind.PeckTower || _head == null) return;
            var d = world - Go.transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.001f) _head.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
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
            _punch = Mathf.Max(0, _punch - dt * 6f);
            float k = 1f + 0.08f * _punch;
            _body.localScale = new Vector3(k, 1f / k, k);
            if (Kind == StructureKind.RoostHeart && _head != null)
                _head.localScale = new Vector3(0.9f, 1.1f + Mathf.Sin(Time.time * 2.5f) * 0.03f, 0.9f);
            if (_barFill != null)
            {
                float f = st.Hp / (float)st.MaxHp;
                _barFill.localScale = new Vector3(f, 1.2f, 0.2f);
                _barFill.localPosition = new Vector3(-(1f - f) * 0.5f, 0, -0.6f);
                _bar.gameObject.SetActive(f < 0.999f);
            }
        }
    }

    /// <summary>Visual for one dinosaur, interpolated between fixed sim ticks. Uses Art Dev's static mesh when available.</summary>
    public sealed class DinoView
    {
        // Art Dev's meshes are metre scale (raptor 2.39 m long, ankylosaur 3.13 m); shrink them to fit the 1 m tile grid.
        public const float RaptorScale = 0.75f, AnkyloScale = 0.6f;

        public readonly GameObject Go;
        readonly Transform _body, _bar, _barFill;
        readonly MeshRenderer _barFillRenderer;
        readonly Vector3 _jitter;
        readonly bool _raptor;
        Vector3 _prev, _cur;
        float _yaw, _hop, _deathT;
        bool _dead;
        Color _barColor;

        public DinoView(Unit u, Transform parent, GameObject model)
        {
            _raptor = u.Kind == DinoKind.Velociraptor;
            Go = new GameObject(u.Kind + "_" + u.Id);
            Go.transform.SetParent(parent, false);
            _body = new GameObject("Body").transform;
            _body.SetParent(Go.transform, false);
            // deterministic spread so dinos sharing a tile don't overlap (visual only)
            int h = (u.Id * 7919) % 1000;
            _jitter = new Vector3(((h % 10) - 4.5f) * 0.05f, 0, (((h / 10) % 10) - 4.5f) * 0.05f);
            if (model != null)
            {
                var m = Object.Instantiate(model, _body, false);
                m.name = "Mesh";
                m.transform.localPosition = Vector3.zero;
                // keep the model root's own rotation/scale (FBX axis conversion lives there), only shrink it
                m.transform.localRotation = model.transform.localRotation;
                m.transform.localScale = model.transform.localScale * (_raptor ? RaptorScale : AnkyloScale);
                foreach (var c in m.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            }
            else if (_raptor) BuildFallbackRaptor();
            else BuildFallbackAnkylo();
            float barY = _raptor ? 1.05f : 0.85f, barW = _raptor ? 0.6f : 0.75f;
            _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, barY, 0), new Vector3(barW, 0.07f, 0.08f), new Vector3(-38, 0, 0)).transform;
            _barFill = Toy.Part(PrimitiveType.Cube, _bar, Toy.BarGood, new Vector3(0, 0, -0.6f), new Vector3(1f, 1.2f, 0.2f)).transform;
            _barFillRenderer = _barFill.GetComponent<MeshRenderer>();
            _barColor = Toy.BarGood;
            _cur = _prev = Toy.World(u.X, u.Y) + _jitter;
            Go.SetActive(false);
        }

        void BuildFallbackRaptor()
        {
            Toy.Part(PrimitiveType.Sphere, _body, Toy.Raptor, new Vector3(0, 0.38f, 0), new Vector3(0.32f, 0.3f, 0.55f));
            Toy.Part(PrimitiveType.Sphere, _body, Toy.Raptor, new Vector3(0, 0.58f, 0.3f), new Vector3(0.22f, 0.2f, 0.3f));
            Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(0, 0.44f, -0.42f), new Vector3(0.1f, 0.1f, 0.45f), new Vector3(-12, 0, 0));
            Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(0.09f, 0.14f, 0.02f), new Vector3(0.07f, 0.28f, 0.07f));
            Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(-0.09f, 0.14f, 0.02f), new Vector3(0.07f, 0.28f, 0.07f));
        }

        void BuildFallbackAnkylo()
        {
            Toy.Part(PrimitiveType.Sphere, _body, Toy.Ankylo, new Vector3(0, 0.32f, 0), new Vector3(0.7f, 0.38f, 0.85f));
            Toy.Part(PrimitiveType.Sphere, _body, Toy.Ankylo, new Vector3(0, 0.3f, 0.5f), new Vector3(0.3f, 0.24f, 0.28f));
            Toy.Part(PrimitiveType.Sphere, _body, Toy.AnkyloDark, new Vector3(0, 0.28f, -0.82f), new Vector3(0.24f, 0.18f, 0.2f));
        }

        public void OnTick(Unit u)
        {
            _prev = _cur;
            _cur = Toy.World(u.X, u.Y) + _jitter;
        }

        public void Hop() { _hop = 1f; }

        public void Render(Unit u, float alpha, float dt)
        {
            if (!u.Spawned) { if (Go.activeSelf) Go.SetActive(false); return; }
            if (!u.Alive)
            {
                if (_dead) return;
                _deathT += dt;
                float k = Mathf.Clamp01(1f - _deathT * 2f);
                _body.localScale = new Vector3(1f, Mathf.Max(0.05f, k), 1f);
                _body.localEulerAngles = new Vector3(0, _yaw, 90f * (1f - k));
                _bar.gameObject.SetActive(false);
                if (k <= 0f) { Go.SetActive(false); _dead = true; }
                return;
            }
            if (!Go.activeSelf) { Go.SetActive(true); _prev = _cur; }
            var p = Vector3.Lerp(_prev, _cur, alpha);
            _hop = Mathf.Max(0, _hop - dt * 5f);
            // static meshes: a little trot bob and forward tilt sell the motion
            bool moving = (_cur - _prev).sqrMagnitude > 1e-6f;
            float speed = _raptor ? 14f : 7f;
            float bob = moving ? Mathf.Abs(Mathf.Sin(Time.time * speed + u.Id)) * (_raptor ? 0.07f : 0.035f) : 0f;
            float tilt = moving ? Mathf.Sin(Time.time * speed * 0.5f + u.Id) * (_raptor ? 5f : 3f) : 0f;
            Go.transform.position = p + new Vector3(0, bob + _hop * 0.18f, 0);
            float targetYaw = u.Facing * 45f; // 0 = +Z (north); meshes face +Z
            _yaw = Mathf.LerpAngle(_yaw, targetYaw, Mathf.Clamp01(dt * 12f));
            _body.localEulerAngles = new Vector3(-_hop * 14f + (moving ? 4f : 0f), _yaw, tilt);
            float f = u.Hp / (float)u.MaxHp;
            _barFill.localScale = new Vector3(f, 1.2f, 0.2f);
            _barFill.localPosition = new Vector3(-(1f - f) * 0.5f, 0, -0.6f);
            var want = f > 0.35f ? Toy.BarGood : Toy.BarLow;
            if (want != _barColor) { _barColor = want; _barFillRenderer.sharedMaterial = Toy.Mat(want); }
            _bar.gameObject.SetActive(f < 0.999f);
        }
    }

    /// <summary>Landing craft bobbing just offshore of its slot, with tiny load markers.</summary>
    public sealed class CraftView
    {
        public readonly GameObject Go;
        readonly Transform _cargo;
        readonly float _phase;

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
                bool raptor = craft.Load[i] == DinoKind.Velociraptor;
                var pos = new Vector3((i - (craft.Load.Count - 1) * 0.5f) * 0.24f, 0.32f, 0.05f);
                if (raptor) Toy.Part(PrimitiveType.Sphere, _cargo, Toy.Raptor, pos, new Vector3(0.16f, 0.2f, 0.16f));
                else Toy.Part(PrimitiveType.Cube, _cargo, Toy.Ankylo, pos, new Vector3(0.2f, 0.14f, 0.2f));
            }
        }

        public void SetCargoVisible(bool on) { if (_cargo.gameObject.activeSelf != on) _cargo.gameObject.SetActive(on); }

        public void Bob(float t)
        {
            var p = Go.transform.position;
            p.y = -0.15f + Mathf.Sin(t * 2f + _phase) * 0.04f;
            Go.transform.position = p;
        }
    }
}
