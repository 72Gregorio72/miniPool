using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

// Home and level select drawn on a real table seen from above (GameManager.MenuTable): the home has the rack and the cue ball
// beside the chosen item, the level select one real ball per level in an S (5 per row) with a live preview over the hovered one;
// cue-ball skins and the results card. uGUI built in code: no prefabs, no scene setup.
// The canvas sits in front of the camera (Screen Space - Camera) so the 3D balls, placed between the two, draw over it.
public partial class GameUI : MonoBehaviour
{
    public Action<int> onPlay; // level index
    public Func<string, int, int, LevelBuilder.Level> onTable; // (level text, world, table theme) -> the menu table (GameManager.MenuTable)
    public Action onMenu, onHost, onHostPool, onHostNine; // onHostPool / onHostNine: online 8-ball / 9-ball (2 players, turns)
    public Action onCreate; // "Crea livelli": the user's levels (LevelEditor)
    public Action<string> onJoin; // join code
    public List<int> levels = new();

    static readonly Color White = Color.white, Ink = new(0.12f, 0.13f, 0.16f), Grey = new(0.5f, 0.53f, 0.58f),
        Soft = new(0.93f, 0.94f, 0.95f), Cream = new(0.96f, 0.92f, 0.84f), Glass = new(1, 1, 1, 0.14f),
        CrownGold = new(1f, 0.78f, 0.15f); // crown outline around a level's ball
    Font TitleFont => view && view.skinName ? view.skinName.font : null; // the menu's slab font (Alfa Slab One)
    const float PlaneDistance = 0.3f, ModelDistance = 0.2f; // canvas and 3D icons, in front of the camera

    enum Page { None, Home, Intro, Worlds, Levels, Skins, Cues, Pause, Settings, Controls, Pads, MyLevels, Editor, Community, Profile }
    Page screen;
    public bool OnSettings => screen is Page.Settings or Page.Controls or Page.Pads;
    public bool OnMyLevels => screen == Page.MyLevels;
    public bool OnCommunity => screen == Page.Community;
    public int escFrame; // frame in which this UI used Esc, so the game doesn't use it too

    RectTransform root, pop, toasts, hud; // toasts and hud (onboarding hint) survive Hide
    float popT, hintT;
    RectTransform hint;
    string hintText;
    /// <summary>The player closed the hint with its X: no hints until GameManager.Load resets it.</summary>
    public bool hintClosed;
    Font font;
    Sprite round, circle, sharp;
    Sprite corner; // Box / Bar default: round, sharp on the editor screens (reset by Hide)
    Camera cam;

    // 3D balls glued to UI slots
    class Model
    {
        public RectTransform slot;
        public Transform t;
        public Quaternion face;
        public bool spin;
        public float roll, rollV, grow = 1, scale = 1; // buttons: Kick rolls it, a spring brings the number back to the front

        /// <summary>A push: it rolls forward (degrees a second) and springs back facing the camera.</summary>
        public void Kick(float speed) => rollV += speed;
    }
    readonly List<Model> models = new();
    readonly Dictionary<int, Material> dim = new();

    // menu table: world shown (-1 = home), the home's cue ball and items, the level balls
    LevelBuilder.Level table;
    int tableWorld, tableTheme, skinShift;
    string tableCustom; // the table text when it isn't PoolTable (the skin page's wider table)
    MenuView view; // hand-edited layout of home and level select (Resources/Menu/Menu.prefab, or the instance in the scene)
    Action[] homeActions;
    Transform marker;
    bool markerSnap;
    int homeSel;

    // level select
    int selected, previewed;
    readonly Dictionary<int, Transform> icons = new(); // existing levels' balls on the table
    Transform popBall;
    readonly List<GameObject> spawned = new(); // level balls, line pieces, world cards: gone with Hide
    readonly Dictionary<int, Transform> pins = new(); // world map: open world -> its ball on the map
    int worldSel;
    float introT; // "Gioca": seconds since the break shot
    readonly Dictionary<int, Transform> skinBalls = new(); // skin index -> its ball on the vertical table
    static Material lineMat;

    // skins
    int skinShown;

    void Awake()
    {
        // an OS font where one of these exists (Windows / Mac); elsewhere Unity's bundled Liberation Sans, so the text never vanishes
        var names = new[] { "Segoe UI", "Helvetica Neue", "Arial" };
        var installed = Font.GetOSInstalledFontNames();
        font = names.Any(installed.Contains) ? Font.CreateDynamicFontFromOSFont(names, 32) : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        round = RoundedSprite(64, 28);
        circle = RoundedSprite(128, 64);
        sharp = RoundedSprite(32, 6);
        corner = round;
        cam = Camera.main;
        cam.nearClipPlane = 0.05f;
        var go = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = PlaneDistance;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)go.transform;
        toasts = Rect(root, Vector2.zero, Vector2.zero);
        hud = Rect(root, Vector2.zero, Vector2.zero);
        AwakeTouch();
        if (!FindAnyObjectByType<EventSystem>())
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).transform.SetParent(transform);
        view = FindAnyObjectByType<MenuView>(FindObjectsInactive.Include);
        if (!view && Resources.Load<MenuView>("Menu/Menu") is { } prefab) view = Instantiate(prefab);
        if (view) WireMenu();
        else Debug.LogError("MiniPool: manca Resources/Menu/Menu.prefab (MiniPool > Crea prefab menu)");
    }

    public void Hide()
    {
        screen = Page.None;
        corner = round;
        icons.Clear();
        models.RemoveAll(m => // the HUD's balls (touch buttons, cue ball) stay with the HUD
        {
            if (m.slot && m.slot.IsChildOf(hud)) return false;
            if (m.t) Destroy(m.t.gameObject);
            return true;
        });
        pop = null;
        popBall = null;
        marker = null;
        mapCard = null;
        if (view)
        {
            view.home.gameObject.SetActive(false);
            view.levels.gameObject.SetActive(false);
            if (view.worlds) view.worlds.gameObject.SetActive(false);
        }
        skinBalls.Clear();
        if (view && view.skins) view.skins.gameObject.SetActive(false);
        foreach (var o in spawned) if (o) Destroy(o);
        spawned.Clear();
        pins.Clear();
        ClearPreviews();
        foreach (Transform c in root) if (c != toasts && c != hud) Destroy(c.gameObject);
    }

    // ---------- single-player HUD (CueController) ----------

    RectTransform cuePanel, cueBallSlot, cueDot, cueStick;
    Camera cueCam;
    RenderTexture cueTex;
    int cueSkin = -1;
    GameObject cueShotStick; // the power bar's copy of the cue
    int cueShotSkin = -1;
    static Sprite powerSprite;
    (bool, Vector2, int) cueLayout; // touch mode, HUD size and button layout the cue HUD was built for
    float cueBallSize;
    Camera ballCam; // films the equipped cue ball far from the table (orthographic: never stretched at the screen edge)
    RenderTexture ballTex;
    GameObject ballShot;
    float cueBarH;

    // the cue HUD goes away whole, SetCue builds it again for the new layout
    void DropCueHud()
    {
        Destroy(cuePanel.gameObject);
        if (cueCam) Destroy(cueCam.gameObject);
        if (cueShotStick) Destroy(cueShotStick);
        if (cueTex) { cueTex.Release(); Destroy(cueTex); }
        if (ballCam) Destroy(ballCam.gameObject);
        if (ballShot) Destroy(ballShot);
        if (ballTex) { ballTex.Release(); Destroy(ballTex); }
        cuePanel = null;
        cueSkin = -1;
        cueShotSkin = -1;
        TouchPower = null;
        TouchTip = null;
        TouchElev = 0;
    }

    // bottom right, no text: the equipped cue ball (3D) with the tip spot (tip in ball radii, max 0.5) and the power bar beside it,
    // green at the top to red at the bottom, covered by a cue that slides down to show it as the power grows.
    // Touch: the whole cue stands above the ball up to the top of the screen (landscape and portrait), rebuilt when the screen turns.
    public void SetCue(bool on, Vector2 tip, float power, float elevation)
    {
        const float Size = 130;
        var layout = (TouchMode, hud.rect.size, padVersion);
        if (cuePanel && cueLayout != layout) DropCueHud();
        if (!cuePanel)
        {
            cueLayout = layout;
            float barW = 30, barH = 150;
            Vector2 ballAt, barAt;
            float size = Size;
            if (TouchMode)
            {
                // where the player put them and how big (Disponi pulsanti); by default the whole cue stands on the ball
                cuePanel = Corner(hud, Vector2.zero);
                var l = Layout;
                var spin = l.Find(i => i.pad == Pad.Spin) ?? new PadItem { pad = Pad.Spin };
                var cue = l.Find(i => i.pad == Pad.Cue) ?? new PadItem { pad = Pad.Cue };
                ballAt = PadPos(l, spin);
                size = PadSize(l, spin).y;
                (barW, barH) = (PadSize(l, cue).x, PadSize(l, cue).y);
                barAt = PadPos(l, cue);
            }
            else
            {
                cuePanel = Corner(hud, new Vector2(1, 0));
                ballAt = new Vector2(-110, 120);
                barAt = new Vector2(-260, 120);
            }
            cueBallSlot = Rect(cuePanel, ballAt, new Vector2(size, size));
            cueBallSize = size;
            var ballImg = Rect(cueBallSlot, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
            ballImg.raycastTarget = false;
            ballImg.texture = ballTex = new RenderTexture(192, 192, 16) { antiAliasing = 4 };
            BuildBallShot();
            cueDot = Box(cueBallSlot, Color.black, Vector2.zero, new Vector2(24, 24), circle); // black outline
            Box(cueDot, White, Vector2.zero, new Vector2(16, 16), circle);
            var bar = Box(cuePanel, Color.black, barAt, new Vector2(barW + 6, barH + 6), null); // rectangular black outline
            var inside = Box(bar, White, Vector2.zero, new Vector2(barW, barH), PowerSprite());
            inside.gameObject.AddComponent<RectMask2D>();
            // the equipped cue (a copy of CueController's), filmed by its own camera far from the table, shown as long as the bar
            cueStick = Rect(inside, Vector2.zero, new Vector2(barW, barH));
            cueBarH = barH;
            var img = cueStick.gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.texture = cueTex = new RenderTexture(64, Mathf.RoundToInt(64 * barH / barW), 16) { antiAliasing = 4 };
            BuildCueShot(barW / barH);
            if (TouchMode)
            {
                TouchCueControls(bar, barH, size);
                if (!Layout.Exists(i => i.pad == Pad.Spin)) cueBallSlot.gameObject.SetActive(false); // the player took it away
                if (!Layout.Exists(i => i.pad == Pad.Cue)) bar.gameObject.SetActive(false);
            }
        }
        if (ballShot && cueSkin != BallArt.SelectedSkin)
            foreach (var r in ballShot.GetComponentsInChildren<Renderer>()) r.sharedMaterial = BallArt.CueMaterial(cueSkin = BallArt.SelectedSkin);
        if (cueShotStick && cueShotSkin != BallArt.SelectedCue) BallArt.PaintCue(cueShotStick, cueShotSkin = BallArt.SelectedCue);
        if (cuePanel.gameObject.activeSelf != on) cuePanel.gameObject.SetActive(on);
        if (cueCam) cueCam.enabled = on;
        if (ballCam) ballCam.enabled = on;
        if (!on) return;
        cueDot.anchoredPosition = tip * cueBallSize;
        cueStick.anchoredPosition = new Vector2(0, -cueBarH * Mathf.Clamp01(power));
    }

    // the HUD's cue ball: a ball model far below the room with the equipped skin, filmed head on by an orthographic camera
    // into ballTex (transparent background); the scene's light shades it like the balls on the table
    void BuildBallShot()
    {
        var far = new Vector3(0, -2000, 40);
        ballShot = LevelBuilder.Visual("HudBall", PrimitiveType.Sphere, Vector3.zero, Vector3.one, Quaternion.identity, Color.white, null, "Ball");
        ballShot.transform.SetParent(transform, false);
        ballShot.transform.SetPositionAndRotation(far, Facing(ballShot.transform, Vector3.back, Vector3.up));
        foreach (var r in ballShot.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        cueSkin = -1; // SetCue paints it
        var c = ballShot.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
        ballCam = new GameObject("BallCamera").AddComponent<Camera>();
        ballCam.transform.SetParent(transform);
        ballCam.transform.SetPositionAndRotation(c.center - Vector3.forward * 5, Quaternion.identity);
        ballCam.orthographic = true;
        ballCam.orthographicSize = c.extents.y * 1.02f;
        ballCam.nearClipPlane = 0.1f;
        ballCam.farClipPlane = 10;
        ballCam.clearFlags = CameraClearFlags.SolidColor;
        ballCam.backgroundColor = Color.clear;
        ballCam.targetTexture = ballTex;
    }

    // the power bar's cue: a copy of the equipped one, upright, made as thick as the bar (aspect = width / height), and an
    // orthographic camera far below the room that films it into cueTex (transparent background)
    // (copied once, repainted by SetCue when the cue skin changes)
    void BuildCueShot(float aspect)
    {
        var src = FindAnyObjectByType<CueController>(FindObjectsInactive.Include);
        if (!src || !src.Stick) return;
        var far = new Vector3(0, -2000, 0);
        var stick = cueShotStick = Instantiate(src.Stick.gameObject, transform);
        stick.SetActive(true);
        stick.transform.SetPositionAndRotation(far, Quaternion.identity); // upright, tip at the top
        stick.transform.localScale = Vector3.one;
        var b = stick.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
        float len = b.size.y, thick = Mathf.Max(b.size.x, b.size.z);
        stick.transform.localScale = new Vector3(len * aspect / thick, 1, len * aspect / thick);
        foreach (var r in stick.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        var c = stick.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; }).center;
        cueCam = new GameObject("CueCamera").AddComponent<Camera>();
        cueCam.transform.SetParent(transform);
        cueCam.transform.SetPositionAndRotation(c - Vector3.forward * 5, Quaternion.identity);
        cueCam.orthographic = true;
        cueCam.orthographicSize = len / 2;
        cueCam.nearClipPlane = 0.1f;
        cueCam.farClipPlane = 10;
        cueCam.clearFlags = CameraClearFlags.SolidColor;
        cueCam.backgroundColor = Color.clear;
        cueCam.targetTexture = cueTex;
    }

    // vertical gradient, green at the top to red at the bottom
    static Sprite PowerSprite()
    {
        if (powerSprite) return powerSprite;
        var tex = new Texture2D(1, 64) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y = 0; y < 64; y++)
        {
            float t = y / 63f; // 0 = bottom
            tex.SetPixel(0, y, t < 0.5f ? Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(1f, 0.85f, 0.1f), t * 2) : Color.Lerp(new Color(1f, 0.85f, 0.1f), new Color(0.2f, 0.8f, 0.25f), t * 2 - 1));
        }
        tex.Apply();
        return powerSprite = Sprite.Create(tex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f));
    }

    // ---------- onboarding hint ----------

    // A chunky slab at the bottom of the screen (thick edge underneath, like the low poly tiles); "[KEY]" becomes a key cap.
    // Lines split by '\n'. null hides it. Rebuilt only when the text changes.
    public void SetHint(string text)
    {
        if (hintClosed) text = null;
        if (text == hintText) return;
        hintText = text;
        text = Lang.T(text);
        if (hint) Destroy(hint.gameObject);
        if (string.IsNullOrEmpty(text)) return;
        const float LineH = 66, PadX = 40, PadY = 26, Edge = 10;
        hint = Corner(hud, new Vector2(0.5f, 0));
        hintT = 0;
        var theme = Worlds.ThemeOf(0);
        var edge = Box(hint, new Color(0.05f, 0.05f, 0.07f, 0.9f), Vector2.zero, Vector2.one);
        var slab = Box(hint, new Color(Ink.r, Ink.g, Ink.b, 0.94f), Vector2.zero, Vector2.one);
        var stripe = Box(slab, theme.accent, Vector2.zero, Vector2.one);
        var lines = text.Split('\n');
        float maxW = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            var row = Rect(hint, Vector2.zero, Vector2.one);
            float x = 0, y = -i * LineH;
            foreach (var part in System.Text.RegularExpressions.Regex.Split(lines[i], @"(\[[^\]]+\])"))
            {
                if (part.Length == 0) continue;
                if (part[0] == '[')
                {
                    var key = Label(row, part.Substring(1, part.Length - 2), 26, Ink, Vector2.zero, new Vector2(400, 46), bold: true);
                    float w = Mathf.Max(46, key.preferredWidth + 30);
                    var pos = new Vector2(x + w / 2, y);
                    Box(row, Grey, pos + new Vector2(0, -6), new Vector2(w, 46)).SetSiblingIndex(0); // key cap side
                    Box(row, White, pos, new Vector2(w, 46)).SetSiblingIndex(1);
                    ((RectTransform)key.transform).anchoredPosition = pos + new Vector2(0, 1);
                    x += w + 10;
                }
                else
                {
                    var t = Label(row, part, 30, White, new Vector2(x, y), new Vector2(10, LineH), TextAnchor.MiddleLeft, true, true);
                    x += t.preferredWidth + 10;
                }
            }
            maxW = Mathf.Max(maxW, x - 10);
            foreach (RectTransform c in row) c.anchoredPosition -= new Vector2((x - 10) / 2, 0); // center the line
        }
        float h = lines.Length * LineH + PadY * 2, w0 = maxW + PadX * 2, top = 150 + h; // bottom edge above the controls line
        foreach (RectTransform c in hint)
            if (c != edge && c != slab) c.anchoredPosition += new Vector2(0, top - PadY - LineH / 2);
        slab.anchoredPosition = new Vector2(0, top - h / 2);
        slab.sizeDelta = new Vector2(w0, h);
        edge.anchoredPosition = slab.anchoredPosition - new Vector2(0, Edge);
        edge.sizeDelta = slab.sizeDelta;
        stripe.anchoredPosition = new Vector2(0, h / 2 - 5);
        stripe.sizeDelta = new Vector2(w0 - 56, 6);
        // X in the top right corner: hides the hints until the next level is loaded (GameManager.Load)
        Btn(hint, "X", Ink, White, new Vector2(w0 / 2 - 6, top - 6), new Vector2(48, 48), () => { hintClosed = true; SetHint(null); }, circle);
    }

    // ---------- home ----------

    /// <summary>Builds the menu table if it isn't up: world -1 = the home (rack + cue ball), otherwise that world's empty table.
    /// theme >= 0: the table gets that theme's colors (Worlds.Themes), the room stays the world's.</summary>
    public void ShowTable(int world, int theme = -1, string custom = null)
    {
        if (theme < 0) theme = Mathf.Max(0, world) % Worlds.Themes.Length;
        if (table == null || !table.root || tableWorld != world || tableTheme != theme || tableCustom != custom)
        {
            var text = custom ?? Resources.Load<TextAsset>("PoolTable")?.text ?? "";
            tableWorld = world;
            tableTheme = theme;
            tableCustom = custom;
            table = onTable?.Invoke(world < 0 ? text : text.Split("---")[0], Mathf.Max(0, world), theme);
        }
        Sfx.PlayMusic(screen == Page.Levels && world >= 0 ? world : -1); // the menu track, but a world's level select plays its world's
    }

    // the prefab's buttons get their actions once; its own camera only shows the layout while editing
    void WireMenu()
    {
        if (view.view) view.view.enabled = false;
        view.canvas.worldCamera = cam;
        foreach (var b in view.canvas.GetComponentsInChildren<Button>(true))
            if (!b.GetComponent<UiPress>()) b.gameObject.AddComponent<UiPress>();
        view.home.gameObject.SetActive(false);
        view.levels.gameObject.SetActive(false);
        if (view.worlds) view.worlds.gameObject.SetActive(false);
        if (view.skins) view.skins.gameObject.SetActive(false);
        if (view.skinView) view.skinView.enabled = false;
        if (view.tableSkinButton && view.skinBackButton)
        {
            // "Stecche": a copy of the table button one step above it (made before any listener is added, so it has none)
            var cues = Instantiate(view.tableSkinButton, view.tableSkinButton.transform.parent);
            RectTransform a = (RectTransform)view.tableSkinButton.transform, b = (RectTransform)view.skinBackButton.transform;
            ((RectTransform)cues.transform).anchoredPosition = a.anchoredPosition * 2 - b.anchoredPosition;
            cues.GetComponentInChildren<Text>().text = "Stecche"; // Lang.Apply below translates it
            cuesButton = cues;
            cues.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); ShowCues(); });
        }
        if (view.skins) foreach (var t in view.skins.GetComponentsInChildren<Text>(true)) Outlined(t);
        Lang.Apply(view);
        // the table under the skins is the online table skin itself: a click switches it to the next one
        if (view.tableSkinButton) view.tableSkinButton.onClick.AddListener(() =>
        {
            Sfx.Play(Sfx.Kind.Click, 1);
            GameManager.TableSkin = (GameManager.TableSkin + 1) % Worlds.Themes.Length;
            ShowSkin(skinShown);
        });
        if (view.skinBackButton) view.skinBackButton.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); ShowHome(); });
        homeActions = new Action[] { PlayIntro,() => ShowMultiplayer(null), () => onCreate?.Invoke(), ShowSkins, () => ShowSettings(ShowHome), Quit };
        for (int i = 0; i < view.homeItems.Length && i < homeActions.Length; i++)
        {
            int k = i;
            if (!view.homeItems[i]) continue;
            view.homeItems[i].onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); homeActions[k](); });
            OnEnter(view.homeItems[i], () => HomeSelect(k));
        }
        if (view.menuButton) view.menuButton.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); ShowHome(); });
        if (view.hardButton) view.hardButton.onClick.AddListener(() =>
        {
            Sfx.Play(Sfx.Kind.Click, 1);
            GameManager.Mode = (Rules.Mode)(((int)GameManager.Mode + 1) % 3); // easy → normal → hard
            HardText();
        });
    }

    void HardText()
    {
        var t = view.hardButton ? view.hardButton.GetComponentInChildren<Text>() : null;
        if (t) t.text = Lang.T(GameManager.Mode switch { Rules.Mode.Easy => "Modalità: facile", Rules.Mode.Hard => "Modalità: difficile", _ => "Modalità: normale" });
    }

    /// <summary>Puts the camera where the menu prefab's camera is (position, rotation, field of view).</summary>
    /// Cue page: in front of the room's cue rack, turning a little with the mouse; to and from it the camera glides.
    public void PlaceMenuCamera(Camera c)
    {
        Vector3 pos;
        Quaternion rot;
        float fov;
        if (screen == Page.Intro && view && view.view)
        {
            // from the shot on: ease-in-back = a small pull back, then the dive toward the felt; ShowWorlds then eases out over the map
            float u = Mathf.Clamp01(introT / IntroSwap), s = (IntroBack + 1) * u * u * u - IntroBack * u * u;
            var from = view.view.transform;
            var (r, f) = MenuPose(view.view, c.aspect);
            c.transform.SetPositionAndRotation(from.position + from.forward * IntroDive * s, r);
            c.fieldOfView = f;
            return;
        }
        if (screen == Page.Cues && rack)
        {
            fov = RackFov;
            float d = (LevelBuilder.RackCueLength / 2 + 1.5f) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            fov = MenuFov(fov, c.aspect);
            var m = Mouse.current != null ? Mouse.current.position.ReadValue() / new Vector2(Screen.width, Screen.height) - Vector2.one * 0.5f : Vector2.zero;
            pos = rack.position + rack.forward * d;
            rot = Quaternion.LookRotation(-rack.forward) * Quaternion.Euler(-m.y * 8, m.x * 14, 0);
        }
        else
        {
            var from = !view ? null : screen == Page.Skins && view.skinView ? view.skinView : view.view;
            if (!from) return;
            pos = from.transform.position;
            if (screen == Page.Skins) pos.z += skinShift; // the wider skin table's center (MenuView.SkinTable)
            (rot, fov) = MenuPose(from, c.aspect);
            if (screen == Page.Worlds && worldSel >= 0) (pos, rot) = Portrait // flies from city to city
                ? WorldMap.CameraOn(worldSel, pos, rot, fov, c.aspect, 0, mapCard && pop && mapCard.parent is RectTransform p ? (pop.rect.height * MapCardScale + 2 * MapCardMargin) / p.rect.height : 0)
                : WorldMap.CameraOn(worldSel, pos, rot, fov, c.aspect);
        }
        float k = glideUntil > Time.unscaledTime || screen is Page.Cues or Page.Worlds ? 1 - Mathf.Exp((screen == Page.Worlds ? -3 : -6) * Time.unscaledDeltaTime) : 1;
        c.transform.SetPositionAndRotation(Vector3.Lerp(c.transform.position, pos, k), Quaternion.Slerp(c.transform.rotation, rot, k));
        c.fieldOfView = Mathf.Lerp(c.fieldOfView, fov, k);
    }

    public void ShowHome()
    {
        Hide();
        screen = Page.Home;
        if (previewed == 0 && levels.Count > 0) previewed = levels[0];
        ShowTable(-1);
        if (!view) return;
        var cue = table?.balls.FirstOrDefault(b => b && b.number == 0);
        if (cue)
        {
            marker = cue.transform;
            markerSnap = true;
            foreach (var r in cue.GetComponentsInChildren<Renderer>()) r.sharedMaterial = BallArt.CueMaterial(BallArt.SelectedSkin);
        }
        view.home.gameObject.SetActive(true);
        HomeSelect(Mathf.Clamp(homeSel, 0, homeActions.Length - 1));
        ProfileButton(); // GameUI.Profile.cs: not a homeItem, the prefab's order stays
    }

    // intro: seconds to the map, how far the camera dives toward the felt, how much it pulls back first (ease-in-back), cue speed
    const float IntroSwap = 1.1f, IntroDive = 7, IntroBack = 2.5f, IntroSpeed = 38;

    // "Gioca": the home's cue ball breaks the rack for real (PoolPhysics), the camera flies up, then down onto the world map
    void PlayIntro()
    {
        var cue = table?.balls.FirstOrDefault(b => b && b.number == 0);
        var apex = table?.balls.Where(b => b && b.number != 0).OrderBy(b => b.transform.position.x).FirstOrDefault(); // the rack grows toward +x
        if (!cue || !apex || !view || levels.Count == 0) { ShowWorlds(); return; }
        screen = Page.Intro;
        marker = null;
        view.home.gameObject.SetActive(false);
        introT = 0;
        var dir = apex.transform.position - cue.transform.position;
        dir.y = 0;
        PoolPhysics.Shoot(cue, dir.normalized, IntroSpeed, 0, 0.2f);
    }

    Text ItemLabel(int i) => i < view.homeItems.Length && view.homeItems[i] ? view.homeItems[i].GetComponentInChildren<Text>() : null;

    void HomeSelect(int i)
    {
        homeSel = i;
        for (int k = 0; k < view.homeItems.Length; k++)
            if (ItemLabel(k) is { } t) t.color = k == i ? view.itemSelected : view.itemColor;
    }

    static void OnEnter(Component c, Action a)
    {
        var trigger = c.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => a());
        trigger.triggers.Add(enter);
    }

    // ---------- pause / settings ----------

    public void ShowPause(Action resume, Action restart, Action levelsMenu, string menuLabel = "Livelli")
    {
        Hide();
        screen = Page.Pause;
        var t = Worlds.ThemeOf(0);
        var dimmer = Box(root, new Color(0, 0, 0, 0.45f), Vector2.zero, Vector2.zero, null);
        var felt = TablePanel(dimmer, Vector2.zero, new Vector2(640, 720), t);
        pop = (RectTransform)felt.parent;
        popT = 0;
        Plaque(pop, "PAUSA", new Vector2(0, 360), t);
        // each item is a ball, the house takes you out of the level
        var items = new List<(string, int, Action)> { ("Riprendi", 1, resume) };
        if (restart != null) items.Add(("Ricomincia", 2, restart)); // online: no restart
        items.Add(("Impostazioni", 3, () => ShowSettings(() => ShowPause(resume, restart, levelsMenu, menuLabel))));
        items.Add((menuLabel, -1, levelsMenu));
        for (int i = 0; i < items.Count; i++)
            BallBtn(felt, items[i].Item1, items[i].Item2, new Vector2(0, 150 - i * 105), new Vector2(420, 84), items[i].Item3);
    }

    Action settingsBack;
    int resIndex; // chosen resolution: Screen.width/height only change on the next frame
    bool fullscreen;

    void ShowSettings(Action back)
    {
        settingsBack = back;
        var res = Resolutions();
        resIndex = Mathf.Max(0, res.FindIndex(r => r.x == Screen.width && r.y == Screen.height));
        fullscreen = Screen.fullScreen;
        BuildSettings();
    }

    static List<Vector2Int> Resolutions() =>
        Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().ToList();

    void BuildSettings()
    {
        Hide();
        screen = Page.Settings;
        var t = Worlds.ThemeOf(0);
        var dimmer = Box(root, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var c = TablePanel(dimmer, Vector2.zero, new Vector2(1240, 900), t);
        Plaque(c.parent, "IMPOSTAZIONI", new Vector2(0, 450), t);
        static float Step(float v, float d, float lo, float hi) => Mathf.Clamp(Mathf.Round((v + d) * 100) / 100, lo, hi);
        float y = 300;
        SliderRow(c, y, "Volume", GameManager.Volume, v => GameManager.Volume = v);
        SliderRow(c, y -= 85, "Musica", Sfx.Music, v => Sfx.Music = v);
        Row(c, y -= 85, "Sensibilità camera", $"×{GameManager.Sensitivity:0.00}", d => GameManager.Sensitivity = Step(GameManager.Sensitivity, d * 0.25f, 0.25f, 3));
        Row(c, y -= 85, "Lingua", Lang.English ? "English" : "Italiano", _ =>
        {
            Lang.English = !Lang.English;
            Lang.Apply(view); // the menu prefab's texts; the rest is built again when shown
        });
        Row(c, y -= 85, "Pulsanti touch", TouchSetting switch { 1 => "Sempre", 2 => "Mai", _ => "Auto" }, d => TouchSetting = (TouchSetting + d + 3) % 3);
        if (!Application.isMobilePlatform)
        {
            Row(c, y -= 85, "Schermo intero", fullscreen ? "Sì" : "No", _ =>
            {
                fullscreen = !fullscreen;
                Screen.fullScreen = fullscreen;
            });
            var res = Resolutions();
            if (res.Count > 0)
                Row(c, y -= 85, "Risoluzione", $"{res[resIndex].x} × {res[resIndex].y}", d =>
                {
                    resIndex = (resIndex + d + res.Count) % res.Count;
                    Screen.SetResolution(res[resIndex].x, res[resIndex].y, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
                });
        }
        bool pc = !Application.isMobilePlatform;
        if (pc) BallBtn(c, "Comandi", 7, new Vector2(-380, -320), new Vector2(300, 76), ShowControls);
        BallBtn(c, "Disponi pulsanti", 5, new Vector2(pc ? 0 : -170, -320), new Vector2(330, 76), ShowPads);
        BallBtn(c, "Indietro", 0, new Vector2(pc ? 380 : 170, -320), new Vector2(300, 76), CloseSettings);
    }

    // ---------- controls (rebindable keys, Keys) ----------

    Keys.Act? rebinding; // waiting for a key for this action
    bool rebindPad; // ... a gamepad button instead

    int rebindFrame; // frame the controls page was built: a pad button pressed then opened the wait

    void ShowControls()
    {
        rebindFrame = Time.frameCount;
        Hide();
        screen = Page.Controls;
        var t = Worlds.ThemeOf(0);
        var dimmer = Box(root, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var c = TablePanel(dimmer, Vector2.zero, new Vector2(1240, 900), t);
        Plaque(c.parent, "COMANDI", new Vector2(0, 450), t);
        var acts = (Keys.Act[])Enum.GetValues(typeof(Keys.Act));
        int perCol = (acts.Length + 1) / 2;
        for (int i = 0; i < acts.Length; i++)
        {
            var a = acts[i];
            // a row = a dark strip in the felt, the name 22 units from its left edge, then the key cap and the gamepad button cap
            const float RowW = 580, Cap = 170, PadCap = 96;
            float x = i < perCol ? -298 : 298, y = 280 - i % perCol * 80;
            var row = Box(c, new Color(0, 0, 0, 0.2f), new Vector2(x, y), new Vector2(RowW, 68), round);
            row.GetComponent<Image>().pixelsPerUnitMultiplier = 2;
            Shrink(Label(row, Keys.Names[(int)a], 28, Cream, new Vector2(-RowW / 2 + 22, 0), new Vector2(10, 50), TextAnchor.MiddleLeft, true, true), RowW - Cap - PadCap - 22 - 16 - 16, 16);
            bool keyWait = rebinding == a && !rebindPad, padWait = rebinding == a && rebindPad;
            var b = Btn(row, keyWait ? "Premi un tasto…" : Keys.KeyName(a), keyWait ? t.accent : Cream, Ink, new Vector2(RowW / 2 - 8 - PadCap - 8 - Cap / 2, 0), new Vector2(Cap, 54), () =>
            {
                rebinding = a;
                rebindPad = false;
                ShowControls();
            }, round);
            Shrink(b.GetComponentInChildren<Text>(), Cap - 24, 12);
            var pb = Btn(row, padWait ? "…" : GamepadInput.Name(Keys.GetPad(a)), padWait ? t.accent : Cream, Ink, new Vector2(RowW / 2 - 8 - PadCap / 2, 0), new Vector2(PadCap, 54), () =>
            {
                rebinding = a;
                rebindPad = true;
                ShowControls();
            }, round);
            Shrink(pb.GetComponentInChildren<Text>(), PadCap - 16, 12);
        }
        Label(c, "Tastiera a sinistra, controller a destra: clic e premi quello nuovo (Esc / B annulla).  Mouse, Esc, il volo libero (WASD, Q / E), levette, grilletti, B e Start non cambiano.", 22,
            new Color(Cream.r, Cream.g, Cream.b, 0.8f), new Vector2(0, -225), new Vector2(1100, 40), shadow: true);
        BallBtn(c, "Predefiniti", 9, new Vector2(-170, -320), new Vector2(300, 76), () => { Keys.Reset(); rebinding = null; ShowControls(); });
        BallBtn(c, "Indietro", 0, new Vector2(170, -320), new Vector2(300, 76), () => { rebinding = null; BuildSettings(); });
    }

    // Controls page, every frame: the key pressed for the action waiting for one (a key already used swaps with it)
    void ControlsInput(Keyboard kb, bool esc)
    {
        if (rebinding is not { } a)
        {
            if (esc) { escFrame = Time.frameCount; BuildSettings(); }
            return;
        }
        if (esc) { escFrame = Time.frameCount; rebinding = null; ShowControls(); return; }
        if (rebindPad)
        {
            // the A that opened the wait is this same frame's press: wait for the next one
            if (GamepadInput.Pressed() is var pressed && pressed >= 0 && Time.frameCount > rebindFrame)
            {
                Keys.Bind(a, pressed, Keys.GetPad, Keys.SetPad);
                rebinding = null;
                ShowControls();
            }
            return;
        }
        if (kb == null) return;
        foreach (var k in kb.allKeys)
        {
            if (!k.wasPressedThisFrame || k.keyCode == Key.Escape) continue;
            Keys.Bind(a, (int)k.keyCode, x => (int)Keys.Get(x), (x, v) => Keys.Set(x, (Key)v));
            rebinding = null;
            ShowControls();
            return;
        }
    }

    void CloseSettings()
    {
        PlayerPrefs.Save();
        settingsBack();
    }

    // name on the left, a slider where the arrows and the value go: a groove in the felt, filled with the accent, an ivory
    // knob with its edge; touch or drag anywhere on it, 5% steps, the percentage on the right; a click sound when let go
    void SliderRow(Transform parent, float y, string name, float value, Action<float> set)
    {
        const float W = 400, X = 250;
        var accent = Worlds.ThemeOf(0).accent;
        Label(parent, name, 38, Cream, new Vector2(-500, y), new Vector2(460, 60), TextAnchor.MiddleLeft, true, true, TitleFont);
        var groove = Box(parent, new Color(0, 0, 0, 0.35f), new Vector2(X, y), new Vector2(W + 16, 24), round);
        groove.GetComponent<Image>().pixelsPerUnitMultiplier = 2.4f; // rounded ends, not a blob
        var fill = Box(groove, accent, Vector2.zero, Vector2.zero, round);
        fill.GetComponent<Image>().pixelsPerUnitMultiplier = 2.8f;
        var knob = Box(groove, Cream, Vector2.zero, Vector2.one * 46, circle);
        var edge = knob.gameObject.AddComponent<Shadow>();
        edge.useGraphicAlpha = false;
        edge.effectColor = Color.Lerp(Cream, Color.black, 0.45f);
        edge.effectDistance = new Vector2(0, -UiPress.Edge);
        var pct = Label(parent, "", 32, Cream, new Vector2(X + W / 2 + 80, y), new Vector2(110, 50), bold: true, shadow: true);
        void Show(float v)
        {
            fill.anchorMin = new Vector2(0, 0);
            fill.anchorMax = new Vector2(v, 1);
            fill.offsetMin = new Vector2(4, 4);
            fill.offsetMax = new Vector2(v > 0 ? 0 : 4, -4);
            knob.anchorMin = knob.anchorMax = new Vector2(v, 0.5f);
            knob.anchoredPosition = Vector2.zero;
            pct.text = $"{Mathf.RoundToInt(v * 100)}%";
        }
        Show(value);
        var hit = Box(parent, Color.clear, new Vector2(X, y), new Vector2(W + 70, 76), null).GetComponent<Image>();
        hit.raycastTarget = true;
        Action<PointerEventData> at = d =>
        {
            float v = Mathf.Round(Mathf.Clamp01(Local(groove, d).x / W + 0.5f) * 20) / 20;
            value = v;
            set(v);
            Show(v);
        };
        On(hit.gameObject, EventTriggerType.PointerDown, at);
        On(hit.gameObject, EventTriggerType.Drag, at);
        On(hit.gameObject, EventTriggerType.PointerUp, _ => Sfx.Play(Sfx.Kind.Click, 1));
        PadSlider(hit.gameObject, knob, () => value, v => { value = v; set(v); Show(v); });
    }

    // a one-line label made smaller (down to min) until it is at most `width` wide
    static Text Shrink(Text t, float width, int min)
    {
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        while (t.preferredWidth > width && t.fontSize > min) t.fontSize--;
        return t;
    }

    // a label that shrinks (down to min) instead of spilling out of its box
    static Text Fit(Text t, int min)
    {
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = min;
        t.resizeTextMaxSize = t.fontSize;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate; // too tall for one line = smaller, not two lines
        t.rectTransform.sizeDelta = new Vector2(t.rectTransform.sizeDelta.x, t.fontSize * 1.3f);
        return t;
    }

    // name on the left, value between two cue-ball arrows (change gets -1 / +1), then the page is rebuilt with the new value;
    // meter >= 0: the value is a row of ten balls, lit up to meter (0..1)
    void Row(Transform parent, float y, string name, string value, Action<int> change, float meter = -1)
    {
        Label(parent, name, 38, Cream, new Vector2(-500, y), new Vector2(460, 60), TextAnchor.MiddleLeft, true, true, TitleFont);
        CueArrow(parent, "‹", new Vector2(40, y), () => { change(-1); BuildSettings(); });
        if (meter < 0) Label(parent, value, 38, Cream, new Vector2(270, y), new Vector2(340, 60), bold: true, shadow: true);
        else
            for (int i = 0, lit = Mathf.RoundToInt(meter * 10); i < 10; i++)
            {
                var at = new Vector2(270 + (i - 4.5f) * 34, y);
                Box(parent, new Color(0, 0, 0, 0.3f), at + new Vector2(2, -3), Vector2.one * 30, circle); // shadow / empty slot on the felt
                if (i >= lit) continue;
                var ball = Box(parent, BallArt.ColorOf(i + 1), at, Vector2.one * 30, circle);
                Box(ball, White, Vector2.zero, Vector2.one * 13, circle);
            }
        CueArrow(parent, "›", new Vector2(500, y), () => { change(1); BuildSettings(); });
    }

    void CueArrow(Transform parent, string s, Vector2 pos, Action click)
    {
        var b = Btn(parent, s, Cream, Ink, pos, new Vector2(64, 64), click, circle);
        b.GetComponentInChildren<Text>().fontSize = 46;
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- level select ----------

    // levels open in order (Rules.Unlocked): locked balls stay dark, locked worlds can't be opened
    bool Open(int lv) => Worlds.IsSecret(lv) ? GameManager.SecretOpen(Worlds.WorldOf(lv)) : Rules.Unlocked(levels, lv, GameManager.Completed);

    bool WorldOpen(int w) => levels.Any(l => Worlds.WorldOf(l) == w && Open(l));

    // ---------- world select ----------

    const float MapBallScale = 1f, MapCardScale = 0.8f, MapCardMargin = 70;
    RectTransform mapCard; // holder of the world card, kept on the left edge of the screen (LateUpdate)

    // the world map on the menu table (WorldMap: parchment continents in relief, a pedestal per tournament in its world's
    // colors, the tour's flight arcs, gold as far as you got), one ball per tournament (Worlds.Theme) on its pedestal; locked
    // or future ones dark. The camera flies to the chosen one (WorldMap.CameraOn), which floats, and the prefab's world card
    // shows it on the left; a click on a ball (or the card) opens the world
    void ShowWorlds()
    {
        if (levels.Count == 0 || !view || !view.worlds || !view.worldCard) { ShowLevels(previewed); return; }
        Hide();
        screen = Page.Worlds;
        ShowTable(0);
        if (table == null) return;
        view.worlds.gameObject.SetActive(true);
        view.worldCard.gameObject.SetActive(false);
        foreach (var n in new[] { "Title", "Caption" }) // the card page's title: on the map it would cover the north
            if (view.worlds.Find(n) is { } title) title.gameObject.SetActive(false);
        int last = Worlds.WorldOf(levels.Max());
        int reached = Enumerable.Range(0, last + 1).LastOrDefault(WorldOpen);
        spawned.Add(WorldMap.Build(table.root, Worlds.ThemeOf(0).felt, reached));
        for (int w = 0; w < Worlds.Themes.Length; w++)
        {
            var pos = WorldMap.Pin(w) + Vector3.up * Ball.Radius * MapBallScale;
            var ball = LevelBuilder.SpawnBall(w + 1, pos, table.root).transform;
            spawned.Add(ball.gameObject);
            ball.localScale = Vector3.one * MapBallScale;
            ball.rotation = Facing(ball, Vector3.up, FeltUp);
            if (w > last || !WorldOpen(w))
            {
                foreach (var r in ball.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Dim(w + 1);
                continue;
            }
            pins[w] = ball;
            if (GameManager.WorldDone(w, GameManager.Crown)) CrownHull(ball);
        }
        int played = Worlds.WorldOf(previewed > 0 ? previewed : levels[0]);
        worldSel = -1;
        if (pins.Count > 0) SelectWorld(pins.ContainsKey(played) ? played : pins.Keys.Max());
    }

    // the prefab's world card (a fresh copy) for the chosen tournament: name, country, progress, its first level turning
    void SelectWorld(int w)
    {
        worldSel = w;
        if (mapCard) { spawned.Remove(mapCard.gameObject); Destroy(mapCard.gameObject); }
        ClearPreviews();
        var theme = Worlds.ThemeOf(w);
        var mine = levels.Where(l => Worlds.WorldOf(l) == w).ToList();
        mapCard = Rect(view.worlds, Vector2.zero, Vector2.one);
        mapCard.localScale = Vector3.one * MapCardScale;
        spawned.Add(mapCard.gameObject);
        var c = Instantiate(view.worldCard, mapCard);
        c.gameObject.SetActive(true);
        var rt = (RectTransform)c.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        if (c.frame) c.frame.color = theme.wood;
        if (c.felt) c.felt.color = theme.felt;
        if (c.number) c.number.text = (w + 1).ToString();
        if (c.title) c.title.text = Lang.T(theme.tournament).ToUpperInvariant();
        int done = mine.Count(GameManager.Completed), crowns = mine.Count(GameManager.Crown);
        if (c.progress) c.progress.text = $"{Lang.T(theme.country).ToUpperInvariant()}   ·   {done} / {mine.Count}" + (crowns > 0 ? $"   ·   {crowns} {Lang.T(crowns == 1 ? "corona" : "corone")}" : "");
        if (c.highlight) c.highlight.enabled = true;
        if (c.preview && mine.Count > 0)
        {
            LevelBuilder.SetTheme(theme); // the preview in its own world's colors (materials are cached by color)
            c.preview.texture = PiecePreview(Resources.Load<TextAsset>($"Levels/level{mine[0]:00}").text, w, theme.sky);
            LevelBuilder.SetTheme(Worlds.ThemeOf(0)); // back to the table's
        }
        if (c.dot)
        {
            // one dot per level: done, crowned, still to do
            c.dot.gameObject.SetActive(false);
            foreach (int l in mine)
            {
                var d = Instantiate(c.dot, c.dot.transform.parent);
                d.gameObject.SetActive(true);
                d.color = GameManager.Crown(l) ? c.dotCrown : GameManager.Completed(l) ? c.dotDone : c.dotTodo;
            }
        }
        if (c.button) c.button.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); OpenWorld(w); });
        pop = rt;
        popT = 0;
        popBall = null;
        LateUpdate();
    }

    // the world's levels, starting on the last level played there if it's open, otherwise its last open level
    void OpenWorld(int w)
    {
        int lv = Worlds.WorldOf(previewed) == w && Open(previewed) ? previewed : levels.LastOrDefault(l => Worlds.WorldOf(l) == w && Open(l));
        if (lv > 0) ShowLevels(lv);
    }

    // ---------- level select ----------

    public void ShowLevels(int select)
    {
        if (levels.Count == 0)
        {
            Hide();
            Label(Rect(root, Vector2.zero, Vector2.zero), "Nessun livello in Resources/Levels", 40, White, Vector2.zero, new Vector2(1400, 80));
            return;
        }
        if (!levels.Contains(select) && !Worlds.IsSecret(select) || !Open(select)) select = levels.Last(Open);
        selected = 0;
        BuildWorld(Worlds.WorldOf(select));
        Select(select);
    }

    // the world's table with its balls on the prefab's slots (an S by default), a line joining them in order
    void BuildWorld(int world)
    {
        Hide();
        screen = Page.Levels;
        var theme = Worlds.ThemeOf(world);
        ShowTable(world);
        if (!view) return;
        view.levels.gameObject.SetActive(true);
        if (view.popup) view.popup.gameObject.SetActive(false);
        if (view.worldCaption) view.worldCaption.text = string.Format(Lang.T(view.captionFormat), world + 1);
        if (view.worldTitle) view.worldTitle.text = Lang.T(theme.name).ToUpperInvariant();
        HardText();
        int maxWorld = Worlds.WorldOf(levels.Max());
        void Arrow(Button b, bool on, int w)
        {
            if (!b) return;
            b.gameObject.SetActive(on);
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); OpenWorld(w); });
        }
        Arrow(view.prevWorld, world > 0, world - 1);
        Arrow(view.nextWorld, world < maxWorld && WorldOpen(world + 1), world + 1);
        if (table == null) return;

        if (!lineMat) lineMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        lineMat.color = Color.Lerp(theme.felt, view.lineColor, view.lineMix);
        Vector3 prev = default;
        slotsUpright = Portrait;
        for (int b = 1; b <= Worlds.LevelsPerWorld && b <= view.levelSlots.Length; b++)
        {
            if (!view.levelSlots[b - 1]) continue;
            var pos = SlotPos(b);
            pos.y = Ball.Radius * view.ballScale;
            int lv = Worlds.Level(world, b);
            var ball = LevelBuilder.SpawnBall(b, pos, table.root).transform;
            spawned.Add(ball.gameObject);
            ball.localScale = Vector3.one * view.ballScale;
            ball.rotation = Facing(ball, Vector3.up, FeltUp); // number up, readable from the camera
            if (b > 1 && view.joinLine) Segment(prev, pos, lineMat);
            prev = pos;
            if (!levels.Contains(lv) || !Open(lv)) // missing or still locked: dark, not selectable
            {
                foreach (var r in ball.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Dim(b);
                continue;
            }
            icons[lv] = ball;
            if (GameManager.Crown(lv)) CrownHull(ball);
        }
        SecretBall(world);
        ReplayButton();
    }

    // flat strip on the felt between two balls
    void Segment(Vector3 a, Vector3 b, Material mat)
    {
        a.y = b.y = 0.004f;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        spawned.Add(go);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(table.root, false);
        go.transform.SetPositionAndRotation((a + b) / 2, Quaternion.LookRotation(b - a));
        go.transform.localScale = new Vector3(view.lineWidth, 0.008f, (b - a).magnitude);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    void ArrowButton(Transform parent, string s, Vector2 pos, Action click)
    {
        var b = Btn(parent, s, Glass, White, pos, new Vector2(80, 80), click, circle);
        b.GetComponentInChildren<Text>().fontSize = 56;
    }

    // the selected level gets the popup: the prefab's card above its ball with the level turning live, its name and record
    void Select(int lv)
    {
        if (lv == selected || !icons.TryGetValue(lv, out var ball)) return;
        selected = previewed = lv;
        ClearPreviews();
        if (!view.popup) return;
        view.popup.gameObject.SetActive(true);
        if (view.popupPreview) view.popupPreview.texture = PiecePreview(Resources.Load<TextAsset>($"Levels/level{lv:00}").text, 0);
        if (view.popupName) view.popupName.text = Worlds.IsSecret(lv) ? Lang.T("LIVELLO SEGRETO") : string.Format(Lang.T(view.nameFormat), Worlds.BallOf(lv));
        int shots = GameManager.Shots(lv), lives = GameManager.Lives(lv);
        var info = lives < 0 ? "Da completare" : $"Tiri: {shots}   ·   Vite: {lives}";
        if (!view.popupInfo && view.popupPreview) // the prefab's popup is only the preview: a line over its bottom edge
        {
            view.popupInfo = Label(view.popupPreview.transform, "", 30, Color.white, Vector2.zero, new Vector2(0, 44), shadow: true);
            var rt = view.popupInfo.rectTransform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(0, 8);
        }
        if (view.popupInfo) view.popupInfo.text = Lang.T(info);
        pop = view.popup;
        popT = 0;
        popBall = ball;
        LateUpdate();
    }

    // ---------- skins ----------

    void ShowSkins() => ShowSkin(BallArt.SelectedSkin);

    // the table turned upright (the prefab's skin camera), one cue ball per skin in rows and columns on it:
    // locked ones dark, the one in use with a gold ring; hover shows the name, a click on an open one uses it
    // the table is the online table skin (GameManager.TableSkin), its button switches it in place; the room stays world 1's
    void ShowSkin(int s)
    {
        Hide();
        screen = Page.Skins;
        int n = BallArt.Skins.Length;
        if (!view || !view.skins) return;
        ShowTable(0, GameManager.TableSkin, view.SkinTable(n, out skinShift)); // widened so every skin fits on the felt
        if (table == null) return;
        view.skins.gameObject.SetActive(true);
        if (view.tableSkinButton && view.tableSkinButton.GetComponentInChildren<Text>() is { } label)
            label.text = Lang.T("Tavolo: " + Worlds.Themes[GameManager.TableSkin].name);
        for (int i = 0; i < n; i++)
        {
            var ball = LevelBuilder.SpawnBall(0, view.SkinSpot(i, n, table.bounds.center), table.root).transform;
            spawned.Add(ball.gameObject);
            ball.localScale = Vector3.one * view.skinBallScale;
            var mat = BallArt.Unlocked(i) ? BallArt.CueMaterial(i) : Dim(-1 - i, BallArt.CueMaterial(i), 0.08f);
            foreach (var r in ball.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
            if (i == BallArt.SelectedSkin) CrownHull(ball);
            skinBalls[i] = ball;
        }
        SkinInfo(s);
        Wallet();
    }

    void SkinInfo(int s)
    {
        skinShown = s;
        if (view.skinName) view.skinName.text = Lang.T(BallArt.Skins[s].name).ToUpperInvariant();
        if (view.skinState) view.skinState.text = Lang.T(UnlockState(BallArt.Skins[s], BallArt.SelectedSkin == s));
    }

    static string UnlockState(BallArt.Unlockable u, bool inUse) =>
        inUse ? "IN USO" : u.Open ? "CLIC PER USARLA" : u.ForSale && GameManager.Coins >= u.n ? $"CLIC PER COMPRARLA: {u.n} monete (ne hai {GameManager.Coins})"
        : "BLOCCATA: " + u.Requirement;

    // ---------- cue skins ----------

    const float RackFov = 60;
    Transform rack;                              // the room's "CueRack" (LevelBuilder.Room): child k = cue skin k
    int cueShown;
    Text cueName, cueState, cueStats;
    float glideUntil;                            // the menu camera glides (not snaps) until then: to and from the rack

    // the room is the menu: the camera turns to the rack on the wall, the chosen cue slides out, a click uses an open one
    void ShowCues()
    {
        Hide();
        screen = Page.Cues;
        glideUntil = Time.unscaledTime + 1.5f;
        rack = table?.root ? table.root.Find("CueRack") : null;
        var full = Rect(root, Vector2.zero, Vector2.zero);
        var f = view && view.skinName ? view.skinName.font : null;
        Label(Corner(full, new Vector2(0, 1)), "STECCHE", 90, White, new Vector2(90, -110), new Vector2(1000, 110), TextAnchor.MiddleLeft, true, true, f);
        var side = Corner(full, new Vector2(0.5f, 0.5f)); // right of the rack, like the skin page
        cueName = Label(side, "", 64, White, new Vector2(330, 60), new Vector2(900, 80), TextAnchor.MiddleLeft, true, true, f);
        cueState = Label(side, "", 32, new Color(1f, 0.85f, 0.4f), new Vector2(330, 0), new Vector2(900, 50), TextAnchor.MiddleLeft, true, true,
            view && view.skinState ? view.skinState.font : null);
        cueStats = Label(side, "", 32, White, new Vector2(330, -50), new Vector2(900, 50), TextAnchor.MiddleLeft, true, true,
            view && view.skinState ? view.skinState.font : null);
        Outlined(Btn(side, "Indietro", Glass, White, new Vector2(460, -150), new Vector2(260, 70), LeaveCues, round).GetComponentInChildren<Text>());
        CueInfo(BallArt.SelectedCue);
        Wallet();
    }

    void CueInfo(int s)
    {
        cueShown = s;
        var k = BallArt.Cues[s];
        cueName.text = Lang.T(k.name).ToUpperInvariant();
        cueState.text = Lang.T(UnlockState(k, BallArt.SelectedCue == s));
        static string Pct(float x) => Mathf.RoundToInt(x * 100).ToString();
        cueStats.text = Lang.T($"Forza {Pct(k.power)}%   ·   Effetto {Pct(k.spin)}%   ·   Controllo {Pct(k.control)}%");
    }

    void LeaveCues()
    {
        glideUntil = Time.unscaledTime + 1.5f;
        ShowSkins();
    }

    // the rack cue under the mouse: its column on screen, one rack slot wide
    int HoveredCue()
    {
        var mouse = Pointer.current;
        if (!rack || mouse == null || EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return -1;
        Vector2 m = mouse.position.ReadValue();
        for (int i = 0; i < rack.childCount; i++)
        {
            var p = rack.GetChild(i).position;
            Vector2 c = cam.WorldToScreenPoint(p), top = cam.WorldToScreenPoint(p + Vector3.up * LevelBuilder.RackCueLength / 2),
                bottom = cam.WorldToScreenPoint(p - Vector3.up * LevelBuilder.RackCueLength / 2);
            float half = Mathf.Abs(((Vector2)cam.WorldToScreenPoint(p + rack.right * LevelBuilder.RackSpacing / 2) - c).x);
            if (m.y > bottom.y && m.y < top.y && Mathf.Abs(m.x - c.x) < half) return i;
        }
        return -1;
    }


    // ---------- multiplayer ----------

    // create or join; status = progress or error line
    public void ShowMultiplayer(string status)
    {
        Hide();
        var full = Rect(root, Vector2.zero, Vector2.zero);
        Box(full, new Color(0, 0, 0, 0.35f), Vector2.zero, Vector2.zero, null);
        var top = Corner(full, new Vector2(0, 1));
        Label(top, "M I N I P O O L", 26, new Color(1, 1, 1, 0.7f), new Vector2(90, -70), new Vector2(600, 40), TextAnchor.MiddleLeft, true, true);
        Label(top, "Multiplayer", 76, White, new Vector2(90, -135), new Vector2(1000, 90), TextAnchor.MiddleLeft, true, true);

        var center = Corner(full, new Vector2(0.5f, 0.5f));
        Btn(center, "Partita rapida", Worlds.ThemeOf(0).accent, Ink, new Vector2(0, 285), new Vector2(420, 92), () => onQuick?.Invoke(), round);
        Bar(center, new Vector2(0, 170), new Vector2(420, 92), 30,
            ("Crea minigolf", Worlds.ThemeOf(0).accent, Ink, () => onHost?.Invoke()),
            ("Crea biliardo (2 giocatori)", Worlds.ThemeOf(0).accent, Ink, () => onHostPool?.Invoke()),
            ("Crea palla 9 (2 giocatori)", Worlds.ThemeOf(0).accent, Ink, () => onHostNine?.Invoke()));
        Label(center, "oppure entra con un codice", 28, new Color(1, 1, 1, 0.7f), new Vector2(0, 75), new Vector2(800, 40), shadow: true);
        var code = Input(center, "CODICE", new Vector2(-70, -10), new Vector2(420, 92));
        Btn(center, "Entra", Glass, White, new Vector2(220, -10), new Vector2(120, 92), () => onJoin?.Invoke(code.text), round);
        code.onSubmit.AddListener(s => onJoin?.Invoke(s));
        if (status != null) Label(center, status, 30, White, new Vector2(0, -120), new Vector2(1200, 44), bold: true, shadow: true);
        Btn(center, "Indietro", Glass, White, new Vector2(0, -330), new Vector2(260, 80), ShowHome, round);
    }

    // start = null: the host can't start yet (8-ball needs exactly 2 players). option = the aim lines setting: the host clicks it to change it
    public void ShowLobby(string code, List<(int skin, Color color, string name)> players, bool host, Action start, Action leave, string mode,
        string option, Action changeOption)
    {
        Hide();
        var full = Rect(root, Vector2.zero, Vector2.zero);
        Box(full, new Color(0, 0, 0, 0.35f), Vector2.zero, Vector2.zero, null);
        var top = Corner(full, new Vector2(0, 1));
        Label(top, "M I N I P O O L", 26, new Color(1, 1, 1, 0.7f), new Vector2(90, -70), new Vector2(600, 40), TextAnchor.MiddleLeft, true, true);
        Label(top, "Partita · " + mode, 76, White, new Vector2(90, -135), new Vector2(1400, 90), TextAnchor.MiddleLeft, true, true);

        var center = Corner(full, new Vector2(0.5f, 0.5f));
        Label(center, "Codice partita", 28, new Color(1, 1, 1, 0.7f), new Vector2(0, 300), new Vector2(800, 40), shadow: true);
        var codeBox = Box(center, White, new Vector2(0, 220), new Vector2(520, 110));
        Label(codeBox, code, 72, Ink, Vector2.zero, new Vector2(520, 110), bold: true);
        Btn(center, "Copia", Glass, White, new Vector2(345, 220), new Vector2(140, 110), () => { GUIUtility.systemCopyBuffer = code; Toast("Codice copiato"); }, round);
        Label(center, host ? "Condividilo con gli amici: entrano da Multiplayer > Entra" : "In attesa che l'host inizi la partita…", 26,
            new Color(1, 1, 1, 0.7f), new Vector2(0, 140), new Vector2(1200, 40), shadow: true);

        // one card per player: their cue ball (with skin), name, color strip
        const float step = 200;
        for (int i = 0; i < players.Count; i++)
        {
            var (skin, color, name) = players[i];
            var card = Box(center, new Color(0, 0, 0, 0.35f), new Vector2((i - (players.Count - 1) / 2f) * step, -20), new Vector2(180, 210));
            Box(card, color, new Vector2(0, -95), new Vector2(180, 20));
            AddModel(Rect(card, new Vector2(0, 25), Vector2.one * 110), BallArt.CueMaterial(skin)).spin = true;
            Label(card, name, 22, White, new Vector2(0, -55), new Vector2(180, 30), bold: true);
        }

        if (host) Btn(center, option, Glass, White, new Vector2(0, -170), new Vector2(560, 64), changeOption, round);
        else Label(center, option, 28, White, new Vector2(0, -170), new Vector2(800, 44), bold: true, shadow: true);
        if (host && start != null) Btn(center, "Inizia", Worlds.ThemeOf(0).accent, Ink, new Vector2(150, -260), new Vector2(260, 84), start, round);
        Btn(center, "Esci", Glass, White, host ? new Vector2(-150, -260) : new Vector2(0, -260), new Vector2(260, 84), leave, round);
    }

    // in-match scoreboard, top right
    public void ShowMatchHud(string title, List<(Color color, string name, int score, bool finished)> players, string corner, string help)
    {
        Hide();
        var anchor = Corner(Rect(root, Vector2.zero, Vector2.zero), new Vector2(1, 1));
        float h = 90 + players.Count * 46;
        var panel = Box(anchor,new Color(0, 0, 0, 0.45f), new Vector2(-230, -30 - h / 2), new Vector2(400, h));
        Label(panel, title, 30, White, new Vector2(-170, h / 2 - 34), new Vector2(340, 40), TextAnchor.MiddleLeft, true);
        Label(panel, corner, 22, new Color(1, 1, 1, 0.6f), new Vector2(150, h / 2 - 34), new Vector2(120, 40), TextAnchor.MiddleRight);
        for (int i = 0; i < players.Count; i++)
        {
            var (color, name, score, finished) = players[i];
            float y = h / 2 - 84 - i * 46;
            Box(panel, color, new Vector2(-170, y), new Vector2(18, 18), circle);
            Label(panel, name + (finished ? "  ✓" : ""), 24, finished ? new Color(1, 1, 1, 0.6f) : White, new Vector2(-150, y), new Vector2(260, 36), TextAnchor.MiddleLeft);
            Label(panel, score.ToString(), 26, White, new Vector2(110, y), new Vector2(120, 36), TextAnchor.MiddleRight, true);
        }
        var bottom = Corner(Rect(root, Vector2.zero, Vector2.zero), new Vector2(0.5f, 0));
        Label(bottom, help, 22,
            new Color(1, 1, 1, 0.7f), new Vector2(0, 30), new Vector2(1600, 36), shadow: true);
    }

    // between rounds: one card per field piece with a live 3D preview (the piece built far away, a camera circling it into a texture),
    // scattered over the screen in a random order (same `seed` = same layout, so it doesn't reshuffle when the screen is rebuilt)
    public void ShowPiecePicker(List<(string name, string text)> pieces, int seed, Action<int> pick)
    {
        Hide();
        var full = Rect(root, Vector2.zero, Vector2.zero);
        Box(full, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var center = Corner(full, new Vector2(0.5f, 0.5f));
        Label(center, "Scegli un pezzo di campo da attaccare al tavolo", 44, White, new Vector2(0, 470), new Vector2(1600, 60), bold: true, shadow: true);

        int n = pieces.Count, cols = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(n * 1.8f))), rows = (n + cols - 1) / cols;
        float cellW = 1760f / cols, cellH = 820f / Mathf.Max(rows, 1);
        var card = new Vector2(Mathf.Min(320, cellW - 30), Mathf.Min(260, cellH - 30));
        var rng = new System.Random(seed);
        var slots = Enumerable.Range(0, cols * rows).OrderBy(_ => rng.Next()).ToList();
        for (int i = 0; i < n; i++)
        {
            int k = i, slot = slots[i];
            var jitter = new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f);
            var pos = new Vector2((slot % cols - (cols - 1) / 2f) * cellW + jitter.x * (cellW - card.x),
                                  -30 - (slot / cols - (rows - 1) / 2f) * cellH + jitter.y * (cellH - card.y));
            var b = Btn(center, "", White, Ink, pos, card, () => pick(k), round);
            b.transform.localRotation = Quaternion.Euler(0, 0, ((float)rng.NextDouble() - 0.5f) * 10);
            var img = Rect(b.transform, new Vector2(0, 18), card - new Vector2(20, 56)).gameObject.AddComponent<RawImage>();
            img.texture = PiecePreview(pieces[i].text, i);
            img.raycastTarget = false;
            Label(b.transform, pieces[i].name, 26, Ink, new Vector2(0, -card.y / 2 + 22), new Vector2(card.x, 36), bold: true);
        }
    }

    void ClearPreviews()
    {
        foreach (var o in previewStuff) if (o) Destroy(o);
        previewStuff.Clear();
        previewCams.Clear();
    }

    // piece previews: built 300 units apart far from the table; cameras circle them in Update, everything goes away in Hide
    readonly List<(Camera cam, Bounds b)> previewCams = new();
    readonly List<UnityEngine.Object> previewStuff = new();

    Texture PiecePreview(string text, int i, Color? background = null)
    {
        var lv = LevelBuilder.Build(text, "PiecePreview");
        var offset = new Vector3(2000 + i * 300, 0, 2000);
        lv.root.position = offset;
        var b = lv.bounds;
        b.center += offset;
        var rt = new RenderTexture(512, 400, 24) { antiAliasing = 2 };
        var c = new GameObject("PiecePreviewCam").AddComponent<Camera>();
        c.targetTexture = rt;
        c.fieldOfView = 35;
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = background ?? new Color(0.12f, 0.13f, 0.16f);
        c.farClipPlane = 200;
        previewCams.Add((c, b));
        previewStuff.Add(lv.root.gameObject);
        previewStuff.Add(c.gameObject);
        previewStuff.Add(rt);
        return rt;
    }

    // while placing a piece / the pocket: what to do (top left), an optional "Salta" button, the controls at the bottom
    public void ShowBuildHud(string line, string help, Action done, Action rotate = null)
    {
        Hide();
        var full = Rect(root, Vector2.zero, Vector2.zero);
        Label(Corner(full, new Vector2(0, 1)), line, 36, White, new Vector2(60, -60), new Vector2(1200, 50), TextAnchor.MiddleLeft, true, true);
        if (done != null) Btn(Corner(full, new Vector2(1, 1)), "Salta", Glass, White, new Vector2(-160, -70), new Vector2(220, 80), done, round);
        if (rotate != null) Btn(Corner(full, new Vector2(1, 1)), "Ruota", Glass, White, new Vector2(-160, -170), new Vector2(220, 80), rotate, round);
        Label(Corner(full, new Vector2(0.5f, 0)), help, 22, new Color(1, 1, 1, 0.7f), new Vector2(0, 30), new Vector2(1600, 36), shadow: true);
    }

    // short message in the top center, fades by itself
    public void Toast(string text)
    {
        toasts.SetAsLastSibling();
        var t = Label(Corner(toasts, new Vector2(0.5f, 1)), text, 34, White, new Vector2(0, -90 - toasts.childCount * 50), new Vector2(1400, 50), bold: true, shadow: true);
        Destroy(t.transform.parent.gameObject, 3);
    }

    public void ShowStandings(string title, string subtitle, List<(Color color, string name, int roundPoints, int score, float time)> rows, Action menu)
    {
        Hide();
        var dimmer = Box(root, new Color(0, 0, 0, 0.45f), Vector2.zero, Vector2.zero, null);
        float w = 820, h = 260 + rows.Count * 64 + (menu != null ? 110 : 0);
        var card = Box(dimmer, White, Vector2.zero, new Vector2(w, h));
        pop = card;
        popT = 0;
        Label(card, title, 52, Ink, new Vector2(0, h / 2 - 70), new Vector2(w, 70), bold: true);
        Label(card, subtitle, 26, Grey, new Vector2(0, h / 2 - 120), new Vector2(w, 40));
        for (int i = 0; i < rows.Count; i++)
        {
            var (color, name, roundPoints, score, time) = rows[i];
            float y = h / 2 - 190 - i * 64;
            Box(card, Soft, new Vector2(0, y), new Vector2(w - 80, 54));
            Box(card, color, new Vector2(-w / 2 + 70, y), new Vector2(20, 20), circle);
            Label(card, $"{i + 1}. {name}", 28, Ink, new Vector2(-w / 2 + 95, y), new Vector2(380, 54), TextAnchor.MiddleLeft, true);
            Label(card, float.IsNaN(time) ? "" : roundPoints > 0 ? $"+{roundPoints}  ·  " + (time < 0 ? "ultimo" : $"{(int)time / 60}:{(int)time % 60:00}") : "non finito", 24, Grey, new Vector2(110, y), new Vector2(220, 54));
            Label(card, score.ToString(), 32, Ink, new Vector2(w / 2 - 100, y), new Vector2(100, 54), TextAnchor.MiddleRight, true);
        }
        if (menu != null) Btn(card, "Menu", Worlds.ThemeOf(0).accent, Ink, new Vector2(0, -h / 2 + 70), new Vector2(260, 80), menu, round);
    }

    // name = true: a level name (letters, digits, spaces, - and _, up to 24); otherwise a relay code
    InputField Input(Transform parent, string placeholder, Vector2 pos, Vector2 size, bool name = false)
    {
        if (name)
        {
            var f0 = Input(parent, placeholder, pos, size);
            f0.characterLimit = 24;
            f0.textComponent.fontSize = 34;
            f0.onValidateInput = (_, _, c) => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '\0';
            return f0;
        }
        var rt = Box(parent, White, pos, size);
        rt.GetComponent<Image>().raycastTarget = true;
        var ph = Label(rt, placeholder, 34, new Color(0, 0, 0, 0.3f), Vector2.zero, size, bold: true);
        var text = Label(rt, "", 44, Ink, Vector2.zero, size, bold: true);
        text.supportRichText = false;
        var f = rt.gameObject.AddComponent<InputField>();
        f.textComponent = text;
        f.placeholder = ph;
        f.characterLimit = 10;
        f.onValidateInput = (_, _, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0'; // relay codes: letters and digits
        return f;
    }

    // ---------- results ----------

    // note: lines like "Corona conquistata!" / unlocked skins, empty for none
    public void ShowResults(int level, int next, int shots, int par, int attempts, int lives, float seconds, string note)
    {
        Hide();
        var theme = Worlds.ThemeOf(Worlds.WorldOf(level));
        var dimmer = Box(root, new Color(0, 0, 0, 0.45f), Vector2.zero, Vector2.zero, null);
        const float w = 900, h = 640;
        var card = TablePanel(dimmer, new Vector2(0, -20), new Vector2(w, h), theme);
        pop = (RectTransform)card.parent;
        popT = 0;

        // the level's ball rests on the top rail
        var ball = Rect(pop, new Vector2(0, h / 2), Vector2.one * 150);
        AddModel(ball, BallArt.Material(Worlds.BallOf(level))).spin = true;
        if (Rules.Crown(shots, par)) CrownOutline(ball);
        Plaque(card, "IN BUCA!", new Vector2(0, 170), theme, 52);

        var stats = new[]
        {
            (par > 0 ? $"Tiri (corona: {par})" : "Tiri", shots.ToString()), ("Vite usate", lives.ToString()), ("Tentativi", attempts.ToString()),
            ("Tempo", $"{(int)seconds / 60}:{(int)seconds % 60:00}"),
        };
        for (int i = 0; i < stats.Length; i++)
        {
            var x = (i - (stats.Length - 1) / 2f) * 190f;
            Box(card, lives > 0 && i == 1 ? theme.darkWood : theme.cushion, new Vector2(x, 20), new Vector2(176, 140));
            Label(card, stats[i].Item2, 56, lives > 0 && i == 1 ? theme.accent : Cream, new Vector2(x, 42), new Vector2(176, 80), bold: true, shadow: true, f: TitleFont);
            Fit(Label(card, stats[i].Item1, 21, new Color(Cream.r, Cream.g, Cream.b, 0.8f), new Vector2(x, -20), new Vector2(160, 36)), 14);
        }

        if (!string.IsNullOrEmpty(note)) Label(card, note, 26, theme.accent, new Vector2(0, -122), new Vector2(w, 60), bold: true, shadow: true);

        // the house leaves, the cue ball plays again, the next level's ball goes on
        var buttons = new List<(string, int, Action)> { ("Menu", -1, () => onMenu?.Invoke()), ("Rigioca", 0, () => onPlay?.Invoke(level)) };
        if (next > 0) buttons.Add((Worlds.WorldOf(next) != Worlds.WorldOf(level) ? "Torneo dopo" : "Prossimo", Worlds.BallOf(next), () => onPlay?.Invoke(next)));
        for (int i = 0; i < buttons.Count; i++)
            BallBtn(card, buttons[i].Item1, buttons[i].Item2, new Vector2((i - (buttons.Count - 1) / 2f) * 250, -200), new Vector2(230, 76), buttons[i].Item3);
        Wallet();
        SaveReplayButton(pop, h);
    }

    static readonly Dictionary<Vector2Int, RenderTexture> panelTex = new(); // one per table shape, drawn again at each use

    // a small pool table as a panel: the game's real table (LevelBuilder, the current world's colors) with six pockets, built
    // far away, filmed once from straight above into a texture and thrown away; ~60 canvas units a tile, the long side odd so
    // the middle pockets sit in the middle. Returns the felt (place children from its center).
    RectTransform TablePanel(Transform parent, Vector2 pos, Vector2 size, Worlds.Theme t)
    {
        bool wide = size.x >= size.y;
        int cols = Mathf.Max(5, Mathf.RoundToInt(size.x / 60f)), rows = Mathf.Max(5, Mathf.RoundToInt(size.y / 60f));
        if (wide) cols |= 1; else rows |= 1;
        float tile = Mathf.Min(size.x / cols, size.y / rows);
        size = new Vector2(cols, rows) * tile;
        var frame = Rect(parent, pos, size);
        Box(frame, new Color(0, 0, 0, 0.45f), new Vector2(0, -14), size * 0.97f, round); // shadow on whatever is under it
        var img = Rect(frame, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.texture = PanelTable(cols, rows);
        return Rect(frame, Vector2.zero, size - Vector2.one * tile * 2);
    }

    static RenderTexture PanelTable(int cols, int rows)
    {
        var key = new Vector2Int(cols, rows);
        if (!panelTex.TryGetValue(key, out var rt) || !rt)
            panelTex[key] = rt = new RenderTexture(cols * 48, rows * 48, 24) { antiAliasing = 4 };
        // rails all around, pockets in the corners and halfway along the long sides
        bool wide = cols >= rows;
        var lines = new string[rows];
        for (int z = 0; z < rows; z++)
        {
            var row = new char[cols];
            for (int x = 0; x < cols; x++)
            {
                bool edgeX = x == 0 || x == cols - 1, edgeZ = z == 0 || z == rows - 1;
                bool pocket = (edgeX && edgeZ) || (wide ? edgeZ && x == cols / 2 : edgeX && z == rows / 2);
                row[x] = pocket ? 'O' : edgeX || edgeZ ? '#' : '.';
            }
            lines[z] = new string(row);
        }
        var lv = LevelBuilder.Build(string.Join("\n", lines), "PanelTable");
        var away = new Vector3(-4000, 0, 4000);
        lv.root.position = away;
        var cam = new GameObject("PanelTableCam").AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(away + new Vector3((cols - 1) / 2f, 20, (rows - 1) / 2f), Quaternion.Euler(90, 0, 0));
        cam.orthographic = true;
        cam.orthographicSize = rows / 2f;
        cam.nearClipPlane = 1;
        cam.farClipPlane = 40;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = null;
        DestroyImmediate(cam.gameObject);
        DestroyImmediate(lv.root.gameObject);
        return rt;
    }

    void Diamond(Transform parent, Vector2 at) => Box(parent, Cream, at, new Vector2(11, 11), null).localRotation = Quaternion.Euler(0, 0, 45);

    // a title on a dark wood plaque with an accent border, sized to its text
    Text Plaque(Transform parent, string s, Vector2 pos, Worlds.Theme t, int size = 46)
    {
        float h = size * 1.6f;
        var l = Label(parent, s, size, Cream, pos, new Vector2(10, h), bold: true, shadow: true, f: TitleFont);
        float w = l.preferredWidth + 80;
        Box(parent, t.accent, pos, new Vector2(w + 8, h + 8)).SetSiblingIndex(l.transform.GetSiblingIndex());
        Box(parent, t.darkWood, pos, new Vector2(w, h)).SetSiblingIndex(l.transform.GetSiblingIndex());
        return l;
    }

    // an ivory button with pool ball n (0 = the equipped cue ball; -1 = a house: back to the menu) on its left
    Button BallBtn(Transform parent, string s, int n, Vector2 pos, Vector2 size, Action click)
    {
        var b = Btn(parent, s, Cream, Ink, pos, size, click, round);
        var text = b.GetComponentInChildren<Text>().rectTransform;
        float d = size.y - 14;
        var at = new Vector2(-size.x / 2 + d / 2 + 10, 0);
        if (n >= 0) Box(b.transform, new Color(0, 0, 0, 0.25f), at + new Vector2(3, -5), Vector2.one * d * 0.9f, circle); // the ball's shadow on the button
        if (n < 0) Box(b.transform, Ink, at, Vector2.one * d * 0.8f, Icon("home")).GetComponent<Image>().type = Image.Type.Simple;
        else BallFeel(b, AddModel(Rect(b.transform, at, Vector2.one * d), BallArt.Material(n)));
        text.anchoredPosition = new Vector2(d / 2, 0); // the label centered in what's left
        return b;
    }

    // a button's 3D ball: grows and rolls a bit under the mouse, a full roll when pressed
    static void BallFeel(Button b, Model m)
    {
        var feel = b.GetComponent<UiPress>();
        feel.hover = on => { m.grow = on ? 1.14f : 1; if (on) m.Kick(420); };
        feel.press = () => m.Kick(1100);
    }

    // a row of equal buttons centered on pos, laid out by uGUI (HorizontalLayoutGroup): one more button needs no new coordinates
    Button[] Bar(Transform parent, Vector2 pos, Vector2 size, float gap, params (string label, Color bg, Color fg, Action click)[] items)
    {
        var row = Rect(parent, pos, new Vector2(items.Length * (size.x + gap) - gap, size.y));
        var g = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        g.spacing = gap;
        g.childAlignment = TextAnchor.MiddleCenter;
        g.childControlWidth = g.childControlHeight = g.childForceExpandWidth = g.childForceExpandHeight = false; // Btn sets the size
        var buttons = new Button[items.Length];
        for (int i = 0; i < items.Length; i++)
            buttons[i] = Btn(row, items[i].label, items[i].bg, items[i].fg, Vector2.zero, size, items[i].click, corner);
        return buttons;
    }

    // ---------- per frame ----------

    void Update()
    {
        UpdateTouchMode();
        UpdatePad();
        MenuLayout();
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < previewCams.Count; i++)
        {
            var (c, b) = previewCams[i];
            var rot = Quaternion.Euler(50, Time.unscaledTime * 25 + i * 47, 0);
            c.transform.SetPositionAndRotation(b.center - rot * Vector3.forward * (Mathf.Max(b.size.x, b.size.z) * 1.6f + 3), rot);
        }
        foreach (var (w, t) in pins) // on their pedestals; the chosen one floats
            Grow(t, w == worldSel, MapBallScale, WorldMap.Pin(w).y + (w == worldSel ? 0.08f + 0.06f * Mathf.Sin(Time.unscaledTime * 3) : 0));
        foreach (var (lv, t) in icons) Grow(t, lv == selected, view.ballScale * (Worlds.IsSecret(lv) ? SecretScale : 1));
        foreach (var (k, t) in skinBalls) Grow(t, k == skinShown, view.skinBallScale);
        if (rack) // the chosen cue slides out of the rack toward the room, the equipped one a little less, the rest back
            for (int i = 0; i < rack.childCount; i++)
            {
                var c = rack.GetChild(i);
                float to = screen != Page.Cues ? 0 : i == cueShown ? 0.6f : i == BallArt.SelectedCue ? 0.25f : 0;
                c.localPosition = new Vector3(c.localPosition.x, c.localPosition.y, Mathf.Lerp(c.localPosition.z, LevelBuilder.RackOut + to, 1 - Mathf.Exp(-14 * dt)));
            }
        if (pop)
        {
            popT = Mathf.Min(1, popT + dt * 3.5f);
            float t = popT - 1, back = 1 + 2.7f * t * t * t + 1.7f * t * t; // ease-out-back
            pop.localScale = Vector3.one * Mathf.LerpUnclamped(0.85f, 1, back);
        }
        if (hint)
        {
            hintT = Mathf.Min(1, hintT + dt * 3f);
            float t = hintT - 1, back = 1 + 2.7f * t * t * t + 1.7f * t * t;
            hint.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1, back); // pops up from the bottom edge
        }

        var kb = Keyboard.current;
        if (screen == Page.Intro)
        {
            introT += dt;
            if (table != null) PoolPhysics.Simulate(table, Mathf.Min(dt, 0.05f));
            bool skip = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                        || GamepadInput.Submit || GamepadInput.Cancel || GamepadInput.Start;
            if (introT > IntroSwap || skip)
            {
                glideUntil = Time.unscaledTime + 3; // from close to the felt back out over the map
                ShowWorlds();
            }
            return;
        }
        // keyboard arrows / Enter / Esc, and the pad: d-pad or left stick, A, B (Start too, outside a match)
        var step = GamepadInput.Step;
        bool padOwn = OwnNav && !GamepadInput.Claimed;
        int move = (kb != null && kb.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (kb != null && kb.leftArrowKey.wasPressedThisFrame ? 1 : 0) + (padOwn ? step.x : 0);
        bool enter = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || (padOwn && GamepadInput.Submit);
        bool esc = (kb != null && kb.escapeKey.wasPressedThisFrame) || (!GamepadInput.Claimed && (GamepadInput.Cancel || GamepadInput.Start && screen != Page.Pause));
        var padUp = padOwn ? new Vector2Int(0, step.y) : Vector2Int.zero; // up / down between the 3D items
        if (screen == Page.Home)
        {
            int dy = (kb != null && kb.downArrowKey.wasPressedThisFrame ? 1 : 0) - (kb != null && kb.upArrowKey.wasPressedThisFrame ? 1 : 0) - (padOwn ? step.y : 0);
            if (dy != 0) HomeSelect((homeSel + dy + homeActions.Length) % homeActions.Length);
            else if (enter) { Sfx.Play(Sfx.Kind.Click, 1); homeActions[homeSel](); }
        }
        else if (screen == Page.Levels)
        {
            int hover = Hovered(icons);
            if (hover > 0)
            {
                // a finger: the first tap shows the preview, a tap on the same ball plays (the mouse hovered it already)
                if (Pressed() && hover == selected) { Sfx.Play(Sfx.Kind.Click, 1); onPlay?.Invoke(hover); return; }
                Select(hover);
            }
            int i = levels.IndexOf(Worlds.IsSecret(selected) ? levels.LastOrDefault(l => Worlds.WorldOf(l) == Worlds.WorldOf(selected)) : selected); // the secret: after its world's last
            if (move != 0 && i + move >= 0 && i + move < levels.Count && Open(levels[i + move]))
            {
                int lv = levels[i + move];
                if (Worlds.WorldOf(lv) != Worlds.WorldOf(selected)) { BuildWorld(Worlds.WorldOf(lv)); selected = 0; }
                Select(lv);
            }
            if (PadStep(icons, selected, padUp) is var near && near != selected) Select(near);
            if (padOwn && GamepadInput.Down(UnityEngine.InputSystem.LowLevel.GamepadButton.North) && view.hardButton && view.hardButton.gameObject.activeInHierarchy) view.hardButton.onClick.Invoke(); // Y = mode
            if (enter) onPlay?.Invoke(selected);
            else if (esc) ShowWorlds();
        }
        else if (screen == Page.Worlds)
        {
            int hover = Hovered(pins);
            if (hover >= 0)
            {
                if (Pressed() && hover == worldSel) { Sfx.Play(Sfx.Kind.Click, 1); OpenWorld(hover); return; }
                if (hover != worldSel) SelectWorld(hover);
            }
            var open = pins.Keys.OrderBy(w => w).ToList();
            int k = open.IndexOf(worldSel);
            if (move != 0 && k + move >= 0 && k + move < open.Count) SelectWorld(open[k + move]);
            else if (PadStep(pins, worldSel, padUp) is var near && near != worldSel) SelectWorld(near);
            if (enter && k >= 0) OpenWorld(worldSel);
            else if (esc) ShowHome();
        }
        else if (screen == Page.Skins)
        {
            int hover = Hovered(skinBalls), n = BallArt.Skins.Length;
            if (hover >= 0 && hover != skinShown) SkinInfo(hover);
            bool click = hover >= 0 && Pressed();
            int near = PadStep(skinBalls, skinShown, padUp);
            if (padOwn && GamepadInput.Down(UnityEngine.InputSystem.LowLevel.GamepadButton.West) && view.tableSkinButton) view.tableSkinButton.onClick.Invoke(); // X = table skin
            else if (padOwn && GamepadInput.Down(UnityEngine.InputSystem.LowLevel.GamepadButton.North) && cuesButton) cuesButton.onClick.Invoke(); // Y = cues
            else if (move != 0) SkinInfo((skinShown + move + n) % n);
            else if (near != skinShown) SkinInfo(near);
            else if ((enter || click) && (BallArt.Unlocked(skinShown) || BallArt.Skins[skinShown].Buy()) && BallArt.SelectedSkin != skinShown)
            {
                Sfx.Play(Sfx.Kind.Click, 1);
                BallArt.SelectedSkin = skinShown;
                ShowSkin(skinShown); // the gold ring moves (and a bought one lights up)
            }
            else if (esc) ShowHome();
        }
        else if (screen == Page.Cues)
        {
            int hover = HoveredCue(), n = BallArt.Cues.Length;
            if (hover >= 0 && hover != cueShown) CueInfo(hover);
            bool click = hover >= 0 && Pressed();
            if (move != 0) CueInfo((cueShown + move + n) % n);
            else if ((enter || click) && BallArt.CueUnlocked(cueShown) && BallArt.SelectedCue != cueShown)
            {
                Sfx.Play(Sfx.Kind.Click, 1);
                BallArt.SelectedCue = cueShown;
                CueInfo(cueShown);
            }
            else if ((enter || click) && BallArt.Cues[cueShown].Buy())
            {
                Sfx.Play(Sfx.Kind.Click, 1);
                BallArt.SelectedCue = cueShown;
                if (rack && rack.GetChild(cueShown) is { } bought) BallArt.PaintCue(bought.gameObject, cueShown); // no longer dark
                CueInfo(cueShown);
            }
            else if (esc) LeaveCues();
        }
        else if (screen is Page.MyLevels or Page.Community && esc) myLevelsBack?.Invoke();
        else if (screen == Page.Profile && esc) profileBack?.Invoke();
        else if (screen == Page.Controls) ControlsInput(kb, esc);
        else if (screen == Page.Pads && !esc) PadsUpdate();
        else if (screen == Page.Pads && esc)
        {
            escFrame = Time.frameCount;
            ClosePads();
        }
        else if (screen == Page.Settings && esc)
        {
            escFrame = Time.frameCount;
            CloseSettings();
        }
    }

    static bool Pressed() => Pointer.current is { } p && p.press.wasPressedThisFrame;

    // the chosen ball eases to hoverScale × its size, the others back; it rests on `floor` (the felt by default)
    void Grow(Transform t, bool chosen, float size, float floor = 0)
    {
        if (!t) return;
        float s = Mathf.Lerp(t.localScale.x, (chosen ? view.hoverScale : 1f) * size, 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime));
        t.localScale = Vector3.one * s;
        t.position = new Vector3(t.position.x, floor + Ball.Radius * s, t.position.z);
    }

    // the key of the ball under the mouse (screen distance to its center, a bit more than its radius), -1 for none
    int Hovered(Dictionary<int, Transform> balls)
    {
        var mouse = Pointer.current; // mouse or finger
        if (mouse == null || EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return -1;
        Vector2 m = mouse.position.ReadValue();
        foreach (var (key, t) in balls)
        {
            if (!t) continue;
            Vector2 c = cam.WorldToScreenPoint(t.position), edge = cam.WorldToScreenPoint(t.position + cam.transform.up * Ball.Radius * t.localScale.x);
            if ((m - c).magnitude < (edge - c).magnitude * 1.3f) return key;
        }
        return -1;
    }

    // after the camera moved: keep each 3D ball on its UI slot, at the slot's size, number toward the camera
    void LateUpdate()
    {
        float k = ModelDistance / PlaneDistance, s = root.lossyScale.x;
        float dt = Time.unscaledDeltaTime;
        for (int i = models.Count - 1; i >= 0; i--)
        {
            var m = models[i];
            if (!m.t) { models.RemoveAt(i); continue; }
            if (!m.slot) { Destroy(m.t.gameObject); models.RemoveAt(i); continue; } // its button went away without Hide
            bool shown = m.slot.gameObject.activeInHierarchy;
            if (m.t.gameObject.activeSelf != shown) m.t.gameObject.SetActive(shown);
            if (!shown) continue;
            // spring toward the nearest whole turn: the number always ends up in front again
            float rest = Mathf.Round(m.roll / 360) * 360;
            m.rollV += (-(m.roll - rest) * 160 - m.rollV * 16) * dt;
            m.roll += m.rollV * dt;
            m.scale = Mathf.Lerp(m.scale, m.grow, 1 - Mathf.Exp(-14 * dt));
            var p = root.InverseTransformPoint(m.slot.position); // canvas units, origin at the screen center
            m.t.localPosition = new Vector3(p.x * s, p.y * s, PlaneDistance) * k;
            m.t.localScale = Vector3.one * (m.slot.rect.height * m.slot.lossyScale.y * k * m.scale);
            m.t.localRotation = Quaternion.AngleAxis(m.roll, Vector3.right) * (m.spin ? Quaternion.AngleAxis(Time.unscaledTime * 70, Vector3.up) : Quaternion.identity) * m.face;
        }
        if (pop && popBall && pop.parent is RectTransform layer)
        {
            // card above the ball, or under it when it doesn't fit above; kept inside the screen (card anchored and pivoted on its center)
            var r = Vector3.forward * Ball.Radius * popBall.localScale.x;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, cam.WorldToScreenPoint(popBall.position + r), cam, out var top);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, cam.WorldToScreenPoint(popBall.position - r), cam, out var bottom);
            var half = pop.sizeDelta / 2;
            var lim = layer.rect.size / 2 - half - Vector2.one * 20;
            bool above = top.y + half.y + view.popupGap <= lim.y;
            float y = above ? top.y + half.y + view.popupGap : bottom.y - half.y - view.popupGap;
            pop.anchoredPosition = new Vector2(Mathf.Clamp(top.x, -lim.x, lim.x), Mathf.Clamp(y, -lim.y, lim.y));
            if (pop.Find("Pointer") is RectTransform pointer) // toward the ball: bottom edge when above, top edge when under
            {
                pointer.anchorMin = pointer.anchorMax = new Vector2(0.5f, above ? 0 : 1);
                pointer.anchoredPosition = Vector2.zero;
            }
        }
        if (mapCard && mapCard.parent is RectTransform panel && pop) // the world card on the left edge (upright: at the bottom), the camera keeps the cities beside it
            mapCard.anchoredPosition = Portrait ? new Vector2(0, -panel.rect.height / 2 + MapCardMargin + pop.rect.height * MapCardScale / 2)
                : new Vector2(-panel.rect.width / 2 + MapCardMargin + pop.rect.width * MapCardScale / 2, 0);
        if (marker && view && ItemLabel(homeSel) is { } item)
        {
            // the home's cue ball rolls on the felt to the left of the chosen item's text
            var label = item.rectTransform;
            var ray = cam.ScreenPointToRay(RectTransformUtility.WorldToScreenPoint(cam, label.TransformPoint(new Vector3(label.rect.xMin - view.markerGap, label.rect.center.y, 0))));
            if (new Plane(Vector3.up, new Vector3(0, Ball.Radius, 0)).Raycast(ray, out float d))
            {
                var target = ray.GetPoint(d);
                var next = markerSnap ? target : Vector3.Lerp(marker.position, target, 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime));
                var move = next - marker.position;
                if (move.sqrMagnitude > 1e-8f) marker.rotation = Quaternion.AngleAxis(move.magnitude / Ball.Radius * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, move)) * marker.rotation;
                marker.position = next;
                markerSnap = false;
            }
        }
    }

    // ---------- building blocks ----------

    static Material outlineMat;

    static Material CrownMat()
    {
        if (!outlineMat)
        {
            outlineMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = CrownGold };
            outlineMat.SetFloat("_Cull", (float)CullMode.Front);
        }
        return outlineMat;
    }

    // crown on a ball on the table: the same inverted hull, as a child of the ball
    static void CrownHull(Transform ball)
    {
        // Visual places in world space: center on the ball, size from its world diameter (the ball may be scaled)
        float d = ball.GetComponentInChildren<Renderer>().bounds.size.y;
        var go = LevelBuilder.Visual("Crown", PrimitiveType.Sphere, ball.position, Vector3.one * d * 1.18f, Quaternion.identity, Color.white, ball, "Ball"); // thick: reads from the menu camera
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = CrownMat();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    // crown: flat gold outline around a ball's slot (inverted hull: a bigger copy showing only its back faces, unlit, no glow)
    void CrownOutline(RectTransform ballSlot)
    {
        AddModel(Rect(ballSlot, Vector2.zero, Vector2.one * ballSlot.rect.height * 1.12f), CrownMat()); // child: grows with the ball
    }

    Model AddModel(RectTransform slot, Material mat)
    {
        var go = LevelBuilder.Visual("UIBall", PrimitiveType.Sphere, Vector3.zero, Vector3.one, Quaternion.identity, Color.white, null, "Ball");
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        var m = new Model { slot = slot, t = go.transform, face = Facing(go.transform, Vector3.back, Vector3.up) };
        m.t.SetParent(cam.transform, false);
        models.Add(m);
        LateUpdate();
        return m;
    }

    // rotation that turns the ball's first number disc (texture u = 0.25, v = 0.5) toward `toward`, its top toward `upDir`
    static Quaternion Facing(Transform holder, Vector3 toward, Vector3 upDir)
    {
        var mf = holder.GetComponentInChildren<MeshFilter>();
        var mesh = mf ? mf.sharedMesh : null;
        // shortcut: needs a readable Ball mesh (BallModelImport sets it); otherwise the number may face away
        if (!mesh || !mesh.isReadable) return Quaternion.identity;
        var uv = mesh.uv;
        var v = mesh.vertices;
        Vector3 At(Vector2 target)
        {
            int best = 0;
            for (int i = 1; i < uv.Length; i++)
                if ((uv[i] - target).sqrMagnitude < (uv[best] - target).sqrMagnitude) best = i;
            return holder.InverseTransformPoint(mf.transform.TransformPoint(v[best])) - holder.InverseTransformPoint(mf.transform.TransformPoint(mesh.bounds.center));
        }
        var n = At(new Vector2(0.25f, 0.5f));
        var up = At(new Vector2(0.25f, 0.62f)) - n;
        return Quaternion.LookRotation(toward, upDir) * Quaternion.Inverse(Quaternion.LookRotation(n, up));
    }

    // darkened ball for levels that don't exist yet
    Material Dim(int n) => Dim(n, BallArt.Material(n));

    Material Dim(int key, Material src, float shade = 0.3f)
    {
        if (!dim.TryGetValue(key, out var m) || !m) dim[key] = m = new Material(src) { color = new Color(shade, shade, shade) };
        return m;
    }

    // size zero = stretch over the whole parent
    RectTransform Rect(Transform parent, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject("ui", typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        if (size == Vector2.zero) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.sizeDelta = Vector2.zero; }
        else { rt.anchoredPosition = pos; rt.sizeDelta = size; }
        return rt;
    }

    // zero-size anchor point at a screen corner/edge (0..1), children are placed relative to it
    RectTransform Corner(Transform parent, Vector2 anchor)
    {
        var rt = Rect(parent, Vector2.zero, Vector2.one);
        rt.anchorMin = rt.anchorMax = anchor;
        return rt;
    }

    RectTransform Box(Transform parent, Color c, Vector2 pos, Vector2 size, Sprite sprite)
    {
        var rt = Rect(parent, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        if (sprite) { img.sprite = sprite; img.type = sprite == circle ? Image.Type.Simple : Image.Type.Sliced; }
        return rt;
    }

    RectTransform Box(Transform parent, Color c, Vector2 pos, Vector2 size) => Box(parent, c, pos, size, corner);

    Text Label(Transform parent, string s, int size, Color c, Vector2 pos, Vector2 box, TextAnchor align = TextAnchor.MiddleCenter, bool bold = false, bool shadow = false, Font f = null)
    {
        var rt = Rect(parent, pos, box);
        if (align == TextAnchor.MiddleLeft) rt.pivot = new Vector2(0, 0.5f); // pos = left edge
        rt.anchoredPosition = pos;
        var t = rt.gameObject.AddComponent<Text>();
        t.font = f ? f : font;
        t.text = Lang.T(s);
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        if (shadow) Outlined(t);
        return t;
    }

    // black outline: the text reads on any background (room, felt, wallpaper)
    static void Outlined(Text t)
    {
        if (t.GetComponent<UnityEngine.UI.Outline>()) return;
        var o = t.gameObject.AddComponent<UnityEngine.UI.Outline>();
        o.effectColor = new Color(0, 0, 0, 0.9f);
        o.effectDistance = new Vector2(2.5f, -2.5f);
    }

    Button Btn(Transform parent, string s, Color bg, Color fg, Vector2 pos, Vector2 size, Action click, Sprite sprite)
    {
        var rt = Box(parent, bg, pos, size, sprite);
        var img = rt.GetComponent<Image>();
        img.raycastTarget = true;
        var b = rt.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = colors.selectedColor = new Color(0.92f, 0.92f, 0.92f); // hover brightens to the full color
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.75f, 0.75f, 0.75f);
        colors.fadeDuration = 0.08f;
        b.colors = colors;
        b.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); click(); });
        Label(rt, s, 30, fg, Vector2.zero, size, bold: true);
        if (bg.a > 0.05f)
        {
            // the thick edge under it: the button is a slab, not a sticker (see-through ones get a dark lip)
            var edge = rt.gameObject.AddComponent<Shadow>();
            edge.useGraphicAlpha = false;
            edge.effectColor = bg.a > 0.9f ? Color.Lerp(bg, Color.black, 0.45f) : new Color(0, 0, 0, 0.35f);
        }
        rt.gameObject.AddComponent<UiPress>();
        return b;
    }

    static Sprite RoundedSprite(int size, int r)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(r - (x + 0.5f), x + 0.5f - (size - r), 0);
            float dy = Mathf.Max(r - (y + 0.5f), y + 0.5f - (size - r), 0);
            float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
    }
}
