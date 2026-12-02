using UnityEngine;

// Secret levels (Worlds.Secret) on the level select, and the coins / crowns counter.
public partial class GameUI
{
    const float SecretScale = 1.25f; // the secret ball is bigger than the 15

    // one more ball after the 15 (SecretPos): the world's secret cue-ball skin, the prize; a near-black silhouette until every
    // level of the world has its crown (GameManager.SecretOpen)
    void SecretBall(int world)
    {
        int lv = Worlds.Secret(world);
        if (table == null || GameManager.Par(lv) == 0) return; // no secret level for this world
        int skin = System.Array.FindIndex(BallArt.Skins, s => s.req == BallArt.Req.Secret && s.n == world + 1);
        var pos = SecretPos();
        var ball = LevelBuilder.SpawnBall(skin >= 0 ? 0 : Worlds.SecretBall, pos, table.root).transform;
        spawned.Add(ball.gameObject);
        ball.localScale = Vector3.one * view.ballScale * SecretScale;
        ball.position = new Vector3(pos.x, Ball.Radius * view.ballScale * SecretScale, pos.z);
        var mat = skin >= 0 ? BallArt.CueMaterial(skin) : BallArt.Material(Worlds.SecretBall);
        bool open = Open(lv);
        if (!open) mat = Dim(-500 - world, mat, 0.08f);
        foreach (var r in ball.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
        if (!open) return;
        icons[lv] = ball;
        if (GameManager.Crown(lv)) CrownHull(ball);
    }

    // coins (spent on skins) and crowns (only a counter) at the top right: skins, cues, results
    UnityEngine.UI.Text Wallet() => Label(Corner(root, new Vector2(1, 1)), $"Monete: {GameManager.Coins}   ·   Corone: {GameManager.CrownTotal}", 34,
        new Color(1f, 0.85f, 0.4f), new Vector2(-300, -45), new Vector2(560, 50), TextAnchor.MiddleRight, true, true);
}
