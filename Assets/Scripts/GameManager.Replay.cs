using UnityEngine;
using UnityEngine.InputSystem;

// Replays (Replay.cs): GameManager records the session from StartLevel to the win, and plays a saved one back through its own
// flow (SimStep, OnShot, EndShot, Undo, Back, Load), so fouls, lives and checkpoints come out exactly as they were.
// Playback: the recorded dt at real speed (1x / 2x), aiming time 6x faster, the cue winds up before each shot.
public partial class GameManager
{
    Replay rec;    // the session being played (null for user levels)
    Replay replay; // the one playing back (null = normal game)
    int replayAt, replayShot;
    float replayBudget, windup, replaySpeed = 1;
    bool skipping, replayDone;
    const float Windup = 0.8f, AimSpeedUp = 6f;

    bool SaveReplay()
    {
        try { rec.Save(); return true; }
        catch (System.Exception e) { Debug.LogWarning($"MiniPool: replay non salvato: {e.Message}"); return false; }
    }

    void PlayReplay(Replay r)
    {
        if (Away(LevelScene, g => g.PlayReplay(r))) return;
        customText = null;
        rec = null;
        replay = r;
        replayAt = replayShot = 0;
        replayBudget = windup = 0;
        replaySpeed = 1;
        skipping = replayDone = false;
        run.attempts = 0;
        levelStart = Time.time;
        ReplayBar();
        ReplayEvents(); // the first event is the level's load
    }

    void ReplayBar() => ui.ReplayBar(replayDone ? "Fine del replay" : $"Replay   ·   Tiro {replayShot}/{replay.Shots}", replaySpeed > 1 ? "2x" : "1x",
        () => { replaySpeed = replaySpeed > 1 ? 1 : 2; ReplayBar(); }, () => skipping = !replayDone, ExitReplay);

    void ReplayUpdate()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) { ExitReplay(); return; }
        if (level == null) return;
        replayBudget += Time.unscaledDeltaTime * replaySpeed * (state == State.Aiming ? AimSpeedUp : 1);
        ReplayEvents();
    }

    // runs the events the time budget covers; a shot waits for the cue's wind-up; skipping runs to the end of the next shot
    void ReplayEvents()
    {
        while (replay != null && replayAt < replay.events.Count)
        {
            var e = replay.events[replayAt];
            switch (e.kind)
            {
                case Replay.Kind.Step:
                    if (!skipping && replayBudget < e.dt) return;
                    if (!skipping) replayBudget -= e.dt;
                    SimStep(e.dt);
                    break;
                case Replay.Kind.Shot:
                    float pull = Mathf.Clamp01(Mathf.Sqrt(e.speed / (cueCtl.maxSpeed * BallArt.Cues[BallArt.SelectedCue].power)));
                    if (!skipping && windup < Windup && cue)
                    {
                        WindUp(e, pull, windup / Windup);
                        windup += Time.unscaledDeltaTime * replaySpeed;
                        replayBudget = 0;
                        return;
                    }
                    windup = 0;
                    cueCtl.Stick.gameObject.SetActive(false);
                    Sfx.Play(Sfx.Kind.Cue, pull * pull);
                    Replay.Apply(level, cue, e);
                    OnShot();
                    replayShot++;
                    ReplayBar();
                    break;
                case Replay.Kind.End: EndShot(); break;
                case Replay.Kind.Undo: Undo(); break;
                case Replay.Kind.Back: Back(); break;
                case Replay.Kind.Load: Load(replay.level); break;
            }
            replayAt++;
            if (e.kind == Replay.Kind.End && skipping) { skipping = false; replayBudget = 0; return; }
        }
        if (replay != null && !replayDone) ReplayOver(); // ran out of events (a session saved without a win can't happen, but be safe)
    }

    // the camera behind the shot, the cue pulled back and pushed through (k = 0..1)
    void WindUp(Replay.Ev e, float pull, float k)
    {
        if (cueCtl.orbit) cueCtl.orbit.yaw = Mathf.Atan2(e.dir.x, e.dir.z) * Mathf.Rad2Deg;
        var stick = cueCtl.Stick;
        stick.gameObject.SetActive(true);
        float p = pull * (k < 0.8f ? k / 0.8f : 1 - (k - 0.8f) / 0.2f);
        CueController.Pose(stick, cue.transform.position, e.dir, new Vector2(e.tipX, e.tipY), e.elevation, p);
    }

    // the win at the end of a replay: nothing is saved, the bar says it's over
    void ReplayOver()
    {
        replayDone = true;
        ReplayBar();
    }

    void ExitReplay()
    {
        StopReplay();
        ShowMenu();
    }

    void StopReplay()
    {
        if (replay == null) return;
        replay = null;
        Time.timeScale = 1;
        if (cueCtl && cueCtl.Stick) cueCtl.Stick.gameObject.SetActive(false);
        ui.DropReplayBar();
    }
}
