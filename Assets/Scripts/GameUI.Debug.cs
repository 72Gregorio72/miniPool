using UnityEngine;

// Debug buttons on the home, top left: only in the editor and in Development builds (Debug.isDebugBuild), never in a release.
public partial class GameUI
{
    void DebugButtons()
    {
        if (!Debug.isDebugBuild) return;
        var corner = Corner(Rect(root, Vector2.zero, Vector2.zero), new Vector2(0, 1));
        Btn(corner, "DEBUG +100.000 monete", new Color(0.8f, 0.15f, 0.15f), Color.white, new Vector2(200, -60), new Vector2(360, 64), () =>
        {
            GameManager.Coins += 100000; // real coins: CloudSync sends them to the cloud like any other
            Toast($"Monete: {GameManager.Coins}");
        }, round);
        Btn(corner, GameManager.DebugCrowns ? "DEBUG corone: tutte (ON)" : "DEBUG corone: tutte (OFF)", new Color(0.8f, 0.15f, 0.15f), Color.white,
            new Vector2(200, -134), new Vector2(360, 64), () =>
        {
            GameManager.DebugCrowns = !GameManager.DebugCrowns;
            ShowHome(); // the level balls get (or lose) their crowns, the button its label
        }, round);
    }
}
