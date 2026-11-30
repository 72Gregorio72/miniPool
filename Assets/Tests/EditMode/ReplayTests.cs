using System.Linq;
using NUnit.Framework;
using UnityEngine;

// Replay.cs: a session recorded as physics steps (uneven frame dt) and shots, written to text and read back, plays to exactly
// the same ball positions on a freshly built level.
public class ReplayTests
{
    static Vector3[] Play(Replay r, string name)
    {
        var lv = LevelBuilder.Build(r.text, name);
        try
        {
            var cue = lv.balls.First(b => b.number == 0);
            foreach (var e in r.events) Replay.Apply(lv, cue, e);
            return lv.balls.Select(b => b.transform.position).ToArray();
        }
        finally { Object.DestroyImmediate(lv.root.gameObject); }
    }

    [Test] public void SavedSession_ReplaysToExactlyTheSamePositions()
    {
        // Arrange: two shots with spin and a raised cue, frames of uneven length (as a real game)
        var rec = new Replay { level = 1, text = Resources.Load<TextAsset>("Levels/level01").text, date = "2026-11-30 12:00" };
        float[] frames = { 0.0167f, 0.0071f, 0.0213f, 0.0333f, 0.0049f, 0.05f };
        rec.Add(Replay.Kind.Load);
        rec.Shot(new Vector3(0.96f, 0, 0.28f).normalized, 30, 0.2f, -0.3f, 12);
        for (int i = 0; i < 300; i++) rec.Step(frames[i % frames.Length]);
        rec.Add(Replay.Kind.End);
        rec.Shot(new Vector3(-1, 0, 0.15f).normalized, 22, -0.1f, 0.25f, 0);
        for (int i = 0; i < 300; i++) rec.Step(frames[(i * 7) % frames.Length]);
        rec.Add(Replay.Kind.End);

        // Act
        var played = Play(rec, "ReplayRecord");
        var copy = Replay.Read(rec.Write());
        var replayed = Play(copy, "ReplayPlay");

        // Assert
        Assert.AreEqual(rec.events.Count, copy.events.Count);
        Assert.AreEqual((1, 2), (copy.level, copy.Shots));
        for (int i = 0; i < played.Length; i++)
            Assert.IsTrue(played[i].x == replayed[i].x && played[i].y == replayed[i].y && played[i].z == replayed[i].z, $"ball {i}: {played[i]} vs {replayed[i]}");
        var start = LevelBuilder.Build(rec.text, "ReplayStart");
        bool moved = start.balls.Select(b => b.transform.position).Where((p, i) => p != played[i]).Any();
        Object.DestroyImmediate(start.root.gameObject);
        Assert.IsTrue(moved, "the shots moved something");
    }

    [Test] public void Read_NotAReplay_ReturnsNull()
    {
        Assert.IsNull(Replay.Read("#####\n#0.8#\n#####"));
        Assert.IsNull(Replay.Read("minipool-replay 1\nlivello 1\nd zzz\ntesto\n#0#"));
    }
}
