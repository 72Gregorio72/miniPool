using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Level modules: tiles with felt underneath and a special effect, applied by PoolPhysics when a ball's center is on them.
//   X spikes (the ball dies = off the table)   > < ^ V booster   J fan (jump)   P block (solid cube, whole tile)
//   S ramp (one floor up toward its angle)   T / Y blue / orange portal   I ice   M sand   W manhole (stops the ball)
//   K button (holds the gates G down)   G gate   L timed wall   % timed wall, opposite phase (down while L is up)   Q bumper   N conveyor belt   Z magnet
//   H moving platform (no table there: it shuttles along its angle over the empty cells ahead)
//   _ bridge (deck on its floor, felt BridgeClearance floors lower underneath: an underpass)   U wind fan (blows along its angle)
//   ! timed spikes (up and down like a timed wall)   & timed spikes, opposite phase
//   } / { vertical track piece (up / down): leads to the track piece on the same cell one floor up / down
//   @ saw (kills like spikes, rides its track)   = track piece: platforms and saws follow a chain of them (TrackPath)
//   ~ / ) vortex (bends a moving ball's path clockwise / counter-clockwise)   ( cannon (catches the ball and fires it in a fixed arc along its angle)
//   ? penguin (takes the ball that hits it and carries it to a random free cell of the penguin zone :)
//   | sand worm (sand; a ball reaching its center is swallowed and flown to another worm of its symbol)
// Look: one prefab per module in Resources/Modules (editable in Unity); without it, the procedural look below.
public static partial class LevelBuilder
{
    public const string ModuleChars = "X><^VJSTYIMWKGLQNZ_=@%!&}{~();$?:|"; // floor modules (felt under them)
    public const char Block = 'P', Ramp = 'S', PortalBlue = 'T', PortalOrange = 'Y', PlatformTile = 'H', Gate = 'G', TimedWall = 'L';
    public const char Bridge = '_', WindFan = 'U', Track = '=', Saw = '@', TimedWallInv = '%', TimedSpikes = '!', TimedSpikesInv = '&', TrackUp = '}', TrackDown = '{';
    public const char Vortex = '~', VortexCcw = ')', Cannon = '('; // ) = vortex turning the other way (same prefab, mirrored)
    public const char Penguin = '?', PenguinZone = ':'; // the zone's cells are where penguins drop the balls they take
    public const char Worm = '|'; // sand worm: linked by symbol like gates and buttons

    /// <summary>A track piece: flat (=, along its angle) or vertical (}, { = one floor up / down).</summary>
    public static bool IsTrack(char c) => c is Track or TrackUp or TrackDown;
    public const int BridgeClearance = 2; // old files: floors between a bridge's deck and the felt under it (ReadFloors)
    public const char DiagRail = '/'; // diagonal rail: rail half toward its angle + 45° (a rail, not a floor module)
    public const char DiagFelt = '\\'; // diagonal felt: felt half toward its angle + 45°, the other half empty (the ball falls there)
    public const float BlockHeight = 1f, BumperRadius = 0.3f, BumperHeight = 0.5f;
    public const float SawRadius = 0.35f, SawBladeHeight = 0.12f; // blade center above the felt (most of it sticks out)

    // booster chars; without an angle line in the file they point 0/90/180/270 degrees (clockwise from the far side, +z)
    public const string BoostChars = "^>V<";
    // tiles with an angle (file angle lines, R/Q in the editor); ramps, platforms and diagonal rails only use multiples of 90
    public const string OrientedChars = BoostChars + "STYNH/U=@(\\";

    // prefab name per module (Resources/Modules/<name>.prefab, made by MiniPool > Crea prefab moduli).
    // Pivot = the tile's felt point; the prefab is turned to the tile's angle. Physics stays in code (Module, PoolPhysics).
    public static readonly Dictionary<char, string> ModuleNames = new()
    {
        [Block] = "Block", ['X'] = "Spikes", ['J'] = "Fan", ['>'] = "Booster", ['<'] = "Booster", ['^'] = "Booster", ['V'] = "Booster",
        [PortalBlue] = "PortalBlue", [PortalOrange] = "PortalOrange", ['I'] = "Ice", ['M'] = "Sand", ['W'] = "Manhole", ['K'] = "Button",
        [Gate] = "Gate", [TimedWall] = "TimedWall", [TimedWallInv] = "TimedWallInv", ['Q'] = "Bumper", ['N'] = "Belt", ['Z'] = "Magnet", [PlatformTile] = "Platform",
        [Bridge] = "Bridge", [WindFan] = "WindFan", [Track] = "Track", [Saw] = "Saw",
        [TimedSpikes] = "TimedSpikes", [TimedSpikesInv] = "TimedSpikesInv", [TrackUp] = "TrackUp", [TrackDown] = "TrackDown",
        [Vortex] = "Vortex", [VortexCcw] = "Vortex", [Cannon] = "Cannon", [Penguin] = "Penguin", [PenguinZone] = "PenguinZone", [Worm] = "Worm",
    };

    public static Vector3 AngleDir(float deg) => Quaternion.Euler(0, deg, 0) * Vector3.forward;

    // A tile's angle int also carries one setting: degrees (0..359) + 360 × setting. In the file: "> x z <deg> <setting>".
    // Cannon: range in tiles (0 = its prefab's) + 100 × elevation in degrees (0 = the fixed-height arc, CannonSetting). Gate / button: color link (0 = red), a button lowers the gates of its color.
    public static int DegOf(int a) => (a % 360 + 360) % 360;
    public static int SettingOf(float a) => Mathf.Max(0, Mathf.FloorToInt(a / 360f + 1e-4f));
    public static int WithSetting(int a, int setting) => DegOf(a) + 360 * Mathf.Max(0, setting);
    /// <summary>The angle turned by `by` degrees, its setting kept.</summary>
    public static int Turned(int a, int by) => WithSetting(DegOf(a) + by, SettingOf(a));
    public static bool Linked(char c) => c is 'K' or Gate or Worm or Penguin or PenguinZone;
    /// <summary>Tiles whose angle int is stored: oriented ones and the linked gates / buttons.</summary>
    public static bool HasAngle(char c) => IsOriented(c) || Linked(c);
    // gate / button colors, in the order they are placed (no violet or green: those are the timed walls)
    public static readonly Color[] LinkColors = { new(0.95f, 0.2f, 0.22f), new(0.2f, 0.45f, 0.95f), new(0.98f, 0.82f, 0.15f), new(1f, 0.5f, 0.1f), new(0.2f, 0.85f, 0.95f), new(1f, 0.45f, 0.75f), new(0.95f, 0.95f, 0.95f) };
    public static readonly string[] LinkNames = { "rosso", "blu", "giallo", "arancione", "azzurro", "rosa", "bianco" };
    public static int LinkOf(float a) => Mathf.Min(SettingOf(a), LinkColors.Length - 1);
    public const int MinCannonRange = 1, MaxCannonRange = 12, MinCannonTilt = 15, MaxCannonTilt = 75, CannonTiltStep = 5;
    /// <summary>A cannon's setting: range (tiles) and barrel elevation (degrees, 0 = fixed-height arc).</summary>
    public static int CannonSetting(int range, int tilt) => range + 100 * tilt;
    /// <summary>Where a cannon's ball lands: tiles from its center along its angle (setting, else the prefab's / CannonRange).</summary>
    public static float CannonRangeOf(float a, CannonModule set) => SettingOf(a) % 100 > 0 ? SettingOf(a) % 100 : set ? set.range : PoolPhysics.CannonRange;
    /// <summary>A cannon's barrel elevation in degrees (0 = not set: fixed-height arc out of a PoolPhysics.CannonElevation barrel).</summary>
    public static int CannonTiltOf(float a) => SettingOf(a) / 100;

    // a wall whose height PoolPhysics changes: gates (down while a button is pressed) and timed walls
    public class Mover
    {
        public Wall wall;
        public Transform visual; // pivot on the felt
        public float floor; // felt height under it
        public Vector2Int cell;
        public int link; // gate: color of the buttons that lower it (LinkColors)
        public bool rose; // went up on the last UpdateMoving: lifts the balls standing on it
        public bool timed, inverted, up = true, shownUp = true; // inverted: timed wall that is down while the plain ones are up // shownUp: last state ShowMoving played a sound for
        public float period = PoolPhysics.TimedPeriod; // timed walls: seconds up, then as long down
    }

    // one module of a pile (Level.stacks): it stands on y, the top of the one below (the cell's base for the first)
    public class Layer
    {
        public char c;
        public float angle, y;
        public GameObject go;
        public Mover mover;  // a gate / timed wall: its top goes up and down, and what's on it with it
        public Wall wall;    // a solid's sides (block, bumper, wind fan)
        public Platform saw; // a saw on a pile spins where it is
        public float Top => mover != null ? (mover.up ? y + BlockHeight : y) : y + StackHeight(c);
    }

    public const int MaxStack = 4; // modules per cell
    public const float SpikesDown = 0.05f; // timed spikes' tips height scale when down

    // how tall a module is in a pile: what's put on it stands this much higher (0 = flat)
    public static float StackHeight(char c) => c is Block or WindFan or Gate or TimedWall or TimedWallInv ? BlockHeight : c == 'Q' ? BumperHeight : 0;

    // modules that go in a pile: the ones standing on the table, but not a track piece (tracks run flat)
    public static bool Stackable(char c) => OnTop(c) && !IsTrack(c);

    // surfaces a moving platform can carry on its pile (they ride with it): spikes, sand, ice
    public static bool RidesPlatform(char c) => c is 'X' or 'M' or 'I';

    // what a pile can stand on: a stackable module, or a platform (only RidesPlatform ones on it)
    public static bool PileBase(char c) => Stackable(c) || c == PlatformTile;

    // a module of a pile; a flat one or a solid rides what it stands on (its look follows a moving wall below)
    static Layer AddLayer(Level lv, char c, Vector3 pos, float angle, Layer below)
    {
        int walls = lv.walls.Count, movers = lv.movers.Count, plats = lv.platforms.Count;
        var l = new Layer { c = c, angle = angle, y = pos.y };
        l.go = Module(lv, c, pos, angle, below != null);
        if (lv.movers.Count > movers) l.mover = lv.movers[^1];
        else if (lv.walls.Count > walls) l.wall = lv.walls[^1];
        if (lv.platforms.Count > plats) l.saw = lv.platforms[^1];
        if (below?.go && l.go && l.mover == null && l.saw == null && below.c != Penguin) // a penguin walks away: what's on its cell stays
        {
            // on a wall that starts down its look is down too: on its top
            if (below.mover != null) l.go.transform.position = new Vector3(pos.x, below.go.transform.position.y + BlockHeight, pos.z);
            l.go.transform.SetParent(below.go.transform, true);
        }
        return l;
    }

    // piles follow what they stand on (a gate / timed wall going up or down): heights, walls, saws
    public static void Restack(Level lv)
    {
        foreach (var st in lv.stacks)
            for (int i = 1; i < st.Value.Count; i++)
            {
                var l = st.Value[i];
                l.y = st.Value[i - 1].Top;
                if (l.mover != null) { l.mover.floor = l.y; l.mover.wall.bottom = l.y - 0.05f; }
                if (l.wall != null) { l.wall.bottom = l.y - 0.05f; l.wall.height = l.y + StackHeight(l.c); }
                if (l.saw != null) l.saw.path[0] = l.saw.center = new Vector3(st.Key.x, l.y, st.Key.y);
                // shortcut: a wind fan on a moving pile keeps blowing at its starting height; move lv.wind with it if levels need it
            }
    }

    // a platform (balls on it ride along) or a saw (kills the balls it touches) going along its track (TrackPath):
    // back and forth, or round and round when the track closes on itself
    public class Platform
    {
        public List<Vector3> path; // cell centers, on the start cell's height (a platform: its top middle)
        public bool loop, saw;
        public Vector3 center, velocity;
        public int range => path.Count - 1;
        public float speed = PoolPhysics.PlatformSpeed; // tiles/s
        public Transform visual; // pivot = center
        public readonly List<char> riders = new(); // spikes / sand / ice piled on a platform, carried with it
    }

    /// <summary>Editors only (never in a game): the symbol of each sand worm, penguin and penguin zone, in its link color.</summary>
    public static void LinkMarks(Level lv)
    {
        foreach (var (t, link, h) in lv.main.linkMarks)
            if (t) Tint(Symbol(lv.root, link, lv.root.InverseTransformPoint(t.position + Vector3.up * h), Quaternion.identity, 0.42f), "Symbol", link);
    }

    /// <summary>Editors only (never in a game): each cannon's arc as white dashes, from the muzzle to where the ball lands on the cannon's floor.</summary>

    public static void CannonMarks(Level lv)
    {
        foreach (var sheet in lv.sheets ?? new List<Level> { lv })
        {
            var guns = sheet.stacks.SelectMany(st => st.Value.Where(l => l.c == Cannon).Select(l => (l.angle, l.go))).ToList();
            guns.AddRange(sheet.modules.Where(kv => !sheet.stacks.ContainsKey(kv.Key) && At(sheet.tiles, kv.Key) == Cannon).Select(kv => (sheet.AngleAt(kv.Key), kv.Value)));
            foreach (var (angle, go) in guns)
            {
                if (!go) continue;
                var (muzzle, v, _) = PoolPhysics.CannonShot(angle, go.GetComponent<CannonModule>());
                var p = go.transform.position + muzzle;
                float landY = go.transform.position.y + Ball.Radius, dt = 0.004f;
                var path = new List<Vector3> { p };
                for (int n = 0; n < 5000 && (p.y > landY || v.y > 0); n++) { p += v * dt; v.y -= PoolPhysics.G * dt; path.Add(p); }
                // a dash 0.22 long every 0.4 along the arc
                float walked = 0;
                for (int i = 1; i < path.Count; i++)
                {
                    var seg = path[i] - path[i - 1];
                    float before = walked;
                    walked += seg.magnitude;
                    if (Mathf.Floor(before / 0.4f) != Mathf.Floor(walked / 0.4f))
                        Visual("CannonMark", PrimitiveType.Cube, path[i], new Vector3(0.06f, 0.06f, 0.22f), Quaternion.LookRotation(seg), Color.white, lv.root); // white: readable on every world's felt
                }
            }
        }
    }

    // a gate / button in its link color: its materials named `mat` swapped for that color's
    static void Tint(GameObject go, string mat, int link)
    {
        var m = Mat(mat + link, LinkColors[link]);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
            r.sharedMaterials = r.sharedMaterials.Select(s => s && s.name.StartsWith(mat) ? m : s).ToArray();
    }

    // ---------- color-blind symbols: a dark shape on the colored modules, so color isn't the only way to tell them apart ----------
    // link colors (LinkColors order) on buttons and gates: circle, square, triangle, star, cross, diamond, ring
    static readonly Color SymbolColor = new(0.08f, 0.08f, 0.1f);
    static readonly Mesh[] symbolMeshes = new Mesh[7];

    /// <summary>The flat shape (fits a 1×1 square, normal +y, its "up" = +z).</summary>
    public static Mesh SymbolMesh(int shape)
    {
        if (symbolMeshes[shape]) return symbolMeshes[shape];
        var pts = new List<Vector2>(); // outline, counter-clockwise from above, fanned from `center` (every shape is star-shaped around it)
        var center = Vector2.zero;
        void Ring(int n, float r0, float r1, float turn = 0)
        {
            for (int i = 0; i < n; i++)
            {
                float a = turn + i * Mathf.PI * 2 / n, r = i % 2 == 0 ? r0 : r1;
                pts.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
        }
        switch (shape)
        {
            case 0: Ring(16, 0.48f, 0.48f); break;
            case 1: pts.AddRange(new[] { new Vector2(0.4f, -0.4f), new Vector2(0.4f, 0.4f), new Vector2(-0.4f, 0.4f), new Vector2(-0.4f, -0.4f) }); break;
            case 2: pts.AddRange(new[] { new Vector2(0.48f, -0.36f), new Vector2(0, 0.48f), new Vector2(-0.48f, -0.36f) }); center = new Vector2(0, -0.08f); break;
            case 3: Ring(10, 0.5f, 0.21f, Mathf.PI / 2); break;
            case 4:
                foreach (var (x, y) in new[] { (0.15f, -0.48f), (0.15f, -0.15f), (0.48f, -0.15f), (0.48f, 0.15f), (0.15f, 0.15f), (0.15f, 0.48f),
                             (-0.15f, 0.48f), (-0.15f, 0.15f), (-0.48f, 0.15f), (-0.48f, -0.15f), (-0.15f, -0.15f), (-0.15f, -0.48f) })
                    pts.Add(new Vector2(x, y));
                break;
            case 5: pts.AddRange(new[] { new Vector2(0, -0.5f), new Vector2(0.36f, 0), new Vector2(0, 0.5f), new Vector2(-0.36f, 0) }); break;
        }
        var v = new List<Vector3>();
        var tri = new List<int>();
        if (shape == 6) // ring: a band between two circles
        {
            const int N = 16;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2 / N, b = (i + 1) * Mathf.PI * 2 / N;
                int k = v.Count;
                foreach (var (ang, r) in new[] { (a, 0.48f), (a, 0.26f), (b, 0.48f), (b, 0.26f) }) v.Add(new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r));
                tri.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 }); // clockwise from above = facing up
            }
        }
        else
        {
            v.Add(new Vector3(center.x, 0, center.y));
            foreach (var p in pts) v.Add(new Vector3(p.x, 0, p.y));
            for (int i = 0; i < pts.Count; i++) tri.AddRange(new[] { 0, 1 + (i + 1) % pts.Count, 1 + i });
        }
        var m = new Mesh { name = "Symbol" + shape, hideFlags = HideFlags.DontSave };
        m.SetVertices(v);
        m.SetTriangles(tri, 0);
        m.SetNormals(v.ConvertAll(_ => Vector3.up));
        m.RecalculateBounds();
        return symbolMeshes[shape] = m;
    }

    static GameObject Symbol(Transform parent, int shape, Vector3 pos, Quaternion rot, float size)
    {
        var go = new GameObject("Symbol", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.SetLocalPositionAndRotation(pos, rot);
        go.transform.localScale = Vector3.one * size;
        go.GetComponent<MeshFilter>().sharedMesh = SymbolMesh(shape);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = Mat("Symbol", SymbolColor);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    // on a 1×1 block `height` tall: on top and on the four sides (the camera is often low, the sides read better)
    static void BoxSymbols(Transform parent, int shape, float height)
    {
        Symbol(parent, shape, Vector3.up * (height + 0.004f), Quaternion.identity, 0.5f);
        foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            Symbol(parent, shape, n * 0.504f + Vector3.up * height / 2, Quaternion.LookRotation(Vector3.up, n), 0.5f);
    }

    static Wall SquareWall(Vector3 cell, float height)
    {
        var pts = new[] { new Vector2(cell.x - 0.5f, cell.z - 0.5f), new Vector2(cell.x + 0.5f, cell.z - 0.5f), new Vector2(cell.x + 0.5f, cell.z + 0.5f), new Vector2(cell.x - 0.5f, cell.z + 0.5f) };
        return new Wall { pts = pts, bounds = new Rect(cell.x - 0.5f, cell.z - 0.5f, 1, 1), height = height, bottom = cell.y - 0.05f };
    }

    // chevron pointing along rot's forward (built in Unity so the direction is exact)
    static void Chevron(Vector3 pos, Quaternion rot, float size, Color color, Transform parent)
    {
        foreach (var s in new[] { -1, 1 })
            Visual("Arrow", PrimitiveType.Cube, pos + rot * new Vector3(s * 0.16f * size, 0, 0), new Vector3(0.1f, 0.02f, 0.45f) * size,
                rot * Quaternion.Euler(0, -s * 45, 0), color, parent);
    }

    // angle: a module on a pile has its own (else the cell's); stacked: it stands on another module, not on the table
    static GameObject Module(Level lv, char c, Vector3 cell, float? angle = null, bool stacked = false)
    {
        if (!ModuleNames.ContainsKey(c)) return null;
        var key = Level.CellOf(cell);
        float ang = angle ?? lv.AngleAt(key);
        var rot = BoostChars.IndexOf(c) >= 0 ? Quaternion.LookRotation(AngleDir(ang))
                : c is PortalBlue or PortalOrange or 'N' or WindFan or Track or Saw or Cannon ? Quaternion.Euler(0, ang, 0) : Quaternion.identity;
        var go = ModuleObject(c);
        go.transform.SetParent(lv.root, false);
        go.transform.SetPositionAndRotation(cell, rot);
        if (c is 'I' or 'M' or PenguinZone) // 8 looks from the cell (quarter turn + mirror), so a big field doesn't repeat
        {
            int h = (key.x * 73856093) ^ (key.y * 19349663);
            h ^= h >> 13;
            go.transform.rotation = Quaternion.Euler(0, 90 * (h & 3), 0);
            go.transform.localScale = new Vector3((h & 4) == 0 ? 1 : -1, 1, 1);
        }
        if (c == VortexCcw) go.transform.localScale = new Vector3(-1, 1, 1); // mirrored: comets point and arms spin counter-clockwise
        lv.modules[key] = go;
        var timedSet = go.GetComponent<TimedWallModule>();
        var bumperSet = go.GetComponent<BumperModule>();
        var magnetSet = go.GetComponent<MagnetModule>();
        var platformSet = go.GetComponent<PlatformModule>();
        var windSet = go.GetComponent<WindModule>();
        var sawSet = go.GetComponent<SawModule>();
        switch (c)
        {
            case TimedSpikes: case TimedSpikesInv:
                var ts = go.GetComponent<TimedSpikesModule>();
                if (ts) { ts.shownUp = !ts.inverted; lv.timedSpikes.Add(ts); }
                break;
            case Block:
                lv.walls.Add(SquareWall(cell, cell.y + BlockHeight));
                break;
            case 'K':
                Tint(go, "ButtonCap", LinkOf(ang));
                Symbol(go.transform, LinkOf(ang), Vector3.up * 0.085f, Quaternion.identity, 0.34f);
                break;
            case Cannon:
                var cm = go.GetComponent<CannonModule>();
                int tilt = CannonTiltOf(ang);
                if (cm && cm.barrel && tilt > 0) cm.barrel.localRotation = Quaternion.Euler(PoolPhysics.CannonElevation - tilt, 0, 0) * cm.barrel.localRotation; // around the pivot, as PoolPhysics.CannonShot
                break;
            case PortalBlue: lv.portalBlue = key; break;
            // penguin, zone, worm: their symbols only show in the editors (LinkMarks)
            case Penguin:
                go.transform.rotation = Quaternion.Euler(0, 180, 0); // faces the camera's side
                lv.main.penguins.Add(cell);
                lv.main.linkMarks.Add((go.transform, LinkOf(ang), PenguinHeight + 0.05f));
                break;
            case PenguinZone:
                lv.main.penguinZone.Add((cell, LinkOf(ang)));
                lv.main.linkMarks.Add((go.transform, LinkOf(ang), SlabHeight + 0.004f));
                break;
            case Worm:
                lv.main.worms.Add((cell, LinkOf(ang)));
                lv.main.linkMarks.Add((go.transform, LinkOf(ang), SlabHeight + 0.004f));
                break;
            case PortalOrange: lv.portalOrange = key; break;
            case Gate: case TimedWall: case TimedWallInv:
                bool inv = c == TimedWallInv; // starts down
                var wall = SquareWall(cell, inv ? float.NegativeInfinity : cell.y + BlockHeight);
                lv.walls.Add(wall);
                lv.movers.Add(new Mover { wall = wall, visual = go.transform, floor = cell.y, cell = key, timed = c != Gate, inverted = inv, up = !inv, shownUp = !inv,
                    period = timedSet ? timedSet.period : PoolPhysics.TimedPeriod, link = LinkOf(ang) });
                if (c == Gate) { Tint(go, "Gate", LinkOf(ang)); BoxSymbols(go.transform, LinkOf(ang), BlockHeight); }
                if (inv) go.transform.position += Vector3.up * (0.03f - BlockHeight); // already down, no slide at the start
                break;
            case 'Q':
                var ring = Poly.Circle(new Vector2(cell.x, cell.z), BumperRadius, 8).ToArray();
                lv.walls.Add(new Wall { pts = ring, bounds = new Rect(cell.x - BumperRadius, cell.z - BumperRadius, 2 * BumperRadius, 2 * BumperRadius),
                    height = cell.y + BumperHeight, bottom = cell.y - 0.05f, kick = bumperSet ? bumperSet.kick : PoolPhysics.BumperKick });
                break;
            case WindFan:
                lv.walls.Add(SquareWall(cell, cell.y + BlockHeight));
                // air on the cells ahead until a rail or a block: 1 tile away full push, then less and less
                var wd = AngleDir(Mathf.Round(ang / 90) * 90);
                var ws = new Vector2Int(Mathf.RoundToInt(wd.x), Mathf.RoundToInt(wd.z));
                int reach = windSet ? windSet.reach : PoolPhysics.WindReach;
                float push = windSet ? windSet.push : PoolPhysics.WindPush;
                float airY = !stacked && At(lv.ground, key) == '#' ? cell.y - RailHeight : cell.y; // on a rail it blows over the felt at its foot
                int k = 1;
                for (; k <= reach && At(lv.ground, key + ws * k) is not ('#' or DiagRail) && At(lv.tiles, key + ws * k) is not (Block or WindFan); k++)
                {
                    if (!lv.wind.TryGetValue(key + ws * k, out var list)) lv.wind[key + ws * k] = list = new();
                    list.Add((wd * (push * (reach + 1 - k) / reach), airY));
                }
                if (windSet) { windSet.range = k - 1; windSet.drop = cell.y - airY; } // the streaks show where it really blows
                break;
            case 'Z':
                lv.magnets.Add((key, magnetSet ? magnetSet.radius : PoolPhysics.MagnetRadius, magnetSet ? magnetSet.pull : PoolPhysics.MagnetPull));
                break;
            case PlatformTile: case Saw:
                bool saw = c == Saw;
                bool loop = false;
                List<Vector3> path;
                bool tracked;
                if (!saw && !stacked && lv.main.trackPaths != null && lv.main.trackPaths.TryGetValue((lv.floor, key), out var t)) // across floors (PlatformTracks)
                {
                    path = t.nodes.Select(n => new Vector3(n.c.x, cell.y + (n.f - lv.floor) * FloorStep, n.c.y)).ToList();
                    loop = t.loop;
                    tracked = true;
                }
                else
                {
                    var cells = stacked ? new List<Vector2Int> { key } : TrackPath(lv, key, !saw, out loop); // on a pile it spins where it is
                    path = cells.Select(q => new Vector3(q.x, cell.y, q.y)).ToList();
                    tracked = cells.Count > 1 && At(lv.tiles, cells[1]) == Track;
                }
                lv.platforms.Add(new Platform { path = path, loop = loop, saw = saw, center = cell, visual = go.transform,
                    speed = saw ? (sawSet ? sawSet.speed : PoolPhysics.SawSpeed) : platformSet ? platformSet.speed : PoolPhysics.PlatformSpeed });
                // the tube it runs on, one straight piece center to center (under a platform, lying on the felt for a saw), a ring at each end
                var drop = Vector3.up * (saw ? -0.02f : -TrackDrop);
                for (int i = 0; tracked && i < path.Count - (loop ? 0 : 1); i++)
                {
                    Vector3 a = path[i], b = path[(i + 1) % path.Count];
                    Visual("Tube", PrimitiveType.Cylinder, (a + b) / 2 + drop, new Vector3(0.12f, (b - a).magnitude + 0.12f, 0.12f), Quaternion.FromToRotation(Vector3.up, b - a), MetalColor, lv.root);
                }
                if (tracked && !loop)
                    foreach (var e in new[] { path[0], path[^1] })
                        Visual("TrackJoint", PrimitiveType.Cylinder, e + drop + Vector3.up * 0.02f, new Vector3(0.24f, 0.04f, 0.24f), Quaternion.identity, MetalColor, lv.root);
                break;
        }
        return go;
    }

    public const float TrackDrop = 0.37f; // a platform's tube: this far below its top

    // Cells a platform or a saw travels: its own, then along its angle through track pieces (=), each turning it to its own angle,
    // up to the last one. loop = the last one leads back to the start. A platform without a track piece ahead runs straight
    // over the empty cells ahead (up to 12), like before tracks existed.
    // one cell along an angle (rounded to 90)
    static Vector2Int Step(float deg)
    {
        var d = AngleDir(Mathf.Round(deg / 90) * 90);
        return new Vector2Int(Mathf.RoundToInt(d.x), Mathf.RoundToInt(d.z));
    }

    /// <summary>Platforms' tracks across floors (plan coordinates): from each platform along its angle through track pieces, each
    /// turning it to its own angle; a vertical piece (TrackUp / TrackDown) leads to the track piece on the same cell one floor
    /// up / down. Only platforms with a track piece ahead; loop = the last piece leads back to the platform.</summary>
    public static Dictionary<(int f, Vector2Int c), (List<(int f, Vector2Int c)> nodes, bool loop)> PlatformTracks(SortedDictionary<int, FloorPlan> plans)
    {
        char Tile(int f, Vector2Int c) => plans.TryGetValue(f, out var p) && p.cells.TryGetValue(c, out var ch) ? ch : ' ';
        var res = new Dictionary<(int f, Vector2Int c), (List<(int f, Vector2Int c)> nodes, bool loop)>();
        foreach (var (f0, plan) in plans)
            foreach (var (c0, ch0) in plan.cells)
            {
                if (ch0 != PlatformTile) continue;
                var start = (f: f0, c: c0);
                var nodes = new List<(int f, Vector2Int c)> { start };
                bool loop = false;
                while (nodes.Count < 64)
                {
                    var cur = nodes[^1];
                    char t = Tile(cur.f, cur.c);
                    var next = t == TrackUp ? (cur.f + 1, cur.c) : t == TrackDown ? (cur.f - 1, cur.c)
                        : (cur.f, cur.c + Step(plans[cur.f].angles.GetValueOrDefault(cur.c)));
                    if (next == start && nodes.Count > 2) { loop = true; break; }
                    if (!IsTrack(Tile(next.Item1, next.Item2)) || nodes.Contains(next)) break;
                    nodes.Add(next);
                }
                if (nodes.Count > 1) res[start] = (nodes, loop);
            }
        return res;
    }

    public static List<Vector2Int> TrackPath(Level lv, Vector2Int start, bool platform, out bool loop)
    {
        var path = new List<Vector2Int> { start };
        var step = Step(lv.AngleAt(start));
        loop = false;
        if (platform && At(lv.tiles, start + step) != Track)
        {
            while (path.Count <= 12 && At(lv.tiles, path[^1] + step) == ' ') path.Add(path[^1] + step);
            return path;
        }
        while (path.Count < 64)
        {
            var next = path[^1] + step;
            if (next == start && path.Count > 2) { loop = true; break; }
            if (At(lv.tiles, next) != Track || path.Contains(next)) break;
            path.Add(next);
            step = Step(lv.AngleAt(next));
        }
        return path;
    }

    static readonly string[] ThemeMats = { "Felt", "Cushion", "Wood", "DarkWood" };

    // the module's prefab if there is one (its theme materials follow the world), else the procedural look
    public static GameObject ModuleObject(char c)
    {
        var prefab = Resources.Load<GameObject>("Modules/" + ModuleNames[c]);
        if (!prefab) return ModuleVisual(c);
        var go = Object.Instantiate(prefab);
        go.name = prefab.name;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = r.sharedMaterials.Select(m => m && ThemeMats.Contains(m.name) ? Mat(m.name, Palette[m.name]) : m).ToArray();
        return go;
    }

    // portal model (make_models.py portal): oval depth / width, height; spiral disc diameter, thickness, center height
    const float PortalOval = 0.68f, PortalH = 0.05f, PortalSwirlD = 0.69f, PortalSwirlH = 0.018f, PortalSwirlY = 0.021f;

    // procedural look of a module at the origin, unrotated: the source the prefabs are made from
    public static GameObject ModuleVisual(char c)
    {
        var root = new GameObject(ModuleNames[c]).transform;
        var up = Vector3.up;
        var id = Quaternion.identity;
        switch (c)
        {
            case Block:
                Visual("Pillar", PrimitiveType.Cube, up * BlockHeight / 2, new Vector3(1, BlockHeight, 1), id, BlockColor, root);
                break;
            case 'X':
                Visual("Spikes", PrimitiveType.Cube, up * 0.1f, new Vector3(0.96f, 0.2f, 0.96f), id, SpikeBaseColor, root);
                break;
            case TimedSpikes: case TimedSpikesInv:
                bool green = c == TimedSpikesInv;
                Visual("TimedSpikesBase", PrimitiveType.Cube, up * 0.016f, new Vector3(0.96f, 0.032f, 0.96f), id, green ? TimedInvColor : TimedColor, root);
                var tips = new GameObject("Tips").transform; // pivot on the base: scaled flat when down
                tips.SetParent(root, false);
                tips.localPosition = up * 0.03f;
                Visual("SpikeTips", PrimitiveType.Cube, up * (0.03f + 0.085f), new Vector3(0.88f, 0.17f, 0.88f), id, MetalColor, tips);
                if (green) // same model, green
                    foreach (var r in root.GetComponentsInChildren<Renderer>())
                        r.sharedMaterials = r.sharedMaterials.Select(m => m && m.name.StartsWith("TimedSpikes") ? Mat("TimedSpikesInv", TimedInvColor) : m).ToArray();
                var tsm = root.gameObject.AddComponent<TimedSpikesModule>();
                tsm.tips = tips;
                tsm.inverted = green;
                if (green) tips.localScale = new Vector3(1, SpikesDown, 1); // starts down
                break;
            case 'J':
                var fan = Visual("Fan", PrimitiveType.Cylinder, up * 0.05f, new Vector3(0.9f, 0.1f, 0.9f), id, FanColor, root);
                var blades = Visual("FanBlades", PrimitiveType.Cube, up * 0.05f, new Vector3(0.72f, 0.04f, 0.72f), id, BladeColor, fan.transform);
                var f = root.gameObject.AddComponent<Fan>();
                f.blades = blades.transform;
                f.airMat = Mat("Air", AirColor);
                break;
            case '>': case '<': case '^': case 'V':
                Visual("Booster", PrimitiveType.Cube, up * 0.01f, new Vector3(0.92f, 0.02f, 0.92f), id, BoosterColor, root);
                Chevron(up * 0.03f, id, 1, ArrowColor, root);
                root.gameObject.AddComponent<BoosterModule>();
                break;
            case PortalBlue: case PortalOrange:
                bool blue = c == PortalBlue;
                string portal = blue ? "PortalBlue" : "PortalOrange";
                // oval across its facing (long side = x, like a doorway): the facing reads from the shape, no arrow
                Visual(portal, PrimitiveType.Cylinder, up * PortalH / 2, new Vector3(0.96f, PortalH, 0.96f * PortalOval), id, blue ? PortalBlueColor : PortalOrangeColor, root);
                // round spiral squashed by its parent: it spins inside the oval (PortalModule)
                var oval = new GameObject("Oval").transform;
                oval.SetParent(root, false);
                oval.localScale = new Vector3(1, 1, PortalOval);
                var swirl = Visual(portal + "Swirl", PrimitiveType.Cylinder, up * PortalSwirlY, new Vector3(PortalSwirlD, PortalSwirlH, PortalSwirlD), id, blue ? PortalBlueSwirl : PortalOrangeSwirl, root);
                swirl.transform.SetParent(oval, false);
                root.gameObject.AddComponent<PortalModule>().swirl = swirl.transform;
                break;
            case 'I':
                Visual("Ice", PrimitiveType.Cube, up * SlabHeight / 2, new Vector3(1, SlabHeight, 1), id, IceColor, root);
                break;
            case 'M':
                Visual("Sand", PrimitiveType.Cube, up * SlabHeight / 2, new Vector3(1, SlabHeight, 1), id, SandColor, root);
                break;
            case 'W':
                Visual("Manhole", PrimitiveType.Cylinder, up * 0.015f, new Vector3(0.8f, 0.03f, 0.8f), id, GrateColor, root);
                break;
            case 'K':
                Visual("Button", PrimitiveType.Cylinder, up * 0.04f, new Vector3(0.6f, 0.08f, 0.6f), id, ButtonColor, root);
                break;
            case Gate: case TimedWall: case TimedWallInv:
                var mw = Visual(c == Gate ? "Gate" : c == TimedWall ? "TimedWall" : "TimedWallInv", PrimitiveType.Cube, up * BlockHeight / 2, new Vector3(1, BlockHeight, 1), id,
                    c == Gate ? GateColor : c == TimedWall ? TimedColor : TimedInvColor, root, c == TimedWallInv ? "TimedWall" : null);
                if (c == TimedWallInv) // same model, green
                    foreach (var r in mw.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(m => m && m.name.StartsWith("TimedWall") ? Mat("TimedWallInv", TimedInvColor) : m).ToArray(); // keeps the dark Stripe on top
                if (c != Gate) root.gameObject.AddComponent<TimedWallModule>();
                break;
            case 'Q':
                Visual("Bumper", PrimitiveType.Cylinder, up * BumperHeight / 2, new Vector3(BumperRadius * 2, BumperHeight, BumperRadius * 2), id, BumperColor, root);
                root.gameObject.AddComponent<BumperModule>();
                break;
            case 'N':
                var belt = Visual("Belt", PrimitiveType.Cube, up * 0.01f, new Vector3(0.96f, 0.02f, 0.96f), id, BeltColor, root);
                var chevrons = new List<Transform>();
                for (int i = 0; i < 3; i++)
                {
                    var holder = new GameObject("Chevron").transform;
                    holder.SetParent(belt.transform, false);
                    Chevron(holder.position, holder.rotation, 0.5f, ArrowColor, holder);
                    chevrons.Add(holder);
                }
                root.gameObject.AddComponent<Belt>().chevrons = chevrons;
                break;
            case 'Z':
                Visual("Magnet", PrimitiveType.Cube, up * 0.04f, new Vector3(0.7f, 0.08f, 0.7f), id, MagnetColor, root);
                root.gameObject.AddComponent<MagnetModule>();
                break;
            case Bridge: // pivot = top of the deck
                var deck = Visual("Bridge", PrimitiveType.Cube, Vector3.down * 0.03f, new Vector3(1, 0.06f, 1), id, Felt, root);
                foreach (var r in deck.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Mat("Felt", Felt); // follows the world theme
                var beam = Visual("BridgeBeam", PrimitiveType.Cube, Vector3.down * 0.15f, new Vector3(0.98f, 0.18f, 0.98f), id, DarkWood, root);
                foreach (var r in beam.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Mat("DarkWood", DarkWood);
                break;
            case WindFan: // blows toward +z (its angle)
                float hub = 0.45f;
                Visual("WindFan", PrimitiveType.Cube, up * hub, new Vector3(0.96f, 0.9f, 0.9f), id, FanColor, root);
                var face = Quaternion.Euler(90, 0, 0); // cylinder axis along z
                Visual("WindDuct", PrimitiveType.Cylinder, new Vector3(0, hub, 0.455f), new Vector3(0.78f, 0.02f, 0.78f), face, DuctColor, root);
                var bladesT = new GameObject("Blades").transform;
                bladesT.SetParent(root, false);
                bladesT.localPosition = new Vector3(0, hub, 0.48f);
                Visual("WindBlade", PrimitiveType.Cube, bladesT.position, new Vector3(0.7f, 0.1f, 0.02f), id, BladeColor, bladesT);
                Visual("WindBlade", PrimitiveType.Cube, bladesT.position, new Vector3(0.1f, 0.7f, 0.02f), id, BladeColor, bladesT);
                Visual("WindHub", PrimitiveType.Cylinder, bladesT.position + Vector3.forward * 0.02f, new Vector3(0.16f, 0.03f, 0.16f), face, HubColor, bladesT);
                var wm = root.gameObject.AddComponent<WindModule>();
                wm.blades = bladesT;
                wm.airMat = Mat("Air", AirColor);
                break;
            case PlatformTile:
                Visual("Platform", PrimitiveType.Cube, Vector3.down * 0.1f, new Vector3(0.98f, 0.2f, 0.98f), id, PlatformColor, root);
                root.gameObject.AddComponent<PlatformModule>();
                break;
            case Track: case TrackUp: case TrackDown: // half a tube toward where the next piece goes (hidden on a platform's / saw's track: its tube shows)
                var dir = c == TrackUp ? up : c == TrackDown ? Vector3.down : Vector3.forward;
                float len = c == Track ? 0.5f : FloorStep / 2;
                Visual("Tube", PrimitiveType.Cylinder, up * 0.06f + dir * (len / 2), new Vector3(0.12f, len + 0.06f, 0.12f), Quaternion.FromToRotation(up, dir), MetalColor, root);
                Visual("TrackJoint", PrimitiveType.Cylinder, up * 0.02f, new Vector3(0.24f, 0.04f, 0.24f), id, MetalColor, root);
                break;
            case Saw: // vertical blade along its way (+z), half sunk in a slot
                Visual("SawBase", PrimitiveType.Cube, up * 0.01f, new Vector3(0.2f, 0.02f, 0.8f), id, DuctColor, root);
                var blade = new GameObject("Blade").transform;
                blade.SetParent(root, false);
                blade.localPosition = up * SawBladeHeight;
                var side = Quaternion.Euler(0, 0, 90); // cylinder axis along x: the disc stands in the y-z plane
                Visual("SawBlade", PrimitiveType.Cylinder, blade.position, new Vector3(SawRadius * 2, 0.03f, SawRadius * 2), side, MetalColor, blade);
                Visual("SawHub", PrimitiveType.Cylinder, blade.position, new Vector3(0.14f, 0.06f, 0.14f), side, SpikeBaseColor, blade);
                for (int i = 0; i < 8; i++) // teeth
                {
                    var tr = Quaternion.Euler(i * 45, 0, 0);
                    Visual("SawTooth", PrimitiveType.Cube, blade.position + tr * (up * SawRadius), new Vector3(0.03f, 0.08f, 0.08f), tr * Quaternion.Euler(45, 0, 0), MetalColor, blade);
                }
                root.gameObject.AddComponent<SawModule>().blade = blade;
                break;
            case Vortex: case VortexCcw: // funnel plate (neighbours join into one field) + comet arms turning clockwise (VortexModule); ) is mirrored in Module
                Visual("Vortex", PrimitiveType.Cube, up * 0.015f, new Vector3(0.98f, 0.03f, 0.98f), id, VortexColor, root);
                var arms = new GameObject("Arms").transform;
                arms.SetParent(root, false);
                arms.localPosition = up * 0.03f;
                Visual("VortexArms", PrimitiveType.Cylinder, arms.position, new Vector3(0.9f, 0.012f, 0.9f), id, VortexArmColor, arms);
                root.gameObject.AddComponent<VortexModule>().arms = arms;
                break;
            case Cannon: // carriage on wheels and a barrel aimed up toward +z (its angle), pivot and size as PoolPhysics.Cannon*
                Visual("CannonCarriage", PrimitiveType.Cube, up * 0.255f, new Vector3(0.96f, 0.51f, 0.85f), id, CannonWoodColor, root);
                var gun = Visual("CannonBarrel", PrimitiveType.Cylinder, PoolPhysics.CannonPivot, new Vector3(0.63f, PoolPhysics.CannonHalf * 2, 0.63f),
                    Quaternion.Euler(90 - PoolPhysics.CannonElevation, 0, 0), CannonColor, root); // its length (up) tipped toward +z (Module tilts it to the tile's elevation)
                root.gameObject.AddComponent<CannonModule>().barrel = gun.transform;
                break;
            case Penguin: // chubby penguin facing +z, PenguinHeight tall; Body waddles (PenguinModule)
                var body = new GameObject("Body").transform;
                body.SetParent(root, false);
                Visual("Penguin", PrimitiveType.Capsule, up * PenguinHeight / 2, new Vector3(0.75f, 1, 0.77f) * PenguinHeight, id, PenguinColor, body);
                root.gameObject.AddComponent<PenguinModule>().body = body;
                break;
            case PenguinZone: // snow slab with footprints (tiles merge like ice)
                Visual("PenguinZone", PrimitiveType.Cube, up * SlabHeight / 2, new Vector3(1, SlabHeight, 1), id, SnowColor, root);
                break;
            case Worm: // dark sand with a crater; the worm under it (hidden until it takes a ball, WormModule moves it)
                Visual("WormSand", PrimitiveType.Cube, up * 0.045f, new Vector3(1, 0.09f, 1), id, WormSandColor, root);
                var worm = new GameObject("Worm").transform;
                worm.SetParent(root, false);
                var head = new GameObject("Head").transform;
                head.SetParent(worm, false);
                // jaws (make_models.py worm_jaw, scaled WormJawScale): hinge at the back of the mouth, the ball in the middle
                var jaws = new Transform[2];
                for (int k = 0; k < 2; k++)
                {
                    var hinge = new GameObject(k == 0 ? "JawUp" : "JawDown").transform;
                    hinge.SetParent(head, false);
                    hinge.localPosition = Vector3.back * WormHinge;
                    // Blender bounds: x, y (up), z (length) of each jaw
                    var (bx, y0, y1, jl) = k == 0 ? (0.54f, -0.1f, 0.27f, 0.62f) : (0.486f, -0.243f, 0.1f, 0.558f);
                    Visual(k == 0 ? "WormJawUp" : "WormJawDown", PrimitiveType.Cube, hinge.position + new Vector3(0, (y0 + y1) / 2, jl / 2) * WormJawScale,
                        new Vector3(bx, jl, y1 - y0) * WormJawScale, Quaternion.Euler(90, 0, 0), WormColor, hinge);
                    jaws[k] = hinge;
                }
                var wormSet = root.gameObject.AddComponent<WormModule>();
                wormSet.head = head;
                wormSet.jawUp = jaws[0];
                wormSet.jawDown = jaws[1];
                wormSet.segments = new Transform[WormSegments];
                for (int k = 0; k < WormSegments; k++)
                {
                    var s = new GameObject("Segment" + k).transform;
                    s.SetParent(worm, false);
                    Visual("WormSegment", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.5f, 0.3f, 0.5f) * (1.3f * WormRing(k)), Quaternion.Euler(90, 0, 0), WormColor, s);
                    wormSet.segments[k] = s;
                }
                worm.gameObject.SetActive(false);
                wormSet.worm = worm;
                break;
        }
        return root.gameObject;
    }
}
