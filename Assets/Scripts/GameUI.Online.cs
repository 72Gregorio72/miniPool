using System;
using UnityEngine;

// online screens added for quick match and reconnection (the rest of the multiplayer UI is in GameUI.cs)
public partial class GameUI
{
    public Action onQuick; // Multiplayer > "Partita rapida": an open match of strangers, or a new public one

    // client whose connection dropped: the match stays underneath, dimmed, while it tries to get back in
    public void ShowReconnecting(Action leave)
    {
        Hide();
        var dimmer = Box(root, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var center = Corner(dimmer, new Vector2(0.5f, 0.5f));
        Label(center, "Connessione persa", 60, White, new Vector2(0, 80), new Vector2(1200, 80), bold: true, shadow: true);
        Label(center, "Riconnessione… (fino a 30 s)", 32, new Color(1, 1, 1, 0.8f), new Vector2(0, 0), new Vector2(1200, 50), shadow: true);
        Btn(center, "Esci", Glass, White, new Vector2(0, -120), new Vector2(260, 84), leave, round);
    }
}
