using System.Collections.Generic;
using UnityEngine;

// Procedural pool-ball textures (equirectangular, for a UV sphere): color or stripe band + numbered white discs.
public static class BallArt
{
    const int W = 512, H = 256, DiscRadius = 34, Pixel = 4;

    public static readonly Color[] Colors =
    {
        new(0.97f, 0.96f, 0.9f), new(1f, 0.78f, 0f), new(0f, 0.22f, 0.8f), new(0.85f, 0.08f, 0.08f), new(0.35f, 0.05f, 0.55f),
        new(1f, 0.45f, 0f), new(0f, 0.45f, 0.2f), new(0.45f, 0.08f, 0.08f), new(0.03f, 0.03f, 0.03f),
    };

    // 5x7 digits, one 5-bit row each, top row first, bit 4 = leftmost column
    static readonly int[][] Font =
    {
        new[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E }, new[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E },
        new[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F }, new[] { 0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E },
        new[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 }, new[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E },
        new[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E }, new[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 },
        new[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E }, new[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C },
    };

    static readonly Dictionary<int, Material> cache = new();

    /// <summary>How a skin is unlocked. Level-based ones count only levels beaten in normal or hard mode (easy unlocks only levels).</summary>
    public enum Req
    {
        Free,
        World,       // every level of world n (1-based)
        WorldCrowns, // ...each one with the crown
        HardWorld,   // every level of world n in hard mode
        Coins,       // bought for n coins (GameManager.Coins)
        Levels,      // n levels beaten (mission)
        HardLevels,  // n levels beaten in hard mode (mission)
        Crowns,      // n crowns (mission)
        Secret,      // the secret level of world n (1-based, Worlds.Secret) beaten in normal or hard
        Gacha,       // won at the slot machine of the menu room (GameUI.Slot); n = rarity (Gacha.Rarities)
    }

    /// <summary>Extra drawing on a cue-ball skin (Texture), in the pattern color. Keywords in the skins file: Gacha.PatternKeys.</summary>
    public enum Pattern { None, Spots, Stripes, Halves, Checker, Zigzag, Dots, Rings, Stars }

    /// <summary>A ball or cue skin: name + how it unlocks. Cues: append new ones at the end, the chosen cue is saved by index;
    /// ball skins live in Resources/Skins/balls.txt and are saved by name (Gacha.Id).</summary>
    public class Unlockable
    {
        public string name;
        public Req req;
        public int n;

        public string Key => $"MiniPool.bought.{GetType().Name}.{name}"; // bought (CloudSync syncs it)

        public bool Open => req switch
        {
            Req.Free => true,
            Req.World => GameManager.WorldDone(n - 1, GameManager.Beaten),
            Req.WorldCrowns => GameManager.WorldDone(n - 1, GameManager.Crown),
            Req.HardWorld => GameManager.WorldDone(n - 1, GameManager.HardDone),
            Req.Coins or Req.Gacha => PlayerPrefs.GetInt(Key, 0) == 1,
            Req.Levels => GameManager.Count(GameManager.Beaten) >= n,
            Req.HardLevels => GameManager.Count(GameManager.HardDone) >= n,
            Req.Crowns => GameManager.Count(GameManager.Crown) >= n,
            Req.Secret => GameManager.Beaten(Worlds.Secret(n - 1)),
            _ => false,
        };

        /// <summary>Locked and for sale: a click buys it (Buy).</summary>
        public bool ForSale => req == Req.Coins && !Open;

        public string Requirement => req switch
        {
            Req.World => $"Finisci il Mondo {n} (normale o difficile)",
            Req.WorldCrowns => $"Corona in tutti i livelli del Mondo {n}",
            Req.HardWorld => $"Finisci il Mondo {n} in difficile",
            Req.Coins => $"{n} monete (ne hai {GameManager.Coins})",
            Req.Levels => $"Finisci {n} livelli in normale o difficile ({GameManager.Count(GameManager.Beaten)}/{n})",
            Req.HardLevels => $"Finisci {n} livelli in difficile ({GameManager.Count(GameManager.HardDone)}/{n})",
            Req.Crowns => $"Conquista {n} corone ({GameManager.Count(GameManager.Crown)}/{n})",
            Req.Secret => $"Finisci il livello segreto del Mondo {n}",
            Req.Gacha => $"Gacha · {Gacha.Rarities[Mathf.Clamp(n, 0, 3)]}",
            _ => "",
        };

        /// <summary>Spends the coins and unlocks it; false = not for sale or not enough coins.</summary>
        public bool Buy()
        {
            if (!ForSale || GameManager.Coins < n) return false;
            GameManager.Coins -= n;
            PlayerPrefs.SetInt(Key, 1);
            PlayerPrefs.Save();
            return true;
        }
    }

    // cue-ball skins: body color + equator band (band = body for a plain ball) + an optional pattern (Texture)
    public class Skin : Unlockable
    {
        public Color body, band, patternColor = Color.white;
        public Pattern pattern;

        /// <summary>An image wrapped around the ball instead of colors and pattern: Resources/Skins/Images/&lt;image&gt;.png,
        /// equirectangular 2:1 (Tools/make_ball_skins.py, or a photo from MiniPool > Skin palline); null = none.</summary>
        public string image;

        /// <summary>Legendary slot machine skins glow (emission).</summary>
        public bool Glow => req == Req.Gacha && n == 3;
    }

    public static bool Unlocked(int s) => Skins[s].Open;

    public static string Requirement(int s) => Skins[s].Requirement;

    // cue skins: colors of the Cue model's parts (Blender materials CueWood, CueButt, CueWrap, CueTip), unlocked like the balls;
    // they hang on the room's rack (LevelBuilder.Room), one slot each.
    // Stats (1 = the starting cue; CueController.Fire): power = shot speed, spin = how far the tip offset reaches,
    // control = mouse travel for the same power / tip (more = finer). Power and spin never go below 1: every level stays
    // doable with any cue; the trade-off is control.
    public class CueSkin : Unlockable
    {
        public Color wood, butt, wrap, tip;
        public float power = 1, spin = 1, control = 1;
    }

    public static readonly CueSkin[] Cues =
    {
        new() { name = "Acero", wood = new(0.85f, 0.7f, 0.45f), butt = new(0.08f, 0.05f, 0.04f), wrap = new(0.15f, 0.15f, 0.17f), tip = new(0.15f, 0.3f, 0.7f) },
        new() { name = "Ciliegio", wood = new(0.62f, 0.25f, 0.15f), butt = new(0.95f, 0.9f, 0.8f), wrap = new(0.55f, 0.08f, 0.1f), tip = new(0.15f, 0.3f, 0.7f), power = 1.05f, control = 0.95f },
        new() { name = "Ebano", wood = new(0.12f, 0.1f, 0.1f), butt = new(0.85f, 0.65f, 0.25f), wrap = new(0.08f, 0.08f, 0.08f), tip = new(0.85f, 0.65f, 0.25f), req = Req.World, n = 1, power = 1.1f, spin = 1.05f, control = 0.9f },
        new() { name = "Smeraldo", wood = new(0.1f, 0.58f, 0.38f), butt = new(0.05f, 0.2f, 0.14f), wrap = new(1f, 0.78f, 0.3f), tip = new(1f, 0.78f, 0.3f), req = Req.WorldCrowns, n = 1, spin = 1.2f },
        new() { name = "Laguna", wood = new(0.2f, 0.75f, 0.78f), butt = new(1f, 0.62f, 0.25f), wrap = new(0.96f, 0.84f, 0.62f), tip = new(1f, 0.62f, 0.25f), req = Req.World, n = 2, power = 1.05f, spin = 1.1f, control = 1.1f },
        new() { name = "Reale", wood = new(0.42f, 0.1f, 0.68f), butt = new(1f, 0.8f, 0.2f), wrap = new(0.25f, 0.05f, 0.4f), tip = new(1f, 0.8f, 0.2f), req = Req.WorldCrowns, n = 2, power = 1.15f, spin = 1.15f },
        new() { name = "Quercia", wood = new(0.7f, 0.5f, 0.28f), butt = new(0.3f, 0.18f, 0.08f), wrap = new(0.2f, 0.35f, 0.15f), tip = new(0.15f, 0.3f, 0.7f), req = Req.Coins, n = 200, control = 1.25f },
        new() { name = "Rubino", wood = new(0.75f, 0.08f, 0.15f), butt = new(0.1f, 0.05f, 0.05f), wrap = new(0.95f, 0.9f, 0.85f), tip = new(0.95f, 0.9f, 0.85f), req = Req.Coins, n = 400, power = 1.15f, control = 0.85f },
        new() { name = "Tramonto", wood = new(1f, 0.55f, 0.3f), butt = new(0.55f, 0.15f, 0.5f), wrap = new(1f, 0.85f, 0.4f), tip = new(0.55f, 0.15f, 0.5f), req = Req.World, n = 3, power = 1.1f, spin = 1.1f },
        new() { name = "Tuono", wood = new(0.25f, 0.28f, 0.38f), butt = new(1f, 0.9f, 0.2f), wrap = new(0.1f, 0.1f, 0.15f), tip = new(1f, 0.9f, 0.2f), req = Req.HardLevels, n = 10, power = 1.2f, control = 0.85f },
        new() { name = "Spirale", wood = new(0.95f, 0.95f, 0.95f), butt = new(0.9f, 0.2f, 0.5f), wrap = new(0.2f, 0.7f, 0.9f), tip = new(0.9f, 0.2f, 0.5f), req = Req.Crowns, n = 15, spin = 1.25f, control = 0.95f },
        new() { name = "Leggenda", wood = new(0.08f, 0.08f, 0.1f), butt = new(1f, 0.8f, 0.2f), wrap = new(1f, 0.8f, 0.2f), tip = new(0.9f, 0.1f, 0.1f), req = Req.HardWorld, n = 3, power = 1.2f, spin = 1.2f, control = 1.1f },
        // secret levels (Worlds.Secret): one cue per world, the best all-round ones
        new() { name = "Lord", wood = new(0.3f, 0.1f, 0.06f), butt = new(0.05f, 0.25f, 0.15f), wrap = new(1f, 0.8f, 0.25f), tip = new(1f, 0.8f, 0.25f), req = Req.Secret, n = 1, power = 1.15f, spin = 1.15f, control = 1.15f },
        new() { name = "Gondola", wood = new(0.06f, 0.06f, 0.08f), butt = new(0.85f, 0.15f, 0.15f), wrap = new(0.95f, 0.95f, 0.95f), tip = new(0.2f, 0.75f, 0.78f), req = Req.Secret, n = 2, power = 1.15f, spin = 1.25f, control = 1.15f },
        new() { name = "Neon", wood = new(0.95f, 0.2f, 0.65f), butt = new(0.1f, 0.05f, 0.2f), wrap = new(0.2f, 0.95f, 1f), tip = new(1f, 0.85f, 0.2f), req = Req.Secret, n = 3, power = 1.25f, spin = 1.2f, control = 1.15f },
    };

    public static bool CueUnlocked(int s) => Cues[s].Open;

    public static string CueRequirement(int s) => Cues[s].Requirement;

    public static int SelectedCue
    {
        get { int s = Mathf.Clamp(PlayerPrefs.GetInt("MiniPool.cue", 0), 0, Cues.Length - 1); return CueUnlocked(s) ? s : 0; }
        set { PlayerPrefs.SetInt("MiniPool.cue", value); PlayerPrefs.Save(); }
    }

    /// <summary>Colors a spawned Cue model (LevelBuilder.Visual) with cue skin s; dark = locked (a dark silhouette).</summary>
    public static void PaintCue(GameObject cue, int s, bool dark = false)
    {
        var k = Cues[s];
        foreach (var r in cue.GetComponentsInChildren<Renderer>())
            r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, m =>
            {
                if (!m) return m;
                Color? c = m.name switch { "CueWood" => k.wood, "CueButt" => k.butt, "CueWrap" => k.wrap, "CueTip" => k.tip,
                    "CueFerrule" => new Color(0.95f, 0.93f, 0.85f), _ => null };
                return c is { } col ? LevelBuilder.Mat(m.name, dark ? Color.Lerp(Color.black, col, 0.12f) : col) : m;
            });
    }

    static Skin[] skins;

    /// <summary>Cue-ball skins from Resources/Skins/balls.txt (Gacha.Parse; MiniPool > Skin palline edits it). The first one is
    /// the starting skin.</summary>
    public static Skin[] Skins
    {
        get
        {
            if (skins != null) return skins;
            var list = Gacha.Parse(Resources.Load<TextAsset>("Skins/balls")?.text);
            if (list.Count == 0) list.Add(new Skin { name = "Classica", body = Colors[0], band = Colors[0] });
            return skins = list.ToArray();
        }
    }

    /// <summary>The skins file changed (editor window): read it again and remake the cue-ball textures.</summary>
    public static void ReloadSkins()
    {
        skins = null;
        var old = new List<int>();
        foreach (var k in cache.Keys) if (k < 0) old.Add(k);
        foreach (var k in old) cache.Remove(k);
    }

    const string SkinKey = "MiniPool.skinId"; // Gacha.Id of the chosen skin's name: an int (CloudSync syncs ints), survives reordering the file
    // the skins' order before the file: an old save ("MiniPool.skin" = index) still finds its skin
    static readonly string[] OldOrder = { "Classica", "Perla", "Oceano", "Menta", "Ciliegia", "Oro", "Lava", "Notte", "Smeraldo", "Reale",
        "Ghiaccio", "Pesca", "Lime", "Corallo", "Fenicottero", "Bronzo", "Laguna", "Tramonto", "Tempesta", "Vulcano", "Diamante", "Corona",
        "Abisso", "Fenice", "Gentiluomo", "Murano", "Jackpot" };

    public static int SelectedSkin
    {
        get
        {
            int id = PlayerPrefs.HasKey(SkinKey) ? PlayerPrefs.GetInt(SkinKey) : Gacha.Id(OldOrder[Mathf.Clamp(PlayerPrefs.GetInt("MiniPool.skin", 0), 0, OldOrder.Length - 1)]);
            int s = System.Array.FindIndex(Skins, k => Gacha.Id(k.name) == id);
            return s >= 0 && Unlocked(s) ? s : 0;
        }
        set { PlayerPrefs.SetInt(SkinKey, Gacha.Id(Skins[value].name)); PlayerPrefs.Save(); }
    }
    // grey ball (`*` in the level): plain, no number, only there to move the cue around without a foul
    public const int Grey = 16;
    static readonly Color GreyColor = new(0.55f, 0.55f, 0.57f);

    // main color of ball n (stripes: their band); shortcut: online every cue ball gets the local skin, pass the owner's if it shows
    public static Color ColorOf(int n) => n == 0 ? Skins[SelectedSkin].body : n == Grey ? GreyColor : Colors[n > 8 ? n - 8 : n];

    // n = 0 is the cue ball with the chosen skin
    public static Material Material(int n)
    {
        if (n == 0) return CueMaterial(SelectedSkin);
        if (n == Grey) return Cached(n, () => Texture(0, GreyColor, GreyColor));
        var color = Colors[n <= 8 ? n : n - 8];
        return Cached(n, () => Texture(n, n > 8 ? Colors[0] : color, color));
    }

    public static Material CueMaterial(int skin) => Cached(-1 - skin, () => SkinTexture(Skins[skin]), Skins[skin].Glow);

    /// <summary>The texture of a cue-ball skin (also the editor window's preview).</summary>
    // an image skin whose file is missing falls back to its colors (Resources.Load gives a real null, so ?? is safe)
    public static Texture2D SkinTexture(Skin s) =>
        (s.image != null ? Resources.Load<Texture2D>(ImageFolder + s.image) : null) ?? Texture(0, s.body, s.band, s.pattern, s.patternColor);

    public const string ImageFolder = "Skins/Images/";

    // multiplayer player colors (lobby and scoreboard)
    public static readonly Color[] PlayerColors =
    {
        new(0.95f, 0.25f, 0.25f), new(0.2f, 0.5f, 1f), new(0.2f, 0.8f, 0.35f), new(1f, 0.82f, 0.1f),
        new(0.7f, 0.35f, 1f), new(1f, 0.55f, 0.1f), new(0.1f, 0.85f, 0.9f), new(1f, 0.45f, 0.75f),
    };

    static readonly Dictionary<Material, Material> ghosts = new();

    // see-through copy (URP Lit, transparent): the ball in hand online, the editors' boxes and grid
    public static Material Ghost(Material src)
    {
        if (ghosts.TryGetValue(src, out var g) && g) return g;
        g = new Material(src);
        g.SetFloat("_Surface", 1); // transparent
        g.SetFloat("_Blend", 0);   // alpha
        g.SetOverrideTag("RenderType", "Transparent");
        // premultiplied, as URP saves a transparent Lit: the build only ships that keyword set (Resources/BuildShaders/LitTransparent.mat),
        // a different one has no variant in the player and renders opaque (the editor grid became a white sheet)
        g.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        g.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        g.SetFloat("_ZWrite", 0);
        g.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        g.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        g.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        var c = g.color;
        c.a = 0.3f;
        g.color = c;
        return ghosts[src] = g;
    }

    static Material Cached(int key, System.Func<Texture2D> texture, bool glow = false)
    {
        if (cache.TryGetValue(key, out var m) && m) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { mainTexture = texture() };
        m.SetFloat("_Smoothness", 0.5f); // stylized: a soft highlight, not a mirror
        if (glow) // legendary skins: the texture itself glows
        {
            // shortcut: _EMISSION is turned on at runtime and a build may strip that variant; if a legendary looks flat in a
            // build, add a Lit material with Emission on to Resources/BuildShaders
            m.EnableKeyword("_EMISSION");
            m.SetTexture("_EmissionMap", m.mainTexture);
            m.SetColor("_EmissionColor", Color.white * 0.55f);
        }
        return cache[key] = m;
    }

    // a skin's pattern over body and band: big flat shapes that read on a 16-sided ball (texture x = around, y = pole to pole)
    static void Draw(Color[] px, Pattern p, Color c, bool hasBand)
    {
        void Dot(int cx, int cy, int r) // a disc on the sphere: wider in the texture toward the poles, where it narrows
        {
            float wide = 1 / Mathf.Max(0.4f, Mathf.Cos(Mathf.Abs(cy - H / 2f) / H * Mathf.PI));
            int rx = Mathf.CeilToInt(r * wide);
            for (int y = -r; y <= r; y++)
                for (int x = -rx; x <= rx; x++)
                    if (cy + y >= 0 && cy + y < H && x / wide * (x / wide) + y * y <= r * r) px[(cy + y) * W + ((cx + x) % W + W) % W] = c;
        }
        void Star(int cx, int cy, int r) // five points, one up
        {
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                {
                    float a = Mathf.Atan2(x, y) * Mathf.Rad2Deg + 360, f = Mathf.Abs(a % 72 - 36) / 36; // 1 = a point, 0 = between two
                    if (cy + y >= 0 && cy + y < H && Mathf.Sqrt(x * x + y * y) <= Mathf.Lerp(r * 0.45f, r, f)) px[(cy + y) * W + ((cx + x) % W + W) % W] = c;
                }
        }
        switch (p)
        {
            case Pattern.Spots: // two rings of 8 dots, above / below the band (the secret skins)
                for (int k = 0; k < 16; k++)
                {
                    int cx = (k % 8) * W / 8 + (k < 8 ? 0 : W / 16), cy = k < 8 ? H * 41 / 50 : H * 9 / 50;
                    for (int y = -16; y <= 16; y++)
                        for (int x = -27; x <= 27; x++) // wider in the texture: it narrows toward the poles
                            if (x * x * 256 / 729 + y * y <= 256) px[(cy + y) * W + (cx + x + W) % W] = c;
                }
                return;
            case Pattern.Dots: // polka dots all over
                for (int row = 0; row < 4; row++)
                    for (int k = 0; k < 7; k++) Dot(k * W / 7 + row % 2 * W / 14, H * (row * 2 + 1) / 8, 13);
                return;
            case Pattern.Stars: // stars along the equator, smaller ones above and below between them
                for (int k = 0; k < 6; k++)
                {
                    Star(k * W / 6, H / 2, 30);
                    Star(k * W / 6 + W / 12, k % 2 == 0 ? H * 4 / 5 : H / 5, 20);
                }
                return;
        }
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool band = hasBand && y > H * 0.3f && y < H * 0.7f;
                bool on = p switch
                {
                    Pattern.Stripes => !band && x * 12 / W % 2 == 1,                                     // 6 stripes pole to pole
                    Pattern.Halves => !band && y > H / 2,                                                 // the top half
                    Pattern.Checker => !band && (x * 8 / W + y * 4 / H) % 2 == 1,                         // 8 x 4 squares
                    Pattern.Zigzag => Mathf.Abs(y - H / 2f - (Mathf.PingPong(x * 20f / W, 1) - 0.5f) * H * 0.24f) < H * 0.05f, // across the equator
                    Pattern.Rings => Mathf.Abs(y - H * 0.18f) < 6 || Mathf.Abs(y - H * 0.82f) < 6 || hasBand && Mathf.Abs(Mathf.Abs(y - H / 2f) - H * 0.2f) < 5,
                    _ => false,
                };
                if (on) px[y * W + x] = c;
            }
    }

    static Texture2D Texture(int n, Color body, Color bandColor, Pattern pattern = Pattern.None, Color patternColor = default)
    {
        var white = Colors[0];
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool band = y > H * 0.3f && y < H * 0.7f;
                px[y * W + x] = band ? bandColor : body;
            }

        if (n > 0)
            foreach (int cx in new[] { W / 4, 3 * W / 4 })
            {
                for (int y = -DiscRadius; y <= DiscRadius; y++)
                    for (int x = -DiscRadius; x <= DiscRadius; x++)
                        if (x * x + y * y <= DiscRadius * DiscRadius) px[(H / 2 + y) * W + cx + x] = white;
                DrawNumber(px, n, cx, H / 2);
            }

        if (pattern != Pattern.None) Draw(px, pattern, patternColor, body != bandColor);

        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Ball" + n, anisoLevel = 4 };
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static void DrawNumber(Color[] px, int n, int cx, int cy)
    {
        string s = n.ToString();
        int glyphW = 5 * Pixel, gap = Pixel, total = s.Length * glyphW + (s.Length - 1) * gap;
        int left = cx - total / 2, top = cy + 7 * Pixel / 2;
        for (int i = 0; i < s.Length; i++)
        {
            var g = Font[s[i] - '0'];
            for (int row = 0; row < 7; row++)
                for (int col = 0; col < 5; col++)
                {
                    if ((g[row] >> (4 - col) & 1) == 0) continue;
                    for (int dy = 0; dy < Pixel; dy++)
                        for (int dx = 0; dx < Pixel; dx++)
                            px[(top - row * Pixel - dy) * W + left + i * (glyphW + gap) + col * Pixel + dx] = Color.black;
                }
        }
    }
}
