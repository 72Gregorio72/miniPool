using System.Collections.Generic;
using UnityEngine;

// Sand worm ('|') look: when its tile swallows a ball (PoolPhysics.SwallowedByWorm) the worm comes up under it with its mouth
// open, bites, flies along the ball's arc (PoolPhysics.WormPath: the mouth is the ball) with the body following the same
// path, spits the ball into the other worm's sand and dives after it. Look only, play mode only.
// shortcut: online clients don't get Carry (only the host simulates), there the ball flies alone; send it in the state if it matters
public class WormModule : MonoBehaviour
{
    public Transform worm, head, jawUp, jawDown;
    public Transform[] segments;
    public float spacing = 0.3f;   // body rings along the path
    public float open = 38f;       // jaws wide open, degrees each
    public float sink = 0.25f;     // a ring is hidden this far under the sand

    LevelBuilder.Level level;
    Vector3 from, to;
    float t, t0, total;
    readonly List<Vector3> path = new(); // the mouth's path, sampled every Step s from t = 0
    readonly List<float> length = new(); // arc length up to each sample
    const float Step = 0.01f;

    /// <summary>Comes up and carries the ball it has just swallowed (PoolPhysics); its clock is the level's physics time.</summary>
    public void Carry(Ball b, LevelBuilder.Level main)
    {
        level = main;
        t0 = main.time;
        from = b.launch;
        to = b.muzzle;
        total = PoolPhysics.WormTime(from, to);
        t = 0;
        path.Clear();
        length.Clear();
        float body = LevelBuilder.WormHinge + sink + 0.3f; // mouth to tail tip, then the tip under the sand
        for (int k = 0; k < segments.Length; k++) body += spacing * LevelBuilder.WormRing(k);
        float end = total + body / PoolPhysics.WormRiseSpeed; // after the dive the mouth goes straight down at that speed
        for (float s = 0; s <= end; s += Step)
        {
            var q = PoolPhysics.WormPath(from, to, s);
            length.Add(path.Count == 0 ? 0 : length[^1] + (q - path[^1]).magnitude);
            path.Add(q);
        }
        worm.gameObject.SetActive(true);
    }

    void Update()
    {
        if (!worm || !worm.gameObject.activeSelf) return;
        // its own clock since it took the ball (= the ball's ride in PoolPhysics), never the ball itself: another worm taking
        // the same ball later must not bring this one up again
        t = level != null ? level.time - t0 : float.MaxValue;
        if (t < 0 || t >= (path.Count - 1) * Step) { worm.gameObject.SetActive(false); return; } // under the sand again (or a rewind)
        float headS = At(t);
        Place(head, headS);
        // open coming up, bite, closed in flight, open to spit it out, closed going under
        float a = t < PoolPhysics.WormRise * 0.6f ? 1 - t / (PoolPhysics.WormRise * 0.6f)
            : t > total - PoolPhysics.WormDive && t < total + 0.15f ? Mathf.Sin((t - total + PoolPhysics.WormDive) / (PoolPhysics.WormDive + 0.15f) * Mathf.PI) : 0;
        jawUp.localRotation = Quaternion.Euler(-open * a, 0, 0);
        jawDown.localRotation = Quaternion.Euler(open * a, 0, 0);
        float back = LevelBuilder.WormHinge;
        for (int k = 0; k < segments.Length; k++)
        {
            Place(segments[k], headS - back);
            back += spacing * LevelBuilder.WormRing(k); // thinner rings closer together
        }
    }

    // arc length of the mouth at time t
    float At(float time)
    {
        float i = Mathf.Clamp(time / Step, 0, path.Count - 1);
        int i0 = Mathf.FloorToInt(i), i1 = Mathf.Min(i0 + 1, path.Count - 1);
        return Mathf.Lerp(length[i0], length[i1], i - i0);
    }

    // a part at arc length s along the path (before the start: straight down under the first worm), facing along it; hidden under the sand
    void Place(Transform part, float s)
    {
        Vector3 pos, dir;
        if (s <= 0) { pos = path[0] + Vector3.down * -s; dir = Vector3.up; }
        else
        {
            int i = length.BinarySearch(s);
            if (i < 0) i = Mathf.Max(~i - 1, 0);
            i = Mathf.Min(i, path.Count - 2);
            float k = (s - length[i]) / Mathf.Max(length[i + 1] - length[i], 1e-5f);
            pos = Vector3.LerpUnclamped(path[i], path[i + 1], k);
            dir = path[i + 1] - path[i];
            if (dir.sqrMagnitude < 1e-8f) dir = Vector3.down;
        }
        // its sand: the nearer worm's
        var near = (new Vector2(pos.x - from.x, pos.z - from.z).sqrMagnitude < new Vector2(pos.x - to.x, pos.z - to.z).sqrMagnitude ? from : to) - Vector3.up * Ball.Radius;
        part.gameObject.SetActive(pos.y > near.y - sink);
        // the top of the head toward the way back when it rises, up in flight (the path stays in one vertical plane)
        var flat = new Vector3(to.x - from.x, 0, to.z - from.z).normalized;
        var side = Vector3.Cross(Vector3.up, flat);
        part.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, Vector3.Cross(dir.normalized, side)));
    }
}
