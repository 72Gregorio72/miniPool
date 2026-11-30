using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Phone controls during a match, shown only when the last input was a touch (or Impostazioni > Pulsanti touch = sempre):
// slab buttons with drawn icons (Pads: pause top right, undo / top view top left, view and fine aim bottom left, cue up / down
// beside the HUD cue ball), each one movable by the player (Impostazioni > Disponi pulsanti, per orientation);
// the power bar pulled down = the shot (lift the finger to shoot); a finger on the HUD cue ball = english.
// One finger on the table orbits, two zoom (OrbitCamera).
public partial class GameUI
{
    // read by CueController / OrbitCamera (statics: they have no reference to the UI)
    /// <summary>Power bar held: the power it is pulled to (null = not held).</summary>
    public static float? TouchPower;
    /// <summary>The power bar was let go this frame: shoot (CueController clears it).</summary>
    public static bool TouchFire;
    /// <summary>A finger on the HUD cue ball: the tip spot (null = not touched).</summary>
    public static Vector2? TouchTip;
    /// <summary>+1 / -1 while the raise / lower cue button is held.</summary>
    public static int TouchElev;
    /// <summary>+1 / -1 while the fine aim right / left button is held.</summary>
    public static int TouchTurn;
    /// <summary>+1 / -1 while the view right / left button is held: the camera turns, the aim stays (like Ctrl + left drag).</summary>
    public static int TouchLook;
    /// <summary>The touch buttons are up: the last input was a finger (or the setting forces them).</summary>
    public static bool TouchMode;
    /// <summary>The pause button was tapped: the game reads it like Esc and clears it.</summary>
    public static bool EscTap;
    /// <summary>The finger that went down on the cue ball and pulls the shot (CueController), -1 = none: the camera ignores it.</summary>
    public static int BallFinger = -1;

    /// <summary>Impostazioni > Pulsanti touch: 0 = auto (the last input decides), 1 = always, 2 = never.</summary>
    public static int TouchSetting
    {
        get => PlayerPrefs.GetInt("MiniPool.touch", 0);
        set { PlayerPrefs.SetInt("MiniPool.touch", value); PlayerPrefs.Save(); }
    }

    static bool touchSeen;
    RectTransform touchHud, touchAim;
    Action onUndo, onBack;
    Rect laidOut; // the safe area (in pixels) the UI was fitted to: it changes when the phone turns

    void AwakeTouch()
    {
        TouchPower = null; TouchTip = null; TouchFire = EscTap = false; TouchElev = TouchTurn = TouchLook = 0; BallFinger = -1; // statics survive Play without a domain reload
        touchSeen = Application.isMobilePlatform;
        laidOut = default;
        if (!Application.isMobilePlatform) return;
        Screen.autorotateToPortrait = true; // portrait too: Relayout fits the UI and the cameras to it
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.AutoRotation;
    }

    /// <summary>The screen is taller than wide (phone held upright).</summary>
    public static bool Portrait => Screen.height > Screen.width;

    /// <summary>Menu cameras: in portrait, the vertical fov that keeps the width a 16:9 screen shows at <paramref name="fov"/>
    /// (the menu canvas follows the width there, so the 3D stays under it).</summary>
    public static float MenuFov(float fov, float aspect) =>
        aspect >= 1 ? fov : Camera.HorizontalToVerticalFieldOfView(Camera.VerticalToHorizontalFieldOfView(fov, 16 / 9f), aspect);

    /// <summary>Game camera: in portrait <paramref name="fov"/> becomes the horizontal one (the table is seen as wide as it was tall).</summary>
    public static float GameFov(float fov, float aspect) => aspect >= 1 ? fov : Camera.HorizontalToVerticalFieldOfView(fov, aspect);

    // landscape: 1920x1080 halfway between width and height; portrait: 1300 units across, so the 1240-wide panels still fit
    static void FitScaler(CanvasScaler s)
    {
        bool p = Portrait;
        s.referenceResolution = p ? new Vector2(1300, 2311) : new Vector2(1920, 1080);
        s.matchWidthOrHeight = p ? 0 : 0.5f;
    }

    // the phone turned (or the window changed): HUD in the safe area, canvases scaled for the new shape; the cue HUD
    // rebuilds itself (SetCue), the touch buttons are rebuilt here
    void Relayout()
    {
        var safe = laidOut = Screen.safeArea;
        // Unity Remote: the phone's safe area, in its own size and orientation, not the Game view's: whole screen then
        if (safe.xMin < 0 || safe.yMin < 0 || safe.xMax > Screen.width + 1 || safe.yMax > Screen.height + 1) safe = new UnityEngine.Rect(0, 0, Screen.width, Screen.height);
        hud.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height); // out of the notch / rounded corners
        hud.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        FitScaler(root.GetComponent<CanvasScaler>());
        if (touchHud) { Destroy(touchHud.gameObject); touchHud = null; TouchTurn = TouchLook = TouchElev = 0; }
        padLayout = null; // the other orientation has its own layout
        // shortcut: a menu page or panel already open keeps its layout until it is opened again, fine for a rare rotation
    }

    // every frame: does a finger or the mouse drive the game now?
    void UpdateTouchMode()
    {
        var ts = Touchscreen.current;
        bool finger = ts != null && ts.primaryTouch.press.wasPressedThisFrame;
        var m = Mouse.current;
        if (finger) touchSeen = true;
        else if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) touchSeen = false;
        int s = TouchSetting;
        TouchMode = (s == 1 && ts != null) || (s == 0 && touchSeen); // "Sempre" needs a touchscreen (a phone, Unity Remote): a PC without one stays on the mouse
        if (Screen.safeArea != laidOut) Relayout();
    }

    /// <summary>Every frame from the game: the touch buttons are up while a match is on screen (and the player uses touch).
    /// undo: the undo and back buttons (single player); their actions go to <paramref name="undoAction"/> / <paramref name="backAction"/>.</summary>
    public void SetTouchHud(bool on, bool undo, Action undoAction = null, Action backAction = null)
    {
        on &= TouchMode;
        if (!on && !touchHud) return;
        if (!touchHud) BuildTouchHud();
        onUndo = undoAction;
        onBack = backAction;
        if (touchHud.gameObject.activeSelf != on) touchHud.gameObject.SetActive(on);
        foreach (var u in undoBtns) if (u && u.activeSelf != undo) u.SetActive(undo);
        // fine aim only while aiming (the cue HUD is up)
        bool aim = on && cuePanel && cuePanel.gameObject.activeSelf;
        if (touchAim.gameObject.activeSelf != aim) touchAim.gameObject.SetActive(aim);
        if (!on) TouchTurn = TouchLook = TouchElev = 0;
    }

    /// <summary>The touch controls, in the order of <see cref="Pads"/>.</summary>
    public enum Pad { Pause, Undo, Top, LookLeft, LookRight, AimLeft, AimRight, CueUp, CueDown, Spin, Cue, Back, LookBack }

    // label (null = icon only), icon (Icon; null = drawn by SetCue: the HUD cue ball, the cue), size, default spot = a corner
    // of the safe area (0..1) + offset from it in canvas units. Thumbs: the left one turns the view at the bottom left,
    // the right one shoots, spins and raises the cue at the bottom right; pause, undo and top view (seldom) in the top corners.
    // The cue has no default spot of its own: it stands on the cue ball up to the first button over it (CueAuto).
    static readonly (string label, string icon, Vector2 size, Vector2 corner, Vector2 offset)[] Pads =
    {
        ("Pausa", "pause", new(96, 84), new(1, 1), new(-64, -56)),
        ("Annulla tiro", "undo", new(124, 96), new(0, 1), new(78, -62)),
        ("Dall'alto", "top", new(124, 96), new(0, 1), new(216, -62)),
        ("Visuale", "lookL", new(108, 96), new(0, 0), new(70, 76)),
        ("Visuale", "lookR", new(108, 96), new(0, 0), new(192, 76)),
        ("Mira", "aimL", new(108, 108), new(0, 0), new(70, 76)),
        ("Mira", "aimR", new(108, 108), new(0, 0), new(192, 76)),
        (null, "plus", new(80, 74), new(1, 0), new(-232, 160)),
        (null, "minus", new(80, 74), new(1, 0), new(-232, 78)),
        ("Effetto", null, new(130, 130), new(1, 0), new(-110, 120)),
        ("Stecca", null, new(56, 0), new(1, 0), Vector2.zero),
        ("Indietro", "back", new(124, 96), new(0, 1), new(354, -62)),
        ("Visuale", "view", new(108, 96), new(0, 0), new(131, 186)),
    };
    // names on the Disponi pulsanti page
    static readonly string[] PadNames = { "Pausa", "Annulla tiro", "Vista dall'alto", "Visuale a sinistra", "Visuale a destra", "Mira a sinistra", "Mira a destra", "Alza stecca", "Abbassa stecca", "Effetto", "Stecca", "Checkpoint precedente", "Rimetti visuale" };
    static readonly Color PadFace = new(0.09f, 0.1f, 0.13f, 0.8f);
    const float PadMin = 0.6f, PadMax = 1.8f;

    /// <summary>One touch control on screen: which, where (0..1 in the safe area; NaN = its default spot) and how big.
    /// A layout can hold the same control more than once (not the cue ball and the cue: there is one of each).</summary>
    public class PadItem
    {
        public Pad pad;
        public Vector2 at = new(float.NaN, float.NaN);
        public float scale = 1;
        public bool Placed => !float.IsNaN(at.x);
    }

    /// <summary>The default layout: every control once at its default spot, but the fine aim buttons (the finger on the
    /// table aims; they can still be added from Disponi pulsanti).</summary>
    public static List<PadItem> DefaultPads()
    {
        var l = new List<PadItem>();
        for (int i = 0; i < Pads.Length; i++)
            if ((Pad)i is not (Pad.AimLeft or Pad.AimRight)) l.Add(new PadItem { pad = (Pad)i });
        return l;
    }

    /// <summary>Layout from its PlayerPrefs text ("Pad:x:y:scale;..."); empty = default. Bad entries are skipped, and a layout
    /// without a pause button gets one (on a phone it's the only way to the menu).</summary>
    public static List<PadItem> ParsePads(string s)
    {
        if (string.IsNullOrEmpty(s)) return DefaultPads();
        var l = new List<PadItem>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        const System.Globalization.NumberStyles F = System.Globalization.NumberStyles.Float;
        foreach (var part in s.Split(';'))
        {
            var f = part.Split(':');
            if (f.Length == 4 && Enum.TryParse(f[0], out Pad p) && Enum.IsDefined(typeof(Pad), p) && float.TryParse(f[1], F, inv, out var x)
                && float.TryParse(f[2], F, inv, out var y) && float.TryParse(f[3], F, inv, out var k)
                && !(p is Pad.Spin or Pad.Cue && l.Exists(i => i.pad == p)))
                l.Add(new PadItem { pad = p, at = new Vector2(x, y), scale = Mathf.Clamp(k, PadMin, PadMax) });
        }
        if (!l.Exists(i => i.pad == Pad.Pause)) l.Add(new PadItem { pad = Pad.Pause });
        return l;
    }

    /// <summary>The text ParsePads reads back.</summary>
    public static string FormatPads(List<PadItem> l)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return string.Join(";", l.ConvertAll(i => $"{i.pad}:{i.at.x.ToString("R", inv)}:{i.at.y.ToString("R", inv)}:{i.scale.ToString("R", inv)}"));
    }

    static string PadsKey => "MiniPool.pads." + (Portrait ? "p" : "l"); // one layout per orientation
    List<PadItem> padLayout; // the saved one (null = read again: orientation changed, page closed)
    List<PadItem> Layout => padLayout ??= ParsePads(PlayerPrefs.GetString(PadsKey, ""));
    static int padVersion; // bumped when the player changes the layout: the cue HUD is built again

    // the cue's own height when nobody moved it: from the cue ball up to the top, or under the first button in its way
    float CueAuto(List<PadItem> l)
    {
        var spin = l.Find(i => i.pad == Pad.Spin) ?? new PadItem { pad = Pad.Spin };
        var ball = PadPos(l, spin);
        float bottom = ball.y + PadSize(l, spin).y / 2 + 30;
        float top = hud.rect.height - 24;
        foreach (var it in l)
        {
            if (it.pad is Pad.Spin or Pad.Cue) continue;
            var c = PadPos(l, it);
            var h = PadSize(l, it) / 2;
            if (Mathf.Abs(c.x - ball.x) < h.x + 28 + 12 && c.y - h.y > bottom) top = Mathf.Min(top, c.y - h.y - 20);
        }
        return Mathf.Clamp(top - bottom, 150, 900); // portrait: not the whole height, it would be a toothpick
    }

    /// <summary>Size of a control in canvas units, its scale included.</summary>
    Vector2 PadSize(List<PadItem> l, PadItem it) => (it.pad == Pad.Cue ? new Vector2(56, CueAuto(l)) : Pads[(int)it.pad].size) * it.scale;

    // center of a control in the safe area, canvas units from its bottom left: where the player put it, or its default spot
    // (the cue: standing on the cue ball), always kept whole on screen
    Vector2 PadPos(List<PadItem> l, PadItem it)
    {
        var area = hud.rect.size;
        Vector2 at;
        if (it.Placed) at = Vector2.Scale(it.at, area);
        else if (it.pad == Pad.Cue)
        {
            var spin = l.Find(i => i.pad == Pad.Spin) ?? new PadItem { pad = Pad.Spin };
            var ball = PadPos(l, spin);
            at = new Vector2(ball.x, ball.y + PadSize(l, spin).y / 2 + 30 + PadSize(l, it).y / 2);
        }
        else at = Vector2.Scale(Pads[(int)it.pad].corner, area) + Pads[(int)it.pad].offset;
        return ClampPad(PadSize(l, it), at);
    }

    Vector2 ClampPad(Vector2 size, Vector2 at)
    {
        var h = size / 2 + Vector2.one * 8;
        var area = hud.rect.size;
        return new Vector2(Mathf.Clamp(at.x, h.x, Mathf.Max(h.x, area.x - h.x)), Mathf.Clamp(at.y, h.y, Mathf.Max(h.y, area.y - h.y)));
    }

    readonly List<GameObject> undoBtns = new();

    void BuildTouchHud()
    {
        touchHud = Rect(hud, Vector2.zero, Vector2.zero);
        var at = Corner(touchHud, Vector2.zero);
        touchAim = Rect(touchHud, Vector2.zero, Vector2.zero); // only while aiming
        var aim = Corner(touchAim, Vector2.zero);
        undoBtns.Clear();
        var l = Layout;
        foreach (var it in l)
            switch (it.pad)
            {
                case Pad.Pause: PadBtn(at, l, it, () => EscTap = true); break;
                case Pad.Undo: undoBtns.Add(PadBtn(at, l, it, () => onUndo?.Invoke()).gameObject); break;
                case Pad.Back: undoBtns.Add(PadBtn(at, l, it, () => onBack?.Invoke()).gameObject); break;
                case Pad.LookBack: PadBtn(at, l, it, () => { if (Camera.main.TryGetComponent(out OrbitCamera o)) o.LookBack(); }); break;
                case Pad.Top: PadBtn(at, l, it, () => { if (Camera.main.TryGetComponent(out OrbitCamera o)) o.Top = !o.Top; }); break;
                case Pad.LookLeft: PadBtn(at, l, it, held: v => TouchLook = -v); break;
                case Pad.LookRight: PadBtn(at, l, it, held: v => TouchLook = v); break;
                case Pad.AimLeft: PadBtn(aim, l, it, held: v => TouchTurn = -v); break;
                case Pad.AimRight: PadBtn(aim, l, it, held: v => TouchTurn = v); break;
                case Pad.CueUp: PadBtn(aim, l, it, held: v => TouchElev = v); break;
                case Pad.CueDown: PadBtn(aim, l, it, held: v => TouchElev = -v); break;
            }
    }

    // a dark slab with a thick edge (Btn + UiPress: it sinks when pressed), a lit bevel on top, a white drawn icon and a
    // small label under it, all at the control's scale; held: called with 1 / 0 while the finger is on it.
    // The HUD cue ball and the cue are drawn by SetCue: here only for Disponi pulsanti (a ring, a power bar).
    RectTransform PadBtn(Transform parent, List<PadItem> l, PadItem it, Action tap = null, Action<int> held = null)
    {
        var d = Pads[(int)it.pad];
        float k = it.scale;
        var size = PadSize(l, it);
        RectTransform rt;
        if (it.pad == Pad.Cue)
        {
            rt = Box(parent, Color.black, PadPos(l, it), size + Vector2.one * 6, null);
            Box(rt, White, Vector2.zero, size, PowerSprite());
            rt.GetComponent<Image>().raycastTarget = true;
        }
        else
        {
            bool ball = it.pad == Pad.Spin;
            var b = Btn(parent, "", ball ? Cream : PadFace, White, PadPos(l, it), size, tap ?? (() => { }), ball ? circle : round);
            rt = (RectTransform)b.transform;
            bool label = d.label != null;
            if (ball) Box(rt, Ink, Vector2.zero, Vector2.one * 24 * k, circle);
            else
            {
                Box(rt, new Color(1, 1, 1, 0.14f), new Vector2(0, size.y / 2 - 6 * k), new Vector2(size.x - 26 * k, 3), null); // lit bevel
                Box(rt, White, new Vector2(0, label ? 10 * k : 0), Vector2.one * (label ? 42 : 38) * k, Icon(d.icon)).GetComponent<Image>().type = Image.Type.Simple;
            }
            if (label) Label(rt, d.label, Mathf.RoundToInt(17 * k), ball ? Ink : new Color(1, 1, 1, 0.78f), new Vector2(0, ball ? -26 * k : -size.y / 2 + 17 * k), new Vector2(size.x + 30, 26 * k), bold: true);
        }
        if (held != null)
        {
            On(rt.gameObject, EventTriggerType.PointerDown, _ => held(1));
            On(rt.gameObject, EventTriggerType.PointerUp, _ => held(0));
            On(rt.gameObject, EventTriggerType.PointerExit, _ => held(0));
        }
        return rt;
    }

    // ---------- Impostazioni > Disponi pulsanti ----------

    List<PadItem> padEdit; // the layout being edited (saved by Fatto)
    readonly List<RectTransform> padRts = new(); // its buttons, same order
    RectTransform padAt, trash, padPicker, padBar;

    // a dark slab like the touch controls: icon on the left, label in the rest
    void SlabBtn(Transform parent, string s, string icon, Vector2 pos, Action click)
    {
        var size = new Vector2(230, 78);
        var b = Btn(parent, s, PadFace, White, pos, size, click, round);
        var rt = (RectTransform)b.transform;
        Box(rt, new Color(1, 1, 1, 0.14f), new Vector2(0, size.y / 2 - 6), new Vector2(size.x - 26, 3), null); // lit bevel
        Box(rt, White, new Vector2(-size.x / 2 + 40, 0), Vector2.one * 36, Icon(icon)).GetComponent<Image>().type = Image.Type.Simple;
        var t = b.GetComponentInChildren<Text>();
        t.fontSize = 28;
        t.rectTransform.sizeDelta = new Vector2(size.x - 70, size.y);
        t.rectTransform.anchoredPosition = new Vector2(28, 0);
    }
    int padSel = -1, padDrag = -1; // the control last touched (pinch / wheel resize it), the one being dragged
    float pinchFrom; // finger distance when the pinch started (0 = no pinch)
    float pinchScale;

    // every touch control over the dimmed game: drag to move it, two fingers (or the mouse wheel) make the last touched
    // one bigger / smaller, dragged onto the bin at the bottom it goes; "Aggiungi" puts any control on screen, again and again
    void ShowPads()
    {
        Hide();
        screen = Page.Pads;
        padEdit ??= ParsePads(PlayerPrefs.GetString(PadsKey, ""));
        Box(root, new Color(0, 0, 0, 0.4f), Vector2.zero, Vector2.zero, null);
        var area = Rect(root, Vector2.zero, Vector2.zero); // the HUD's safe area: positions are relative to it
        area.anchorMin = hud.anchorMin;
        area.anchorMax = hud.anchorMax;
        var mid = Corner(area, new Vector2(0.5f, 0.5f));
        Outlined(Label(mid, "Disponi i pulsanti", 40, Cream, new Vector2(0, 150), new Vector2(1100, 56), bold: true, f: TitleFont));
        Outlined(Label(mid, "Trascina per spostare  ·  due dita per ingrandire  ·  sul cestino per togliere", 22, White, new Vector2(0, 104), new Vector2(1200, 30)));
        Outlined(Label(mid, Portrait ? "Schermo verticale" : "Schermo orizzontale", 20, new Color(1, 1, 1, 0.7f), new Vector2(0, 72), new Vector2(800, 28)));
        // bottom center: the page's buttons; while a control is dragged the bin takes their place
        // (flat slabs, no 3D balls: those are drawn over every canvas, the picker card too)
        var bottom = Corner(area, new Vector2(0.5f, 0));
        padBar = Rect(bottom, new Vector2(0, 62), new Vector2(10, 10));
        SlabBtn(padBar, "Aggiungi", "plus", new Vector2(-250, 0), ShowPadPicker);
        SlabBtn(padBar, "Predefiniti", "undo", new Vector2(0, 0), () => { padEdit = DefaultPads(); ShowPads(); });
        SlabBtn(padBar, "Fatto", "check", new Vector2(250, 0), ClosePads);
        trash = Btn(bottom, "", new Color(0.55f, 0.12f, 0.1f, 0.9f), White, new Vector2(0, 70), new Vector2(120, 104), () => { }, round).GetComponent<RectTransform>();
        Box(trash, White, new Vector2(0, 10), Vector2.one * 50, Icon("bin")).GetComponent<Image>().type = Image.Type.Simple;
        Label(trash, "Togli", 18, White, new Vector2(0, -34), new Vector2(140, 24), bold: true);
        trash.gameObject.SetActive(false);
        padAt = Corner(area, Vector2.zero);
        padRts.Clear();
        for (int i = 0; i < padEdit.Count; i++) padRts.Add(null);
        for (int i = 0; i < padEdit.Count; i++) MakeEditPad(i);
        MarkPad();
    }

    // the pinch, or the mouse wheel on PC, resizes the control last touched (GameUI.Update while on this page)
    void PadsUpdate()
    {
        if (padSel < 0 || padSel >= padEdit.Count) return;
        float k = 0;
        var ts = Touchscreen.current;
        int n = 0;
        Vector2 a = default, b = default;
        if (ts != null)
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (n == 0) a = t.position.ReadValue(); else if (n == 1) b = t.position.ReadValue();
                n++;
            }
        if (n >= 2)
        {
            float dist = (a - b).magnitude;
            if (pinchFrom <= 0) { pinchFrom = dist; pinchScale = padEdit[padSel].scale; }
            else k = pinchScale * dist / pinchFrom;
        }
        else pinchFrom = 0;
        float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0;
        if (wheel != 0) k = padEdit[padSel].scale * (wheel > 0 ? 1.08f : 1 / 1.08f);
        if (k <= 0) return;
        k = Mathf.Clamp(k, PadMin, PadMax);
        if (Mathf.Abs(k - padEdit[padSel].scale) < 0.01f) return;
        padEdit[padSel].scale = k;
        RebuildPad(padSel);
    }

    void RebuildPad(int i)
    {
        MakeEditPad(i);
        int cue = padEdit.FindIndex(x => x.pad == Pad.Cue);
        if (cue >= 0 && cue != i && !padEdit[cue].Placed) MakeEditPad(cue); // its height and spot follow the others
        MarkPad();
    }

    void MakeEditPad(int i)
    {
        if (padRts[i]) Destroy(padRts[i].gameObject);
        var it = padEdit[i];
        var b = padRts[i] = PadBtn(padAt, padEdit, it);
        var grab = Vector2.zero;
        On(b.gameObject, EventTriggerType.PointerDown, _ => { padSel = padEdit.IndexOf(it); MarkPad(); });
        On(b.gameObject, EventTriggerType.BeginDrag, d =>
        {
            grab = b.anchoredPosition - Local(padAt, d);
            padDrag = padEdit.IndexOf(it);
            trash.gameObject.SetActive(true);
            padBar.gameObject.SetActive(false);
            b.SetAsLastSibling(); // over the others while it moves
        });
        On(b.gameObject, EventTriggerType.Drag, d =>
        {
            if (pinchFrom > 0) return; // two fingers: resizing, not moving
            b.anchoredPosition = ClampPad(PadSize(padEdit, it), Local(padAt, d) + grab);
            trash.GetComponent<Image>().color = OverTrash(d) ? new Color(0.85f, 0.2f, 0.15f, 1) : new Color(0.55f, 0.12f, 0.1f, 0.9f);
        });
        On(b.gameObject, EventTriggerType.EndDrag, d =>
        {
            bool binned = OverTrash(d); // before hiding the bin: OverTrash needs it up
            trash.gameObject.SetActive(false);
            padBar.gameObject.SetActive(true);
            padDrag = -1;
            int at = padEdit.IndexOf(it);
            if (binned)
            {
                if (it.pad == Pad.Pause && padEdit.FindAll(x => x.pad == Pad.Pause).Count == 1) { Toast("Serve almeno una pausa"); MakeEditPad(at); MarkPad(); return; }
                Sfx.Play(Sfx.Kind.Click, 1);
                Destroy(b.gameObject);
                padEdit.RemoveAt(at);
                padRts.RemoveAt(at);
                padSel = -1;
                int cue = padEdit.FindIndex(x => x.pad == Pad.Cue);
                if (cue >= 0 && !padEdit[cue].Placed) MakeEditPad(cue);
                MarkPad();
                return;
            }
            it.at = new Vector2(b.anchoredPosition.x / hud.rect.width, b.anchoredPosition.y / hud.rect.height);
            RebuildPad(at);
        });
    }

    bool OverTrash(PointerEventData d) => trash && trash.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(trash, d.position, cam);

    // the control last touched gets an outline in the accent color
    void MarkPad()
    {
        for (int i = 0; i < padRts.Count; i++)
        {
            if (!padRts[i]) continue;
            var o = padRts[i].GetComponent<UnityEngine.UI.Outline>() ?? padRts[i].gameObject.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = Worlds.ThemeOf(0).accent;
            o.effectDistance = Vector2.one * 5;
            o.enabled = i == padSel;
        }
    }

    // a card with every control (the cue ball and the cue only if they are not on screen yet): touch one to put it
    // in the middle of the screen
    void ShowPadPicker()
    {
        if (padPicker) { Destroy(padPicker.gameObject); padPicker = null; return; }
        var free = new List<Pad>();
        foreach (Pad p in Enum.GetValues(typeof(Pad)))
            if (!(p is Pad.Spin or Pad.Cue && padEdit.Exists(i => i.pad == p))) free.Add(p);
        const int PerRow = 5;
        int rows = (free.Count + PerRow - 1) / PerRow;
        var size = new Vector2(PerRow * 150 + 40, rows * 150 + 90);
        padPicker = Btn(Corner(root, new Vector2(0.5f, 0.5f)), "", new Color(0.06f, 0.07f, 0.09f, 0.95f), White, new Vector2(0, 0), size, () => { }, round).GetComponent<RectTransform>();
        Label(padPicker, "Tocca un pulsante per aggiungerlo", 24, Cream, new Vector2(0, size.y / 2 - 36), new Vector2(size.x, 34), bold: true);
        for (int i = 0; i < free.Count; i++)
        {
            var p = free[i];
            var sample = new PadItem { pad = p, at = new Vector2(0.5f, 0.5f), scale = p == Pad.Cue ? 0.5f : 1 };
            var slot = Rect(padPicker, new Vector2((i % PerRow - (PerRow - 1) / 2f) * 150, size.y / 2 - 140 - i / PerRow * 150), new Vector2(140, 140));
            var b = Btn(slot, "", new Color(1, 1, 1, 0.06f), White, Vector2.zero, new Vector2(140, 140), () =>
            {
                padEdit.Add(new PadItem { pad = p, at = new Vector2(0.5f, 0.5f) });
                padRts.Add(null);
                padSel = padEdit.Count - 1;
                MakeEditPad(padSel);
                MarkPad();
                Destroy(padPicker.gameObject);
                padPicker = null;
            }, round);
            // a small copy of the control, not clickable (the cell is the button)
            var look = PadBtn(slot, new List<PadItem> { sample }, sample);
            look.anchorMin = look.anchorMax = new Vector2(0.5f, 0.5f);
            look.anchoredPosition = new Vector2(0, 12);
            look.localScale = Vector3.one * Mathf.Min(1, 100 / Mathf.Max(look.sizeDelta.x, look.sizeDelta.y));
            Destroy(look.GetComponent<UiPress>());
            foreach (var txt in look.GetComponentsInChildren<Text>()) Destroy(txt.gameObject); // the name is under it
            foreach (var g in look.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            Fit(Label(slot, PadNames[(int)p], 16, new Color(1, 1, 1, 0.8f), new Vector2(0, -56), new Vector2(136, 22)), 11);
        }
    }

    void ClosePads()
    {
        PlayerPrefs.SetString(PadsKey, FormatPads(padEdit));
        PlayerPrefs.Save();
        padEdit = null;
        padLayout = null;
        padSel = -1;
        padVersion++; // the cue HUD sees it in SetCue
        if (touchHud) { Destroy(touchHud.gameObject); touchHud = null; }
        BuildSettings();
    }

    // ---------- icons ----------

    static readonly Dictionary<string, Sprite> iconSprites = new();

    // white line icons drawn once from distance functions, antialiased (no font glyphs: phones miss most of them)
    static Sprite Icon(string name)
    {
        if (iconSprites.TryGetValue(name, out var sp)) return sp;
        const int N = 96;
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float a = Mathf.Clamp01(0.5f - IconShape(name, new Vector2((x + 0.5f) / N * 2 - 1, (y + 0.5f) / N * 2 - 1)) * N / 2);
            px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
        }
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(px);
        tex.Apply();
        return iconSprites[name] = Sprite.Create(tex, new UnityEngine.Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
    }

    /// <summary>Signed distance (negative inside) of icon <paramref name="name"/> at p, in a -1..1 box with y up.
    /// A name ending in R is its L mirrored.</summary>
    public static float IconShape(string name, Vector2 p)
    {
        const float W = 0.11f; // stroke half width
        if (name.EndsWith("R")) { p.x = -p.x; name = name[..^1] + "L"; }
        switch (name)
        {
            case "pause":
                return Mathf.Min(RoundBox(p - new Vector2(-0.3f, 0), new Vector2(0.15f, 0.6f), 0.07f), RoundBox(p - new Vector2(0.3f, 0), new Vector2(0.15f, 0.6f), 0.07f));
            case "top": // the table seen from above with a ball on it
                return Mathf.Min(Mathf.Abs(RoundBox(p, new Vector2(0.72f, 0.48f), 0.16f)) - W * 0.8f, p.magnitude - 0.17f);
            case "undo": // an arrow turning back
                return Mathf.Min(Arc(p, new Vector2(0.1f, -0.1f), 0.55f, -70, 170) - W, Head(p, new Vector2(0.1f, -0.1f), 0.55f, 170));
            case "lookL": // an arc over the ball, arrow to the left: the view turns
                return Mathf.Min(Mathf.Min(Arc(p, new Vector2(0, -0.35f), 0.65f, 25, 150) - W, Head(p, new Vector2(0, -0.35f), 0.65f, 150)), (p - new Vector2(0, -0.35f)).magnitude - 0.16f);
            case "back": // two triangles pointing back: rewind
                return Mathf.Min(Tri(p, new Vector2(-0.7f, 0), new Vector2(0, -0.5f), new Vector2(0, 0.5f)), Tri(p, new Vector2(0, 0), new Vector2(0.7f, -0.5f), new Vector2(0.7f, 0.5f)));
            case "view": // a ball inside a circling arrow: the view goes back behind the aim
                return Mathf.Min(Mathf.Min(Arc(p, Vector2.zero, 0.6f, 120, 400) - W, Head(p, Vector2.zero, 0.6f, 400)), p.magnitude - 0.18f);
            case "aimL":
                return Mathf.Min(Seg(p, new Vector2(0.22f, 0.55f), new Vector2(-0.28f, 0)), Seg(p, new Vector2(-0.28f, 0), new Vector2(0.22f, -0.55f))) - W * 1.2f;
            case "plus":
                return Mathf.Min(Seg(p, new Vector2(-0.6f, 0), new Vector2(0.6f, 0)), Seg(p, new Vector2(0, -0.6f), new Vector2(0, 0.6f))) - W * 1.2f;
            case "home": // a house: roof, walls, a door cut out
                return Mathf.Max(Mathf.Min(Tri(p, new Vector2(-0.78f, 0.02f), new Vector2(0.78f, 0.02f), new Vector2(0, 0.74f)), RoundBox(p - new Vector2(0, -0.32f), new Vector2(0.52f, 0.4f), 0.05f)),
                    -RoundBox(p - new Vector2(0, -0.47f), new Vector2(0.14f, 0.26f), 0.03f));
            case "bin": // a waste bin: lid with a handle, a body narrowing down, two slots
                return Mathf.Max(Mathf.Min(Mathf.Min(RoundBox(p - new Vector2(0, 0.48f), new Vector2(0.62f, 0.08f), 0.04f), RoundBox(p - new Vector2(0, 0.62f), new Vector2(0.18f, 0.08f), 0.04f)),
                        Mathf.Max(RoundBox(p - new Vector2(0, -0.17f), new Vector2(0.48f, 0.5f), 0.08f), Mathf.Abs(p.x) - (0.48f - (0.33f - p.y) * 0.12f))),
                    -Mathf.Min(RoundBox(p - new Vector2(-0.16f, -0.17f), new Vector2(0.055f, 0.32f), 0.05f), RoundBox(p - new Vector2(0.16f, -0.17f), new Vector2(0.055f, 0.32f), 0.05f)));
            case "check":
                return Mathf.Min(Seg(p, new Vector2(-0.55f, 0.02f), new Vector2(-0.15f, -0.4f)), Seg(p, new Vector2(-0.15f, -0.4f), new Vector2(0.6f, 0.45f))) - W * 1.2f;
            case "frame": // four corner brackets: the whole level in view
                p = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y));
                return Mathf.Min(Seg(p, new Vector2(0.3f, 0.7f), new Vector2(0.7f, 0.7f)), Seg(p, new Vector2(0.7f, 0.7f), new Vector2(0.7f, 0.3f))) - W;
            case "minus":
                return Seg(p, new Vector2(-0.6f, 0), new Vector2(0.6f, 0)) - W * 1.2f;
            // ---- level editor ----
            case "build": // a hammer: handle down-left, head up-right across it
            {
                var q = Rot(p - new Vector2(0.22f, 0.3f), -45);
                return Mathf.Min(Seg(p, new Vector2(-0.6f, -0.62f), new Vector2(0.2f, 0.2f)) - W * 1.1f, RoundBox(q, new Vector2(0.17f, 0.44f), 0.06f));
            }
            case "edit": // four arrows: move
            {
                var a = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y));
                if (a.y > a.x) a = new Vector2(a.y, a.x);
                return Mathf.Min(Seg(a, Vector2.zero, new Vector2(0.55f, 0)) - W * 0.9f, Tri(a, new Vector2(0.86f, 0), new Vector2(0.5f, 0.26f), new Vector2(0.5f, -0.26f)));
            }
            case "erase": // an eraser, its rubber end filled, on a line
            {
                var q = Rot(p - new Vector2(0, 0.08f), -40);
                float body = RoundBox(q, new Vector2(0.62f, 0.28f), 0.08f);
                return Mathf.Min(Mathf.Min(Mathf.Abs(body) - W * 0.7f, Mathf.Max(body, q.x + 0.05f)), Seg(p, new Vector2(-0.2f, -0.72f), new Vector2(0.7f, -0.72f)) - W * 0.7f);
            }
            case "ballX": // a ball and a small cross: erase the balls only
                return Mathf.Min(Mathf.Abs((p - new Vector2(-0.18f, 0.15f)).magnitude - 0.48f) - W * 0.8f,
                    Mathf.Min(Seg(p, new Vector2(0.3f, -0.3f), new Vector2(0.72f, -0.72f)), Seg(p, new Vector2(0.3f, -0.72f), new Vector2(0.72f, -0.3f))) - W);
            case "grid":
            {
                float lines = float.MaxValue;
                foreach (float t in new[] { -0.22f, 0.22f })
                    lines = Mathf.Min(lines, Mathf.Min(Seg(p, new Vector2(t, -0.66f), new Vector2(t, 0.66f)), Seg(p, new Vector2(-0.66f, t), new Vector2(0.66f, t))));
                return Mathf.Min(Mathf.Abs(RoundBox(p, new Vector2(0.66f, 0.66f), 0.1f)) - W * 0.7f, lines - W * 0.55f);
            }
            case "pick": // a dropper: bulb up-right, tip down-left
            {
                var q = Rot(p, -45);
                return Mathf.Min(Mathf.Min(RoundBox(q - new Vector2(-0.05f, 0), new Vector2(0.38f, 0.13f), 0.1f), (q - new Vector2(0.48f, 0)).magnitude - 0.24f),
                    Seg(q, new Vector2(-0.4f, 0), new Vector2(-0.88f, 0)) - W * 0.55f);
            }
            case "fill": // a tipped bucket and a drop
            {
                var q = Rot(p - new Vector2(-0.18f, 0.1f), 25);
                float pail = Mathf.Max(RoundBox(q, new Vector2(0.42f, 0.42f), 0.08f), Mathf.Abs(q.x) - (0.42f - (0.42f - q.y) * 0.12f));
                float drop = Mathf.Min((p - new Vector2(0.55f, -0.5f)).magnitude - 0.15f, Tri(p, new Vector2(0.55f, -0.12f), new Vector2(0.42f, -0.46f), new Vector2(0.68f, -0.46f)));
                return Mathf.Min(Mathf.Abs(pail) - W * 0.75f, drop);
            }
            case "rect": // a selection: outline and four square handles
            {
                var a = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y));
                return Mathf.Min(Mathf.Abs(RoundBox(p, new Vector2(0.66f, 0.48f), 0.02f)) - W * 0.5f, RoundBox(a - new Vector2(0.66f, 0.48f), new Vector2(0.14f, 0.14f), 0.03f));
            }
            case "mirror": // a filled half, its outline mirrored over a line
            {
                float l = Tri(p, new Vector2(-0.15f, -0.55f), new Vector2(-0.15f, 0.55f), new Vector2(-0.8f, -0.55f));
                float r = Tri(new Vector2(-p.x, p.y), new Vector2(-0.15f, -0.55f), new Vector2(-0.15f, 0.55f), new Vector2(-0.8f, -0.55f));
                return Mathf.Min(Mathf.Min(l, Mathf.Abs(r) - W * 0.5f), Seg(p, new Vector2(0, -0.8f), new Vector2(0, 0.8f)) - W * 0.45f);
            }
            case "rotL": // turn left (rotR = turn right)
                return Mathf.Min(Arc(p, new Vector2(0.1f, -0.1f), 0.55f, -70, 170) - W, Head(p, new Vector2(0.1f, -0.1f), 0.55f, 170));
        }
        return 1;
    }

    static Vector2 Rot(Vector2 p, float deg) => Quaternion.Euler(0, 0, deg) * p;

    static Vector2 Polar(float r, float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad)) * r;

    static float Seg(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        return (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude;
    }

    static float RoundBox(Vector2 p, Vector2 half, float r)
    {
        var q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - half + Vector2.one * r;
        return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - r;
    }

    // distance to the arc of center c, radius r, counter-clockwise from a0 to a1 degrees
    static float Arc(Vector2 p, Vector2 c, float r, float a0, float a1)
    {
        var q = p - c;
        if (Mathf.Repeat(Mathf.Atan2(q.y, q.x) * Mathf.Rad2Deg - a0, 360) <= a1 - a0) return Mathf.Abs(q.magnitude - r);
        return Mathf.Min((q - Polar(r, a0)).magnitude, (q - Polar(r, a1)).magnitude);
    }

    // arrowhead at the counter-clockwise end (angle a) of that arc
    static float Head(Vector2 p, Vector2 c, float r, float a)
    {
        var n = Polar(1, a);
        var t = new Vector2(-n.y, n.x);
        var end = c + n * r;
        return Tri(p, end + t * 0.34f, end + n * 0.28f, end - n * 0.28f);
    }

    // convex triangle: the largest distance to its edge lines (exact inside, close enough outside for antialiasing)
    static float Tri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float s = Mathf.Sign((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)); // +1 counter-clockwise
        float d = float.MinValue;
        foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
        {
            var e = v - u;
            d = Mathf.Max(d, Vector2.Dot(p - u, new Vector2(e.y, -e.x).normalized * s));
        }
        return d;
    }

    static void On(GameObject go, EventTriggerType type, Action<PointerEventData> a)
    {
        var trigger = go.GetComponent<EventTrigger>() ?? go.AddComponent<EventTrigger>();
        var e = new EventTrigger.Entry { eventID = type };
        e.callback.AddListener(d => a((PointerEventData)d));
        trigger.triggers.Add(e);
    }

    // the cue HUD becomes touch controls: called once by SetCue after it built the bar and the ball
    void TouchCueControls(RectTransform bar, float barH, float size)
    {
        float PullH = Mathf.Clamp(barH * 0.5f, 260, 450); // canvas units of drag for full power
        // the bar: a bigger invisible target; pulled down = power, let go = shot (back up to the top = no shot)
        var barHit = Box(cuePanel, Color.clear, bar.anchoredPosition, new Vector2(160, barH + 120), null).GetComponent<Image>();
        barHit.raycastTarget = true;
        float startY = 0;
        On(barHit.gameObject, EventTriggerType.PointerDown, d => { startY = Local(barHit.rectTransform, d).y; TouchPower = 0; });
        On(barHit.gameObject, EventTriggerType.Drag, d => TouchPower = Mathf.Clamp01((startY - Local(barHit.rectTransform, d).y) / PullH));
        On(barHit.gameObject, EventTriggerType.PointerUp, _ => { if (TouchPower != null) TouchFire = true; TouchPower = null; });
        // the ball: the finger is the tip spot
        var ballHit = Box(cueBallSlot, Color.clear, Vector2.zero, Vector2.one * size, circle).GetComponent<Image>();
        ballHit.raycastTarget = true;
        Action<PointerEventData> tipAt = d => TouchTip = Vector2.ClampMagnitude(Local(ballHit.rectTransform, d) / size, 0.5f);
        On(ballHit.gameObject, EventTriggerType.PointerDown, tipAt);
        On(ballHit.gameObject, EventTriggerType.Drag, tipAt);
        On(ballHit.gameObject, EventTriggerType.PointerUp, _ => TouchTip = null);
    }

    Vector2 Local(RectTransform rt, PointerEventData d)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, d.position, cam, out var p);
        return p;
    }
}
