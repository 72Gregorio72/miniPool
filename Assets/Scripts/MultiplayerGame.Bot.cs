using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Offline 8-ball / 9-ball / snooker against the computer (Multiplayer > "Contro il computer"): the same match as online, played as a
// host with no network (Net.Local: every send is a no-op), no lobby; seat 1 is the computer (PoolAI picks and plays its shots).
// No coins, records or rewards.
public partial class MultiplayerGame
{
    const int Bot = 1;
    PoolAI.Skill? bot;   // the computer's skill; null = an online match
    bool botBusy;        // its turn is being played (BotPlay)
    readonly System.Random botRng = new();

    public void VsComputer(Game g)
    {
        if (net != null) Close();
        levelText = Resources.Load<TextAsset>(g == Game.Snooker ? "SnookerTable" : "PoolTable").text;
        mode = g;
        lines = 1;
        net = Net.Local();
        me = 0;
        players[0] = new Player { id = 0, skin = BallArt.SelectedSkin };
        players[Bot] = new Player { id = Bot };
        tableSkin = GameManager.TableSkin;
        bot = PoolAI.SkillOf(PoolAI.Difficulty);
        StartPool();
    }

    // every frame of an offline match: the computer plays when it's its turn and everything is still
    void BotTurn()
    {
        if (bot == null || botBusy || turn != Bot || shotRunning || !AllStill || !poolCue.gameObject.activeSelf) return;
        botBusy = true;
        StartCoroutine(BotPlay(bot.Value));
    }

    IEnumerator BotPlay(PoolAI.Skill skill)
    {
        float start = Time.time;
        var targets = BotTargets();
        var others = level.balls.Where(b => b != poolCue && b.gameObject.activeSelf).Select(b => b.transform.position).ToList();
        var pockets = level.pockets.Select(p => p.center).ToList();
        var aims = targets.Select(b => b.transform.position).ToList();
        var spots = ballInHand ? BotSpots(skill.spots, aims, others, pockets) : new List<Vector3> { poolCue.transform.position };
        Vector3 spot = spots[0];
        PoolAI.Shot shot = default;
        yield return PoolAI.Think(level, poolCue, spots, at => PoolAI.Candidates(at, aims, others, pockets, skill, botRng), BotScore,
            skill.shots, (s, sh, _) => (spot, shot) = (s, sh));
        while (Time.time - start < 0.8f) yield return null; // "thinking"
        if (ballInHand)
        {
            HostPlaceCue(Bot, spot);
            if (ballInHand) { Respawn(poolCue, FreeSpot(poolCueStart)); ballInHand = false; } // shortcut: may land outside the D, never seen (spots are checked)
            ShowHud();
            yield return new WaitForSeconds(0.5f);
        }
        shot = PoolAI.Miss(shot, skill, botRng);
        // its cue: swings onto the line, pulls back, strikes
        float power = Mathf.Sqrt(Mathf.Clamp01(shot.speed / 40f)); // CueController: speed = power² × 40
        var from = Quaternion.Euler(0, 25, 0) * shot.dir;
        for (float t = 0; t < 1; t += Time.deltaTime / 0.7f) { BotCue(Vector3.Slerp(from, shot.dir, t), 0, shot.tip); yield return null; }
        for (float t = 0; t < 1; t += Time.deltaTime / 0.6f) { BotCue(shot.dir, power * t, shot.tip); yield return null; }
        for (float t = 0; t < 1; t += Time.deltaTime / 0.08f) { BotCue(shot.dir, power * (1 - t), shot.tip); yield return null; }
        SetRemoteCue(Bot, false, shot.dir, 0, Vector2.zero, 0, 0);
        Sfx.Play(Sfx.Kind.Cue, power * power);
        PoolShoot(Bot, shot.dir, shot.speed, shot.tip, 0);
        botBusy = false;
    }

    void BotCue(Vector3 dir, float power, Vector2 tip) => SetRemoteCue(Bot, true, dir, power, tip, 0, 0);

    // the balls it may hit first (the same the rules ask)
    List<Ball> BotTargets()
    {
        var on = level.balls.Where(b => b != poolCue && b.gameObject.activeSelf).ToList();
        if (mode == Game.Nine) return on.Where(b => b.number == on.Min(x => x.number)).ToList();
        if (mode == Game.Snooker) return on.Where(b => Rules.SnookerBallsOn(snookerOn).Contains(b.number)).ToList();
        int g = players[Bot].group;
        if (g == 0) return on.Where(b => b.number != 8).ToList();
        var mine = on.Where(b => Rules.GroupOf(b.number) == g).ToList();
        return mine.Count > 0 ? mine : on.Where(b => b.number == 8).ToList();
    }

    // ball in hand: straight-in spots behind the targets, then random legal spots (in the D for snooker)
    List<Vector3> BotSpots(int n, List<Vector3> aims, List<Vector3> others, List<Vector2> pockets)
    {
        var spots = new List<Vector3>();
        void Try(Vector3 q)
        {
            if (spots.Count >= n || level.GroundAt(q) is not float y) return;
            q.y = y + Ball.Radius;
            if (HandOk(q)) spots.Add(q);
        }
        foreach (var a in aims.OrderBy(_ => botRng.Next()))
            foreach (var pk in pockets)
                if (PoolAI.Clear(a, new Vector3(pk.x, a.y, pk.y), others))
                    Try(a - new Vector3(pk.x - a.x, 0, pk.y - a.z).normalized * 1.5f);
        var box = mode == Game.Snooker ? new Rect(BaulkX - DRadius, CentreZ - DRadius, DRadius, 2 * DRadius)
            : new Rect(level.bounds.min.x, level.bounds.min.z, level.bounds.size.x, level.bounds.size.z);
        for (int i = 0; i < 200 && spots.Count < n; i++)
            Try(new Vector3(box.x + (float)botRng.NextDouble() * box.width, 0, box.y + (float)botRng.NextDouble() * box.height));
        if (spots.Count == 0) spots.Add(poolCue.transform.position);
        return spots;
    }

    // how good a played-ahead shot is for the computer: the rules' verdict, then the next pots it leaves
    float BotScore(PoolPhysics.ShotResult r)
    {
        bool foul, keep, win, lose;
        float gain = r.potted.Count(n => n != 0);
        if (mode == Game.Snooker)
        {
            int reds = level.balls.Count(b => b.number == 1 && b.gameObject.activeSelf);
            var s = Rules.Snooker(snookerOn, reds, r.firstHit, r.potted, r.lost);
            (foul, keep) = (s.foul, s.keepTurn);
            int mine = players[Bot].score + s.points, theirs = Opponent(Bot).score + s.penalty;
            win = s.over && mine > theirs;
            lose = s.over && !win;
            gain = s.points - s.penalty;
        }
        else
        {
            var g = players[Bot].group;
            var s = mode == Game.Nine
                ? Rules.NineBall(level.balls.Where(b => b.number != 0 && b.gameObject.activeSelf).Select(b => b.number).DefaultIfEmpty(9).Min(), r.firstHit, r.potted, r.lost)
                : Rules.EightBall(g, g != 0 && !level.balls.Any(b => b.gameObject.activeSelf && Rules.GroupOf(b.number) == g), isBreak, r.firstHit, r.potted, r.lost);
            (foul, keep, win, lose) = (s.foul, s.keepTurn, s.over && s.shooterWins, s.over && !s.shooterWins);
        }
        if (win) return 1000;
        if (lose) return -1000;
        float v = (foul ? -100 : keep ? 50 : 0) + 5 * gain;
        if (keep) // position: open pots left for the next shot (approximation: same targets, where they stopped)
        {
            var pockets = level.pockets.Select(p => p.center).ToList();
            var ends = Enumerable.Range(0, level.balls.Count).Where(i => level.balls[i] != poolCue && level.balls[i].gameObject.activeSelf && !r.potted.Contains(level.balls[i].number) && !r.lost.Contains(level.balls[i].number))
                .Select(i => (ball: level.balls[i], at: r.ends[i])).ToList();
            var targets = BotTargets();
            var others = ends.Select(e => e.at).ToList();
            v += 3 * Mathf.Min(3, ends.Count(e => targets.Contains(e.ball) && pockets.Any(pk => PoolAI.Open(r.cueEnd, e.at, pk, others, 60))));
        }
        return v;
    }
}
