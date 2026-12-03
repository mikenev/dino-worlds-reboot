using System.Collections.Generic;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>Placeholder toy palette and primitive helpers (Art Dev's pack replaces these later).</summary>
    public static class Toy
    {
        // Palette follows Art Dev's Checkpoint 2 style frame (DW_Isle_StyleFrame.png). Enemy faction colour is coral red.
        public static readonly Color Raptor = new Color(0.55f, 0.82f, 0.30f);      // lime (fallback mesh only)
        public static readonly Color RaptorDark = new Color(0.30f, 0.58f, 0.16f);
        public static readonly Color Ankylo = new Color(0.33f, 0.43f, 0.58f);      // slate (fallback mesh only)
        public static readonly Color AnkyloDark = new Color(0.62f, 0.70f, 0.82f);
        public static readonly Color Coral = new Color(0.96f, 0.38f, 0.36f);       // enemy faction
        public static readonly Color CoralDark = new Color(0.70f, 0.22f, 0.24f);
        public static readonly Color Water = new Color(0.47f, 0.80f, 0.80f);       // shallows
        public static readonly Color DeepWater = new Color(0.20f, 0.52f, 0.74f);
        public static readonly Color Foam = new Color(0.93f, 0.95f, 0.93f);
        public static readonly Color Sand = new Color(0.90f, 0.78f, 0.56f);
        public static readonly Color Grass = new Color(0.47f, 0.80f, 0.27f);
        public static readonly Color GrassAlt = new Color(0.43f, 0.76f, 0.25f);
        public static readonly Color Rock = new Color(0.52f, 0.58f, 0.65f);
        public static readonly Color Hedge = new Color(0.25f, 0.62f, 0.27f);
        public static readonly Color Spike = new Color(0.96f, 0.95f, 0.90f);
        public static readonly Color TowerStalk = new Color(0.62f, 0.40f, 0.26f);
        public static readonly Color TowerHead = Coral;
        public static readonly Color Beak = new Color(1.00f, 0.75f, 0.20f);
        public static readonly Color Crest = new Color(1.00f, 0.62f, 0.25f);
        public static readonly Color Stone = new Color(0.80f, 0.82f, 0.84f);
        public static readonly Color Nest = new Color(0.66f, 0.42f, 0.24f);
        public static readonly Color NestDark = new Color(0.50f, 0.31f, 0.18f);
        public static readonly Color HeartEgg = new Color(1.00f, 0.66f, 0.26f);    // glowing amber egg
        public static readonly Color HeartGlow = new Color(1.00f, 0.85f, 0.45f);
        public static readonly Color Craft = new Color(1.00f, 0.80f, 0.20f);
        public static readonly Color Slot = new Color(0.98f, 0.98f, 0.96f);
        public static readonly Color SlotPlaced = new Color(1.00f, 0.82f, 0.18f);
        public static readonly Color SlotSelected = new Color(1.00f, 0.92f, 0.45f);
        public static readonly Color Rubble = new Color(0.55f, 0.52f, 0.50f);
        public static readonly Color Eye = new Color(0.08f, 0.08f, 0.10f);
        public static readonly Color BarBack = new Color(0.10f, 0.13f, 0.24f);
        public static readonly Color BarGood = new Color(0.45f, 0.88f, 0.30f);
        public static readonly Color BarLow = new Color(1.00f, 0.75f, 0.20f);
        public static readonly Color BarEnemy = Coral;
        public static readonly Color Range = new Color(0.98f, 0.98f, 0.96f);
        public static readonly Color LandGood = new Color(0.40f, 0.92f, 0.35f);    // M3 deploy hints: measured landing grades
        public static readonly Color LandFair = new Color(1.00f, 0.82f, 0.22f);
        public static readonly Color LandRisky = new Color(1.00f, 0.32f, 0.30f);
        public static Color LandingColor(Sim.Insight.Landing l) { return l == Sim.Insight.Landing.Good ? LandGood : l == Sim.Insight.Landing.Fair ? LandFair : LandRisky; }
        public static readonly Color Spark = new Color(1.00f, 0.98f, 0.75f);
        public static readonly Color Leaf = new Color(0.22f, 0.62f, 0.25f);
        public static readonly Color Bush = new Color(0.58f, 0.84f, 0.40f);
        public static readonly Color Trunk = new Color(0.62f, 0.44f, 0.28f);
        public static readonly Color Flower = new Color(0.95f, 0.55f, 0.70f);
        // M2 species accents (Art Dev's M2 pack) and role discs under each dino
        public static readonly Color Dilo = new Color(0.25f, 0.72f, 0.66f);        // teal
        public static readonly Color DiloDark = new Color(0.13f, 0.48f, 0.45f);
        public static readonly Color TRex = new Color(0.96f, 0.64f, 0.30f);        // amber
        public static readonly Color TRexDark = new Color(0.72f, 0.38f, 0.18f);
        public static readonly Color FanHead = new Color(1.00f, 0.80f, 0.25f);
        public static readonly Color BoulderGrey = new Color(0.62f, 0.62f, 0.66f);
        public static readonly Color Spit = new Color(0.45f, 0.95f, 0.70f);
        public static readonly Color Spray = new Color(1.00f, 0.62f, 0.30f);
        public static readonly Color Dust = new Color(0.86f, 0.80f, 0.70f);
        public static readonly Color RangeFan = new Color(1.00f, 0.66f, 0.28f);
        public static readonly Color RangeBoulder = new Color(0.98f, 0.45f, 0.42f);
        public static readonly Color RangeMin = new Color(0.30f, 0.33f, 0.42f);
        public static readonly Color GhostOk = new Color(0.45f, 0.92f, 0.40f);
        public static readonly Color GhostBad = new Color(0.98f, 0.35f, 0.32f);
        public static readonly Color Gold = new Color(1f, 0.80f, 0.20f);

        public static Color SpeciesColor(DinoKind k)
        {
            switch (k)
            {
                case DinoKind.Velociraptor: return Raptor;
                case DinoKind.Ankylosaurus: return new Color(0.48f, 0.60f, 0.80f);
                case DinoKind.Dilophosaurus: return Dilo;
                default: return TRex;
            }
        }

        /// <summary>Instance one of Art Dev's static meshes: keep the FBX root's own rotation and scale (axis conversion), shrink by factor.</summary>
        public static GameObject Model(GameObject prefab, Transform parent, float factor, Vector3 localPos, float yaw = 0f)
        {
            var holder = new GameObject(prefab.name).transform;
            holder.SetParent(parent, false);
            holder.localPosition = localPos;
            holder.localEulerAngles = new Vector3(0, yaw, 0);
            var m = Object.Instantiate(prefab, holder, false);
            m.name = "Mesh";
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = prefab.transform.localRotation;
            m.transform.localScale = prefab.transform.localScale * factor;
            foreach (var c in m.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            return holder.gameObject;
        }

        static Material _base;
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();

        static Mesh _cube, _sphere, _cylinder;

        /// <summary>
        /// Primitive meshes are passed in (serialized from the scene) so parts are built without
        /// GameObject.CreatePrimitive, which adds colliders; the physics module is stripped from the WebGL build.
        /// </summary>
        public static void Init(Material baseMaterial, Mesh cube = null, Mesh sphere = null, Mesh cylinder = null)
        {
            _base = baseMaterial; Cache.Clear();
            _cube = cube; _sphere = sphere; _cylinder = cylinder;
        }

        static Mesh MeshFor(PrimitiveType t)
        {
            switch (t)
            {
                case PrimitiveType.Cube: return _cube;
                case PrimitiveType.Sphere: return _sphere;
                case PrimitiveType.Cylinder: return _cylinder;
                default: return null;
            }
        }

        public static Material Mat(Color c)
        {
            Material m;
            if (Cache.TryGetValue(c, out m) && m != null) return m;
            m = new Material(_base) { color = c };
            Cache[c] = m;
            return m;
        }

        public static GameObject Part(PrimitiveType type, Transform parent, Color c, Vector3 localPos, Vector3 scale, Vector3 euler = default(Vector3))
        {
            GameObject go;
            var mesh = MeshFor(type);
            if (mesh != null)
            {
                go = new GameObject(type.ToString());
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>();
            }
            else
            {
                // editor/test fallback only (physics exists there)
                go = GameObject.CreatePrimitive(type);
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.transform.localEulerAngles = euler;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Mat(c);
            return go;
        }

        public static Vector3 World(int milliX, int milliY, float y = 0f)
        {
            return new Vector3(milliX / 1000f, y, milliY / 1000f);
        }

        public static Vector3 TileCenter(int x, int y, float h = 0f) { return new Vector3(x + 0.5f, h, y + 0.5f); }
    }

    /// <summary>Builds one merged mesh of axis-aligned boxes per colour (cheap for WebGL).</summary>
    public sealed class BoxBatch
    {
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector3> _n = new List<Vector3>();
        readonly List<int> _t = new List<int>();

        Quaternion _rot = Quaternion.identity;
        Vector3 _pivot;

        /// <summary>Add a box rotated by rot around its own centre.</summary>
        public void Add(Vector3 center, Vector3 size, Quaternion rot)
        {
            _rot = rot; _pivot = center;
            Add(center, size);
            _rot = Quaternion.identity;
        }

        public void Add(Vector3 center, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            AddFace(center, new Vector3(0, h.y, 0), new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z), Vector3.up);
            AddFace(center, new Vector3(0, 0, -h.z), new Vector3(h.x, 0, 0), new Vector3(0, h.y, 0), Vector3.back);
            AddFace(center, new Vector3(0, 0, h.z), new Vector3(-h.x, 0, 0), new Vector3(0, h.y, 0), Vector3.forward);
            AddFace(center, new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z), new Vector3(0, h.y, 0), Vector3.right);
            AddFace(center, new Vector3(-h.x, 0, 0), new Vector3(0, 0, -h.z), new Vector3(0, h.y, 0), Vector3.left);
        }

        void AddFace(Vector3 c, Vector3 off, Vector3 u, Vector3 v, Vector3 n)
        {
            int i = _v.Count;
            Vector3 f = c + off;
            _v.Add(R(f - u - v)); _v.Add(R(f - u + v)); _v.Add(R(f + u + v)); _v.Add(R(f + u - v));
            var rn = _rot * n;
            for (int k = 0; k < 4; k++) _n.Add(rn);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2); _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

        Vector3 R(Vector3 p) { return _rot == Quaternion.identity ? p : _pivot + _rot * (p - _pivot); }

        public GameObject Build(string name, Transform parent, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name };
            mesh.indexFormat = _v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(_v); mesh.SetNormals(_n); mesh.SetTriangles(_t, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Toy.Mat(c);
            return go;
        }
    }
}
