using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// A replay = the true story of one session on a level, from StartLevel to the win: every physics step the game ran (its dt,
/// so the frame-dependent step sizes come out bit for bit), every shot (the exact PoolPhysics.Shoot arguments), every shot's
/// end, undo, back and restart, in the order they happened. Lives spent (fouls, undo, back) are part of it: the replay shows
/// them as they were played. Played back by GameManager (GameManager.Replay.cs), which runs its own flow on these events, so
/// the rewinds and checkpoints come out the same. Saved as text in persistentDataPath/Replay.
/// </summary>
public class Replay
{
    public enum Kind { Step = 'd', Shot = 's', End = 'e', Undo = 'u', Back = 'b', Load = 'l' }

    public struct Ev
    {
        public Kind kind;
        public float dt;         // Step
        public Vector3 dir;      // Shot
        public float speed, tipX, tipY, elevation;
    }

    public int level;
    public string text;  // the level as it was played (a later edit of the file doesn't break the replay)
    public string date;
    public readonly List<Ev> events = new();

    public int Shots => events.Count(e => e.kind == Kind.Shot);

    public void Add(Kind k) => events.Add(new Ev { kind = k });
    public void Step(float dt) => events.Add(new Ev { kind = Kind.Step, dt = dt });
    public void Shot(Vector3 dir, float speed, float tipX, float tipY, float elevation) =>
        events.Add(new Ev { kind = Kind.Shot, dir = dir, speed = speed, tipX = tipX, tipY = tipY, elevation = elevation });

    /// <summary>The physics of a Step or Shot event (the rest is GameManager's flow).</summary>
    public static void Apply(LevelBuilder.Level lv, Ball cue, Ev e)
    {
        if (e.kind == Kind.Step) PoolPhysics.Simulate(lv, e.dt);
        else if (e.kind == Kind.Shot) PoolPhysics.Shoot(cue, e.dir, e.speed, e.tipX, e.tipY, e.elevation);
    }

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F(float f) => f.ToString("R", Inv);
    static float P(string s) => float.Parse(s, Inv);

    // header lines, one event per line, then "testo" and the level text to the end
    public string Write()
    {
        var sb = new StringBuilder();
        sb.Append("minipool-replay 1\nlivello ").Append(level).Append("\ndata ").Append(date).Append('\n');
        foreach (var e in events)
        {
            sb.Append((char)e.kind);
            if (e.kind == Kind.Step) sb.Append(' ').Append(F(e.dt));
            if (e.kind == Kind.Shot)
                foreach (var f in new[] { e.dir.x, e.dir.y, e.dir.z, e.speed, e.tipX, e.tipY, e.elevation }) sb.Append(' ').Append(F(f));
            sb.Append('\n');
        }
        sb.Append("testo\n").Append(text);
        return sb.ToString();
    }

    /// <summary>Null if the text isn't a replay.</summary>
    public static Replay Read(string s)
    {
        var lines = s.Replace("\r", "").Split('\n');
        if (lines.Length < 4 || lines[0] != "minipool-replay 1") return null;
        var r = new Replay();
        try
        {
            int i = 1;
            for (; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l == "testo") { r.text = string.Join("\n", lines.Skip(i + 1)); break; }
                if (l.StartsWith("livello ")) r.level = int.Parse(l.Substring(8), Inv);
                else if (l.StartsWith("data ")) r.date = l.Substring(5);
                else if (l.Length > 0)
                {
                    var p = l.Split(' ');
                    var e = new Ev { kind = (Kind)l[0] };
                    if (e.kind == Kind.Step) e.dt = P(p[1]);
                    if (e.kind == Kind.Shot) (e.dir, e.speed, e.tipX, e.tipY, e.elevation) = (new Vector3(P(p[1]), P(p[2]), P(p[3])), P(p[4]), P(p[5]), P(p[6]), P(p[7]));
                    r.events.Add(e);
                }
            }
        }
        catch (System.Exception) { return null; } // a broken file: not a replay
        return r.text != null && r.level > 0 ? r : null;
    }

    public static string Folder => Path.Combine(Application.persistentDataPath, "Replay");

    public string Save()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"level{level:00}-{System.DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(path, Write());
        return path;
    }

    /// <summary>Saved replays, newest first.</summary>
    public static List<string> List() => Directory.Exists(Folder)
        ? Directory.GetFiles(Folder, "*.txt").OrderByDescending(File.GetLastWriteTimeUtc).ToList() : new List<string>();
}
