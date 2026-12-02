using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Creates the hand-made panels in Resources/UI (Pause, Settings, Controls, Results: PausePanel, SettingsPanel, ...) with the
// look GameUI used to build in code. Made once each (on load if missing, or from the menu); after that the prefab is the
// source and is never overwritten except by "Rigenera prefab UI". Open one in Prefab Mode to edit it.
[InitializeOnLoad]
static class UiPrefabCreator
{
    const string Folder = "Assets/Resources/UI";
    static readonly Color Cream = new(0.96f, 0.92f, 0.84f), Ink = new(0.12f, 0.13f, 0.16f);
    static readonly Worlds.Theme Theme = Worlds.ThemeOf(0);
    static Font title, body;
    static Sprite round, circle;

    static UiPrefabCreator()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) CreateMissing();
        };
    }

    [MenuItem("MiniPool/Rigenera prefab UI")]
    static void Regenerate()
    {
        if (!EditorUtility.DisplayDialog("Prefab UI", "Ricreare Pausa, Impostazioni, Comandi e Fine livello in Resources/UI? Le modifiche fatte a mano vanno perse.", "Rigenera", "Annulla")) return;
        Build(true);
    }

    static void CreateMissing() => Build(false);

    // overwrite: the prefabs are written again in place (same asset: the scenes' instances follow)
    static void Build(bool overwrite)
    {
        Directory.CreateDirectory(Folder);
        LoadAssets();
        Make("Pause", Pause, overwrite);
        Make("Settings", Settings, overwrite);
        Make("Controls", Controls, overwrite);
        Make("Results", Results, overwrite);
    }

    static void Make(string name, System.Action<RectTransform> build, bool overwrite)
    {
        var path = $"{Folder}/{name}.prefab";
        if (File.Exists(path) && !overwrite) return;
        var root = Stretch(new GameObject(name, typeof(RectTransform)).transform as RectTransform);
        build(root);
        PrefabUtility.SaveAsPrefabAsset(root.gameObject, path);
        Object.DestroyImmediate(root.gameObject);
        Debug.Log($"MiniPool: creato {path} (aprilo in Prefab Mode per modificarlo)");
    }

    static void LoadAssets()
    {
        title = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/AlfaSlabOne-Regular.ttf");
        body = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/BarlowCondensed-SemiBold.ttf");
        circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        // GameUI's rounded corner (radius 28 of 64) as a sprite asset, 9-sliced
        const string png = Folder + "/Rounded.png";
        if (!File.Exists(png))
        {
            File.WriteAllBytes(png, GameUI.RoundedSprite(64, 28).texture.EncodeToPNG());
            AssetDatabase.ImportAsset(png);
        }
        var imp = (TextureImporter)AssetImporter.GetAtPath(png);
        if (imp.textureType != TextureImporterType.Sprite || imp.spriteImportMode != SpriteImportMode.Single)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single; // the default here is Multiple: no sprite at the path's root
            imp.spriteBorder = new Vector4(28, 28, 28, 28);
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
        round = AssetDatabase.LoadAssetAtPath<Sprite>(png);
    }

    // ---------- panels ----------

    static void Pause(RectTransform root)
    {
        var p = root.gameObject.AddComponent<PausePanel>();
        Dimmer(root, 0.45f);
        var felt = Card(root, new Vector2(640, 720), Vector2.zero, out p.card);
        Plaque(p.card, "PAUSA", 46);
        var col = Layout<VerticalLayoutGroup>(felt, "Buttons", new Vector2(0, -7.5f), new Vector2(420, 399), 21);
        p.resume = BallBtn(col, "Riprendi", 1, new Vector2(420, 84));
        p.restart = BallBtn(col, "Ricomincia", 2, new Vector2(420, 84));
        p.settings = BallBtn(col, "Impostazioni", 3, new Vector2(420, 84));
        p.menu = BallBtn(col, "Livelli", -1, new Vector2(420, 84));
    }

    static void Settings(RectTransform root)
    {
        var p = root.gameObject.AddComponent<SettingsPanel>();
        Dimmer(root, 0.55f);
        var felt = Card(root, new Vector2(1240, 900), Vector2.zero, out p.card);
        Plaque(p.card, "IMPOSTAZIONI", 46);
        var rows = Layout<VerticalLayoutGroup>(felt, "Rows", new Vector2(0, 45), new Vector2(1100, 595), 0);
        (p.volume, p.volumeValue) = SliderRow(rows, "Volume");
        (p.music, p.musicValue) = SliderRow(rows, "Musica");
        p.sensitivity = StepperRow(rows, "Sensibilità camera", "×1.00");
        p.language = StepperRow(rows, "Lingua", "Italiano");
        p.touch = StepperRow(rows, "Pulsanti touch", "Auto");
        p.fullscreen = StepperRow(rows, "Schermo intero", "Sì");
        p.resolution = StepperRow(rows, "Risoluzione", "1920 × 1080");
        var bar = Layout<HorizontalLayoutGroup>(felt, "Buttons", new Vector2(0, -320), new Vector2(1100, 76), 50);
        p.controls = BallBtn(bar, "Comandi", 7, new Vector2(300, 76));
        p.pads = BallBtn(bar, "Disponi pulsanti", 5, new Vector2(330, 76));
        p.back = BallBtn(bar, "Indietro", 0, new Vector2(300, 76));
    }

    static void Controls(RectTransform root)
    {
        var p = root.gameObject.AddComponent<ControlsPanel>();
        Dimmer(root, 0.55f);
        var felt = Card(root, new Vector2(1240, 900), Vector2.zero, out p.card);
        Plaque(p.card, "COMANDI", 46);
        int perCol = (System.Enum.GetValues(typeof(Keys.Act)).Length + 1) / 2;
        var grid = Rect(felt, "Rows", new Vector2(0, 314), new Vector2(1176, perCol * 80 - 12));
        grid.pivot = new Vector2(0.5f, 1);
        grid.anchoredPosition = new Vector2(0, 314);
        var g = grid.gameObject.AddComponent<GridLayoutGroup>();
        g.cellSize = new Vector2(580, 68);
        g.spacing = new Vector2(16, 12);
        g.startAxis = GridLayoutGroup.Axis.Vertical; // first column top to bottom, then the second
        g.constraint = GridLayoutGroup.Constraint.FixedRowCount;
        g.constraintCount = perCol;
        g.childAlignment = TextAnchor.UpperCenter;

        // a row = a dark strip in the felt: the action's name, the key cap, the gamepad button cap
        var row = Img(grid, "Row", new Color(0, 0, 0, 0.2f), round, Vector2.zero, new Vector2(580, 68));
        row.GetComponent<Image>().pixelsPerUnitMultiplier = 2;
        var r = row.gameObject.AddComponent<ControlRow>();
        r.label = Txt(row, "Name", "Azione", body, 28, Cream, new Vector2(-268, 0), new Vector2(260, 50), TextAnchor.MiddleLeft, true);
        r.label.rectTransform.pivot = new Vector2(0, 0.5f);
        BestFit(r.label, 16);
        r.key = Btn(row, "Tasto", new Vector2(93, 0), new Vector2(170, 54), round, 30);
        BestFit(r.key.GetComponentInChildren<Text>(), 12);
        r.pad = Btn(row, "A", new Vector2(234, 0), new Vector2(96, 54), round, 30);
        BestFit(r.pad.GetComponentInChildren<Text>(), 12);
        p.row = r;

        var help = Txt(felt, "Help", "Tastiera a sinistra, controller a destra: clic e premi quello nuovo (Esc / B annulla).  Mouse, Esc, il volo libero (WASD, Q / E), levette, grilletti, B e Start non cambiano.",
            body, 24, new Color(Cream.r, Cream.g, Cream.b, 0.8f), new Vector2(0, -225), new Vector2(1100, 60), TextAnchor.MiddleCenter, true);
        help.horizontalOverflow = HorizontalWrapMode.Wrap;
        var bar = Layout<HorizontalLayoutGroup>(felt, "Buttons", new Vector2(0, -320), new Vector2(1100, 76), 40);
        p.defaults = BallBtn(bar, "Predefiniti", 9, new Vector2(300, 76));
        p.back = BallBtn(bar, "Indietro", 0, new Vector2(300, 76));
    }

    static void Results(RectTransform root)
    {
        var p = root.gameObject.AddComponent<ResultsPanel>();
        Dimmer(root, 0.45f);
        var felt = Card(root, new Vector2(900, 640), new Vector2(0, -20), out p.card);
        // the level's ball rests on the top rail
        var ball = Img(p.card, "Ball", Color.white, circle, Vector2.zero, Vector2.one * 150);
        ball.anchorMin = ball.anchorMax = new Vector2(0.5f, 1);
        p.ball = BallSpot(ball, 1);
        p.ball.spin = true;
        var plaque = Plaque(felt, "IN BUCA!", 52);
        plaque.anchorMin = plaque.anchorMax = new Vector2(0.5f, 0.5f);
        plaque.anchoredPosition = new Vector2(0, 170);

        var names = new[] { "Tiri", "Vite usate", "Tentativi", "Tempo" };
        var values = new Text[4];
        Text label = null;
        for (int i = 0; i < 4; i++)
        {
            var box = Img(felt, names[i], Theme.cushion, round, new Vector2((i - 1.5f) * 190, 20), new Vector2(176, 140));
            box.gameObject.AddComponent<UiTheme>().part = UiTheme.Part.Cushion;
            values[i] = Txt(box, "Value", "0", title, 56, Cream, new Vector2(0, 22), new Vector2(176, 80), TextAnchor.MiddleCenter, true);
            var l = Txt(box, "Label", names[i], body, 24, new Color(Cream.r, Cream.g, Cream.b, 0.8f), new Vector2(0, -40), new Vector2(160, 36), TextAnchor.MiddleCenter, false);
            BestFit(l, 14);
            if (i == 0) label = l;
            if (i == 1) p.livesBox = box.GetComponent<Image>();
        }
        (p.shots, p.lives, p.attempts, p.time, p.shotsLabel) = (values[0], values[1], values[2], values[3], label);
        values[3].text = "0:00";
        p.note = Txt(felt, "Note", "Nota del livello", body, 30, Theme.accent, new Vector2(0, -122), new Vector2(900, 60), TextAnchor.MiddleCenter, true);
        p.note.gameObject.AddComponent<UiTheme>().part = UiTheme.Part.Accent;

        var bar = Layout<HorizontalLayoutGroup>(felt, "Buttons", new Vector2(0, -200), new Vector2(900, 76), 20);
        p.menu = BallBtn(bar, "Menu", -1, new Vector2(230, 76));
        p.again = BallBtn(bar, "Rigioca", 0, new Vector2(230, 76));
        p.next = BallBtn(bar, "Prossimo", 2, new Vector2(230, 76));
        p.saveReplay = Btn(p.card, "Salva replay", Vector2.zero, new Vector2(320, 64), round, 30);
        var sr = (RectTransform)p.saveReplay.transform;
        sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0);
        sr.anchoredPosition = new Vector2(0, -50);
    }

    // ---------- pieces ----------

    static void Dimmer(RectTransform root, float alpha)
    {
        var img = root.gameObject.AddComponent<Image>();
        img.color = new Color(0, 0, 0, alpha);
        img.raycastTarget = false;
    }

    // a small pool table (UiTable) of whole tiles near `size`; returns the felt inside the rails, children placed from its center
    static RectTransform Card(RectTransform parent, Vector2 size, Vector2 pos, out RectTransform card)
    {
        var shape = UiTable.Shape(size);
        float tile = Mathf.Min(size.x / shape.x, size.y / shape.y);
        size = (Vector2)shape * tile;
        card = Rect(parent, "Card", pos, size);
        Img(card, "Shadow", new Color(0, 0, 0, 0.45f), round, new Vector2(0, -14), size * 0.97f);
        var table = Stretch(Rect(card, "Table", Vector2.zero, Vector2.one));
        table.gameObject.AddComponent<UiTable>().raycastTarget = false;
        var felt = Stretch(Rect(card, "Felt", Vector2.zero, Vector2.one));
        felt.offsetMin = Vector2.one * tile;
        felt.offsetMax = -Vector2.one * tile;
        return felt;
    }

    // a title on a dark wood plaque with an accent border, on the parent's top edge, sized to its text (layout groups)
    static RectTransform Plaque(RectTransform parent, string s, int size)
    {
        var border = Img(parent, "Plaque", Theme.accent, round, Vector2.zero, new Vector2(10, 10));
        border.anchorMin = border.anchorMax = new Vector2(0.5f, 1);
        border.gameObject.AddComponent<UiTheme>().part = UiTheme.Part.Accent;
        var outer = border.gameObject.AddComponent<HorizontalLayoutGroup>();
        outer.padding = new RectOffset(4, 4, 4, 4);
        outer.childControlWidth = outer.childControlHeight = true;
        var fit = border.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var wood = Img(border, "Wood", Theme.darkWood, round, Vector2.zero, new Vector2(10, 10));
        wood.gameObject.AddComponent<UiTheme>().part = UiTheme.Part.DarkWood;
        var inner = wood.gameObject.AddComponent<HorizontalLayoutGroup>();
        inner.padding = new RectOffset(40, 40, 0, 0);
        inner.childControlWidth = inner.childControlHeight = true;
        var t = Txt(wood, "Text", s, title, size, Cream, Vector2.zero, new Vector2(10, 10), TextAnchor.MiddleCenter, true);
        t.gameObject.AddComponent<LayoutElement>().minHeight = size * 1.6f;
        return border;
    }

    // name on the left, a uGUI Slider (0..20 = 5% steps) with the accent fill and an ivory knob, the percentage on the right
    static (Slider, Text) SliderRow(RectTransform rows, string name)
    {
        var row = Row(rows, name);
        var go = Rect(row, "Slider", new Vector2(250, 0), new Vector2(416, 46));
        var bg = Img(go, "Background", new Color(0, 0, 0, 0.35f), round, Vector2.zero, Vector2.zero);
        bg.anchorMin = new Vector2(0, 0.5f);
        bg.anchorMax = new Vector2(1, 0.5f);
        bg.sizeDelta = new Vector2(0, 24);
        bg.GetComponent<Image>().pixelsPerUnitMultiplier = 2.4f;
        var area = Stretch(Rect(go, "Fill Area", Vector2.zero, Vector2.one));
        area.offsetMin = new Vector2(4, 15);
        area.offsetMax = new Vector2(-4, -15);
        var fill = Stretch(Img(area, "Fill", Theme.accent, round, Vector2.zero, Vector2.one));
        fill.GetComponent<Image>().pixelsPerUnitMultiplier = 2.8f;
        fill.gameObject.AddComponent<UiTheme>().part = UiTheme.Part.Accent;
        var slide = Stretch(Rect(go, "Handle Slide Area", Vector2.zero, Vector2.one));
        slide.offsetMin = new Vector2(8, 0);
        slide.offsetMax = new Vector2(-8, 0);
        var knob = Img(slide, "Handle", Cream, circle, Vector2.zero, new Vector2(46, 0));
        Edge(knob, Cream);
        var s = go.gameObject.AddComponent<Slider>();
        s.fillRect = fill;
        s.handleRect = knob;
        s.targetGraphic = knob.GetComponent<Image>();
        s.minValue = 0;
        s.maxValue = 20;
        s.wholeNumbers = true;
        s.value = 20;
        var pct = Txt(row, "Value", "100%", body, 34, Cream, new Vector2(530, 0), new Vector2(110, 50), TextAnchor.MiddleCenter, true);
        return (s, pct);
    }

    // name on the left, value between two cue-ball arrows
    static Stepper StepperRow(RectTransform rows, string name, string value)
    {
        var row = Row(rows, name);
        var s = new Stepper { row = row.gameObject };
        s.prev = Btn(row, "‹", new Vector2(40, 0), new Vector2(64, 64), circle, 46);
        s.value = Txt(row, "Value", value, body, 40, Cream, new Vector2(270, 0), new Vector2(340, 60), TextAnchor.MiddleCenter, true);
        s.next = Btn(row, "›", new Vector2(500, 0), new Vector2(64, 64), circle, 46);
        return s;
    }

    static RectTransform Row(RectTransform rows, string name)
    {
        var row = Rect(rows, name, Vector2.zero, new Vector2(1100, 85));
        var t = Txt(row, "Name", name, title, 38, Cream, new Vector2(-500, 0), new Vector2(460, 60), TextAnchor.MiddleLeft, true);
        t.rectTransform.pivot = new Vector2(0, 0.5f);
        t.rectTransform.anchoredPosition = new Vector2(-550, 0);
        return row;
    }

    // a column / row of children laid out by uGUI (hide one and the others close up), children keep their own size
    static RectTransform Layout<T>(RectTransform parent, string name, Vector2 pos, Vector2 size, float gap) where T : HorizontalOrVerticalLayoutGroup
    {
        var rt = Rect(parent, name, pos, size);
        var g = rt.gameObject.AddComponent<T>();
        g.spacing = gap;
        g.childAlignment = typeof(T) == typeof(VerticalLayoutGroup) ? TextAnchor.UpperCenter : TextAnchor.MiddleCenter;
        g.childControlWidth = g.childControlHeight = g.childForceExpandWidth = g.childForceExpandHeight = false;
        return rt;
    }

    // an ivory button with pool ball n (UiBall: 0 = the equipped cue ball, -1 = a house) on its left
    static Button BallBtn(RectTransform parent, string label, int n, Vector2 size)
    {
        var b = Btn(parent, label, Vector2.zero, size, round, 30);
        float d = size.y - 14;
        var at = new Vector2(-size.x / 2 + d / 2 + 10, 0);
        if (n >= 0) Img(b.transform, "BallShadow", new Color(0, 0, 0, 0.25f), circle, at + new Vector2(3, -5), Vector2.one * d * 0.9f);
        BallSpot(Img(b.transform, "Ball", Color.white, circle, at, Vector2.one * (n < 0 ? d * 0.8f : d)), n);
        var text = (RectTransform)b.GetComponentInChildren<Text>().transform;
        text.offsetMin = new Vector2(d, 0); // the label centered in what's left
        return b;
    }

    static UiBall BallSpot(RectTransform rt, int n)
    {
        var u = rt.gameObject.AddComponent<UiBall>();
        u.number = n;
        rt.GetComponent<Image>().color = n < 0 ? Ink : BallArt.ColorOf(n);
        return u;
    }

    // a slab: ivory, with its thick edge under it (Shadow) and the press feel (UiPress)
    static Button Btn(Transform parent, string label, Vector2 pos, Vector2 size, Sprite sprite, int fontSize)
    {
        var rt = Img(parent, label, Cream, sprite, pos, size);
        rt.GetComponent<Image>().raycastTarget = true;
        var b = rt.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = colors.selectedColor = new Color(0.92f, 0.92f, 0.92f); // hover brightens to the full color
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.75f, 0.75f, 0.75f);
        colors.fadeDuration = 0.08f;
        b.colors = colors;
        Edge(rt, Cream);
        rt.gameObject.AddComponent<UiPress>();
        var t = Txt(rt, "Text", label, body, fontSize, Ink, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, false);
        Stretch(t.rectTransform);
        return b;
    }

    static void Edge(RectTransform rt, Color c)
    {
        var edge = rt.gameObject.AddComponent<Shadow>();
        edge.useGraphicAlpha = false;
        edge.effectColor = Color.Lerp(c, Color.black, 0.45f);
        edge.effectDistance = new Vector2(0, -UiPress.Edge);
    }

    static void BestFit(Text t, int min)
    {
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = min;
        t.resizeTextMaxSize = t.fontSize;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
    }

    static RectTransform Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    // centered on the parent's center
    static RectTransform Rect(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        return rt;
    }

    static RectTransform Img(Transform parent, string name, Color c, Sprite sprite, Vector2 pos, Vector2 size)
    {
        var rt = Rect(parent, name, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.sprite = sprite;
        if (sprite == round && sprite) img.type = Image.Type.Sliced;
        img.raycastTarget = false;
        return rt;
    }

    static Text Txt(Transform parent, string name, string s, Font f, int size, Color c, Vector2 pos, Vector2 box, TextAnchor align, bool outline)
    {
        var t = Rect(parent, name, pos, box).gameObject.AddComponent<Text>();
        t.font = f;
        t.text = s;
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        if (outline)
        {
            // black outline: the text reads on any background
            var o = t.gameObject.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = new Color(0, 0, 0, 0.9f);
            o.effectDistance = new Vector2(2.5f, -2.5f);
        }
        return t;
    }
}
