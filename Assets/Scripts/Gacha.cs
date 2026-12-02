using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// The gacha machine of the menu room (GameUI.Slot) and the cue-ball skins file (Resources/Skins/balls.txt) it draws from.
/// Pure: no MonoBehaviour, no PlayerPrefs (GachaTests). One spin rolls a rarity with the odds below, then a skin of that
/// rarity at random; the pool = every skin whose source is "slot &lt;rarity&gt;".
/// </summary>
public static class Gacha
{
    /// <summary>Rarities, from the most common: their names on screen and their keyword in the skins file.</summary>
    public static readonly string[] Rarities = { "Comune", "Non comune", "Rara", "Leggendaria" };
    public static readonly string[] RarityKeys = { "comune", "noncomune", "rara", "leggendaria" };
    public static readonly Color[] RarityColors = { new(0.85f, 0.87f, 0.9f), new(0.3f, 0.85f, 0.4f), new(0.25f, 0.55f, 1f), new(1f, 0.75f, 0.12f) };

    /// <summary>Odds of each rarity in percent (shown on screen). A rarity with no skin in the pool gets 0 and the rest share its part.</summary>
    public static readonly int[] Odds = { 62, 27, 9, 2 };

    /// <summary>Coins for one spin. A first win in normal pays 25 (Rules.Reward), with the crown 55, a replay 5: a spin is about
    /// four new levels, cheaper than the shop skins (150-600) but with 37 skins to collect it stays a long coin sink.</summary>
    public const int Price = 100;

    /// <summary>A duplicate gives back part of the spin.</summary>
    public static int Refund(int price) => price * 2 / 5;

    /// <summary>Rolls a rarity among those that have skins in the pool; -1 = the pool is empty.</summary>
    public static int Roll(System.Random rng, IList<BallArt.Skin> skins)
    {
        var w = Odds.Select((o, r) => skins.Any(s => InPool(s, r)) ? o : 0).ToArray();
        int total = w.Sum();
        if (total == 0) return -1;
        int x = rng.Next(total);
        for (int r = 0; r < w.Length; r++)
            if ((x -= w[r]) < 0) return r;
        return -1;
    }

    /// <summary>A skin of rarity r, every one with the same chance; -1 = none.</summary>
    public static int Pick(System.Random rng, IList<BallArt.Skin> skins, int r)
    {
        var all = Enumerable.Range(0, skins.Count).Where(i => InPool(skins[i], r)).ToList();
        return all.Count == 0 ? -1 : all[rng.Next(all.Count)];
    }

    static bool InPool(BallArt.Skin s, int r) => s.req == BallArt.Req.Gacha && s.n == r;

    /// <summary>One ball out of the machine: its rarity, its skin, new (else a duplicate, Refund back).</summary>
    public struct Pull { public int rarity, skin; public bool fresh; }

    /// <summary>count spins at once (×1, ×10): a skin already owned or won earlier in the same batch is a duplicate.
    /// Empty = the pool is empty.</summary>
    public static List<Pull> Spin(System.Random rng, IList<BallArt.Skin> skins, int count, Func<int, bool> owned)
    {
        var pulls = new List<Pull>();
        var got = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int r = Roll(rng, skins), s = r < 0 ? -1 : Pick(rng, skins, r);
            if (s < 0) return new List<Pull>();
            pulls.Add(new Pull { rarity = r, skin = s, fresh = !owned(s) && got.Add(s) });
        }
        return pulls;
    }

    /// <summary>Stable id of a skin from its name (FNV-1a): the chosen skin is saved by it, so reordering the file keeps it.</summary>
    public static int Id(string name)
    {
        uint h = 2166136261;
        foreach (char c in name) h = (h ^ c) * 16777619;
        return (int)h;
    }

    // ---------- the skins file ----------

    /// <summary>Pattern keywords in the file, in BallArt.Pattern order.</summary>
    public static readonly string[] PatternKeys = { "-", "pallini", "strisce", "mezza", "scacchi", "zigzag", "pois", "anelli", "stelle" };

    /// <summary>Source keywords in the file, in BallArt.Req order ("slot" = the slot machine, followed by the rarity).</summary>
    public static readonly string[] SourceKeys = { "libera", "mondo", "corone-mondo", "difficile-mondo", "monete", "livelli", "livelli-difficile", "corone", "segreto", "slot" };

    /// <summary>Skins from the file text: "name | body | band | pattern | pattern color | source [| foto image]" per line,
    /// # = comment. A bad line is skipped with a warning.</summary>
    public static List<BallArt.Skin> Parse(string text)
    {
        var list = new List<BallArt.Skin>();
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var f = line.Split('|').Select(x => x.Trim()).ToArray();
            var skin = f.Length is 6 or 7 ? ParseSkin(f) : null;
            if (skin == null) Debug.LogWarning("MiniPool: riga skin non valida: " + line);
            else list.Add(skin);
        }
        return list;
    }

    static BallArt.Skin ParseSkin(string[] f)
    {
        int pattern = Array.IndexOf(PatternKeys, f[3].ToLowerInvariant());
        var src = f[5].ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int req = src.Length > 0 ? Array.IndexOf(SourceKeys, src[0]) : -1;
        if (f[0].Length == 0 || pattern < 0 || req < 0 || !Hex(f[1], out var body) || !Hex(f[2], out var band)) return null;
        var pc = Color.white;
        if (pattern > 0 && !Hex(f[4], out pc)) return null;
        int n = 0;
        if (req == (int)BallArt.Req.Gacha) { if (src.Length != 2 || (n = Array.IndexOf(RarityKeys, src[1])) < 0) return null; }
        else if (req != 0 && (src.Length != 2 || !int.TryParse(src[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n))) return null;
        string image = null;
        if (f.Length == 7 && f[6] != "-")
        {
            var img = f[6].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (img.Length != 2 || img[0].ToLowerInvariant() != "foto") return null;
            image = img[1].Trim();
        }
        return new BallArt.Skin { name = f[0], body = body, band = band, pattern = (BallArt.Pattern)pattern, patternColor = pc, req = (BallArt.Req)req, n = n, image = image };
    }

    static bool Hex(string s, out Color c) => ColorUtility.TryParseHtmlString(s.StartsWith("#") ? s : "#" + s, out c);

    /// <summary>The file text for these skins: Header, then one line each (what the editor window saves).</summary>
    public static string Format(IEnumerable<BallArt.Skin> skins)
    {
        var sb = new StringBuilder(Header);
        foreach (var s in skins) sb.Append(Line(s)).Append('\n');
        return sb.ToString();
    }

    public static string Line(BallArt.Skin s)
    {
        string src = s.req == BallArt.Req.Gacha ? "slot " + RarityKeys[Mathf.Clamp(s.n, 0, 3)] : s.req == BallArt.Req.Free ? SourceKeys[0] : $"{SourceKeys[(int)s.req]} {s.n}";
        string pc = s.pattern == BallArt.Pattern.None ? "-" : "#" + ColorUtility.ToHtmlStringRGB(s.patternColor);
        string image = s.image != null ? " | foto " + s.image : "";
        return $"{s.name} | #{ColorUtility.ToHtmlStringRGB(s.body)} | #{ColorUtility.ToHtmlStringRGB(s.band)} | {PatternKeys[(int)s.pattern]} | {pc} | {src}{image}";
    }

    public const string Header =
@"# Skin della bianca (BallArt.Skins). Si modificano anche da Unity: MiniPool > Skin palline.
# Una skin per riga:   nome | corpo | fascia | disegno | colore disegno | come si ottiene
#   corpo, fascia     colori #RRGGBB (fascia = corpo: niente fascia)
#   disegno           - (nessuno), pallini, strisce, mezza (metà sopra del colore), scacchi, zigzag, pois, anelli, stelle
#   colore disegno    #RRGGBB, - se il disegno è -
#   come si ottiene   libera | mondo N | corone-mondo N | difficile-mondo N | monete N | livelli N | livelli-difficile N
#                     | corone N | segreto N | slot comune | slot noncomune | slot rara | slot leggendaria
#   foto (facoltativo) foto <nome> = l'immagine Skins/Images/<nome>.png avvolta sulla palla al posto di colori e disegno
#                     (equirettangolare 2:1; Tools/make_ball_skins.py, o Scegli foto… in MiniPool > Skin palline);
#                     il corpo resta il colore della palla per i cubetti in buca
# Slot machine: probabilità comune 62%, non comune 27%, rara 9%, leggendaria 2% (Gacha.Odds); le leggendarie brillano.
# Chi possiede una skin la ritrova per nome: non rinominare quelle già in gioco. La prima riga è quella di partenza.
";
}
