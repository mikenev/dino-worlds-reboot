using System.Collections.Generic;
using UnityEngine;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Simple code-built battle VFX (Art Dev's pack has none): peck darts, dino spit, fan spray, lobbed boulders,
    /// impact puffs and expanding splash rings. Pooled; purely visual, driven by sim events.
    /// </summary>
    public sealed class Fx
    {
        enum Kind : byte { Dart, Spit, Spray, Boulder, Spark, Ring, Puff }

        struct Item
        {
            public GameObject Go; public Kind K; public Vector3 A, B; public float T, Dur, Arc, Size;
            public System.Action<Vector3> OnArrive;
        }

        readonly Transform _root;
        readonly List<Item> _live = new List<Item>();
        readonly Dictionary<int, Stack<GameObject>> _pool = new Dictionary<int, Stack<GameObject>>();
        const int MaxLive = 160;

        public Fx(Transform root) { _root = root; }

        public int Live { get { return _live.Count; } }

        GameObject Get(Kind k, Color c)
        {
            Stack<GameObject> st;
            if (!_pool.TryGetValue((int)k, out st)) { st = new Stack<GameObject>(); _pool[(int)k] = st; }
            GameObject go = st.Count > 0 ? st.Pop() : Toy.Part(k == Kind.Ring ? PrimitiveType.Cylinder : PrimitiveType.Sphere, _root, c, Vector3.zero, Vector3.one * 0.2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = Toy.Mat(c);
            go.SetActive(true);
            return go;
        }

        void Add(Kind k, Color c, Vector3 a, Vector3 b, float dur, float arc, float size, System.Action<Vector3> onArrive = null)
        {
            if (_live.Count >= MaxLive) return;
            var go = Get(k, c);
            go.transform.position = a;
            _live.Add(new Item { Go = go, K = k, A = a, B = b, T = 0, Dur = Mathf.Max(0.02f, dur), Arc = arc, Size = size, OnArrive = onArrive });
        }

        public void Dart(Vector3 a, Vector3 b, float dur, System.Action<Vector3> onArrive) { Add(Kind.Dart, Toy.Beak, a, b, dur, 0.4f, 0.16f, onArrive); }
        public void Spit(Vector3 a, Vector3 b, float dur) { Add(Kind.Spit, Toy.Spit, a, b, dur, 0.9f, 0.2f); }
        public void Spark(Vector3 p, float speed, float size = 0.6f) { Add(Kind.Spark, Toy.Spark, p, p, 0.18f / speed, 0, size); }
        public void Ring(Vector3 p, float radius, Color c, float dur) { Add(Kind.Ring, c, p, p, dur, 0, radius); }
        public void Puff(Vector3 p, Color c, float size, float dur) { Add(Kind.Puff, c, p, p, Mathf.Max(0.12f, dur * 0.8f), 0, size); }

        /// <summary>A fan of droplets from the nozzle into the splash circle.</summary>
        public void Spray(Vector3 a, Vector3 b, float splash, float dur)
        {
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 1.0472f + 0.3f;
                float r = splash * (i % 2 == 0 ? 0.35f : 0.75f);
                var to = b + new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                Add(Kind.Spray, Toy.Spray, a, to, dur * (0.85f + 0.05f * i), 0.5f, 0.13f);
            }
            Add(Kind.Ring, Toy.Spray, b, b, dur * 1.6f, 0, splash);
        }

        /// <summary>A slow, high lob that lands exactly when the sim's boulder lands (flight time passed in by the caller).</summary>
        public void Boulder(Vector3 a, Vector3 b, float dur) { Add(Kind.Boulder, Toy.BoulderGrey, a, b, dur, 2.6f, 0.36f); }

        public void Update(float dt)
        {
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                var s = _live[i];
                s.T += dt;
                float k = Mathf.Clamp01(s.T / s.Dur);
                var tr = s.Go.transform;
                switch (s.K)
                {
                    case Kind.Spark:
                        tr.position = s.A; tr.localScale = Vector3.one * (0.15f + s.Size * k);
                        break;
                    case Kind.Puff:
                        tr.position = s.A + Vector3.up * 0.3f * k; tr.localScale = Vector3.one * (s.Size * (0.4f + 0.8f * k)) * (1f - 0.6f * k);
                        break;
                    case Kind.Ring:
                        float d = s.Size * 2f * (0.3f + 0.7f * k);
                        tr.position = s.A + Vector3.up * 0.06f; tr.localScale = new Vector3(d, 0.01f, d);
                        break;
                    default:
                        tr.position = Vector3.Lerp(s.A, s.B, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * s.Arc;
                        float sz = s.Size * (s.K == Kind.Boulder ? 1f : 1f - 0.3f * k);
                        tr.localScale = Vector3.one * sz;
                        break;
                }
                if (k >= 1f)
                {
                    if (s.OnArrive != null) s.OnArrive(s.B);
                    if (s.K == Kind.Spit) Puff(s.B, Toy.Spit, 0.35f, s.Dur);
                    if (s.K == Kind.Boulder) Puff(s.B, Toy.Dust, 0.7f, 0.4f);
                    s.Go.SetActive(false);
                    _pool[(int)s.K].Push(s.Go);
                    _live.RemoveAt(i);
                }
                else _live[i] = s;
            }
        }

        public void Clear()
        {
            foreach (var s in _live) { if (s.Go != null) { s.Go.SetActive(false); _pool[(int)s.K].Push(s.Go); } }
            _live.Clear();
        }
    }
}
