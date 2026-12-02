using System.Collections.Generic;
using System.Linq;

// Level rules, kept pure so they can be unit-tested.
// Goal: pot the level's ball (single player: Worlds.BallOf, online: the 8). Every other ball can be potted freely, in any
// order. The level restarts on a cue foul (no ball hit, cue potted, cue lost) or when a numbered ball is lost (off the
// table / spikes); grey balls can be lost freely.
public static class Rules
{
    public struct Outcome
    {
        public bool restart, win;
        public string message;
    }

    // a foul with fouls left (the level's "falli" line) is forgiven: one is spent and the shot is undone; none left = restart
    public static bool SpendFoul(ref int left)
    {
        if (left <= 0) return false;
        left--;
        return true;
    }

    // crown on a level: won in at most `par` shots (best = fewest shots of a winning run, 0 = never won; par 0 = not set)
    public static bool Crown(int best, int par) => par > 0 && best > 0 && best <= par;

    /// <summary>Single-player difficulty (GameManager.Mode): easy = aim line of the ball hit too, unlocks only levels.</summary>
    public enum Mode { Easy, Normal, Hard }

    /// <summary>Coins for a won level: nothing in easy; otherwise a little, more the first time it's beaten in normal/hard,
    /// for a new crown and for the first win in hard. A secret level (Worlds.IsSecret) pays ten times as much.</summary>
    public static int Reward(Mode mode, bool firstBeaten, bool newCrown, bool firstHard, bool secret = false) =>
        (mode == Mode.Easy ? 0 : 5 + (firstBeaten ? 20 : 0) + (newCrown ? 30 : 0) + (firstHard ? 15 : 0)) * (secret ? SecretPay : 1);
    public const int SecretPay = 10;

    /// <summary>The champion poster's titles, one more per world beaten (every level of it): from Novellino up to Pool Master.</summary>
    public static readonly string[] Titles = { "Novellino", "Apprendista", "Sfidante", "Professionista", "Campione", "Gran Campione", "Pool Master" };

    /// <summary>The title for this many worlds beaten (the last one also for more).</summary>
    public static string Title(int worldsBeaten) => Titles[System.Math.Clamp(worldsBeaten, 0, Titles.Length - 1)];

    /// <summary>A world's secret level opens when every one of its levels has the crown.</summary>
    public static bool SecretOpen(int crowns, int levels) => levels > 0 && crowns >= levels;

    /// <summary>Crowns owned: one per crowned level (secret ones too), never spent, never more than the levels.</summary>
    public static int Crowns(IEnumerable<int> levels, System.Func<int, bool> crowned) => levels.Distinct().Count(crowned);

    /// <summary>Levels open one after the other: the first of `order` always, any other once the one before it is completed.</summary>
    public static bool Unlocked(System.Collections.Generic.IList<int> order, int level, System.Func<int, bool> completed)
    {
        int i = order.IndexOf(level);
        return i == 0 || i > 0 && completed(order[i - 1]);
    }

    /// <param name="firstHit">first ball the cue touched, -1 if none</param>
    /// <param name="potted">balls that dropped into a pocket this shot</param>
    /// <param name="lost">balls that left the table without a pocket (fell off, spikes) this shot</param>
    /// <param name="target">the ball to pot</param>
    public static Outcome Evaluate(int firstHit, IReadOnlyCollection<int> potted, IReadOnlyCollection<int> lost, int target = 8)
    {
        var o = new Outcome();
        if (potted.Contains(0)) o.message = "Bianca in buca";
        else if (lost.Contains(0)) o.message = "Bianca persa";
        else if (firstHit < 0) o.message = "Nessuna palla colpita";
        else if (lost.Contains(target)) o.message = target == 8 ? "Nera persa" : $"Palla {target} persa";
        else if (lost.Any(n => n != 0 && n != BallArt.Grey)) o.message = $"Palla {lost.First(n => n != 0 && n != BallArt.Grey)} persa"; // any numbered ball off the table; greys are free
        o.restart = o.message != null;
        o.win = !o.restart && potted.Contains(target);
        return o;
    }

    // ---------- single-player run (GameManager) ----------

    // Shots, attempts and forgiven fouls of one level; pure, so the restart / forgiven foul / win flow is tested in RulesTests.
    public class Run
    {
        public int attempts, shots, fouls, foulsLeft; // fouls = the level's "falli" line; foulsLeft = left in this attempt
        public enum End { Restart, Forgiven, Continue, Win }

        // a (re)start of the level: a new attempt, shots and fouls from scratch
        public void Begin(int fouls) { attempts++; shots = 0; foulsLeft = this.fouls = fouls; }
        public void Shot() => shots++;

        // the shot is over. Restart = a foul with no fouls left; Forgiven = a foul paid with one (the cue and the target go back to their start)
        public End EndShot(int firstHit, IReadOnlyCollection<int> potted, IReadOnlyCollection<int> lost, int target, out string message)
        {
            var o = Evaluate(firstHit, potted, lost, target: target);
            return Resolve(o, out message);
        }

        /// <summary>Resolves a numbered ball lost by the moving level while the player is aiming, without treating it as a new shot.</summary>
        public End EndIdleLoss(int ball, int target, out string message)
        {
            var o = Evaluate(0, System.Array.Empty<int>(), new[] { ball }, target);
            return Resolve(o, out message);
        }

        End Resolve(Outcome o, out string message)
        {
            if (o.restart && SpendFoul(ref foulsLeft)) { message = o.message + $"\nFallo concesso: si continua (falli rimasti: {foulsLeft})"; return End.Forgiven; }
            if (o.restart) { message = o.message + "\nSi ricomincia il livello"; return End.Restart; }
            message = null;
            return o.win ? End.Win : End.Continue;
        }
    }

    // ---------- 8-ball (online "Biliardo" mode, 2 players, turns) ----------
    // groups: 1 = solids (1-7), 2 = stripes (9-15), 0 = none (the 8, or the table is still open)
    public static int GroupOf(int n) => n >= 1 && n <= 7 ? 1 : n >= 9 && n <= 15 ? 2 : 0;
    public static string GroupName(int g) => g == 1 ? "piene" : g == 2 ? "mezze" : "tavolo aperto";

    public struct PoolShot
    {
        public bool foul, keepTurn, over, shooterWins; // foul: the other player gets the cue ball in hand
        public bool respot;                             // 9-ball: the 9 goes back on its spot
        public int assign;                              // open table: the group the shooter gets (0 = still open)
        public string message;
    }

    // One shot. group = the shooter's group (0 = open table); cleared = their group was all down before this shot (now the 8 is theirs).
    // potted in the order they dropped. Simplified: no rail-after-contact rule, no called pocket, balls off the table stay out.
    public static PoolShot EightBall(int group, bool cleared, bool isBreak, int firstHit, IReadOnlyList<int> potted, IReadOnlyCollection<int> lost)
    {
        var s = new PoolShot();
        if (potted.Contains(0)) s.message = "Bianca in buca";
        else if (lost.Contains(0)) s.message = "Bianca fuori dal tavolo";
        else if (firstHit < 0) s.message = "Nessuna palla colpita";
        else if (group == 0 && firstHit == 8 && !isBreak) s.message = "Nera colpita per prima";
        else if (group != 0 && !cleared && GroupOf(firstHit) != group) s.message = "Colpita per prima una palla non tua";
        else if (group != 0 && cleared && firstHit != 8) s.message = "Dovevi colpire la nera";
        else if (lost.Any(n => n != 8)) s.message = "Palla fuori dal tavolo";
        s.foul = s.message != null;

        if (potted.Contains(8) || lost.Contains(8))
        {
            s.over = true;
            // shortcut: the 8 on a clean break wins outright (no re-rack / respot), fine for a casual game
            s.shooterWins = potted.Contains(8) && !s.foul && (isBreak || (group != 0 && cleared));
            s.message = s.shooterWins ? "Nera in buca: vittoria" : lost.Contains(8) ? "Nera fuori dal tavolo"
                : s.foul ? "Nera in buca con fallo (" + s.message + ")" : "Nera in buca troppo presto";
            return s;
        }
        if (s.foul) return s;
        var balls = potted.Where(n => n != 0 && n != 8).ToList();
        if (group == 0 && !isBreak && balls.Count > 0) s.assign = GroupOf(balls[0]);
        int mine = group != 0 ? group : s.assign;
        s.keepTurn = mine == 0 ? balls.Count > 0 : balls.Any(n => GroupOf(n) == mine);
        return s;
    }

    // ---------- 9-ball (online "Palla 9", 2 players, turns) ----------

    /// <summary>One 9-ball shot. lowest = lowest numbered ball on the table before the shot: it must be hit first.
    /// Any ball potted keeps the turn; the 9 potted without a foul wins (break and combos too); a foul gives the cue ball in hand.
    /// Simplified: no push out, no three-foul rule, no rail rule; a 9 potted with a foul or off the table is respotted, other balls off the table stay out.</summary>
    public static PoolShot NineBall(int lowest, int firstHit, IReadOnlyList<int> potted, IReadOnlyCollection<int> lost)
    {
        var s = new PoolShot();
        if (potted.Contains(0)) s.message = "Bianca in buca";
        else if (lost.Contains(0)) s.message = "Bianca fuori dal tavolo";
        else if (firstHit < 0) s.message = "Nessuna palla colpita";
        else if (firstHit != lowest) s.message = $"Dovevi colpire prima la {lowest}";
        else if (lost.Count > 0) s.message = "Palla fuori dal tavolo";
        s.foul = s.message != null;
        if (!s.foul && potted.Contains(9))
        {
            s.over = s.shooterWins = true;
            s.message = "9 in buca: vittoria";
            return s;
        }
        s.respot = potted.Contains(9) || lost.Contains(9);
        s.keepTurn = !s.foul && potted.Any(n => n != 0);
        return s;
    }

    // ---------- snooker (online "Snooker", 2 players, turns) ----------
    // ball values: 0 = cue, 1 = red, 2 yellow, 3 green, 4 brown, 5 blue, 6 pink, 7 black
    // ball on: 1 = a red, 0 = a colour of choice (after a red), 2..7 = that colour (the final clearance, in order)
    public static readonly string[] SnookerNames = { "bianca", "rossa", "gialla", "verde", "marrone", "blu", "rosa", "nera" };

    /// <summary>The balls that may be hit first for this ball on (what an AI should aim at).</summary>
    public static int[] SnookerBallsOn(int on) => on == 1 ? new[] { 1 } : on == 0 ? new[] { 2, 3, 4, 5, 6, 7 } : new[] { on };

    /// <summary>Points still on the table: 8 per red (red + black), the colour owed after a red, the colours.</summary>
    public static int SnookerRemaining(int on, int reds) => reds * 8 + (on == 0 ? 7 : 0) + (on >= 2 ? Enumerable.Range(on, 8 - on).Sum() : 27);

    public struct SnookerShot
    {
        public bool foul, keepTurn, over; // over: the frame ends, the higher score wins
        public int points, penalty;       // points to the shooter / penalty to the opponent on a foul
        public int nextOn;                // ball on for the next shot
        public List<int> respot;          // colours to put back on their spots (highest first)
        public string message;
    }

    /// <summary>One snooker shot. on = ball on (see above), reds = reds on the table when the shot started.
    /// Simplified: the colour hit first is the nominated one; no free ball, miss rule, touching ball, push shot; balls off the table stay out
    /// (colours are respotted). A foul on the final black, or the black potted, ends the frame.</summary>
    public static SnookerShot Snooker(int on, int reds, int firstHit, IReadOnlyList<int> potted, IReadOnlyCollection<int> lost)
    {
        var s = new SnookerShot { respot = new List<int>() };
        var ballsOn = SnookerBallsOn(on);
        int nominated = on == 0 ? (firstHit >= 2 ? firstHit : -1) : on; // shortcut: nominating = the colour hit first, add a choice if players ask
        if (potted.Contains(0)) s.message = "Bianca in buca";
        else if (lost.Contains(0)) s.message = "Bianca fuori dal tavolo";
        else if (firstHit < 0) s.message = "Nessuna palla colpita";
        else if (!ballsOn.Contains(firstHit)) s.message = on == 0 ? "Dovevi colpire prima una colorata" : $"Dovevi colpire prima la {SnookerNames[on]}";
        else if (lost.Count > 0) s.message = "Palla fuori dal tavolo";
        else if (potted.Any(n => on == 1 ? n != 1 : n != nominated)) s.message = "Imbucata una palla non in gioco";
        s.foul = s.message != null;
        var involved = potted.Concat(lost).Append(firstHit).Append(on == 0 ? System.Math.Max(nominated, 0) : on);
        if (s.foul) s.penalty = System.Math.Max(4, involved.Max());
        else s.points = potted.Sum();
        s.keepTurn = !s.foul && potted.Count > 0;
        int redsAfter = reds - potted.Concat(lost).Count(n => n == 1);
        s.nextOn = s.keepTurn ? (on == 1 ? 0 : on == 0 ? (redsAfter > 0 ? 1 : 2) : on + 1)
            : redsAfter > 0 ? 1 : on >= 2 ? on : 2;
        // the colours come back, except the ball on potted in the final clearance
        if (s.foul || on < 2) s.respot.AddRange(potted.Concat(lost).Where(n => n >= 2).Distinct().OrderByDescending(n => n));
        s.over = on == 7 && (s.foul || potted.Contains(7));
        return s;
    }
}
