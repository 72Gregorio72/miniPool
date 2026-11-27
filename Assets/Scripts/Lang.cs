using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Italian (the text in the code) or English. The code keeps writing Italian; what reaches the screen goes through
/// <see cref="T"/>, which looks it up in Resources/Lang/en.txt (one "italian => english" per line, "{0}" = any text, itself
/// translated; "\n" = new line). A missing line stays Italian.</summary>
public static class Lang
{
    public static bool English
    {
        get => PlayerPrefs.GetInt("MiniPool.lang", Application.systemLanguage == SystemLanguage.Italian ? 0 : 1) == 1;
        set { PlayerPrefs.SetInt("MiniPool.lang", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    static Dictionary<string, string> exact;
    static List<(Regex it, string en)> patterns;
    static readonly Dictionary<string, string> cache = new();

    static void Load()
    {
        exact = new Dictionary<string, string>();
        patterns = new List<(Regex, string)>();
        var file = Resources.Load<TextAsset>("Lang/en");
        if (!file) return;
        Parse(file.text, exact, patterns);
    }

    /// <summary>Reads the table (public for the tests).</summary>
    public static void Parse(string text, Dictionary<string, string> exact, List<(Regex, string)> patterns)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            int sep = line.IndexOf(" => ", System.StringComparison.Ordinal); // not " = ": the texts have those
            if (line.StartsWith("#") || sep <= 0) continue;
            string it = line.Substring(0, sep).Replace("\\n", "\n"), en = line.Substring(sep + 4).Replace("\\n", "\n");
            if (!it.Contains("{0}")) { exact[it] = en; continue; }
            // "{n}" -> a lazy group; the rest literal
            var rx = "^" + Regex.Replace(Regex.Escape(it), @"\\\{(\d)}", m => $"(?<g{m.Groups[1].Value}>.+?)") + "$";
            patterns.Add((new Regex(rx, RegexOptions.Singleline), en));
        }
    }

    /// <summary>The text as the player reads it.</summary>
    public static string T(string it)
    {
        if (!English || string.IsNullOrEmpty(it)) return it;
        if (exact == null) Load();
        if (cache.TryGetValue(it, out var done)) return done;
        var en = Translate(it, exact, patterns);
        if (cache.Count > 2000) cache.Clear(); // texts with numbers in them (timers, scores) keep coming
        return cache[it] = en;
    }

    public static string Translate(string it, Dictionary<string, string> exact, List<(Regex it, string en)> patterns)
    {
        if (exact.TryGetValue(it, out var en)) return en;
        // lines, and help lines made of parts "a   ·   b", one by one
        if (it.Contains('\n')) return string.Join("\n", System.Array.ConvertAll(it.Split('\n'), l => Translate(l, exact, patterns)));
        if (it.Contains("   ·   ")) return string.Join("   ·   ", System.Array.ConvertAll(it.Split(new[] { "   ·   " }, System.StringSplitOptions.None), l => Translate(l, exact, patterns)));
        foreach (var (rx, to) in patterns)
        {
            var m = rx.Match(it);
            if (!m.Success) continue;
            return Regex.Replace(to, @"\{(\d)}", g => m.Groups["g" + g.Groups[1].Value] is { Success: true } x ? Translate(x.Value, exact, patterns) : g.Value);
        }
        return it;
    }

    // texts of the menu prefab as they were made (Italian), to switch back and forth
    static readonly Dictionary<Text, string> original = new();

    /// <summary>Translates every Text under root (the hand-made menu prefab), keeping the Italian to switch back.</summary>
    public static void Apply(Component root)
    {
        if (!root) return;
        foreach (var t in root.GetComponentsInChildren<Text>(true))
        {
            if (!original.TryGetValue(t, out var it)) original[t] = it = t.text;
            t.text = T(it);
        }
    }
}
