using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Online snooker: 15 reds + 6 colours on a 12-ft table (Resources/SnookerTable.txt, playing area 25 x 13 tiles), scores, Rules.Snooker per shot.
// Ball number = snooker value (1 = red ... 7 = black, Rules.SnookerNames): the numbered pool balls 1-7 repainted with a plain colour.
// The cue ball is in hand inside the D at the break and after it's potted; any other foul = the opponent plays from where it lies.
public partial class MultiplayerGame
{
    int snookerOn = 1;  // Rules.Snooker's ball on (1 = red, 0 = colour of choice, 2..7 = that colour)
    int shotReds;       // reds on the table when the shot started

    // table geometry in units (1 = 1/7 m), x along the length from the baulk cushion; real 3569 mm table scaled to the 25 tiles of felt
    const float MmToUnits = 25f / 3569, CushionX = 0.5f, CentreZ = 7;
    static readonly float BaulkX = CushionX + 737 * MmToUnits, DRadius = 292 * MmToUnits;
    static readonly float TopX = CushionX + 25;
    // shortcut: snooker balls are 52.5 mm, here they keep the pool size (57 mm, Ball.Radius is shared by the physics); scale it if it plays too tight

    // spot of each colour (2 yellow, 3 green, 4 brown on the baulk line; 5 blue centre, 6 pink, 7 black)
    static Vector2 SnookerSpot(int value) => value switch
    {
        2 => new Vector2(BaulkX, CentreZ - DRadius),
        3 => new Vector2(BaulkX, CentreZ + DRadius),
        4 => new Vector2(BaulkX, CentreZ),
        5 => new Vector2(CushionX + 12.5f, CentreZ),
        6 => new Vector2(TopX - 892 * MmToUnits, CentreZ),
        _ => new Vector2(TopX - 324 * MmToUnits, CentreZ),
    };

    Vector3 OnTable(Vector2 p)
    {
        var q = new Vector3(p.x, 0, p.y);
        q.y = (level.GroundAt(q) ?? 0) + Ball.Radius;
        return q;
    }

    // inside the D: behind the baulk line, within its radius from the brown spot
    static bool InD(Vector3 q) => q.x <= BaulkX && new Vector2(q.x - BaulkX, q.z - CentreZ).magnitude <= DRadius;

    // where the cue ball in hand may go
    bool HandOk(Vector3 q) => CueSpotOk(q) && (mode != Game.Snooker || InD(q));

    // host: colours on their spots, the reds' triangle right behind the pink (apex towards it), the cue in hand in the D
    void SnookerRack()
    {
        foreach (var b in level.balls.Where(b => b.number != 0).ToList()) { level.balls.Remove(b); Destroy(b.gameObject); }
        void Add(int n, Vector3 at) { var b = LevelBuilder.SpawnBall(n, at, level.root); SnookerPaint(b); level.balls.Add(b); }
        for (int v = 2; v <= 7; v++) Add(v, OnTable(SnookerSpot(v)));
        float s = Ball.Radius * 2 * 1.002f; // same tiny gap as LevelBuilder.Rack
        var apex = OnTable(SnookerSpot(6) + new Vector2(s + 0.02f, 0));
        for (int k = 0; k < 5; k++)
            for (int i = 0; i <= k; i++)
                Add(1, apex + new Vector3(k * s * 0.8660254f, 0, (i - k / 2f) * s));
        snookerOn = 1;
        foreach (var p in players.Values) p.score = 0;
        ballInHand = true;
    }

    // shortcut: the pot effect (Juice.Pot) still uses the pool colour of the number, give Juice a colour override if it shows
    static readonly Color[] SnookerColors =
    {
        Color.white, new(0.78f, 0.06f, 0.06f), new(1f, 0.84f, 0.1f), new(0.05f, 0.5f, 0.22f),
        new(0.45f, 0.24f, 0.1f), new(0.1f, 0.3f, 0.9f), new(1f, 0.52f, 0.68f), new(0.06f, 0.06f, 0.07f),
    };
    static readonly Dictionary<int, Material> snookerMats = new();

    // plain colour, no number: a copy of the grey ball's material (same shader and smoothness) without its texture
    static void SnookerPaint(Ball b)
    {
        if (b.number < 1 || b.number > 7) return;
        if (!snookerMats.TryGetValue(b.number, out var m) || !m)
        {
            m = snookerMats[b.number] = new Material(BallArt.Material(BallArt.Grey));
            m.mainTexture = Texture2D.whiteTexture;
            m.color = SnookerColors[b.number];
        }
        foreach (var r in b.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
    }

    void EvaluateSnooker()
    {
        var shooter = players[turn];
        var other = Opponent(turn);
        var s = Rules.Snooker(snookerOn, shotReds, shotFirstHit, shotPotted, shotLost);
        shotRunning = false;
        if (s.foul) other.score += s.penalty;
        else shooter.score += s.points;
        // colours back on their spot; taken = the highest free spot; none free = the nearest free place to its own
        // shortcut: the real rule puts it as near its spot as possible towards the top cushion, fine for a casual game
        foreach (var v in s.respot)
        {
            var b = level.balls.First(x => x.number == v);
            var own = OnTable(SnookerSpot(v));
            var spot = CueSpotOk(own, b) ? own
                : Enumerable.Range(2, 6).Reverse().Select(w => OnTable(SnookerSpot(w))).Where(q => CueSpotOk(q, b)).DefaultIfEmpty(FreeSpot(own, b)).First();
            Respawn(b, spot);
        }
        snookerOn = s.nextOn;
        if (s.over || !level.balls.Any(b => b.number != 0 && b.gameObject.activeSelf))
        {
            // shortcut: a tie re-spots the black in real snooker; here who scored last wins
            int last = s.foul ? other.id : shooter.id;
            int win = shooter.score > other.score ? shooter.id : other.score > shooter.score ? other.id : last;
            EndPool(win, $"{shooter.score} - {other.score}");
            return;
        }
        if (!s.keepTurn) turn = other.id;
        if (!poolCue.gameObject.activeSelf)
        {
            Respawn(poolCue, FreeSpot(poolCueStart));
            ballInHand = true; // in the D (HandOk)
        }
        ShowHud();
        if (s.foul) ToastAll($"{s.message}: {s.penalty} punti a {Tag(other.id)}");
    }

    void ShowSnookerHud(string title, string help)
    {
        int reds = level.balls.Count(b => b.number == 1 && b.gameObject.activeSelf);
        string on = snookerOn == 0 ? "una colorata" : Rules.SnookerNames[Mathf.Min(snookerOn, 7)];
        ui.ShowMatchHud(title, players.Values.Where(p => !p.gone)
            .Select(p => (PlayerColor(p.id), Name(p.id) + (p.id == turn ? "  ◀" : ""), p.score)).ToList(),
            $"restano {Rules.SnookerRemaining(snookerOn, reds)}", $"Palla in gioco: {on}   ·   {help}");
    }
}
