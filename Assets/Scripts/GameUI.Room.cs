using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// The room's screens and door (MenuView): pages drawn on world-space canvases in the room instead of the screen canvas
// (the champion poster = the profile, the PC = multiplayer, friends, players online, community), the camera flying in
// front of them; the door of "Crea livelli" that opens and lets the camera in. Invites to a game (Social.cs).
public partial class GameUI
{
    RectTransform screenRoot; // the screen canvas; `root` is it, or a screen in the room while a page is drawn there

    /// <summary>The page being built goes on this screen in the room (emptied first); false = not there (other scenes).</summary>
    bool OnSurface(RectTransform s)
    {
        if (!s || !s.gameObject.activeInHierarchy) return false;
        foreach (Transform c in s) Destroy(c.gameObject);
        root = s;
        return true;
    }

    /// <summary>The page goes in the PC's XP window as app `app` (0 Biliardo Online, 1 Amici, 2 Online, 3 Community; -1 = desktop).</summary>
    bool OnPc(int app)
    {
        if (!view || !OnSurface(view.pcScreen)) return false;
        XpShow(app);
        return true;
    }

    bool OnRoomScreen => root != screenRoot;

    // the room's screens get their camera (clicks) and the PC its XP desktop, once
    void WireRoom()
    {
        screenRoot = root;
        if (!view) return;
        foreach (var s in new[] { view.posterScreen, view.pcScreen })
            if (s && s.GetComponentInParent<Canvas>() is { } c) c.worldCamera = cam;
        BuildXp();
    }

    /// <summary>"Crea livelli" / Esc on the community: back where it came from.</summary>
    public void LeaveCommunity() => myLevelsBack?.Invoke();

    // ---------- camera ----------

    // in front of a screen in the room, filling the view
    void SurfacePose(RectTransform s, Camera c, out Vector3 pos, out Quaternion rot, out float fov)
    {
        fov = 40;
        var r = s.rect;
        var canvas = (RectTransform)s.GetComponentInParent<Canvas>().transform; // the whole screen, tab bar included
        var cr = canvas.rect;
        var center = canvas.TransformPoint(cr.center);
        float halfH = cr.height * canvas.lossyScale.y / 2, halfW = cr.width * canvas.lossyScale.x / 2, t = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
        float d = Mathf.Max(halfH / t, halfW / (t * c.aspect)) * 1.15f;
        rot = Quaternion.LookRotation(canvas.forward, canvas.up);
        pos = center - canvas.forward * d;
    }

    // ---------- the door of "Crea livelli" ----------

    float doorT;
    bool doorDone;
    const float DoorOpen = 0.8f, DoorPush = 0.8f; // seconds: the leaf swings open, then the camera goes in

    void EnterDoor()
    {
        if (!view || !view.doorHinge) { onCreate?.Invoke(); return; }
        Hide();
        screen = Page.Door;
        doorT = 0;
        doorDone = false;
    }

    // the leaf opens toward the room once the camera is in front, then the camera goes into the dark opening and the editor loads
    void DoorUpdate(float dt)
    {
        doorT += dt;
        float open = Mathf.SmoothStep(0, 1, (doorT - FlyTime) / DoorOpen);
        view.doorHinge.localRotation = Quaternion.Euler(0, -100 * open, 0);
        if (!doorDone && doorT > FlyTime + DoorOpen + DoorPush)
        {
            doorDone = true;
            onCreate?.Invoke();
        }
    }

    void DoorPose(Camera c, out Vector3 pos, out Quaternion rot, out float fov)
    {
        var door = view.doorHinge.parent;
        fov = 50;
        var mid = door.position + Vector3.up * 1.075f * 7 + door.forward * 0.06f; // the middle of the opening
        float u = Mathf.Clamp01((doorT - FlyTime - DoorOpen) / DoorPush);
        float d = Mathf.Lerp(16, 0.3f, u * u * u); // eases in: a step, then into the dark
        pos = mid + door.forward * d;
        rot = Quaternion.LookRotation(-door.forward);
    }

    // ---------- the champion poster ----------

    Profile.View posterCache; // your profile for the poster at rest
    bool posterAsked;

    // the poster and the PC when no page is on them: the champion card, the social's welcome
    void RoomIdle()
    {
        if (!view) return;
        if (view.posterScreen && root != view.posterScreen && view.posterScreen.childCount == 0)
        {
            if (posterCache == null && !posterAsked) FetchPoster();
            var keep = root;
            root = view.posterScreen;
            Poster(posterCache, null, null);
            root = keep;
        }
        XpUpdate(); // the PC at rest: its desktop
    }

    async void FetchPoster()
    {
        posterAsked = true;
        try
        {
            posterCache = await Profile.Get();
            if (view && view.posterScreen && root != view.posterScreen) { foreach (Transform t in view.posterScreen) Destroy(t.gameObject); RoomIdle(); }
        }
        catch { /* offline: the poster stays with what it has */ }
    }

    // the poster (1080 x 1620): "CAMPIONE IN CARICA", the name, the title, the numbers; when it's yours and open (back != null)
    // also the settings: name, visibility, friend code, friends, account
    void Poster(Profile.View v, string user, Action back)
    {
        var full = Rect(root, Vector2.zero, Vector2.zero);
        var c = Corner(full, new Vector2(0.5f, 0.5f));
        var gold = new Color(1f, 0.8f, 0.35f);
        bool open = back != null;
        Box(c, gold, new Vector2(0, 700), new Vector2(980, 8));
        Label(c, Rules.Title(WorldsBeaten(v)), 88, gold, new Vector2(0, 620), new Vector2(1040, 110), bold: true, shadow: true, f: TitleFont);
        Box(c, gold, new Vector2(0, 500), new Vector2(980, 8));
        string name = v == null ? "…" : string.IsNullOrEmpty(v.name) ? "Senza nome" : v.name;
        Label(c, name.ToUpperInvariant(), 110, White, new Vector2(0, 390), new Vector2(1040, 140), bold: true, shadow: true, f: TitleFont);
        if (v == null) { if (open) Label(c, "Carico il profilo…", 40, White, new Vector2(0, 200), new Vector2(1000, 60)); return; }
        if (v.hidden)
        {
            Label(c, v.missing ? "Nessun profilo" : "Profilo privato", 50, White, new Vector2(0, 200), new Vector2(1000, 60), bold: true);
            if (open) Btn(c, "Indietro", Glass, White, new Vector2(0, -700), new Vector2(300, 80), back, corner);
            return;
        }

        // the record: levels per world, crowns, hard, coins
        var s = v.summary ?? new CloudSync.Stats { worlds = new int[0] };
        float y = 290;
        void Row(string label, string value)
        {
            Label(c, label, 34, new Color(1, 1, 1, 0.8f), new Vector2(-180, y), new Vector2(560, 50), TextAnchor.MiddleLeft);
            Label(c, value, 40, gold, new Vector2(330, y), new Vector2(260, 50), TextAnchor.MiddleRight, true);
            y -= 46;
        }
        for (int w = 0; w < Mathf.Min(s.worlds?.Length ?? 0, Worlds.Themes.Length); w++) Row(Lang.T(Worlds.Themes[w].tournament), $"{s.worlds[w]} / {Worlds.LevelsPerWorld}");
        Row("Corone", s.crowns.ToString());
        Row("Livelli in difficile", s.hard.ToString());
        Row("Livelli nella Community", v.levels.Count.ToString());
        if (!open)
        {
            Label(c, "★ ★ ★", 70, gold, new Vector2(0, -620), new Vector2(1000, 90), bold: true);
            return;
        }

        Action again = () => OpenProfile(v.Mine ? null : v.id, back);
        y -= 20;
        Box(c, gold, new Vector2(0, y), new Vector2(980, 4));
        y -= 55;
        if (!v.Mine)
        {
            if (v.isFriend) CardBtn(c, "Togli amico", Glass, White, new Vector2(-200, y), new Vector2(340, 70), () => OpenProfileAfter(Profile.RemoveFriend(v.id), again), 26);
            else CardBtn(c, "Aggiungi amico", Online, Ink, new Vector2(-200, y), new Vector2(340, 70), () => ProfileCall(Social.AddFriend(v.id), back, "Amico aggiunto"), 26);
            CardBtn(c, "Invita a giocare", Online, Ink, new Vector2(200, y), new Vector2(340, 70), () => InviteToGame(v.id, v.name), 26);
            Btn(c, "Indietro", Glass, White, new Vector2(0, -700), new Vector2(300, 80), back, corner);
            return;
        }
        // yours: name, visibility, friend code, add a friend, friends, account
        var nameField = Input(c, "Il tuo nome", new Vector2(-110, y), new Vector2(560, 70), name: true);
        nameField.characterLimit = 20;
        nameField.text = v.name ?? "";
        CardBtn(c, "Salva nome", Glass, White, new Vector2(320, y), new Vector2(240, 70), () => ProfileCall(Profile.SetName(nameField.text), back, "Nome salvato"), 24);
        y -= 80;
        for (int i = 0; i < Profile.Visibilities.Length; i++)
        {
            var (key, label) = Profile.Visibilities[i];
            bool on = v.visibility == key;
            CardBtn(c, label, on ? Online : Glass, on ? Ink : White, new Vector2(-300 + i * 300, y), new Vector2(280, 60), () => ProfileCall(Profile.SetVisibility(key), back), 24);
        }
        y -= 75;
        Label(c, "Codice amico:", 32, new Color(1, 1, 1, 0.8f), new Vector2(-200, y), new Vector2(400, 60), TextAnchor.MiddleLeft);
        Label(c, v.code, 52, gold, new Vector2(170, y), new Vector2(360, 60), bold: true, shadow: true);
        y -= 80;
        var codeField = Input(c, "Codice", new Vector2(-150, y), new Vector2(420, 70));
        codeField.characterLimit = 6;
        CardBtn(c, "Aggiungi amico", Online, Ink, new Vector2(270, y), new Vector2(320, 70), () => ProfileCall(Profile.AddFriend(codeField.text), back, "Amico aggiunto"), 24);
        y -= 70;
        Label(c, $"Amici ({v.friends.Count})", 32, White, new Vector2(0, y), new Vector2(900, 50), bold: true);
        foreach (var f in v.friends.Take(2))
        {
            y -= 56;
            CardBtn(c, f.name, Glass, White, new Vector2(0, y), new Vector2(800, 50), () => OpenProfile(f.id, again), 24);
        }
        // account, at the bottom
        float ay = -690;
        if (!string.IsNullOrEmpty(user)) Label(c, $"Account: {user}", 28, new Color(1, 1, 1, 0.75f), new Vector2(0, ay), new Vector2(1000, 44));
        else
        {
            var userField = AccountField(c, "Nome utente", new Vector2(-310, ay), false);
            var passField = AccountField(c, "Password", new Vector2(-30, ay), true);
            async void Account(bool login)
            {
                try
                {
                    if (login) await Profile.Login(userField.text, passField.text);
                    else await Profile.Link(userField.text, passField.text);
                    Toast(login ? "Accesso fatto: i progressi si uniscono" : "Account collegato");
                    OpenProfile(null, back);
                }
                catch (Exception ex) { Toast("Non riesco: " + (ex.Message.Length > 80 ? ex.Message[..80] + "…" : ex.Message)); }
            }
            CardBtn(c, "Collega", Online, Ink, new Vector2(240, ay), new Vector2(160, 60), () => Account(false), 22);
            CardBtn(c, "Accedi", Glass, White, new Vector2(410, ay), new Vector2(160, 60), () => Account(true), 22);
        }
        Btn(c, "Indietro", Glass, White, new Vector2(0, -770), new Vector2(300, 70), back, corner);
        posterCache = v; // the poster at rest shows the latest
    }

    // worlds with every level beaten: the poster's title (Rules.Title)
    static int WorldsBeaten(Profile.View v) => v?.summary?.worlds?.Count(n => n >= Worlds.LevelsPerWorld) ?? 0;

    // ---------- the PC: friends, players online, invites ----------

    int socialRequest;

    async void ShowFriends()
    {
        int request = ++socialRequest;
        SocialPage(1, "Amici", null);
        try
        {
            var v = await Profile.Get();
            if (request == socialRequest && screen == Page.Social)
                SocialPage(1, "Amici", v.friends.Select(f => new Social.Player { id = f.id, name = f.name, isFriend = true }).ToList(),
                    "Nessun amico: aggiungili con il loro codice dalla locandina, o dalla scheda Online");
        }
        catch (Exception ex) { if (request == socialRequest) Toast("Non riesco: " + Short(ex)); }
    }

    async void ShowOnlinePlayers(string search)
    {
        int request = ++socialRequest;
        var field = SocialPage(2, "Giocatori online", null);
        if (field) field.text = search;
        try
        {
            var list = await Social.Online(search);
            if (request != socialRequest || screen != Page.Social) return;
            field = SocialPage(2, "Giocatori online", list, "Nessuno online adesso" + (search != "" ? " con questo nome" : ""));
            if (field) field.text = search;
        }
        catch (Exception ex) { if (request == socialRequest) Toast("Non riesco: " + Short(ex)); }
    }

    static string Short(Exception ex) => ex.Message.Length > 80 ? ex.Message[..80] + "…" : ex.Message;

    // a list of players on the PC (list null = loading): name, profile, invite, add as a friend; tab 2 has the search field
    InputField SocialPage(int tab, string title, List<Social.Player> list, string empty = null)
    {
        Hide();
        bool pc = OnPc(tab);
        screen = Page.Social;
        if (pc)
        {
            string st = list == null ? "Carico…" : $"{list.Count} giocatori";
            XpShell(st, title, out var tool, out var pane, out var content);
            InputField searchBox = null;
            XpToolBtn(tool, "Desktop", 95, 150, ShowDesktop);
            XpToolBtn(tool, "Aggiorna", 255, 145, () => { if (tab == 1) ShowFriends(); else ShowOnlinePlayers(searchBox ? searchBox.text : ""); });
            XpToolBtn(tool, "Amici", 415, 140, ShowFriends, tab == 1 ? XpBtnStyle.Blue : XpBtnStyle.Normal);
            XpToolBtn(tool, "Giocatori online", 600, 200, () => ShowOnlinePlayers(""), tab == 2 ? XpBtnStyle.Blue : XpBtnStyle.Normal);
            XpToolBtn(tool, "Biliardo Online", 810, 190, () => ShowMultiplayer(null));
            XpToolBtn(tool, "Esci dal PC", -115, 185, ShowHome);

            var c1 = XpTaskCard(pane, title, 20, 250);
            var desc = XpRawLabel(c1, tab == 1 ? "Invita un amico a giocare o guarda il suo profilo."
                : "Cerca giocatori connessi adesso, aggiungili agli amici o invitali.", 20, Color.black, new Vector2(0, 32), new Vector2(344, 84));
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;
            desc.verticalOverflow = VerticalWrapMode.Truncate;
            if (tab == 1) XpBtn(c1, "Giocatori online", new Vector2(0, -56), new Vector2(344, 54), () => ShowOnlinePlayers(""), XpBtnStyle.Blue, 21);
            else XpBtn(c1, "Amici", new Vector2(0, -56), new Vector2(344, 54), ShowFriends, XpBtnStyle.Blue, 21);

            var c2 = XpTaskCard(pane, "Il mio stato", 294, 130);
            XpRawBox(c2, new Color(0.2f, 0.72f, 0.25f), new Vector2(-130, 0), new Vector2(22, 22), circle);
            XpRawLabel(c2, "Online", 22, Color.black, new Vector2(-104, 0), new Vector2(220, 36), TextAnchor.MiddleLeft, true);

            if (tab == 2)
            {
                var bar = XpRawBox(content, XpGroupBg, new Vector2(0, 424), new Vector2(1560, 82), sharp);
                XpBorder(bar.GetComponent<Image>(), XpGroupBorder);
                XpRawLabel(bar, "Cerca:", 22, XpBlueText, new Vector2(-745, 0), new Vector2(120, 44), TextAnchor.MiddleLeft, true);
                searchBox = XpInputField(bar, "Cerca un nome", new Vector2(-85, 0), new Vector2(1020, 56), 25);
                var f = searchBox;
                XpBtn(bar, "Cerca", new Vector2(580, 0), new Vector2(220, 56), () => ShowOnlinePlayers(f.text), XpBtnStyle.Blue, 22);
                searchBox.onSubmit.AddListener(ShowOnlinePlayers);
            }

            var listBody = XpListView(content, tab == 2 ? new Vector2(0, -45) : Vector2.zero,
                tab == 2 ? new Vector2(1560, 820) : new Vector2(1560, 910),
                ("Giocatore", -730, 740, TextAnchor.MiddleLeft), ("Azioni", 360, 700, TextAnchor.MiddleCenter));

            if (list == null) { XpRawLabel(listBody, "Carico…", 30, Grey, new Vector2(0, 30), new Vector2(1200, 50), bold: true); return searchBox; }
            if (list.Count == 0)
            {
                var eLbl = XpRawLabel(listBody, empty, 26, Grey, new Vector2(0, 30), new Vector2(1380, 90));
                eLbl.horizontalOverflow = HorizontalWrapMode.Wrap;
                return searchBox;
            }

            float topY = tab == 2 ? 335 : 380;
            const float rowH = 86;
            int idx = 0;
            foreach (var p in list.Take(8))
            {
                float ry = topY - idx * rowH;
                var row = XpRawBox(listBody, idx % 2 == 1 ? XpRowAlt : Color.white, new Vector2(0, ry), new Vector2(1552, rowH - 2));
                var sep = XpRawBox(row, new Color(0.88f, 0.9f, 0.94f), new Vector2(0, -(rowH - 2) / 2f + 1), new Vector2(1552, 2));
                sep.GetComponent<Image>().raycastTarget = false;
                XpRawBox(row, p.isFriend ? new Color(0.2f, 0.72f, 0.25f) : XpHover, new Vector2(-726, 0), new Vector2(22, 22), circle);
                XpRawLabel(row, p.name, 26, Color.black, new Vector2(-695, 0), new Vector2(560, 50), TextAnchor.MiddleLeft, true);
                if (p.isFriend && tab == 2)
                {
                    var tag = XpRawBox(row, XpCardBody, new Vector2(-80, 0), new Vector2(118, 36), sharp);
                    XpBorder(tag.GetComponent<Image>(), XpField);
                    XpRawLabel(tag, "amico", 19, XpBlueText, Vector2.zero, new Vector2(110, 34), bold: true);
                }
                var id = p.id;
                var who = p.name;
                XpBtn(row, "Profilo", new Vector2(190, 0), new Vector2(165, 52), () =>
                {
                    string q = searchBox ? searchBox.text : "";
                    OpenProfile(id, () => { if (tab == 1) ShowFriends(); else ShowOnlinePlayers(q); });
                }, XpBtnStyle.Normal, 21);
                XpBtn(row, "Invita", new Vector2(375, 0), new Vector2(165, 52), () => InviteToGame(id, who), XpBtnStyle.Primary, 21);
                if (!p.isFriend)
                    XpBtn(row, "+ Amico", new Vector2(560, 0), new Vector2(165, 52), () => AddOnlineFriend(id), XpBtnStyle.Blue, 21);
                idx++;
            }
            return searchBox;
        }

        var full = Rect(root, Vector2.zero, Vector2.zero);
        var top = Corner(full, new Vector2(0, 1));
        Label(top, title, 76, White, new Vector2(90, -100), new Vector2(1200, 90), TextAnchor.MiddleLeft, true, true, TitleFont);
        var c = Corner(full, new Vector2(0.5f, 0.5f));
        InputField field = null;
        if (tab == 2)
        {
            field = Input(c, "Cerca un nome", new Vector2(-120, 300), new Vector2(700, 80));
            var f = field;
            Btn(c, "Cerca", Online, Ink, new Vector2(370, 300), new Vector2(220, 80), () => ShowOnlinePlayers(f.text), corner);
            field.onSubmit.AddListener(ShowOnlinePlayers);
        }
        float y = tab == 2 ? 190 : 300;
        if (list == null) { Label(c, "Carico…", 40, White, new Vector2(0, y - 60), new Vector2(1200, 60)); return field; }
        if (list.Count == 0) { Label(c, empty, 34, new Color(1, 1, 1, 0.75f), new Vector2(0, y - 60), new Vector2(1500, 60)); return field; }
        foreach (var p in list.Take(8))
        {
            Box(c, new Color(1, 1, 1, 0.08f), new Vector2(0, y), new Vector2(1500, 76));
            Label(c, p.name + (p.isFriend && tab == 2 ? "   · amico" : ""), 36, White, new Vector2(-380, y), new Vector2(700, 76), TextAnchor.MiddleLeft, true);
            var id = p.id;
            var who = p.name;
            CardBtn(c, "Profilo", Glass, White, new Vector2(240, y), new Vector2(170, 56), () => OpenProfile(id, () => ShowFriends()), 24);
            CardBtn(c, "Invita", Online, Ink, new Vector2(430, y), new Vector2(170, 56), () => InviteToGame(id, who), 24);
            if (!p.isFriend)
                CardBtn(c, "+ Amico", Glass, White, new Vector2(620, y), new Vector2(170, 56), () => AddOnlineFriend(id), 24);
            y -= 88;
        }
        return field;
    }

    async void AddOnlineFriend(string id)
    {
        try { await Social.AddFriend(id); Toast("Amico aggiunto"); }
        catch (Exception ex) { Toast("Non riesco: " + Short(ex)); }
    }

    // invite = make an 8-ball game and, once its lobby has a code, send the invite (ShowLobby)
    readonly List<(string id, string name)> pendingInvites = new();

    void InviteToGame(string id, string name)
    {
        if (!pendingInvites.Any(p => p.id == id)) pendingInvites.Add((id, name));
        Toast("Creo la partita per " + name + "…");
        onHost?.Invoke(MultiplayerGame.Game.Eight);
    }

    async void SendInvites(string code)
    {
        var list = pendingInvites.ToList();
        pendingInvites.Clear();
        foreach (var (id, name) in list)
            try { await Social.SendInvite(id, code); Toast("Invito mandato a " + name); }
            catch (Exception ex) { Toast("Invito non mandato: " + Short(ex)); }
    }

    // "I'm online" every Social.PingEvery seconds; an invite that comes back pops up
    float pingT = Social.PingEvery - 3;
    bool pinging;

    async void PingUpdate(float dt)
    {
        pingT += dt;
        if (pinging || pingT < Social.PingEvery || Application.internetReachability == NetworkReachability.NotReachable) return;
        pingT = 0;
        pinging = true;
        try { if (await Social.Ping() is { } inv) ShowInvite(inv); }
        catch { /* offline or not deployed yet: try again later */ }
        pinging = false;
    }

    // a card at the top of the screen: "<name> ti invita a giocare", Entra (joins with its code) / No; gone after 30 s
    void ShowInvite(Social.Invite inv)
    {
        var card = Box(Corner(toasts, new Vector2(0.5f, 1)), new Color(0.05f, 0.07f, 0.12f, 0.95f), new Vector2(0, -110), new Vector2(900, 150));
        Label(card, $"{inv.from} ti invita a giocare", 38, White, new Vector2(0, 30), new Vector2(860, 60), bold: true);
        var go = card.gameObject;
        CardBtn(card, "Entra", Online, Ink, new Vector2(-120, -35), new Vector2(200, 56), () => { Destroy(go); onJoin?.Invoke(inv.code); }, 26);
        CardBtn(card, "No", Glass, White, new Vector2(120, -35), new Vector2(200, 56), () => Destroy(go), 26);
        Destroy(go, 30);
        Sfx.Play(Sfx.Kind.Click, 1);
    }
}
