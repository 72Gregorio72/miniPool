using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Water ; and lava $: a liquid tile fills its floor's cell one floor high (FloorStep) above its felt. The same liquid on the
// floor right under it takes that cell's felt away (BuildSheet), so stacked tiles are one deep pool and only the top one
// shows a surface. On a pocket (ground 'O', a "sotto" line) it fills the hole instead: a still disc just under the felt. A liquid next to open felt on its floor spreads over it like in Minecraft: thinner and thinner layers,
// FlowReach tiles at most, flowing away from the source (they carry the balls). PoolPhysics: lava kills, water drags.
public static partial class LevelBuilder
{
    public const char Water = ';', Lava = '$';
    public static bool IsLiquid(char c) => c is Water or Lava;
    public const int FlowReach = 5;          // tiles a liquid spreads over open felt
    public const float FlowTop = 0.8f;       // the first flowing layer: this much of a floor high, then thinner each tile

    /// <summary>A liquid volume on one cell: from bottom to top, flow = the current's velocity (zero in a still source).</summary>
    public class Liquid
    {
        public char c;
        public float bottom, top;
        public Vector3 flow;
        public Pocket pocket; // fills this pocket (a liquid tile on an 'O'): under the felt, doesn't spread
    }

    // how far under the felt a pocket's liquid stands (the jaws and the rim show above it)
    const float PocketLiquidDrop = 0.07f;

    /// <summary>Makes cam render the depth texture the liquids read (foam, glow, deep color); without it they show only the deep color.</summary>
    public static void LiquidDepth(Camera cam) => UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).requiresDepthTexture = true;

    static readonly Dictionary<char, Material> liquidMats = new();

    // Resources/Liquid.shader; colors and widths are its properties (tune them there or here)
    static Material LiquidMat(char c)
    {
        if (liquidMats.TryGetValue(c, out var m) && m) return m;
        m = new Material(Resources.Load<Shader>("Liquid")) { name = c == Lava ? "Lava" : "Water", renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent };
        if (c == Lava)
        {
            m.SetFloat("_Lava", 1);
            m.SetFloat("_ZWrite", 1);
            m.SetColor("_Shallow", new Color(1f, 0.72f, 0.25f)); // hot swirls
            m.SetColor("_Deep", new Color(0.98f, 0.36f, 0.06f));  // base orange
            m.SetColor("_Foam", new Color(1f, 0.95f, 0.6f));      // glowing rim
            m.SetFloat("_FoamWidth", 0.1f);
            m.SetFloat("_Scale", 1.6f);
            m.SetFloat("_Speed", 0.6f);
        }
        return liquidMats[c] = m;
    }

    static void BuildLiquids(Level main)
    {
        var all = main.liquids;
        void Add(Vector2Int k, Liquid l) { if (!all.TryGetValue(k, out var list)) all[k] = list = new(); list.Add(l); }
        // a pocket on felt height y full of liquid c
        bool FillsPocket(Vector2Int k, char c, float y) => all.TryGetValue(k, out var list) && list.Any(o => o.pocket != null && o.c == c && Mathf.Abs(o.top + PocketLiquidDrop - y) < 1e-3f);
        foreach (var s in main.sheets)
        {
            int w = s.tiles.GetLength(0), h = s.tiles.GetLength(1);
            // open felt on this floor: plain felt (or a ball on it), with room above (no table on the floor right over it)
            bool Open(Vector2Int n) => At(s.tiles, n) is var t && (t == '.' || IsObject(t)) && At(s.ground, n) is var g && (g == '.' || IsObject(g))
                && !main.sheets.Any(o => o.floor == s.floor + 1 && !IsVoid(At(o.ground, n)));
            var dist = new Dictionary<Vector2Int, (int d, char c)>();
            var queue = new Queue<Vector2Int>();
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                {
                    var k = new Vector2Int(x, z);
                    if (!IsLiquid(At(s.tiles, k))) continue;
                    if (s.pockets.FirstOrDefault(o => o.cell == k) is { } hole) // a liquid pocket: still, from the pocket's bottom to just under the felt
                    {
                        float py = s.BaseY(k);
                        Add(k, new Liquid { c = At(s.tiles, k), bottom = py - PocketDepth, top = py - PocketLiquidDrop, pocket = hole });
                        continue;
                    }
                    dist[k] = (0, At(s.tiles, k));
                    queue.Enqueue(k);
                }
            while (queue.Count > 0) // breadth first: every open cell gets its distance from the nearest source
            {
                var k = queue.Dequeue();
                var (d, c) = dist[k];
                if (d == FlowReach) continue;
                foreach (var dn in Dirs)
                    if (!dist.ContainsKey(k + dn) && Open(k + dn)) { dist[k + dn] = (d + 1, c); queue.Enqueue(k + dn); }
            }
            foreach (var (k, (d, c)) in dist)
            {
                float y = s.BaseY(k);
                // it flows toward the farther layers, the dry felt past the last one and a pocket full of it (it pours in)
                var flow = Vector3.zero;
                foreach (var dn in Dirs)
                    if (dist.TryGetValue(k + dn, out var o) ? o.d > d : Open(k + dn) || FillsPocket(k + dn, c, y)) flow += new Vector3(dn.x, 0, dn.y);
                Add(k, new Liquid { c = c, bottom = y, top = y + (d == 0 ? FloorStep : FloorStep * FlowTop * (FlowReach + 1 - d) / FlowReach),
                    flow = flow.normalized * PoolPhysics.FlowSpeed });
            }
        }

        // look: a top only where the same liquid isn't right over it, sides where the neighbor is lower (hidden inside a pool's walls);
        // one quad each, the stylized look is all in Resources/Liquid.shader (uv1.x = how deep it is there)
        var meshes = new Dictionary<char, (List<Vector3> v, List<Vector2> depth, List<int> tri)>();
        const float sink = 0.005f; // under the rim's felt
        void Quad(char c, Vector3[] q, Vector3 facing, float depth, float fall = 0) // fall = 1: a falling sheet (the pattern runs down)
        {
            if (!meshes.TryGetValue(c, out var m)) meshes[c] = m = (new(), new(), new());
            if (Vector3.Dot(Vector3.Cross(q[1] - q[0], q[2] - q[0]), facing) < 0) System.Array.Reverse(q);
            int s0 = m.v.Count;
            m.v.AddRange(q);
            for (int i = 0; i < 4; i++) m.depth.Add(new Vector2(depth, fall));
            m.tri.AddRange(new[] { s0, s0 + 1, s0 + 2, s0, s0 + 2, s0 + 3 });
        }
        void Tri(char c, Vector3 a, Vector3 b, Vector3 d, float depth) // facing up
        {
            if (!meshes.TryGetValue(c, out var m)) meshes[c] = m = (new(), new(), new());
            if (Vector3.Cross(b - a, d - a).y < 0) (b, d) = (d, b);
            int s0 = m.v.Count;
            m.v.AddRange(new[] { a, b, d });
            for (int i = 0; i < 3; i++) m.depth.Add(new Vector2(depth, 0));
            m.tri.AddRange(new[] { s0, s0 + 1, s0 + 2 });
        }
        // a stream pouring into a pocket: a sheet over the whole opening between the jaws, at the stream's height (t0) out to the
        // hole's edge, then down to the surface (y1) inside it; uv1.y = how far it has fallen (the shader's pattern runs down there)
        void Pour(char c, Pocket pk, float t0, float y1)
        {
            if (!meshes.TryGetValue(c, out var m)) meshes[c] = m = (new(), new(), new());
            var q = pk.funnel;
            // the two corners farthest from the hole are the mouth (CCW order: i, i + 1), the other two run into the hole
            int i = Enumerable.Range(0, 4).OrderByDescending(n => (q[n] - pk.center).sqrMagnitude + (q[(n + 1) % 4] - pk.center).sqrMagnitude).First();
            Vector2 f0 = q[i], f1 = q[(i + 1) % 4], b1 = q[(i + 2) % 4], b0 = q[(i + 3) % 4];
            // and past the hole's center everything is in the hole (the funnel's back corners are just inside the cup's wall)
            Vector2 mouth = (f0 + f1) / 2, axis = ((b0 + b1) / 2 - mouth).normalized;
            float mid = Vector2.Dot(pk.center - mouth, axis);
            const int rows = 12, cols = 10;
            int s0 = m.v.Count;
            for (int r = 0; r <= rows; r++)
                for (int k = 0; k <= cols; k++)
                {
                    float u = r / (float)rows, v = k / (float)cols;
                    var h = Vector2.Lerp(Vector2.Lerp(f0, b0, u), Vector2.Lerp(f1, b1, u), v);
                    float fall = Mathf.SmoothStep(0, 1, Mathf.Max(pk.radius - (h - pk.center).magnitude, Vector2.Dot(h - mouth, axis) - mid) / 0.2f); // the felt ledges beside the hole stay covered
                    m.v.Add(new Vector3(h.x, Mathf.Lerp(t0 - 3 * sink, y1, fall), h.y)); // under the stream's own top where they overlap (no z-fight)
                    m.depth.Add(new Vector2(PocketDepth, fall));
                }
            for (int r = 0; r < rows; r++)
                for (int k = 0; k < cols; k++)
                {
                    int a = s0 + r * (cols + 1) + k, b = a + cols + 1;
                    m.tri.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }
        // the liquid pocket a stream on cell k pours into: beside it (side / open hole) or diagonal (corner pocket, nothing liquid beside)
        (Pocket pk, Liquid l, Vector2Int dn) PourInto(Vector2Int k, Liquid src)
        {
            foreach (var dn in Dirs.Concat(Diags))
            {
                if (dn.x != 0 && dn.y != 0 && (all.ContainsKey(k + new Vector2Int(dn.x, 0)) || all.ContainsKey(k + new Vector2Int(0, dn.y)))) continue;
                if (all.TryGetValue(k + dn, out var nb) && nb.FirstOrDefault(o => o.pocket?.funnel != null && o.c == src.c && Mathf.Abs(o.top + PocketLiquidDrop - src.bottom) < 1e-3f) is { } l)
                    return (l.pocket, l, dn);
            }
            return default;
        }
        foreach (var (k, list) in all)
            foreach (var l in list)
            {
                if (l.pocket is { } pk)
                {
                    // a disc over the hole: the cup walls, jaws and felt around it hide the rest (foam / glow where they meet it)
                    const int n = 16;
                    for (int i = 0; i < n; i++)
                    {
                        float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n, r = pk.radius + 0.05f;
                        Vector3 c0 = new(pk.center.x, l.top, pk.center.y);
                        Tri(l.c, c0, c0 + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r, c0 + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r, l.top - l.bottom);
                    }
                    continue;
                }
                float top = l.top - sink, floor = l.bottom; // down to the bottom of the pool: the same liquid under it has no felt
                while (list.Any(o => o.c == l.c && Mathf.Abs(o.top - floor) < 1e-3f)) floor -= FloorStep;
                var into = PourInto(k, l);
                if (into.pk != null) Pour(l.c, into.pk, l.top, into.l.top);
                bool cornerPour = into.pk != null && into.dn.x != 0 && into.dn.y != 0;
                if (cornerPour && !list.Any(o => o.c == l.c && Mathf.Abs(o.bottom - l.top) < 1e-3f))
                {
                    // the square's corner toward a corner pocket is inside the opening: cut it along the mouth between the jaws
                    Vector2 g = into.dn, kk = (Vector2)k + g * 0.5f;
                    var poly = new List<Vector2> { kk - new Vector2(g.x * CornerMouth, 0), kk - new Vector2(g.x, 0), kk - g, kk - new Vector2(0, g.y), kk - new Vector2(0, g.y * CornerMouth) };
                    for (int i = 1; i + 1 < poly.Count; i++)
                        Tri(l.c, new Vector3(poly[0].x, top, poly[0].y), new Vector3(poly[i].x, top, poly[i].y), new Vector3(poly[i + 1].x, top, poly[i + 1].y), top - floor);
                }
                else if (!list.Any(o => o.c == l.c && Mathf.Abs(o.bottom - l.top) < 1e-3f))
                    Quad(l.c, new[] { new Vector3(k.x - 0.5f, top, k.y - 0.5f), new Vector3(k.x + 0.5f, top, k.y - 0.5f), new Vector3(k.x + 0.5f, top, k.y + 0.5f), new Vector3(k.x - 0.5f, top, k.y + 0.5f) }, Vector3.up, top - floor);
                foreach (var dn in Dirs)
                {
                    if (into.pk != null && dn == into.dn) continue; // it pours in there (Pour)
                    if (cornerPour && (dn == new Vector2Int(into.dn.x, 0) || dn == new Vector2Int(0, into.dn.y))) continue; // under the jaws, and its end would stand in the opening
                    float from = l.bottom;
                    if (all.TryGetValue(k + dn, out var nb))
                        foreach (var o in nb)
                            if (Mathf.Abs(o.bottom - l.bottom) < 1e-3f) from = Mathf.Max(from, o.top - sink);
                    if (from >= top) continue;
                    Vector2 e = (Vector2)k + (Vector2)dn * 0.5f, along = new Vector2(-dn.y, dn.x) * 0.5f;
                    Vector2 a = e + along, b = e - along;
                    Quad(l.c, new[] { new Vector3(a.x, from, a.y), new Vector3(a.x, top, a.y), new Vector3(b.x, top, b.y), new Vector3(b.x, from, b.y) }, new Vector3(dn.x, 0, dn.y), top - floor);
                }
            }
        foreach (var (c, m) in meshes)
        {
            var mesh = new Mesh { name = c == Lava ? "Lava" : "Water", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(m.v);
            mesh.SetUVs(1, m.depth);
            mesh.SetTriangles(m.tri, 0);
            mesh.RecalculateBounds();
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(main.root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = LiquidMat(c);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        // the shader reads the depth behind the surface (foam, glow, deep color): the game camera has to make it
        if (meshes.Count > 0 && Camera.main) LiquidDepth(Camera.main);
    }
}
