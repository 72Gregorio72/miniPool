using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// The room around the table, one look per world (Worlds.Theme.hall), sized on the level: walls RoomMargin tiles from it.
// Walls, ceiling and everything hung on them are one-sided faces looking into the room: from outside (camera zoomed out,
// top view) they are invisible, so the room never hides the table. Built by the game only (not by editor previews).
public static partial class LevelBuilder
{
    // 1 unit = 1/7 m: ~1.7 m of floor around the table (room for the cue), 2.7 m ceiling, shades ~90 cm above the felt
    const float RoomMargin = 12, RoomHeight = 19, LampY = 6.3f;
    static Worlds.Hall hall; // SetTheme

    // colors of the pool room (same layout in every world that has one)
    public class RoomLook
    {
        public Color[] planks, wallpaper;
        public Color rug, rugBorder, panel, panelInset, railWood, ceiling, lampShade;
    }

    // world 1: dark wood, red rug, green striped wallpaper
    static readonly RoomLook ClassicLook = new()
    {
        planks = new Color[] { new(0.55f, 0.33f, 0.17f), new(0.48f, 0.28f, 0.14f), new(0.6f, 0.38f, 0.2f) },
        rug = new(0.45f, 0.08f, 0.1f), rugBorder = new(0.85f, 0.65f, 0.25f),
        wallpaper = new Color[] { new(0.1f, 0.26f, 0.2f), new(0.08f, 0.22f, 0.17f) },
        panel = new(0.3f, 0.15f, 0.08f), panelInset = new(0.36f, 0.19f, 0.1f), railWood = new(0.5f, 0.28f, 0.13f),
        ceiling = new(0.2f, 0.13f, 0.09f), lampShade = new(0.05f, 0.32f, 0.2f),
    };

    // world 2 "Laguna" (Worlds.Themes[1]): bleached planks, teal rug with an orange border, sand stripes over deep teal paneling, cream trim
    static readonly RoomLook LagoonLook = new()
    {
        planks = new Color[] { new(0.86f, 0.76f, 0.6f), new(0.8f, 0.69f, 0.53f), new(0.9f, 0.81f, 0.66f) },
        rug = new(0.12f, 0.5f, 0.52f), rugBorder = new(1f, 0.62f, 0.25f),
        wallpaper = new Color[] { new(0.96f, 0.84f, 0.62f), new(0.91f, 0.77f, 0.54f) },
        panel = new(0.07f, 0.33f, 0.36f), panelInset = new(0.1f, 0.42f, 0.45f), railWood = new(0.93f, 0.88f, 0.78f),
        ceiling = new(0.93f, 0.88f, 0.79f), lampShade = new(1f, 0.55f, 0.2f),
    };

    // world 3 "Tramonto" (Las Vegas): dark plum planks, coral rug with a gold border, magenta stripes over plum paneling, gold trim
    static readonly RoomLook VegasLook = new()
    {
        planks = new Color[] { new(0.3f, 0.16f, 0.24f), new(0.26f, 0.13f, 0.21f), new(0.34f, 0.19f, 0.27f) },
        rug = new(0.68f, 0.2f, 0.25f), rugBorder = new(1f, 0.78f, 0.3f),
        wallpaper = new Color[] { new(0.45f, 0.18f, 0.4f), new(0.38f, 0.14f, 0.34f) },
        panel = new(0.18f, 0.09f, 0.15f), panelInset = new(0.24f, 0.12f, 0.2f), railWood = new(0.85f, 0.62f, 0.25f),
        ceiling = new(0.14f, 0.07f, 0.12f), lampShade = new(1f, 0.5f, 0.3f),
    };

    // cue rack: center height above the floor, standing cue length, distance between slots (GameUI.ShowCues frames it)
    public const float RackMid = 6.9f, RackCueLength = 9.4f, RackSpacing = 0.45f, RackOut = 0.28f; // RackOut: cue axis off the wall
    static readonly Color[][] Paintings =
    {
        new[] { new Color(0.5f, 0.65f, 0.75f), new Color(0.35f, 0.5f, 0.28f), new Color(0.22f, 0.35f, 0.2f) },   // hills
        new[] { new Color(0.95f, 0.6f, 0.35f), new Color(0.2f, 0.35f, 0.55f), new Color(0.12f, 0.2f, 0.35f) },  // sea at sunset
        new[] { new Color(0.85f, 0.8f, 0.65f), new Color(0.6f, 0.45f, 0.3f), new Color(0.35f, 0.22f, 0.15f) },  // desert
    };


    /// <summary>Builds the current theme's room around the level (call after Build, after SetTheme).</summary>
    public static void Room(Level lv)
    {
        var b = lv.bounds;
        b.center += Vector3.up * Mathf.Min(0, lv.main.floor * FloorStep); // the room sinks with a negative lowest floor (TableBase)
        if (hall == Worlds.Hall.Open)
        {
            Visual("RoomFloor", PrimitiveType.Cube, b.center + Vector3.down * (TableHeight + 0.05f), new Vector3(120, 0.1f, 120), Quaternion.identity, RoomColor, lv.root);
            return;
        }
        var room = new GameObject("Room").transform;
        room.SetParent(lv.root, false);
        var size = new Vector3(b.size.x + 2 * RoomMargin, RoomHeight - b.center.y, b.size.z + 2 * RoomMargin); // ceiling stays where it was
        // never smaller than the home room; the menu's hand-made room would overlap this one (two rugs z-fighting): hidden
        // until GameManager.MenuTable turns it back on
        if (Object.FindAnyObjectByType<MenuView>(FindObjectsInactive.Include) is { } menu)
        {
            size = Vector3.Max(size, menu.roomSize);
            if (menu.room && Application.isPlaying) menu.room.gameObject.SetActive(false);
        }
        RoomShell(b.center, size, room);
        RoomFurniture(b, b.center, size, room);
        PaintRoom(room);
        // shortcut: lamps hang over the lowest table and may cross a higher one, give them their own height if levels need it
        room.position += Vector3.up * b.center.y; // built at y = -TableHeight, sinks with the table
    }

    static RoomLook Look => hall == Worlds.Hall.Lagoon ? LagoonLook : hall == Worlds.Hall.Vegas ? VegasLook : ClassicLook;

    /// <summary>Colors a room (built by Room, or placed by hand in the menu prefab) with the current theme's look
    /// (SetTheme): each RoomPart by its role, the lamps' shades, the rack's cues (locked ones dark).</summary>
    public static void PaintRoom(Transform room)
    {
        var look = Look;
        foreach (var p in room.GetComponentsInChildren<RoomPart>(true))
            if (p.TryGetComponent<Renderer>(out var r)) r.sharedMaterial = Mat(RoleColor(look, p.role));
        var shade = Mat("LampShade", look.lampShade);
        foreach (var r in room.GetComponentsInChildren<Renderer>(true))
            if (r.sharedMaterials.Any(m => m && m.name == "LampShade"))
                r.sharedMaterials = r.sharedMaterials.Select(m => m && m.name == "LampShade" ? shade : m).ToArray();
        if (FindDeep(room, "CueRack") is { } rack)
            for (int q = 0; q < rack.childCount && q < BallArt.Cues.Length; q++) BallArt.PaintCue(rack.GetChild(q).gameObject, q, !BallArt.CueUnlocked(q));
    }

    /// <summary>The first transform named `name` under `t` (any depth), or null.</summary>
    public static Transform FindDeep(Transform t, string name) =>
        t.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == name);

    static Color RoleColor(RoomLook l, string role)
    {
        int Num(int from) => int.TryParse(role[from..], out var n) ? n : 0;
        if (role.StartsWith("planks")) return l.planks[Num(6) % l.planks.Length];
        if (role.StartsWith("wallpaper")) return l.wallpaper[Num(9) % l.wallpaper.Length];
        if (role.StartsWith("paint")) // paint<painting>.<band>
        {
            var ab = role[5..].Split('.');
            return Paintings[int.Parse(ab[0]) % Paintings.Length][int.Parse(ab[1])];
        }
        return role switch
        {
            "rug" => l.rug, "rugBorder" => l.rugBorder, "panel" => l.panel, "panelInset" => l.panelInset,
            "railWood" => l.railWood, "ceiling" => l.ceiling, "darkWood" => DarkWood, _ => Color.magenta,
        };
    }

    // the room's pieces: an object per piece (pivot at its center, or a set one), a child mesh per color role (RoomPart)
    class Pieces
    {
        readonly Dictionary<(string piece, string role), MeshBuilder> meshes = new();
        readonly List<string> order = new();
        public readonly Dictionary<string, Transform> pivots = new(); // pieces made before their meshes (the cue rack)

        public void Quad(string piece, string role, Vector3 p, Vector3 u, Vector3 v, Vector3 facing)
        {
            if (!meshes.TryGetValue((piece, role), out var m)) meshes[(piece, role)] = m = new MeshBuilder();
            if (!order.Contains(piece)) order.Add(piece);
            m.Face(new[] { p, p + u, p + u + v, p + v }, facing);
        }

        // rectangle on a wall: s along it, h above the floor, sitting `inset` in front of it
        public void Rect(RoomWall w, string piece, string role, float s0, float s1, float h0, float h1, float inset) =>
            Quad(piece, role, w.start + w.along * s0 + Vector3.up * h0 + w.inward * inset, w.along * (s1 - s0), Vector3.up * (h1 - h0), w.inward);

        public void Build(Transform room)
        {
            foreach (var piece in order)
            {
                if (!pivots.TryGetValue(piece, out var go))
                {
                    var bounds = new Bounds();
                    bool first = true;
                    foreach (var ((p, _), m) in meshes)
                        if (p == piece)
                            foreach (var v in m.Verts) { if (first) bounds = new Bounds(v, Vector3.zero); else bounds.Encapsulate(v); first = false; }
                    go = new GameObject(piece).transform;
                    go.SetParent(room, false);
                    go.position = bounds.center;
                }
                foreach (var ((p, role), m) in meshes)
                {
                    if (p != piece || m.Build(role, null, go) is not { } part) continue;
                    part.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // the mesh is in world space
                    part.AddComponent<RoomPart>().role = role;
                    part.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }
    }

    // a wall: start corner on the floor, direction along it, its length, inward normal
    struct RoomWall { public Vector3 start, along, inward; public float length; }

    // the four walls of a room `size` (floor x, height, floor z) centered on `center`, counter-clockwise from above;
    // wall 1 = +x (the cue rack)
    static RoomWall[] Walls(Vector3 center, Vector3 size)
    {
        float y0 = -TableHeight, x0 = center.x - size.x / 2, x1 = center.x + size.x / 2, z0 = center.z - size.z / 2, z1 = center.z + size.z / 2;
        return new[]
        {
            new RoomWall { start = new Vector3(x0, y0, z0), along = Vector3.right, length = size.x, inward = Vector3.forward },
            new RoomWall { start = new Vector3(x1, y0, z0), along = Vector3.forward, length = size.z, inward = Vector3.left },
            new RoomWall { start = new Vector3(x1, y0, z1), along = Vector3.left, length = size.x, inward = Vector3.back },
            new RoomWall { start = new Vector3(x0, y0, z1), along = Vector3.back, length = size.z, inward = Vector3.right },
        };
    }

    const float Wainscot = 6.3f;

    /// <summary>The room's shell: plank floor, ceiling, four walls (striped wallpaper over wood paneling), `size` = floor
    /// width (x), height, floor depth (z), centered on `center`, floor at -TableHeight. Returns its root ("RoomShell", unpainted).</summary>
    public static Transform RoomShell(Vector3 center, Vector3 size, Transform parent)
    {
        var shell = new GameObject("RoomShell").transform;
        shell.SetParent(parent, false);
        var p = new Pieces();
        float y0 = -TableHeight, y1 = y0 + size.y;
        float x0 = center.x - size.x / 2, x1 = center.x + size.x / 2, z0 = center.z - size.z / 2, z1 = center.z + size.z / 2;
        // floor: planks along x, seams staggered row by row
        const float plank = 1.4f, plankLength = 9;
        for (int row = 0; z0 + row * plank < z1; row++)
        {
            float za = z0 + row * plank, zb = Mathf.Min(za + plank, z1);
            for (float xa = x0 - (row * 3.7f % plankLength), k = 0; xa < x1; xa += plankLength, k++)
            {
                float a = Mathf.Max(xa, x0), e = Mathf.Min(xa + plankLength, x1);
                p.Quad("Floor", "planks" + (row * 7 + (int)k * 3) % 3, new Vector3(a, y0, za), new Vector3(e - a, 0, 0), new Vector3(0, 0, zb - za), Vector3.up);
            }
        }
        p.Quad("Ceiling", "ceiling", new Vector3(x0, y1, z0), new Vector3(x1 - x0, 0, 0), new Vector3(0, 0, z1 - z0), Vector3.down);
        var walls = Walls(center, size);
        for (int i = 0; i < walls.Length; i++)
        {
            var w = walls[i];
            string name = "Wall" + i;
            const float stripe = 1.5f;
            for (float s = 0, k = 0; s < w.length; s += stripe, k++) p.Rect(w, name, "wallpaper" + (int)k % 2, s, Mathf.Min(s + stripe, w.length), Wainscot, size.y, 0);
            p.Rect(w, name, "panel", 0, w.length, 0, Wainscot, 0);
            const float panel = 4.5f;
            int panels = Mathf.Max(1, Mathf.FloorToInt(w.length / panel));
            float pw = w.length / panels;
            for (int k = 0; k < panels; k++) p.Rect(w, name, "panelInset", k * pw + 0.5f, (k + 1) * pw - 0.5f, 1.4f, Wainscot - 0.8f, 0.04f);
            p.Rect(w, name, "darkWood", 0, w.length, 0, 0.9f, 0.08f);                    // baseboard
            p.Rect(w, name, "railWood", 0, w.length, Wainscot, Wainscot + 0.5f, 0.12f);  // chair rail
            p.Quad(name, "railWood", w.start + Vector3.up * (Wainscot + 0.5f), w.along * w.length, w.inward * 0.12f, Vector3.up);
            p.Rect(w, name, "railWood", 0, w.length, size.y - 0.7f, size.y, 0.1f);    // crown molding
        }
        p.Build(shell);
        return shell;
    }

    /// <summary>What stands in the room (`size` as RoomShell): the rug under the table, paintings on the walls, the cue rack
    /// in the middle of wall 1 (+x), pendant lamps over the table. Each its own object under `room` (the menu places them by hand).</summary>
    public static void RoomFurniture(Bounds table, Vector3 center, Vector3 size, Transform room)
    {
        var p = new Pieces();
        float y0 = -TableHeight;
        // rug under the table, gold border
        var rug = new Vector3(table.size.x + 8, 0, table.size.z + 8);
        p.Quad("Rug", "rugBorder", new Vector3(table.center.x - rug.x / 2, y0 + 0.02f, table.center.z - rug.z / 2), new Vector3(rug.x, 0, 0), new Vector3(0, 0, rug.z), Vector3.up);
        rug -= new Vector3(1.2f, 0, 1.2f);
        p.Quad("Rug", "rug", new Vector3(table.center.x - rug.x / 2, y0 + 0.04f, table.center.z - rug.z / 2), new Vector3(rug.x, 0, 0), new Vector3(0, 0, rug.z), Vector3.up);

        var walls = Walls(center, size);
        int painting = 0;
        for (int i = 0; i < walls.Length; i++)
        {
            var w = walls[i];
            if (i == 1) // cue rack in the middle of the wall behind the table (default camera looks toward +x)
            {
                float c = w.length / 2, half = RackHalf;
                var mid = w.start + w.along * c + Vector3.up * RackMid;
                var holder = new GameObject("CueRackWall").transform; // board + rails + the cues: moved as one
                holder.SetParent(room, false);
                holder.SetPositionAndRotation(mid, Quaternion.LookRotation(w.inward));
                p.pivots["CueRackWall"] = holder;
                p.Rect(w, "CueRackWall", "darkWood", c - half, c + half, 1.6f, 12.5f, 0.1f);
                p.Rect(w, "CueRackWall", "railWood", c - half - 0.2f, c + half + 0.2f, 2, 2.6f, 0.45f);
                p.Rect(w, "CueRackWall", "railWood", c - half - 0.2f, c + half + 0.2f, 10.6f, 11.2f, 0.45f);
                // the cue skins (BallArt.Cues) as real Cue models, child k = skin k; the skin menu (GameUI.ShowCues)
                // looks at "CueRack" from its forward side
                var rack = new GameObject("CueRack").transform;
                rack.SetParent(holder, false);
                int n = BallArt.Cues.Length;
                for (int q = 0; q < n; q++)
                {
                    var at = rack.position - rack.right * ((q - (n - 1) / 2f) * RackSpacing) + w.inward * RackOut; // left to right seen from the room
                    var cue = Visual("RackCue", PrimitiveType.Cylinder, at, new Vector3(0.21f, RackCueLength, 0.21f), Quaternion.identity, Wood, rack, "Cue");
                    foreach (var r in cue.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                }
                continue;
            }
            // paintings: gold frame, three bands of color
            int count = Mathf.Max(1, Mathf.FloorToInt(w.length / 14));
            for (int k = 0; k < count; k++)
            {
                float c = w.length * (k + 0.5f) / count, h = 11.5f;
                int art = painting % Paintings.Length;
                string name = "Painting" + painting++;
                p.Rect(w, name, "rugBorder", c - 2.3f, c + 2.3f, h - 1.8f, h + 1.8f, 0.1f);
                p.Rect(w, name, $"paint{art}.0", c - 1.9f, c + 1.9f, h - 0.2f, h + 1.4f, 0.14f);
                p.Rect(w, name, $"paint{art}.1", c - 1.9f, c + 1.9f, h - 0.8f, h - 0.2f, 0.14f);
                p.Rect(w, name, $"paint{art}.2", c - 1.9f, c + 1.9f, h - 1.4f, h - 0.8f, 0.14f);
            }
        }
        p.Build(room);

        // pendant lamps along the table's long side, each with a warm spot light; pivot at the shade, rod up to the ceiling
        float y1 = y0 + size.y;
        bool alongX = table.size.x >= table.size.z;
        float span = alongX ? table.size.x : table.size.z;
        int lamps = Mathf.Max(1, Mathf.RoundToInt(span / 6));
        var glow = Mat("LampGlow", LampGlowColor);
        glow.EnableKeyword("_EMISSION");
        glow.SetColor("_EmissionColor", LampGlowColor * 1.5f);
        for (int i = 0; i < lamps; i++)
        {
            float t = span * ((i + 0.5f) / lamps - 0.5f);
            var at = table.center + (alongX ? Vector3.right : Vector3.forward) * t;
            var holder = new GameObject("Lamp").transform;
            holder.SetParent(room, false);
            holder.position = new Vector3(at.x, LampY, at.z);
            holder.gameObject.AddComponent<LampHider>();
            Visual("Lamp", PrimitiveType.Cylinder, new Vector3(at.x, LampY + 0.8f, at.z), new Vector3(2.4f, 1.6f, 2.4f), Quaternion.identity, Look.lampShade, holder);
            Visual("LampRod", PrimitiveType.Cube, new Vector3(at.x, (LampY + 1.6f + y1) / 2, at.z), new Vector3(0.08f, y1 - LampY - 1.6f, 0.08f), Quaternion.identity, BrassColor, holder);
            var light = new GameObject("LampLight").AddComponent<Light>();
            light.transform.SetParent(holder, false);
            light.transform.SetPositionAndRotation(new Vector3(at.x, LampY - 0.05f, at.z), Quaternion.Euler(90, 0, 0));
            light.type = LightType.Spot;
            light.spotAngle = 110;
            light.innerSpotAngle = 60;
            light.range = 18;
            light.intensity = LampIntensity;
            light.color = LampGlowColor;
            light.shadows = LightShadows.None;
            foreach (var r in holder.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    /// <summary>Half the cue rack's width: as wide as the cues need.</summary>
    public static float RackHalf => Mathf.Max(2, BallArt.Cues.Length * RackSpacing / 2 + 0.3f);

    const float LampIntensity = 3;
}
