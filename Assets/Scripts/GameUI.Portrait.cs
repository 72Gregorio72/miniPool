using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Phone held upright: every menu page over the table turns it vertical (camera yawed 90°, the rack's end at the top), zoomed so
// the landscape 16:9 frame turned on its side fills the screen; the skins page (already a vertical table) zooms onto it. The
// menu canvas becomes 1080 wide and its texts / buttons move to a layout made for it (the prefab keeps the landscape one).
public partial class GameUI
{
    // the table turns upright with the phone (the cue rack page is a close-up of the rack, the skins table is already upright)
    bool Rolled => Portrait && screen is not (Page.Skins or Page.Cues);
    // the menu canvas uses the upright layout
    bool Upright => Portrait && screen != Page.Cues;

    static readonly Quaternion Roll = Quaternion.Euler(0, 90, 0); // world +x (the rack's end) up on screen

    /// <summary>Vertical fov that fits the landscape 16:9 frame of <paramref name="fov"/>, turned on its side, in a screen of <paramref name="aspect"/>.</summary>
    public static float RolledFov(float fov, float aspect) =>
        Mathf.Max(Camera.VerticalToHorizontalFieldOfView(fov, 16 / 9f), Camera.HorizontalToVerticalFieldOfView(fov, aspect));

    /// <summary>Vertical fov of a camera <paramref name="height"/> above the felt, looking down, that shows halfW across and halfH up / down.</summary>
    public static float FitFov(float height, float halfW, float halfH, float aspect) =>
        Mathf.Max(2 * Mathf.Atan(halfH / height) * Mathf.Rad2Deg, Camera.HorizontalToVerticalFieldOfView(2 * Mathf.Atan(halfW / height) * Mathf.Rad2Deg, aspect));

    // upright skins page: the table (19 x 11 with its rails) fills 90% of the width or 70% of the height, room for title and buttons
    const float SkinHalfW = 5.5f / 0.9f, SkinHalfH = 9.5f / 0.7f;

    // the camera pose for a page that shows the table from `from`
    (Quaternion rot, float fov) MenuPose(Camera from, float aspect)
    {
        var rot = from.transform.rotation;
        if (Portrait && screen == Page.Skins) return (rot, FitFov(from.transform.position.y, SkinHalfW, SkinHalfH, aspect));
        return Rolled ? (Roll * rot, RolledFov(from.fieldOfView, aspect)) : (rot, MenuFov(from.fieldOfView, aspect));
    }

    /// <summary>Which way is up on screen for numbers on the felt (balls read from the camera).</summary>
    Vector3 FeltUp => Rolled ? Vector3.right : Vector3.forward;

    // where level ball b (1..15) sits: the prefab's slots, or upright 5 rows of 3 in an S from the top left
    Vector3 SlotPos(int b)
    {
        var slot = view.levelSlots[b - 1].position;
        if (!Portrait) return slot;
        int row = (b - 1) / 3, col = (b - 1) % 3;
        if (row % 2 == 1) col = 2 - col;
        return new Vector3(9 + (2 - row) * 2.6f - 0.6f, slot.y, 5 + (1 - col) * 2.4f); // screen right = world -z
    }

    // the secret level's ball (GameUI.Secret): after ball 15 on the way of the S; upright, centered under the last row
    Vector3 SecretPos()
    {
        var last = SlotPos(Worlds.LevelsPerWorld);
        if (Portrait) return new Vector3(last.x - 1.9f, last.y, 5);
        return last + (last - SlotPos(Worlds.LevelsPerWorld - 1)) * 0.65f;
    }

    readonly Dictionary<RectTransform, (Vector2 pos, Vector2 size, Vector3 scale)> landscapeLayout = new();
    readonly Dictionary<Text, int> landscapeFonts = new();
    float laidFor = -1; // aspect the upright layout was made for (0 = landscape layout)
    bool slotsUpright; // the level balls on screen sit on the upright slots
    Button cuesButton; // "Stecche", the copy WireMenu makes

    // every frame: the menu canvas's scaler and layout follow Upright
    void MenuLayout()
    {
        if (!view || !view.canvas || !view.canvas.TryGetComponent(out CanvasScaler s)) return;
        bool upright = Upright;
        float aspect = cam ? cam.aspect : 0.5f;
        s.referenceResolution = upright ? new Vector2(1080, 1920) : new Vector2(1920, 1080);
        s.matchWidthOrHeight = upright ? (aspect < 1080 / 1920f ? 0 : 1) : Portrait ? 0 : 1; // upright: the whole 1080 x 1920 frame on screen
        if (screen == Page.Levels && selected > 0 && slotsUpright != Portrait) ShowLevels(selected); // the phone turned: the balls go to the other slots
        float key = upright ? aspect : 0;
        if (Mathf.Abs(key - laidFor) < 0.001f) return;
        laidFor = key;
        foreach (var (t, size) in landscapeFonts) if (t) t.fontSize = size;
        foreach (var (rt, l) in landscapeLayout) if (rt) { rt.anchoredPosition = l.pos; rt.sizeDelta = l.size; rt.localScale = l.scale; }
        if (!upright) return;
        float h = aspect < 1080 / 1920f ? 540 / aspect : 960; // half the canvas height

        // home: the title at the top of the felt, the rack under it, the items big down the rest of the table (pivots on the left)
        Place(view.home ? view.home.Find("Title") : null, new Vector2(-380, 735), null, 0.8f);
        for (int i = 0; i < view.homeItems.Length; i++)
            if (view.homeItems[i])
            {
                Place(view.homeItems[i].transform, new Vector2(-330, 260 - i * 190), new Vector2(760, 150));
                ScaleFont(view.homeItems[i].GetComponentInChildren<Text>(), 2.2f); // UiPress owns the button's scale
            }

        // level select: name at the top, buttons at the bottom, the balls in between (SlotPos)
        Place(view.worldCaption ? view.worldCaption.transform : null, new Vector2(-400, 760), null);
        Place(view.worldTitle ? view.worldTitle.transform : null, new Vector2(-404, 680), new Vector2(800, 130));
        Place(view.hardButton ? view.hardButton.transform : null, new Vector2(-400, -720), null);
        Place(view.menuButton ? view.menuButton.transform : null, new Vector2(-70, -720), null);
        Place(view.prevWorld ? view.prevWorld.transform : null, new Vector2(190, -720), null);
        Place(view.nextWorld ? view.nextWorld.transform : null, new Vector2(320, -720), null);

        // skins: the title over the table, the skin's name and the buttons under it
        Place(view.skins ? view.skins.Find("Title") : null, new Vector2(-150, h * 0.86f), null, 0.8f);
        Place(view.skinName ? view.skinName.transform : null, new Vector2(-400, -h * 0.76f), null);
        Place(view.skinState ? view.skinState.transform : null, new Vector2(-396, -h * 0.76f - 58), null);
        Place(cuesButton ? cuesButton.transform : null, new Vector2(-490, -h * 0.9f), new Vector2(310, 70));
        Place(view.tableSkinButton ? view.tableSkinButton.transform : null, new Vector2(-155, -h * 0.9f), new Vector2(310, 70));
        Place(view.skinBackButton ? view.skinBackButton.transform : null, new Vector2(180, -h * 0.9f), new Vector2(310, 70));
    }

    void ScaleFont(Text t, float k)
    {
        if (!t) return;
        if (!landscapeFonts.ContainsKey(t)) landscapeFonts[t] = t.fontSize;
        t.fontSize = Mathf.RoundToInt(landscapeFonts[t] * k);
    }

    void Place(Transform t, Vector2 pos, Vector2? size, float scale = 1)
    {
        if (t is not RectTransform rt) return;
        if (!landscapeLayout.ContainsKey(rt)) landscapeLayout[rt] = (rt.anchoredPosition, rt.sizeDelta, rt.localScale);
        rt.anchoredPosition = pos;
        rt.localScale = Vector3.one * scale;
        if (size.HasValue) rt.sizeDelta = size.Value;
    }
}
