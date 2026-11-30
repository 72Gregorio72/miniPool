using NUnit.Framework;
using UnityEngine;

// The touch buttons' drawn icons (GameUI.IconShape): every icon covers its center area and leaves the corners empty,
// and an R icon is its L mirrored.
public class TouchIconTests
{
    static readonly string[] Names = { "pause", "top", "undo", "lookL", "lookR", "aimL", "aimR", "plus", "minus", "home", "bin", "check", "frame", "back", "view",
        "build", "edit", "erase", "ballX", "grid", "pick", "fill", "rect", "mirror", "rotL", "rotR" };

    [Test]
    public void Icons_HaveInkInside_AndEmptyCorners()
    {
        foreach (var n in Names)
        {
            bool ink = false;
            for (float x = -0.6f; x <= 0.6f; x += 0.05f)
            for (float y = -0.6f; y <= 0.6f; y += 0.05f)
                ink |= GameUI.IconShape(n, new Vector2(x, y)) < 0;
            Assert.IsTrue(ink, n);
            Assert.Greater(GameUI.IconShape(n, new Vector2(0.97f, 0.97f)), 0, n);
            Assert.Greater(GameUI.IconShape(n, new Vector2(-0.97f, -0.97f)), 0, n);
        }
    }

    [Test]
    public void RightIcons_AreLeftMirrored()
    {
        var p = new Vector2(0.3f, 0.2f);
        Assert.AreEqual(GameUI.IconShape("aimL", new Vector2(-p.x, p.y)), GameUI.IconShape("aimR", p), 1e-6f);
        Assert.AreEqual(GameUI.IconShape("lookL", new Vector2(-p.x, p.y)), GameUI.IconShape("lookR", p), 1e-6f);
    }
}
