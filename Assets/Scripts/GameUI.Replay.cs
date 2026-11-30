using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// Replays (Replay.cs): "Salva replay" on the results card, the "Replay" list on the level select, the bar while one plays.
public partial class GameUI
{
    /// <summary>Plays a saved replay (GameManager.PlayReplay).</summary>
    public Action<Replay> onReplay;
    /// <summary>Saves the session just won (GameManager); set before ShowResults, null = nothing to save.</summary>
    public Func<bool> saveReplay;
    RectTransform replayBar;
    const int ReplayRows = 8; // shortcut: only the newest 8 in the list, add pages if players keep many

    void ReplayButton() =>
        Btn(Corner(root, new Vector2(1, 1)), "Replay", Glass, White, new Vector2(-170, -80), new Vector2(220, 70), ShowReplays, round);

    // under the results card: one click saves, then it says so
    void SaveReplayButton(Transform card, float h)
    {
        if (saveReplay == null) return;
        Button b = null;
        b = Btn(card, "Salva replay", Cream, Ink, new Vector2(0, -h / 2 - 50), new Vector2(320, 64), () =>
        {
            if (!b.interactable) return;
            bool ok = saveReplay();
            b.interactable = false;
            b.GetComponentInChildren<Text>().text = Lang.T(ok ? "Replay salvato" : "Replay non salvato");
        }, round);
    }

    // the saved replays, newest first: play or delete; back to the level select
    void ShowReplays()
    {
        int back = previewed;
        Hide();
        var dimmer = Box(root, new Color(0, 0, 0, 0.6f), Vector2.zero, Vector2.zero, null);
        var c = Corner(dimmer, new Vector2(0.5f, 0.5f));
        Label(c, "REPLAY", 72, White, new Vector2(0, 400), new Vector2(1000, 100), bold: true, shadow: true, f: TitleFont);
        var files = Replay.List();
        if (files.Count == 0) Label(c, "Nessun replay: a fine livello premi \"Salva replay\"", 34, Cream, new Vector2(0, 150), new Vector2(1400, 60), shadow: true);
        for (int i = 0; i < files.Count && i < ReplayRows; i++)
        {
            var path = files[i];
            var r = Replay.Read(File.ReadAllText(path));
            float y = 280 - i * 80;
            Box(c, new Color(0, 0, 0, 0.45f), new Vector2(0, y), new Vector2(1200, 70));
            string what = r == null ? "File non valido" : $"Mondo {Worlds.WorldOf(r.level) + 1}   ·   "
                + (Worlds.IsSecret(r.level) ? "Livello segreto" : $"Livello {Worlds.BallOf(r.level)}") + $"   ·   {r.Shots} tiri   ·   {r.date}";
            Label(c, what, 30, White, new Vector2(-570, y), new Vector2(900, 60), TextAnchor.MiddleLeft, shadow: true);
            if (r != null) Btn(c, "Guarda", Cream, Ink, new Vector2(400, y), new Vector2(170, 56), () => onReplay?.Invoke(r), round);
            Btn(c, "Elimina", Glass, White, new Vector2(530, y), new Vector2(120, 56), () => { File.Delete(path); ShowReplays(); }, round);
        }
        Btn(c, "Indietro", Glass, White, new Vector2(0, -400), new Vector2(260, 70), () => ShowLevels(back), round);
    }

    /// <summary>The bar while a replay plays (on the HUD, so it survives Hide): status, speed, skip shot, exit.</summary>
    public void ReplayBar(string status, string speed, Action toggleSpeed, Action skip, Action exit)
    {
        DropReplayBar();
        replayBar = Corner(hud, new Vector2(0.5f, 0));
        Box(replayBar, new Color(0, 0, 0, 0.55f), new Vector2(0, 60), new Vector2(980, 90));
        Label(replayBar, status, 32, White, new Vector2(-470, 60), new Vector2(360, 60), TextAnchor.MiddleLeft, true, true);
        Btn(replayBar, speed, Cream, Ink, new Vector2(-20, 60), new Vector2(120, 64), toggleSpeed, round);
        Btn(replayBar, "Salta tiro", Cream, Ink, new Vector2(170, 60), new Vector2(220, 64), skip, round);
        Btn(replayBar, "Esci", Glass, White, new Vector2(370, 60), new Vector2(160, 64), exit, round);
    }

    public void DropReplayBar()
    {
        if (replayBar) Destroy(replayBar.gameObject);
        replayBar = null;
    }
}
