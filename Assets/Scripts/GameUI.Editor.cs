using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// "Crea livelli" screens: the user's levels (cards with a spinning 3D preview), the Community, the editor HUD (Geometry Dash
// style: tabs on the left of a wooden bottom panel, palette in the middle, floor / rotation on the right, undo / playtest /
// publish at the top), its cards and the results of a user level. The editing is LevelEditor's; every button calls it and it
// rebuilds this HUD.
public partial class GameUI
{
    const int CardsPerPage = 6;
    static readonly Color Warn = new(1f, 0.72f, 0.3f), Tile = new(1, 1, 1, 0.08f), Ok = new(0.45f, 0.9f, 0.5f), Online = new(0.4f, 0.75f, 1f);
    Action myLevelsBack;
    int myLevelsPage, communityPage;

    // ---------- level cards ----------

    // 540 x 340: title, a line under it, a badge, the level's 3D preview on the left; returns the card (buttons go on the right / bottom)
    RectTransform LevelCard(Transform parent, Vector2 pos, string text, int i, string title, string line, string badge, Color badgeColor)
    {
        const float w = 540, h = 340;
        var card = Box(parent, new Color(0.1f, 0.11f, 0.14f, 0.92f), pos, new Vector2(w, h));
        Label(card, title, 30, White, new Vector2(-w / 2 + 22, 142), new Vector2(360, 40), TextAnchor.MiddleLeft, true);
        Label(card, line, 20, new Color(1, 1, 1, 0.6f), new Vector2(-w / 2 + 22, 110), new Vector2(360, 26), TextAnchor.MiddleLeft);
        if (badge != null)
        {
            var b = Box(card, badgeColor, new Vector2(w / 2 - 82, 140), new Vector2(140, 34));
            Label(b, badge, 18, Ink, Vector2.zero, new Vector2(140, 34), bold: true);
        }
        var frame = Box(card, Ink, new Vector2(-110, 0), new Vector2(296, 196));
        try
        {
            var img = Rect(frame, Vector2.zero, new Vector2(288, 188)).gameObject.AddComponent<RawImage>();
            img.texture = PiecePreview(text, i);
            img.raycastTarget = false;
        }
        catch (Exception) { Label(frame, "?", 60, Grey, Vector2.zero, new Vector2(288, 188), bold: true); } // not a level we can build
        return card;
    }

    // ‹ 1 / 3 › at pos; turn(d) shows the page before / after
    void Pager(Transform parent, Vector2 pos, int page, int pages, Action<int> turn)
    {
        if (pages <= 1) return;
        if (page > 0) ArrowButton(parent, "‹", pos + new Vector2(-120, 0), () => turn(-1));
        Label(parent, $"{page + 1} / {pages}", 30, White, pos, new Vector2(200, 50), bold: true, shadow: true);
        if (page < pages - 1) ArrowButton(parent, "›", pos + new Vector2(120, 0), () => turn(1));
    }

    static Vector2 CardSpot(int i) => new((i % 3 - 1) * 570, i < 3 ? 60 : -300);

    Button CardBtn(Transform card, string s, Color bg, Color fg, Vector2 pos, Vector2 size, Action click, int font = 22)
    {
        var b = Btn(card, s, bg, fg, pos, size, click, corner);
        b.GetComponentInChildren<Text>().fontSize = font;
        return b;
    }

    // a button that asks once: the first click turns it into "Sicuro?", the second does it
    void ConfirmBtn(Transform card, string s, Vector2 pos, Vector2 size, Action click)
    {
        bool armed = false;
        Button b = null;
        b = CardBtn(card, s, Glass, White, pos, size, () =>
        {
            if (armed) { click(); return; }
            armed = true;
            b.GetComponentInChildren<Text>().text = Lang.T("Sicuro?");
            b.GetComponent<Image>().color = new Color(0.9f, 0.3f, 0.3f);
        }, 18);
    }

    // ---------- the user's levels ----------

    public void ShowMyLevels(LevelEditor e)
    {
        Hide();
        corner = sharp;
        screen = Page.MyLevels;
        myLevelsBack = ShowHome;
        var full = Rect(root, Vector2.zero, Vector2.zero);
        Box(full, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var top = Corner(full, new Vector2(0, 1));
        Label(top, "M I N I P O O L", 26, new Color(1, 1, 1, 0.7f), new Vector2(90, -70), new Vector2(600, 40), TextAnchor.MiddleLeft, true, true);
        Label(top, "Crea livelli", 76, White, new Vector2(90, -135), new Vector2(1000, 90), TextAnchor.MiddleLeft, true, true, TitleFont);
        var tr = Corner(full, new Vector2(1, 1));
        Btn(tr, "Indietro", Glass, White, new Vector2(-170, -80), new Vector2(220, 70), ShowHome, corner);
        var search = Input(tr, "Cerca…", new Vector2(-520, -80), new Vector2(420, 70), name: true);
        search.text = e.filter;
        search.onEndEdit.AddListener(s => { e.filter = s.Trim(); myLevelsPage = 0; ShowMyLevels(e); });

        var c = Corner(full, new Vector2(0.5f, 0.5f));
        var accent = Worlds.ThemeOf(0).accent;
        Bar(c, new Vector2(0, 300), new Vector2(290, 80), 18, ("Nuovo livello", accent, Ink, () => e.Open(null)), ("Incolla livello", Glass, White, e.PasteFromList),
            ("Importa file", Glass, White, e.Import), ("Apri cartella", Glass, White, LevelEditor.OpenFolder));

        var names = LevelEditor.Names().Where(n => e.filter.Length == 0 || n.IndexOf(e.filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        int pages = Mathf.Max(1, (names.Count + CardsPerPage - 1) / CardsPerPage);
        myLevelsPage = Mathf.Clamp(myLevelsPage, 0, pages - 1);
        if (names.Count == 0)
            Label(c, e.filter.Length > 0 ? $"Nessun livello con «{e.filter}»" : "Ancora nessun livello: creane uno con «Nuovo livello», o scaricane uno dalla Community",
                32, new Color(1, 1, 1, 0.75f), new Vector2(0, 60), new Vector2(1400, 50), shadow: true);
        var shown = names.Skip(myLevelsPage * CardsPerPage).Take(CardsPerPage).ToList();
        for (int i = 0; i < shown.Count; i++)
        {
            string n = shown[i];
            var text = LevelEditor.Read(n) ?? "";
            bool published = LevelEditor.Published(n), verified = LevelEditor.Verified(text);
            var card = LevelCard(c, CardSpot(i), text, i, n, LevelEditor.SavedAt(n).ToString("dd/MM/yyyy HH:mm"),
                published ? "Pubblicato" : verified ? "✓ Verificato" : "Bozza", published ? Online : verified ? Ok : new Color(1, 1, 1, 0.5f));
            CardBtn(card, "Modifica", accent, Ink, new Vector2(150, 62), new Vector2(210, 54), () => e.Open(n), 24);
            CardBtn(card, "▶ Gioca", Glass, White, new Vector2(150, 2), new Vector2(210, 54), () => e.PlayFromList(n), 24);
            CardBtn(card, published ? "Aggiorna online" : "Pubblica", verified ? Online : Glass, verified ? Ink : White, new Vector2(150, -58), new Vector2(210, 54), () => e.Publish(n), 22);
            CardBtn(card, "Copia", Glass, White, new Vector2(-195, -140), new Vector2(120, 44), () => e.CopyFromList(n), 18);
            CardBtn(card, "Duplica", Glass, White, new Vector2(-65, -140), new Vector2(120, 44), () => e.Duplicate(n), 18);
            CardBtn(card, "Esporta", Glass, White, new Vector2(65, -140), new Vector2(120, 44), () => e.ExportFile(n), 18);
            ConfirmBtn(card, "Elimina", new Vector2(195, -140), new Vector2(120, 44), () => e.Delete(n));
        }
        Pager(c, new Vector2(600, -505), myLevelsPage, pages, d => { myLevelsPage += d; ShowMyLevels(e); });
        Label(Corner(full, new Vector2(0, 0)), "Nei tuoi livelli l'obiettivo è la 8.  Per pubblicare un livello finiscilo prima con ▶ Prova o ▶ Gioca.", 22,
            new Color(1, 1, 1, 0.6f), new Vector2(60, 35), new Vector2(1200, 36), TextAnchor.MiddleLeft, shadow: true);
    }

    // ---------- community ----------

    /// <summary>The published levels; list null = still loading.</summary>
    public void ShowCommunity(LevelEditor e, List<Community.Entry> list)
    {
        Hide();
        corner = sharp;
        bool pc = OnPc(3);
        myLevelsBack = pc ? () => ShowMultiplayer(null) : e.ShowList;
        screen = Page.Community;
        if (pc)
        {
            int pages = list != null && list.Count > 0 ? (list.Count + CardsPerPage - 1) / CardsPerPage : 1;
            communityPage = Mathf.Clamp(communityPage, 0, pages - 1);
            string stLeft = list == null ? "Carico i livelli…" : $"{list.Count} livelli";
            string stRight = list != null && list.Count > 0 ? $"{communityPage + 1} / {pages}" : "";
            XpShell(stLeft, stRight, out var tool, out var pane, out var content, 410);
            XpToolBtn(tool, "Desktop", 95, 150, ShowDesktop);
            XpToolBtn(tool, "Aggiorna", 255, 145, e.ShowCommunity);
            XpToolBtn(tool, "★ Sfida del giorno", 460, 235, e.PlayDaily, XpBtnStyle.Gold);
            XpToolBtn(tool, "Biliardo Online", 685, 185, () => ShowMultiplayer(null));
            XpToolBtn(tool, "I miei livelli", 875, 165, e.ShowList);
            XpToolBtn(tool, "Esci dal PC", -115, 185, ShowHome);

            var c1 = XpTaskCard(pane, "Ordina per", 20, 290, 370);
            var sorts = Community.Sorts;
            for (int i = 0; i < sorts.Length; i++)
            {
                var key = sorts[i].key;
                XpBtn(c1, sorts[i].label, new Vector2(0, 74 - i * 68), new Vector2(326, 56),
                    () => { communityPage = 0; e.SortCommunity(key); }, e.communitySort == key ? XpBtnStyle.Blue : XpBtnStyle.Normal, 22);
            }

            var c2 = XpTaskCard(pane, "Sfida del giorno", 334, 230, 370);
            var dLbl = XpRawLabel(c2, "Un livello al giorno: vincilo per ottenere monete extra!", 19, Color.black, new Vector2(0, 34), new Vector2(326, 76));
            dLbl.horizontalOverflow = HorizontalWrapMode.Wrap;
            dLbl.verticalOverflow = VerticalWrapMode.Truncate;
            XpBtn(c2, "★ Gioca", new Vector2(0, -48), new Vector2(326, 56), e.PlayDaily, XpBtnStyle.Gold, 22);

            if (list == null)
            {
                var box = XpRawBox(content, Color.white, Vector2.zero, new Vector2(1560, 880), sharp);
                XpBorder(box.GetComponent<Image>(), XpField);
                XpRawLabel(box, "Carico i livelli…", 32, Grey, Vector2.zero, new Vector2(1200, 60), bold: true);
                return;
            }
            if (list.Count == 0)
            {
                var box = XpRawBox(content, Color.white, Vector2.zero, new Vector2(1560, 880), sharp);
                XpBorder(box.GetComponent<Image>(), XpField);
                var emptyLbl = XpRawLabel(box, "Nessun livello pubblicato: sii il primo! (Crea livelli > Pubblica)", 28, Grey, Vector2.zero, new Vector2(1380, 90));
                emptyLbl.horizontalOverflow = HorizontalWrapMode.Wrap;
                return;
            }

            var shown = list.Skip(communityPage * CardsPerPage).Take(CardsPerPage).ToList();
            for (int i = 0; i < shown.Count; i++)
            {
                var l = shown[i];
                var date = DateTimeOffset.FromUnixTimeMilliseconds(l.date).LocalDateTime.ToString("dd/MM/yyyy");
                const float w = 524, h = 406;
                var pos = new Vector2((i % 3 - 1) * 546, i < 3 ? 248 : -178);
                var card = XpRawBox(content, XpGroupBg, pos, new Vector2(w, h), sharp);
                XpBorder(card.GetComponent<Image>(), XpField);
                var hdr = XpRawBox(card, XpCardBody, new Vector2(0, h / 2 - 24), new Vector2(w, 48));
                XpRawBox(hdr, XpField, new Vector2(0, -23), new Vector2(w, 2));
                var titleLbl = XpRawLabel(hdr, l.name, 23, XpBlueText, new Vector2(-w / 2 + 16, 0), new Vector2(l.mine ? w - 110 : w - 32, 42), TextAnchor.MiddleLeft, true);
                Fit(titleLbl, 15);
                if (l.mine)
                {
                    var badge = XpRawBox(hdr, XpHover, new Vector2(w / 2 - 50, 0), new Vector2(76, 30), sharp);
                    XpRawLabel(badge, "Tuo", 17, Color.white, Vector2.zero, new Vector2(72, 28), bold: true);
                }
                XpRawLabel(card, $"di {l.author} · {date}", 18, Grey, new Vector2(-w / 2 + 16, h / 2 - 66), new Vector2(w - 32, 28), TextAnchor.MiddleLeft);

                var frame = XpRawBox(card, new Color(0.08f, 0.1f, 0.14f), new Vector2(-115, -6), new Vector2(268, 178), sharp);
                XpBorder(frame.GetComponent<Image>(), XpField);
                try
                {
                    var img = Rect(frame, Vector2.zero, new Vector2(262, 172)).gameObject.AddComponent<RawImage>();
                    img.texture = PiecePreview(l.text ?? "", i);
                    img.raycastTarget = false;
                }
                catch (Exception) { XpRawLabel(frame, "?", 56, Grey, Vector2.zero, new Vector2(262, 172), bold: true); }

                XpBtn(card, "▶ Gioca", new Vector2(142, 52), new Vector2(196, 54), () => e.PlayCommunity(l, list), XpBtnStyle.Primary, 22);
                var likeBtn = XpBtn(card, $"♥ {l.likes}", new Vector2(142, -10), new Vector2(196, 52), () => e.Like(l, list), XpBtnStyle.Normal, 22);
                if (l.liked)
                {
                    var lImg = likeBtn.GetComponent<Image>();
                    lImg.sprite = sharp;
                    lImg.color = new Color(1f, 0.8f, 0.84f);
                }
                XpBtn(card, "Salva copia", new Vector2(142, -72), new Vector2(196, 52), () => e.SaveCopy(l), XpBtnStyle.Normal, 20);

                XpRawLabel(card, $"▶ {l.plays} partite", 19, Grey, new Vector2(-w / 2 + 16, -164), new Vector2(220, 38), TextAnchor.MiddleLeft, true);
                if (!string.IsNullOrEmpty(l.authorId))
                    XpBtn(card, "Autore", new Vector2(18, -164), new Vector2(118, 42), () => OpenProfile(l.authorId, () => ShowCommunity(e, list)), XpBtnStyle.Normal, 19);
                if (l.mine) XpConfirmBtn(card, "Ritira", new Vector2(146, -164), new Vector2(118, 42), () => e.Unpublish(l, list));
                else if (l.reported) XpRawLabel(card, "Segnalato", 18, Grey, new Vector2(146, -164), new Vector2(118, 42), bold: true);
                else XpConfirmBtn(card, "Segnala", new Vector2(146, -164), new Vector2(118, 42), () => e.Report(l, list));
            }
            if (pages > 1)
            {
                if (communityPage > 0) XpBtn(content, "‹", new Vector2(-120, -436), new Vector2(64, 50), () => { communityPage--; ShowCommunity(e, list); }, XpBtnStyle.Normal, 32);
                XpRawLabel(content, $"{communityPage + 1} / {pages}", 24, Color.black, new Vector2(0, -436), new Vector2(160, 50), bold: true);
                if (communityPage < pages - 1) XpBtn(content, "›", new Vector2(120, -436), new Vector2(64, 50), () => { communityPage++; ShowCommunity(e, list); }, XpBtnStyle.Normal, 32);
            }
            return;
        }

        var full = Rect(root, Vector2.zero, Vector2.zero);
        Box(full, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var top = Corner(full, new Vector2(0, 1));
        Label(top, "M I N I P O O L", 26, new Color(1, 1, 1, 0.7f), new Vector2(90, -70), new Vector2(600, 40), TextAnchor.MiddleLeft, true, true);
        Label(top, "Community", 76, White, new Vector2(90, -135), new Vector2(1000, 90), TextAnchor.MiddleLeft, true, true, TitleFont);
        var tr = Corner(full, new Vector2(1, 1));
        Btn(tr, "Indietro", Glass, White, new Vector2(-170, -80), new Vector2(220, 70), e.ShowList, corner);
        Btn(tr, "Aggiorna", Glass, White, new Vector2(-410, -80), new Vector2(220, 70), e.ShowCommunity, corner);
        Btn(tr, "★ Sfida del giorno", Worlds.ThemeOf(0).accent, Ink, new Vector2(-700, -80), new Vector2(320, 70), e.PlayDaily, corner);

        var c = Corner(full, new Vector2(0.5f, 0.5f));
        var sorts0 = Community.Sorts;
        for (int i = 0; i < sorts0.Length; i++)
        {
            var key = sorts0[i].key;
            bool on = e.communitySort == key;
            CardBtn(c, sorts0[i].label, on ? Online : Glass, on ? Ink : White, new Vector2((i - 1) * 300, 300), new Vector2(280, 72), () => { communityPage = 0; e.SortCommunity(key); }, 28);
        }
        if (list == null) { Label(c, "Carico i livelli…", 40, White, new Vector2(0, 60), new Vector2(1200, 60), bold: true, shadow: true); return; }
        if (list.Count == 0) { Label(c, "Nessun livello pubblicato: sii il primo! (Crea livelli > Pubblica)", 34, White, new Vector2(0, 60), new Vector2(1400, 60), shadow: true); return; }

        int pages0 = (list.Count + CardsPerPage - 1) / CardsPerPage;
        communityPage = Mathf.Clamp(communityPage, 0, pages0 - 1);
        var shown0 = list.Skip(communityPage * CardsPerPage).Take(CardsPerPage).ToList();
        for (int i = 0; i < shown0.Count; i++)
        {
            var l = shown0[i];
            var date = DateTimeOffset.FromUnixTimeMilliseconds(l.date).LocalDateTime.ToString("dd/MM/yyyy");
            var card = LevelCard(c, CardSpot(i), l.text ?? "", i, l.name, $"di {l.author} · {date}", l.mine ? "Tuo" : null, Online);
            CardBtn(card, "▶ Gioca", Worlds.ThemeOf(0).accent, Ink, new Vector2(150, 62), new Vector2(210, 54), () => e.PlayCommunity(l, list), 24);
            CardBtn(card, $"♥ {l.likes}", l.liked ? new Color(1f, 0.4f, 0.5f) : Glass, l.liked ? Ink : White, new Vector2(150, 2), new Vector2(210, 54), () => e.Like(l, list), 26);
            CardBtn(card, "Salva copia", Glass, White, new Vector2(150, -58), new Vector2(210, 54), () => e.SaveCopy(l), 22);
            Label(card, $"▶ {l.plays} partite", 22, new Color(1, 1, 1, 0.7f), new Vector2(-250, -140), new Vector2(300, 44), TextAnchor.MiddleLeft, true);
            if (l.mine) ConfirmBtn(card, "Ritira", new Vector2(195, -140), new Vector2(120, 44), () => e.Unpublish(l, list));
            else if (l.reported) Label(card, "Segnalato", 18, new Color(1, 1, 1, 0.5f), new Vector2(195, -140), new Vector2(120, 44), bold: true);
            else ConfirmBtn(card, "Segnala", new Vector2(195, -140), new Vector2(120, 44), () => e.Report(l, list));
            if (!string.IsNullOrEmpty(l.authorId)) // the author's profile (back here)
                CardBtn(card, "Autore", Glass, White, new Vector2(65, -140), new Vector2(120, 44), () => OpenProfile(l.authorId, () => ShowCommunity(e, list)), 18);
        }
        Pager(c, new Vector2(600, -505), communityPage, pages0, d => { communityPage += d; ShowCommunity(e, list); });
    }

    // ---------- editor HUD ----------

    public void ShowEditor(LevelEditor e)
    {
        Hide();
        corner = sharp;
        screen = Page.Editor;
        var full = Rect(root, Vector2.zero, Vector2.zero);
        var theme = Worlds.ThemeOf(Mathf.Max(0, e.d.theme));
        var accent = theme.accent;

        // top bar: undo / redo + name on the left, playtest / publish / save / settings / exit on the right
        var tl = Corner(full, new Vector2(0, 1));
        var undo = SmallBtn(tl, "↶ Annulla", new Vector2(110, -55), new Vector2(180, 64), e.Undo);
        var redo = SmallBtn(tl, "↷ Ripeti", new Vector2(300, -55), new Vector2(180, 64), e.Redo);
        undo.interactable = e.CanUndo;
        redo.interactable = e.CanRedo;
        Label(tl, e.editName + (e.dirty ? " *" : ""), 34, White, new Vector2(410, -55), new Vector2(560, 64), TextAnchor.MiddleLeft, true, true);
        var warnings = e.Warnings.Take(3).ToList();
        for (int i = 0; i < warnings.Count; i++)
            Label(tl, "⚠ " + warnings[i], 24, Warn, new Vector2(30, -115 - i * 34), new Vector2(1100, 34), TextAnchor.MiddleLeft, true, true);
        float y = -115 - warnings.Count * 34;
        Label(tl, LevelDraft.HelpOf(e.brush), 22, new Color(1, 1, 1, 0.8f), new Vector2(30, y), new Vector2(1300, 34), TextAnchor.MiddleLeft, false, true);
        var (balls, modules, floors) = e.d.Stats();
        Label(tl, $"Palle {balls}  ·  Moduli {modules}  ·  Piani {floors}", 20, new Color(1, 1, 1, 0.6f), new Vector2(30, y - 32), new Vector2(800, 30), TextAnchor.MiddleLeft, false, true);

        var tr = Corner(full, new Vector2(1, 1));
        bool verified = e.IsVerified;
        foreach (var b in Bar(tr, new Vector2(-535, -55), new Vector2(160, 64), 10, ("▶ Prova", accent, Ink, e.Playtest),
                     ("▶ Da qui", e.placingStart ? accent : Glass, e.placingStart ? Ink : White, e.PlaytestHere),
                     ("Pubblica", verified ? Online : Glass, verified ? Ink : White, e.PublishCurrent), ("Salva", Glass, White, () => e.Save()),
                     ("Livello…", Glass, White, e.Settings), ("Esci", Glass, White, e.Exit)))
            b.GetComponentInChildren<Text>().fontSize = 24;
        Label(tr, verified ? "✓ Verificato: si può pubblicare" : "Da verificare: finiscilo con ▶ Prova per pubblicarlo", 20, verified ? Ok : new Color(1, 1, 1, 0.65f),
            new Vector2(-535, -108), new Vector2(1010, 30), shadow: true);

        // bottom panel: a wooden table rail in the world's colors, diamonds along the top
        var strip = Rect(full, Vector2.zero, Vector2.one);
        strip.anchorMin = Vector2.zero;
        strip.anchorMax = new Vector2(1, 0);
        strip.pivot = new Vector2(0.5f, 0);
        strip.sizeDelta = new Vector2(0, 300);
        strip.anchoredPosition = Vector2.zero;
        var bg = strip.gameObject.AddComponent<Image>();
        bg.color = new Color(theme.darkWood.r * 0.8f, theme.darkWood.g * 0.8f, theme.darkWood.b * 0.8f, 0.96f);
        bg.raycastTarget = true; // clicks on the panel don't paint the table under it
        var rail = Rect(strip, Vector2.zero, Vector2.one);
        rail.anchorMin = new Vector2(0, 1);
        rail.anchorMax = Vector2.one;
        rail.pivot = new Vector2(0.5f, 0);
        rail.sizeDelta = new Vector2(0, 18);
        rail.anchoredPosition = Vector2.zero;
        rail.gameObject.AddComponent<Image>().color = theme.wood;
        var bc = Corner(full, new Vector2(0.5f, 0));
        for (int k = -5; k <= 5; k++) Diamond(bc, new Vector2(k * 180, 309));
        string help = TouchMode
            ? (e.swipe ? "Swipe sì: trascina per disegnare · Due dita insieme spostano · Pizzica e ruota per zoom e giro" : "Tocca per piazzare · Trascina per spostare · Due dita: pizzica e ruota · Gira a sinistra per inclinare")
            : (e.swipe ? "Sinistro disegna · Shift+trascina rettangolo · Ctrl+clic cancella · Destro guarda (+WASD/QE vola) · Rotella premuta sposta · Alt+sinistro gira · Alt+destro o rotella zoom · " +
                         "F secchiello · P pipetta · R/Q ruota · X specchia · G griglia · PagSu/PagGiù piano · T dall'alto · Home inquadra · Ctrl+Z/Y"
                       : "Clic piazza · Trascina sposta la vista · Shift+trascina rettangolo · Ctrl+clic cancella · Destro guarda · Rotella premuta sposta · Alt+sinistro gira · Rotella zoom · R/Q ruota · PagSu/PagGiù piano · Ctrl+Z/Y");
        Fit(Label(bc, help, 19, new Color(1, 1, 1, 0.75f), new Vector2(0, 338), new Vector2(1880, 30), shadow: true), 12);

        // above the panel on the left: Swipe (Geometry Dash: on = dragging paints, off = dragging moves the view),
        // the secchiello switch and the last brushes used
        Toggle(bc, e.swipe ? "Swipe: sì" : "Swipe: no", e.swipe, new Vector2(-820, 392), new Vector2(240, 54), accent, e.ToggleSwipe);
        Toggle(bc, e.fill ? "Secchiello: sì" : "Secchiello", e.fill, new Vector2(-570, 392), new Vector2(240, 54), accent, e.ToggleFill);
        if (e.recent.Count > 0) Label(bc, "Recenti", 20, White, new Vector2(-432, 392), new Vector2(100, 54), TextAnchor.MiddleLeft, true, true);
        for (int i = 0; i < e.recent.Count; i++)
        {
            char rc = e.recent[i];
            bool on = e.brush == rc;
            var b = Btn(bc, "", on ? accent : new Color(0, 0, 0, 0.55f), Ink, new Vector2(-310 + i * 66, 392), new Vector2(60, 60), () => e.PickBrush(rc), corner);
            BrushIcon(b.transform, rc, 48, 0);
        }

        // left edge, like Geometry Dash's zoom: camera buttons for fingers only
        if (TouchMode) // the mouse has its own camera controls (right drag, wheel, Alt+left)
        {
            var cl = Corner(full, Vector2.zero);
            // the orbit knob: drag it to turn / tilt the view (one finger moves the table, so turning never fights moving)
            var knob = Btn(cl, "", PadFace, White, new Vector2(110, 520), new Vector2(150, 150), () => { }, circle);
            Box(knob.transform, White, new Vector2(0, 10), Vector2.one * 70, Icon("lookL")).GetComponent<Image>().type = Image.Type.Simple;
            Label(knob.transform, "Gira", 22, White, new Vector2(0, -46), new Vector2(140, 30), bold: true);
            On(knob.gameObject, EventTriggerType.Drag, p => e.Orbit(p.delta));
            IconBtn(cl, "top", new Vector2(64, 660), e.TopView);
            IconBtn(cl, "frame", new Vector2(156, 660), e.Frame);
            IconBtn(cl, "minus", new Vector2(64, 752), () => e.Zoom(-1));
            IconBtn(cl, "plus", new Vector2(156, 752), () => e.Zoom(1));
        }

        var tabs = new[] { ("Costruisci", "build", LevelEditor.Tab.Build), ("Modifica", "edit", LevelEditor.Tab.Edit), ("Elimina", "erase", LevelEditor.Tab.Delete) };
        for (int i = 0; i < tabs.Length; i++)
        {
            var (s, icon, t) = tabs[i];
            IconTextBtn(bc, icon, s, e.tab == t, new Vector2(-835, 240 - i * 90), new Vector2(200, 76), () => e.SelectTab(t), accent);
        }

        if (e.tab == LevelEditor.Tab.Build) BuildPalette(bc, e, accent);
        else if (e.tab == LevelEditor.Tab.Edit) EditTools(bc, e, accent);
        else DeleteTools(bc, e, accent);

        // right column: floor, rotation, cue start aim, stacking, column
        Stepper(bc, "Piano", e.floor.ToString(), new Vector2(760, 250), d => e.ChangeFloor(d));
        bool oriented = LevelBuilder.IsOriented(e.brush);
        Stepper(bc, "Rotazione", oriented && e.brush == LevelBuilder.Track && e.tilt != 0 ? (e.tilt > 0 ? "su" : "giù") : oriented ? $"{e.SnappedAngle}°" : e.TurningClip ? "pezzo" : "—", new Vector2(760, 174), d => e.Rotate(d * (e.TurningClip ? 90 : LevelDraft.RotateStep)));
        if (e.brush == LevelBuilder.Cannon)
        {
            Stepper(bc, "Gittata", $"{e.power} tile", new Vector2(760, 98), d => e.SetPower(e.power + d)); // W / S too
            Stepper(bc, "Alzata", e.elev == 0 ? "auto" : $"{e.elev}°", new Vector2(760, 392), e.StepElev); // Shift+W / S too, above the panel
        }
        else if (LevelBuilder.Linked(e.brush))
        {
            var v = Stepper(bc, "Colore", e.d.LinkName, new Vector2(760, 98), e.StepLink); // W / S too
            v.fontSize = 20;
            if (e.d.link >= 0) v.color = LevelBuilder.LinkColors[e.d.link];
        }
        else AimSlider(bc, e, new Vector2(760, 98), accent);
        // two big switches side by side, lit when on
        Toggle(bc, "Sovrapponi", e.stack, new Vector2(684, 38), new Vector2(150, 54), accent, e.ToggleStack);
        Toggle(bc, "Colonna", e.column, new Vector2(840, 38), new Vector2(150, 54), accent, e.ToggleColumn);
    }

    // the brush's 3D icon in a button (nothing until LevelEditor.MakeIcons has rendered it)
    static void BrushIcon(Transform button, char c, float size, float y)
    {
        var icon = LevelEditor.Icon(c);
        if (!icon) return;
        var rt = new GameObject("Icon", typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(button, false);
        rt.sizeDelta = Vector2.one * size;
        rt.anchoredPosition = new Vector2(0, y);
        var img = rt.gameObject.AddComponent<RawImage>();
        img.texture = icon;
        img.raycastTarget = false;
    }

    // "Stecca 90°  [----o----]": where the cue aims when the level starts, shown live on the table (CueController.AimPreview).
    // A groove with a notch every 90°, filled in the world's color up to the knob; the knob is a cue ball with an arrow
    // pointing where the cue aims (0 = far side, up on screen)
    void AimSlider(Transform parent, LevelEditor e, Vector2 pos, Color accent)
    {
        const float W = 190;
        var label = Label(parent, $"Stecca {e.d.cueAngle}°", 24, new Color(1, 1, 1, 0.75f), pos + new Vector2(-150, 0), new Vector2(140, 56), TextAnchor.MiddleLeft, true);
        var groove = Box(parent, new Color(0, 0, 0, 0.45f), pos + new Vector2(90, 0), new Vector2(W + 16, 22), round);
        var gi = groove.GetComponent<Image>();
        gi.pixelsPerUnitMultiplier = 2.4f; // rounded ends, not a blob
        gi.raycastTarget = true; // a click on the groove jumps there
        for (int k = 1; k < 4; k++) Box(groove, new Color(1, 1, 1, 0.25f), new Vector2((k / 4f - 0.5f) * W, 0), new Vector2(3, 12), null);
        var fillArea = Rect(groove, Vector2.zero, Vector2.zero);
        fillArea.anchorMin = Vector2.zero;
        fillArea.anchorMax = Vector2.one;
        fillArea.offsetMin = new Vector2(4, 4); // inside the groove
        fillArea.offsetMax = new Vector2(-4, -4);
        var fill = Box(fillArea, accent, Vector2.zero, Vector2.zero, round);
        fill.GetComponent<Image>().pixelsPerUnitMultiplier = 2.8f;
        var area = Rect(groove, Vector2.zero, Vector2.zero);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(8, 0);
        area.offsetMax = new Vector2(-8, 0);
        var knob = Box(area, Cream, Vector2.zero, new Vector2(40, 40), circle);
        var edge = knob.gameObject.AddComponent<Shadow>();
        edge.useGraphicAlpha = false;
        edge.effectColor = Color.Lerp(Cream, Color.black, 0.45f);
        edge.effectDistance = new Vector2(0, -UiPress.Edge);
        var arrow = Box(knob, Ink, Vector2.zero, new Vector2(26, 26), Icon("aimR"));
        arrow.GetComponent<Image>().type = Image.Type.Simple;
        var s = groove.gameObject.AddComponent<Slider>();
        s.fillRect = fill;
        s.handleRect = knob;
        s.targetGraphic = knob.GetComponent<Image>();
        s.wholeNumbers = true;
        s.minValue = 0;
        s.maxValue = 359;
        void Show(float v)
        {
            label.text = Lang.T($"Stecca {v:0}°");
            arrow.localRotation = Quaternion.Euler(0, 0, 90 - v); // aimR points right (90°); clockwise from the far side
        }
        s.SetValueWithoutNotify(e.d.cueAngle);
        Show(e.d.cueAngle);
        s.onValueChanged.AddListener(v => { Show(v); e.SetCueAngle((int)v); });
    }

    // a button with a drawn icon on the left and its name: the tabs and the big tools
    Button IconTextBtn(Transform parent, string icon, string s, bool on, Vector2 pos, Vector2 size, Action click, Color accent)
    {
        var b = Btn(parent, "", on ? accent : Glass, on ? Ink : White, pos, size, click, corner);
        float ic = Mathf.Min(44, size.y - 24);
        Box(b.transform, on ? Ink : White, new Vector2(-size.x / 2 + 16 + ic / 2, 0), Vector2.one * ic, Icon(icon)).GetComponent<Image>().type = Image.Type.Simple;
        Fit(Label(b.transform, s, 24, on ? Ink : White, new Vector2(ic / 2 + 8, 0), new Vector2(size.x - ic - 36, size.y), bold: true), 14);
        return b;
    }

    // a square tool: drawn icon above its name, lit when on (the Modifica tab's row: everything the keys do, for fingers too)
    void ToolTile(Transform parent, string icon, string s, bool on, Vector2 pos, Action click, Color accent, bool can = true)
    {
        var b = Btn(parent, "", on ? accent : Tile, Ink, pos, new Vector2(130, 100), click, corner);
        b.interactable = can;
        var tint = on ? Ink : can ? White : new Color(1, 1, 1, 0.35f);
        Box(b.transform, tint, new Vector2(0, 14), Vector2.one * 48, Icon(icon)).GetComponent<Image>().type = Image.Type.Simple;
        Fit(Label(b.transform, s, 17, tint, new Vector2(0, -34), new Vector2(124, 24), bold: true), 11);
    }

    void BuildPalette(Transform bc, LevelEditor e, Color accent)
    {
        var cats = LevelDraft.Categories;
        for (int i = 0; i < cats.Length; i++)
        {
            int k = i;
            bool on = e.category == i;
            var b = SmallBtn(bc, cats[i], new Vector2(-610 + i * 190, 260), new Vector2(180, 58), () => e.SelectCategory(k));
            b.GetComponent<Image>().color = on ? accent : Glass;
            b.GetComponentInChildren<Text>().color = on ? Ink : White;
        }
        var items = e.category == 1
            ? new[] { ("Bianca", '0') }.Concat(LevelDraft.BallChars.Select((c, i) => (i + 1 == LevelEditor.Goal ? "8 ★" : $"{i + 1}", c)))
                .Concat(LevelDraft.Brushes.Where(b => b.category == 1 && b.c != '0').Select(b => (b.label, b.c))).ToList()
            : LevelDraft.Brushes.Where(b => b.category == e.category).Select(b => (b.label, b.c)).ToList();
        for (int i = 0; i < items.Count; i++)
        {
            var (label, c) = items[i];
            bool on = e.brush == c;
            var pos = new Vector2(-640 + (i % 9) * 140, 168 - (i / 9) * 116);
            var b = Btn(bc, "", on ? accent : Tile, Ink, pos, new Vector2(130, 108), () => e.SetBrush(c), corner);
            BrushIcon(b.transform, c, on ? 84 : 76, 12);
            Label(b.transform, label.Replace(" (R)", ""), 17, on ? Ink : White, new Vector2(0, -40), new Vector2(126, 24), bold: true);
        }
    }

    void EditTools(Transform bc, LevelEditor e, Color accent)
    {
        IconTextBtn(bc, "edit", "Sposta", e.brush == LevelDraft.MoveTool, new Vector2(-590, 225), new Vector2(260, 76), () => e.SetBrush(LevelDraft.MoveTool), accent);
        IconTextBtn(bc, "rect", "Copia / Incolla", e.brush == LevelDraft.CopyTool, new Vector2(-320, 225), new Vector2(260, 76), () => e.SetBrush(LevelDraft.CopyTool), accent);
        if (e.d.clip != null) SmallBtn(bc, "Svuota (Esc)", new Vector2(-80, 225), new Vector2(200, 76), e.CancelClip);
        var clip = e.d.clip;
        string status = clip == null ? "Niente in mano"
            : clip.fine ? "In mano: una palla"
            : $"{(e.d.Moving ? "In mano" : "Appunti")}: {clip.max.x - clip.min.x + 1}×{clip.max.y - clip.min.y + 1} tile";
        Label(bc, status, 24, White, new Vector2(110, 225), new Vector2(440, 40), TextAnchor.MiddleLeft, true);
        string help = e.picking ? "Pipetta: tocca un oggetto sul tavolo per prenderne pennello, angolo e piano."
            : e.brush == LevelDraft.CopyTool ? "Copia: trascina per copiare un'area (tile, piani, palle), poi clic per incollarla, anche più volte o in un altro livello."
            : "Sposta: clic su un ostacolo o una palla per prenderlo (trascina = un'area), poi clic dove lasciarlo. Panno, sponde e buche restano.";
        Label(bc, help, 21, new Color(1, 1, 1, 0.75f), new Vector2(-720, 150), new Vector2(1260, 56), TextAnchor.MiddleLeft)
            .horizontalOverflow = HorizontalWrapMode.Wrap; // stays inside the panel
        int i = 0;
        Vector2 Next() => new Vector2(-655 + i++ * 140, 62);
        bool turnable = e.TurningClip || LevelBuilder.IsOriented(e.buildBrush);
        int step = e.TurningClip ? 90 : LevelDraft.RotateStep;
        ToolTile(bc, "rotL", "Ruota ←", false, Next(), () => e.Rotate(-step), accent, turnable);
        ToolTile(bc, "rotR", "Ruota →", false, Next(), () => e.Rotate(step), accent, turnable);
        ToolTile(bc, "mirror", "Specchia", false, Next(), e.Mirror, accent, e.TurningClip);
        ToolTile(bc, "grid", "Griglia", e.showGrid, Next(), e.ToggleGrid, accent);
        ToolTile(bc, "pick", "Pipetta", e.picking, Next(), e.TogglePick, accent);
        ToolTile(bc, "fill", "Secchiello", e.fill, Next(), e.ToggleFill, accent);
        ToolTile(bc, "rect", "Rettangolo", e.rect, Next(), e.ToggleRect, accent);
        ToolTile(bc, "top", "Dall'alto", false, Next(), e.TopView, accent);
        ToolTile(bc, "frame", "Inquadra", false, Next(), e.Frame, accent);
    }

    void DeleteTools(Transform bc, LevelEditor e, Color accent)
    {
        IconTextBtn(bc, "erase", "Gomma", e.brush == ' ', new Vector2(-590, 225), new Vector2(260, 76), () => e.SetBrush(' '), accent);
        IconTextBtn(bc, "ballX", "Gomma palle", e.brush == LevelDraft.BallEraser, new Vector2(-320, 225), new Vector2(260, 76), () => e.SetBrush(LevelDraft.BallEraser), accent);
        SmallBtn(bc, "Svuota livello", new Vector2(-50, 225), new Vector2(260, 76), e.Clear);
        Label(bc, e.brush == LevelDraft.BallEraser
                ? "Gomma palle: clic o trascina per togliere solo le palle; tavolo e moduli restano (Shift + trascina o Rettangolo = un'area)."
                : "Clic o trascina per cancellare tile, moduli e palle (Shift + trascina = rettangolo, Secchiello = tutta l'area unita). Ctrl + clic cancella con qualunque pennello.\n" +
                  "Con «Sovrapposizione: sì» la gomma toglie solo il modulo in cima alla pila.", 22, new Color(1, 1, 1, 0.75f), new Vector2(-720, 110), new Vector2(1260, 90), TextAnchor.MiddleLeft)
            .horizontalOverflow = HorizontalWrapMode.Wrap;
    }

    // "name  ‹ value ›" in the right column
    Text Stepper(Transform parent, string name, string value, Vector2 pos, Action<int> change)
    {
        Label(parent, name, 24, new Color(1, 1, 1, 0.75f), pos + new Vector2(-150, 0), new Vector2(140, 56), TextAnchor.MiddleLeft, true);
        SmallBtn(parent, "‹", pos + new Vector2(14, 0), new Vector2(70, 66), () => change(-1)).GetComponentInChildren<Text>().fontSize = 44;
        var v = Label(parent, value, 28, White, pos + new Vector2(90, 0), new Vector2(84, 56), bold: true);
        SmallBtn(parent, "›", pos + new Vector2(166, 0), new Vector2(70, 66), () => change(1)).GetComponentInChildren<Text>().fontSize = 44;
        return v;
    }

    // an on / off switch: the world's color when on
    void Toggle(Transform parent, string s, bool on, Vector2 pos, Vector2 size, Color accent, Action click)
    {
        var b = SmallBtn(parent, s, pos, size, click);
        b.GetComponent<Image>().color = on ? accent : new Color(0, 0, 0, 0.55f);
        b.GetComponentInChildren<Text>().color = on ? Ink : White;
    }

    // a round dark slab with a drawn icon (the touch controls' look)
    void IconBtn(Transform parent, string icon, Vector2 pos, Action click)
    {
        var b = Btn(parent, "", PadFace, White, pos, new Vector2(84, 84), click, corner);
        Box(b.transform, White, Vector2.zero, Vector2.one * 44, Icon(icon)).GetComponent<Image>().type = Image.Type.Simple;
    }

    Button SmallBtn(Transform parent, string s, Vector2 pos, Vector2 size, Action click)
    {
        var b = Btn(parent, s, Glass, White, pos, size, click, corner);
        b.GetComponentInChildren<Text>().fontSize = 22;
        return b;
    }

    // ---------- editor cards ----------

    public void ShowEditorSettings(LevelEditor e)
    {
        Hide();
        corner = sharp;
        screen = Page.Editor;
        var dimmer = Box(root, new Color(0, 0, 0, 0.5f), Vector2.zero, Vector2.zero, null);
        dimmer.GetComponent<Image>().raycastTarget = true;
        const float w = 820, h = 900;
        int theme = Mathf.Max(0, e.d.theme);
        var accent = Worlds.ThemeOf(theme).accent;
        var card = Box(dimmer, White, Vector2.zero, new Vector2(w, h));
        Box(card, accent, new Vector2(0, h / 2 - 6), new Vector2(w, 12), null); // a stripe in the table's color: the card reads as a panel, not a bubble
        pop = card;
        popT = 0;
        Label(card, "Impostazioni del livello", 48, Ink, new Vector2(0, h / 2 - 75), new Vector2(w, 70), bold: true);
        Label(card, "Nome", 28, Grey, new Vector2(-w / 2 + 60, 270), new Vector2(200, 50), TextAnchor.MiddleLeft, true);
        var field = Input(card, "Nome del livello", new Vector2(90, 270), new Vector2(520, 80), name: true);
        field.text = e.editName;
        field.onEndEdit.AddListener(e.Rename);
        Background(field);

        void Again(Action change)
        {
            e.Rename(field.text);
            change();
            ShowEditorSettings(e);
        }
        CardRow(card, 165, "Tiri minimi (corona)", e.d.par > 0 ? e.d.par.ToString() : "nessuna", dlt => Again(() => e.SetPar(e.d.par + dlt)));
        CardRow(card, 75, "Falli concessi", e.d.fouls.ToString(), dlt => Again(() => e.SetFouls(e.d.fouls + dlt)));

        // table skin: a small table per world theme (wood rim, felt inside), the chosen one framed in its accent
        Label(card, "Tavolo", 28, Grey, new Vector2(-w / 2 + 60, -5), new Vector2(200, 50), TextAnchor.MiddleLeft, true);
        var themes = Worlds.Themes;
        for (int i = 0; i < themes.Length; i++)
        {
            int k = i;
            bool on = i == theme;
            var x = (i - (themes.Length - 1) / 2f) * 122f;
            if (on) Box(card, themes[i].accent, new Vector2(x, -75), new Vector2(118, 84));
            var b = Btn(card, "", themes[i].wood, Ink, new Vector2(x, -75), new Vector2(104, 70), () => Again(() => e.SetTheme(k)), corner);
            Box(b.transform, themes[i].felt, Vector2.zero, new Vector2(80, 46));
            Label(card, themes[i].name, 20, on ? Ink : Grey, new Vector2(x, -132), new Vector2(120, 28), bold: on);
        }
        Label(card, "Obiettivo: mandare in buca la 8.  Corona = finirlo in al massimo «tiri minimi» tiri.", 22, Grey, new Vector2(0, -195), new Vector2(w - 60, 34));
        Bar(card, new Vector2(0, -270), new Vector2(230, 70), 16, ("Copia testo", Soft, Ink, e.CopyLevel), ("Incolla testo", Soft, Ink, () => { e.PasteLevel(); e.ShowHud(); }),
            ("Esporta file", Soft, Ink, e.ExportCurrent));
        Btn(card, "Chiudi", accent, Ink, new Vector2(0, -h / 2 + 70), new Vector2(260, 80), () => { e.Rename(field.text); e.ShowHud(); }, corner);
    }

    // the name field on the white card: a soft box behind it, or it vanishes
    static void Background(InputField f) => f.GetComponent<Image>().color = Soft;

    void CardRow(Transform card, float y, string name, string value, Action<int> change)
    {
        Label(card, name, 28, Grey, new Vector2(-350, y), new Vector2(360, 60), TextAnchor.MiddleLeft, true);
        var minus = Btn(card, "‹", Soft, Ink, new Vector2(90, y), new Vector2(70, 70), () => change(-1), corner);
        minus.GetComponentInChildren<Text>().fontSize = 44;
        Label(card, value, 30, Ink, new Vector2(215, y), new Vector2(180, 60), bold: true);
        var plus = Btn(card, "›", Soft, Ink, new Vector2(340, y), new Vector2(70, 70), () => change(1), corner);
        plus.GetComponentInChildren<Text>().fontSize = 44;
    }

    public void ShowEditorExit(Action saveAndExit, Action exit, Action cancel)
    {
        Hide();
        corner = sharp;
        screen = Page.Editor;
        var dimmer = Box(root, new Color(0, 0, 0, 0.5f), Vector2.zero, Vector2.zero, null);
        dimmer.GetComponent<Image>().raycastTarget = true;
        const float w = 640, h = 520;
        var card = Box(dimmer, White, Vector2.zero, new Vector2(w, h));
        pop = card;
        popT = 0;
        Label(card, "Modifiche non salvate", 48, Ink, new Vector2(0, h / 2 - 80), new Vector2(w, 70), bold: true);
        Btn(card, "Salva ed esci", Worlds.ThemeOf(0).accent, Ink, new Vector2(0, 60), new Vector2(420, 84), saveAndExit, corner);
        Btn(card, "Esci senza salvare", Soft, Ink, new Vector2(0, -45), new Vector2(420, 84), exit, corner);
        Btn(card, "Annulla", Soft, Ink, new Vector2(0, -150), new Vector2(420, 84), cancel, corner);
    }

    // ---------- user level results ----------

    public void ShowCustomResults(string name, int shots, int par, int attempts, int lives, float seconds, Action again, Action back)
    {
        Hide();
        corner = sharp;
        var dimmer = Box(root, new Color(0, 0, 0, 0.45f), Vector2.zero, Vector2.zero, null);
        const float w = 760, h = 500;
        var card = Box(dimmer, White, new Vector2(0, -20), new Vector2(w, h));
        pop = card;
        popT = 0;
        var ball = Rect(card, new Vector2(0, h / 2), Vector2.one * 150);
        AddModel(ball, BallArt.Material(LevelEditor.Goal)).spin = true;
        if (Rules.Crown(shots, par)) CrownOutline(ball);
        Label(card, "Livello completato!", 52, Ink, new Vector2(0, h / 2 - 125), new Vector2(w, 70), bold: true);
        Label(card, name, 28, Grey, new Vector2(0, h / 2 - 175), new Vector2(w, 40));
        var stats = new[] { (par > 0 ? $"Tiri (corona: {par})" : "Tiri", shots.ToString()), ("Vite usate", lives.ToString()), ("Tentativi", attempts.ToString()),
            ("Tempo", $"{(int)seconds / 60}:{(int)seconds % 60:00}") };
        for (int i = 0; i < stats.Length; i++)
        {
            var x = (i - (stats.Length - 1) / 2f) * 175f;
            Box(card, lives > 0 && i == 1 ? new Color(1f, 0.9f, 0.75f) : Soft, new Vector2(x, -20), new Vector2(165, 140));
            Label(card, stats[i].Item2, 56, Ink, new Vector2(x, 0), new Vector2(165, 80), bold: true);
            Label(card, stats[i].Item1, 20, Grey, new Vector2(x, -60), new Vector2(165, 36));
        }
        Btn(card, "Esci", Soft, Ink, new Vector2(-140, -h / 2 + 70), new Vector2(240, 76), back, corner);
        Btn(card, "Rigioca", Worlds.ThemeOf(0).accent, Ink, new Vector2(140, -h / 2 + 70), new Vector2(240, 76), again, corner);
    }
}
