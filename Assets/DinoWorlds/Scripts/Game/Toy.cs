using System.Collections.Generic;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>Placeholder toy palette and primitive helpers (Art Dev's pack replaces these later).</summary>
    public static class Toy
    {
        public static readonly Color Raptor = new Color(0.55f, 0.86f, 0.18f);      // lime
        public static readonly Color RaptorDark = new Color(0.33f, 0.58f, 0.10f);
        public static readonly Color Ankylo = new Color(0.44f, 0.50f, 0.58f);      // slate
        public static readonly Color AnkyloDark = new Color(0.28f, 0.32f, 0.39f);
        public static readonly Color Water = new Color(0.20f, 0.62f, 0.86f);
        public static readonly Color DeepWater = new Color(0.13f, 0.45f, 0.72f);
        public static readonly Color Sand = new Color(0.98f, 0.86f, 0.58f);
        public static readonly Color Grass = new Color(0.45f, 0.78f, 0.36f);
        public static readonly Color GrassAlt = new Color(0.40f, 0.72f, 0.33f);
        public static readonly Color Rock = new Color(0.62f, 0.58f, 0.55f);
        public static readonly Color Hedge = new Color(0.16f, 0.42f, 0.22f);
        public static readonly Color Spike = new Color(0.95f, 0.93f, 0.80f);
        public static readonly Color TowerStalk = new Color(0.96f, 0.92f, 0.82f);
        public static readonly Color TowerHead = new Color(0.90f, 0.27f, 0.25f);
        public static readonly Color Beak = new Color(1.00f, 0.72f, 0.15f);
        public static readonly Color Nest = new Color(0.62f, 0.42f, 0.25f);
        public static readonly Color HeartEgg = new Color(1.00f, 0.55f, 0.72f);
        public static readonly Color HeartGlow = new Color(1.00f, 0.85f, 0.30f);
        public static readonly Color Craft = new Color(0.97f, 0.55f, 0.20f);
        public static readonly Color Slot = new Color(1.00f, 0.97f, 0.88f);
        public static readonly Color SlotSelected = new Color(1.00f, 0.84f, 0.10f);
        public static readonly Color Rubble = new Color(0.50f, 0.45f, 0.42f);
        public static readonly Color Eye = new Color(0.08f, 0.08f, 0.10f);
        public static readonly Color BarBack = new Color(0.12f, 0.12f, 0.14f);
        public static readonly Color BarGood = new Color(0.30f, 0.90f, 0.35f);
        public static readonly Color BarEnemy = new Color(0.98f, 0.35f, 0.30f);
        public static readonly Color Range = new Color(1.00f, 0.45f, 0.35f);
        public static readonly Color Spark = new Color(1.00f, 0.98f, 0.75f);

        static Material _base;
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();

        public static void Init(Material baseMaterial) { _base = baseMaterial; Cache.Clear(); }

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
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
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
            _v.Add(f - u - v); _v.Add(f - u + v); _v.Add(f + u + v); _v.Add(f + u - v);
            for (int k = 0; k < 4; k++) _n.Add(n);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2); _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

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
