using NUnit.Framework;
using UnityEngine;

// The Blender pockets are placed unscaled on the pocket tile (LevelBuilder.PocketModel): the import must keep
// make_models.py's size and axes (felt side = +z; corner: felt diagonal +x +z).
public class PocketModelTests
{
    static Bounds BoundsOf(string model)
    {
        var go = Object.Instantiate(Resources.Load<GameObject>("Models/" + model));
        try
        {
            var rends = go.GetComponentsInChildren<Renderer>();
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            return b;
        }
        finally { Object.DestroyImmediate(go); }
    }

    static void AssertBounds(Bounds b, Vector3 min, Vector3 max)
    {
        Assert.That(Vector3.Distance(b.min, min), Is.LessThan(0.01f), $"min {b.min:F3} != {min:F3}");
        Assert.That(Vector3.Distance(b.max, max), Is.LessThan(0.01f), $"max {b.max:F3} != {max:F3}");
    }

    [Test]
    public void PocketSide_ImportsAtDesignSizeWithFeltTowardPlusZ() =>
        // the pocket tile and SideArm (0.25) of each rail tile beside it; the cup (hole center z -0.02, radius 0.47 + rim 0.1) bulges out
        // behind the rail and, closed under the felt, reaches past the cushion nose (z 0.5) in front
        AssertBounds(BoundsOf("PocketSide"), new Vector3(-0.75f, -0.2f, -0.59f), new Vector3(0.75f, 0.39f, 0.55f));

    [Test]
    public void PocketCorner_ImportsAtDesignSizeWithFeltTowardPlusXPlusZ() =>
        // the pocket tile and CornerArm (0.8) of the rail tiles at +x and +z
        AssertBounds(BoundsOf("PocketCorner"), new Vector3(-0.5f, -0.2f, -0.5f), new Vector3(1.3f, 0.39f, 1.3f));
}
