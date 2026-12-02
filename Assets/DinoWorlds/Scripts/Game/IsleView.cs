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
        readonly List<GameObject> _slotMarkers = new List<GameObject>();
        readonly List<GameObject> _rangeRings = new List<GameObject>();
        Transform _scenery;

        public IsleView(IsleLayout isle, Transform parent)
        {
            _isle = isle;
            Root = new GameObject("Isle").transform;
            Root.SetParent(parent, false);

            var water = new BoxBatch(); var deep = new BoxBatch();
            var sand = new BoxBatch(); var grass = new BoxBatch(); var grassAlt = new BoxBatch(); var rock = new BoxBatch();
            // deep sea skirt well past the grid so the camera never sees the edge
            deep.Add(new Vector3(isle.Width * 0.5f, -0.35f, isle.Height * 0.5f), new Vector3(isle.Width + 60, 0.2f, isle.Height + 60));
            for (int y = 0; y < isle.Height; y++)
                for (int x = 0; x < isle.Width; x++)
                {
                    var c = new Vector3(x + 0.5f, 0, y + 0.5f);
                    switch (isle.At(x, y))
                    {
                        case TileKind.Water: water.Add(c + new Vector3(0, -0.22f, 0), new Vector3(1, 0.1f, 1)); break;
                        case TileKind.Sand: sand.Add(c + new Vector3(0, -0.1f, 0), new Vector3(1, 0.2f, 1)); break;
                        case TileKind.Rock:
                            grass.Add(c + new Vector3(0, -0.05f, 0), new Vector3(1, 0.3f, 1));
                            rock.Add(c + new Vector3(0, 0.35f, 0), new Vector3(0.9f, 0.7f, 0.9f));
                            break;
                        default:
                            ((x + y) % 2 == 0 ? grass : grassAlt).Add(c + new Vector3(0, -0.05f, 0), new Vector3(1, 0.3f, 1));
                            break;
                    }
                }
            deep.Build("DeepSea", Root, Toy.DeepWater);
            water.Build("Shallows", Root, Toy.Water);
            sand.Build("Sand", Root, Toy.Sand);
            grass.Build("Grass", Root, Toy.Grass);
            grassAlt.Build("GrassAlt", Root, Toy.GrassAlt);
            rock.Build("Rocks", Root, Toy.Rock);

            for (int i = 0; i < isle.ShoreSlots.Length; i++)
            {
                var s = isle.ShoreSlots[i];
                var m = Toy.Part(PrimitiveType.Cylinder, Root, Toy.Slot, Toy.TileCenter(s.X, s.Y, 0.03f), new Vector3(0.8f, 0.03f, 0.8f));
                m.name = "ShoreSlot" + i;
                _slotMarkers.Add(m);
            }

            foreach (var st in isle.Structures)
            {
                if (st.Kind != StructureKind.PeckTower) continue;
                var ring = new GameObject("RangeRing" + st.Id).transform;
                ring.SetParent(Root, false);
                float r = Rules.TowerRange / 1000f;
                const int segs = 40;
                for (int k = 0; k < segs; k++)
                {
                    float a = k * Mathf.PI * 2 / segs;
                    var p = new Vector3(st.X + 0.5f + Mathf.Cos(a) * r, 0.06f, st.Y + 0.5f + Mathf.Sin(a) * r);
                    Toy.Part(PrimitiveType.Cube, ring, Toy.Range, p, new Vector3(0.12f, 0.04f, 0.42f), new Vector3(0, -a * Mathf.Rad2Deg, 0));
                }
                _rangeRings.Add(ring.gameObject);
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
                switch (p.Kind)
                {
                    case 0: // palm
                        Toy.Part(PrimitiveType.Cylinder, prop, Toy.Nest, new Vector3(0, 0.45f, 0), new Vector3(0.12f, 0.45f, 0.12f), new Vector3(6, 0, 4));
                        Toy.Part(PrimitiveType.Sphere, prop, new Color(0.22f, 0.62f, 0.25f), new Vector3(0.05f, 0.95f, 0), new Vector3(0.8f, 0.22f, 0.8f));
                        break;
                    case 1: // pebble pair
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Rock, new Vector3(0, 0.05f, 0), new Vector3(0.3f, 0.18f, 0.25f));
                        Toy.Part(PrimitiveType.Sphere, prop, Toy.Rock, new Vector3(0.2f, 0.03f, 0.12f), new Vector3(0.16f, 0.1f, 0.14f));
                        break;
                    default: // flower tuft
                        Toy.Part(PrimitiveType.Sphere, prop, new Color(0.25f, 0.6f, 0.28f), new Vector3(0, 0.08f, 0), new Vector3(0.35f, 0.16f, 0.35f));
                        Toy.Part(PrimitiveType.Sphere, prop, new Color(1f, 0.55f, 0.75f), new Vector3(0.06f, 0.2f, 0.04f), new Vector3(0.12f, 0.12f, 0.12f));
                        break;
                }
            }
        }

        public void SetDeployMode(bool deploying, Deployment plan, int selectedCraft)
        {
            for (int i = 0; i < _slotMarkers.Count; i++)
            {
                int craft = plan.CraftAt(i);
                var m = _slotMarkers[i];
                m.SetActive(deploying);
                m.GetComponent<MeshRenderer>().sharedMaterial = Toy.Mat(craft >= 0 && craft == selectedCraft ? Toy.SlotSelected : Toy.Slot);
            }
            foreach (var r in _rangeRings) r.SetActive(deploying);
        }
    }

    /// <summary>Visual for one structure (Roost Heart, Peck Tower, Spike Hedge).</summary>
    public sealed class StructureView
    {
        public readonly GameObject Go;
        readonly Transform _body, _head, _bar, _barFill;
        readonly StructureKind _kind;
        GameObject _rubble;
        float _punch;
        bool _down;

        public StructureView(StructureState st, Transform parent)
        {
            _kind = st.Def.Kind;
            var d = st.Def;
            Go = new GameObject(_kind + "_" + d.Id);
            Go.transform.SetParent(parent, false);
            Go.transform.localPosition = new Vector3(d.X + d.Size * 0.5f, 0, d.Y + d.Size * 0.5f);
            _body = new GameObject("Body").transform;
            _body.SetParent(Go.transform, false);
            switch (_kind)
            {
                case StructureKind.RoostHeart:
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.Nest, new Vector3(0, 0.2f, 0), new Vector3(1.9f, 0.2f, 1.9f));
                    for (int k = 0; k < 10; k++)
                    {
                        float a = k * Mathf.PI * 2 / 10;
                        Toy.Part(PrimitiveType.Cube, _body, new Color(0.52f, 0.34f, 0.2f), new Vector3(Mathf.Cos(a) * 0.85f, 0.45f, Mathf.Sin(a) * 0.85f), new Vector3(0.5f, 0.12f, 0.16f), new Vector3(15, -a * Mathf.Rad2Deg + 90, 0));
                    }
                    _head = Toy.Part(PrimitiveType.Sphere, _body, Toy.HeartEgg, new Vector3(0, 1.05f, 0), new Vector3(1.0f, 1.3f, 1.0f)).transform;
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.HeartGlow, new Vector3(0, 0.12f, -0.38f), new Vector3(0.4f, 0.32f, 0.3f));
                    break;
                case StructureKind.PeckTower:
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.TowerStalk, new Vector3(0, 0.12f, 0), new Vector3(0.85f, 0.12f, 0.85f));
                    Toy.Part(PrimitiveType.Cylinder, _body, Toy.TowerStalk, new Vector3(0, 0.75f, 0), new Vector3(0.45f, 0.6f, 0.45f));
                    _head = new GameObject("Head").transform;
                    _head.SetParent(_body, false);
                    _head.localPosition = new Vector3(0, 1.45f, 0);
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.TowerHead, Vector3.zero, new Vector3(0.6f, 0.55f, 0.6f));
                    Toy.Part(PrimitiveType.Cube, _head, Toy.Beak, new Vector3(0, -0.02f, 0.38f), new Vector3(0.16f, 0.14f, 0.36f), new Vector3(0, 45, 0)).transform.localEulerAngles = new Vector3(0, 0, 45);
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.Eye, new Vector3(0.16f, 0.1f, 0.24f), Vector3.one * 0.09f);
                    Toy.Part(PrimitiveType.Sphere, _head, Toy.Eye, new Vector3(-0.16f, 0.1f, 0.24f), Vector3.one * 0.09f);
                    Toy.Part(PrimitiveType.Cube, _head, Toy.Beak, new Vector3(0, 0.34f, -0.05f), new Vector3(0.08f, 0.2f, 0.3f));
                    break;
                default:
                    Toy.Part(PrimitiveType.Cube, _body, Toy.Hedge, new Vector3(0, 0.35f, 0), new Vector3(0.92f, 0.7f, 0.92f));
                    for (int k = 0; k < 4; k++)
                    {
                        float ox = (k % 2 == 0 ? -0.22f : 0.22f), oz = (k < 2 ? -0.22f : 0.22f);
                        Toy.Part(PrimitiveType.Cube, _body, Toy.Spike, new Vector3(ox, 0.78f, oz), new Vector3(0.14f, 0.22f, 0.14f), new Vector3(45, 45, 0));
                    }
                    break;
            }
            if (_kind != StructureKind.SpikeHedge)
            {
                float h = _kind == StructureKind.RoostHeart ? 2.2f : 2.05f;
                float w = _kind == StructureKind.RoostHeart ? 1.8f : 0.9f;
                _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, h, 0), new Vector3(w, 0.1f, 0.14f), new Vector3(-40, 0, 0)).transform;
                _barFill = Toy.Part(PrimitiveType.Cube, _bar, Toy.BarEnemy, new Vector3(0, 0, -0.6f), new Vector3(1f, 1.2f, 0.2f)).transform;
            }
        }

        public void Punch() { _punch = 1f; }

        public void FaceTowards(Vector3 world)
        {
            if (_kind != StructureKind.PeckTower || _head == null) return;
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
                    _rubble = new GameObject("Rubble");
                    _rubble.transform.SetParent(Go.transform, false);
                    float s = st.Def.Size;
                    Toy.Part(PrimitiveType.Sphere, _rubble.transform, Toy.Rubble, new Vector3(0, 0.05f, 0), new Vector3(0.8f * s, 0.2f, 0.7f * s));
                    Toy.Part(PrimitiveType.Cube, _rubble.transform, Toy.Rubble, new Vector3(0.2f * s, 0.12f, -0.1f), new Vector3(0.25f, 0.2f, 0.25f), new Vector3(10, 30, 15));
                    if (_kind == StructureKind.RoostHeart)
                        Toy.Part(PrimitiveType.Sphere, _rubble.transform, Toy.HeartEgg, new Vector3(-0.3f, 0.15f, 0.2f), new Vector3(0.5f, 0.25f, 0.4f), new Vector3(0, 0, 30));
                }
                return;
            }
            _punch = Mathf.Max(0, _punch - dt * 6f);
            float k = 1f + 0.08f * _punch;
            _body.localScale = new Vector3(k, 1f / k, k);
            if (_kind == StructureKind.RoostHeart && _head != null)
                _head.localScale = new Vector3(1f, 1.3f + Mathf.Sin(Time.time * 2.5f) * 0.03f, 1f);
            if (_barFill != null)
            {
                float f = st.Hp / (float)st.MaxHp;
                _barFill.localScale = new Vector3(f, 1.2f, 0.2f);
                _barFill.localPosition = new Vector3(-(1f - f) * 0.5f, 0, -0.6f);
                _bar.gameObject.SetActive(f < 0.999f);
            }
        }
    }

    /// <summary>Visual for one dinosaur, interpolated between fixed sim ticks.</summary>
    public sealed class DinoView
    {
        public readonly GameObject Go;
        readonly Transform _body, _bar, _barFill;
        readonly Vector3 _jitter;
        Vector3 _prev, _cur;
        float _yaw, _hop, _deathT;
        bool _wasAlive;

        public DinoView(Unit u, Transform parent)
        {
            Go = new GameObject(u.Kind + "_" + u.Id);
            Go.transform.SetParent(parent, false);
            _body = new GameObject("Body").transform;
            _body.SetParent(Go.transform, false);
            // deterministic spread so dinos sharing a tile don't overlap (visual only)
            int h = (u.Id * 7919) % 1000;
            _jitter = new Vector3(((h % 10) - 4.5f) * 0.05f, 0, (((h / 10) % 10) - 4.5f) * 0.05f);
            if (u.Kind == DinoKind.Velociraptor)
            {
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Raptor, new Vector3(0, 0.38f, 0), new Vector3(0.32f, 0.3f, 0.55f));
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Raptor, new Vector3(0, 0.58f, 0.3f), new Vector3(0.22f, 0.2f, 0.3f));
                Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(0, 0.44f, -0.42f), new Vector3(0.1f, 0.1f, 0.45f), new Vector3(-12, 0, 0));
                Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(0.09f, 0.14f, 0.02f), new Vector3(0.07f, 0.28f, 0.07f));
                Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(-0.09f, 0.14f, 0.02f), new Vector3(0.07f, 0.28f, 0.07f));
                Toy.Part(PrimitiveType.Cube, _body, Toy.RaptorDark, new Vector3(0, 0.55f, 0.02f), new Vector3(0.04f, 0.12f, 0.3f));
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Eye, new Vector3(0.08f, 0.63f, 0.4f), Vector3.one * 0.05f);
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Eye, new Vector3(-0.08f, 0.63f, 0.4f), Vector3.one * 0.05f);
                _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, 0.95f, 0), new Vector3(0.5f, 0.06f, 0.08f), new Vector3(-40, 0, 0)).transform;
            }
            else
            {
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Ankylo, new Vector3(0, 0.32f, 0), new Vector3(0.7f, 0.38f, 0.85f));
                for (int k = 0; k < 3; k++)
                    Toy.Part(PrimitiveType.Cube, _body, Toy.AnkyloDark, new Vector3(0, 0.5f, -0.25f + k * 0.22f), new Vector3(0.5f, 0.08f, 0.14f));
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Ankylo, new Vector3(0, 0.3f, 0.5f), new Vector3(0.3f, 0.24f, 0.28f));
                Toy.Part(PrimitiveType.Cube, _body, Toy.Ankylo, new Vector3(0, 0.28f, -0.6f), new Vector3(0.1f, 0.1f, 0.4f));
                Toy.Part(PrimitiveType.Sphere, _body, Toy.AnkyloDark, new Vector3(0, 0.28f, -0.82f), new Vector3(0.24f, 0.18f, 0.2f));
                for (int k = 0; k < 4; k++)
                    Toy.Part(PrimitiveType.Cube, _body, Toy.AnkyloDark, new Vector3(k % 2 == 0 ? 0.22f : -0.22f, 0.08f, k < 2 ? 0.22f : -0.22f), new Vector3(0.13f, 0.16f, 0.13f));
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Eye, new Vector3(0.1f, 0.36f, 0.6f), Vector3.one * 0.05f);
                Toy.Part(PrimitiveType.Sphere, _body, Toy.Eye, new Vector3(-0.1f, 0.36f, 0.6f), Vector3.one * 0.05f);
                _bar = Toy.Part(PrimitiveType.Cube, Go.transform, Toy.BarBack, new Vector3(0, 0.95f, 0), new Vector3(0.7f, 0.07f, 0.08f), new Vector3(-40, 0, 0)).transform;
            }
            _barFill = Toy.Part(PrimitiveType.Cube, _bar, Toy.BarGood, new Vector3(0, 0, -0.6f), new Vector3(1f, 1.2f, 0.2f)).transform;
            _cur = _prev = Toy.World(u.X, u.Y) + _jitter;
            _yaw = 0;
            Go.SetActive(false);
        }

        public Vector3 Position { get { return Go.transform.position; } }

        public void OnTick(Unit u)
        {
            _prev = _cur;
            _cur = Toy.World(u.X, u.Y) + _jitter;
        }

        public void Hop() { _hop = 1f; }

        public void Render(Unit u, float alpha, float dt)
        {
            if (!u.Spawned) { Go.SetActive(false); return; }
            if (!u.Alive)
            {
                if (_wasAlive || Go.activeSelf)
                {
                    _deathT += dt;
                    float k = Mathf.Clamp01(1f - _deathT * 2f);
                    _body.localScale = new Vector3(1f, k, 1f);
                    _body.localEulerAngles = new Vector3(0, 0, 90f * (1f - k));
                    _bar.gameObject.SetActive(false);
                    if (k <= 0f) Go.SetActive(false);
                }
                return;
            }
            if (!Go.activeSelf) { Go.SetActive(true); _prev = _cur; }
            _wasAlive = true;
            var p = Vector3.Lerp(_prev, _cur, alpha);
            _hop = Mathf.Max(0, _hop - dt * 5f);
            float bob = u.Kind == DinoKind.Velociraptor ? Mathf.Abs(Mathf.Sin(Time.time * 14f + u.Id)) * 0.06f : 0f;
            Go.transform.position = p + new Vector3(0, bob + _hop * 0.18f, 0);
            float targetYaw = u.Facing * 45f; // 0 = +Z (north)
            _yaw = Mathf.LerpAngle(_yaw, targetYaw, Mathf.Clamp01(dt * 12f));
            _body.localEulerAngles = new Vector3(0, _yaw, 0);
            float f = u.Hp / (float)u.MaxHp;
            _barFill.localScale = new Vector3(f, 1.2f, 0.2f);
            _barFill.localPosition = new Vector3(-(1f - f) * 0.5f, 0, -0.6f);
            _barFill.GetComponent<MeshRenderer>().sharedMaterial = Toy.Mat(f > 0.35f ? Toy.BarGood : Toy.Beak);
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
            Vector3 dir = Vector3.zero;
            if (s.Y > 0 && isle.At(s.X, s.Y - 1) == TileKind.Water) dir = Vector3.back;
            else if (s.X > 0 && isle.At(s.X - 1, s.Y) == TileKind.Water) dir = Vector3.left;
            else if (s.X + 1 < isle.Width && isle.At(s.X + 1, s.Y) == TileKind.Water) dir = Vector3.right;
            else dir = Vector3.forward;
            Go = new GameObject("Craft_slot" + craft.Slot);
            Go.transform.SetParent(parent, false);
            Go.transform.position = Toy.TileCenter(s.X, s.Y) + dir * 0.85f + new Vector3(0, -0.1f, 0);
            Go.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
            Toy.Part(PrimitiveType.Cube, Go.transform, Toy.Craft, new Vector3(0, 0.05f, 0), new Vector3(0.8f, 0.25f, 1.0f));
            Toy.Part(PrimitiveType.Cube, Go.transform, Toy.TowerStalk, new Vector3(0, 0.2f, -0.35f), new Vector3(0.7f, 0.12f, 0.2f));
            Toy.Part(PrimitiveType.Cylinder, Go.transform, Toy.Nest, new Vector3(0, 0.55f, -0.3f), new Vector3(0.05f, 0.35f, 0.05f));
            Toy.Part(PrimitiveType.Cube, Go.transform, Toy.Slot, new Vector3(0.12f, 0.65f, -0.3f), new Vector3(0.02f, 0.35f, 0.25f));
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
                var pos = new Vector3((i - (craft.Load.Count - 1) * 0.5f) * 0.24f, 0.32f, 0.15f);
                if (raptor) Toy.Part(PrimitiveType.Sphere, _cargo, Toy.Raptor, pos, new Vector3(0.16f, 0.2f, 0.16f));
                else Toy.Part(PrimitiveType.Cube, _cargo, Toy.Ankylo, pos, new Vector3(0.2f, 0.14f, 0.2f));
            }
        }

        public void SetCargoVisible(bool on) { _cargo.gameObject.SetActive(on); }

        public void Bob(float t)
        {
            var p = Go.transform.position;
            p.y = -0.1f + Mathf.Sin(t * 2f + _phase) * 0.04f;
            Go.transform.position = p;
        }
    }
}
