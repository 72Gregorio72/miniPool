using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// Online pool match: 2 players take turns on the regulation table (MultiplayerGame.Pool has the rules of play).
// Lobby, network, the other player's cue and the host's state stream are here.
// The host runs the physics and streams ball positions; the client only sends its shots.
public partial class MultiplayerGame : MonoBehaviour
{
    public const int MaxPlayers = 2;
    const byte Protocol = 6; // bumped when a message changes shape: a Hello with another version is kicked (OnMessage)
    const byte Hello = 1, Lobby = 2, Round = 3, State = 4, Shoot = 5, Toast = 6, PoolEnd = 13, PlaceCue = 14, Aim = 15;
    const float SendRate = 1 / 20f;

    /// <summary>The online games; sent in the Lobby message as a byte.</summary>
    public enum Game { Eight, Nine, Snooker }

    public GameUI ui;
    public GameManager game;
    public bool Active => net != null;

    class Player
    {
        public int id, skin;
        public bool gone;
        public Ball cue;         // the shared cue ball
        public int group;        // 8-ball: Rules.GroupOf group (0 = table still open)
        public int score;        // snooker points
        public string token;     // from their Hello: who they are when they come back (MultiplayerGame.Online)
        public float away = -1;  // connection lost at this time (unscaled), seat kept for RejoinWindow; -1 = connected
    }

    Net net;
    int me;
    bool started, playing;
    readonly SortedDictionary<int, Player> players = new();
    LevelBuilder.Level level;
    string levelText;
    float sendTimer;
    CueController cueCtl;
    OrbitCamera orbit;
    bool myReady;
    Vector3[] targetPos;
    Quaternion[] targetRot;

    // ---------- lobby ----------

    // quick = listed for quick match (found by who looks for the same game), otherwise only the code gets you in
    public async void Host(Game game, bool quick = false)
    {
        ui.ShowMultiplayer("Creo la partita…");
        levelText = Resources.Load<TextAsset>(game == Game.Snooker ? "SnookerTable" : "PoolTable").text;
        mode = game;
        lines = 1;
        net = NewNet();
        try
        {
            var n = net;
            await n.Host(MaxPlayers);
            if (quick) await n.Publish(MaxPlayers, game.ToString());
            if (net != n) { n.Dispose(); return; } // left while it was being created
        }
        catch (Exception e) { Fail("Impossibile creare la partita: " + e.Message); return; }
        GUIUtility.systemCopyBuffer = net.Code; // paste it with Ctrl+V in the other window
        me = 0;
        players[0] = new Player { id = 0, skin = BallArt.SelectedSkin };
        tableSkin = GameManager.TableSkin;
        BroadcastLobby();
    }

    public async void Join(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) { ui.ShowMultiplayer("Scrivi il codice della partita"); return; }
        ui.ShowMultiplayer("Mi collego…");
        net = NewNet();
        try { await net.Join(code); }
        catch (Exception e) { Debug.LogWarning(e); Fail("Codice non valido o partita non trovata"); return; }
        // the Connect event sends Hello; the host answers with the lobby
    }

    // unfocused, Unity stops calling Update: no keep-alive, and Relay drops the connection ("not connected") after ~10 s
    Net NewNet()
    {
        Application.runInBackground = true;
        token = Guid.NewGuid().ToString("N");
        rejoinUntil = -1;
        phase = null;
        return new Net { onMessage = OnMessage, onConnected = OnConnected, onDisconnected = OnDisconnected };
    }

    void OnConnected(int id)
    {
        if (!net.IsHost) net.Send(0, Net.Msg(Hello, w => { w.Write(Protocol); w.Write(BallArt.SelectedSkin); w.Write(token); }));
        else if (!started && players.Count >= MaxPlayers) net.Kick(id); // started: only a rejoin gets in (Hello)
    }

    void OnDisconnected(int id)
    {
        if (!net.IsHost) { HostLost(); return; }
        if (!players.TryGetValue(id, out var p) || p.gone) return;
        if (!started) { players.Remove(id); BroadcastLobby(); return; }
        if (p.away >= 0) return;
        p.away = Time.unscaledTime; // seat kept for RejoinWindow (CheckAway)
        ToastAll($"{Tag(id)} ha perso la connessione: lo aspetto 30 s");
    }

    // player id is out for good: the match is lost
    void Gone(int id)
    {
        if (!players.TryGetValue(id, out var p) || p.gone) return;
        if (!started) { players.Remove(id); BroadcastLobby(); return; }
        p.gone = true;
        if (playing) EndPool(players.Values.First(q => !q.gone).id, $"{Tag(id)} è uscito");
    }

    void BroadcastLobby()
    {
        foreach (var id in players.Keys.Where(id => id != 0)) net.Send(id, LobbyMsg(id));
        ShowLobby();
    }

    byte[] LobbyMsg(int id) => Net.Msg(Lobby, w => { w.Write(id); w.Write((byte)mode); w.Write(lines); w.Write(tableSkin); WritePlayers(w); });

    void ShowLobby() => ui.ShowLobby(net.Code, players.Values.Select(p => (p.skin, PlayerColor(p.id), Name(p.id))).ToList(), net.IsHost,
        players.Count == MaxPlayers ? (Action)StartPool : null, Leave,
        mode == Game.Nine ? "palla 9 (2 giocatori)" : mode == Game.Snooker ? "snooker (2 giocatori)" : "biliardo (8 palle, 2 giocatori)",
        "Linee di mira: " + LineNames[lines], () => { lines = (lines + 1) % LineNames.Length; BroadcastLobby(); });

    // aim lines (host's choice in the lobby): 0 = cue + the ball it hits, 1 = cue only, 2 = none
    int lines;
    static readonly string[] LineNames = { "facile (bianca e palla colpita)", "normale (solo bianca)", "difficile (nessuna)" };

    public void Leave()
    {
        Close();
        game.ExitMultiplayer();
    }

    void Fail(string message)
    {
        Close();
        game.ExitMultiplayer(message);
    }

    void Close()
    {
        net?.Dispose();
        net = null;
        rejoinUntil = -1;
        phase = null;
        Sfx.tap = null;
        if (level != null) Destroy(level.root.gameObject);
        level = null;
        if (cueCtl) cueCtl.enabled = false;
        HideRemoteCues();
        players.Clear();
        started = playing = false;
        StopAllCoroutines(); // the computer's turn
        bot = null;
        botBusy = false;
        CloseMenu();
        if (handGhost) handGhost.SetActive(false);
    }

    void OnDestroy() => net?.Dispose();

    // ---------- messages ----------

    // a malformed message (another game version, a tampered client) must not throw out of Update and leave the host half-way: the sender goes
    void OnMessage(int from, byte[] data)
    {
        try { Handle(from, data); }
        catch (Exception e)
        {
            Debug.LogWarning($"[Net] messaggio non valido da {from}: {e.Message}");
            if (net.IsHost) { net.Kick(from); Gone(from); } // Kick raises no Disconnect event
            else Fail("Messaggio non valido dall'host (versione del gioco diversa?)");
        }
    }

    void Handle(int from, byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data));
        byte type = r.ReadByte();
        if (net.IsHost)
        {
            if (type == Hello && !players.ContainsKey(from))
            {
                if (r.ReadByte() != Protocol) throw new InvalidDataException("versione del protocollo diversa");
                int skin = Mathf.Clamp(r.ReadInt32(), 0, BallArt.Skins.Length - 1);
                string tok = r.ReadString();
                int seat = RejoinSeat(tok, players.Values.Select(p => (p.id, p.token, p.gone)));
                if (seat >= 0) Rejoined(from, seat);
                else if (started) net.Kick(from); // no joining a match in progress
                else
                {
                    players[from] = new Player { id = from, skin = skin, token = tok };
                    BroadcastLobby();
                }
            }
            else if (type == Shoot && playing)
                PoolShoot(from, new Vector3(r.ReadSingle(), 0, r.ReadSingle()).normalized, Mathf.Clamp(r.ReadSingle(), 0, 40),
                    Vector2.ClampMagnitude(new Vector2(r.ReadSingle(), r.ReadSingle()), 0.5f), r.ReadSingle());
            else if (type == PlaceCue && playing) HostPlaceCue(from, new Vector3(r.ReadSingle(), 0, r.ReadSingle()));
            else if (type == Aim && playing) { r.ReadInt32(); OnAim(from, r); } // the id is the sender's, not what they wrote
            return;
        }
        switch (type)
        {
            case Lobby:
                rejoinUntil = -1; // (back) in: a rejoin gets the table and the phase right after
                me = r.ReadInt32();
                mode = (Game)r.ReadByte();
                if (!Enum.IsDefined(typeof(Game), mode)) throw new InvalidDataException("gioco sconosciuto");
                lines = Mathf.Clamp(r.ReadInt32(), 0, LineNames.Length - 1);
                tableSkin = r.ReadInt32();
                ReadPlayers(r);
                ShowLobby();
                break;
            case Round: ClientRound(r); break;
            case State: if (playing) ReadState(r); break;
            case Aim: if (playing) OnAim(r.ReadInt32(), r); break;
            case Toast: ui.Toast(r.ReadString()); break;
            case PoolEnd: ShowPoolEnd(r.ReadInt32(), r.ReadString()); break;
        }
    }

    void WritePlayers(BinaryWriter w)
    {
        w.Write(players.Count);
        foreach (var p in players.Values)
        {
            w.Write(p.id); w.Write(p.skin); w.Write(p.gone);
        }
    }

    void ReadPlayers(BinaryReader r)
    {
        int n = r.ReadInt32();
        var seen = new HashSet<int>();
        for (int i = 0; i < n; i++)
        {
            int id = r.ReadInt32();
            if (!players.TryGetValue(id, out var p)) players[id] = p = new Player { id = id };
            p.skin = r.ReadInt32(); p.gone = r.ReadBoolean();
            seen.Add(id);
        }
        foreach (var id in players.Keys.Where(id => !seen.Contains(id)).ToList()) players.Remove(id);
    }

    // ---------- table setup ----------

    void ClientRound(BinaryReader r)
    {
        levelText = r.ReadString();
        ReadPlayers(r);
        BuildLevel();
        foreach (var b in level.balls) Destroy(b.gameObject);
        level.balls.Clear();
        int n = r.ReadInt32();
        for (int i = 0; i < n; i++)
        {
            int number = r.ReadByte();
            var b = LevelBuilder.SpawnBall(number, new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), level.root);
            if (mode == Game.Snooker) SnookerPaint(b);
            level.balls.Add(b);
        }
        targetPos = level.balls.Select(b => b.transform.position).ToArray();
        targetRot = level.balls.Select(b => b.transform.rotation).ToArray();
        PoolBalls();
        BeginRound();
    }

    void BuildLevel()
    {
        if (level != null) Destroy(level.root.gameObject);
        game.EnterMultiplayer();
        GameManager.ApplyTheme(Worlds.Level(tableSkin, 1)); // the host's table skin = that world's colors
        level = LevelBuilder.Build(levelText, "Multiplayer");
        LevelBuilder.Room(level);
    }

    // nearest free table spots around the level's cue position
    Vector3 Spread(Vector3 p, int i)
    {
        float s = Ball.Radius * 2.3f;
        var spots = new List<Vector3>();
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
            {
                var q = p + new Vector3(x * s, 0, z * s);
                if (level.Sheet(q).Supports(q) && level.Sheet(q).TileAt(q) == '.') spots.Add(new Vector3(q.x, level.Sheet(q).GroundAt(q).Value + Ball.Radius, q.z));
            }
        spots.Sort((a, b) => (a - p).sqrMagnitude.CompareTo((b - p).sqrMagnitude));
        return i < spots.Count ? spots[i] : p;
    }

    void BeginRound()
    {
        playing = true;
        myReady = false;
        var cam = Camera.main;
        if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
        orbit.enabled = true;
        orbit.table = level.bounds;
        orbit.level = level;
        var mine = players.TryGetValue(me, out var p) ? p.cue : null;
        orbit.follow = mine ? mine.transform.position : level.bounds.center;
        orbit.Snap();
        orbit.yaw = 90;
        if (!cueCtl)
        {
            cueCtl = new GameObject("MultiplayerCue").AddComponent<CueController>();
            cueCtl.transform.SetParent(transform);
            cueCtl.shoot = RequestShot;
            cueCtl.ui = ui;
        }
        cueCtl.guide = lines < 2;
        cueCtl.guideHit = lines == 0;
        cueCtl.cue = mine;
        cueCtl.level = level;
        cueCtl.orbit = orbit;
        cueCtl.enabled = false;
        ShowHud();
    }

    // ---------- play ----------

    void RequestShot(Vector3 dir, float speed, Vector2 tip, float elevation)
    {
        myReady = false;
        cueCtl.enabled = false;
        if (net.IsHost) PoolShoot(me, dir, speed, tip, elevation);
        else net.Send(0, Net.Msg(Shoot, w => { w.Write(dir.x); w.Write(dir.z); w.Write(speed); w.Write(tip.x); w.Write(tip.y); w.Write(elevation); }));
    }

    // ---------- the other players' cues ----------

    // everyone sends their cue pose 20 times a second (unreliable: a lost one is replaced by the next), the host relays it with the sender's id
    class RemoteCue
    {
        public Transform stick;
        public int skin = -1;
        public bool on;
        public Vector3 dir, toDir;
        public Vector2 tip, toTip;
        public float power, toPower, elevation, toElevation;
    }

    readonly Dictionary<int, RemoteCue> remoteCues = new();
    float aimTimer;

    void SendAim()
    {
        aimTimer -= Time.deltaTime;
        if (aimTimer > 0) return;
        aimTimer = SendRate;
        var (power, tip, elevation) = cueCtl.Aim;
        var msg = AimMsg(me, cueCtl.enabled, orbit.AimDirection, power, tip, elevation, BallArt.SelectedCue);
        net.Send(net.IsHost ? -1 : 0, msg, false);
    }

    static byte[] AimMsg(int id, bool on, Vector3 dir, float power, Vector2 tip, float elevation, int skin) => Net.Msg(Aim, w =>
    {
        w.Write(id); w.Write(on); w.Write(dir.x); w.Write(dir.z); w.Write(power); w.Write(tip.x); w.Write(tip.y); w.Write(elevation); w.Write(skin);
    });

    void OnAim(int id, BinaryReader r)
    {
        bool on = r.ReadBoolean();
        var dir = new Vector3(r.ReadSingle(), 0, r.ReadSingle());
        float power = r.ReadSingle();
        var tip = new Vector2(r.ReadSingle(), r.ReadSingle());
        float elevation = r.ReadSingle();
        int skin = r.ReadInt32();
        if (!float.IsFinite(dir.x + dir.z + power + tip.x + tip.y + elevation)) throw new InvalidDataException("mira non valida");
        if (net.IsHost) net.Send(-1, AimMsg(id, on, dir, power, tip, elevation, skin), false);
        if (id == me || dir.sqrMagnitude < 1e-6f) return;
        SetRemoteCue(id, on, dir, power, tip, elevation, skin);
    }

    // the cue of player id as it should look (an online message, or the computer's turn)
    void SetRemoteCue(int id, bool on, Vector3 dir, float power, Vector2 tip, float elevation, int skin)
    {
        if (!remoteCues.TryGetValue(id, out var c)) remoteCues[id] = c = new RemoteCue { stick = CueController.NewStick(transform) };
        skin = Mathf.Clamp(skin, 0, BallArt.Cues.Length - 1);
        if (c.skin != skin) BallArt.PaintCue(c.stick.gameObject, c.skin = skin);
        if (!c.on) { c.dir = dir.normalized; c.tip = tip; c.power = power; c.elevation = elevation; } // appears: no sweep from the old pose
        c.on = on;
        c.toDir = dir.normalized;
        c.toTip = Vector2.ClampMagnitude(tip, 0.5f);
        c.toPower = Mathf.Clamp01(power);
        c.toElevation = Mathf.Clamp(elevation, PoolPhysics.MinElevation, PoolPhysics.MaxElevation);
    }

    // every frame, smoothed between the 20 Hz updates, on the owner's cue ball as it is here
    void ShowRemoteCues()
    {
        float k = 1 - Mathf.Exp(-20 * Time.deltaTime);
        foreach (var (id, c) in remoteCues)
        {
            bool show = players.TryGetValue(id, out var p) && c.on && !p.gone && p.cue && p.cue.gameObject.activeSelf;
            c.stick.gameObject.SetActive(show);
            if (!show) continue;
            c.dir = Vector3.Slerp(c.dir, c.toDir, k);
            c.tip = Vector2.Lerp(c.tip, c.toTip, k);
            c.power = Mathf.Lerp(c.power, c.toPower, k);
            c.elevation = Mathf.Lerp(c.elevation, c.toElevation, k);
            CueController.Pose(c.stick, p.cue.transform.position, c.dir, c.tip, c.elevation, c.power);
        }
    }

    void HideRemoteCues()
    {
        foreach (var c in remoteCues.Values) { c.on = false; c.stick.gameObject.SetActive(false); }
    }

    static bool Still(Ball b) => !b || !b.gameObject.activeSelf || (!b.IsMoving && !b.falling && !b.airborne);

    void Update()
    {
        if (net == null) return;
        net.Update();
        if (net == null) return; // a message closed the match
        if (net.IsHost) CheckAway(); else CheckRejoin();
        if (net == null || rejoinUntil > 0) return; // closed, or reconnecting (the overlay is up)
        var kb = Keyboard.current;
        if (playing && Keys.Down(Keys.Act.Menu) && !menuOpen) { Leave(); return; }
        ui.SetTouchHud(playing && !menuOpen, false);
        // Esc = menu (the match goes on underneath); with the right button held it cancels the shot instead (CueController)
        // pad: Start = menu, B closes it (in a match B cancels the shot)
        bool esc = ((kb != null && kb.escapeKey.wasPressedThisFrame || GamepadInput.Start || menuOpen && GamepadInput.Cancel) && ui.escFrame != Time.frameCount) || GameUI.EscTap;
        GameUI.EscTap = false;
        if (playing && !menuOpen) GamepadInput.Claim();
        if (menuOpen && esc && !ui.OnSettings) CloseMenu();
        else if (!menuOpen && esc && playing && !(Mouse.current != null && Mouse.current.rightButton.isPressed)) OpenMenu();

        if (!playing || level == null) { HideRemoteCues(); return; }

        if (net.IsHost) HostStep();
        else ClientStep();
        if (playing) BotTurn();
        if (!playing) { HideRemoteCues(); return; } // the match just ended

        cueCtl.enabled = myReady && !menuOpen;
        SendAim();
        ShowRemoteCues();
        if (!menuOpen) HandInput();
        var mine = players.TryGetValue(me, out var p) ? p.cue : null;
        if (mine && mine.gameObject.activeSelf)
        {
            var q = mine.transform.position;
            orbit.follow = new Vector3(q.x, Mathf.Max(q.y, Ball.Radius), q.z);
        }
    }

    // host -> clients, 20 times a second: who can shoot, the moving parts' clock, the turn, the groups, every ball
    void SendState()
    {
        sendTimer -= Time.deltaTime;
        if (sendTimer > 0) return;
        sendTimer = SendRate;
        net.Send(-1, Net.Msg(State, w =>
        {
            int ready = 0;
            foreach (var p in players.Values)
                if (PoolReady(p.id)) ready |= 1 << p.id;
            w.Write(ready);
            w.Write(level.time); // clients move gates, timed walls and platforms with the host's clock
            w.Write(turn);
            w.Write(ballInHand);
            w.Write(players.Values.Sum(p => p.group << (2 * p.id)));
            w.Write(snookerOn);
            foreach (var p in players.Values) w.Write(p.score); // same players, same order on the clients (WritePlayers)
            w.Write(level.balls.Count);
            foreach (var b in level.balls)
            {
                var q = b.transform.position;
                var o = b.transform.rotation;
                w.Write(b.gameObject.activeSelf);
                w.Write(q.x); w.Write(q.y); w.Write(q.z);
                w.Write(o.x); w.Write(o.y); w.Write(o.z); w.Write(o.w);
            }
            WriteSounds(w, heard); // shortcut: unreliable, a lost state loses its sounds (~1 in 100), send them reliable if it's noticed
        }), false);
    }

    static void Respawn(Ball b, Vector3 pos)
    {
        b.gameObject.SetActive(true);
        b.Stop();
        b.transform.position = pos;
    }

    void ReadState(BinaryReader r)
    {
        int ready = r.ReadInt32();
        level.time = r.ReadSingle();
        int t = r.ReadInt32();
        bool hand = r.ReadBoolean();
        int groups = r.ReadInt32();
        int on = r.ReadInt32();
        myReady = (ready >> me & 1) == 1;
        bool changed = t != turn || hand != ballInHand;
        turn = t;
        ballInHand = hand;
        foreach (var p in players.Values)
        {
            int g = groups >> (2 * p.id) & 3;
            changed |= g != p.group;
            p.group = g;
            int score = r.ReadInt32();
            changed |= score != p.score;
            p.score = score;
        }
        changed |= on != snookerOn;
        snookerOn = on;
        if (changed) ShowHud();
        int n = r.ReadInt32();
        bool potted = false;
        for (int i = 0; i < n; i++)
        {
            bool active = r.ReadBoolean();
            var pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var rot = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (i >= level.balls.Count) continue;
            var b = level.balls[i];
            if (active && (!b.gameObject.activeSelf || (b.transform.position - pos).sqrMagnitude > 4)) b.transform.position = pos; // respawn: jump
            potted |= active != b.gameObject.activeSelf; // the HUD counts the potted balls
            b.gameObject.SetActive(active);
            targetPos[i] = pos;
            targetRot[i] = rot;
        }
        PlaySounds(r);
        if (potted) ShowHud();
    }

    void ClientStep()
    {
        PoolPhysics.UpdateMoving(level);
        ClientShowMoving();
        float k = 1 - Mathf.Exp(-25 * Time.deltaTime); // smooth between 20 Hz snapshots
        for (int i = 0; i < level.balls.Count; i++)
        {
            var t = level.balls[i].transform;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, targetPos[i], k), Quaternion.Slerp(t.rotation, targetRot[i], k));
        }
    }

    // ---------- Esc menu ----------

    bool menuOpen;

    void OpenMenu()
    {
        menuOpen = true;
        if (cueCtl) cueCtl.enabled = false;
        if (orbit) orbit.enabled = false;
        if (handGhost) handGhost.SetActive(false);
        Cursor.lockState = CursorLockMode.None;
        ui.ShowPause(() => CloseMenu(), null, Leave, "Esci dalla partita");
    }

    // show = put the match screen back (false when another screen takes over, e.g. the result)
    void CloseMenu(bool show = true)
    {
        if (!menuOpen) return;
        menuOpen = false;
        if (!show || net == null) return;
        if (orbit) orbit.enabled = playing;
        ShowHud();
    }

    // ---------- helpers ----------

    void ToastAll(string text)
    {
        ui.Toast(text);
        net.Send(-1, Net.Msg(Toast, w => w.Write(text)));
    }

    string Tag(int id) => bot != null && id == Bot ? "Computer" : $"Giocatore {id + 1}";
    string Name(int id) => Tag(id) + (id == me ? " (tu)" : "");
    static Color PlayerColor(int id) => BallArt.PlayerColors[id % BallArt.PlayerColors.Length];
}
