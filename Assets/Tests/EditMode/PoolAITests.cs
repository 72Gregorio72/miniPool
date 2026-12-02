using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

public class PoolAITests
{
    LevelBuilder.Level lv;

    [TearDown] public void Clean() { if (lv?.root) Object.DestroyImmediate(lv.root.gameObject); lv = null; }

    [Test] public void GhostDir_AimsBehindTheBall()
    {
        // ball at the origin, pocket straight to the right: the cue ball must reach (-2R, 0)
        var d = PoolAI.GhostDir(new Vector3(-3, 0, 1), Vector3.zero, new Vector2(5, 0));
        var expected = (new Vector3(-2 * Ball.Radius, 0, 0) - new Vector3(-3, 0, 1)).normalized;
        Assert.Less(Vector3.Angle(d, expected), 0.01f);
        Assert.AreEqual(0, PoolAI.Cut(new Vector3(-3, 0, 0), Vector3.zero, new Vector2(5, 0)), 0.01f);
    }

    [Test] public void Candidates_SkipABlockedPot()
    {
        var skill = PoolAI.SkillOf(PoolAI.Level.Normale);
        var cue = new Vector3(-4, 0, 1); // off the line: the straight hit is another direction
        var ball = Vector3.zero;
        var pocket = new[] { new Vector2(5, 0) };
        var open = PoolAI.Candidates(cue, new[] { ball }, new[] { ball }, pocket, skill, new System.Random(1));
        var ghost = PoolAI.GhostDir(cue, ball, pocket[0]);
        Assert.AreEqual(skill.speeds.Length * skill.tips.Length, open.Count(s => Vector3.Angle(s.dir, ghost) < 0.01f));

        var blocker = new Vector3(-2, 0, 0.6f); // right on the cue ball's line
        var blocked = PoolAI.Candidates(cue, new[] { ball }, new[] { ball, blocker }, pocket, skill, new System.Random(1));
        Assert.AreEqual(1 + 4, blocked.Count); // only the straight hit and the random directions
    }

    [Test] public void Miss_StaysWithinTheDifficultyError()
    {
        var rng = new System.Random(7);
        foreach (PoolAI.Level l in System.Enum.GetValues(typeof(PoolAI.Level)))
        {
            var skill = PoolAI.SkillOf(l);
            var shot = new PoolAI.Shot { dir = Vector3.forward, speed = 10 };
            for (int i = 0; i < 500; i++)
            {
                var m = PoolAI.Miss(shot, skill, rng);
                Assert.LessOrEqual(Vector3.Angle(m.dir, shot.dir), skill.aimError + 1e-3f);
                Assert.AreEqual(10, m.speed, 10 * skill.speedError + 1e-4f);
            }
        }
        Assert.Greater(PoolAI.SkillOf(PoolAI.Level.Facile).aimError, PoolAI.SkillOf(PoolAI.Level.Difficile).aimError);
        Assert.Less(PoolAI.SkillOf(PoolAI.Level.Facile).shots, PoolAI.SkillOf(PoolAI.Level.Difficile).shots);
    }

    [Test] public void Difficile_PotsABallInFrontOfAPocket()
    {
        lv = LevelBuilder.Build("####O####\n#.......#\n#...1...#\n#.......#\n#.0.....#\n#.......#\n#########", "test");
        var cue = lv.balls.First(b => b.number == 0);
        var ball = lv.balls.First(b => b.number == 1);
        var skill = PoolAI.SkillOf(PoolAI.Level.Difficile);
        var pockets = lv.pockets.Select(p => p.center).ToList();
        var aims = new List<Vector3> { ball.transform.position };
        PoolAI.Shot best = default;
        float score = float.NegativeInfinity;
        var think = PoolAI.Think(lv, cue, new[] { cue.transform.position }, at => PoolAI.Candidates(at, aims, aims, pockets, skill, new System.Random(3)),
            r => r.potted.Contains(0) || r.lost.Count > 0 || r.firstHit != 1 ? -100 : r.potted.Contains(1) ? 100 : 0,
            skill.shots, (_, s, v) => (best, score) = (s, v), maxSeconds: 30);
        while (think.MoveNext()) { }
        Assert.AreEqual(100, score);
        Assert.AreEqual(2, lv.balls.Count(b => b.gameObject.activeSelf && !b.falling)); // the look-ahead put everything back

        // the chosen shot, played with the game's own simulation
        PoolPhysics.Shoot(cue, best.dir, best.speed, best.tip.x, best.tip.y);
        for (int i = 0; i < 600; i++) PoolPhysics.Simulate(lv, 0.02f);
        Assert.IsTrue(ball.pocket != null, "ball 1 potted");
        Assert.IsTrue(cue.pocket == null && cue.transform.position.y > 0, "cue ball still on the table");
    }
}
