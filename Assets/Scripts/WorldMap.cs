using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The world select map on the menu table's felt (the sea): continents in low parchment relief from coarse (longitude,
/// latitude) outlines, a compass rose, the tour's route. Each world is a tournament in a city (Worlds.Theme.city).
/// </summary>
public static class WorldMap
{
    public const float LandHeight = 0.05f; // relief of the continents over the felt

    // (lon, lat) outlines, a few points each: low poly on purpose. Antarctica, Baltic, Black and Caspian seas left out.
    public static readonly Vector2[][] Land =
    {
        // North and Central America
        P(-165, 68, -157, 71, -140, 70, -120, 74, -95, 72, -80, 70, -65, 62, -55, 52, -66, 44, -76, 36, -81, 30, -80, 25, -84, 30, -90, 29,
          -97, 26, -97, 21, -91, 19, -87, 21, -88, 15, -83, 9, -78, 8, -85, 11, -92, 15, -105, 20, -110, 24, -117, 32, -124, 40, -124, 48,
          -135, 58, -150, 60, -160, 58, -165, 62),
        // Greenland
        P(-45, 60, -22, 70, -18, 80, -40, 83, -65, 81, -58, 75, -52, 68),
        // Iceland
        P(-24, 64, -14, 64, -14, 66, -22, 66.5),
        // Cuba
        P(-85, 21.9, -80, 23.1, -74.2, 20.2, -77.5, 19.9, -81, 22),
        // South America
        P(-77, 8, -60, 10, -50, 0, -35, -5, -38, -14, -41, -22, -48, -26, -58, -38, -65, -42, -68, -55, -73, -50, -74, -40, -71, -30,
          -70, -18, -76, -14, -81, -5, -80, 1),
        // Great Britain, Ireland
        P(-5.5, 50, 1.5, 51, 1.7, 53, -1.5, 55.5, -2, 57.7, -5, 58.6, -6, 56.5, -4.8, 54.8, -3, 53.5, -4.8, 52, -3, 51.5),
        P(-10, 52, -6, 52, -6, 55, -8, 55.3, -10, 54),
        // Eurasia
        P(-9, 37, -9, 43, -2, 43.5, -1.5, 46.5, -4.5, 48.5, -1, 49.5, 2, 51, 5, 53.5, 8.5, 55, 8, 57.5, 5, 58.5, 5, 62, 13, 67, 20, 70,
          28, 71, 40, 67, 60, 69, 70, 73, 80, 73, 100, 77, 115, 73, 130, 71, 140, 72, 160, 70, 180, 68, 180, 65, 178, 62, 165, 60, 163, 56,
          156, 51, 155, 57, 142, 59, 137, 54, 141, 48, 135, 43, 129, 41, 129, 35, 126, 35, 126, 38, 122, 40, 119, 38, 122, 31, 120, 26,
          114, 22, 108, 21, 106, 17, 109, 12, 105, 9, 100, 13, 103, 1, 98, 8, 98, 16, 94, 18, 91, 22, 87, 21, 80, 15, 77, 8, 73, 17,
          72, 21, 67, 24, 59, 22.5, 55, 17, 52, 16, 45, 13, 43, 13, 39, 21, 35, 28, 34.5, 31.5, 35.5, 33, 36, 36.5, 30, 36.3, 27, 37,
          26.5, 39.5, 26, 40.5, 23, 40.5, 24, 38, 22, 36.5, 21, 38.5, 20, 40, 19.5, 42, 14, 45.5, 13, 44, 16, 41.5, 18.5, 40, 16, 38,
          15.5, 40, 12, 42, 9, 44, 4, 43, 3, 42, 0, 39, -2, 37, -6, 36),
        // Japan
        P(130, 31, 131, 34, 136, 36, 140, 40, 140, 45.5, 145.5, 43.5, 142, 42, 141.5, 38, 140.5, 35, 137, 34.5, 135, 33.5, 132, 33),
        // Sumatra, Borneo, New Guinea
        P(95, 5.5, 99, 3, 106, -3, 105.8, -6, 101, -3, 96, 3),
        P(109, 1, 114, 4.5, 119, 6, 118, 1, 116, -4, 111, -3, 109, -1),
        P(131, -1, 141, -2.5, 150, -10, 143, -9, 138, -8, 133, -4),
        // Africa, Madagascar
        P(-17, 21, -17, 15, -15, 11, -8, 4.5, -2, 5, 5, 6, 9, 4, 9.5, 1, 12, -5, 13, -12, 12, -17, 15, -27, 18, -34, 20, -35, 26, -34,
          32, -29, 35, -24, 40, -15, 40, -10, 39, -5, 42, 0, 51, 11, 43, 12, 39, 18, 35, 24, 32, 30, 29, 31, 20, 32, 19, 30, 11, 33,
          10, 37, 3, 36.8, -2, 35.5, -6, 36, -10, 30, -13, 27),
        P(44, -25, 47, -25, 50, -15, 49, -12, 44, -17),
        // Australia, New Zealand
        P(114, -22, 114, -34, 118, -35, 125, -32, 131, -31.5, 138, -35, 141, -38, 147, -38, 150, -37, 153, -30, 153, -25, 146, -19,
          142, -11, 141, -17, 136, -12, 131, -11, 126, -14, 122, -18),
        P(172, -34, 178, -38, 175, -41, 171, -46, 167, -46, 172, -40),
    };

    static Vector2[] P(params double[] v) => Enumerable.Range(0, v.Length / 2).Select(i => new Vector2((float)v[2 * i], (float)v[2 * i + 1])).ToArray();

    /// <summary>Where (lon, lat) falls on the regulation menu table (PoolTable.txt, felt from 0.5 to 17.5 × 0.5 to 9.5), north = far side.</summary>
    public static Vector3 Project(Vector2 lonLat) => new(9 + (lonLat.x - 5) / 21f, 0, 5 + (lonLat.y - 17) / 16f);

    /// <summary>The outlines on the table (x, z), rounded with two Chaikin passes, counter-clockwise.</summary>
    public static Vector2[][] Outlines() => Land.Select(outline =>
    {
        var pts = Smooth(outline, 2).Select(p => { var q = Project(p); return new Vector2(q.x, q.z); }).ToArray();
        if (Area(pts) < 0) System.Array.Reverse(pts);
        return pts;
    }).ToArray();

    // Chaikin corner cutting: each edge keeps its 1/4 and 3/4 points, so coasts come out rounded
    static Vector2[] Smooth(Vector2[] p, int times)
    {
        for (int k = 0; k < times; k++)
        {
            var q = new Vector2[p.Length * 2];
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Length];
                q[2 * i] = Vector2.Lerp(a, b, 0.25f);
                q[2 * i + 1] = Vector2.Lerp(a, b, 0.75f);
            }
            p = q;
        }
        return p;
    }

    // pedestal under each tournament ball (the world's felt on top, its wood around), the tour's dashed flight arcs
    const float PedestalTop = LandHeight + 0.07f, PedestalRadius = 0.36f, DashStep = 0.2f, DashLength = 0.11f;
    static readonly Color Parchment = new(0.95f, 0.87f, 0.68f), Gold = new(1f, 0.78f, 0.3f);
    static readonly Vector2 CompassAt = new(-28, -36); // South Atlantic

    /// <summary>Where tournament `w`'s ball rests: on top of its pedestal over the city (add the ball's radius × scale).</summary>
    public static Vector3 Pin(int w) => Project(Worlds.ThemeOf(w).city) + Vector3.up * PedestalTop;

    static Mesh land; // extruded once per session

    /// <summary>
    /// The world map on the felt (the sea), child of `parent`: continents inlaid as a low parchment relief, a compass rose,
    /// one pedestal per tournament in its world's colors and the tour's route, city to city in world order, as dashed arcs
    /// in the air: gold up to world `reached` (the last open one), dark after it.
    /// </summary>
    public static GameObject Build(Transform parent, Color felt, int reached)
    {
        var root = new GameObject("WorldMap").transform;
        root.SetParent(parent, false);
        if (!land) land = Extrude(Outlines(), LandHeight);
        Part(root, "Land", land, LevelBuilder.Mat("MapLand", Color.Lerp(felt, Parchment, 0.92f)), LevelBuilder.Mat("MapCoast", Color.Lerp(felt, Color.black, 0.45f)));
        Part(root, "Compass", Compass(Project(CompassAt), 0.75f), LevelBuilder.Mat("MapLand", Color.Lerp(felt, Parchment, 0.92f)), LevelBuilder.Mat("MapCoast", Color.Lerp(felt, Color.black, 0.45f)));
        var dark = LevelBuilder.Mat("MapRouteDark", Color.Lerp(felt, Color.black, 0.2f));
        var gold = LevelBuilder.Mat("MapRoute", Gold);
        for (int w = 0; w < Worlds.Themes.Length; w++)
        {
            var t = Worlds.ThemeOf(w);
            var stand = Part(root, "Pedestal", Prism(PedestalRadius, PedestalTop), LevelBuilder.Mat("MapPedestalTop", t.felt), LevelBuilder.Mat("MapPedestal", t.wood));
            stand.transform.localPosition = Project(t.city);
            if (w > 0) Route(root, Pin(w - 1), Pin(w), w <= reached ? gold : dark);
        }
        return root.gameObject;
    }

    // a flight arc of flat dashes from ball top to ball top, higher for longer hops; its shadow on the felt shows the height
    static void Route(Transform parent, Vector3 a, Vector3 b, Material mat)
    {
        a.y = b.y = PedestalTop + Ball.Radius * 2;
        float len = Vector3.Distance(a, b), h = Mathf.Min(0.07f * len, 0.5f);
        Vector3 At(float u) => Vector3.Lerp(a, b, u) + Vector3.up * (4 * h * u * (1 - u));
        float skip = 0.45f / len; // no dashes over the balls themselves
        int n = Mathf.FloorToInt((len + h) / DashStep);
        for (int i = 0; i <= n; i++)
        {
            float u = (float)i / n;
            if (u < skip || u > 1 - skip) continue;
            Vector3 p = At(u), dir = At(u + 0.01f) - At(u - 0.01f);
            var d = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(d.GetComponent<Collider>());
            d.name = "Dash";
            d.transform.SetParent(parent, false);
            d.transform.SetLocalPositionAndRotation(p, Quaternion.LookRotation(dir));
            d.transform.localScale = new Vector3(0.07f, 0.03f, DashLength);
            var r = d.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // shadows of crossing arcs read as more routes
        }
    }

    static GameObject Part(Transform parent, string name, Mesh mesh, Material top, Material side)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterials = new[] { top, side };
        return go;
    }

    // flat-shaded prisms: submesh 0 = the tops at `height`, submesh 1 = the sides from the felt up (none shared: faceted)
    static Mesh Extrude(Vector2[][] outlines, float height)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        List<int> tops = new(), sides = new();
        foreach (var pts in outlines)
        {
            int s0 = verts.Count;
            verts.AddRange(pts.Select(p => new Vector3(p.x, height, p.y)));
            normals.AddRange(pts.Select(_ => Vector3.up));
            var tri = Triangulate(pts);
            for (int i = 0; i < tri.Count; i += 3) tops.AddRange(new[] { s0 + tri[i], s0 + tri[i + 2], s0 + tri[i + 1] }); // clockwise seen from above = front face
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 p = pts[i], q = pts[(i + 1) % pts.Length];
                var n = new Vector3(q.y - p.y, 0, p.x - q.x).normalized; // outward of a counter-clockwise outline
                int k = verts.Count;
                verts.AddRange(new[] { new Vector3(p.x, 0, p.y), new Vector3(q.x, 0, q.y), new Vector3(q.x, height, q.y), new Vector3(p.x, height, p.y) });
                normals.AddRange(new[] { n, n, n, n });
                sides.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            }
        }
        var mesh = new Mesh { name = "WorldMap", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tops, 0);
        mesh.SetTriangles(sides, 1);
        mesh.RecalculateBounds();
        return mesh;
    }

    // octagon around the origin (8 sides, like every round thing in the game)
    static Mesh Prism(float r, float h) => Extrude(new[] { Enumerable.Range(0, 8).Select(i => (Vector2)(Quaternion.Euler(0, 0, 22.5f + 45 * i) * Vector2.right * r)).ToArray() }, h);

    // eight-point compass rose, each point split in a light and a dark half (submesh 0 / 1), lying just on the felt
    static Mesh Compass(Vector3 c, float r)
    {
        var verts = new List<Vector3>();
        List<int> light = new(), dark = new();
        for (int i = 0; i < 8; i++)
        {
            float a = i * 45 * Mathf.Deg2Rad, len = i % 2 == 0 ? r : r * 0.55f, side = len * 0.22f;
            var tip = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            var across = new Vector3(tip.z, 0, -tip.x);
            Vector3 y = Vector3.up * 0.006f, o = c + y;
            foreach (var (sgn, list) in new[] { (1f, light), (-1f, dark) })
            {
                int k = verts.Count;
                verts.AddRange(new[] { o, c + y + tip * len, c + y + across * side * sgn + tip * side });
                list.AddRange(sgn > 0 ? new[] { k, k + 1, k + 2 } : new[] { k, k + 2, k + 1 });
            }
        }
        var mesh = new Mesh { name = "Compass", subMeshCount = 2 };
        mesh.SetVertices(verts);
        mesh.SetNormals(verts.Select(_ => Vector3.up).ToList());
        mesh.SetTriangles(light, 0);
        mesh.SetTriangles(dark, 1);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// The menu camera (rotation rot, vertical fov, aspect) over the map: every tournament in frame, right of the world card
    /// (the left `cardLeft` of the screen, or the bottom `cardBottom` on an upright phone), nudged a little toward tournament `w` as it changes. Unchanged if it can't see the felt.
    /// shortcut: the framing is exact for a camera looking straight down, loose for a tilted one; fit the frustum if the prefab camera tilts a lot.
    /// </summary>
    public static (Vector3, Quaternion) CameraOn(int w, Vector3 pos, Quaternion rot, float fov = 60, float aspect = 16 / 9f, float cardLeft = 0.22f, float cardBottom = 0)
    {
        const float Margin = 0.9f, Nudge = 0.08f;
        var fwd = rot * Vector3.forward;
        if (fwd.y > -0.05f) return (pos, rot);
        Vector3 right = rot * Vector3.right, up = rot * Vector3.up;
        right.y = up.y = 0;
        right.Normalize();
        up.Normalize();
        var pins = Enumerable.Range(0, Worlds.Themes.Length).Select(i => Project(Worlds.Themes[i].city)).ToList();
        float x0 = pins.Min(p => Vector3.Dot(p, right)), x1 = pins.Max(p => Vector3.Dot(p, right));
        float z0 = pins.Min(p => Vector3.Dot(p, up)), z1 = pins.Max(p => Vector3.Dot(p, up));
        float tanV = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), tanH = tanV * aspect, usable = 2 - 2 * cardLeft - 0.08f, usableV = 1.8f - 2 * cardBottom;
        float dist = Mathf.Max((x1 - x0 + 2 * Margin) / (usable * tanH), (z1 - z0 + 2 * Margin) / (usableV * tanV));
        // the box's center lands in the middle of the part of the screen right of (or above) the card
        float cx = (x0 + x1) / 2 - Mathf.Max(0, cardLeft - 0.04f) * tanH * dist, cz = (z0 + z1) / 2 - cardBottom * tanV * dist;
        var ground = right * cx + up * cz + (pins[w % pins.Count] - (right * (x0 + x1) / 2 + up * cz)) * Nudge;
        ground.y = 0;
        return (ground - fwd * dist, rot);
    }

    /// <summary>Signed area (positive = counter-clockwise).</summary>
    public static float Area(IList<Vector2> p)
    {
        float a = 0;
        for (int i = 0; i < p.Count; i++) a += p[i].x * p[(i + 1) % p.Count].y - p[(i + 1) % p.Count].x * p[i].y;
        return a / 2;
    }

    /// <summary>Ear clipping of a simple counter-clockwise polygon: index triples, n - 2 triangles.</summary>
    public static List<int> Triangulate(IList<Vector2> p)
    {
        var idx = Enumerable.Range(0, p.Count).ToList();
        var tris = new List<int>();
        while (idx.Count > 3)
        {
            int ear = -1;
            for (int i = 0; i < idx.Count && ear < 0; i++)
            {
                Vector2 a = p[idx[(i + idx.Count - 1) % idx.Count]], b = p[idx[i]], c = p[idx[(i + 1) % idx.Count]];
                if (Cross(b - a, c - b) <= 0) continue; // reflex corner
                bool inside = false;
                foreach (int j in idx)
                    if (p[j] != a && p[j] != b && p[j] != c && Cross(b - a, p[j] - a) >= 0 && Cross(c - b, p[j] - b) >= 0 && Cross(a - c, p[j] - c) >= 0) { inside = true; break; }
                if (!inside) ear = i;
            }
            if (ear < 0) ear = 0; // a bad outline (self-crossing): clip anyway rather than loop forever (WorldMapTests catches it)
            tris.Add(idx[(ear + idx.Count - 1) % idx.Count]);
            tris.Add(idx[ear]);
            tris.Add(idx[(ear + 1) % idx.Count]);
            idx.RemoveAt(ear);
        }
        tris.AddRange(idx);
        return tris;
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
}
