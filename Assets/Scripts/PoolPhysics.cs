using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Custom billiard physics on the table plane: sliding -> rolling transition, rolling resistance,
// spin (follow/draw/english), elastic ball-ball and lossy cushion impacts. PhysX can't do these well.
// Scale: 1 unit = 1/7 m (ball radius 0.25 ~ real 0.036 m), so accelerations are real values * 7.
// Floors: every cell has a height (LevelBuilder floors, ramps); a ball follows the ground under it and flies off a step down.
public static class PoolPhysics
{
    public const float G = 9.81f * 7f;
    public const float MuSlide = 0.2f;    // ball-cloth sliding friction
    public const float MuRoll = 0.01f;    // rolling resistance
    public const float SpinDecel = 10f;   // rad/s^2, vertical-axis spin friction
    public const float EBall = 0.95f;     // ball-ball restitution
    public const float ECushion = 0.75f;  // ball-cushion restitution
    public const float MuCushion = 0.2f;  // cushion friction (lets english change the rebound)
    const float R = Ball.Radius, MaxDt = 0.001f;

    // tipX/tipY: cue tip offset from the ball center in radii (-0.5..0.5); +X right english, +Y follow, -Y draw
    public const float SquirtDeg = 5f;     // squirt: degrees the cue ball leaves the aim line per unit of side tip (2.5° at max english), away from the english
    public const float MaxElevation = 70f; // cue butt raised up to this angle (massé)
    public const float MinElevation = 0f;  // no jump shot: the cue never goes below level
    public const float MuBall = 0.06f;     // ball-ball friction: throw

    // elevation: degrees the cue butt is raised. The cue pushes along its own axis at the tip offset, so a raised cue
    // with side english gives spin around an axis along the shot: the cloth then curves the ball toward the english (swerve, massé).
    // The downward part of the push goes into the cloth (no jump).
    public static void Shoot(Ball cue, Vector3 dir, float speed, float tipX, float tipY, float elevation = 0)
    {
        dir = Quaternion.Euler(0, -SquirtDeg * tipX, 0) * dir;
        float e = Mathf.Clamp(elevation, MinElevation, MaxElevation) * Mathf.Deg2Rad;
        var side = Vector3.Cross(Vector3.up, dir);                   // right of the shot
        var axis = dir * Mathf.Cos(e) - Vector3.up * Mathf.Sin(e);   // the cue's push direction
        var faceUp = Vector3.Cross(axis, side);                      // "up" on the ball as the cue sees it
        var r = (side * tipX + faceUp * tipY) * R;                   // where the tip hits, from the center
        cue.v = dir * (speed * Mathf.Cos(e));
        cue.w = Vector3.Cross(r, axis) * (speed * 2.5f / (R * R));  // solid sphere: I = 2/5 m R²
    }

    public struct CastHit
    {
        public float distance;
        public Ball ball;      // null = cushion (or nothing)
        public Vector3 normal; // at the contact, pointing back toward the moving ball
    }

    // Where a ball starting at `from` moving along `dir` first touches another ball or a cushion (for the aim guide).
    public static CastHit Cast(LevelBuilder.Level lv, Vector3 from, Vector3 dir, Ball ignore)
    {
        var hit = new CastHit { distance = 100f };
        foreach (var b in lv.balls)
        {
            if (b == ignore || !b.gameObject.activeSelf || b.falling) continue;
            var oc = b.transform.position - from;
            oc.y = 0;
            float along = Vector3.Dot(oc, dir), perp2 = oc.sqrMagnitude - along * along, r2 = 4 * R * R;
            if (along < 0 || perp2 > r2) continue;
            float t = along - Mathf.Sqrt(r2 - perp2);
            if (t >= 0 && t < hit.distance)
            {
                var n = from + dir * t - b.transform.position;
                n.y = 0;
                hit = new CastHit { distance = t, ball = b, normal = n.normalized };
            }
        }
        // ray against each wall polygon grown by the ball radius: offset edges + circles at the corners
        var o = new Vector2(from.x, from.z);
        var d = new Vector2(dir.x, dir.z);
        foreach (var w in lv.Sheet(from).walls)
            for (int i = 0; i < w.pts.Length; i++)
            {
                Vector2 a = w.pts[i], e = w.pts[(i + 1) % w.pts.Length] - a;
                var m = new Vector2(e.y, -e.x).normalized; // outward for counter-clockwise polygons
                float dm = Vector2.Dot(d, m);
                if (dm < -1e-6f)
                {
                    float t = Vector2.Dot(a + m * R - o, m) / dm;
                    float s = Vector2.Dot(o + d * t - a, e) / e.sqrMagnitude;
                    if (t >= 0 && t < hit.distance && s >= 0 && s <= 1) hit = new CastHit { distance = t, normal = new Vector3(m.x, 0, m.y) };
                }
                var ac = a - o;
                float along = Vector2.Dot(ac, d), perp2 = ac.sqrMagnitude - along * along;
                if (along > 0 && perp2 < R * R)
                {
                    float t = along - Mathf.Sqrt(R * R - perp2);
                    if (t >= 0 && t < hit.distance)
                    {
                        var n = (o + d * t - a).normalized;
                        hit = new CastHit { distance = t, normal = new Vector3(n.x, 0, n.y) };
                    }
                }
            }
        return hit;
    }

    // Aim guide: runs the shot ahead with the real physics (spin, massé, cushions, modules), then puts everything back.
    // cuePath = the cue ball until `after` seconds past its first ball contact (or until it stops); hitPath = that ball meanwhile.
    // Other balls keep their current velocity (on clients they're still: only positions arrive).
    // `seconds` caps a shot that hits nothing (most stop earlier): 2 s = 1000 steps at most, so aiming online with a full rack stays smooth.
    public static void Predict(LevelBuilder.Level lv, Ball cue, Vector3 dir, float speed, Vector2 tip, float elevation,
        System.Collections.Generic.List<Vector3> cuePath, System.Collections.Generic.List<Vector3> hitPath, float seconds = 2f, float after = 0.6f)
    {
        cuePath.Clear();
        hitPath.Clear();
        var restore = Snapshot(lv);
        Ball hit = null;
        cue.onCueHit = o => hit ??= o;

        Shoot(cue, dir, speed, tip.x, tip.y, elevation);
        cuePath.Add(cue.transform.position);
        const float dt = 0.002f; // shortcut: 2x the game step to halve the cost; drop to MaxDt if the guide drifts from real shots
        float hitAt = -1;
        for (int n = 1; n * dt < seconds; n++)
        {
            Step(lv, dt, true);
            if (hit != null && hitAt < 0) { hitAt = n * dt; hitPath.Add(hit.transform.position); }
            if (n % 8 == 0) { cuePath.Add(cue.transform.position); if (hit != null) hitPath.Add(hit.transform.position); }
            if (cue.falling || !cue.IsMoving && (hit == null || !hit.IsMoving) || hitAt >= 0 && n * dt - hitAt > after) break;
        }
        cuePath.Add(cue.transform.position);
        if (hit != null) hitPath.Add(hit.transform.position);

        restore();
    }

    // every ball's state, the clock and the used worms; the returned action puts them back (Predict, Outcome)
    static System.Action Snapshot(LevelBuilder.Level lv)
    {
        var balls = lv.balls.ToArray();
        var saved = new (Vector3 p, Vector3 v, Vector3 w, bool falling, bool airborne, Vector2Int? cell, bool armed, LevelBuilder.Pocket pocket,
            float belt, bool onBelt, bool carried, System.Action<Ball> onHit, float loaded, Vector3 launch, Vector3 muzzle, bool penguin, bool worm)[balls.Length];
        for (int i = 0; i < balls.Length; i++)
        {
            var b = balls[i];
            saved[i] = (b.transform.position, b.v, b.w, b.falling, b.airborne, b.cell, b.boostArmed, b.pocket, b.beltSpeed, b.onBelt, b.carried, b.onCueHit, b.loaded, b.launch, b.muzzle, b.penguin, b.worm);
            b.onCueHit = null;
        }
        float time = lv.time;
        var wormsUsed = lv.main.wormsUsed.ToList();
        return () =>
        {
            for (int i = 0; i < balls.Length; i++)
            {
                var b = balls[i];
                var s = saved[i];
                b.transform.position = s.p;
                (b.v, b.w, b.falling, b.airborne, b.cell, b.boostArmed, b.pocket, b.beltSpeed, b.onBelt, b.carried, b.onCueHit, b.loaded, b.launch, b.muzzle, b.penguin, b.worm) =
                    (s.v, s.w, s.falling, s.airborne, s.cell, s.armed, s.pocket, s.belt, s.onBelt, s.carried, s.onHit, s.loaded, s.launch, s.muzzle, s.penguin, s.worm);
            }
            lv.time = time;
            lv.main.wormsUsed.Clear();
            lv.main.wormsUsed.AddRange(wormsUsed);
            UpdateMoving(lv);
        };
    }

    /// <summary>What a whole shot does (the computer opponent, PoolAI): first ball the cue ball hits (-1 = none, Grey = a penguin / worm),
    /// balls potted in the order they dropped, balls lost off the table, where the cue ball stops.</summary>
    public struct ShotResult
    {
        public int firstHit;
        public List<int> potted, lost;
        public Vector3 cueEnd;
        public Vector3[] ends; // where every ball of lv.balls is at the end (same order)
    }

    /// <summary>Runs a shot to the end with the real physics (as Predict: guide steps, no sounds, no feedback), then puts everything back.
    /// `seconds` caps it: a ball still rolling then counts where it is.</summary>
    public static ShotResult Outcome(LevelBuilder.Level lv, Ball cue, Vector3 dir, float speed, Vector2 tip, float elevation, float seconds = 10f)
    {
        var restore = Snapshot(lv);
        var r = new ShotResult { firstHit = -1, potted = new List<int>(), lost = new List<int>() };
        cue.onCueHit = o => { if (r.firstHit < 0) r.firstHit = o ? o.number : BallArt.Grey; };
        var balls = lv.balls;
        var done = new bool[balls.Count];
        Shoot(cue, dir, speed, tip.x, tip.y, elevation);
        const float dt = 0.002f; // same step as the guide
        for (int n = 1; n * dt < seconds; n++)
        {
            Step(lv, dt, true);
            bool moving = false;
            for (int i = 0; i < balls.Count; i++)
            {
                var b = balls[i];
                if (done[i] || !b.gameObject.activeSelf) continue;
                if (b.falling) { done[i] = true; (b.pocket != null ? r.potted : r.lost).Add(b.number); }
                else moving |= b.IsMoving || b.airborne;
            }
            if (!moving) break;
        }
        r.cueEnd = cue.transform.position;
        r.ends = balls.Select(b => b.transform.position).ToArray();
        restore();
        return r;
    }

    public static void Simulate(LevelBuilder.Level lv, float time)
    {
        int n = Mathf.CeilToInt(time / MaxDt);
        var start = new Vector3[lv.balls.Count];
        for (int i = 0; i < start.Length; i++) start[i] = lv.balls[i].transform.position;
        for (int i = 0; i < n; i++) Step(lv, time / n);

        for (int i = 0; i < lv.balls.Count; i++)
        {
            var b = lv.balls[i];
            // on a belt and actually going somewhere (not pushed against a wall): still part of the shot
            b.carried = b.onBelt && (b.transform.position - start[i]).magnitude > 0.3f * b.beltSpeed * time;
            // in a fan's air but already against a rail / ball that way: not pushed, so it stops (else the shot would never end)
            var p = b.transform.position;
            var air = lv.Sheet(p).WindAt(p).normalized;
            b.windBlocked = air != Vector3.zero && Cast(lv, p - air * 0.05f, air, b).distance < 0.08f;
            if (!b.gameObject.activeSelf || b.w == Vector3.zero) continue;
            b.transform.rotation = Quaternion.AngleAxis(b.w.magnitude * Mathf.Rad2Deg * time, b.w.normalized) * b.transform.rotation;
        }
        if (!lv.balls.Exists(b => b.gameObject.activeSelf && b.IsMoving)) lv.main.wormsUsed.Clear(); // the shot is over: every worm again
        ShowMoving(lv, time);
        Sfx.Loops(lv); // belts, ice, sand, platforms: continuous sounds (Simulate is never the guide's prediction)
    }

    public const float TimedPeriod = 2f, PlatformSpeed = 1.5f, SawSpeed = 1.5f; // timed walls: seconds up, then as long down; platforms, saws: tiles/s

    // gates, timed walls and platforms at lv.time (the host's clock on multiplayer clients)
    public static void UpdateMoving(LevelBuilder.Level lv)
    {
        int pressed = 0; // one bit per button color: it lowers the gates of its color
        foreach (var b in lv.balls)
            if (b.gameObject.activeSelf && !b.falling && !b.airborne && Has(lv.Sheet(b.transform.position).ModulesAt(b.transform.position), 'K', out float link))
                pressed |= 1 << LevelBuilder.LinkOf(link);
        float time = lv.main.time;
        foreach (var sheet in lv.main.sheets) // a button opens the gates of every floor
        {
            foreach (var m in sheet.movers)
            {
                bool up = m.timed ? TimedUp(time, m.period, m.inverted) : (pressed & 1 << m.link) == 0;
                m.rose = up && !m.up;
                m.up = up;
            }
            LevelBuilder.Restack(sheet); // piles ride the walls they stand on
            foreach (var m in sheet.movers)
                m.wall.height = m.up ? m.floor + LevelBuilder.BlockHeight : float.NegativeInfinity;
            foreach (var pl in sheet.platforms)
            {
                int n = pl.path.Count, segs = pl.loop ? n : n - 1;
                if (segs == 0) continue;
                float s = time * pl.speed, u = pl.loop ? s % segs : Mathf.PingPong(s, segs);
                int i = Mathf.Min((int)u, segs - 1), sign = pl.loop || s % (2 * segs) < segs ? 1 : -1;
                Vector3 a = pl.path[i], b = pl.path[(i + 1) % n];
                pl.center = Vector3.Lerp(a, b, u - i);
                pl.velocity = (b - a) * (pl.speed * sign);
            }
        }
    }

    /// <summary>Timed walls and spikes: up for `period` seconds, then down as long; inverted = the opposite.</summary>
    public static bool TimedUp(float time, float period, bool inverted) => (time % (2 * period) < period) != inverted;

    // moves the visuals of the moving parts (walls slide instead of popping)
    public static void ShowMoving(LevelBuilder.Level main, float dt)
    {
        foreach (var lv in main.main.sheets) ShowSheet(lv, dt);
    }

    static void ShowSheet(LevelBuilder.Level lv, float dt)
    {
        foreach (var m in lv.movers)
        {
            // here and not in UpdateMoving, which the aim guide's prediction runs too
            // shortcut: a button only clicks if it moves a gate; track the pressed state if levels get buttons without gates
            if (m.up != m.shownUp)
            {
                m.shownUp = m.up;
                Sfx.Play(Sfx.Kind.Gate, m.timed ? 0.4f : 0.8f);
                if (!m.timed) Sfx.Play(Sfx.Kind.Button, 0.8f);
            }
            var p = m.visual.position;
            float target = m.floor + (m.up ? 0 : 0.03f - LevelBuilder.BlockHeight); // visual pivot on the felt
            m.visual.position = new Vector3(p.x, Mathf.MoveTowards(p.y, target, 6 * dt), p.z);
        }
        foreach (var ts in lv.timedSpikes)
        {
            if (!ts || !ts.tips) continue;
            bool up = TimedUp(lv.main.time, ts.period, ts.inverted);
            if (up != ts.shownUp) { ts.shownUp = up; Sfx.Play(Sfx.Kind.SpikesTimed, 0.4f); }
            var s = ts.tips.localScale;
            ts.tips.localScale = new Vector3(s.x, Mathf.MoveTowards(s.y, up ? 1 : LevelBuilder.SpikesDown, 8 * dt), s.z);
        }
        foreach (var pl in lv.platforms)
        {
            pl.visual.position = pl.center;
            if (pl.saw && pl.velocity != Vector3.zero) pl.visual.rotation = Quaternion.LookRotation(pl.velocity); // the blade faces its way
        }
    }

    static bool Resting(Ball b) => !b.IsMoving && !b.falling && !b.airborne;

    static void Potted(LevelBuilder.Level main, Ball b, Vector3 p)
    {
        // a pocket full of water / lava: a splash or a puff of steam instead of the plain drop (still potted)
        var liq = main.liquids.TryGetValue(b.pocket.cell, out var list) ? list.Find(l => l.pocket == b.pocket) : null;
        if (liq == null)
        {
            Sfx.Play(Sfx.Kind.Pocket, 0.5f + b.v.magnitude / 10);
            Juice.Pot(p, b.number);
            return;
        }
        var at = new Vector3(p.x, liq.top, p.z);
        if (liq.c == LevelBuilder.Lava)
        {
            Sfx.Play(Sfx.Kind.Lava, 0.9f);
            Juice.Puff(at, Vector3.up);
            Juice.Splash(at, new Color(1f, 0.9f, 0.5f), new Color(1f, 0.45f, 0.08f), 0.5f + b.v.magnitude / 4);
        }
        else
        {
            Sfx.Play(Sfx.Kind.Splash, 0.5f + b.v.magnitude / 8);
            Juice.Splash(at, Color.white, new Color(0.55f, 0.9f, 0.95f), 0.5f + b.v.magnitude / 4);
        }
    }

    // predict: resting balls are skipped until something hits them (the aim guide re-runs this 20 times a second)
    // shortcut: in the guide, magnets / belts / platforms don't move a ball at rest; simulate them too if the guide misleads there
    static void Step(LevelBuilder.Level lv, float dt, bool predict = false)
    {
        lv.time += dt;
        UpdateMoving(lv);
        var balls = lv.balls;
        foreach (var sheet in lv.sheets)
            foreach (var m in sheet.movers)
                if (m.rose) Lift(sheet, m);
        var top = lv; // the whole level; inside the loops lv = the floor the ball is on
        foreach (var b in balls)
        {
            if (!b.gameObject.activeSelf || predict && Resting(b)) continue;
            var p = b.transform.position;
            if (b.loaded > 0 && (b.penguin || b.worm)) // carried by a penguin / in a sand worm's mouth, then put down still
            {
                b.loaded -= dt;
                b.transform.position = b.penguin ? PenguinPath(b.launch, b.muzzle, PenguinTime(b.launch, b.muzzle) - Mathf.Max(b.loaded, 0)).ball
                    : WormPath(b.launch, b.muzzle, WormTime(b.launch, b.muzzle) - Mathf.Max(b.loaded, 0));
                if (b.loaded > 0) continue;
                b.loaded = 0;
                if (!predict && b.worm) Juice.Dust(b.muzzle - Vector3.up * R, LevelBuilder.WormSandColor);
                if (!predict) Sfx.Play(b.worm ? Sfx.Kind.WormOut : Sfx.Kind.PenguinPut, 0.6f);
                b.penguin = b.worm = false;
                b.transform.position = b.muzzle;
                b.v = b.w = Vector3.zero;
                b.cell = null;
                continue;
            }
            if (b.loaded > 0) // inside a cannon's barrel: still and hidden, then out of the muzzle
            {
                b.loaded -= dt;
                if (b.loaded > 0) continue;
                b.loaded = 0;
                var flat = new Vector3(b.launch.x, 0, b.launch.z).normalized;
                b.transform.position = p = b.muzzle;
                b.v = b.launch;
                b.w = new Vector3(b.v.z / R, 0, -b.v.x / R);
                b.airborne = true;
                if (!predict && b.cell is Vector2Int gun)
                {
                    Sfx.Play(Sfx.Kind.Cannon, 0.9f);
                    var at = top.Sheet(p);
                    Juice.Punch(at, gun, new Vector3(1.08f, 0.9f, 1.08f));
                    if (at.modules.TryGetValue(gun, out var go) && go && go.TryGetComponent(out CannonModule cm)) cm.Fire();
                    Juice.Puff(p, flat);
                }
                continue;
            }
            lv = top.Sheet(p);
            b.onBelt = false;
            if (!b.falling) Swim(lv, b, ref p, top.LiquidAt(p), dt, predict);
            if (!b.falling && !b.airborne)
            {
                var ground = lv.GroundAt(p);
                float launch = RampLaunch(lv, b, p, dt);
                if (ground == null)
                {
                    b.pocket = lv.PocketAt(p);
                    // off an edge it flies for a moment, so a fast ball bridges a gap of a few hundredths,
                    // e.g. a platform not quite at the end of its run
                    if (b.pocket == null) b.airborne = true;
                    else b.falling = true;
                    if (!predict && b.pocket != null) Potted(top, b, p);
                    b.v.y = launch;
                }
                else if (ground.Value < p.y - R - 0.05f || launch > 0) // rolled off a step down / off a ramp's top fast: flies
                {
                    b.airborne = true;
                    b.v.y = launch;
                }
                else
                {
                    p.y = ground.Value + R;
                    Modules(lv, b, ref p, dt, predict);
                }
            }

            if (b.falling || b.airborne) b.v.y -= G * dt;
            else Cloth(b, dt, Has(lv.ModulesAt(p), 'I', out _) ? 'I' : Has(lv.ModulesAt(p), 'M', out _) || Has(lv.ModulesAt(p), LevelBuilder.Worm, out _) ? 'M' : '.'); // a worm's tile is sand
            p += b.v * dt;

            if (b.airborne && b.v.y < 0)
            {
                lv = top.Sheet(p); // coming down, it lands on the first floor under it
                var ground = lv.GroundAt(p);
                if (ground != null && p.y - R <= ground.Value)
                {
                    b.airborne = false;
                    p.y = ground.Value + R; // shortcut: dead landing, no bounce; add one if jumps feel flat
                    if (!predict) Sfx.Play(Sfx.Kind.Land, -b.v.y / 8);
                    b.v.y = 0;
                }
                else if (ground == null && p.y <= lv.main.floor * LevelBuilder.FloorStep + R - 0.03f) // just below the lowest floor's felt (~0.03 s off an edge): a 1-tile gap needs > 30 u/s
                {
                    b.airborne = false;
                    b.falling = true;
                    b.pocket = lv.PocketAt(p);
                    if (!predict && b.pocket != null) Potted(top, b, p);
                }
            }

            if (b.pocket != null) // keep it inside the round hole while it drops
            {
                var off = new Vector2(p.x, p.z) - b.pocket.center;
                float max = Mathf.Max(b.pocket.radius - R, 0);
                if (off.magnitude > max)
                {
                    off = off.normalized * max;
                    p.x = b.pocket.center.x + off.x;
                    p.z = b.pocket.center.y + off.y;
                    b.v.x *= 0.5f;
                    b.v.z *= 0.5f;
                }
            }
            b.transform.position = p;
        }

        for (int i = 0; i < balls.Count; i++)
        {
            var a = balls[i];
            if (!a.gameObject.activeSelf || a.falling || a.loaded > 0) continue; // in a barrel: nothing touches it
            bool aRests = predict && Resting(a);
            // on the cloth: 2D contacts; a flying ball (fan, ramp) hits what it meets in 3D (BallBall), and flies over what is lower
            for (int j = i + 1; j < balls.Count; j++)
            {
                var c = balls[j];
                if (aRests && Resting(c)) continue; // guide: two still balls don't hit each other, skip the pair
                if (c.gameObject.activeSelf && !c.falling && c.loaded <= 0
                    && (a.airborne || c.airborne || Mathf.Abs(a.transform.position.y - c.transform.position.y) < R)) // different floors: no contact
                {
                    float hit = BallBall(a, c);
                    if (!predict && hit > 0) { Sfx.Play(Sfx.Kind.Ball, hit / 15); Juice.Hit(hit); }
                }
            }
            if (aRests) continue;
            // shortcut: walls are vertical up to their height, no tops (but gates and timed walls, GroundAt);
            // a ball coming down on a rail or block slides off it
            var ap = a.transform.position;
            lv = top.Sheet(ap);
            float bottom = ap.y - R;
            bool rising = a.airborne && a.v.y > 0;
            foreach (var wall in lv.WallsNear(ap))
                if (bottom < wall.height - 1e-4f && ap.y + R > wall.bottom && !(rising && wall.bounds.Contains(new Vector2(ap.x, ap.z)))) // lifted by a rising wall: goes up through it
                {
                    float hit = Cushion(a, wall);
                    if (!predict && hit > 0)
                    {
                        Sfx.Play(wall.kick > 0 ? Sfx.Kind.Bumper : Sfx.Kind.Cushion, hit / 15 + (wall.kick > 0 ? 0.4f : 0));
                        Juice.Hit(hit);
                        if (wall.kick > 0) Juice.Punch(lv, LevelBuilder.Level.CellOf(new Vector3(wall.bounds.center.x, 0, wall.bounds.center.y)), new Vector3(1.1f, 1, 1.1f));
                    }
                }
        }
    }

    public const float BoostSpeed = 12f;  // booster: minimum speed it sends the ball off with
    public const float JumpRatio = 0.6f;  // fan: vertical speed per unit of horizontal speed (~31 deg)
    // fan: at least this vertical speed, so even a slow ball flies over a ball (peak 0.6 > one diameter; flying balls hit in 3D)
    static readonly float FanMinLift = Mathf.Sqrt(2 * G * 0.6f);
    public const float BumperKick = 6f;   // bumper: speed added on every hit
    public const float BeltSpeed = 2.5f;  // conveyor: how fast it carries a ball
    public const float WindPush = 20f;                       // wind fan: acceleration 1 tile ahead (units/s²)
    public const int WindReach = 3;                         // wind fan: tiles of air ahead
    // a gate / timed wall rising under a ball throws it up a bit higher than its top: it lands on it
    static readonly float LiftSpeed = Mathf.Sqrt(2 * G * (LevelBuilder.BlockHeight + 0.25f));
    public const float MagnetRadius = 2.5f, MagnetPull = 20f, MagnetMinSpeed = 0.3f; // magnet: reach, pull, speed below which it lets go
    // ramp: rolling ball (5/7 of g) on a slope of FloorStep per tile; horizontal part of the acceleration
    static readonly float RampAccel = G * 5 / 7 * LevelBuilder.FloorStep / (1 + LevelBuilder.FloorStep * LevelBuilder.FloorStep);

    // vortex: every moving ball on it bends clockwise (from above) on a circle this big, whatever its speed: one tile = a 90° bend,
    // two rows = a U-turn one lane over
    public const float VortexRadius = 0.5f;
    // cannon: the arc's landing distance (tiles) and peak above the felt; over a 1-high block with room to spare
    public const float CannonRange = 4f, CannonHeight = 1.6f;
    // the cannon's barrel (LevelBuilder.ModuleVisual uses the same numbers): pivot above the felt, elevation, half its length;
    // a loaded ball waits CannonLoad s CannonInside along the axis from the pivot (hidden in it), then leaves from the muzzle
    public static readonly Vector3 CannonPivot = new(0, 0.5f, 0);
    public const float CannonElevation = 35f, CannonHalf = 0.45f, CannonInside = 0.1f, CannonLoad = 0.35f;

    /// <summary>
    /// A cannon's shot (angle int with its setting): the ball's center at the muzzle (from the cannon's center on the felt),
    /// its launch velocity and the barrel's axis. With a tilt (LevelBuilder.CannonTiltOf) the ball leaves along the barrel at that
    /// elevation, else on an arc `height` high (the old levels); either way it lands `range` tiles from the cannon's center.
    /// </summary>
    public static (Vector3 muzzle, Vector3 v, Vector3 axis) CannonShot(float angle, CannonModule set)
    {
        var d = LevelBuilder.AngleDir(angle);
        float baseRange = set ? set.range : CannonRange, range = LevelBuilder.CannonRangeOf(angle, set);
        int tilt = LevelBuilder.CannonTiltOf(angle);
        float elev = (tilt > 0 ? tilt : CannonElevation) * Mathf.Deg2Rad;
        var local = new Vector3(0, Mathf.Sin(elev), Mathf.Cos(elev));
        var m = CannonPivot + local * CannonHalf;
        float h0 = m.y - R, dx = range - m.z; // above / ahead of where the ball's center lands
        Vector3 v;
        if (tilt > 0)
        {
            float vx = Mathf.Sqrt(G * dx * dx / (2 * Mathf.Max(h0 + dx * Mathf.Tan(elev), 0.05f)));
            v = d * vx + Vector3.up * (vx * Mathf.Tan(elev));
        }
        else
        {
            float height = (set ? set.height : CannonHeight) * Mathf.Max(1, range / baseRange); // a longer shot goes higher too, so it still clears what's near
            float vy = Mathf.Sqrt(2 * G * Mathf.Max(height - h0, 0.05f)), flight = vy / G + Mathf.Sqrt(2 * height / G);
            v = d * (dx / flight) + Vector3.up * vy;
        }
        return (d * m.z + Vector3.up * m.y, v, d * local.z + Vector3.up * local.y);
    }

    public const float RampJumpSpeed = 3f; // ramp: uphill speed above which the ball leaves the top flying instead of staying on the ground

    static void Lift(LevelBuilder.Level lv, LevelBuilder.Mover m)
    {
        foreach (var b in lv.balls)
        {
            var p = b.transform.position;
            if (!b.gameObject.activeSelf || b.falling || b.airborne || LevelBuilder.Level.CellOf(p) != m.cell || p.y - R < m.floor - 0.1f || lv.Sheet(p) != lv) continue; // on it or on its pile
            b.airborne = true;
            b.v.y = LiftSpeed;
        }
    }

    // a ball leaving a ramp through its top edge keeps the vertical speed of the climb (slope FloorStep per tile);
    // 0 = not leaving a ramp's top, too slow, the next cell is the same ramp going on up, or landing after the hop
    static float RampLaunch(LevelBuilder.Level lv, Ball b, Vector3 p, float dt)
    {
        if (b.cell is not Vector2Int from) return 0;
        var c = LevelBuilder.Level.CellOf(p);
        if (c == from) return 0;
        var was = lv.Sheet(new Vector3(from.x, p.y, from.y)); // the floor of the cell it left (a ramp's top is one floor up)
        if (was.TileAt(new Vector3(from.x, 0, from.y)) != LevelBuilder.Ramp) return 0;
        float angle = was.AngleAt(from);
        var d = LevelBuilder.AngleDir(angle);
        float along = Vector3.Dot(new Vector3(b.v.x, 0, b.v.z), d);
        if (along < RampJumpSpeed || Vector2.Dot(c - from, new Vector2(d.x, d.z)) < 0.5f) return 0;
        // b.cell is still the ramp when the hop lands (it only updates on the ground): only the step that crosses the top edge launches
        if (Vector2.Dot(new Vector2(p.x - from.x, p.z - from.y), new Vector2(d.x, d.z)) - 0.5f > along * dt + 0.01f) return 0;
        if (lv.TileAt(p) == LevelBuilder.Ramp && Mathf.Approximately(lv.AngleAt(c), angle)) return 0;
        return along * LevelBuilder.FloorStep;
    }

    // whether the modules a ball feels (Level.ModulesAt) include c, and that one's angle
    static bool Has(List<(char c, float angle)> felt, char c, out float angle)
    {
        foreach (var f in felt)
            if (f.c == c) { angle = f.angle; return true; }
        angle = 0;
        return false;
    }

    // tile effects; boosters, fans, portals and manholes fire once when the ball enters the tile, the others while it is on it
    static void Modules(LevelBuilder.Level lv, Ball b, ref Vector3 p, float dt, bool predict)
    {
        foreach (var saw in lv.platforms)
            if (saw.saw && SawHits(saw, p))
            {
                Kill(lv, b, ref p, LevelBuilder.Level.CellOf(saw.center), predict, false, Sfx.Kind.Saw);
                return;
            }
        var felt = lv.ModulesAt(p); // a module on a bridge's deck or up a pile: nothing for a ball below it; on a platform: its riders
        var c = LevelBuilder.Level.CellOf(p);
        var plat = lv.PlatformAt(p);
        if (Has(felt, 'X', out _) || SpikesUp(lv, felt, c))
        {
            Kill(lv, b, ref p, plat != null ? LevelBuilder.Level.CellOf(plat.path[0]) : c, predict);
            return;
        }
        if (Has(felt, LevelBuilder.Penguin, out float penguinAngle) && TakenByPenguin(lv, b, ref p, c, LevelBuilder.LinkOf(penguinAngle), predict)) return;
        if (plat != null)
        {
            p += plat.velocity * dt; // rides along
            b.cell = LevelBuilder.Level.CellOf(p);
            return;
        }
        if (!b.windBlocked) b.v += lv.WindAt(p) * dt;
        if (lv.TileAt(p) == LevelBuilder.Ramp) b.v -= LevelBuilder.AngleDir(lv.AngleAt(c)) * (RampAccel * dt); // uphill = its angle
        if (Has(felt, 'N', out float beltAngle))
        {
            var belt = lv.ModuleAt<Belt>(c);
            b.beltSpeed = belt ? belt.speed : BeltSpeed;
            p += LevelBuilder.AngleDir(beltAngle) * (b.beltSpeed * dt);
            b.onBelt = true;
        }
        foreach (var m in lv.magnets)
        {
            var d = new Vector3(m.cell.x - p.x, 0, m.cell.y - p.z);
            float dist = d.magnitude, speed = b.v.magnitude;
            if (dist > m.radius || dist < 1e-4f || speed < MagnetMinSpeed) continue;
            if (dist < 0.12f && speed < 1.5f) // close and slow: it snaps on and stays
            {
                p = new Vector3(m.cell.x, p.y, m.cell.y);
                b.v = b.w = Vector3.zero;
                if (!predict) { Sfx.Play(Sfx.Kind.Magnet, 0.8f); Juice.Punch(lv, m.cell, new Vector3(1.15f, 0.85f, 1.15f)); } // once: snapped on, it sits at dist 0 and is skipped above
                continue;
            }
            // pull proportional to the ball's speed; below MagnetMinSpeed it stops pulling so a slow ball settles and the turn ends
            b.v += d / dist * (m.pull * (1 - dist / m.radius) * (speed / 2f) * dt);
            if (dist < 0.6f) b.v *= 1 - 4 * dt;                              // damped near it, so the ball settles
        }

        bool cw = Has(felt, LevelBuilder.Vortex, out _);
        if (cw || Has(felt, LevelBuilder.VortexCcw, out _)) // turns velocity and spin together: a rolling ball stays rolling, only its way bends
        {
            var vortex = lv.ModuleAt<VortexModule>(c);
            float speed = new Vector2(b.v.x, b.v.z).magnitude;
            var turn = Quaternion.Euler(0, (cw ? 1 : -1) * speed / (vortex ? vortex.radius : VortexRadius) * dt * Mathf.Rad2Deg, 0);
            b.v = turn * b.v;
            b.w = turn * b.w;
        }

        bool entered = b.cell.HasValue && b.cell.Value != c;
        if (entered && !predict) Sfx.Entered(lv, b, p, b.cell.Value, felt);
        b.cell = c;
        var h = new Vector3(b.v.x, 0, b.v.z);
        var boost = Vector3.zero;
        foreach (var f in felt)
            if (LevelBuilder.BoostChars.IndexOf(f.c) >= 0) boost = LevelBuilder.AngleDir(f.angle);
        bool cannon = Has(felt, LevelBuilder.Cannon, out float cannonAngle);
        bool manhole = Has(felt, 'W', out _);
        bool worm = Has(felt, LevelBuilder.Worm, out float wormAngle);
        if (entered) b.boostArmed = boost != Vector3.zero || cannon || manhole || worm;
        // sand worm: armed on entering, swallows the ball at the center (no other worm of its symbol: it's just sand)
        if (worm && boost == Vector3.zero && b.boostArmed && Vector3.Dot(new Vector3(p.x - c.x, 0, p.z - c.y), h) >= 0)
        {
            b.boostArmed = false;
            if (SwallowedByWorm(lv, b, ref p, c, LevelBuilder.LinkOf(wormAngle), predict)) return;
        }
        // cannon: armed on entering like a booster; at the center it fires the ball in a fixed arc, whatever its speed
        if (cannon && boost == Vector3.zero && b.boostArmed && Vector3.Dot(new Vector3(p.x - c.x, 0, p.z - c.y), h) >= 0)
        {
            b.boostArmed = false;
            // loaded into the barrel (Step fires it from the muzzle after CannonLoad s), on the arc of CannonShot, on this floor
            var (muzzle, launch, axis) = CannonShot(cannonAngle, lv.ModuleAt<CannonModule>(c));
            var felt0 = new Vector3(c.x, p.y - R, c.y);
            b.launch = launch;
            b.muzzle = felt0 + muzzle;
            p = felt0 + muzzle - axis * (CannonHalf - CannonInside);
            b.v = b.w = Vector3.zero;
            b.loaded = CannonLoad;
            if (!predict) Juice.Punch(lv, c, new Vector3(0.95f, 1.08f, 0.95f)); // gulp
            return;
        }
        // manhole: armed on entering, catches the ball at the center, so a ball already sitting there gets hit first
        if (manhole && boost == Vector3.zero && b.boostArmed && Vector3.Dot(new Vector3(p.x - c.x, 0, p.z - c.y), h) >= 0)
        {
            b.boostArmed = false;
            var center = new Vector3(c.x, p.y, c.y);
            foreach (var o in lv.main.balls) // one ball at a time: already holding one, this one just rolls over
                if (o != b && o.gameObject.activeSelf && !o.falling && o.loaded <= 0
                    && (o.transform.position - center).sqrMagnitude < 4 * R * R) return;
            if (!predict) { Sfx.Play(Sfx.Kind.Manhole, 0.4f + h.magnitude / 10); Juice.Punch(lv, c, new Vector3(1.1f, 0.6f, 1.1f)); }
            p = new Vector3(c.x, p.y, c.y);
            b.v = b.w = Vector3.zero;
            return;
        }
        // booster: armed on entering, fires once the ball reaches the center (closest point of its path to it)
        if (b.boostArmed && Vector3.Dot(new Vector3(p.x - c.x, 0, p.z - c.y), h) >= 0)
        {
            b.boostArmed = false;
            var booster = lv.ModuleAt<BoosterModule>(c);
            b.v = boost * Mathf.Max(h.magnitude, booster ? booster.speed : BoostSpeed);
            b.w = new Vector3(b.v.z / R, 0, -b.v.x / R); // spin cancelled: plain rolling along the push
            if (!predict) { Sfx.Play(Sfx.Kind.Boost, 0.5f + b.v.magnitude / 30); Juice.Punch(lv, c, new Vector3(1.15f, 1, 1.15f)); }
            return;
        }
        if (!entered || boost != Vector3.zero) return;

        bool blue = Has(felt, LevelBuilder.PortalBlue, out _), orange = Has(felt, LevelBuilder.PortalOrange, out _);
        if (Has(felt, 'J', out _) && h.magnitude > 0.5f)
        {
            var fan = lv.ModuleAt<Fan>(c);
            b.v.y = Mathf.Max((fan ? fan.jumpRatio : JumpRatio) * h.magnitude, FanMinLift);
            b.airborne = true;
            if (!predict) { Sfx.Play(Sfx.Kind.Fan, 0.5f + h.magnitude / 15); Juice.Punch(lv, c, new Vector3(1.1f, 1.25f, 1.1f)); }
        }
        else if (blue || orange)
        {
            LevelBuilder.Level dst = null; // the other portal may be on another floor
            foreach (var s in lv.main.sheets)
                if ((blue ? s.portalOrange : s.portalBlue).HasValue) dst = s;
            var to = dst == null ? null : blue ? dst.portalOrange : dst.portalBlue;
            if (to.HasValue) p = Teleport(lv, b, p, c, to.Value, dst);
            if (to.HasValue && !predict)
            {
                Sfx.Play(Sfx.Kind.Portal, 0.8f);
                Juice.Punch(lv, c, Vector3.one * 1.15f);
                Juice.Punch(dst, to.Value, Vector3.one * 1.15f);
            }
        }
    }

    // penguin: reach of its body from the cell's center, walking speed, ball center above its feet while carried, time to pick
    // the ball up / put it down, length and height of a hop
    public const float PenguinReach = 0.4f, PenguinSpeed = 3.5f, PenguinHold = LevelBuilder.PenguinHeight + R - 0.04f,
        PenguinPick = 0.35f, PenguinPut = 0.3f, PenguinStep = 0.22f, PenguinHop = 0.05f;

    /// <summary>The penguin's feet (its cell's felt point) for a ball taken at from (on its cell, rolling on the felt).</summary>
    public static Vector3 PenguinHome(Vector3 from) => new(Mathf.Round(from.x), from.y - R, Mathf.Round(from.z));

    /// <summary>Seconds a penguin carries a ball taken at from to to (pick up, walk, put down).</summary>
    public static float PenguinTime(Vector3 from, Vector3 to)
    {
        var d = to - Vector3.up * R - PenguinHome(from);
        return PenguinPick + new Vector2(d.x, d.z).magnitude / PenguinSpeed + PenguinPut;
    }

    /// <summary>Penguin's feet and the ball it carries, t s after taking it at from, walking straight to to (the ball's
    /// spot on the zone): it lifts the ball over its head, waddles there hopping, puts it down.</summary>
    // shortcut: it walks straight over anything (rails, holes, floors in between); path around obstacles if levels need it
    public static (Vector3 feet, Vector3 ball) PenguinPath(Vector3 from, Vector3 to, float t)
    {
        var home = PenguinHome(from);
        var goal = to - Vector3.up * R;
        var hold = Vector3.up * PenguinHold;
        if (t < PenguinPick)
        {
            float k = Mathf.SmoothStep(0, 1, t / PenguinPick);
            return (home, Vector3.Lerp(from, home + hold, k) + Vector3.up * (0.15f * Mathf.Sin(k * Mathf.PI)));
        }
        var d = goal - home;
        float dist = new Vector2(d.x, d.z).magnitude, walk = dist / PenguinSpeed;
        if (t < PenguinPick + walk)
        {
            float k = (t - PenguinPick) / walk;
            var feet = Vector3.Lerp(home, goal, k) + Vector3.up * (PenguinHop * Mathf.Abs(Mathf.Sin(k * dist / PenguinStep * Mathf.PI)));
            return (feet, feet + hold);
        }
        float q = Mathf.SmoothStep(0, 1, (t - PenguinPick - walk) / PenguinPut);
        return (goal, Vector3.Lerp(goal + hold, to, q));
    }

    // a ball reaching the penguin on cell c is taken to a random free cell of the penguin zone (same pick in Predict and
    // the real shot: it depends on the physics clock). False = no zone, or the penguin is already carrying one.
    static bool TakenByPenguin(LevelBuilder.Level lv, Ball b, ref Vector3 p, Vector2Int c, int link, bool predict)
    {
        float dx = p.x - c.x, dz = p.z - c.y;
        var main = lv.main;
        if (dx * dx + dz * dz > PenguinReach * PenguinReach) return false;
        var home = new Vector3(c.x, p.y - R, c.y);
        foreach (var o in main.balls)
            if (o.penguin && o.loaded > 0 && (PenguinHome(o.launch) - home).sqrMagnitude < 0.01f) return false; // busy
        // a ball put on a penguin's cell would be taken again
        var cells = main.penguinZone.Where(z => z.link == link && !main.penguins.Exists(q => (q - z.cell).sqrMagnitude < 0.01f)).Select(z => z.cell).ToList(); // its own zone
        if (cells.Count == 0) return false;
        b.launch = p;
        b.muzzle = PickSpot(main, b, cells, c) + Vector3.up * R;
        b.loaded = PenguinTime(b.launch, b.muzzle);
        b.penguin = true;
        b.v = b.w = Vector3.zero;
        b.boostArmed = false;
        b.onCueHit?.Invoke(null); // the cue ball hitting a penguin = hitting a grey ball: not a foul
        if (!predict)
        {
            Sfx.Play(Sfx.Kind.PenguinTake, 0.8f);
            var pm = lv.ModuleAt<PenguinModule>(c); // also up a pile
            if (pm) pm.Carry(b);
        }
        return true;
    }

    // a random one of cells (felt points) with no ball on it and no carried ball heading there; all full: any of them
    // shortcut: a full set drops onto a ball (they push apart); fine while there are more spots than balls sent there
    static Vector3 PickSpot(LevelBuilder.Level main, Ball b, List<Vector3> cells, Vector2Int c)
    {
        bool Free(Vector3 z)
        {
            var at = z + Vector3.up * R;
            foreach (var o in main.balls)
            {
                if (o == b || !o.gameObject.activeSelf || o.falling) continue;
                var q = (o.penguin || o.worm) && o.loaded > 0 ? o.muzzle : o.transform.position; // another carried ball's drop counts as taken
                if (new Vector2(q.x - at.x, q.z - at.z).sqrMagnitude < 4 * R * R && Mathf.Abs(q.y - at.y) < LevelBuilder.FloorStep / 2) return false;
            }
            return true;
        }
        var free = cells.Where(Free).ToList();
        if (free.Count == 0) free = cells;
        // same pick in Predict and in the real shot: from the physics clock
        uint h = (uint)Mathf.RoundToInt(main.time * 1000) * 2654435761u ^ (uint)(b.number * 40503 + c.x * 73856093 + c.y * 19349663);
        h ^= h >> 15;
        return free[(int)(h % (uint)free.Count)];
    }

    // sand worm: lifts the ball out of the sand, flies it in an arc this high (+ per tile of distance), dives it into the other worm
    public const float WormRise = 0.3f, WormLift = 0.5f, WormSpeed = 5f, WormMinFlight = 0.5f, WormDive = 0.3f, WormArc = 0.6f, WormArcPerTile = 0.25f;

    /// <summary>Seconds a sand worm carries a ball from from to to (both on the felt + R).</summary>
    public static float WormTime(Vector3 from, Vector3 to)
    {
        var d = to - from;
        return WormRise + Mathf.Max(WormMinFlight, new Vector2(d.x, d.z).magnitude / WormSpeed) + WormDive;
    }

    /// <summary>The ball (= the worm's mouth) t s after a worm swallowed it at from: up out of the sand, an arc to above to,
    /// down into it. Outside 0..WormTime the mouth goes on straight down under the sand (WormModule draws the body there).</summary>
    public static Vector3 WormPath(Vector3 from, Vector3 to, float t)
    {
        var up = Vector3.up;
        float rise = WormRiseSpeed;
        if (t < 0) return from + up * (rise * t);
        if (t < WormRise) return from + up * (WormLift * Mathf.Sin(t / WormRise * Mathf.PI / 2));
        var d = to - from;
        float dist = new Vector2(d.x, d.z).magnitude, flight = Mathf.Max(WormMinFlight, dist / WormSpeed), k = (t - WormRise) / flight;
        if (k < 1) return Vector3.Lerp(from, to, k) + up * (WormLift + 4 * (WormArc + WormArcPerTile * dist) * k * (1 - k));
        float q = (t - WormRise - flight) / WormDive;
        if (q < 1) return to + up * (WormLift * Mathf.Cos(q * Mathf.PI / 2));
        return to - up * (rise * (t - WormRise - flight - WormDive));
    }

    public const float WormRiseSpeed = WormLift / WormRise * Mathf.PI / 2; // how fast the mouth leaves (and goes back into) the sand

    // a ball reaching a worm's center: swallowed and flown to another worm of the same symbol (a random free one).
    // False = no other worm of its symbol: the tile is just sand.
    static bool SwallowedByWorm(LevelBuilder.Level lv, Ball b, ref Vector3 p, Vector2Int c, int link, bool predict)
    {
        var main = lv.main;
        var home = new Vector3(c.x, p.y - R, c.y);
        bool Used(Vector3 q) => main.wormsUsed.Exists(u => (u - q).sqrMagnitude < 0.01f);
        if (Used(home)) return false; // once per hole per shot: its sand only
        var cells = main.worms.Where(w => w.link == link && (w.cell - home).sqrMagnitude > 0.01f && !Used(w.cell)).Select(w => w.cell).ToList();
        if (cells.Count == 0) return false;
        p = home + Vector3.up * R;
        b.launch = p;
        b.muzzle = PickSpot(main, b, cells, c) + Vector3.up * R;
        b.loaded = WormTime(b.launch, b.muzzle);
        main.wormsUsed.Add(home);
        main.wormsUsed.Add(b.muzzle - Vector3.up * R);
        b.worm = true;
        b.v = b.w = Vector3.zero;
        b.onCueHit?.Invoke(null); // the cue ball taken by a worm = hitting a grey ball: not a foul (as the penguin)
        if (!predict)
        {
            Sfx.Play(Sfx.Kind.WormIn, 0.8f);
            Juice.Dust(home, LevelBuilder.WormSandColor);
            var wm = lv.ModuleAt<WormModule>(c);
            if (wm) wm.Carry(b, main);
        }
        return true;
    }

    // timed spikes on the ball's cell that are up now
    static bool SpikesUp(LevelBuilder.Level lv, List<(char c, float angle)> felt, Vector2Int c)
    {
        bool purple = Has(felt, LevelBuilder.TimedSpikes, out _), green = Has(felt, LevelBuilder.TimedSpikesInv, out _);
        if (!purple && !green) return false;
        var set = lv.ModuleAt<TimedSpikesModule>(c);
        float period = set ? set.period : TimedPeriod;
        return purple && TimedUp(lv.main.time, period, false) || green && TimedUp(lv.main.time, period, true);
    }

    public const float WaterDrag = 3f, WaterLift = 0.7f, FlowSpeed = 2.5f; // water: drag (1/s), share of gravity it holds up, current speed

    // in a liquid: lava vaporizes the ball; water drags it toward the current (zero in still water) and it sinks slowly
    static void Swim(LevelBuilder.Level lv, Ball b, ref Vector3 p, LevelBuilder.Liquid liq, float dt, bool predict)
    {
        bool was = b.wet;
        b.wet = liq != null;
        if (liq == null) return;
        if (liq.c == LevelBuilder.Lava)
        {
            Kill(lv, b, ref p, LevelBuilder.Level.CellOf(p), predict, true);
            return;
        }
        float f = Mathf.Clamp01((liq.top - (p.y - R)) / (2 * R)), k = Mathf.Exp(-WaterDrag * f * dt); // f = how much of it is under
        var flat = liq.flow + (new Vector3(b.v.x, 0, b.v.z) - liq.flow) * k;
        b.v.x = flat.x;
        b.v.z = flat.z;
        if (b.airborne) b.v.y = b.v.y * k + G * WaterLift * f * dt;
        if (!was && !predict && b.v.magnitude > 0.5f)
        {
            Sfx.Play(Sfx.Kind.Splash, 0.3f + b.v.magnitude / 8);
            Juice.Splash(new Vector3(p.x, liq.top, p.z), Color.white, new Color(0.55f, 0.9f, 0.95f), b.v.magnitude / 4);
        }
    }

    // dies (spikes, saw, lava): drops below the counting line, scored as off the table
    static void Kill(LevelBuilder.Level lv, Ball b, ref Vector3 p, Vector2Int punch, bool predict, bool vapor = false, Sfx.Kind sound = Sfx.Kind.Spikes)
    {
        b.falling = true;
        b.wet = false;
        if (!predict && vapor)
        {
            Sfx.Play(Sfx.Kind.Lava, 0.9f);
            Juice.Puff(p, Vector3.up);
            Juice.Splash(p, new Color(1f, 0.9f, 0.5f), new Color(1f, 0.45f, 0.08f), b.v.magnitude / 4);
        }
        else if (!predict)
        {
            Sfx.Play(sound, 1);
            Juice.Shatter(p, b.v, p.y - R, b.number);
            Juice.Punch(lv, punch, new Vector3(1.1f, 1.3f, 1.1f));
        }
        b.v = b.w = Vector3.zero;
        p.y = -1;
    }

    // a ball on the saw's floor touching its blade: a thin disc, SawRadius each way along its way
    static bool SawHits(LevelBuilder.Platform saw, Vector3 p)
    {
        if (Mathf.Abs(p.y - R - saw.center.y) > 0.3f) return false;
        var d = saw.velocity != Vector3.zero ? saw.velocity.normalized : saw.visual.forward;
        var off = p - saw.center;
        off.y = 0;
        float along = Mathf.Clamp(Vector3.Dot(off, d), -LevelBuilder.SawRadius, LevelBuilder.SawRadius);
        return (off - d * along).sqrMagnitude < (R + 0.03f) * (R + 0.03f);
    }

    // Through a portal: position, velocity and spin are turned by the angle between the two portals, so a ball that
    // enters off-center and at a slant leaves the other one off-center and at the same slant relative to its facing.
    // lv = the floor of the portal on `from`, dst = the floor of the one on `to` (null = the same)
    public static Vector3 Teleport(LevelBuilder.Level lv, Ball b, Vector3 p, Vector2Int from, Vector2Int to, LevelBuilder.Level dst = null)
    {
        dst ??= lv;
        bool blue = lv.portalBlue == from;
        LevelBuilder.Layer lFrom = lv.LayerOf(from, blue ? LevelBuilder.PortalBlue : LevelBuilder.PortalOrange),
            lTo = dst.LayerOf(to, blue ? LevelBuilder.PortalOrange : LevelBuilder.PortalBlue); // portals on a pile
        var turn = Quaternion.Euler(0, (lTo?.angle ?? dst.AngleAt(to)) - (lFrom?.angle ?? lv.AngleAt(from)), 0);
        var off = turn * new Vector3(p.x - from.x, 0, p.z - from.y);
        var q = new Vector3(to.x + Mathf.Clamp(off.x, -0.45f, 0.45f), 100, to.y + Mathf.Clamp(off.z, -0.45f, 0.45f)); // from above: a portal on a deck sends onto it
        q.y = (lTo?.y ?? dst.GroundAt(q) ?? dst.BaseY(to)) + R;
        b.v = turn * b.v;
        b.w = turn * b.w;
        b.cell = to; // arriving doesn't count as entering: no ping-pong between the portals
        return q;
    }

    static void Cloth(Ball b, float dt, char tile)
    {
        var v = b.v;
        var w = b.w;
        // ice: no grip (spin and speed stay, barely slows); sand: heavy drag
        float roll = tile == 'I' ? MuRoll * 0.3f : tile == 'M' ? MuRoll * 25 : MuRoll;
        if (tile == 'I')
        {
            float s0 = v.magnitude, ns0 = Mathf.Max(0, s0 - roll * G * dt);
            if (ns0 < 0.01f) { b.v = b.w = Vector3.zero; return; }
            b.v = v * (ns0 / s0);
            b.w.y = Mathf.MoveTowards(w.y, 0, SpinDecel * dt);
            return;
        }
        var slip = new Vector2(v.x + R * w.z, v.z - R * w.x); // contact point velocity on the cloth
        if (slip.sqrMagnitude > 1e-8f)
        {
            // friction changes the slip 3.5x faster than the velocity (solid sphere), so cap at exact rolling
            float k = Mathf.Min(MuSlide * G * dt, slip.magnitude / 3.5f);
            var f = -slip.normalized * k;
            v.x += f.x; v.z += f.y;
            w.x -= 2.5f / R * f.y;
            w.z += 2.5f / R * f.x;
        }
        else
        {
            float s = v.magnitude, ns = Mathf.Max(0, s - roll * G * dt);
            if (ns < 0.01f) { b.v = b.w = Vector3.zero; return; }
            v *= ns / s;
            w.x = v.z / R;
            w.z = -v.x / R;
        }
        w.y = Mathf.MoveTowards(w.y, 0, SpinDecel * dt);
        b.v = v;
        b.w = w;
    }

    // returns the impact speed (0 = no impact), for the sound
    static float BallBall(Ball a, Ball c)
    {
        var d = c.transform.position - a.transform.position;
        bool air = a.airborne || c.airborne;
        if (!air) d.y = 0; // both on the cloth: flat contact
        float dist = d.magnitude;
        if (dist >= 2 * R || dist < 1e-6f) return 0;
        var n = d / dist;
        var push = n * (2 * R - dist) / 2;
        a.transform.position -= push;
        c.transform.position += push;

        float approach = Vector3.Dot(a.v - c.v, n);
        if (approach <= 0) return 0;
        float jn = (1 + EBall) / 2 * approach;
        var j = n * jn; // equal masses; spin is kept, so follow/draw happen naturally
        a.v -= j;
        c.v += j;
        if (air) { Settle(a); Settle(c); }

        // throw: friction at the contact (from a cut angle or english) pushes the object ball off the line of centers
        var rel = a.v + Vector3.Cross(a.w, n * R) - c.v - Vector3.Cross(c.w, -n * R); // contact slip, a relative to c
        var t = rel - Vector3.Dot(rel, n) * n;
        t.y = 0;
        float slip = t.magnitude;
        if (slip > 1e-6f)
        {
            // contact slip changes 7x the impulse (2 balls x (1 + 5/2)), so cap where the surfaces stop sliding
            var jt = t / slip * Mathf.Min(MuBall * jn, slip / 7);
            var dw = Vector3.Cross(n * R, -jt) * (2.5f / (R * R)); // same spin change on both (impulse -jt at +nR, +jt at -nR)
            a.v -= jt;
            c.v += jt;
            a.w += dw;
            c.w += dw;
        }
        a.onCueHit?.Invoke(c);
        c.onCueHit?.Invoke(a);
        return approach;
    }

    // after a 3D hit: a ball on the cloth pushed up takes off, pushed down the cloth holds it
    static void Settle(Ball b)
    {
        if (b.airborne || b.falling) return;
        if (b.v.y > 0) b.airborne = true;
        else b.v.y = 0;
    }

    // returns the impact speed (0 = no impact), for the sound
    static float Cushion(Ball b, LevelBuilder.Wall wall)
    {
        var p = b.transform.position;
        var p2 = new Vector2(p.x, p.z);
        var bb = wall.bounds;
        if (p2.x < bb.xMin - R || p2.x > bb.xMax + R || p2.y < bb.yMin - R || p2.y > bb.yMax + R) return 0;
        var q = Poly.Closest(wall.pts, p2, out bool inside);
        var d = p2 - q;
        if (d.sqrMagnitude < 1e-12f || (!inside && d.sqrMagnitude >= R * R)) return 0;
        var n2 = inside ? -d.normalized : d.normalized; // inside: leave through the nearest edge
        var n = new Vector3(n2.x, 0, n2.y);
        b.transform.position = new Vector3(q.x, p.y, q.y) + n * R;

        float vn = Vector3.Dot(b.v, n);
        if (vn >= 0) return 0;
        b.v -= (1 + ECushion) * vn * n;
        b.v += n * wall.kick;

        // cushion friction on the contact point: side spin (english) bends the rebound
        var surface = new Vector3(-R * b.w.y * n.z, 0, R * b.w.y * n.x);
        var tangentV = b.v - Vector3.Dot(b.v, n) * n;
        var slip = tangentV + surface;
        if (slip.sqrMagnitude > 1e-8f)
        {
            float jt = Mathf.Min(MuCushion * (1 + ECushion) * -vn, slip.magnitude / 3.5f);
            var dv = -slip.normalized * jt;
            b.v += dv;
            b.w.y += 2.5f / R * (n.x * dv.z - n.z * dv.x);
        }

        // cushion contact above the center kills the roll into the rail: the ball leaves sliding and slows
        var railAxis = new Vector3(n.z, 0, -n.x);
        b.w -= Vector3.Dot(b.w, railAxis) * railAxis;
        return -vn;
    }
}
