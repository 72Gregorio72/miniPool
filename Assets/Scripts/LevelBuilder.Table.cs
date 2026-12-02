using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Table geometry: felt, rails, cushions and pockets, generated from the tile grid as seamless meshes.
// Each pocket defines an "opening" (funnel between the jaws + round hole); rails, felt and physics are all cut by
// the same openings, so the pieces always line up.
public static partial class LevelBuilder
{
    public const float RailHeight = 0.38f, CushionHeight = 0.32f, CushionDepth = 0.2f, FloorThickness = 0.2f;
    // the pocket's black bottom sits just above the apron (top at -FloorThickness), else the apron's wood shows in the hole
    const float PocketDepth = FloorThickness - 0.01f, PocketRim = 0.1f;

    // Regulation pockets (WPA, ball = 0.5): side mouth 5"–5.125" ≈ 2.3 balls, jaws 14° off square (104° facing);
    // corner mouth 4.5"–4.625" ≈ 2 balls (CornerMouth·√2 between the nose points), jaws 38° off the rail (142° facing).
    const float SideMouthHalf = 0.57f, SideJawDeg = 14f, SideHoleDepth = 0.52f, SideHoleRadius = 0.47f;
    const float CornerMouth = 0.71f, CornerJawDeg = 38f, CornerHoleOffset = 0.25f, CornerHoleRadius = 0.47f;
    const float OpenHoleRadius = 0.45f, FunnelFront = 0.3f, FunnelLength = 0.8f;
    // how far into each rail tile beside the pocket the Blender pocket reaches (make_models.py SIDE_ARM / CORNER_ARM)
    const float SideArm = 0.25f, CornerArm = 0.8f;
    // ice / sand slab on the felt (their modules and the felt of a pocket or diagonal rail inside an ice / sand field)
    const float SlabHeight = 0.053f;

    public class Wall
    {
        public Vector2[] pts; // convex, counter-clockwise, x/z
        public Rect bounds;
        public float height = RailHeight; // balls flying higher than this pass over it (moving walls change it)
        public float bottom = float.NegativeInfinity; // balls whose top is below this pass under it (a module on a bridge's deck)
        public float kick;                // bumper: extra speed it gives on every hit
    }

    public class Pocket
    {
        public Vector2Int cell;
        public Vector2 center;
        public float radius;
        public List<Vector2> funnel; // the opening between the jaws (null: a plain hole in the felt), for a liquid pouring in
    }

    class Opening
    {
        public Pocket pk;
        public List<Vector2> circle, funnel, funnelWood; // funnel = null: plain hole in the felt
        public readonly List<Nose> jaws = new();
        public Vector2Int dir;      // side pocket: toward the felt; corner pocket: toward the felt diagonal
        public bool corner;
        public bool modeled; // drawn by the Blender pocket (the pocket tile + the near part of both rail tiles beside it)
        // rail tiles beside a modeled pocket: the generated rail keeps only the part where Dot(x - p, n) >= 0
        public readonly List<(Vector2Int tile, Vector2 p, Vector2 n)> clips = new();
    }

    // a cushion nose segment; n points from the felt into the rail; y = felt height under it
    struct Nose
    {
        public Vector2 a, b, n;
        public float y;
        public Vector2? backB; // a jaw: its rail-side end at b, on the hole's edge (the end is cut flush with the hole)
    }

    static readonly Vector2Int[] Dirs = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
    static readonly Vector2Int[] Diags = { new(1, 1), new(1, -1), new(-1, 1), new(-1, -1) };

    static void BuildTable(Level lv)
    {
        var t = lv.ground; // the table under the modules
        int w = t.GetLength(0), h = t.GetLength(1);
        var openings = new List<Opening>();
        for (int x = 0; x < w; x++)
            for (int z = 0; z < h; z++)
                if (At(t, new Vector2Int(x, z)) == 'O')
                {
                    var op = MakeOpening(t, new Vector2Int(x, z));
                    float py = lv.BaseY(op.pk.cell);
                    for (int j = 0; j < op.jaws.Count; j++) { var n = op.jaws[j]; n.y = py; op.jaws[j] = n; }
                    op.pk.funnel = op.funnel;
                    openings.Add(op);
                    lv.pockets.Add(op.pk);
                }
        foreach (var op in openings)
        {
            PocketModel(lv, op);
            if (!op.modeled)
                Visual("PocketBottom", PrimitiveType.Cylinder, new Vector3(op.pk.center.x, lv.BaseY(op.pk.cell) - PocketDepth, op.pk.center.y),
                    new Vector3(op.pk.radius * 2, 0.02f, op.pk.radius * 2), Quaternion.identity, Color.black, lv.root);
        }
        var zones = new HashSet<Vector2Int>(openings.Where(o => o.modeled).Select(o => o.pk.cell));
        var clips = openings.SelectMany(o => o.clips).ToLookup(k => k.tile, k => (k.p, k.n));

        var felt = new MeshBuilder();
        var slabs = new Dictionary<char, MeshBuilder> { ['I'] = new(), ['M'] = new() };
        var rubber = new MeshBuilder();
        var wood = new MeshBuilder();
        var liner = new MeshBuilder();
        var rim = new MeshBuilder(); // black pocket rims on the rails
        var inlay = new MeshBuilder(); // sight diamonds on the rail tops
        var noses = new List<Nose>();
        var woodTops = new List<(TPoly p, float y, float skirt)>();

        // cushion nose a->b (n into the rail), minus the pocket openings and the parts the Blender pockets draw
        void AddNose(Vector2 a, Vector2 b, Vector2 n, float y, Vector2Int cell)
        {
            var keep = new List<Vector2> { new(0, 1) };
            foreach (var (p, cn) in clips[cell])
            {
                float da = Vector2.Dot(a - p, cn), db = Vector2.Dot(b - p, cn);
                if (da < 0 && db < 0) keep.Clear();
                else if (da < 0) keep = Cut(keep, new Vector2(0, da / (da - db)));
                else if (db < 0) keep = Cut(keep, new Vector2(da / (da - db), 1));
            }
            foreach (var o in openings)
            {
                if (o.funnel != null) keep = Cut(keep, Poly.Inside(a, b, o.funnel));
                keep = Cut(keep, Poly.Inside(a, b, o.circle));
            }
            foreach (var k in keep) noses.Add(new Nose { a = Vector2.Lerp(a, b, k.x), b = Vector2.Lerp(a, b, k.y), n = n, y = y });
        }

        for (int x = 0; x < w; x++)
            for (int z = 0; z < h; z++)
            {
                var cell = new Vector2Int(x, z);
                char c = At(t, cell);
                if (IsVoid(c)) continue;
                if (c == Ramp) { RampMesh(lv, cell, felt); RampWalls(lv, cell); continue; }
                float y = lv.BaseY(cell);
                var op = openings.FirstOrDefault(o => o.pk.cell == cell);
                bool diag = c == DiagRail, halfFelt = c == DiagFelt;
                var g = diag || halfFelt ? DiagDir(lv, cell) : Vector2.zero; // diagonal rail: unit vector toward its rail corner (diagonal felt: its felt corner)
                if (halfFelt) lv.hollowDiags[cell] = g; // the half away from g is empty
                // a diagonal rail with no felt in front: an outer corner, nothing on its felt half (wood to the diagonal, no cushion)
                bool hollow = diag && !Dirs.Any(d => Vector2.Dot(d, g) < 0 && FeltToward(lv, cell, d));
                if (hollow) lv.hollowDiags[cell] = g;
                bool rail = c == '#' || diag || (op != null && op.funnel != null);
                // outer side: nothing there, or the neighbor is lower somewhere along this edge (a step down)
                Edge Side(Vector2Int d) => IsVoid(At(t, cell + d)) || EmptyEdge(lv, cell + d, -d) || EdgeMinY(lv, cell, d) < y - 1e-3f ? Edge.Outer : Edge.Internal;

                // felt everywhere on the table (hidden under the rails), with the holes cut out; a diagonal rail only has its felt
                // half, extended under the cushion up to the wood face (the cushion overhangs, the felt must show beneath it)
                var feltSquare = Poly.Square(cell, Side);
                var feltPieces = hollow ? new List<TPoly>() : new List<TPoly> { diag ? Poly.Clip(feltSquare, cell + g * CushionDepth, -g, Edge.Internal) : halfFelt ? Poly.Clip(feltSquare, cell, g, Edge.Outer) : feltSquare };
                foreach (var o in openings) feltPieces = Poly.Subtract(feltPieces, o.circle, Edge.Hole);
                // a pocket or diagonal rail in an ice / sand field shows that surface, not felt
                // shortcut: only the look, the physics there stays felt; add a real surface if levels need it
                char surface = c == 'O' || diag || halfFelt ? SlabAround(lv, cell) : '.';
                var surf = surface == '.' ? felt : slabs[surface];
                float fy = surface == '.' ? y : y + SlabHeight;
                foreach (var p in feltPieces)
                {
                    surf.Top(p, fy);
                    EdgeWalls(p, Edge.Outer, rail && !diag ? null : surf, lv.SkirtY(cell), fy);
                    EdgeWalls(p, Edge.Hole, liner, y - PocketDepth, fy);
                    // a rail's wood is pulled back under its cushion: where the cushion reaches the table's side, close that
                    // strip of the side from the skirt up (else a slit shows, as tall as the whole column)
                    if (c != '#') continue;
                    foreach (var d in Dirs.Where(d => FeltToward(lv, cell, d) && Mathf.Abs(lv.BaseY(cell + d) - y) < 1e-3f))
                        for (int i = 0; i < p.pts.Count; i++)
                        {
                            if (p.tags[i] != Edge.Outer) continue;
                            Vector2 a = p.pts[i], b = p.pts[(i + 1) % p.pts.Count];
                            float lim = 0.5f - CushionDepth, da = Vector2.Dot(a - cell, d) - lim, db = Vector2.Dot(b - cell, d) - lim;
                            if (da < 0 && db < 0) continue;
                            if (da < 0) a = Vector2.Lerp(a, b, da / (da - db));
                            else if (db < 0) b = Vector2.Lerp(a, b, da / (da - db));
                            surf.Wall(a, b, lv.SkirtY(cell), fy);
                        }
                }
                if (!rail)
                {
                    StepWalls(lv, cell, y);
                    continue;
                }

                // physics: the tile (the rail half for a diagonal) minus every opening
                var square = Poly.Square(cell, _ => Edge.Internal);
                var solid = new List<TPoly> { diag ? Poly.Clip(square, cell, g, Edge.Internal) : square };
                foreach (var o in openings)
                {
                    if (o.funnel != null) solid = Poly.Subtract(solid, o.funnel, Edge.Internal);
                    solid = Poly.Subtract(solid, o.circle, Edge.Internal);
                }
                foreach (var p in solid)
                {
                    var pts = p.pts.ToArray();
                    lv.walls.Add(new Wall { pts = pts, bounds = Rect.MinMaxRect(pts.Min(q => q.x), pts.Min(q => q.y), pts.Max(q => q.x), pts.Max(q => q.y)), height = y + RailHeight });
                }
                if (zones.Contains(cell)) continue; // a Blender pocket draws this rail tile

                // wood: pulled back by the cushion depth from the felt (on the same floor) and from the jaws
                var top = Poly.Square(cell, Side);
                foreach (var (p, cn) in clips[cell]) top = Poly.Clip(top, p, cn, Edge.Internal); // the rest is a Blender pocket
                if (diag) top = hollow ? Poly.Clip(top, cell, g, Edge.Outer) : Poly.Clip(top, cell + g * CushionDepth, g, Edge.WoodFace);
                // a diagonal rail only borders felt on its rail-side edges
                var feltSides = Dirs.Where(d => FeltToward(lv, cell, d) && (!diag || Vector2.Dot(d, g) > 0) && Mathf.Abs(lv.BaseY(cell + d) - y) < 1e-3f).ToList();
                foreach (var d in feltSides) top = Poly.Clip(top, (Vector2)cell + (Vector2)d * (0.5f - CushionDepth), -(Vector2)d, Edge.WoodFace);
                var woodPieces = top.IsEmpty ? new List<TPoly>() : new List<TPoly> { top };
                foreach (var o in openings)
                {
                    if (o.funnelWood != null) woodPieces = Poly.Subtract(woodPieces, o.funnelWood, Edge.WoodFace);
                    woodPieces = Poly.Subtract(woodPieces, o.circle, Edge.Hole);
                }
                foreach (var p in woodPieces) woodTops.Add((p, y, lv.SkirtY(cell)));

                // sight diamond on a straight rail every 2 tiles (even coordinate along it), none right beside a pocket
                if (!diag && op == null && feltSides.Count == 1)
                {
                    Vector2 dv = feltSides[0], along = new(-dv.y, dv.x);
                    bool even = (dv.x != 0 ? cell.y : cell.x) % 2 == 0;
                    bool byPocket = Dirs.Concat(Diags).Any(n => At(t, cell + n) == 'O');
                    if (even && !byPocket)
                    {
                        var m = (Vector2)cell - dv * (CushionDepth / 2);
                        float dy = y + RailHeight + 0.004f;
                        inlay.Face(new[] { V(m + dv * 0.09f, dy), V(m + along * 0.045f, dy), V(m - dv * 0.09f, dy), V(m - along * 0.045f, dy) }, Vector3.up);
                    }
                }

                // cushion noses along the felt-facing sides (and the diagonal)
                foreach (var d in feltSides)
                {
                    Vector2 dv = d, along = new(-dv.y, dv.x);
                    var a = (Vector2)cell + dv * 0.5f - along * 0.5f;
                    AddNose(a, a + along, -dv, y, cell);
                }
                if (diag && !hollow)
                {
                    var half = new Vector2(-g.y, g.x) * Mathf.Sqrt(0.5f); // center to the corners on the diagonal
                    AddNose((Vector2)cell - half, (Vector2)cell + half, g, y, cell);
                }
            }

        foreach (var o in openings) // the generated jaws, where there's no Blender pocket
            if (!o.modeled) noses.AddRange(o.jaws);
        var cushionTops = new List<(List<Vector2> pts, float y)>();
        Cushions(noses, rubber, rim, cushionTops);

        // wood never covers a cushion: the mitered corner of two cushions reaches into the rail tile beside them.
        // Around each hole the rail is capped by a black pocket rim (like the leather/plastic facing of a real pocket).
        var rims = openings.Select(o => Poly.Circle(o.pk.center, o.pk.radius + PocketRim)).ToList();
        void RailPiece(MeshBuilder mb, TPoly p, float y, float skirt)
        {
            mb.Top(p, y + RailHeight);
            EdgeWalls(p, Edge.Outer, mb, skirt, y + RailHeight);
            EdgeWalls(p, Edge.WoodFace, mb, y, y + RailHeight);
            EdgeWalls(p, Edge.Hole, liner, y - PocketDepth, y + RailHeight);
        }
        foreach (var (p0, y, skirt) in woodTops)
        {
            var pieces = new List<TPoly> { p0 };
            foreach (var ct in cushionTops)
                if (Mathf.Abs(ct.y - y) < 1e-3f) pieces = Poly.Subtract(pieces, ct.pts, Edge.WoodFace);
            foreach (var r in rims)
            {
                foreach (var p in pieces)
                {
                    var k = Poly.Keep(p, r, Edge.Internal);
                    if (!k.IsEmpty) RailPiece(rim, k, y, skirt);
                }
                pieces = Poly.Subtract(pieces, r, Edge.Internal);
            }
            foreach (var p in pieces) RailPiece(wood, p, y, skirt);
        }

        felt.Build("Felt", Mat(Felt), lv.root);
        slabs['I'].Build("IceFelt", Mat("Ice", IceColor), lv.root);
        slabs['M'].Build("SandFelt", Mat("Sand", SandColor), lv.root);
        rubber.Build("Cushions", Mat(CushionColor), lv.root);
        wood.Build("Rails", Mat(Wood), lv.root);
        liner.Build("PocketLiners", Mat(new Color(0.02f, 0.02f, 0.02f)), lv.root);
        rim.Build("PocketRims", Mat(new Color(0.07f, 0.07f, 0.07f)), lv.root);
        inlay.Build("Diamonds", Mat(new Color(0.95f, 0.92f, 0.82f)), lv.root);
    }

    // A pocket whose two rail tiles beside it are plain rails (felt only in front, same height) is a Blender model
    // (Blender/make_models.py: wood, cushions, jaws, black rim and cup, built to exact size). It draws the pocket tile and
    // the part of the two rail tiles the jaws reach (SideArm / CornerArm); the rest of those tiles stays generated, so two
    // pockets one rail tile apart both fit. Other pockets (steps, diagonal rails beside them) are generated. Physics and
    // felt are always generated.
    static void PocketModel(Level lv, Opening op)
    {
        if (op.funnel == null) return;
        var t = lv.ground;
        var c = op.pk.cell;
        float y = lv.BaseY(c);
        Vector2Int g = op.dir, u = new(-g.y, g.x);
        if (!op.corner && Mathf.Abs(lv.BaseY(c + g) - y) > 1e-3f) return;
        // each arm: the rail tile, the side its felt is on, the way along the rail away from the pocket
        var arms = op.corner
            ? new[] { (c + new Vector2Int(g.x, 0), new Vector2Int(0, g.y), new Vector2Int(g.x, 0)), (c + new Vector2Int(0, g.y), new Vector2Int(g.x, 0), new Vector2Int(0, g.y)) }
            : new[] { (c + u, g, u), (c - u, g, -u) };
        foreach (var (a, f, _) in arms)
            if (At(t, a) != '#' || Mathf.Abs(lv.BaseY(a) - y) > 1e-3f || Mathf.Abs(lv.BaseY(a + f) - y) > 1e-3f
                || Dirs.Any(d => FeltToward(lv, a, d) != (d == f))) return;
        var prefab = Resources.Load<GameObject>(op.corner ? "Models/PocketCorner" : "Models/PocketSide");
        if (!prefab) return;
        var model = Object.Instantiate(prefab, lv.root, false);
        model.name = prefab.name;
        // the model's felt side is +z (corner: felt diagonal +x +z)
        var rot = Quaternion.LookRotation(new Vector3(g.x, 0, g.y)) * (op.corner ? Quaternion.Euler(0, -45, 0) : Quaternion.identity);
        model.transform.SetPositionAndRotation(new Vector3(c.x, y, c.y), rot);
        foreach (var r in model.GetComponentsInChildren<Renderer>())
            r.sharedMaterials = r.sharedMaterials.Select(m => m && Palette.TryGetValue(m.name, out var col) ? Mat(m.name, col) : m).ToArray();
        float reach = op.corner ? CornerArm : SideArm;
        foreach (var (a, _, along) in arms)
            op.clips.Add((a, (Vector2)a - (Vector2)along * (0.5f - reach), along));
        op.modeled = true;
    }

    // diagonal rail: unit vector from its center toward the rail corner (angle 0 = far-right corner, multiples of 90)
    static Vector2 DiagDir(Level lv, Vector2Int cell)
    {
        var d = AngleDir(Mathf.Round(lv.AngleAt(cell) / 90) * 90 + 45);
        return new Vector2(d.x, d.z);
    }

    // the neighbor in direction d shows felt along the shared edge (a diagonal rail only on its felt half)
    // (a block or fan standing there covers the felt: the rail meets it flush, no cushion and no gap)
    static bool FeltToward(Level lv, Vector2Int cell, Vector2Int d)
    {
        char n = At(lv.ground, cell + d);
        if (At(lv.tiles, cell + d) is Block or WindFan) return false;
        return IsFloor(n) || (n == DiagRail && Vector2.Dot(d, DiagDir(lv, cell + d)) > 0) || (n == DiagFelt && !EmptyEdge(lv, cell + d, -d));
    }

    // the edge of cell n in direction d is on the empty half of a diagonal felt
    static bool EmptyEdge(Level lv, Vector2Int n, Vector2Int d) => At(lv.ground, n) == DiagFelt && Vector2.Dot(d, DiagDir(lv, n)) < 0;

    // the surface a pocket or diagonal rail sits in: ice / sand when most of its felt neighbors on its floor are, else felt
    static char SlabAround(Level lv, Vector2Int cell)
    {
        var n = Dirs.Concat(Diags).Where(d => IsFloor(At(lv.ground, cell + d)) && At(lv.ground, cell + d) != DiagRail).Select(d => At(lv.tiles, cell + d)).ToList();
        var best = n.Where(c => c is 'I' or 'M').GroupBy(c => c).OrderByDescending(g => g.Count()).FirstOrDefault();
        return best != null && best.Count() * 2 > n.Count ? best.Key : '.';
    }

    // lowest point of the neighbor's surface along the edge shared with `cell` in direction d
    static float EdgeMinY(Level lv, Vector2Int cell, Vector2Int d)
    {
        Vector2 mid = (Vector2)cell + (Vector2)d * 0.5f, along = new Vector2(-d.y, d.x) * 0.5f;
        return Mathf.Min(lv.SurfaceY(cell + d, mid - along), lv.SurfaceY(cell + d, mid + along));
    }

    // physics of a step down: a thin wall along each edge of this flat cell that has a lower neighbor. A ball down there
    // bounces off it; a ball rolling off the top doesn't touch it (its height is well below the top, see the drop in PoolPhysics).
    static void StepWalls(Level lv, Vector2Int cell, float y)
    {
        foreach (var d in Dirs)
        {
            if (IsVoid(At(lv.ground, cell + d)) || EdgeMinY(lv, cell, d) >= y - 1e-3f) continue;
            Vector2 dv = d, along = new(-dv.y, dv.x), mid = (Vector2)cell + dv * 0.5f;
            var pts = Poly.CCW(new List<Vector2> { mid - along * 0.5f, mid + along * 0.5f, mid + along * 0.5f - dv * 0.06f, mid - along * 0.5f - dv * 0.06f }).ToArray();
            lv.walls.Add(new Wall { pts = pts, bounds = Rect.MinMaxRect(pts.Min(q => q.x), pts.Min(q => q.y), pts.Max(q => q.x), pts.Max(q => q.y)), height = y - FloorStep * 0.6f });
        }
    }

    // physics of a ramp's sides and back: a thin wall along the part of each edge where the ramp stands at least half a
    // floor above its neighbor. A ball down there bounces off it (the low half of a side is a small step: it climbs);
    // a ball on the ramp is above the wall's top and rolls off freely.
    static void RampWalls(Level lv, Vector2Int cell)
    {
        foreach (var d in Dirs)
        {
            if (IsVoid(At(lv.ground, cell + d))) continue;
            Vector2 dv = d, along = new Vector2(-dv.y, dv.x) * 0.5f, mid = (Vector2)cell + dv * 0.5f;
            Vector2 a = mid - along, b = mid + along;
            float na = lv.SurfaceY(cell + d, a), nb = lv.SurfaceY(cell + d, b);
            float da = lv.SurfaceY(cell, a) - na - FloorStep / 2, db = lv.SurfaceY(cell, b) - nb - FloorStep / 2; // >= 0: wall there
            if (da < 0 && db < 0) continue;
            if (da < 0) a = Vector2.Lerp(a, b, da / (da - db));
            else if (db < 0) b = Vector2.Lerp(a, b, da / (da - db));
            var pts = Poly.CCW(new List<Vector2> { a, b, b - dv * 0.06f, a - dv * 0.06f }).ToArray();
            lv.walls.Add(new Wall { pts = pts, bounds = Rect.MinMaxRect(pts.Min(q => q.x), pts.Min(q => q.y), pts.Max(q => q.x), pts.Max(q => q.y)), height = Mathf.Max(na, nb) + FloorStep * 0.4f });
        }
    }

    // ramp: sloped felt from its floor up one FloorStep toward its angle, with sides down to the table base where needed
    static void RampMesh(Level lv, Vector2Int cell, MeshBuilder felt)
    {
        Vector3 C(float dx, float dz) { var q = new Vector2(cell.x + dx, cell.y + dz); return V(q, lv.SurfaceY(cell, q)); }
        felt.Face(new[] { C(-0.5f, -0.5f), C(0.5f, -0.5f), C(0.5f, 0.5f), C(-0.5f, 0.5f) }, Vector3.up);
        foreach (var d in Dirs)
        {
            Vector2 dv = d, along = new Vector2(-dv.y, dv.x) * 0.5f, mid = (Vector2)cell + dv * 0.5f;
            Vector2 a = mid - along, b = mid + along;
            float ya = lv.SurfaceY(cell, a), yb = lv.SurfaceY(cell, b);
            bool open = IsVoid(At(lv.ground, cell + d)) || Mathf.Min(lv.SurfaceY(cell + d, a), lv.SurfaceY(cell + d, b)) < Mathf.Max(ya, yb) - 1e-3f;
            if (open) felt.Face(new[] { V(a, lv.SkirtY(cell)), V(a, ya), V(b, yb), V(b, lv.SkirtY(cell)) }, new Vector3(dv.x, 0, dv.y));
        }
    }

    static void EdgeWalls(TPoly p, Edge tag, MeshBuilder mb, float y0, float y1)
    {
        if (mb == null) return;
        for (int i = 0; i < p.pts.Count; i++)
            if (p.tags[i] == tag) mb.Wall(p.pts[i], p.pts[(i + 1) % p.pts.Count], y0, y1);
    }

    // removes the [t0, t1] range from a list of kept ranges
    static List<Vector2> Cut(List<Vector2> keep, Vector2 cut)
    {
        if (cut.x >= cut.y - 1e-6f) return keep;
        var res = new List<Vector2>();
        foreach (var k in keep)
        {
            if (cut.x > k.x + 1e-4f) res.Add(new Vector2(k.x, Mathf.Min(k.y, cut.x)));
            if (cut.y < k.y - 1e-4f) res.Add(new Vector2(Mathf.Max(k.x, cut.y), k.y));
        }
        return res.Where(k => k.y - k.x > 1e-4f).ToList();
    }

    static Opening MakeOpening(char[,] t, Vector2Int cell)
    {
        var op = new Opening { pk = new Pocket { cell = cell, center = cell, radius = OpenHoleRadius } };
        var feltDirs = Dirs.Where(d => IsFloor(At(t, cell + d))).ToList();
        var corner = Diags.FirstOrDefault(d => IsFloor(At(t, cell + d)));

        if (feltDirs.Count == 1) // side pocket
        {
            op.dir = feltDirs[0];
            Vector2 f = feltDirs[0], u = new(-f.y, f.x), nose = (Vector2)cell + f * 0.5f;
            Vector2 P(float across, float depth) => nose + u * across - f * depth;
            float tan = Mathf.Tan(SideJawDeg * Mathf.Deg2Rad);
            // a side where the felt in front stops at the pocket tile (a rail runs along it): no flared jaw, that rail's
            // cushion goes straight on beside the hole (like a corner jaw) and the funnel doesn't cut into that rail
            var ui = new Vector2Int(-feltDirs[0].y, feltDirs[0].x);
            bool Narrow(int s) => !IsFloor(At(t, cell + feltDirs[0] + ui * s));
            List<Vector2> Funnel(float extra, float straight)
            {
                Vector2 Front(int s) => Narrow(s) ? P(s * (0.5f + straight), 0) : P(s * (SideMouthHalf + extra + FunnelFront * tan), -FunnelFront);
                Vector2 Back(int s) => Narrow(s) ? P(s * (0.5f + straight), SideHoleDepth) : P(s * (SideMouthHalf + extra - FunnelLength * tan), FunnelLength);
                return Poly.CCW(new List<Vector2> { Front(-1), Front(1), Back(1), Back(-1) });
            }
            op.pk.center = P(0, SideHoleDepth);
            op.pk.radius = SideHoleRadius;
            op.funnel = Funnel(0, 0);
            op.funnelWood = Funnel(CushionDepth / Mathf.Cos(SideJawDeg * Mathf.Deg2Rad), CushionDepth);
            foreach (var s in new[] { -1, 1 })
                if (Narrow(s)) AddJaw(op, P(s * 0.5f, 0), -f);
                else AddJaw(op, P(s * SideMouthHalf, 0), (P(s * (SideMouthHalf - tan), 1) - P(s * SideMouthHalf, 0)).normalized);
        }
        else if (feltDirs.Count == 0 && corner != Vector2Int.zero) // corner pocket
        {
            op.dir = corner;
            op.corner = true;
            Vector2 g = corner, k = (Vector2)cell + g * 0.5f;
            float cos = Mathf.Cos(CornerJawDeg * Mathf.Deg2Rad), sin = Mathf.Sin(CornerJawDeg * Mathf.Deg2Rad);
            var mouthA = k + new Vector2(g.x * CornerMouth, 0);
            var mouthB = k + new Vector2(0, g.y * CornerMouth);
            var dirA = new Vector2(-g.x * cos, -g.y * sin);
            var dirB = new Vector2(-g.x * sin, -g.y * cos);
            op.pk.center = k - g * CornerHoleOffset;
            op.pk.radius = CornerHoleRadius;
            var mid = (mouthA + mouthB) / 2 - g * 0.3f; // a point inside the funnel
            Vector2 Out(Vector2 m, Vector2 dir) { var n = new Vector2(-dir.y, dir.x); return Vector2.Dot(n, mid - m) > 0 ? -n : n; }
            List<Vector2> Funnel(float offset)
            {
                Vector2 a = mouthA + Out(mouthA, dirA) * offset, b = mouthB + Out(mouthB, dirB) * offset;
                return Poly.CCW(new List<Vector2> { a - dirA * FunnelFront, b - dirB * FunnelFront, b + dirB * FunnelLength, a + dirA * FunnelLength });
            }
            op.funnel = Funnel(0);
            op.funnelWood = Funnel(CushionDepth);
            AddJaw(op, mouthA, dirA);
            AddJaw(op, mouthB, dirB);
        }
        op.circle = Poly.Circle(op.pk.center, op.pk.radius);
        return op;
    }

    // jaw cushion from the mouth point along `dir` until it reaches the hole
    static void AddJaw(Opening op, Vector2 mouth, Vector2 dir)
    {
        var oc = mouth - op.pk.center;
        float bq = Vector2.Dot(oc, dir), cq = oc.sqrMagnitude - op.pk.radius * op.pk.radius, disc = bq * bq - cq;
        float len = disc > 0 ? -bq - Mathf.Sqrt(disc) : -bq; // passing beside the hole (straight jaw): stop where it's closest
        var n = new Vector2(-dir.y, dir.x);
        if (Vector2.Dot(n, op.pk.center - mouth) > 0) n = -n; // away from the hole axis, into the rail
        // the back edge of the cushion, parallel to the nose, also stops where it enters the hole, or (corner jaws, it
        // passes beside the hole) where it gets closest to it, so no tooth of rail is left sticking out past the cushion
        var back = mouth + n * CushionDepth - op.pk.center;
        float bb = Vector2.Dot(back, dir), db = bb * bb - (back.sqrMagnitude - op.pk.radius * op.pk.radius);
        float tb = db > 0 ? -bb - Mathf.Sqrt(db) : -bb;
        Vector2? backB = tb > 0 ? mouth + n * CushionDepth + dir * tb : null;
        op.jaws.Add(new Nose { a = mouth, b = mouth + dir * len, n = n, backB = backB });
    }

    // Cushion cross-section is a right triangle: one leg against the rail, one leg on top, hypotenuse facing the table.
    // tops: each cushion's footprint (convex, counter-clockwise) and its felt height
    // ends: the black faces where a jaw meets the hole (the pocket facing covers the rubber's end)
    static void Cushions(List<Nose> noses, MeshBuilder mb, MeshBuilder ends, List<(List<Vector2> pts, float y)> tops)
    {
        foreach (var s in noses)
        {
            var dir = (s.b - s.a).normalized;
            var ia = Inner(noses, s, s.a, dir, out bool freeA);
            bool freeB = true;
            var ib = s.backB ?? Inner(noses, s, s.b, dir, out freeB);
            tops.Add((Poly.CCW(new List<Vector2> { s.a, s.b, ib, ia }), s.y));
            float top = s.y + CushionHeight;
            Vector3 A = V(s.a, top), B = V(s.b, top), Ai = V(ia, top), Bi = V(ib, top), A0 = V(ia, s.y), B0 = V(ib, s.y);
            var toFelt = new Vector3(-s.n.x, 0, -s.n.y);
            mb.Face(new[] { A, B, Bi, Ai }, Vector3.up);
            mb.Face(new[] { A, B, B0, A0 }, toFelt + Vector3.down);
            if (freeA) mb.Face(new[] { A, Ai, A0 }, V(-dir, 0));
            if (freeB) (s.backB != null ? ends : mb).Face(new[] { B, Bi, B0 }, V(dir, 0));
        }
    }

    static Vector3 V(Vector2 p, float y) => new(p.x, y, p.y);

    // inner (rail-side) end of a nose at endpoint p: mitered with a nose meeting it at an angle, square otherwise
    static Vector2 Inner(List<Nose> noses, Nose s, Vector2 p, Vector2 dir, out bool free)
    {
        free = true;
        foreach (var o in noses)
        {
            if (o.a == s.a && o.b == s.b) continue;
            if ((o.a - p).sqrMagnitude > 1e-6f && (o.b - p).sqrMagnitude > 1e-6f) continue;
            free = false;
            var odir = (o.b - o.a).normalized;
            if (Mathf.Abs(Poly.Cross(dir, odir)) > 1e-3f)
                return Poly.Intersect(p + s.n * CushionDepth, dir, p + o.n * CushionDepth, odir);
        }
        return p + s.n * CushionDepth;
    }
}
