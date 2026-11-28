using NUnit.Framework;
using UnityEngine;

// The touch layout text (GameUI.ParsePads / FormatPads): what Disponi pulsanti saves is what the game reads back.
public class PadLayoutTests
{
    [Test]
    public void FormatThenParse_KeepsDuplicatesSpotsAndScales()
    {
        var l = GameUI.DefaultPads();
        l.Add(new GameUI.PadItem { pad = GameUI.Pad.Undo, at = new Vector2(0.25f, 0.5f), scale = 1.4f });

        var back = GameUI.ParsePads(GameUI.FormatPads(l));

        Assert.AreEqual(l.Count, back.Count);
        Assert.AreEqual(2, back.FindAll(i => i.pad == GameUI.Pad.Undo).Count);
        Assert.AreEqual(new Vector2(0.25f, 0.5f), back[^1].at);
        Assert.AreEqual(1.4f, back[^1].scale, 1e-6f);
        Assert.IsFalse(back[0].Placed); // default spot survives as NaN
    }

    [Test]
    public void DefaultPads_HaveNoFineAimButtons()
    {
        var l = GameUI.DefaultPads();

        Assert.IsFalse(l.Exists(i => i.pad is GameUI.Pad.AimLeft or GameUI.Pad.AimRight));
    }

    [Test]
    public void Parse_Empty_IsDefaultLayout()
    {
        Assert.AreEqual(GameUI.DefaultPads().Count, GameUI.ParsePads("").Count);
    }

    [Test]
    public void Parse_WithoutPauseOrGarbage_AddsPauseAndSkipsBadEntries()
    {
        var l = GameUI.ParsePads("Undo:0.1:0.9:1;junk;Spin:0.5:0.5:1;Spin:0.6:0.5:1;Nope:1:1:1");

        Assert.AreEqual(1, l.FindAll(i => i.pad == GameUI.Pad.Spin).Count); // one cue ball only
        Assert.IsTrue(l.Exists(i => i.pad == GameUI.Pad.Pause));
        Assert.AreEqual(3, l.Count);
    }
}
