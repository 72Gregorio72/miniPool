using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Turn flow + HUD. Creates itself in every scene loaded, so no scene setup is needed.
// Scenes (Away): Menu = every menu and the online matches, Level = the game's levels and replays, Editor = "Crea livelli"
// (list, community, editor, user levels). A scene that isn't in the build list is never loaded: everything stays where it is.
public partial class GameManager : MonoBehaviour
{
    enum State { Menu, Aiming, Rolling, GameOver, Multiplayer, Editor }

    public int levelIndex = 1;

    LevelBuilder.Level level;
    CueController cueCtl;
    GameUI ui;
    MultiplayerGame mp;
    LevelEditor editor;

    // a user level (LevelEditor) played instead of levelNN: its text, name and where to go when leaving it; its goal is always the 8
    string customText, customName;
    System.Action customBack, customWon;
    // single player: infinite lives. A shot that would restart the level puts everything back at the checkpoint = after the
    // last clean shot (one life used), or at the start if there was none (free: no progress lost); R / pause = start, lives reset.
    int livesUsed;
    // every checkpoint of this run, oldest (the start) first: the last is the one a foul goes back to, Back goes further
    readonly List<(List<(Ball b, Vector3 pos, Quaternion rot, Vector3 scale, Vector2Int? cell)> balls, float time, int shots, int foulsLeft)> checkpoints = new();
    // Keep the clean-shot state while aiming: a moving hazard can kill a ball before the next shot commits its checkpoint.
    List<(Ball b, Vector3 pos, Quaternion rot, Vector3 scale, Vector2Int? cell)> pendingBalls;
    float pendingTime;
    int pendingShots, pendingFoulsLeft;
    bool hasPendingCheckpoint;
    bool takeCheckpoint; // next shot saves the checkpoint (start, or after a clean shot)
    bool checkpointIsStart => checkpoints.Count == 1;
    bool atCheckpoint; // the balls are where the checkpoint has them: nothing to undo
    int Goal => customText != null ? 8 : Worlds.BallOf(levelIndex);
    List<int> levels; // indices of the levelNN files in Resources/Levels, sorted
    Ball cue;
    State state;
    float shotTime;

    // shots, attempts and fouls of the current level (Rules.Run: a restart clears shots and gives the fouls back)
    readonly Rules.Run run = new();
    int par; // the level's "tiri" line, read once at load (HUD)
    readonly Dictionary<int, Vector3> startSpot = new(); // cue and level ball where the level starts them (back there after a forgiven foul)
    float levelStart;

    // per-shot record
    int firstHit;
    Ball followBall; // numbered ball the cue hit first: the camera follows it until the shot ends
    readonly List<int> potted = new();
    readonly List<int> lost = new(); // left the table without a pocket (fell off, spikes)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= Spawn;
        SceneManager.sceneLoaded += Spawn;
        Spawn(default, default);
    }

    static void Spawn(Scene _, LoadSceneMode __)
    {
        if (!FindAnyObjectByType<GameManager>()) new GameObject("Game").AddComponent<GameManager>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearPending() => pending = null; // statics survive Play without a domain reload

    /// <summary>Scene names (Assets/Scenes, in the build list).</summary>
    public const string MenuScene = "Menu", LevelScene = "Level", EditorScene = "Editor";
    static System.Action<GameManager> pending; // what the next scene's GameManager does instead of showing the home

    /// <summary>Runs `then` on the GameManager of `scene`. False = already there, or the scene isn't in the build: the caller
    /// goes on here. True = that scene is loading and its GameManager will run `then` when it starts.</summary>
    public static bool Away(string scene, System.Action<GameManager> then)
    {
        if (SceneManager.GetActiveScene().name == scene || !Application.CanStreamedLevelBeLoaded(scene)) return false;
        pending = then;
        SceneManager.LoadScene(scene);
        return true;
    }

    /// <summary>The last game level started (PlayerPrefs): the home shows its world.</summary>
    public const string LastLevelKey = "MiniPool.lastLevel";

    /// <summary>This scene's UI (for Away callbacks).</summary>
    public GameUI Ui => ui;

    public const string TestLevelKey = "MiniPool.TestLevel"; // set by the level editor's "Prova" button

    // level beaten at least once, in any mode (opens the next level)
    public static bool Completed(int index) => Beaten(index) || PlayerPrefs.GetInt($"MiniPool.easy.{index}", 0) == 1;
    /// <summary>Beaten in normal or hard mode: only these count for skins (BallArt.Req).</summary>
    public static bool Beaten(int index) => PlayerPrefs.GetInt($"MiniPool.done.{index}", 0) == 1;
    /// <summary>Beaten in hard mode.</summary>
    public static bool HardDone(int index) => PlayerPrefs.GetInt($"MiniPool.harddone.{index}", 0) == 1;
    /// <summary>How many of the game's levels pass `done` (skin missions).</summary>
    public static int Count(System.Func<int, bool> done) => AllLevels.Count(done);
    // every level of the game, the worlds' secret ones too
    static IEnumerable<int> AllLevels => Enumerable.Range(1, Worlds.Themes.Length * Worlds.LevelsPerWorld)
        .Concat(Enumerable.Range(0, Worlds.Themes.Length).Select(Worlds.Secret));
    /// <summary>Crowns owned (one per level, secret ones too): only a counter, shown next to the coins.</summary>
    public static int CrownTotal => Rules.Crowns(AllLevels, Crown);
    /// <summary>The world's secret level exists and every level of the world has its crown.</summary>
    public static bool SecretOpen(int world) => Par(Worlds.Secret(world)) > 0
        && Rules.SecretOpen(Enumerable.Range(1, Worlds.LevelsPerWorld).Count(b => Crown(Worlds.Level(world, b))), Worlds.LevelsPerWorld);

    /// <summary>Coins: earned winning levels in normal / hard (Rules.Reward), spent on skins (BallArt.Req.Coins).</summary>
    public static int Coins
    {
        get => CloudSync.Coins; // a wallet of per-device counters, so two devices never lose each other's coins
        set => CloudSync.Coins = value;
    }

    // fewest shots of a winning run (0 = never won); par = the level's "tiri" line (LevelBuilder.ParOf)
    public static int Best(int index) => PlayerPrefs.GetInt($"MiniPool.best.{index}", 0);
    /// <summary>Fewest lives used finishing the level, -1 = never finished (or finished before lives existed: 0 if it has a record).</summary>
    /// <summary>Shots of the best run (fewest lives, then fewest shots); 0 = unknown. Old saves fall back to the record.</summary>
    public static int Shots(int index) => PlayerPrefs.GetInt($"MiniPool.shots.{index}", Best(index));
    public static int Lives(int index) => PlayerPrefs.GetInt($"MiniPool.lives.{index}", Best(index) > 0 ? 0 : -1);
    static readonly Dictionary<int, int> pars = new(); // skin checks ask for every level's par often
    public static int Par(int index) => pars.TryGetValue(index, out int p) ? p
        : pars[index] = Resources.Load<TextAsset>($"Levels/level{index:00}") is { } t ? LevelBuilder.ParOf(t.text) : 0;
    public static bool Crown(int index) => DebugCrowns || Rules.Crown(Best(index), Par(index));

    /// <summary>Debug (home button, editor / Development builds only): every level counts as crowned. Nothing is saved
    /// as a record: turned off, the real crowns are back.</summary>
    public static bool DebugCrowns
    {
        get => Debug.isDebugBuild && PlayerPrefs.GetInt("MiniPool.debug.crowns", 0) == 1;
        set { PlayerPrefs.SetInt("MiniPool.debug.crowns", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    // every level of the 0-based world passes `done` (Beaten, Crown, HardDone): unlocks skins (BallArt.Req)
    public static bool WorldDone(int world, System.Func<int, bool> done) =>
        Enumerable.Range(1, Worlds.LevelsPerWorld).Select(b => Worlds.Level(world, b)).All(done);

    // online table colors: a world theme (Worlds.Themes); the host's choice is used
    public static int TableSkin
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("MiniPool.table", 0), 0, Worlds.Themes.Length - 1);
        set { PlayerPrefs.SetInt("MiniPool.table", value); PlayerPrefs.Save(); } // saved at once: a crash must not lose a setting
    }

    // easy: aim lines for the cue ball and the ball it hits, unlocks only levels; normal: cue ball line; hard: no line
    public static Rules.Mode Mode
    {
        get => (Rules.Mode)Mathf.Clamp(PlayerPrefs.GetInt("MiniPool.mode", PlayerPrefs.GetInt("MiniPool.hard", 0) == 1 ? 2 : 1), 0, 2);
        set { PlayerPrefs.SetInt("MiniPool.mode", (int)value); PlayerPrefs.Save(); }
    }

    // settings screen: master volume 0..1 and camera mouse sensitivity (multiplier)
    public static float Volume
    {
        get => PlayerPrefs.GetFloat("MiniPool.volume", 1);
        set { PlayerPrefs.SetFloat("MiniPool.volume", value); PlayerPrefs.Save(); AudioListener.volume = value; }
    }

    public static float Sensitivity
    {
        get => PlayerPrefs.GetFloat("MiniPool.sensitivity", 1);
        set { PlayerPrefs.SetFloat("MiniPool.sensitivity", value); PlayerPrefs.Save(); }
    }

    bool paused;

    void Start()
    {
        AudioListener.volume = Volume;
        gameFov = Camera.main.fieldOfView;
        int test = 0;
#if UNITY_EDITOR
        test = UnityEditor.SessionState.GetInt(TestLevelKey, 0);
        UnityEditor.SessionState.EraseInt(TestLevelKey);
#endif
        cueCtl = gameObject.AddComponent<CueController>();
        cueCtl.onShot = OnShot;
        cueCtl.shoot = (dir, speed, t, elev) => { rec?.Shot(dir, speed, t.x, t.y, elev); PoolPhysics.Shoot(cue, dir, speed, t.x, t.y, elev); };
        ui = gameObject.AddComponent<GameUI>();
        cueCtl.ui = ui;
        ui.onPlay = StartLevel;
        ui.onMenu = ShowMenu;
        ui.onTable = MenuTable;
        mp = gameObject.AddComponent<MultiplayerGame>();
        mp.ui = ui;
        mp.game = this;
        ui.onHost = g => mp.Host(g);
        ui.onQuick = mp.Quick;
        ui.onBot = mp.VsComputer;
        ui.onJoin = mp.Join;
        editor = gameObject.AddComponent<LevelEditor>();
        editor.game = this;
        editor.ui = ui;
        ui.onCommunity = () => editor.ShowCommunity();
        ui.onCreate = () => { if (!Away(EditorScene, g => g.editor.ShowList())) editor.ShowList(); };
        ui.onReplay = PlayReplay;
        levels = Resources.LoadAll<TextAsset>("Levels")
            .Select(t => t.name.StartsWith("level") && int.TryParse(t.name.Substring(5), out int i) ? i : 0)
            .Where(i => i > 0 && !Worlds.IsSecret(i)).OrderBy(i => i).ToList(); // secret levels: GameUI.BuildWorld
        ui.levels = levels;
        if (pending is { } then)
        {
            pending = null;
            SetState(State.Menu);
            then(this);
        }
        else if (test > 0) StartLevel(test);
        else { SetState(State.Menu); ui.ShowHome(); }
    }

    void ShowMenu()
    {
        if (customText != null) { ExitCustom(); return; }
        SetState(State.Menu);
        ui.ShowLevels(levelIndex);
    }

    // MultiplayerGame takes the table and the camera for the match
    public void EnterMultiplayer()
    {
        if (level != null) Destroy(level.root.gameObject);
        level = null;
        SetState(State.Multiplayer);
    }

    public void ExitMultiplayer(string error = null)
    {
        SetState(State.Menu);
        if (error != null) { ui.ShowHome(); ui.ShowMultiplayer(error); }
        else ui.ShowHome();
    }

    /// <summary>Menu background: a table built for show (no simulation), seen from the menu camera.</summary>
    public LevelBuilder.Level MenuTable(string text, int world, int tableTheme)
    {
        if (level != null) Destroy(level.root.gameObject);
        LevelBuilder.SetTheme(Worlds.Themes[tableTheme]); // the table's colors (skin page: the online table skin)
        level = LevelBuilder.Build(text, "MenuTable");
        ApplyWorld(world);
        // the world's room around the table: the menu prefab's, placed by hand, in this world's colors (else generated)
        if (FindAnyObjectByType<MenuView>() is { room: { } room } v)
        {
            room.gameObject.SetActive(true); // LevelBuilder.Room hides it in the levels
            LevelBuilder.PaintRoom(room);
            LevelBuilder.PaintRoom(LevelBuilder.RoomShell(level.bounds.center, v.roomSize, level.root)); // floor, ceiling, walls of the chosen size
        }
        else LevelBuilder.Room(level);
        MenuCamera();
        return level;
    }

    // every frame in the menu: the pose of the menu prefab's camera (MenuView), edited by hand
    void MenuCamera() => ui.PlaceMenuCamera(Camera.main);

    float gameFov = 60; // the scene camera's, used everywhere but the menu

    public static void ApplyTheme(int index) => ApplyWorld(Worlds.WorldOf(index));

    public static void ApplyWorld(int world)
    {
        var t = Worlds.ThemeOf(world);
        LevelBuilder.SetTheme(t);
        Sfx.PlayMusic(world); // the menus pick theirs after this (GameUI.ShowTable)
        var cam = Camera.main;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = t.sky;
        RenderSettings.fog = true; // the room floor fades into the sky color
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = t.sky;
        RenderSettings.fogStartDistance = 35;
        RenderSettings.fogEndDistance = 90;
    }

    // fresh start of a level (from the menu or "next"); Load alone is a restart that counts as a new attempt
    void StartLevel(int index)
    {
        if (customText == null) PlayerPrefs.SetInt(LastLevelKey, index); // the menu's room is this level's world
        if (customText == null && Away(LevelScene, g => g.StartLevel(index))) return; // user levels play in the editor's scene
        run.attempts = 0;
        levelStart = Time.time;
        StopReplay();
        rec = customText == null ? new Replay { level = index, date = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") } : null;
        Load(index);
    }

    void Load(int index)
    {
        var asset = customText != null ? null : Resources.Load<TextAsset>($"Levels/level{index:00}");
        string text = replay?.text ?? customText ?? (asset ? asset.text : null), name = customName ?? (asset ? asset.name : null);
        if (replay == null && rec != null) { rec.text ??= text; rec.Add(Replay.Kind.Load); }
        if (text == null)
        {
            ShowMenu();
            return;
        }
        if (level != null) Destroy(level.root.gameObject);
        if (index != levelIndex) ui.hintClosed = false; // a restart keeps the hint closed
        levelIndex = index;
        if (customText != null) ApplyWorld(Mathf.Max(0, LevelBuilder.ThemeLine(text)));
        else ApplyTheme(index);
        level = LevelBuilder.Build(text, name);
        LevelBuilder.Room(level);
        cue = level.balls.FirstOrDefault(b => b.number == 0);
        if (!cue)
        {
            ui.Toast($"{name}: manca la palla bianca (0)");
            SetState(State.GameOver);
            return;
        }
        cue.onCueHit = b =>
        {
            if (firstHit >= 0) return;
            firstHit = b ? b.number : BallArt.Grey; // null = a penguin took it
            if (b && b.number is >= 1 and <= 15) followBall = b;
        };
        cueCtl.cue = cue;
        cueCtl.level = level;
        cueCtl.guide = Mode != Rules.Mode.Hard;
        cueCtl.guideHit = Mode == Rules.Mode.Easy; // normal: only the cue ball's line
        run.Begin(LevelBuilder.FoulsOf(text));
        livesUsed = 0;
        checkpoints.Clear();
        takeCheckpoint = true;
        atCheckpoint = true;
        par = LevelBuilder.ParOf(text);
        startSpot.Clear();
        foreach (var b in level.balls)
            if (b.number == 0 || b.number == Goal) startSpot[b.number] = b.transform.position;
        CapturePendingCheckpoint();
        SetupCamera(LevelBuilder.CueAngleOf(text));
        SetState(State.Aiming);
    }

    /// <summary>Plays a user level (goal: the 8); leaving it (menu, M, pause > Esci) destroys it and calls back; won: called at every win (the editor's verification).</summary>
    public void PlayCustom(string text, string name, System.Action back, System.Action won = null)
    {
        customText = text;
        customName = name;
        customBack = back;
        customWon = won;
        StartLevel(0);
    }

    void ExitCustom()
    {
        var back = customBack;
        customText = customName = null;
        customBack = customWon = null;
        if (level != null) Destroy(level.root.gameObject);
        level = null;
        SetState(State.Menu);
        back?.Invoke();
    }

    /// <summary>The level editor takes the camera and the screen: no table, no game input.</summary>
    public void EnterEditor()
    {
        if (level != null) Destroy(level.root.gameObject);
        level = null;
        SetState(State.Editor);
    }

    /// <summary>Back to the menu with the home table behind it.</summary>
    public void BackToMenu()
    {
        SetState(State.Menu);
        ui.ShowTable(-1);
    }

    void SetupCamera(float yaw)
    {
        var cam = Camera.main;
        cam.nearClipPlane = 0.05f;
        if (!cam.TryGetComponent(out OrbitCamera orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
        orbit.table = level.bounds;
        orbit.level = level;
        orbit.follow = cue.transform.position;
        orbit.Snap();
        orbit.yaw = yaw; // the level's "stecca" line, default 90 = down the table toward the rack (+x)
        cueCtl.orbit = orbit;
    }

    void SetState(State s)
    {
        state = s;
        if (s != State.Menu) Camera.main.fieldOfView = gameFov; // the menu camera may use another one
        if (!paused) Time.timeScale = 1; // slow motion ends with the shot
        cueCtl.enabled = s == State.Aiming && replay == null; // a replay shoots by itself
        // the camera grabs the mouse (cursor lock), so it is off while a screen with buttons is up
        bool playing = s == State.Aiming || s == State.Rolling;
        if (cueCtl.orbit) cueCtl.orbit.enabled = playing;
        if (!playing) Cursor.lockState = CursorLockMode.None;
        if (playing) ui.Hide();
    }

    // time stops (physics, moving parts); the cue and the camera ignore the mouse while the menu is up
    void Pause(bool on)
    {
        paused = on;
        Time.timeScale = on ? 0 : 1;
        if (!on) { SetState(state); return; }
        cueCtl.enabled = false;
        if (cueCtl.orbit) cueCtl.orbit.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        ui.ShowPause(() => Pause(false), () => { Pause(false); Load(levelIndex); }, () => { Pause(false); ShowMenu(); }, customText != null ? "Esci" : "Livelli");
    }

    void OnShot()
    {
        if (takeCheckpoint)
        {
            checkpoints.Add((SnapshotBalls(), level.time, run.shots, run.foulsLeft));
            takeCheckpoint = false;
            hasPendingCheckpoint = false;
        }
        atCheckpoint = false;
        firstHit = -1;
        followBall = null;
        run.Shot();
        potted.Clear();
        lost.Clear();
        shotTime = Time.time;
        SetState(State.Rolling);
    }

    void Update()
    {
        ui.SetHint(state == State.Aiming && !paused && replay == null && !(cueCtl.orbit && cueCtl.orbit.Free) ? Hint() : null);
        if (state is not (State.Menu or State.Editor)) Camera.main.fieldOfView = GameUI.GameFov(gameFov, Camera.main.aspect); // follows the phone turning
        if (state != State.Multiplayer) ui.SetTouchHud(state is State.Aiming or State.Rolling && !paused && replay == null, true, Undo, Back);
        if (state is State.Multiplayer or State.Editor) return; // MultiplayerGame / LevelEditor drive
        if (state == State.Menu) { MenuCamera(); return; }
        if (replay != null) { ReplayUpdate(); return; }
        var kb = Keyboard.current;
        // Esc with the right button held cancels the shot (CueController); otherwise it opens/closes the pause menu.
        // Pad: Start = pause, B closes it (in a match B cancels the shot)
        bool esc = ((kb != null && kb.escapeKey.wasPressedThisFrame || GamepadInput.Start || paused && GamepadInput.Cancel) && ui.escFrame != Time.frameCount) || GameUI.EscTap;
        GameUI.EscTap = false;
        if (paused)
        {
            if (esc && !ui.OnSettings) Pause(false);
            return;
        }
        if (esc && state is State.Aiming or State.Rolling && !(Mouse.current != null && Mouse.current.rightButton.isPressed))
        {
            Pause(true);
            return;
        }
        if (state is State.Aiming or State.Rolling) GamepadInput.Claim();
        if (Keys.Down(Keys.Act.Restart)) { if (state == State.GameOver) StartLevel(levelIndex); else Load(levelIndex); }
        if (Keys.Down(Keys.Act.Menu)) { ShowMenu(); return; }
        int next = NextLevel();
        if (Keys.Down(Keys.Act.Next) && state == State.GameOver && next > 0) StartLevel(next);
        if (Keys.Down(Keys.Act.Undo)) Undo();
        if (Keys.Down(Keys.Act.Back)) Back();

        if (level == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (state != State.GameOver) rec?.Step(dt); // the results screen isn't part of it
        if (!SimStep(dt)) return;
        if (Time.time - shotTime < 0.2f || level.balls.Any(b => b.gameObject.activeSelf && b.IsMoving)) return;
        EndShot();
    }

    // one frame of physics with what goes with it: the camera follows, slow motion, balls that left the table are counted.
    // false = not in a shot. The replay runs it with the recorded dt.
    bool SimStep(float dt)
    {
        PoolPhysics.Simulate(level, dt);
        // camera follows the cue ball, or during the shot the numbered ball it hit (OrbitCamera smooths it, so it glides back
        // to the cue when the shot ends); not below the felt, so a pocketed ball doesn't drag it down
        var focus = state == State.Rolling && followBall ? followBall : cue;
        if (focus && focus.gameObject.activeSelf && cueCtl.orbit)
        {
            var p = focus.transform.position;
            cueCtl.orbit.follow = new Vector3(p.x, Mathf.Max(p.y, level.floor * LevelBuilder.FloorStep + Ball.Radius), p.z);
        }
        if (state == State.Aiming)
        {
            var fallen = level.balls.FirstOrDefault(b => b.gameObject.activeSelf && b.pocket == null
                && b.number != BallArt.Grey && b.transform.position.y <= level.floor * LevelBuilder.FloorStep - 0.6f);
            if (fallen)
            {
                CommitPendingCheckpoint();
                fallen.gameObject.SetActive(false);
                ResolveIdleLoss(fallen.number);
            }
            return false;
        }
        if (state != State.Rolling) return false;

        // slow motion while the level's ball rolls into a pocket (single player only: online the clock is the host's)
        var black = level.balls.FirstOrDefault(b => b.number == Goal);
        float slow = black && replay == null && Juice.Approach(level, black) > 0 ? Juice.SlowScale : 1; // a replay already has the slow dt
        Time.timeScale = Mathf.MoveTowards(Time.timeScale, slow, Time.unscaledDeltaTime * 4);

        foreach (var b in level.balls)
        {
            if (!b.gameObject.activeSelf || b.transform.position.y > level.floor * LevelBuilder.FloorStep - 0.6f) continue; // under the lowest floor
            if (b.pocket != null) potted.Add(b.number);
            else lost.Add(b.number);
            b.gameObject.SetActive(false);
        }
        return true;
    }

    List<(Ball b, Vector3 pos, Quaternion rot, Vector3 scale, Vector2Int? cell)> SnapshotBalls() =>
        level.balls.Select(b => (b, b.transform.position, b.transform.rotation, b.transform.localScale, b.cell)).ToList();

    void CapturePendingCheckpoint()
    {
        pendingBalls = SnapshotBalls();
        pendingTime = level.time;
        pendingShots = run.shots;
        pendingFoulsLeft = run.foulsLeft;
        hasPendingCheckpoint = true;
    }

    void CommitPendingCheckpoint()
    {
        if (!takeCheckpoint || !hasPendingCheckpoint) return;
        checkpoints.Add((pendingBalls, pendingTime, pendingShots, pendingFoulsLeft));
        takeCheckpoint = false;
        hasPendingCheckpoint = false;
    }

    void ResolveIdleLoss(int ball)
    {
        var end = run.EndIdleLoss(ball, Goal, out _);
        if (end == Rules.Run.End.Restart)
        {
            Sfx.Play(Sfx.Kind.Fail, 1);
            RewindPastFailedShot();
            return;
        }
        if (end == Rules.Run.End.Forgiven)
        {
            Sfx.Play(Sfx.Kind.Fail, 1);
            RestoreFoulBalls();
        }
        level.balls.RemoveAll(b => !b.gameObject.activeSelf);
    }

    void RewindPastFailedShot()
    {
        bool hasPrevious = checkpoints.Count > 1;
        if (hasPrevious) checkpoints.RemoveAt(checkpoints.Count - 1);
        Rewind(back: hasPrevious);
    }

    void EndShot()
    {
        if (replay == null) rec?.Add(Replay.Kind.End);
        var end = run.EndShot(firstHit, potted, lost, Goal, out _);
        if (end == Rules.Run.End.Restart)
        {
            Sfx.Play(Sfx.Kind.Fail, 1);
            if (lost.Any(n => n != BallArt.Grey)) RewindPastFailedShot();
            else Rewind();
            return;
        }
        if (end == Rules.Run.End.Forgiven) // the run goes on from here; without the cue or the level ball it couldn't
        {
            Sfx.Play(Sfx.Kind.Fail, 1);
            RestoreFoulBalls();
        }

        // no restart: object balls that left the table (potted or lost) are gone; they wait hidden (children of the level) for a rewind
        level.balls.RemoveAll(b => !b.gameObject.activeSelf);

        if (end == Rules.Run.End.Win)
        {
            Win();
            return;
        }
        if (end == Rules.Run.End.Continue)
        {
            takeCheckpoint = true; // only a clean shot is a checkpoint
            CapturePendingCheckpoint();
        }
        SetState(State.Aiming);
    }

    void RestoreFoulBalls()
    {
        foreach (var b in level.balls)
            if (!b.gameObject.activeSelf && startSpot.TryGetValue(b.number, out var spot))
            {
                // shortcut: no check for a ball sitting on the spot (the physics pushes them apart); find a free spot if it shows
                b.Stop();
                b.transform.position = spot;
                b.gameObject.SetActive(true);
            }
    }

    /// <summary>Undo (Backspace / touch button): back to the checkpoint like a foul, using a life (free if it is the start).
    /// While aiming after a clean shot = undo that shot; while the balls roll = undo this one.</summary>
    void Undo()
    {
        if (paused || checkpoints.Count == 0 || state is not (State.Aiming or State.Rolling) || state == State.Aiming && atCheckpoint) return;
        if (replay == null) rec?.Add(Replay.Kind.Undo);
        takeCheckpoint = false; // the checkpoint stays the one we go back to
        Rewind(true);
    }

    /// <summary>Back (B / touch button): to the checkpoint before the one the player is at, always using a life. Aiming after a
    /// clean shot (the spot is a checkpoint not saved yet) = the last saved one; otherwise the one before it.</summary>
    void Back()
    {
        if (paused || state is not (State.Aiming or State.Rolling)) return;
        if (replay == null) rec?.Add(Replay.Kind.Back);
        bool unsaved = state == State.Aiming && takeCheckpoint && !atCheckpoint;
        if (!unsaved)
        {
            if (checkpoints.Count < 2) { ui.Toast("Nessun checkpoint precedente"); return; }
            checkpoints.RemoveAt(checkpoints.Count - 1);
        }
        takeCheckpoint = false;
        Rewind(back: true);
    }

    // a life: balls, clock (timed walls, platforms), shots and fouls as they were before the last shot
    void Rewind(bool undo = false, bool back = false)
    {
        var (balls, time, shots, foulsLeft) = checkpoints[^1];
        foreach (var b in level.balls) b.gameObject.SetActive(false); // nothing new appears during a shot, but be safe
        level.balls.Clear();
        foreach (var (b, pos, rot, scale, cell) in balls)
        {
            b.Stop();
            b.transform.SetPositionAndRotation(pos, rot);
            b.transform.localScale = scale;
            b.cell = cell; // a ball resting on a module doesn't trigger it again
            b.gameObject.SetActive(true);
            level.balls.Add(b);
        }
        level.time = time;
        run.shots = shots;
        run.foulsLeft = foulsLeft;
        atCheckpoint = true;
        hasPendingCheckpoint = false;
        if (!checkpointIsStart || back) livesUsed++;
        if (back) ui.Toast($"Checkpoint precedente: vita usata ({livesUsed})");
        else if (undo) ui.Toast(checkpointIsStart ? "Tiro annullato" : $"Tiro annullato: vita usata ({livesUsed})");
        else if (checkpointIsStart) ui.Toast("Di nuovo dall'inizio (nessuna vita: non avevi ancora fatto progressi)");
        else ui.Toast($"Vita usata ({livesUsed}): torni all'ultimo tiro buono.  {Keys.Name(Keys.Act.Restart)} = ricomincia da capo");
        SetState(State.Aiming);
    }

    void Win()
    {
        SetState(State.GameOver);
        if (replay != null) { ReplayOver(); return; } // a replay changes no record
        int shots = run.shots, attempts = run.attempts;
        if (customText != null) // user level: no records, no unlocks
        {
            Sfx.Play(Rules.Crown(shots, par) ? Sfx.Kind.Crown : Sfx.Kind.Win, 1);
            customWon?.Invoke();
            ui.ShowCustomResults(customName, shots, par, attempts, livesUsed, Time.time - levelStart, () => StartLevel(0), ShowMenu);
            return;
        }
        var mode = Mode;
        bool easy = mode == Rules.Mode.Easy;
        bool first = !Completed(levelIndex), firstBeaten = !easy && !Beaten(levelIndex),
            firstHard = mode == Rules.Mode.Hard && !HardDone(levelIndex), hadCrown = Crown(levelIndex);
        int best = Best(levelIndex);
        var lockedSkins = Enumerable.Range(0, BallArt.Skins.Length).Where(s => !BallArt.Unlocked(s)).ToList();
        var lockedCues = Enumerable.Range(0, BallArt.Cues.Length).Where(s => !BallArt.CueUnlocked(s)).ToList();
        PlayerPrefs.SetInt(easy ? $"MiniPool.easy.{levelIndex}" : $"MiniPool.done.{levelIndex}", 1); // easy opens the next level, nothing else
        if (firstHard) PlayerPrefs.SetInt($"MiniPool.harddone.{levelIndex}", 1);
        int fewest = Lives(levelIndex);
        if (!easy && (fewest < 0 || livesUsed < fewest || livesUsed == fewest && (Shots(levelIndex) == 0 || shots < Shots(levelIndex))))
        {
            PlayerPrefs.SetInt($"MiniPool.lives.{levelIndex}", livesUsed);
            PlayerPrefs.SetInt($"MiniPool.shots.{levelIndex}", shots);
        }
        // the record (and so the crown) counts only runs with no lives used, never in easy mode
        bool record = !easy && livesUsed == 0 && (best == 0 || shots < best);
        if (record) PlayerPrefs.SetInt($"MiniPool.best.{levelIndex}", shots);
        PlayerPrefs.Save();

        bool crown = Crown(levelIndex) && !hadCrown;
        int coins = Rules.Reward(mode, firstBeaten, crown, firstHard, Worlds.IsSecret(levelIndex));
        Coins += coins;
        Sfx.Play(crown ? Sfx.Kind.Crown : Sfx.Kind.Win, 1);
        var notes = new List<string>();
        if (crown) notes.Add("Corona conquistata!");
        else if (first) notes.Add("Primo completamento!");
        else if (record) notes.Add("Nuovo record!");
        if (easy) notes.Add("Modalità facile: si sblocca solo il livello dopo (niente skin, monete, record)");
        else if (livesUsed > 0 && !Crown(levelIndex) && Rules.Crown(shots, par)) notes.Add("Corona solo senza usare vite: riprova senza");
        if (coins > 0) notes.Add($"+{coins} monete");
        notes.AddRange(lockedSkins.Where(BallArt.Unlocked).Select(s => $"Nuova skin sbloccata: {BallArt.Skins[s].name}"));
        notes.AddRange(lockedCues.Where(BallArt.CueUnlocked).Select(s => $"Nuova stecca sbloccata: {BallArt.Cues[s].name}"));
        ui.saveReplay = rec != null ? SaveReplay : null;
        ui.ShowResults(levelIndex, NextLevel(), shots, par, attempts, livesUsed, Time.time - levelStart, string.Join("\n", notes));
    }

    int NextLevel() => customText != null ? 0 : levels.FirstOrDefault(i => i > levelIndex);

    // onboarding: only in the levels that introduce a control ([KEY] = key cap, GameUI.SetHint); a finger gets its own
    string Hint()
    {
        if (customText != null) return null;
        if (GameUI.TouchMode) return levelIndex switch
        {
            1 => cueCtl.Pulling ? "Alza il dito per tirare (riportala in cima = niente tiro)" : "Trascina in giù la barra della potenza (in basso a destra) per caricare il tiro",
            2 => "Un dito sul tavolo gira e mira, due dita zoom\nUn dito sulla bianca in basso a destra = effetto   ·   ‹ › mira fine",
            7 => "[+] / [-] sopra la bianca alzano e abbassano la stecca: dall'alto la bianca gira",
            _ => null,
        };
        string K(Keys.Act a) => $"[{Keys.Name(a)}]";
        if (GamepadInput.Active) return levelIndex switch
        {
            1 => cueCtl.Pulling ? "Lascia [RT] per tirare" : "Premi [RT] per caricare il tiro: più lo premi, più è forte",
            2 => cueCtl.Pulling ? "[B] annulla il tiro"
                : $"[LS] mira   {K(Keys.Act.AimLeft)} {K(Keys.Act.AimRight)} mira fine\n[RS] guarda senza muovere la stecca   {K(Keys.Act.LookBack)} torna dietro\n[↑] / [↓] zoom   {K(Keys.Act.TopView)} dall'alto   [LT] + [LS] effetto sulla bianca",
            7 => $"{K(Keys.Act.CueUp)} / {K(Keys.Act.CueDown)} alzano e abbassano la stecca: dall'alto la bianca gira",
            _ => null,
        };
        return levelIndex switch
        {
            1 => cueCtl.Pulling ? "Rilascia [DESTRO] per tirare" : "Tieni [DESTRO] e tira il mouse indietro per caricare il tiro",
            2 => cueCtl.Pulling ? "Tieni anche [SINISTRO] e muovi il mouse: effetto sulla bianca"
                : $"[SINISTRO] + mouse  gira e mira\n[CTRL] + [SINISTRO]  guarda senza muovere la stecca\n[ROTELLA] zoom   {K(Keys.Act.TopView)} dall'alto   {K(Keys.Act.FreeFly)} volo libero\n[DESTRO] + [SINISTRO] insieme: il mouse sposta l'effetto sulla bianca",
            7 => $"{K(Keys.Act.CueUp)} / {K(Keys.Act.CueDown)} alzano e abbassano la stecca: dall'alto la bianca gira",
            _ => null,
        };
    }
}
