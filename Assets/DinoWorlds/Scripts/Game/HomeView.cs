using System.Collections.Generic;
using UnityEngine;
using DinoWorlds.Sim;

namespace DinoWorlds.Game
{
    /// <summary>
    /// The home roost isle: Art Dev's build tiles under the grid and the home buildings on top (one cell = one 2 m tile = 1 world
    /// unit). Rebuilt only when the roost changes; selection and the move ghost are cheap frame outlines.
    /// </summary>
    public sealed class HomeView
    {
        public readonly Transform Root;
        readonly ArtKit _art;
        Transform _buildings;
        readonly Transform _select, _ghost;
        readonly MeshRenderer[] _ghostParts = new MeshRenderer[4];
        readonly Transform[] _selParts = new Transform[4];
        readonly Transform[] _ghostT = new Transform[4];
        ulong _builtFor;
        readonly Dictionary<int, Transform> _byId = new Dictionary<int, Transform>();
        float _pulse;

        public const float Margin = 4f;

        public HomeView(Transform parent, ArtKit art)
        {
            _art = art;
            Root = new GameObject("Home").transform;
            Root.SetParent(parent, false);
            int w = Roost.GridW, h = Roost.GridH;
            var deep = new BoxBatch(); var water = new BoxBatch(); var foam = new BoxBatch(); var sand = new BoxBatch(); var grass = new BoxBatch(); var grassAlt = new BoxBatch();
            deep.Add(new Vector3(w * 0.5f, -0.45f, h * 0.5f), new Vector3(w + 90, 0.2f, h + 90));
            int pad = 9;
            for (int y = -pad; y < h + pad; y++)
                for (int x = -pad; x < w + pad; x++)
                {
                    // rounded isle: distance from the grid rectangle
                    float dx = Mathf.Max(0, Mathf.Max(-x - 0.5f + 0.5f, x + 0.5f - w)), dy = Mathf.Max(0, Mathf.Max(-y - 0.5f + 0.5f, y + 0.5f - h));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    var c = new Vector3(x + 0.5f, 0, y + 0.5f);
                    if (d < 2.6f) ((x + y) % 2 == 0 ? grass : grassAlt).Add(c + new Vector3(0, -0.15f, 0), new Vector3(1, 0.3f, 1));
                    else if (d < 4.3f) sand.Add(c + new Vector3(0, -0.1f, 0), new Vector3(1, 0.2f, 1));
                    else if (d < 7.5f) { water.Add(c + new Vector3(0, -0.3f, 0), new Vector3(1, 0.1f, 1)); if (d < 5.3f) foam.Add(c + new Vector3(0, -0.24f, 0), new Vector3(1, 0.04f, 1)); }
                }
            deep.Build("DeepSea", Root, Toy.DeepWater);
            water.Build("Shallows", Root, Toy.Water);
            foam.Build("Foam", Root, Toy.Foam);
            sand.Build("Sand", Root, Toy.Sand);
            grass.Build("Grass", Root, Toy.Grass);
            grassAlt.Build("GrassAlt", Root, Toy.GrassAlt);

            // palms and bushes round the edge (fixed, cosmetic)
            var deco = new GameObject("Deco").transform; deco.SetParent(Root, false);
            Vector3[] palms = { new Vector3(-2.2f, 0.1f, 8.2f), new Vector3(3.5f, 0.1f, 9.3f), new Vector3(8.8f, 0.1f, 9.0f), new Vector3(12.0f, 0.1f, 6.8f), new Vector3(-2.6f, 0.1f, 2.5f), new Vector3(12.3f, 0.1f, 1.2f) };
            for (int i = 0; i < palms.Length; i++)
            {
                if (art.ShorePalm != null) Toy.Model(art.ShorePalm, deco, 0.42f, palms[i], i * 63f);
                else Toy.Part(PrimitiveType.Cylinder, deco, Toy.Trunk, palms[i] + Vector3.up, new Vector3(0.15f, 1f, 0.15f));
            }
            Vector3[] bushes = { new Vector3(-1.6f, 0.1f, 5.4f), new Vector3(11.4f, 0.1f, 4.0f), new Vector3(1.0f, 0.1f, -1.6f), new Vector3(7.5f, 0.1f, 8.4f) };
            for (int i = 0; i < bushes.Length; i++) if (art.ShoreBush != null) Toy.Model(art.ShoreBush, deco, 0.4f, bushes[i], i * 41f);
            if (art.ShoreRock != null) { Toy.Model(art.ShoreRock, deco, 0.4f, new Vector3(-3.4f, 0.05f, -1.0f), 20f); Toy.Model(art.ShoreRock, deco, 0.35f, new Vector3(13.2f, 0.05f, -1.5f), 140f); }

            var tiles = new GameObject("Tiles").transform; tiles.SetParent(Root, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = new Vector3(x + 0.5f, 0.005f, y + 0.5f);
                    if (art.HomeTile != null) Toy.Model(art.HomeTile, tiles, ArtKit.HomeScale, c);
                    else Toy.Part(PrimitiveType.Cube, tiles, new Color(0.86f, 0.93f, 0.88f), c + new Vector3(0, 0.02f, 0), new Vector3(0.9f, 0.05f, 0.9f));
                }

            _select = Frame("Selection", Toy.Gold, _selParts, null);
            _ghost = Frame("Ghost", Toy.GhostOk, _ghostT, _ghostParts);
            _select.gameObject.SetActive(false);
            _ghost.gameObject.SetActive(false);
        }

        Transform Frame(string name, Color c, Transform[] parts, MeshRenderer[] renderers)
        {
            var t = new GameObject(name).transform; t.SetParent(Root, false);
            for (int i = 0; i < 4; i++)
            {
                var p = Toy.Part(PrimitiveType.Cube, t, c, Vector3.zero, Vector3.one);
                parts[i] = p.transform;
                if (renderers != null) renderers[i] = p.GetComponent<MeshRenderer>();
            }
            return t;
        }

        static void Place(Transform[] parts, float x, float y, float w, float h, float lift)
        {
            const float th = 0.12f;
            parts[0].localPosition = new Vector3(x + w * 0.5f, lift, y); parts[0].localScale = new Vector3(w + th, 0.06f, th);
            parts[1].localPosition = new Vector3(x + w * 0.5f, lift, y + h); parts[1].localScale = new Vector3(w + th, 0.06f, th);
            parts[2].localPosition = new Vector3(x, lift, y + h * 0.5f); parts[2].localScale = new Vector3(th, 0.06f, h + th);
            parts[3].localPosition = new Vector3(x + w, lift, y + h * 0.5f); parts[3].localScale = new Vector3(th, 0.06f, h + th);
        }

        GameObject ModelFor(Building b)
        {
            switch (b.Kind)
            {
                case BuildingKind.RoostHeart: return _art.HomeHeart;
                case BuildingKind.Hatchery: return _art.Hatchery;
                case BuildingKind.AmberPit: return _art.AmberPit;
                case BuildingKind.Workshop: return _art.Workshop;
                default: return b.Id % 3 == 0 ? _art.NestEggs : b.Id % 3 == 1 ? _art.NestHatchling : _art.NestFlowers;
            }
        }

        /// <summary>Rebuild the buildings if the roost layout changed (id, kind, level, position all hash in).</summary>
        public void Sync(Roost roost)
        {
            ulong h = roost.Hash();
            if (h == _builtFor && _buildings != null) return;
            _builtFor = h;
            if (_buildings != null) Object.Destroy(_buildings.gameObject);
            _buildings = new GameObject("Buildings").transform;
            _buildings.SetParent(Root, false);
            _byId.Clear();
            foreach (var b in roost.Buildings)
            {
                var center = new Vector3(b.X + b.W * 0.5f, 0f, b.Y + b.H * 0.5f);
                var model = ModelFor(b);
                GameObject go;
                if (model != null) go = Toy.Model(model, _buildings, ArtKit.HomeScale, center);
                else
                {
                    go = new GameObject(b.Kind.ToString());
                    go.transform.SetParent(_buildings, false);
                    go.transform.localPosition = center;
                    Color c = b.Kind == BuildingKind.RoostHeart ? Toy.HeartEgg : b.Kind == BuildingKind.Hatchery ? Toy.Stone : b.Kind == BuildingKind.AmberPit ? Toy.Gold : b.Kind == BuildingKind.Workshop ? Toy.Trunk : Toy.Nest;
                    Toy.Part(PrimitiveType.Cube, go.transform, c, new Vector3(0, 0.4f, 0), new Vector3(b.W * 0.85f, 0.8f, b.H * 0.85f));
                }
                // levels read as a little height bump until per-level art exists
                float lv = 1f + 0.06f * (b.Level - 1);
                go.transform.localScale = new Vector3(1f, lv, 1f);
                _byId[b.Id] = go.transform;
            }
        }

        public void SetSelection(Building b)
        {
            bool on = b != null;
            if (_select.gameObject.activeSelf != on) _select.gameObject.SetActive(on);
            if (on) Place(_selParts, b.X, b.Y, b.W, b.H, 0.12f);
        }

        public void SetGhost(bool on, int x, int y, int w, int h, bool ok)
        {
            if (_ghost.gameObject.activeSelf != on) _ghost.gameObject.SetActive(on);
            if (!on) return;
            Place(_ghostT, x, y, w, h, 0.16f);
            var m = Toy.Mat(ok ? Toy.GhostOk : Toy.GhostBad);
            for (int i = 0; i < 4; i++) if (_ghostParts[i].sharedMaterial != m) _ghostParts[i].sharedMaterial = m;
        }

        public void Animate(float dt)
        {
            _pulse += dt;
            if (_select.gameObject.activeSelf) _select.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(_pulse * 3f)) * 0.06f, 0);
        }

        public Vector3 LabelPoint(Building b) { return new Vector3(b.X + b.W * 0.5f, b.Kind == BuildingKind.Nest ? 1.0f : 2.7f, b.Y + b.H * 0.5f); }
    }
}
