using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

public class LangTests
{
    static string En(string it)
    {
        var exact = new Dictionary<string, string>();
        var patterns = new List<(Regex, string)>();
        Lang.Parse(Resources.Load<TextAsset>("Lang/en").text, exact, patterns);
        return Lang.Translate(it, exact, patterns);
    }

    [Test] public void Exact() => Assert.AreEqual("Resume", En("Riprendi"));

    [Test] public void Missing_StaysItalian() => Assert.AreEqual("Parola che non c'è", En("Parola che non c'è"));

    [Test] public void Pattern_TranslatesItsParts() => Assert.AreEqual("Ball 3 lost: ball in hand for Player 2", En("Palla 3 persa: palla in mano a Giocatore 2"));

    [Test] public void Lines_AndHelpParts_OneByOne()
    {
        Assert.AreEqual("Record: 3 shots  ·  No lives used\n★ Crown unlocked", En("Record: 3 tiri  ·  Senza vite\n★ Corona sbloccata"));
        Assert.AreEqual("Left + mouse = aim   ·   Esc = menu", En("Sinistro + mouse = mira   ·   Esc = menu"));
    }

    [Test] public void Nested_Generic() => Assert.AreEqual("Player 1 (you) · solids  ◀", En("Giocatore 1 (tu) · piene  ◀"));

    [Test] public void Format_KeepsPlaceholder() => Assert.AreEqual("WORLD {0}", En("MONDO {0}"));
}
