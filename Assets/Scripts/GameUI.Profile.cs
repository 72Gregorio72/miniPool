using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// Player profile (Profile.cs, Geometry Dash style): name, levels beaten per world, crowns, hard, coins, the skins in use in 3D
// (cue ball, cue, table), levels published in the Community. Your own one also has the visibility, the friend code, the
// friends (a click opens theirs) and the account (username + password to play on another device). From the home's
// "Profilo" button and from a Community card's "Autore".
public partial class GameUI
{
    Action profileBack;
    int profileRequest; // a newer request wins

    // home, top right: the equipped cue ball + "Profilo"
    void ProfileButton() =>
        BallBtn(Corner(Rect(root, Vector2.zero, Vector2.zero), new Vector2(1, 1)), "Profilo", 0, new Vector2(-170, -80), new Vector2(260, 76), () => OpenProfile(null, ShowHome));

    /// <summary>Loads a profile (null = yours) and shows it; back = where Indietro / Esc go.</summary>
    public async void OpenProfile(string id, Action back)
    {
        int request = ++profileRequest;
        ShowProfile(null, null, back);
        try
        {
            var v = await Profile.Get(id);
            string user = v.Mine ? await Profile.Username() : null;
            if (request == profileRequest && screen == Page.Profile) ShowProfile(v, user, back);
        }
        catch (Exception ex)
        {
            if (request != profileRequest || screen != Page.Profile) return;
            Toast("Profilo non raggiungibile: " + (ex.Message.Length > 80 ? ex.Message[..80] + "…" : ex.Message));
            back();
        }
    }

    // after a change on the server: the profile it sent back
    async void ProfileCall(System.Threading.Tasks.Task<Profile.View> call, Action back, string done = null)
    {
        try
        {
            var v = await call;
            if (done != null) Toast(done);
            if (screen == Page.Profile) ShowProfile(v, v.Mine ? await Profile.Username() : null, back);
        }
        catch (Exception ex) { Toast("Non riesco: " + (ex.Message.Length > 80 ? ex.Message[..80] + "…" : ex.Message)); }
    }

    // a change whose answer is your own profile, while another one is shown: then show that one again
    async void OpenProfileAfter(System.Threading.Tasks.Task<Profile.View> call, Action again)
    {
        try { await call; Toast("Amico tolto"); again(); }
        catch (Exception ex) { Toast("Non riesco: " + (ex.Message.Length > 80 ? ex.Message[..80] + "…" : ex.Message)); }
    }

    // v null = loading; user = the account's username (null = anonymous, only this device)
    void ShowProfile(Profile.View v, string user, Action back)
    {
        Hide();
        if (view && OnSurface(view.posterScreen)) // the champion poster on the wall
        {
            corner = sharp;
            screen = Page.Profile;
            profileBack = back;
            Poster(v, user, back);
            return;
        }
        corner = sharp;
        screen = Page.Profile;
        profileBack = back;
        var full = Rect(root, Vector2.zero, Vector2.zero);
        Box(full, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, null);
        var top = Corner(full, new Vector2(0, 1));
        Label(top, "P R O F I L O", 26, new Color(1, 1, 1, 0.7f), new Vector2(90, -70), new Vector2(600, 40), TextAnchor.MiddleLeft, true, true);
        Label(top, v == null ? "…" : string.IsNullOrEmpty(v.name) ? "Senza nome" : v.name, 76, White, new Vector2(90, -135), new Vector2(1000, 90), TextAnchor.MiddleLeft, true, true, TitleFont);
        var tr = Corner(full, new Vector2(1, 1));
        Btn(tr, "Indietro", Glass, White, new Vector2(-170, -80), new Vector2(220, 70), back, corner);
        var c = Corner(full, new Vector2(0.5f, 0.5f));
        if (v == null) { Label(c, "Carico il profilo…", 40, White, new Vector2(0, 60), new Vector2(1200, 60), bold: true, shadow: true); return; }
        Action again = () => OpenProfile(v.Mine ? null : v.id, back);
        if (!v.Mine && v.isFriend)
            Btn(tr, "Togli amico", Glass, White, new Vector2(-430, -80), new Vector2(260, 70), () => { OpenProfileAfter(Profile.RemoveFriend(v.id), again); }, corner);
        if (v.hidden)
        {
            Label(c, v.missing ? "Questo giocatore non ha ancora un profilo" : "Profilo privato", 44, White, new Vector2(0, 60), new Vector2(1400, 60), bold: true, shadow: true);
            return;
        }

        var s = v.summary ?? new CloudSync.Stats { worlds = new int[0] };
        // left: the skins in use, in 3D
        float lx = -640;
        Label(c, "Preset", 30, White, new Vector2(lx, 330), new Vector2(400, 40), bold: true, shadow: true);
        int skin = Mathf.Clamp(s.skin, 0, BallArt.Skins.Length - 1), cueSkin = Mathf.Clamp(s.cue, 0, BallArt.Cues.Length - 1), table = Mathf.Clamp(s.table, 0, Worlds.Themes.Length - 1);
        var ball = Rect(c, new Vector2(lx - 90, 190), Vector2.one * 170);
        AddModel(ball, BallArt.CueMaterial(skin)).spin = true;
        Label(c, BallArt.Skins[skin].name, 22, new Color(1, 1, 1, 0.75f), new Vector2(lx - 90, 85), new Vector2(200, 30), bold: true, shadow: true);
        AddCueModel(Rect(c, new Vector2(lx + 100, 175), new Vector2(40, 240)), cueSkin);
        Label(c, BallArt.Cues[cueSkin].name, 22, new Color(1, 1, 1, 0.75f), new Vector2(lx + 100, 40), new Vector2(200, 30), bold: true, shadow: true);
        var frame = Box(c, Ink, new Vector2(lx, -150), new Vector2(380, 250));
        var theme = Worlds.ThemeOf(table);
        LevelBuilder.SetTheme(theme); // the preview in that table's colors (materials are cached by color)
        var img = Rect(frame, Vector2.zero, new Vector2(372, 242)).gameObject.AddComponent<RawImage>();
        img.texture = PiecePreview(Resources.Load<TextAsset>("PoolTable").text, 7, theme.sky);
        img.raycastTarget = false;
        LevelBuilder.SetTheme(Worlds.ThemeOf(0));
        Label(c, "Tavolo: " + Lang.T(theme.tournament), 22, new Color(1, 1, 1, 0.75f), new Vector2(lx, -300), new Vector2(400, 30), bold: true, shadow: true);

        // middle: the numbers, then the published levels
        float mx = -90, y = 330;
        Label(c, "Progressi", 30, White, new Vector2(mx, y), new Vector2(460, 40), bold: true, shadow: true);
        void Row(string name, string value)
        {
            y -= 50;
            Box(c, Tile, new Vector2(mx, y), new Vector2(460, 44));
            Label(c, name, 24, new Color(1, 1, 1, 0.8f), new Vector2(mx - 70, y), new Vector2(300, 44), TextAnchor.MiddleLeft);
            Label(c, value, 26, White, new Vector2(mx + 150, y), new Vector2(140, 44), TextAnchor.MiddleRight, true);
        }
        for (int w = 0; w < Mathf.Min(s.worlds?.Length ?? 0, Worlds.Themes.Length); w++) Row(Lang.T(Worlds.Themes[w].tournament), $"{s.worlds[w]} / {Worlds.LevelsPerWorld}");
        Row("Corone", s.crowns.ToString());
        Row("Livelli in difficile", s.hard.ToString());
        Row("Monete", s.coins.ToString());
        y -= 70;
        Label(c, $"Livelli nella Community ({v.levels.Count})", 26, White, new Vector2(mx, y), new Vector2(460, 40), bold: true, shadow: true);
        foreach (var l in v.levels.Take(Mathf.Max(0, (int)((y + 480) / 44))))
        {
            y -= 44;
            Label(c, l.name, 22, new Color(1, 1, 1, 0.8f), new Vector2(mx - 70, y), new Vector2(300, 40), TextAnchor.MiddleLeft);
            Label(c, $"♥ {l.likes}  ▶ {l.plays}", 20, new Color(1, 1, 1, 0.6f), new Vector2(mx + 150, y), new Vector2(160, 40), TextAnchor.MiddleRight);
        }
        if (!v.Mine) return;

        // right: name, visibility, friend code, friends, account
        float rx = 520, ry = 330;
        var nameField = Input(c, "Il tuo nome", new Vector2(rx - 70, ry), new Vector2(420, 64), name: true);
        nameField.characterLimit = 20;
        nameField.text = v.name ?? "";
        CardBtn(c, "Salva nome", Glass, White, new Vector2(rx + 220, ry), new Vector2(150, 64), () => ProfileCall(Profile.SetName(nameField.text), back, "Nome salvato"), 20);
        ry -= 80;
        for (int i = 0; i < Profile.Visibilities.Length; i++)
        {
            var (key, label) = Profile.Visibilities[i];
            bool on = v.visibility == key;
            CardBtn(c, label, on ? Online : Glass, on ? Ink : White, new Vector2(rx - 200 + i * 200, ry), new Vector2(190, 56), () => ProfileCall(Profile.SetVisibility(key), back), 20);
        }
        ry -= 70;
        Label(c, "Il tuo codice amico:", 24, new Color(1, 1, 1, 0.8f), new Vector2(rx - 120, ry), new Vector2(340, 50), TextAnchor.MiddleLeft);
        Label(c, v.code, 40, Worlds.ThemeOf(0).accent, new Vector2(rx + 170, ry), new Vector2(240, 50), bold: true, shadow: true);
        ry -= 70;
        var codeField = Input(c, "Codice", new Vector2(rx - 70, ry), new Vector2(280, 64));
        codeField.characterLimit = 6;
        CardBtn(c, "Aggiungi amico", Online, Ink, new Vector2(rx + 150, ry), new Vector2(240, 64), () => ProfileCall(Profile.AddFriend(codeField.text), back, "Amico aggiunto"), 22);
        ry -= 60;
        Label(c, $"Amici ({v.friends.Count})", 26, White, new Vector2(rx, ry), new Vector2(600, 40), bold: true, shadow: true);
        foreach (var f in v.friends.Take(6))
        {
            ry -= 50;
            CardBtn(c, f.name, Glass, White, new Vector2(rx, ry), new Vector2(600, 44), () => OpenProfile(f.id, again), 22);
        }
        if (v.friends.Count > 6) { ry -= 40; Label(c, $"… e altri {v.friends.Count - 6}", 20, new Color(1, 1, 1, 0.6f), new Vector2(rx, ry), new Vector2(600, 34)); }

        // account: bottom right
        float ay = -400;
        if (!string.IsNullOrEmpty(user))
        {
            Label(c, $"Account: {user}  ·  accedi con questo nome sugli altri dispositivi", 22, new Color(1, 1, 1, 0.75f), new Vector2(rx, ay), new Vector2(700, 40), shadow: true);
            return;
        }
        Label(c, "Account (per giocare anche su un altro dispositivo)", 22, new Color(1, 1, 1, 0.75f), new Vector2(rx, ay + 60), new Vector2(700, 34), shadow: true);
        var userField = AccountField(c, "Nome utente", new Vector2(rx - 165, ay), false);
        var passField = AccountField(c, "Password", new Vector2(rx + 105, ay), true);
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
        CardBtn(c, "Collega", Online, Ink, new Vector2(rx - 100, ay - 70), new Vector2(190, 54), () => Account(false), 20);
        CardBtn(c, "Accedi", Glass, White, new Vector2(rx + 100, ay - 70), new Vector2(190, 54), () => Account(true), 20);
    }

    // username (3-20: letters, digits . - @ _) or password (8-30, any printable character, hidden)
    InputField AccountField(Transform parent, string placeholder, Vector2 pos, bool password)
    {
        var f = Input(parent, placeholder, pos, new Vector2(260, 60));
        f.textComponent.fontSize = 26;
        f.placeholder.GetComponent<Text>().fontSize = 24;
        f.characterLimit = password ? 30 : 20;
        f.onValidateInput = password ? (_, _, ch) => ch >= ' ' && ch != 127 ? ch : '\0'
            : (_, _, ch) => char.IsLetterOrDigit(ch) || ch is '.' or '-' or '@' or '_' ? ch : '\0';
        if (password) f.contentType = InputField.ContentType.Password;
        return f;
    }

    // a cue with skin s standing in slot (its height = the cue's length), turning slowly
    void AddCueModel(RectTransform slot, int s)
    {
        var go = LevelBuilder.Visual("ProfileCue", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.035f, 1, 0.035f), Quaternion.identity, Color.white, null, "Cue");
        BallArt.PaintCue(go, s);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
        go.transform.SetParent(cam.transform, false);
        models.Add(new Model { slot = slot, t = go.transform, face = Quaternion.Euler(0, 0, -20), spin = true });
    }
}
