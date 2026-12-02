using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

// The computer opponent of the offline matches (MultiplayerGame.Bot): ghost-ball candidates on every legal ball and pocket,
// each played to the end with the real physics (PoolPhysics.Outcome) and scored by the caller's rules; the best one is then
// spoiled by the difficulty's aim / speed error so the computer misses sometimes.
public static class PoolAI
{
    public enum Level { Facile, Normale, Difficile }
    public static readonly string[] Names = { "Facile", "Normale", "Difficile" };

    const string Key = "MiniPool.ai";
    /// <summary>The chosen difficulty (Multiplayer screen), remembered.</summary>
    public static Level Difficulty
    {
        get => (Level)Mathf.Clamp(PlayerPrefs.GetInt(Key, 1), 0, 2);
        set => PlayerPrefs.SetInt(Key, (int)value);
    }

    /// <summary>shots = candidates played ahead per turn, spots = cue ball places tried with ball in hand,
    /// aimError (degrees) / speedError (fraction) = the most the real shot strays from the chosen one.</summary>
    public struct Skill
    {
        public int shots, spots;
        public float aimError, speedError;
        public float[] speeds, tips; // tips: follow (+) / draw (-)
    }

    public static Skill SkillOf(Level l) => l switch
    {
        Level.Facile => new Skill { shots = 12, spots = 3, aimError = 2.5f, speedError = 0.15f, speeds = new[] { 8f, 15f }, tips = new[] { 0f } },
        Level.Normale => new Skill { shots = 50, spots = 6, aimError = 0.8f, speedError = 0.07f, speeds = new[] { 6f, 11f, 18f }, tips = new[] { 0f } },
        _ => new Skill { shots = 240, spots = 10, aimError = 0.1f, speedError = 0.02f, speeds = new[] { 5f, 9f, 15f, 24f }, tips = new[] { 0f, 0.3f, -0.3f } },
    };

    public struct Shot
    {
        public Vector3 dir;
        public float speed;
        public Vector2 tip;
    }

    const float MaxCut = 75; // degrees: thinner than this doesn't go in
    const float R = Ball.Radius;

    /// <summary>Ghost ball: the direction that sends the cue ball to touch `ball` on the side away from `pocket` (flat, y ignored).</summary>
    public static Vector3 GhostDir(Vector3 cue, Vector3 ball, Vector2 pocket)
    {
        var line = new Vector3(pocket.x - ball.x, 0, pocket.y - ball.z).normalized;
        var ghost = ball - line * (2 * R);
        var d = ghost - cue;
        d.y = 0;
        return d.normalized;
    }

    /// <summary>Degrees between the cue ball's path and the object ball's path to the pocket (0 = straight in).</summary>
    public static float Cut(Vector3 cue, Vector3 ball, Vector2 pocket) =>
        Vector3.Angle(GhostDir(cue, ball, pocket), new Vector3(pocket.x - ball.x, 0, pocket.y - ball.z));

    /// <summary>No ball of `others` within a ball's width of the segment from → to (flat).</summary>
    public static bool Clear(Vector3 from, Vector3 to, IEnumerable<Vector3> others)
    {
        var a = new Vector2(from.x, from.z);
        var ab = new Vector2(to.x, to.z) - a;
        float len2 = ab.sqrMagnitude;
        foreach (var o in others)
        {
            var p = new Vector2(o.x, o.z);
            if ((p - a).sqrMagnitude < 1e-4f || (p - a - ab).sqrMagnitude < 1e-4f) continue; // the ends themselves
            float t = len2 > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0;
            if ((a + ab * t - p).sqrMagnitude < (2 * R - 0.01f) * (2 * R - 0.01f)) return false; // the target touching the ghost ball isn't in the way
        }
        return true;
    }

    /// <summary>A pot from `cue` on `ball` into `pocket` that nothing blocks, not too thin.</summary>
    public static bool Open(Vector3 cue, Vector3 ball, Vector2 pocket, IEnumerable<Vector3> others, float maxCut = MaxCut)
    {
        if (Cut(cue, ball, pocket) > maxCut) return false;
        var ghost = ball - new Vector3(pocket.x - ball.x, 0, pocket.y - ball.z).normalized * (2 * R);
        return Clear(cue, ghost, others) && Clear(ball, new Vector3(pocket.x, ball.y, pocket.y), others);
    }

    /// <summary>The shots worth playing ahead, easiest first: every open pot of a target at every speed and tip of the skill,
    /// then a few random directions (safeties when nothing is open). others = every ball but the cue ball (targets too).</summary>
    public static List<Shot> Candidates(Vector3 cue, IList<Vector3> targets, IList<Vector3> others, IList<Vector2> pockets, Skill skill, System.Random rng)
    {
        var pots = new List<(float cut, Vector3 dir)>();
        foreach (var t in targets)
            foreach (var pk in pockets)
                if (Open(cue, t, pk, others)) pots.Add((Cut(cue, t, pk), GhostDir(cue, t, pk)));
        var list = new List<Shot>();
        foreach (var (_, dir) in pots.OrderBy(p => p.cut))
            foreach (var s in skill.speeds)
                foreach (var tip in skill.tips)
                    list.Add(new Shot { dir = dir, speed = s, tip = new Vector2(0, tip) });
        // a straight hit on every target, then random directions
        foreach (var t in targets)
        {
            var d = t - cue;
            d.y = 0;
            if (d.sqrMagnitude > 1e-6f) list.Add(new Shot { dir = d.normalized, speed = skill.speeds[skill.speeds.Length / 2] });
        }
        for (int i = 0; i < 4; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2;
            list.Add(new Shot { dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), speed = skill.speeds[rng.Next(skill.speeds.Length)] });
        }
        return list;
    }

    /// <summary>The shot as the computer really plays it: aim off by up to aimError degrees, speed off by up to speedError.</summary>
    public static Shot Miss(Shot shot, Skill skill, System.Random rng)
    {
        float Spread() => (float)(rng.NextDouble() * 2 - 1);
        shot.dir = Quaternion.Euler(0, Spread() * skill.aimError, 0) * shot.dir;
        shot.speed *= 1 + Spread() * skill.speedError;
        return shot;
    }

    /// <summary>Plays ahead the candidates of every spot (the cue ball's place: just where it is, or the ball in hand tries) and
    /// calls done(best spot, best shot, its score). Coroutine: frameMs of work per frame, at most maxSeconds in all.
    /// The cue ball is back where it was at every yield.</summary>
    public static IEnumerator Think(LevelBuilder.Level lv, Ball cue, IList<Vector3> spots, Func<Vector3, List<Shot>> candidates,
        Func<PoolPhysics.ShotResult, float> score, int budget, Action<Vector3, Shot, float> done, float frameMs = 6, float maxSeconds = 2)
    {
        var home = cue.transform.position;
        var frame = Stopwatch.StartNew();
        var total = Stopwatch.StartNew();
        float best = float.NegativeInfinity;
        Vector3 bestSpot = spots[0];
        Shot bestShot = default;
        int per = Mathf.Max(4, budget / spots.Count);
        foreach (var spot in spots)
        {
            foreach (var shot in candidates(spot).Take(per))
            {
                if (total.Elapsed.TotalSeconds > maxSeconds) break;
                if (frame.Elapsed.TotalMilliseconds > frameMs)
                {
                    cue.transform.position = home;
                    yield return null;
                    frame.Restart();
                }
                cue.transform.position = spot;
                float v = score(PoolPhysics.Outcome(lv, cue, shot.dir, shot.speed, shot.tip, 0));
                if (v > best) (best, bestSpot, bestShot) = (v, spot, shot);
            }
        }
        cue.transform.position = home;
        done(bestSpot, bestShot, best);
    }
}
