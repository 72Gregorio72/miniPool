using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// Gamepad logic without a pad (GamepadInput, Keys.Bind): directions, menu repeat, the trigger shot, the grid step, rebinding.
public class GamepadTests
{
    [Test]
    public void Dir_DominantAxis_DeadzoneIsZero()
    {
        Assert.AreEqual(Vector2Int.zero, GamepadInput.Dir(new Vector2(0.3f, 0.2f)));
        Assert.AreEqual(Vector2Int.right, GamepadInput.Dir(new Vector2(0.9f, 0.4f)));
        Assert.AreEqual(Vector2Int.down, GamepadInput.Dir(new Vector2(0.2f, -0.8f)));
    }

    [Test]
    public void Repeat_StepsOnPush_ThenAfterDelay_ThenAtRate()
    {
        var r = new GamepadInput.Repeat();
        Assert.AreEqual(Vector2Int.right, r.Step(Vector2Int.right, 0));
        Assert.AreEqual(Vector2Int.zero, r.Step(Vector2Int.right, GamepadInput.RepeatDelay - 0.01f));
        Assert.AreEqual(Vector2Int.right, r.Step(Vector2Int.right, GamepadInput.RepeatDelay));
        Assert.AreEqual(Vector2Int.zero, r.Step(Vector2Int.right, GamepadInput.RepeatDelay + GamepadInput.RepeatRate / 2));
        Assert.AreEqual(Vector2Int.right, r.Step(Vector2Int.right, GamepadInput.RepeatDelay + GamepadInput.RepeatRate));
        Assert.AreEqual(Vector2Int.zero, r.Step(Vector2Int.zero, 1));
        Assert.AreEqual(Vector2Int.up, r.Step(Vector2Int.up, 1.01f)); // a new direction steps at once
    }

    [Test]
    public void Trigger_SpringingBack_ShootsWithThePull()
    {
        var t = new GamepadInput.Trigger();
        Assert.AreEqual(0.8f, t.Pull(0.8f, 0, out float fire), 1e-5f);
        Assert.AreEqual(0, fire);
        Assert.IsTrue(t.Held);
        t.Pull(0.8f, 0.5f, out fire);
        t.Pull(0.5f, 0.52f, out fire); // let go: a few frames through lower values
        t.Pull(0.2f, 0.54f, out fire);
        Assert.AreEqual(0, fire);
        t.Pull(0, 0.56f, out fire);
        Assert.AreEqual(0.8f, fire, 1e-5f);
        Assert.IsFalse(t.Held);
    }

    [Test]
    public void Trigger_EasedDownSlowly_ShootsSofter()
    {
        var t = new GamepadInput.Trigger();
        t.Pull(0.9f, 0, out _);
        t.Pull(0.4f, 1, out _); // held at 0.4 longer than the window
        t.Pull(0.4f, 1 + GamepadInput.Trigger.Window * 2, out _);
        t.Pull(0, 1 + GamepadInput.Trigger.Window * 2 + 0.02f, out float fire);
        Assert.AreEqual(0.4f, fire, 1e-5f);
    }

    [Test]
    public void Trigger_Cancelled_NoShotUntilPressedAgain()
    {
        var t = new GamepadInput.Trigger();
        t.Pull(0.7f, 0, out _);
        t.Cancel();
        Assert.IsFalse(t.Held);
        Assert.AreEqual(0, t.Pull(0.7f, 0.1f, out _));
        t.Pull(0, 0.2f, out float fire);
        Assert.AreEqual(0, fire);
        Assert.AreEqual(0.5f, t.Pull(0.5f, 0.3f, out _), 1e-5f);
        Assert.IsTrue(t.Held);
    }

    // 3 × 3 grid, 100 px apart, index = row * 3 + column, row 0 at the top
    static List<Vector2> Grid()
    {
        var g = new List<Vector2>();
        for (int r = 0; r < 3; r++)
        for (int c = 0; c < 3; c++)
            g.Add(new Vector2(c * 100, -r * 100));
        return g;
    }

    [Test]
    public void Nearest_StepsAlongTheGrid()
    {
        var g = Grid();
        Assert.AreEqual(7, GamepadInput.Nearest(g, 4, Vector2.down));
        Assert.AreEqual(1, GamepadInput.Nearest(g, 4, Vector2.up));
        Assert.AreEqual(5, GamepadInput.Nearest(g, 4, Vector2.right));
        Assert.AreEqual(-1, GamepadInput.Nearest(g, 2, Vector2.right));
        Assert.AreEqual(-1, GamepadInput.Nearest(g, -1, Vector2.right));
    }

    [Test]
    public void Nearest_PrefersStraightOverCloserDiagonal()
    {
        var pts = new List<Vector2> { Vector2.zero, new(60, -60), new(0, -110) };
        Assert.AreEqual(2, GamepadInput.Nearest(pts, 0, Vector2.down));
    }

    [Test]
    public void Bind_UsedButtonSwaps()
    {
        var map = new Dictionary<Keys.Act, int> { [Keys.Act.Undo] = 7, [Keys.Act.TopView] = 4 };
        int Get(Keys.Act a) => map.TryGetValue(a, out var v) ? v : -1;
        void Set(Keys.Act a, int v) => map[a] = v;
        Keys.Bind(Keys.Act.Undo, 4, Get, Set);
        Assert.AreEqual(4, Get(Keys.Act.Undo));
        Assert.AreEqual(7, Get(Keys.Act.TopView));
        Keys.Bind(Keys.Act.Restart, 9, Get, Set); // a free button: nobody else changes
        Assert.AreEqual(9, Get(Keys.Act.Restart));
        Assert.AreEqual(4, Get(Keys.Act.Undo));
    }

    [Test]
    public void Name_XboxCaps()
    {
        Assert.AreEqual("A", GamepadInput.Name(6));
        Assert.AreEqual("RB", GamepadInput.Name(11));
        Assert.AreEqual("—", GamepadInput.Name(-1));
    }
}
