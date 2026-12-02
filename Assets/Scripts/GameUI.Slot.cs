using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// The gacha machine in the menu room (MenuView.slotMachine): a glass dome full of cue balls with random skins, the gacha of
// the cue-ball skins. Home > "Gacha" flies the camera in front of it; "Gira ×1" (Enter / A) or "Gira ×10" (pad Y) pays
// Gacha.Price each, the machine's button goes in, the balls in the dome are shaken, a light of the best rarity fills the
// glass and the exit tunnel (kept inside: short-range lights + emission), then the won ball rolls out into the tray and stays
// there (the camera doesn't move). ×10: one ball at a time, each after a flash of its rarity (Avanti / Enter = the next,
// Salta = all), then a summary grid of the ten. Esc / B = home.
// The rolls are Gacha's (pure); everything is paid and booked at once, so leaving mid-animation loses nothing.
public partial class GameUI
{
    const float PushTime = 0.25f, PushDepth = 0.03f * 7, ShakeEnd = 1.7f, GlowFrom = 1.4f, GlowEnd = 3f, OutAt = 2.8f, // seconds; push in units
        BallOut = 0.7f, Flash = 0.5f, Leave = 0.35f, SlotBallScale = 2; // the won ball: radius 0.5 = 7 cm
    const float DomeR = 0.38f * 7, DomeBallR = 0.062f * 7; // the glass inside (GachaDome: radius 0.40 m) and the balls in it; 7 units = 1 m
    const int DomeBalls = 70; // a full gumball dome, ~2/3 up
    static readonly System.Random slotRng = new();
    static Material glass, chute;
    float slotT = -1; // seconds since the push, -1 = idle
    List<Gacha.Pull> pulls = new();
    int best; // index in pulls of the one shown big
    bool slotShown, waiting; // waiting: a ball of a ×10 is shown, Avanti for the next
    int cur; // the ball of pulls coming out / shown, -1 = none yet
    float curT, leaveT; // since cur started (its flash first), since the last one started leaving
    Transform leaving;
    GameObject spinBtns, stepBtns, odds; // Gira ×1 / ×10, Avanti / Salta, the odds (the ×10 summary goes there)
    Transform slotTray, slotHole, slotBall, domeBalls, push1, push10;
    Vector3 push1At, push10At;
    Light domeLight, holeLight;
    readonly List<Transform> wonBalls = new();
    readonly List<Transform> inside = new();
    readonly List<Vector3> insidePos = new(), insideV = new();
    Text slotName, slotInfo, slotWallet;

    /// <summary>The dome's glass: URP Lit transparent and double-sided, light blue, shiny, emission on (black) so the glow variant is kept in
    /// builds. MenuPrefabCreator saves one in the room; ShowSlot puts a runtime one back (its glow changes).</summary>
    public static Material GachaGlass()
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "GachaGlass", color = new Color(0.85f, 0.95f, 1f, 0.25f) };
        m.SetFloat("_Surface", 1); // transparent, alpha blend
        m.SetFloat("_Blend", 0);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.SetFloat("_Cull", 0); // the dome's faces point out only: seen from both sides
        m.SetFloat("_Smoothness", 0.9f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        return m;
    }

    /// <summary>Puts glass on the dome's glass parts (material GachaGlass, or the only one), no shadows.</summary>
    public static void GlassDome(Transform dome, Material glass)
    {
        foreach (var r in dome.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats.Length == 1 || (mats[i] && mats[i].name.StartsWith("GachaGlass"))) mats[i] = glass;
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    void ShowSlot()
    {
        Hide();
        screen = Page.Slot;
        int world = HomeWorld();
        ShowTable(world);
        if (table != null && view) LevelBalls(world);
        (slotT, slotShown, slotBall, waiting, leaving, cur) = (-1, false, null, false, null, -1);
        pulls.Clear();
        wonBalls.Clear();
        var m = view ? view.slotMachine : null;
        Transform Find(string n) => m ? LevelBuilder.FindDeep(m, n) : null;
        slotTray = Find("GachaTray");
        slotHole = Find("GachaHole");
        domeBalls = Find("GachaBalls");
        (push1, push10) = (Find("GachaButton1Push"), Find("GachaButton10Push"));
        if (push1) push1At = push1.localPosition;
        if (push10) push10At = push10.localPosition;
        domeLight = Find("GachaLight") ? Find("GachaLight").GetComponent<Light>() : null;
        holeLight = Find("GachaHoleLight") ? Find("GachaHoleLight").GetComponent<Light>() : null;
        if (Find("GachaDome") is { } dome) GlassDome(dome, glass ? glass : glass = GachaGlass());
        if (m) // the tunnel's walls glow too: a runtime copy of their material
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] && mats[i].name.StartsWith("GachaChute"))
                    {
                        if (!chute) { chute = new Material(mats[i]) { name = "GachaChute (glow)" }; chute.EnableKeyword("_EMISSION"); }
                        mats[i] = chute;
                    }
                r.sharedMaterials = mats;
            }
        Glow(0, Color.white);
        FillDome();

        var full = Rect(root, Vector2.zero, Vector2.zero);
        var body = view && view.skinState ? view.skinState.font : null;
        Label(Corner(full, new Vector2(0, 1)), "GACHA", 90, White, new Vector2(90, -110), new Vector2(1000, 110), TextAnchor.MiddleLeft, true, true, TitleFont);
        var side = Corner(full, new Vector2(0.5f, 0.5f)); // right of the machine, like the cue page
        var o = Rect(side, Vector2.zero, Vector2.zero);
        odds = o.gameObject;
        Label(o, "Probabilità", 34, White, new Vector2(330, 300), new Vector2(600, 50), TextAnchor.MiddleLeft, true, true, body);
        for (int r = 0; r < Gacha.Rarities.Length; r++)
        {
            float y = 250 - r * 46;
            Box(o, Gacha.RarityColors[r], new Vector2(342, y), new Vector2(22, 22), circle);
            Label(o, Gacha.Rarities[r], 32, Gacha.RarityColors[r], new Vector2(366, y), new Vector2(300, 46), TextAnchor.MiddleLeft, true, true, body);
            Label(o, Gacha.Odds[r] + "%", 32, White, new Vector2(600, y), new Vector2(120, 46), TextAnchor.MiddleLeft, true, true, body);
        }
        slotName = Label(side, "", 64, White, new Vector2(330, 0), new Vector2(900, 80), TextAnchor.MiddleLeft, true, true, TitleFont);
        slotInfo = Label(side, "", 32, new Color(1f, 0.85f, 0.4f), new Vector2(330, -60), new Vector2(900, 50), TextAnchor.MiddleLeft, true, true, body);
        var spin = Rect(side, Vector2.zero, Vector2.zero);
        spinBtns = spin.gameObject;
        Btn(spin, $"Gira ×1: {Gacha.Price} monete", new Color(1f, 0.78f, 0.3f), Ink, new Vector2(500, -150), new Vector2(340, 76), () => Spin(1), round);
        Btn(spin, $"Gira ×10: {10 * Gacha.Price} monete", new Color(0.55f, 0.45f, 1f), White, new Vector2(500, -236), new Vector2(340, 76), () => Spin(10), round);
        var step = Rect(side, Vector2.zero, Vector2.zero);
        stepBtns = step.gameObject;
        Btn(step, "Avanti", new Color(1f, 0.78f, 0.3f), Ink, new Vector2(500, -150), new Vector2(340, 76), Next, round);
        Btn(step, "Salta", new Color(0.55f, 0.45f, 1f), White, new Vector2(500, -236), new Vector2(340, 76), Summary, round);
        stepBtns.SetActive(false);
        Outlined(Btn(side, "Indietro", Glass, White, new Vector2(460, -330), new Vector2(260, 70), LeaveSlot, round).GetComponentInChildren<Text>());
        Label(side, $"Doppione: {Gacha.Refund(Gacha.Price)} monete indietro", 26, new Color(1, 1, 1, 0.75f), new Vector2(330, -400), new Vector2(900, 40), TextAnchor.MiddleLeft, false, true, body);
        slotWallet = Wallet();
    }

    // the dome's balls stay with the room (made once, random skins), resting in its lower half
    void FillDome()
    {
        inside.Clear();
        insidePos.Clear();
        insideV.Clear();
        if (!domeBalls || BallArt.Skins.Length == 0) return;
        float lim = DomeR - DomeBallR, step = 2.05f * DomeBallR;
        if (domeBalls.childCount == 0)
            for (int layer = 0; inside.Count < DomeBalls && layer < 12; layer++) // stacked layers from the bottom, every other one shifted
            {
                float y = -lim + layer * step * 0.82f, off = layer % 2 * step / 2;
                for (float x = -lim + off; x <= lim && inside.Count < DomeBalls; x += step)
                    for (float z = -lim + off; z <= lim && inside.Count < DomeBalls; z += step)
                    {
                        var p = new Vector3(x, y, z);
                        if (p.magnitude > lim) continue;
                        var b = LevelBuilder.SpawnBall(0, domeBalls.TransformPoint(p), domeBalls).transform;
                        b.localPosition = p;
                        b.localScale = Vector3.one * DomeBallR / Ball.Radius;
                        var mat = BallArt.CueMaterial(slotRng.Next(BallArt.Skins.Length));
                        foreach (var r in b.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
                        inside.Add(b);
                    }
            }
        else foreach (Transform b in domeBalls) inside.Add(b);
        foreach (var b in inside) { insidePos.Add(b.localPosition); insideV.Add(Vector3.zero); }
    }

    // the balls in the dome: a tornado (storm 0..1) spins them around the dome's axis, lifts them up along the glass and lets
    // them fall back down the middle; gravity, bouncing on the glass and on each other
    void Shake(float dt, float storm)
    {
        const int Sub = 4;
        float h = dt / Sub, lim = DomeR - DomeBallR, g = PoolPhysics.G, min = 2 * DomeBallR;
        for (int s = 0; s < Sub; s++)
        {
            for (int i = 0; i < inside.Count; i++)
            {
                var v = insideV[i];
                var p = insidePos[i];
                if (storm > 0)
                {
                    var flat = new Vector3(p.x, 0, p.z);
                    float r = flat.magnitude / lim; // 0 axis .. 1 glass
                    var outward = r > 1e-3f ? flat / (r * lim) : Vector3.right;
                    var around = Vector3.Cross(Vector3.up, outward); // counterclockwise seen from above
                    float spin = Vector3.Dot(v, around), want = 11 * lim * Mathf.Max(r, 0.35f); // ~1.75 turns a second
                    v += around * (want - spin) * 6 * storm * h; // drags them around
                    v += Vector3.up * g * storm * (2.2f * r - 0.2f) * h; // up along the glass, down the middle
                    v -= outward * g * storm * Mathf.Max(0, p.y / lim) * 1.6f * h; // over the top, back to the middle
                    v += Random.insideUnitSphere * g * 0.4f * storm * h; // a bit of chaos
                }
                v = (v + Vector3.down * g * h) * (1 - 0.8f * h);
                p += v * h;
                float d = p.magnitude;
                if (d > lim)
                {
                    var n = p / d;
                    p = n * lim;
                    float vn = Vector3.Dot(v, n);
                    if (vn > 0) v = (v - 1.6f * vn * n) * 0.97f; // the glass: bounces back with 60%
                }
                (insidePos[i], insideV[i]) = (p, v);
            }
            for (int i = 0; i < inside.Count; i++)
                for (int j = i + 1; j < inside.Count; j++)
                {
                    var dp = insidePos[j] - insidePos[i];
                    float d2 = dp.sqrMagnitude;
                    if (d2 >= min * min || d2 < 1e-8f) continue;
                    float d = Mathf.Sqrt(d2);
                    var n = dp / d;
                    var push = n * (min - d) / 2;
                    insidePos[i] -= push;
                    insidePos[j] += push;
                    float vn = Vector3.Dot(insideV[j] - insideV[i], n);
                    if (vn < 0) { insideV[i] += n * vn * 0.8f; insideV[j] -= n * vn * 0.8f; }
                }
        }
        for (int i = 0; i < inside.Count; i++)
        {
            if (!inside[i]) continue;
            var v = insideV[i];
            inside[i].localPosition = insidePos[i];
            if (v.sqrMagnitude > 1e-4f) inside[i].localRotation = Quaternion.AngleAxis(v.magnitude * dt / DomeBallR * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, v)) * inside[i].localRotation;
        }
    }

    // the light of the best rarity in the dome and the tunnel; k = 0 off
    void Glow(float k, Color c)
    {
        if (glass) glass.SetColor("_EmissionColor", c * (k * 1.2f));
        if (chute) chute.SetColor("_EmissionColor", c * (k * 2.5f));
        foreach (var (l, most) in new[] { (domeLight, 6f), (holeLight, 3f) })
        {
            if (!l) continue;
            l.enabled = k > 0.01f;
            l.color = c;
            l.intensity = most * k;
        }
    }

    // pays, rolls and books the prizes at once (leaving mid-animation loses nothing), then the animation shows them
    void Spin(int count)
    {
        if (slotT >= 0 && !slotShown) return; // still going
        int price = count * Gacha.Price;
        if (GameManager.Coins < price) { Toast($"Servono {price} monete per girare"); return; }
        var got = Gacha.Spin(slotRng, BallArt.Skins, count, s => BallArt.Skins[s].Open);
        if (got.Count == 0) { Toast("Nessuna skin nella slot machine"); return; }
        GameManager.Coins -= price;
        foreach (var p in got) if (p.fresh) PlayerPrefs.SetInt(BallArt.Skins[p.skin].Key, 1);
        PlayerPrefs.Save();
        GameManager.Coins += got.Count(p => !p.fresh) * Gacha.Refund(Gacha.Price);
        pulls = got;
        best = 0;
        for (int i = 1; i < pulls.Count; i++) // the rarest, a new one first among equals
            if (pulls[i].rarity > pulls[best].rarity || (pulls[i].rarity == pulls[best].rarity && pulls[i].fresh && !pulls[best].fresh)) best = i;
        (slotT, slotShown, slotBall, waiting, leaving, cur) = (0, false, null, false, null, -1);
        foreach (var b in wonBalls) if (b) Destroy(b.gameObject);
        wonBalls.Clear();
        slotName.text = slotInfo.text = "";
        ClearGrid();
        odds.SetActive(true);
        if (slotWallet) slotWallet.text = Lang.T($"Monete: {GameManager.Coins}   ·   Corone: {GameManager.CrownTotal}");
        Sfx.Play(Sfx.Kind.Button, 0.8f);
    }

    void LeaveSlot()
    {
        Glow(0, Color.white);
        for (int i = 0; i < 120 && inside.Count > 0; i++) Shake(1 / 60f, 0); // they settle, not frozen in the air
        ShowHome();
    }

    void SlotInput(bool enter, bool esc)
    {
        if (esc) { LeaveSlot(); return; }
        if (enter) { if (waiting) Next(); else Spin(1); }
        else if (OwnNav && !GamepadInput.Claimed && GamepadInput.Down(UnityEngine.InputSystem.LowLevel.GamepadButton.North)) { if (waiting) Summary(); else Spin(10); } // Y = ×10 / Salta
        if (slotT < 0 || slotShown) return;
        float t0 = slotT, step = Time.unscaledDeltaTime;
        slotT += step;
        float t = slotT, dt = Mathf.Min(step, 1 / 30f);
        var push = pulls.Count > 1 ? push10 : push1;
        if (push) // in and out
        {
            float k = Mathf.Sin(Mathf.Clamp01(t / PushTime) * Mathf.PI);
            push.localPosition = (pulls.Count > 1 ? push10At : push1At) - push.parent.InverseTransformDirection(push.forward) * PushDepth * k;
        }
        // the tornado: grows, blows, dies down; then they settle
        float storm = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.1f, 0.5f, t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(ShakeEnd - 0.5f, ShakeEnd, t)));
        if (t < ShakeEnd + 2) Shake(dt, storm);
        if (t0 < 0.1f && t >= 0.1f) Sfx.Play(Sfx.Kind.Ball, 1); // the balls rattle
        if (cur <= 0) // the big light of the best rarity, before the first ball
        {
            float glow = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(GlowFrom, GlowFrom + 0.5f, t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(GlowEnd - 0.4f, GlowEnd, t)));
            Glow(glow * (0.75f + 0.25f * Mathf.Sin(t * 14)), Gacha.RarityColors[pulls[best].rarity]);
        }

        var m = view ? view.slotMachine : null;
        if (!slotTray || !slotHole || !m) { if (t >= OutAt + BallOut) Summary(); return; } // no machine in the room (an old prefab): just the result
        if (leaving) // the one seen before: a hop toward the viewer, shrinking away
        {
            leaveT += step;
            float k = Mathf.Clamp01(leaveT / Leave);
            leaving.position += (m.forward * 4 + Vector3.up * 3 * (1 - 2 * k)) * step / Leave;
            leaving.localScale = Vector3.one * SlotBallScale * (1 - k);
            if (k >= 1) { Destroy(leaving.gameObject); leaving = null; }
        }
        if (t < OutAt || waiting || cur >= pulls.Count) return;
        if (cur < 0) { cur = 0; curT = 0; }
        if (wonBalls.Count <= cur)
        {
            var b = LevelBuilder.SpawnBall(0, slotHole.position, m).transform;
            spawned.Add(b.gameObject);
            b.localScale = Vector3.one * SlotBallScale;
            foreach (var r in b.GetComponentsInChildren<Renderer>()) r.sharedMaterial = BallArt.CueMaterial(pulls[cur].skin);
            wonBalls.Add(b);
            slotBall = b;
        }
        float flash = cur == 0 ? 0 : Flash; // the next ones: a flash of their own rarity in the machine first
        if (cur > 0) Glow(Mathf.Sin(Mathf.Clamp01(curT / Flash) * Mathf.PI) * 0.8f, Gacha.RarityColors[pulls[cur].rarity]);
        if (curT <= flash && curT + step > flash) Sfx.Play(Sfx.Kind.Pocket, 0.8f); // it drops out
        curT += step;
        float e = Mathf.Clamp01((curT - flash) / BallOut);
        e = 1 - (1 - e) * (1 - e); // rolls out of the hole into the tray
        var at = Vector3.Lerp(slotHole.position, slotTray.position, e);
        slotBall.rotation = Quaternion.AngleAxis(Vector3.Dot(at - slotHole.position, m.forward) / (Ball.Radius * SlotBallScale) * Mathf.Rad2Deg, m.right);
        slotBall.position = at;
        if (e < 1) return;
        ShowPull(cur);
        if (pulls.Count == 1) Done();
        else
        {
            waiting = true;
            spinBtns.SetActive(false);
            stepBtns.SetActive(true);
        }
    }

    // the ball just out: name, rarity, new or duplicate (×10: which one of the ten); the rarer the louder
    void ShowPull(int i)
    {
        var p = pulls[i];
        var skin = BallArt.Skins[p.skin];
        slotName.text = Lang.T(skin.name).ToUpperInvariant();
        slotName.color = Gacha.RarityColors[p.rarity];
        string what = $"{Gacha.Rarities[p.rarity]}   ·   {(p.fresh ? "Nuova!" : $"Doppione: +{Gacha.Refund(Gacha.Price)} monete")}";
        slotInfo.text = Lang.T(pulls.Count > 1 ? what + $"   ·   {i + 1}/{pulls.Count}" : what);
        if (p.rarity >= 2 || p.fresh) Sfx.Play(Sfx.Kind.Win, 1);
        else Sfx.Play(Sfx.Kind.Click, 1);
        if (p.rarity == 3) // legendary: crown sound and a burst of cubes in its colors
        {
            Sfx.Play(Sfx.Kind.Crown, 1);
            foreach (var c in new[] { skin.body, skin.band, skin.patternColor, Gacha.RarityColors[3] }) Juice.Dust(slotBall.position, c);
        }
    }

    // ×10: the one in the tray leaves, the next one comes (after the last: the summary)
    void Next()
    {
        if (!waiting) return;
        waiting = false;
        if (leaving) Destroy(leaving.gameObject);
        (leaving, leaveT, slotBall) = (wonBalls[cur], 0, null);
        cur++;
        curT = 0;
        slotName.text = slotInfo.text = "";
        stepBtns.SetActive(false);
        if (cur >= pulls.Count) Summary();
    }

    // all of them: the ten in a grid where the odds were, each turning, with its name in its rarity's color; new / duplicates / coins
    void Summary()
    {
        if (pulls.Count == 0 || slotShown) return;
        foreach (var b in wonBalls) if (b && b != leaving) Destroy(b.gameObject);
        wonBalls.Clear();
        slotBall = null;
        odds.SetActive(false);
        ClearGrid();
        var body = view && view.skinState ? view.skinState.font : null;
        grid = Rect(odds.transform.parent, Vector2.zero, Vector2.zero);
        for (int i = 0; i < pulls.Count; i++)
        {
            var p = pulls[i];
            var at = new Vector2(380 + i % 5 * 125, 230 - i / 5 * 150);
            AddModel(Rect(grid, at, Vector2.one * 92), BallArt.CueMaterial(p.skin)).spin = true;
            Label(grid, BallArt.Skins[p.skin].name, 20, Gacha.RarityColors[p.rarity], at + new Vector2(0, -60), new Vector2(124, 28), TextAnchor.MiddleCenter, true, true, body);
            if (p.fresh) Label(grid, "Nuova!", 18, new Color(1f, 0.85f, 0.4f), at + new Vector2(30, 46), new Vector2(90, 26), TextAnchor.MiddleCenter, true, true, body);
        }
        int fresh = pulls.Count(q => q.fresh), dup = pulls.Count - fresh;
        slotName.text = "";
        slotInfo.text = Lang.T($"{fresh} nuove, {dup} doppioni, +{dup * Gacha.Refund(Gacha.Price)} monete");
        Sfx.Play(pulls[best].rarity >= 2 || fresh > 0 ? Sfx.Kind.Win : Sfx.Kind.Click, 1);
        Done();
    }

    RectTransform grid;
    void ClearGrid() { if (grid) Destroy(grid.gameObject); grid = null; }

    void Done()
    {
        slotShown = true;
        waiting = false;
        Glow(0, Color.white);
        spinBtns.SetActive(true);
        stepBtns.SetActive(false);
        if (slotWallet) slotWallet.text = Lang.T($"Monete: {GameManager.Coins}   ·   Corone: {GameManager.CrownTotal}");
        PaintTray(); // a new one lights up in the skin tray
    }

    // the camera: the prefab's SlotCamera, always (the won ball stays in the tray, in the picture)
    bool SlotPose(Camera c, out Vector3 pos, out Quaternion rot, out float fov, out Object to)
    {
        pos = default;
        rot = default;
        fov = 0;
        to = null;
        if (!view || !view.slotView) return false;
        pos = view.slotView.transform.position;
        rot = view.slotView.transform.rotation;
        fov = MenuFov(view.slotView.fieldOfView, c.aspect);
        to = view.slotView;
        return true;
    }
}
