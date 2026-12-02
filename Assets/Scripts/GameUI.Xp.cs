using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The PC in the room is a Windows XP desktop (built once on its canvas, MenuView.pcScreen's parent): wallpaper, one icon per app,
// taskbar with start button, start menu and clock. Every PC page (multiplayer + lobby, friends, players online, community) is an
// app in one XP window; the page itself goes in the window (pcScreen) and shared XP widgets (XpShell, XpTaskCard, XpGroup,
// XpBtn, XpList) give every app a classic, clean Windows XP Luna look.
public partial class GameUI
{
    static readonly Color XpWin = new(0.925f, 0.914f, 0.847f), XpFace = new(0.97f, 0.96f, 0.94f), XpEdge = new(0, 0.235f, 0.455f),
        XpField = new(0.498f, 0.616f, 0.725f), XpHover = new(0.19f, 0.42f, 0.77f),
        XpBlueText = new(0f, 0.2f, 0.6f), XpBarBg = new(0.96f, 0.957f, 0.933f), XpRule = new(0.675f, 0.659f, 0.6f),
        XpGroupBg = new(0.969f, 0.965f, 0.941f), XpGroupBorder = new(0.816f, 0.808f, 0.761f),
        XpPaneTop = new(0.482f, 0.635f, 0.906f), XpPaneBot = new(0.388f, 0.459f, 0.839f),
        XpCardHeadTop = Color.white, XpCardHeadBot = new(0.776f, 0.827f, 0.969f), XpCardBody = new(0.839f, 0.875f, 0.969f),
        XpRowAlt = new(0.953f, 0.969f, 0.992f), XpBalloonBg = new(1f, 1f, 0.882f);
    static readonly string[] XpNames = { "Biliardo Online", "Amici", "Giocatori online", "Community" };
    static readonly Dictionary<string, Sprite> xpGrads = new();

    enum XpBtnStyle { Normal, Primary, Blue, Gold }

    RectTransform xpWindow, xpTask, xpStart, xpTitleIcon, xpTaskIcon;
    Text xpTitle, xpTaskName, xpClock;
    Font xpFont;

    void XpOpen(int app)
    {
        if (app == 0) ShowMultiplayer(null);
        else if (app == 1) ShowFriends();
        else if (app == 2) ShowOnlinePlayers("");
        else onCommunity?.Invoke();
    }

    /// <summary>The PC with no window open: just the desktop (Esc goes home, as on every PC page).</summary>
    void ShowDesktop()
    {
        ++socialRequest; // a friends / online list still loading doesn't open its window again
        Hide();
        OnPc(-1);
        screen = Page.Social;
    }

    // the window shows app `app` (-1 = none): title and icon in its bar and on the taskbar
    void XpShow(int app)
    {
        if (!xpWindow) return;
        if (xpStart) xpStart.gameObject.SetActive(false);
        if (app < 0) return;
        xpTitle.text = xpTaskName.text = Lang.T(XpNames[app]);
        foreach (var slot in new[] { xpTitleIcon, xpTaskIcon })
        {
            foreach (Transform c in slot) Destroy(c.gameObject);
            Glyph(slot, app);
        }
    }

    // window and taskbar button only while a page is on the PC; the clock
    void XpUpdate()
    {
        if (!xpWindow) return;
        bool open = view.pcScreen.childCount > 0;
        xpWindow.gameObject.SetActive(open);
        xpTask.gameObject.SetActive(open);
        xpClock.text = DateTime.Now.ToString("HH:mm");
    }

    // ---------- the desktop, once ----------

    void BuildXp()
    {
        if (!view || !view.pcScreen) return;
        var canvas = (RectTransform)view.pcScreen.parent; // 1920 x 1080
        if (view.pcTabs is { Length: > 0 } && view.pcTabs[0]) view.pcTabs[0].transform.parent.gameObject.SetActive(false); // the old tab bar: the taskbar does its job
        xpFont = Font.CreateDynamicFontFromOSFont(new[] { "Tahoma", "Segoe UI", "Arial" }, 32);

        // wallpaper: sky, two green hills, clouds
        var desk = Rect(canvas, Vector2.zero, Vector2.zero);
        desk.name = "XpDesktop";
        desk.SetSiblingIndex(1); // over Back
        desk.gameObject.AddComponent<RectMask2D>(); // the hills stay on the monitor
        Grad(desk, Vector2.zero, Vector2.zero, new Color(0.13f, 0.38f, 0.85f), new Color(0.42f, 0.66f, 0.95f), new Color(0.78f, 0.89f, 1f));
        Box(desk, new Color(1, 1, 1, 0.5f), new Vector2(420, 330), new Vector2(560, 120), circle);
        Box(desk, new Color(1, 1, 1, 0.4f), new Vector2(600, 300), new Vector2(420, 90), circle);
        Box(desk, new Color(1, 1, 1, 0.35f), new Vector2(-380, 410), new Vector2(380, 80), circle);
        Box(desk, new Color(0.2f, 0.55f, 0.15f), new Vector2(-700, -560), new Vector2(2600, 760), circle);
        Box(desk, new Color(0.33f, 0.68f, 0.2f), new Vector2(350, -640), new Vector2(3400, 900), circle);

        // one icon per app, in a column on the left
        for (int i = 0; i < XpNames.Length; i++)
        {
            int app = i;
            var icon = Box(desk, Color.clear, new Vector2(-850, 400 - i * 190), new Vector2(170, 170), null);
            icon.GetComponent<Image>().raycastTarget = true;
            var b = icon.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = colors.selectedColor = new Color(0.19f, 0.42f, 0.77f, 0.5f);
            colors.pressedColor = new Color(0.12f, 0.3f, 0.62f, 0.65f);
            colors.normalColor = Color.clear;
            b.colors = colors;
            b.targetGraphic = icon.GetComponent<Image>();
            b.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); XpOpen(app); });
            Glyph(Rect(icon, new Vector2(0, 25), new Vector2(100, 100)), i);
            var t = Label(icon, XpNames[i], 24, Color.white, new Vector2(0, -58), new Vector2(170, 40), shadow: true, f: xpFont);
            t.GetComponent<UnityEngine.UI.Outline>().effectDistance = new Vector2(2, -2);
        }

        // the window: blue frame, glossy title bar (icon, title, _ and X), beige client area with the page (pcScreen) in it
        xpWindow = Box(canvas, new Color(0, 0.33f, 0.89f), new Vector2(0, 29), new Vector2(1800, 1002), sharp);
        xpWindow.name = "XpWindow";
        XpBorder(xpWindow.GetComponent<Image>(), new Color(0, 0.19f, 0.56f));
        Grad(xpWindow, new Vector2(0, 473), new Vector2(1788, 56), new Color(0.24f, 0.56f, 1f), new Color(0, 0.33f, 0.89f), new Color(0, 0.28f, 0.8f));
        Box(xpWindow, new Color(0.55f, 0.78f, 1f, 0.65f), new Vector2(0, 500), new Vector2(1788, 2), null);
        xpTitleIcon = Rect(xpWindow, new Vector2(-866, 473), new Vector2(40, 40));
        xpTitle = Label(xpWindow, "", 30, Color.white, new Vector2(-836, 473), new Vector2(1200, 50), TextAnchor.MiddleLeft, true, f: xpFont);
        XpCaption(xpWindow, "_", new Color(0.24f, 0.56f, 1f), new Color(0.08f, 0.35f, 0.84f), new Vector2(784, 473));
        XpCaption(xpWindow, "X", new Color(0.95f, 0.44f, 0.31f), new Color(0.76f, 0.19f, 0.1f), new Vector2(836, 473));
        Box(xpWindow, XpWin, new Vector2(0, -25), new Vector2(1788, 940), null);
        var s = view.pcScreen;
        const float k = 0.85f; // pages are made for ~1080 high
        s.anchorMin = s.anchorMax = s.pivot = new Vector2(0.5f, 0.5f);
        s.localScale = Vector3.one * k;
        s.sizeDelta = new Vector2(1788, 940) / k;
        s.anchoredPosition = new Vector2(0, 4);
        if (!s.GetComponent<RectMask2D>()) s.gameObject.AddComponent<RectMask2D>();
        xpWindow.SetSiblingIndex(desk.GetSiblingIndex() + 1);
        s.SetSiblingIndex(xpWindow.GetSiblingIndex() + 1);

        // taskbar: start, the open app, the clock
        var bar = Grad(canvas, new Vector2(0, -512), new Vector2(1920, 56), new Color(0.24f, 0.52f, 0.95f), new Color(0.14f, 0.37f, 0.86f), new Color(0.1f, 0.3f, 0.78f));
        var start = Grad(bar, new Vector2(-865, 0), new Vector2(190, 56), new Color(0.35f, 0.72f, 0.3f), new Color(0.22f, 0.56f, 0.2f), new Color(0.16f, 0.45f, 0.15f));
        start.GetComponent<Image>().raycastTarget = true;
        start.gameObject.AddComponent<Button>().onClick.AddListener(() =>
        {
            Sfx.Play(Sfx.Kind.Click, 1);
            xpStart.gameObject.SetActive(!xpStart.gameObject.activeSelf);
        });
        Color[] flag = { new(0.95f, 0.3f, 0.1f), new(0.4f, 0.8f, 0.2f), new(0.1f, 0.5f, 0.95f), new(1f, 0.8f, 0.1f) };
        for (int i = 0; i < 4; i++) Box(start, flag[i], new Vector2(-62 + i % 2 * 15, 7 - i / 2 * 15), new Vector2(13, 13), null);
        var st = Label(start, "start", 34, Color.white, new Vector2(-38, 0), new Vector2(130, 56), TextAnchor.MiddleLeft, true, true, xpFont);
        st.fontStyle = FontStyle.BoldAndItalic;
        xpTask = Box(bar, new Color(0.2f, 0.46f, 0.92f), new Vector2(-600, 0), new Vector2(320, 44), sharp);
        xpTask.GetComponent<Image>().raycastTarget = true;
        xpTask.gameObject.AddComponent<Button>().onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); ShowDesktop(); });
        XpBorder(xpTask.GetComponent<Image>(), new Color(0.08f, 0.24f, 0.65f));
        xpTaskIcon = Rect(xpTask, new Vector2(-135, 0), new Vector2(32, 32));
        xpTaskName = Label(xpTask, "", 24, Color.white, new Vector2(-110, 0), new Vector2(260, 44), TextAnchor.MiddleLeft, f: xpFont);
        var tray = Grad(bar, new Vector2(885, 0), new Vector2(150, 56), new Color(0.11f, 0.62f, 0.95f), new Color(0.06f, 0.51f, 0.9f));
        xpClock = Label(tray, "", 26, Color.white, Vector2.zero, new Vector2(150, 56), f: xpFont);

        // start menu: header, the apps, "Spegni computer" (= back to the room)
        xpStart = Box(canvas, Color.white, new Vector2(-700, -184), new Vector2(520, 600), null);
        xpStart.name = "XpStart";
        XpBorder(xpStart.GetComponent<Image>(), new Color(0, 0.25f, 0.72f));
        Grad(xpStart, new Vector2(0, 255), new Vector2(520, 90), new Color(0.24f, 0.56f, 1f), new Color(0, 0.33f, 0.89f), new Color(0, 0.28f, 0.8f));
        var avatar = Box(xpStart, new Color(1f, 0.8f, 0.3f), new Vector2(-210, 255), new Vector2(64, 64), sharp);
        XpBorder(avatar.GetComponent<Image>(), Color.white);
        Label(xpStart, "MiniPool", 32, Color.white, new Vector2(-165, 255), new Vector2(340, 60), TextAnchor.MiddleLeft, true, true, xpFont);
        for (int i = 0; i < XpNames.Length; i++)
        {
            int app = i;
            XpMenuItem(xpStart, XpNames[i], new Vector2(0, 160 - i * 80), () => XpOpen(app), r => Glyph(r, app));
        }
        var foot = Grad(xpStart, new Vector2(0, -262), new Vector2(520, 76), new Color(0.24f, 0.52f, 0.95f), new Color(0.1f, 0.3f, 0.78f));
        var off = Box(foot, new Color(0.88f, 0.3f, 0.18f), new Vector2(20, 0), new Vector2(44, 44), sharp); // the power symbol
        Box(off, Color.white, Vector2.zero, new Vector2(26, 26), circle);
        Box(off, new Color(0.88f, 0.3f, 0.18f), Vector2.zero, new Vector2(18, 18), circle);
        Box(off, new Color(0.88f, 0.3f, 0.18f), new Vector2(0, 10), new Vector2(10, 14), null);
        Box(off, Color.white, new Vector2(0, 8), new Vector2(4, 14), null);
        var offBtn = Rect(foot, new Vector2(120, 0), new Vector2(260, 60)).gameObject.AddComponent<Image>();
        offBtn.color = Color.clear;
        offBtn.gameObject.AddComponent<Button>().onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); ShowHome(); });
        Label(foot, "Spegni computer", 24, Color.white, new Vector2(52, 0), new Vector2(200, 60), TextAnchor.MiddleLeft, f: xpFont);
        xpStart.gameObject.SetActive(false);
        xpWindow.gameObject.SetActive(false);
        xpTask.gameObject.SetActive(false);
    }

    // cached vertical gradient sprite (top first) so XP windows / bars don't leak Texture2Ds on redraw
    static Sprite GradSprite(Color[] stops)
    {
        var key = string.Join("|", Array.ConvertAll(stops, c => ColorUtility.ToHtmlStringRGBA(c)));
        if (xpGrads.TryGetValue(key, out var sp) && sp) return sp;
        const int h = 64;
        var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
        {
            float s = (1 - y / (h - 1f)) * (stops.Length - 1);
            int i = Mathf.Min((int)s, stops.Length - 2);
            tex.SetPixel(0, y, Color.Lerp(stops[i], stops[i + 1], s - i));
        }
        tex.Apply();
        return xpGrads[key] = Sprite.Create(tex, new UnityEngine.Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f));
    }

    RectTransform Grad(Transform parent, Vector2 pos, Vector2 size, params Color[] stops)
    {
        var rt = XpRawBox(parent, Color.white, pos, size, null);
        rt.GetComponent<Image>().sprite = GradSprite(stops);
        return rt;
    }

    // a title bar button: _ = minimize, X = close; both leave to the desktop
    void XpCaption(Transform bar, string s, Color top, Color bot, Vector2 pos)
    {
        var b = Grad(bar, pos, new Vector2(44, 44), top, bot);
        var img = b.GetComponent<Image>();
        img.raycastTarget = true;
        XpBorder(img, Color.white);
        var btn = b.gameObject.AddComponent<Button>();
        var colors = btn.colors;
        colors.normalColor = new Color(0.95f, 0.95f, 0.95f);
        colors.highlightedColor = colors.selectedColor = Color.white;
        colors.pressedColor = new Color(0.75f, 0.75f, 0.75f);
        btn.colors = colors;
        btn.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); ShowDesktop(); });
        XpRawLabel(b, s, 28, Color.white, new Vector2(0, s == "_" ? 6 : 0), new Vector2(44, 44), bold: true);
    }

    // a start menu row: icon + name, blue under the mouse
    void XpMenuItem(Transform menu, string s, Vector2 pos, Action click, Action<RectTransform> icon)
    {
        var row = Box(menu, Color.white, pos, new Vector2(500, 72), null);
        var img = row.GetComponent<Image>();
        img.raycastTarget = true;
        var b = row.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = colors.selectedColor = XpHover;
        b.colors = colors;
        b.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); click(); });
        icon(Rect(row, new Vector2(-210, 0), new Vector2(56, 56)));
        Label(row, s, 28, Color.black, new Vector2(-165, 0), new Vector2(380, 60), TextAnchor.MiddleLeft, f: xpFont);
    }

    // an app's icon drawn in a square slot: 0 the 8-ball, 1 two buddies, 2 the globe, 3 a yellow folder
    void Glyph(RectTransform slot, int app)
    {
        var g = Rect(slot, Vector2.zero, new Vector2(100, 100));
        g.localScale = Vector3.one * slot.rect.width / 100;
        switch (app)
        {
            case 0:
                XpRawBox(g, new Color(0.08f, 0.08f, 0.1f), Vector2.zero, new Vector2(96, 96), circle);
                XpRawBox(g, Color.white, new Vector2(-6, 8), new Vector2(44, 44), circle);
                XpRawLabel(g, "8", 32, Color.black, new Vector2(-6, 8), new Vector2(44, 44), bold: true, f: font);
                break;
            case 1:
                foreach (var (x, c) in new[] { (-18f, new Color(0.25f, 0.7f, 0.2f)), (18f, new Color(0.15f, 0.45f, 0.95f)) })
                {
                    XpRawBox(g, c, new Vector2(x, -22), new Vector2(54, 56), circle);
                    XpRawBox(g, c, new Vector2(x, 22), new Vector2(38, 38), circle);
                }
                break;
            case 2:
                XpRawBox(g, new Color(0.15f, 0.45f, 0.9f), Vector2.zero, new Vector2(96, 96), circle);
                XpRawBox(g, new Color(0.3f, 0.75f, 0.25f), new Vector2(-14, 14), new Vector2(46, 34), circle);
                XpRawBox(g, new Color(0.3f, 0.75f, 0.25f), new Vector2(18, -20), new Vector2(36, 40), circle);
                XpRawBox(g, new Color(1, 1, 1, 0.35f), new Vector2(-20, 26), new Vector2(24, 14), circle);
                break;
            default:
                XpRawBox(g, new Color(0.85f, 0.65f, 0.15f), new Vector2(-24, 30), new Vector2(40, 18), sharp);
                XpRawBox(g, new Color(0.9f, 0.72f, 0.2f), new Vector2(0, 0), new Vector2(92, 66), sharp);
                XpRawBox(g, new Color(1f, 0.85f, 0.4f), new Vector2(0, -8), new Vector2(92, 50), sharp);
                break;
        }
    }

    // ---------- XP app building blocks (used inside view.pcScreen without XpBox/XpText overrides) ----------

    RectTransform XpRawBox(Transform parent, Color c, Vector2 pos, Vector2 size, Sprite sprite = null)
    {
        var rt = Rect(parent, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        if (sprite) { img.sprite = sprite; img.type = sprite == circle ? Image.Type.Simple : Image.Type.Sliced; }
        return rt;
    }

    Text XpRawLabel(Transform parent, string s, int size, Color c, Vector2 pos, Vector2 box, TextAnchor align = TextAnchor.MiddleCenter, bool bold = false, Font f = null)
    {
        var rt = Rect(parent, pos, box);
        if (align == TextAnchor.MiddleLeft) rt.pivot = new Vector2(0, 0.5f);
        else if (align == TextAnchor.MiddleRight) rt.pivot = new Vector2(1, 0.5f);
        rt.anchoredPosition = pos;
        var t = rt.gameObject.AddComponent<Text>();
        t.font = f ? f : xpFont ? xpFont : font;
        t.text = Lang.T(s);
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    // stretches a child between anchor offsets inside its parent
    static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
    }

    /// <summary>Classic Windows XP app frame inside pcScreen: top toolbar, bottom status bar, blue left task pane and right content area.</summary>
    void XpShell(string statusLeft, string statusRight, out RectTransform toolbar, out RectTransform pane, out RectTransform content, float paneWidth = 430)
    {
        const float ToolH = 68, StatusH = 44;
        var full = Rect(root, Vector2.zero, Vector2.zero);
        XpRawBox(full, XpWin, Vector2.zero, Vector2.zero);

        toolbar = XpRawBox(full, XpBarBg, Vector2.zero, Vector2.zero);
        Stretch(toolbar, new Vector2(0, 1), Vector2.one, new Vector2(0, -ToolH), Vector2.zero);
        var toolRule = XpRawBox(toolbar, XpRule, Vector2.zero, Vector2.zero);
        Stretch(toolRule, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2));

        var status = XpRawBox(full, XpWin, Vector2.zero, Vector2.zero);
        Stretch(status, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, StatusH));
        var stRule = XpRawBox(status, XpRule, Vector2.zero, Vector2.zero);
        Stretch(stRule, new Vector2(0, 1), Vector2.one, new Vector2(0, -2), Vector2.zero);
        var stLeft = XpRawLabel(status, statusLeft ?? "", 20, Color.black, new Vector2(20, 0), new Vector2(1400, StatusH - 4), TextAnchor.MiddleLeft);
        stLeft.rectTransform.anchorMin = stLeft.rectTransform.anchorMax = new Vector2(0, 0.5f);
        if (!string.IsNullOrEmpty(statusRight))
        {
            var div = XpRawBox(status, XpRule, new Vector2(-360, 0), new Vector2(2, 26));
            div.anchorMin = div.anchorMax = new Vector2(1, 0.5f);
            var stRight = XpRawLabel(status, statusRight, 20, Grey, new Vector2(-20, 0), new Vector2(320, StatusH - 4), TextAnchor.MiddleRight);
            stRight.rectTransform.anchorMin = stRight.rectTransform.anchorMax = new Vector2(1, 0.5f);
        }

        pane = Grad(full, Vector2.zero, Vector2.zero, XpPaneTop, XpPaneBot);
        Stretch(pane, Vector2.zero, new Vector2(0, 1), new Vector2(0, StatusH), new Vector2(paneWidth, -ToolH));
        var paneRule = XpRawBox(pane, new Color(0.28f, 0.36f, 0.72f), Vector2.zero, Vector2.zero);
        Stretch(paneRule, new Vector2(1, 0), Vector2.one, new Vector2(-2, 0), Vector2.zero);

        var body = Rect(full, Vector2.zero, Vector2.zero);
        Stretch(body, Vector2.zero, Vector2.one, new Vector2(paneWidth, StatusH), new Vector2(0, -ToolH));
        content = Corner(body, new Vector2(0.5f, 0.5f));
    }

    // XP Explorer task card inside the blue left pane (y = distance from top of pane, positive down)
    RectTransform XpTaskCard(Transform pane, string title, float yTop, float height, float width = 390)
    {
        const float HeadH = 44;
        var card = XpRawBox(pane, XpCardBody, Vector2.zero, new Vector2(width, height), sharp);
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 1);
        card.pivot = new Vector2(0.5f, 1);
        card.anchoredPosition = new Vector2(0, -yTop);
        XpBorder(card.GetComponent<Image>(), Color.white);

        var head = Grad(card, Vector2.zero, Vector2.zero, XpCardHeadTop, XpCardHeadBot);
        Stretch(head, new Vector2(0, 1), Vector2.one, Vector2.zero, new Vector2(0, -HeadH));
        var headLine = XpRawBox(head, new Color(0.68f, 0.75f, 0.92f), Vector2.zero, Vector2.zero);
        Stretch(headLine, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2));
        XpRawLabel(head, title, 22, XpBlueText, new Vector2(-width / 2 + 16, 0), new Vector2(width - 54, HeadH), TextAnchor.MiddleLeft, true);
        var chev = XpRawBox(head, Color.white, new Vector2(width / 2 - 22, 0), new Vector2(24, 24), circle);
        XpBorder(chev.GetComponent<Image>(), new Color(0.55f, 0.67f, 0.9f));
        XpRawLabel(chev, "«", 18, XpBlueText, new Vector2(0, 1), new Vector2(24, 24), bold: true);

        var inner = Rect(card, Vector2.zero, Vector2.zero);
        Stretch(inner, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -HeadH));
        return Corner(inner, new Vector2(0.5f, 0.5f));
    }

    // XP GroupBox inside the right content area
    RectTransform XpGroup(Transform parent, string title, Vector2 pos, Vector2 size)
    {
        var box = XpRawBox(parent, XpGroupBg, pos, size, sharp);
        XpBorder(box.GetComponent<Image>(), XpGroupBorder);
        var titleW = Mathf.Min(size.x - 40, Mathf.Max(220, title.Length * 15 + 36));
        var hdr = XpRawBox(box, XpGroupBg, new Vector2(-size.x / 2 + 24 + titleW / 2, size.y / 2), new Vector2(titleW, 30));
        XpRawLabel(hdr, title, 22, XpBlueText, new Vector2(-titleW / 2 + 8, 0), new Vector2(titleW - 16, 30), TextAnchor.MiddleLeft, true);
        return box;
    }

    // XP recessed white ListView with column header bar
    RectTransform XpListView(Transform parent, Vector2 pos, Vector2 size, params (string title, float xOffset, float width, TextAnchor align)[] cols)
    {
        const float HeadH = 48;
        var box = XpRawBox(parent, Color.white, pos, size, sharp);
        XpBorder(box.GetComponent<Image>(), XpField);
        var head = Grad(box, Vector2.zero, Vector2.zero, new Color(0.95f, 0.94f, 0.9f), new Color(0.87f, 0.85f, 0.79f));
        Stretch(head, new Vector2(0, 1), Vector2.one, Vector2.zero, new Vector2(0, -HeadH));
        var rule = XpRawBox(head, XpRule, Vector2.zero, Vector2.zero);
        Stretch(rule, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2));
        for (int i = 0; i < cols.Length; i++)
        {
            var (title, xOff, w, align) = cols[i];
            XpRawLabel(head, title, 21, Color.black, new Vector2(xOff, 0), new Vector2(w, HeadH), align, true);
            if (i > 0) XpRawBox(head, XpRule, new Vector2(xOff - 16, 0), new Vector2(2, 28));
        }
        var body = Rect(box, Vector2.zero, Vector2.zero);
        Stretch(body, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -HeadH));
        return Corner(body, new Vector2(0.5f, 0.5f));
    }

    // XP Luna beveled gradient button
    Button XpBtn(Transform parent, string s, Vector2 pos, Vector2 size, Action click, XpBtnStyle style = XpBtnStyle.Normal, int fontSize = 23)
    {
        var (top, mid, bot, border, fg) = style switch
        {
            XpBtnStyle.Primary => (new Color(0.39f, 0.77f, 0.34f), new Color(0.24f, 0.61f, 0.24f), new Color(0.16f, 0.48f, 0.16f), new Color(0.1f, 0.33f, 0.1f), Color.white),
            XpBtnStyle.Blue => (new Color(0.35f, 0.55f, 0.9f), new Color(0.19f, 0.42f, 0.77f), new Color(0.13f, 0.32f, 0.65f), XpEdge, Color.white),
            XpBtnStyle.Gold => (new Color(1f, 0.89f, 0.55f), new Color(0.95f, 0.74f, 0.24f), new Color(0.84f, 0.59f, 0.12f), new Color(0.48f, 0.32f, 0.03f), Color.black),
            _ => (Color.white, new Color(0.94f, 0.93f, 0.89f), new Color(0.84f, 0.85f, 0.88f), XpEdge, Color.black),
        };
        var rt = Grad(parent, pos, size, top, mid, bot);
        var img = rt.GetComponent<Image>();
        img.raycastTarget = true;
        XpBorder(img, border);
        var b = rt.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = new Color(0.95f, 0.95f, 0.95f);
        colors.highlightedColor = colors.selectedColor = Color.white;
        colors.pressedColor = new Color(0.8f, 0.82f, 0.86f);
        colors.fadeDuration = 0.06f;
        b.colors = colors;
        b.onClick.AddListener(() => { Sfx.Play(Sfx.Kind.Click, 1); click(); });
        var label = XpRawLabel(rt, s, fontSize, fg, Vector2.zero, size - new Vector2(14, 6), bold: style != XpBtnStyle.Normal);
        Fit(label, 14);
        return b;
    }

    // XP toolbar button anchored relative to left (x >= 0) or right (x < 0) of the toolbar
    Button XpToolBtn(Transform toolbar, string s, float x, float width, Action click, XpBtnStyle style = XpBtnStyle.Normal)
    {
        var b = XpBtn(toolbar, s, new Vector2(x, 0), new Vector2(width, 46), click, style, 21);
        var rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(x >= 0 ? 0 : 1, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0);
        return b;
    }

    // XP yellow notification / status balloon
    void XpBalloon(Transform parent, string text, Vector2 pos, Vector2 size)
    {
        var box = XpRawBox(parent, XpBalloonBg, pos, size, sharp);
        XpBorder(box.GetComponent<Image>(), XpField);
        var dot = XpRawBox(box, XpHover, new Vector2(-size.x / 2 + 30, 0), new Vector2(28, 28), circle);
        XpRawLabel(dot, "i", 20, Color.white, Vector2.zero, new Vector2(28, 28), bold: true);
        var lbl = XpRawLabel(box, text, 23, Color.black, new Vector2(-size.x / 2 + 58, 0), new Vector2(size.x - 80, size.y - 10), TextAnchor.MiddleLeft);
        Fit(lbl, 14);
    }

    // XP recessed white text input field
    InputField XpInputField(Transform parent, string placeholder, Vector2 pos, Vector2 size, int fontSize = 28, bool name = false)
    {
        var f = Input(parent, placeholder, pos, size, name);
        f.textComponent.font = f.placeholder.GetComponent<Text>().font = xpFont ? xpFont : font;
        f.textComponent.fontSize = fontSize;
        f.placeholder.GetComponent<Text>().fontSize = Mathf.Max(18, fontSize - 4);
        f.textComponent.rectTransform.sizeDelta = f.placeholder.rectTransform.sizeDelta = size - new Vector2(16, 4);
        return f;
    }

    // Mode emblems for the XP multiplayer cards.
    void XpBallBadge(Transform parent, MultiplayerGame.Game mode, Vector2 pos, float d = 58)
    {
        XpRawBox(parent, new Color(0, 0, 0, 0.14f), pos + new Vector2(0, -5),
            new Vector2(d + 22, d + 22), circle);
        XpRawBox(parent, new Color(0.86f, 0.91f, 0.97f), pos, new Vector2(d + 22, d + 22), circle);
        XpRawBox(parent, Color.white, pos, new Vector2(d + 10, d + 10), circle);

        if (mode == MultiplayerGame.Game.Eight)
        {
            XpRawBox(parent, new Color(0.06f, 0.07f, 0.09f), pos, new Vector2(d * 0.78f, d * 0.78f), circle);
            XpRawBox(parent, new Color(1, 1, 1, 0.42f), pos + new Vector2(-d * 0.17f, d * 0.2f),
                new Vector2(d * 0.22f, d * 0.11f), circle);
            XpRawBox(parent, Color.white, pos + new Vector2(0, -1), new Vector2(d * 0.42f, d * 0.42f), circle);
            XpRawLabel(parent, "8", Mathf.RoundToInt(d * 0.34f), Color.black, pos + new Vector2(0, -1),
                new Vector2(d * 0.42f, d * 0.42f), bold: true, f: font);
        }
        else if (mode == MultiplayerGame.Game.Nine)
        {
            XpRawBox(parent, new Color(0.96f, 0.72f, 0.08f), pos, new Vector2(d * 0.78f, d * 0.78f), circle);
            XpRawBox(parent, new Color(1, 1, 1, 0.42f), pos + new Vector2(-d * 0.17f, d * 0.2f),
                new Vector2(d * 0.22f, d * 0.11f), circle);
            XpRawBox(parent, Color.white, pos, new Vector2(d * 0.68f, d * 0.28f), sharp);
            XpRawBox(parent, Color.white, pos, new Vector2(d * 0.42f, d * 0.42f), circle);
            XpRawLabel(parent, "9", Mathf.RoundToInt(d * 0.34f), Color.black, pos,
                new Vector2(d * 0.42f, d * 0.42f), bold: true, f: font);
        }
        else
        {
            XpRawBox(parent, new Color(0.12f, 0.34f, 0.22f), pos, new Vector2(d * 0.8f, d * 0.8f), circle);
            float ball = d * 0.14f;
            var reds = new[]
            {
                new Vector2(0, d * 0.19f),
                new Vector2(-d * 0.09f, d * 0.02f), new Vector2(d * 0.09f, d * 0.02f),
                new Vector2(-d * 0.18f, -d * 0.16f), new Vector2(0, -d * 0.16f),
                new Vector2(d * 0.18f, -d * 0.16f),
            };
            foreach (var p in reds)
                XpRawBox(parent, new Color(0.78f, 0.12f, 0.12f), pos + p, new Vector2(ball, ball), circle);
            XpRawBox(parent, Color.white, pos + new Vector2(-d * 0.18f, -d * 0.27f), new Vector2(ball, ball), circle);
            XpRawBox(parent, new Color(0.95f, 0.75f, 0.12f), pos + new Vector2(d * 0.18f, -d * 0.27f),
                new Vector2(ball, ball), circle);
            XpRawBox(parent, new Color(0.08f, 0.08f, 0.08f), pos + new Vector2(0, -d * 0.27f),
                new Vector2(ball, ball), circle);
        }
    }

    // two-click confirm button in XP style (turns red "Sicuro?" on first click)
    void XpConfirmBtn(Transform parent, string s, Vector2 pos, Vector2 size, Action click, int fontSize = 19)
    {
        bool armed = false;
        Button b = null;
        b = XpBtn(parent, s, pos, size, () =>
        {
            if (armed) { click(); return; }
            armed = true;
            var t = b.GetComponentInChildren<Text>();
            t.text = Lang.T("Sicuro?");
            t.color = Color.white;
            var img = b.GetComponent<Image>();
            img.sprite = sharp;
            img.color = new Color(0.85f, 0.25f, 0.22f);
        }, XpBtnStyle.Normal, fontSize);
    }

    // ---------- pages on the PC get the XP look (hooks in Box / Label / Btn) ----------

    bool InPc(Transform t) => xpWindow && t.IsChildOf(view.pcScreen);

    static void XpBorder(Graphic g, Color c)
    {
        var o = g.GetComponent<UnityEngine.UI.Outline>();
        if (!o) o = g.gameObject.AddComponent<UnityEngine.UI.Outline>();
        o.effectColor = c;
        o.effectDistance = new Vector2(2, -2);
    }

    // dimmers (no sprite) go, dark or see-through panels and cards turn white with a thin blue-grey edge, corners small
    void XpBox(Image img, bool dimmer)
    {
        var c = img.color;
        Color.RGBToHSV(c, out _, out var sat, out var v);
        if (dimmer && v < 0.3f) { img.color = Color.clear; return; }
        if (img.sprite && img.sprite != circle) img.sprite = sharp;
        if (v < 0.3f && c.a < 0.98f || v > 0.9f && sat < 0.1f && c.a < 0.6f)
        {
            img.color = Color.white;
            XpBorder(img, XpField);
        }
        else if (v > 0.9f && sat < 0.1f) XpBorder(img, XpField); // fields, the lobby code
    }

    // Tahoma, no outline; light text turns black (saturated ones darker), so it reads on the beige window
    void XpText(Text t)
    {
        t.font = xpFont;
        if (t.GetComponent<UnityEngine.UI.Outline>() is { } o) Destroy(o);
        var c = t.color;
        Color.RGBToHSV(c, out _, out var sat, out var v);
        if (v > 0.5f) t.color = sat < 0.3f ? new Color(0, 0, 0, Mathf.Max(c.a, 0.85f)) : Color.Lerp(c, Color.black, 0.55f);
    }

    // a light XP button with the dark blue edge; a colored one (a choice that's on, the main action) keeps a hint of its color
    void XpButton(Button b, Color bg)
    {
        var img = (Image)b.targetGraphic;
        Color.RGBToHSV(bg, out _, out var sat, out _);
        img.color = sat > 0.3f && bg.a > 0.5f ? Color.Lerp(XpFace, bg, 0.4f) : XpFace;
        img.sprite = sharp;
        foreach (var s in b.GetComponents<Shadow>()) if (s.GetType() == typeof(Shadow)) Destroy(s); // Btn's thick edge
        XpBorder(img, XpEdge);
        var t = b.GetComponentInChildren<Text>();
        t.color = Color.black;
        t.fontStyle = FontStyle.Normal;
    }
}
