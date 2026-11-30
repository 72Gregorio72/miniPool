using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Quick match, reconnection and the clients' sounds.
// Quick match (minigolf only): an open public match of strangers (Net.FindQuick), or a new one listed for the others (Net.Publish);
// it leaves the list when it starts. Matches made with "Crea ..." are never listed: only their code gets you in.
// Reconnection: a client that loses the host tries to get back in for RejoinWindow seconds (new Relay allocation, same join code) and
// says who it is with the token of its Hello; the host keeps its seat (cue, 8, points) that long, then it is out as before.
// The host never migrates: if it goes, the clients' attempts fail and the match ends with a message.
// Sounds: the host records the sounds of its simulation (Sfx.tap) and sends the loudest of each kind in the state, the clients play them.
public partial class MultiplayerGame
{
    public const float RejoinWindow = 30;

    string token;        // client: who I am for the host, same for every reconnection to this match
    float rejoinUntil = -1; // client: trying to get back in until this time (unscaled), -1 = connected
    byte[] phase;        // host: the last RoundEnd / Build / PoolEnd sent (null = a round is being played), resent to who rejoins

    // ---------- quick match ----------

    public async void Quick(string levelSource)
    {
        ui.ShowMultiplayer("Cerco una partita…");
        string code;
        try { code = await Net.FindQuick(); }
        catch (Exception e) { Debug.LogWarning(e); ui.ShowMultiplayer("Ricerca non riuscita: " + e.Message); return; }
        if (code != null)
        {
            net = NewNet();
            try { await net.Join(code); return; }
            catch (Exception e) { Debug.LogWarning(e); Close(); } // shortcut: a stale listing (host gone) -> make a new match, try the next one if it happens often
        }
        Host(levelSource, quick: true);
    }

    // ---------- reconnection: pure rules (RejoinTests) ----------

    /// <summary>The seat a rejoining player takes back: the one still in the match with the same token, -1 = none (a stranger).</summary>
    public static int RejoinSeat(string token, IEnumerable<(int id, string token, bool gone)> seats) =>
        string.IsNullOrEmpty(token) ? -1 : seats.Where(s => !s.gone && s.token == token).Select(s => s.id).DefaultIfEmpty(-1).First();

    /// <summary>A seat kept since `since` (-1 = connected) is given up at `now`.</summary>
    public static bool SeatExpired(float since, float now) => since >= 0 && now - since > RejoinWindow;

    // ---------- reconnection: host ----------

    // the connection `from` said hello with the token of `seat`: it gets that seat back with the whole state
    void Rejoined(int from, int seat)
    {
        net.Move(from, seat);
        var p = players[seat];
        p.away = -1;
        net.Send(seat, LobbyMsg(seat));
        if (level != null && round > 0) net.Send(seat, RoundMsg());
        if (phase != null) net.Send(seat, phase);
        ToastAll($"{Tag(seat)} è rientrato");
    }

    // host, every frame: a seat kept too long is given up
    void CheckAway()
    {
        foreach (var p in players.Values.ToList())
            if (!p.gone && SeatExpired(p.away, Time.unscaledTime)) Gone(p.id);
    }

    // host -> everyone, remembered for whoever rejoins later
    void SendPhase(byte[] msg)
    {
        phase = msg;
        net.Send(-1, msg);
    }

    // the table as it is now: everyone at a round start, a rejoining player any time
    byte[] RoundMsg()
    {
        var balls = level.balls;
        return Net.Msg(Round, w =>
        {
            w.Write(round);
            w.Write(levelText);
            WritePlayers(w);
            w.Write(balls.Count);
            foreach (var b in balls)
            {
                var q = b.transform.position;
                w.Write((byte)b.number); w.Write((sbyte)b.owner); w.Write(q.x); w.Write(q.y); w.Write(q.z);
            }
        });
    }

    // ---------- reconnection: client ----------

    void HostLost()
    {
        myReady = false;
        if (net.lastReason == Unity.Networking.Transport.Error.DisconnectReason.ClosedByRemote) { Fail("La partita è stata chiusa dall'host"); return; }
        if (rejoinUntil < 0)
        {
            rejoinUntil = Time.unscaledTime + RejoinWindow;
            menuOpen = false;
            if (cueCtl) cueCtl.enabled = false;
            ui.ShowReconnecting(Leave);
        }
        TryRejoin();
    }

    async void TryRejoin()
    {
        await System.Threading.Tasks.Task.Yield(); // out of Net.Update, which raised the Disconnect: Rejoin replaces its driver
        while (net != null && rejoinUntil > 0)
        {
            var n = net;
            try { await n.Rejoin(); return; } // then the Connect event sends Hello, the host answers with the lobby and the round
            catch (Exception e) { Debug.LogWarning("[Net] riconnessione: " + e.Message); }
            await System.Threading.Tasks.Task.Delay(2000);
            if (net != n) return; // left meanwhile
        }
    }

    // client, every frame
    void CheckRejoin()
    {
        if (rejoinUntil > 0 && Time.unscaledTime > rejoinUntil) Fail("Connessione persa: l'host non risponde, partita finita");
    }

    // ---------- sounds ----------

    readonly float[] heard = new float[256]; // host: loudest sound of each kind since the last state

    void HostSimulate()
    {
        Sfx.tap = (k, s) => { if (k < heard.Length) heard[k] = Mathf.Max(heard[k], s); return true; };
        try { PoolPhysics.Simulate(level, Mathf.Min(Time.deltaTime, 0.05f)); }
        finally { Sfx.tap = null; }
    }

    // the moving parts' sounds come from the host: here they'd play twice
    void ClientShowMoving()
    {
        Sfx.tap = (_, _) => false;
        try { PoolPhysics.ShowMoving(level, Time.deltaTime); }
        finally { Sfx.tap = null; }
    }

    /// <summary>Writes the heard sounds (kind number, strength 0..1 in a byte) and clears them.</summary>
    public static void WriteSounds(BinaryWriter w, float[] heard)
    {
        int n = heard.Count(s => s > 0);
        w.Write((byte)n);
        for (int k = 0; k < heard.Length; k++)
            if (heard[k] > 0)
            {
                w.Write((byte)k);
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(heard[k] * 255), 1, 255));
                heard[k] = 0;
            }
    }

    /// <summary>The sounds of a state: (kind number, strength). Kinds this build doesn't know are the caller's to skip.</summary>
    public static List<(int kind, float strength)> ReadSounds(BinaryReader r)
    {
        var list = new List<(int, float)>();
        int n = r.ReadByte();
        for (int i = 0; i < n; i++) list.Add((r.ReadByte(), r.ReadByte() / 255f));
        return list;
    }

    static readonly int SfxKinds = Enum.GetValues(typeof(Sfx.Kind)).Length;

    static void PlaySounds(BinaryReader r)
    {
        foreach (var (k, s) in ReadSounds(r)) if (k < SfxKinds) Sfx.Play((Sfx.Kind)k, s);
    }
}
