using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Water ; and lava $: a liquid tile fills its floor's cell one floor high (FloorStep) above its felt. The same liquid on the
// floor right under it takes that cell's felt away (BuildSheet), so stacked tiles are one deep pool and only the top one
// shows a surface. A liquid next to open felt on its floor spreads over it like in Minecraft: thinner and thinner layers,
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
    }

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
                // it flows toward the farther layers and the dry felt past the last one
                var flow = Vector3.zero;
                foreach (var dn in Dirs)
                    if (dist.TryGetValue(k + dn, out var o) ? o.d > d : Open(k + dn)) flow += new Vector3(dn.x, 0, dn.y);
                Add(k, new Liquid { c = c, bottom = y, top = y + (d == 0 ? FloorStep : FloorStep * FlowTop * (FlowReach + 1 - d) / FlowReach),
                    flow = flow.normalized * PoolPhysics.FlowSpeed });
            }
        }

        // look: a top only where the same liquid isn't right over it, sides where the neighbor is lower (hidden inside a pool's walls);
        // one quad each, the stylized look is all in Resources/Liquid.shader (uv1.x = how deep it is there)
        var meshes = new Dictionary<char, (List<Vector3> v, List<Vector2> depth, List<int> tri)>();
        const float sink = 0.005f; // under the rim's felt
        void Quad(char c, Vector3[] q, Vector3 facing, float depth)
        {
            if (!meshes.TryGetValue(c, out var m)) meshes[c] = m = (new(), new(), new());
            if (Vector3.Dot(Vector3.Cross(q[1] - q[0], q[2] - q[0]), facing) < 0) System.Array.Reverse(q);
            int s0 = m.v.Count;
            m.v.AddRange(q);
            for (int i = 0; i < 4; i++) m.depth.Add(new Vector2(depth, 0));
            m.tri.AddRange(new[] { s0, s0 + 1, s0 + 2, s0, s0 + 2, s0 + 3 });
        }
        foreach (var (k, list) in all)
            foreach (var l in list)
            {
                float top = l.top - sink, floor = l.bottom; // down to the bottom of the pool: the same liquid under it has no felt
                while (list.Any(o => o.c == l.c && Mathf.Abs(o.top - floor) < 1e-3f)) floor -= FloorStep;
                if (!list.Any(o => o.c == l.c && Mathf.Abs(o.bottom - l.top) < 1e-3f))
                    Quad(l.c, new[] { new Vector3(k.x - 0.5f, top, k.y - 0.5f), new Vector3(k.x + 0.5f, top, k.y - 0.5f), new Vector3(k.x + 0.5f, top, k.y + 0.5f), new Vector3(k.x - 0.5f, top, k.y + 0.5f) }, Vector3.up, top - floor);
                foreach (var dn in Dirs)
                {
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
