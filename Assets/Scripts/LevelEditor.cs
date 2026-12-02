using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// In-game level editor ("Crea livelli", Geometry Dash style): Costruisci / Modifica / Elimina tabs, undo / redo, playtest,
// the user's levels saved in persistentDataPath/Livelli as level text (same format as Resources/Levels) and exported
// anywhere on the PC (FileDialog). The editing itself is LevelDraft, the same as the Unity editor window; the preview
// is the real level built by LevelBuilder, shown as if the brush were already applied under the mouse.
// User levels: the goal is always the 8 (GameManager.PlayCustom).
public class LevelEditor : MonoBehaviour
{
    public GameManager game;
    public GameUI ui;

    public static string Dir => Path.Combine(Application.persistentDataPath, "Livelli");
    static string PathOf(string name) => Path.Combine(Dir, name + ".txt");

    /// <summary>The user's levels, most recently saved first.</summary>
    public static List<string> Names() => Directory.Exists(Dir)
        ? Directory.GetFiles(Dir, "*.txt").OrderByDescending(File.GetLastWriteTimeUtc).Select(Path.GetFileNameWithoutExtension).ToList()
        : new List<string>();

    const string NewLevel = LevelDraft.DefaultTable + "8 36 15\n"; // the default table plus the goal ball
    public const int Goal = 8;

    public readonly LevelDraft d = new();
    public string levelName;  // saved file name, null = never saved
    public string editName;   // name shown / typed in the settings (the file is renamed on save)
    public bool dirty, modal; // modal: a card (settings, exit) is up, the table ignores the mouse

    public enum Tab { Build, Edit, Delete }
    public Tab tab;
    public int category;
    public char brush = '.';
    public int angle = 90, floor;
    public int tilt; // track piece: 1 = up, -1 = down (W / S), 0 = flat along its angle
    public int power = (int)PoolPhysics.CannonRange; // cannon brush: landing distance in tiles (W / S, "Gittata")
    public int elev; // cannon brush: barrel elevation in degrees, 0 = auto (fixed-height arc) (Shift+W / S, "Alzata")
    // the angle painted: a cannon also carries its range and elevation (LevelBuilder.WithSetting)
    int PaintAngle => brush == LevelBuilder.Cannon ? LevelBuilder.WithSetting(angle, LevelBuilder.CannonSetting(power, elev)) : angle;

    /// <summary>The cannon brush's elevation one step up / down: auto (0), then MinCannonTilt..MaxCannonTilt.</summary>
    public void StepElev(int dir)
    {
        elev = elev == 0 ? (dir > 0 ? LevelBuilder.MinCannonTilt : 0) : Mathf.Min(elev + dir * LevelBuilder.CannonTiltStep, LevelBuilder.MaxCannonTilt);
        if (elev < LevelBuilder.MinCannonTilt) elev = 0;
        ShowHud();
    }

    /// <summary>The cannon brush's range (tiles), clamped.</summary>
    public void SetPower(int v)
    {
        power = Mathf.Clamp(v, LevelBuilder.MinCannonRange, LevelBuilder.MaxCannonRange);
        ShowHud();
    }

    // what gets painted: the track brush tilted up / down is a vertical piece
    char PaintBrush => brush == LevelBuilder.Track && tilt != 0 ? (tilt > 0 ? LevelBuilder.TrackUp : LevelBuilder.TrackDown) : brush;
    public bool stack;
    public bool fill;   // Secchiello (F): a click paints the whole joined area (LevelDraft.Fill)
    public bool placingStart; // "Da qui": the next click on the table playtests with the cue ball there
    public bool showGrid = true; // G
    public bool rect;    // Rettangolo (like Shift): a drag paints a rectangle, for fingers too
    public bool picking; // Pipetta from the Modifica tab: the next click on the table picks (like P / Shift+click)
    public readonly List<char> recent = new(); // last brushes used, newest first
    const int MaxRecent = 6;
    public bool column; // "Colonna piena": what gets painted is full down to what's under it (LevelDraft.column)
    public char buildBrush { get; private set; } = '.'; // the Build tab's brush, back when you return to it

    readonly List<(string text, Vector2Int min)> undo = new(), redo = new();
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    const int MaxUndo = 200;

    LevelBuilder.Level preview;
    Vector2Int previewMin; // the preview's cells are relative to this
    GameObject grid, box, arrow;
    Material boxPaint, boxErase, boxSelect;

    // mouse on the table
    Vector2Int cell, sub;
    Vector2Int? rectStart;
    bool hit, erase, stroke, strokeSaved, shiftPick; // shiftPick: Shift + click on an object picks it (if the mouse doesn't drag)
    Ray mouseRay;
    (Vector2Int, Vector2Int) lastPaint;
    string hoverKey, pendingKey; // pendingKey: the hover not yet shown, waiting HoverDelay since it last changed
    float pendingAt;
    const float HoverDelay = 0.05f;
    bool ghost;  // the preview shows the brush applied under the mouse
    int version; // bumped at every change: the hover preview is rebuilt

    // camera
    Vector3 focus;
    float yaw, pitch = 55, distance = 20;

    public bool IsObjectBrush => LevelBuilder.IsObject(brush);
    public IEnumerable<string> Warnings => d.Validate(Goal);
    /// <summary>The level as it is now has been finished in a playtest: it can be published.</summary>
    public bool IsVerified => Verified(d.GetText(out _));

    void Awake() => enabled = false; // on only while editing

    // ---------- list of the user's levels ----------

    /// <summary>"Crea livelli": the user's levels (new, edit, play, copy, export, delete, paste, import).</summary>
    public void ShowList()
    {
        Recover();
        ui.ShowMyLevels(this);
    }

    // ---------- autosave: a crash or a closed window doesn't lose the edits ----------

    static string AutosavePath => Path.Combine(Application.persistentDataPath, "autosave.txt"); // outside Livelli: not in the list
    const float AutosaveEvery = 20; // seconds
    float autosaveAt;

    // while editing: the unsaved level (name on the first line) written aside every AutosaveEvery seconds
    void Autosave()
    {
        if (!dirty || Time.unscaledTime < autosaveAt) return;
        autosaveAt = Time.unscaledTime + AutosaveEvery;
        try { File.WriteAllText(AutosavePath, Clean(editName) + "\n" + d.GetText(out _)); }
        catch (IOException) { } // next time
    }

    static void DropAutosave()
    {
        try { File.Delete(AutosavePath); }
        catch (IOException) { }
    }

    // an autosave still there = the editor didn't close properly: it becomes a level of its own in the list
    void Recover()
    {
        if (!File.Exists(AutosavePath)) return;
        string text;
        try { text = File.ReadAllText(AutosavePath); }
        catch (IOException) { return; }
        int nl = text.IndexOf('\n');
        if (nl < 0) { DropAutosave(); return; }
        var name = Unique(Clean(text.Substring(0, nl) + " recuperato"));
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(PathOf(name), text.Substring(nl + 1));
        }
        catch (IOException) { return; } // the autosave stays for the next try
        DropAutosave();
        ui.Toast($"Modifiche non salvate recuperate: {name}");
    }

    /// <summary>Search on the list (names containing it, any case); "" = all.</summary>
    public string filter = "";

    /// <summary>The level's saved text (null if it can't be read).</summary>
    public static string Read(string name)
    {
        try { return File.ReadAllText(PathOf(name)); }
        catch (IOException) { return null; }
    }

    public static System.DateTime SavedAt(string name) => File.GetLastWriteTime(PathOf(name));

    public void CopyFromList(string name)
    {
        var text = Read(name);
        if (text == null) return;
        GUIUtility.systemCopyBuffer = text;
        ui.Toast($"\"{name}\" copiato negli appunti");
    }

    public void PasteFromList()
    {
        var text = GUIUtility.systemCopyBuffer;
        if (string.IsNullOrWhiteSpace(text) || LevelBuilder.ToCells(text, Vector2Int.zero).Count == 0) { ui.Toast("Negli appunti non c'è un livello"); return; }
        var draft = new LevelDraft();
        draft.SetText(text, Vector2Int.zero);
        draft.SetGoal(Goal);
        var name = Unique("Livello incollato");
        Directory.CreateDirectory(Dir);
        File.WriteAllText(PathOf(name), draft.GetText(out _));
        ui.Toast($"Incollato: {name}");
        ShowList();
    }

    public void Duplicate(string name)
    {
        var text = Read(name);
        if (text == null) return;
        try { File.WriteAllText(PathOf(Unique(name)), text); }
        catch (IOException e) { ui.Toast("Non riesco a copiarlo: " + e.Message); }
        ShowList();
    }

    public void PlayFromList(string name)
    {
        var text = Read(name);
        if (text == null) return;
        game.PlayCustom(text, name, () => { game.BackToMenu(); ShowList(); }, () => Verify(text));
    }

    public void Delete(string name)
    {
        PlayerPrefs.DeleteKey(PubKey(name)); // the online copy stays (Community > Ritira)
        try { File.Delete(PathOf(name)); }
        catch (IOException e) { ui.Toast("Non riesco a eliminarlo: " + e.Message); }
        ShowList();
    }

    public void ExportFile(string name)
    {
        var text = Read(name);
        if (text != null) Export(name, text);
    }

    void Export(string name, string text)
    {
        try
        {
            var path = FileDialog.Save(name, text);
            if (path != null) ui.Toast("Salvato sul PC: " + path);
        }
        catch (System.Exception e) { ui.Toast("Esportazione non riuscita: " + e.Message); }
    }

    public void Import()
    {
        string path;
        try { path = FileDialog.Open(); }
        catch (System.Exception e) { ui.Toast("Importazione non riuscita: " + e.Message); return; }
        if (path == null)
        {
#if !(UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
            ui.Toast("Copia il file .txt nella cartella dei livelli");
            OpenFolder();
#endif
            return;
        }
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException e) { ui.Toast("Non riesco a leggerlo: " + e.Message); return; }
        if (LevelBuilder.ToCells(text, Vector2Int.zero).Count == 0) { ui.Toast("Il file non è un livello di MiniPool"); return; }
        var name = Unique(Clean(Path.GetFileNameWithoutExtension(path)));
        Directory.CreateDirectory(Dir);
        File.WriteAllText(PathOf(name), text);
        ui.Toast($"Importato: {name}");
        ShowList();
    }

    public static void OpenFolder()
    {
        Directory.CreateDirectory(Dir);
        Application.OpenURL("file:///" + Dir.Replace('\\', '/'));
    }

    // a level name that is a valid file name (the name field already only takes these)
    public static string Clean(string s)
    {
        s = new string(s.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').Take(24).ToArray()).Trim();
        return s.Length > 0 ? s : "Livello";
    }

    public static string Unique(string name)
    {
        if (!File.Exists(PathOf(name))) return name;
        for (int i = 2; ; i++)
            if (!File.Exists(PathOf($"{name} {i}"))) return $"{name} {i}";
    }

    // ---------- open / close ----------

    /// <summary>Edits a saved level, or a new one (name null).</summary>
    public void Open(string name)
    {
        var text = name == null ? NewLevel : Read(name);
        if (text == null) { ShowList(); return; }
        levelName = name;
        editName = name ?? Unique("Livello 1");
        dirty = name == null;
        autosaveAt = Time.unscaledTime + AutosaveEvery;
        undo.Clear();
        redo.Clear();
        d.CancelClip();
        d.SetText(text, Vector2Int.zero);
        tab = Tab.Build;
        brush = buildBrush;
        if (!icons.Values.Any(t => t)) MakeIcons(); // once (the textures die when Play ends without a domain reload)
        game.EnterEditor();
        Begin();
        Frame();
    }

    void Begin()
    {
        enabled = true;
        swipe = PlayerPrefs.GetInt(SwipeKey, Application.isMobilePlatform ? 0 : 1) == 1;
        if (Application.isMobilePlatform)
        {
            Screen.autorotateToPortrait = false; // the editor is landscape, like Geometry Dash's
            // shortcut: from portrait it locks to LandscapeLeft (no flip to the other side) until the editor is left
            if (GameUI.Portrait) Screen.orientation = ScreenOrientation.LandscapeLeft;
        }
        modal = false;
        rectStart = null;
        stroke = false;
        Visuals();
        Rebuild();
        ShowHud();
    }

    void End()
    {
        enabled = false;
        if (Application.isMobilePlatform) { Screen.autorotateToPortrait = true; Screen.orientation = ScreenOrientation.AutoRotation; }
        if (preview != null) Destroy(preview.root.gameObject);
        preview = null;
        foreach (var g in new[] { grid, box, arrow }) if (g) Destroy(g);
    }

    /// <summary>Leaves the editor (asks first when there are unsaved changes).</summary>
    public void Exit()
    {
        if (!dirty) { Close(); return; }
        modal = true;
        ui.ShowEditorExit(() => { if (Save()) Close(); }, Close, ShowHud);
    }

    void Close()
    {
        DropAutosave(); // saved, or left on purpose
        End();
        game.BackToMenu();
        ShowList();
    }

    /// <summary>Playtest: the level as it is now (saved or not), back here when leaving it.</summary>
    public void Playtest()
    {
        if (!d.All.Contains('0')) { ui.Toast("Metti la bianca prima di provare il livello"); return; }
        var text = d.GetText(out _);
        End();
        game.PlayCustom(text, editName, () => { game.EnterEditor(); Begin(); }, () => Verify(text));
    }

    /// <summary>"Da qui": the next click on the table playtests with the cue ball moved there (doesn't verify the level).</summary>
    public void PlaytestHere()
    {
        placingStart = !placingStart;
        if (placingStart) ui.Toast("Clicca sul tavolo dove parte la bianca (Esc annulla)");
        ShowHud();
    }

    void PlaytestFrom(Vector2Int at)
    {
        placingStart = false;
        var (real, min) = Snapshot();
        d.floor = floor;
        d.PlaceObject(at, '0'); // the cue ball exists once: placing it moves it
        var text = d.GetText(out _);
        d.SetText(real, min);
        End();
        game.PlayCustom(text, editName, () => { game.EnterEditor(); Begin(); });
    }

    // ---------- commands (GameUI.ShowEditor buttons and keys) ----------

    public void ShowHud()
    {
        modal = false;
        ui.ShowEditor(this);
    }

    public void SelectTab(Tab t)
    {
        tab = t;
        SetBrush(t == Tab.Build ? buildBrush : t == Tab.Edit ? (IsToolBrush ? brush : LevelDraft.MoveTool) : ' ');
    }

    bool IsToolBrush => LevelDraft.IsTool(brush);

    public void SelectCategory(int c)
    {
        category = c;
        ShowHud();
    }

    public void SetBrush(char c)
    {
        if (c != brush && d.Moving) d.CancelClip(); // a pick-up never survives a brush change
        brush = c;
        if (!LevelDraft.IsTool(c) && c != ' ')
        {
            buildBrush = c;
            recent.Remove(c);
            recent.Insert(0, c);
            if (recent.Count > MaxRecent) recent.RemoveAt(MaxRecent);
        }
        ShowHud();
    }

    /// <summary>A brush from anywhere (recent row, pipetta): its Build category and tab come with it.</summary>
    public void PickBrush(char c)
    {
        tab = Tab.Build;
        category = CategoryOf(c);
        SetBrush(c);
    }

    static int CategoryOf(char c) => LevelDraft.Brushes.Where(b => b.c == c).Select(b => b.category).DefaultIfEmpty(1).First(); // the numbered balls aren't in Brushes

    public void ToggleGrid()
    {
        showGrid = !showGrid;
        if (grid) grid.SetActive(showGrid);
        ShowHud();
    }

    public void ToggleRect()
    {
        rect = !rect;
        ShowHud();
    }

    public void TogglePick()
    {
        picking = !picking;
        ShowHud();
    }

    public void ToggleFill()
    {
        fill = !fill;
        ShowHud();
    }

    /// <summary>Mirrors the piece in hand left / right (X).</summary>
    public void Mirror()
    {
        d.MirrorClip();
        ShowHud();
    }

    /// <summary>Turns the brush; with a piece in hand (Sposta / Copia), the piece turns instead, by 90°.</summary>
    public void Rotate(int degrees)
    {
        if (TurningClip) d.RotateClip(degrees / 90);
        else { angle = ((angle + degrees) % 360 + 360) % 360; tilt = 0; }
        ShowHud();
    }

    public bool TurningClip => IsToolBrush && d.clip != null;

    /// <summary>Pipetta (P): the brush and angle of what's under the mouse on the current floor (a ball, the top of a pile, the tile).</summary>
    void Pick()
    {
        if (!hit) return;
        int a = angle;
        char c = d.objects.FirstOrDefault(o => LevelDraft.Dist(o.Key, sub) < 0.4f).Value;
        if (c == default)
        {
            if (!d.cells.TryGetValue(cell, out c)) return;
            if (d.above.TryGetValue(cell, out var pile) && pile.Count > 0) (c, a) = pile[^1];
            else a = d.angles.GetValueOrDefault(cell, angle);
        }
        if (LevelBuilder.IsOriented(c)) angle = LevelBuilder.DegOf(a);
        if (LevelBuilder.Linked(c)) d.link = LevelBuilder.LinkOf(a);
        if (c == LevelBuilder.Cannon) { power = Mathf.RoundToInt(LevelBuilder.CannonRangeOf(a, null)); elev = LevelBuilder.CannonTiltOf(a); }
        tilt = c == LevelBuilder.TrackUp ? 1 : c == LevelBuilder.TrackDown ? -1 : 0;
        if (tilt != 0) c = LevelBuilder.Track;
        PickBrush(c);
    }

    /// <summary>Shift + click: the topmost thing under the mouse on any floor; if it's an object (ball or module), goes to its floor and picks it (pipetta).</summary>
    bool PickAnyFloor()
    {
        foreach (var (f, plan) in d.plans.Reverse())
        {
            if (!new Plane(Vector3.up, Vector3.up * f * LevelBuilder.FloorStep).Raycast(mouseRay, out float dist)) continue;
            var p = mouseRay.GetPoint(dist);
            var c = new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
            var s = new Vector2Int(Mathf.RoundToInt(p.x * LevelBuilder.Sub), Mathf.RoundToInt(p.z * LevelBuilder.Sub));
            bool ball = plan.objects.Keys.Any(o => LevelDraft.Dist(o, s) < 0.4f);
            bool tile = plan.cells.TryGetValue(c, out var ch);
            if (!ball && !tile) continue; // nothing on this floor: look below
            if (!ball && ch is '.' or '#' or 'O') return false; // felt / rail / pocket on top: not an object
            floor = d.floor = f;
            cell = c;
            sub = s;
            Pick();
            return true;
        }
        return false;
    }

    public void ChangeFloor(int delta)
    {
        floor = Mathf.Clamp(floor + delta, -LevelDraft.MaxFloor, LevelDraft.MaxFloor);
        ShowHud();
    }

    public void ToggleColumn()
    {
        column = !column;
        ShowHud();
    }

    public void ToggleStack()
    {
        stack = !stack;
        ShowHud();
    }

    public void CancelClip()
    {
        d.CancelClip();
        ShowHud();
    }

    /// <summary>Empties the level (undoable).</summary>
    public void Clear()
    {
        Record();
        var (par, fouls, theme, aim) = (d.par, d.fouls, d.theme, d.cueAngle); // the settings stay
        d.SetText("", Vector2Int.zero);
        (d.par, d.fouls, d.theme, d.cueAngle) = (par, fouls, theme, aim);
        Changed();
        ui.Toast("Livello svuotato (Ctrl+Z per annullare)");
    }

    public void SetPar(int v) { Record(); d.par = Mathf.Max(0, v); Changed(); }
    public void SetFouls(int v) { Record(); d.fouls = Mathf.Max(0, v); Changed(); }
    /// <summary>The cue's start aim (HUD slider): poses the preview cue without rebuilding the level; one undo step per drag.</summary>
    public void SetCueAngle(int v)
    {
        if (!aimDrag) Record();
        aimDrag = true;
        d.cueAngle = v;
        dirty = true;
        version++;
        if (preview != null) CueController.AimPreview(preview, v);
    }
    bool aimDrag; // reset when the mouse button goes up
    bool hudTouch; // GameUI.TouchMode the HUD was last built for

    public void SetTheme(int v) { Record(); d.theme = (v % Worlds.Themes.Length + Worlds.Themes.Length) % Worlds.Themes.Length; Changed(); }

    public void Rename(string name)
    {
        name = Clean(name);
        if (name == editName) return;
        editName = name;
        dirty = true;
    }

    public void Settings()
    {
        modal = true;
        ui.ShowEditorSettings(this);
    }

    public void CopyLevel()
    {
        GUIUtility.systemCopyBuffer = d.GetText(out _);
        ui.Toast("Livello copiato negli appunti");
    }

    public void PasteLevel()
    {
        var text = GUIUtility.systemCopyBuffer;
        if (string.IsNullOrWhiteSpace(text) || LevelBuilder.ToCells(text, Vector2Int.zero).Count == 0) { ui.Toast("Negli appunti non c'è un livello"); return; }
        Record();
        d.SetText(text, Vector2Int.zero);
        d.SetGoal(Goal);
        Changed();
        Frame();
        ui.Toast("Livello incollato dagli appunti");
    }

    public void ExportCurrent() => Export(editName, d.GetText(out _));

    /// <summary>Writes the level to its file (renamed if the name changed); false = not saved.</summary>
    public bool Save()
    {
        var name = Clean(editName);
        bool renamed = levelName != null && levelName != name;
        if (!string.Equals(name, levelName, System.StringComparison.OrdinalIgnoreCase) && File.Exists(PathOf(name)))
        {
            ui.Toast($"Esiste già un livello che si chiama \"{name}\"");
            return false;
        }
        try
        {
            Directory.CreateDirectory(Dir);
            if (renamed && File.Exists(PathOf(levelName))) File.Move(PathOf(levelName), PathOf(name)); // a move keeps a case-only rename too
            if (renamed && Published(levelName)) // the online copy keeps its old name until it's published again
            {
                PlayerPrefs.SetString(PubKey(name), PlayerPrefs.GetString(PubKey(levelName)));
                PlayerPrefs.DeleteKey(PubKey(levelName));
            }
            File.WriteAllText(PathOf(name), d.GetText(out _));
        }
        catch (IOException e)
        {
            ui.Toast("Salvataggio non riuscito: " + e.Message);
            return false;
        }
        levelName = editName = name;
        dirty = false;
        DropAutosave();
        ui.Toast("Livello salvato");
        if (enabled && !modal) ShowHud();
        return true;
    }

    // ---------- verify / publish (Geometry Dash style: only a level its maker has finished goes online) ----------

    // FNV-1a: string.GetHashCode isn't promised to be the same from one run to the next
    static string Hash(string text)
    {
        ulong h = 14695981039346656037;
        foreach (char c in text) h = (h ^ c) * 1099511628211;
        return h.ToString("x16");
    }

    /// <summary>This exact level text has been finished in a playtest (or from the list) on this PC.</summary>
    public static bool Verified(string text) => text != null && PlayerPrefs.GetInt("MiniPool.verified." + Hash(text)) == 1;

    void Verify(string text)
    {
        if (Verified(text)) return;
        PlayerPrefs.SetInt("MiniPool.verified." + Hash(text), 1);
        PlayerPrefs.Save();
        ui.Toast("Livello verificato: ora puoi pubblicarlo!");
    }

    static string PubKey(string name) => "MiniPool.published." + name;

    /// <summary>The level has been published from this PC (under this name).</summary>
    public static bool Published(string name) => PlayerPrefs.HasKey(PubKey(name));

    /// <summary>Editor "Pubblica": saves, then publishes the level as it is.</summary>
    public void PublishCurrent()
    {
        if (dirty && !Save()) return;
        Publish(editName);
    }

    /// <summary>Puts a saved level on the community, if it's valid and verified.</summary>
    public async void Publish(string name)
    {
        var text = Read(name);
        if (text == null) return;
        var check = new LevelDraft();
        check.SetText(text, Vector2Int.zero);
        var problem = check.Validate(Goal).FirstOrDefault();
        if (problem != null) { ui.Toast("Prima sistemalo: " + problem); return; }
        if (!Verified(text)) { ui.Toast("Prima finisci il livello con ▶ Prova: si pubblica solo un livello finibile"); return; }
        if (text.Length > Community.MaxText) { ui.Toast("Livello troppo grande per pubblicarlo"); return; }
        ui.Toast("Pubblico…");
        try
        {
            var e = await Community.Publish(name, text);
            PlayerPrefs.SetString(PubKey(name), e.id);
            PlayerPrefs.Save();
            Sfx.Play(Sfx.Kind.Win, 0.6f);
            ui.Toast($"«{name}» è nella Community!");
            if (ui.OnMyLevels) ShowList();
            else if (enabled && !modal) ShowHud();
        }
        catch (System.Exception ex) { ui.Toast("Pubblicazione non riuscita: " + Short(ex)); }
    }

    static string Short(System.Exception ex) => ex.Message.Length > 80 ? ex.Message[..80] + "…" : ex.Message;

    // ---------- community ----------

    /// <summary>Order of the community list (Community.Sorts key).</summary>
    public string communitySort = "new";
    int communityRequest; // a newer request wins: an old answer doesn't redraw over it

    /// <summary>The community's levels (loads them, then draws them).</summary>
    public async void ShowCommunity()
    {
        int request = ++communityRequest;
        ui.ShowCommunity(this, null);
        List<Community.Entry> list;
        try { list = await Community.List(communitySort); }
        catch (System.Exception ex)
        {
            if (request != communityRequest || !ui.OnCommunity) return;
            ui.Toast("Community non raggiungibile: " + Short(ex));
            ui.LeaveCommunity();
            return;
        }
        if (request == communityRequest && ui.OnCommunity) ui.ShowCommunity(this, list);
    }

    public void SortCommunity(string key)
    {
        communitySort = key;
        ShowCommunity();
    }

    // a downloaded level is the server's data: it's checked before it's built, like a pasted one
    static bool Playable(Community.Entry e) => e.text != null && e.text.Length <= Community.MaxText && LevelBuilder.ToCells(e.text, Vector2Int.zero).Count > 0;

    public async void PlayCommunity(Community.Entry e, List<Community.Entry> list)
    {
        if (!Playable(e)) { ui.Toast("Questo livello non si può aprire"); return; }
        game.PlayCustom(e.text, e.name, () => { game.BackToMenu(); ui.ShowCommunity(this, list); });
        try { var back = await Community.Played(e.id); e.plays = back.plays; }
        catch (System.Exception) { } // the play counter isn't worth an error on screen
    }

    public async void Like(Community.Entry e, List<Community.Entry> list)
    {
        try
        {
            var back = await Community.Like(e.id);
            (e.likes, e.liked) = (back.likes, back.liked);
            if (e.liked) Sfx.Play(Sfx.Kind.Crown, 0.5f);
            if (ui.OnCommunity) ui.ShowCommunity(this, list);
        }
        catch (System.Exception ex) { ui.Toast("Non riesco: " + Short(ex)); }
    }

    /// <summary>A community level into the user's levels, to play offline or change.</summary>
    public void SaveCopy(Community.Entry e)
    {
        if (!Playable(e)) { ui.Toast("Questo livello non si può aprire"); return; }
        var name = Unique(Clean(e.name));
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(PathOf(name), e.text);
            ui.Toast($"Salvato nei tuoi livelli: {name}");
        }
        catch (IOException ex) { ui.Toast("Non riesco a salvarlo: " + ex.Message); }
    }

    public async void Unpublish(Community.Entry e, List<Community.Entry> list)
    {
        try
        {
            await Community.Unpublish(e.id);
            list.Remove(e);
            foreach (var n in Names().Where(n => PlayerPrefs.GetString(PubKey(n)) == e.id)) PlayerPrefs.DeleteKey(PubKey(n));
            PlayerPrefs.Save();
            ui.Toast($"«{e.name}» ritirato dalla Community");
            if (ui.OnCommunity) ui.ShowCommunity(this, list);
        }
        catch (System.Exception ex) { ui.Toast("Non riesco: " + Short(ex)); }
    }

    /// <summary>"Segnala": one report of this player (server: enough of them and it leaves the lists).</summary>
    public async void Report(Community.Entry e, List<Community.Entry> list)
    {
        try
        {
            e.reported = (await Community.Report(e.id)).reported;
            ui.Toast("Segnalazione inviata, grazie");
            if (ui.OnCommunity) ui.ShowCommunity(this, list);
        }
        catch (System.Exception ex) { ui.Toast("Non riesco: " + Short(ex)); }
    }

    /// <summary>Today's community level, the same for everyone (server); winning it pays Profile.DailyCoins once a day (not in easy mode, like Rules.Reward).</summary>
    public async void PlayDaily()
    {
        Community.Daily daily;
        try { daily = await Community.GetDaily(); }
        catch (System.Exception ex) { ui.Toast("Sfida non raggiungibile: " + Short(ex)); return; }
        if (daily.entry == null || !Playable(daily.entry)) { ui.Toast("Ancora nessuna sfida: la Community è vuota"); return; }
        if (!ui.OnCommunity) return; // left the screen while it loaded
        ui.Toast(daily.claimed ? "Sfida di oggi già vinta: si gioca senza premio" : $"Sfida del giorno: vincila per {daily.coins} monete");
        game.PlayCustom(daily.entry.text, daily.entry.name, () => { game.BackToMenu(); ShowCommunity(); }, async () =>
        {
            if (daily.claimed || GameManager.Mode == Rules.Mode.Easy) return;
            try
            {
                int coins = await Community.DailyDone();
                daily.claimed = true;
                if (coins <= 0) return;
                GameManager.Coins += coins;
                ui.Toast($"Sfida del giorno vinta: +{coins} monete");
            }
            catch (System.Exception ex) { ui.Toast("Premio non arrivato: " + Short(ex)); }
        });
    }

    // ---------- undo ----------

    (string, Vector2Int) Snapshot() => (d.GetText(out var min), min);

    void Record() => Push(Snapshot());

    void Push((string, Vector2Int) s)
    {
        undo.Add(s);
        if (undo.Count > MaxUndo) undo.RemoveAt(0);
        redo.Clear();
    }

    public void Undo() => Step(undo, redo);
    public void Redo() => Step(redo, undo);

    void Step(List<(string text, Vector2Int min)> from, List<(string text, Vector2Int min)> to)
    {
        if (from.Count == 0) return;
        to.Add(Snapshot());
        var (text, min) = from[^1];
        from.RemoveAt(from.Count - 1);
        d.SetText(text, min);
        Changed();
    }

    void Changed()
    {
        dirty = true;
        version++;
        ghost = false;
        hoverKey = null;
        Rebuild();
        if (!stroke && !modal) ShowHud(); // while painting the HUD waits for the end of the stroke
    }

    // ---------- per frame ----------

    void Update()
    {
        Autosave();
        var kb = Keyboard.current; // null on a phone without keyboard
        var mouse = Mouse.current;
        bool touch = GameUI.TouchMode && Touchscreen.current != null;
        if (!touch && mouse == null) return;
        if (modal)
        {
            if (kb != null && kb.escapeKey.wasPressedThisFrame) ShowHud();
            HideHover();
            return;
        }
        bool held = touch ? Touchscreen.current.primaryTouch.press.isPressed : mouse.leftButton.isPressed;
        if (aimDrag && !held) { aimDrag = false; ShowHud(); } // the slider's drag ended: the name gets its "*"
        if (hudTouch != GameUI.TouchMode) { hudTouch = GameUI.TouchMode; ShowHud(); } // finger <-> mouse: the camera buttons come / go
        if (kb != null) Keys(kb);
        if (!enabled) return; // a key left the editor (playtest, exit)
        bool ctrl = kb != null && kb.ctrlKey.isPressed, shift = kb != null && kb.shiftKey.isPressed;
        erase = !IsToolBrush && (ctrl || brush is ' ' or LevelDraft.BallEraser);
        if (touch) TouchInput(Touchscreen.current);
        else
        {
            bool overUi = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            CameraInput(kb, mouse, overUi);
            var pos = mouse.position.ReadValue();
            Aim(pos, !overUi);
            var left = mouse.leftButton;
            if (left.wasPressedThisFrame && !overUi) dragFrom = pos;
            if (kb == null || !kb.altKey.isPressed) // Alt + left = orbit
                PointerInput(left.wasPressedThisFrame && !overUi, left.isPressed, left.wasReleasedThisFrame, pos, mouse.delta.ReadValue(), shift);
        }
        PlaceCamera();
        ShowHover();
        Grid();
    }

    // the cell / sub cell under a screen point on the current floor (hit = false off the table plane or over a button)
    void Aim(Vector2 screen, bool can)
    {
        var ray = mouseRay = Camera.main.ScreenPointToRay(screen);
        float dist = 0;
        hit = can && new Plane(Vector3.up, Vector3.up * FloorY).Raycast(ray, out dist);
        if (!hit) return;
        var p = ray.GetPoint(dist);
        cell = new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
        sub = new Vector2Int(Mathf.RoundToInt(p.x * LevelBuilder.Sub), Mathf.RoundToInt(p.z * LevelBuilder.Sub));
    }

    // ---------- swipe / tap (Geometry Dash) ----------

    /// <summary>Swipe on: dragging paints. Off: dragging moves the view and a tap paints one cell.</summary>
    public bool swipe;
    const string SwipeKey = "MiniPool.swipe";
    public void ToggleSwipe() { swipe = !swipe; PlayerPrefs.SetInt(SwipeKey, swipe ? 1 : 0); ShowHud(); }
    Vector2 dragFrom;
    bool panning, painting; // this gesture moves the view / paints (decided when it starts)
    const float TapSlop = 18; // pixels a tap may wander before it is a drag

    // one pointer (left mouse or one finger): Swipe on (or Shift for the rectangle, or placing "Da qui") = drag paints;
    // off = a drag pans the table under the pointer, a press released without moving is a click
    void PointerInput(bool down, bool held, bool up, Vector2 pos, Vector2 delta, bool shift)
    {
        if (down) { painting = swipe || shift || rect || placingStart; panning = false; }
        if (painting) { PaintInput(down, held, up, shift); if (up) painting = false; return; }
        if (held && !down && !panning && (pos - dragFrom).sqrMagnitude > TapSlop * TapSlop) panning = true;
        if (panning) { hit = false; if (held) Pan(pos - delta, pos); }
        if (up && !panning && hit) PaintInput(true, false, true, shift);
        if (up) panning = false;
    }

    // the table point under `from` moves under `to`
    void Pan(Vector2 from, Vector2 to)
    {
        var plane = new Plane(Vector3.up, Vector3.up * FloorY);
        var cam = Camera.main;
        Ray a = cam.ScreenPointToRay(from), b = cam.ScreenPointToRay(to);
        if (plane.Raycast(a, out float da) && plane.Raycast(b, out float db)) focus += a.GetPoint(da) - b.GetPoint(db);
    }

    readonly Dictionary<int, bool> fingerOnUi = new();
    bool pinched; // two fingers were down in this gesture: lifting them never paints
    enum Two { Undecided, Move, Turn }
    Two two; // what this two-finger gesture does, locked once the fingers moved a bit: slide together = move, pinch / twist = zoom + turn
    float twoMove, twoTurn; // pixels each way so far, before the lock
    const float TwoLock = 24;

    // fingers that went down on the table: one = PointerInput, two = drag the table and pinch the zoom
    void TouchInput(Touchscreen ts)
    {
        Vector2 a = default, b = default, da = default, db = default;
        int n = 0;
        bool down = false, up = false;
        foreach (var t in ts.touches)
        {
            int id = t.touchId.ReadValue();
            if (t.press.wasPressedThisFrame) fingerOnUi[id] = EventSystem.current && EventSystem.current.IsPointerOverGameObject(id);
            if (!fingerOnUi.TryGetValue(id, out bool onUi) || onUi) continue;
            if (t.press.wasReleasedThisFrame) { up = true; if (n == 0) a = t.position.ReadValue(); }
            if (!t.press.isPressed) continue;
            if (t.press.wasPressedThisFrame) down = true;
            if (n == 0) { a = t.position.ReadValue(); da = t.delta.ReadValue(); }
            else if (n == 1) { b = t.position.ReadValue(); db = t.delta.ReadValue(); }
            n++;
        }
        if (n >= 2)
        {
            if (!pinched && (painting || stroke)) PaintInput(false, false, true, false); // the second finger ends the stroke
            if (!pinched) { two = Two.Undecided; twoMove = twoTurn = 0; }
            pinched = true;
            painting = panning = false;
            hit = false;
            Vector2 was = (a - da) - (b - db), now = a - b;
            float twist = was.sqrMagnitude > 1 && now.sqrMagnitude > 1 ? Vector2.SignedAngle(was, now) : 0;
            if (two == Two.Undecided)
            {
                twoMove += ((da + db) / 2).magnitude;
                twoTurn += Mathf.Abs(now.magnitude - was.magnitude) + Mathf.Abs(twist) * Mathf.Deg2Rad * now.magnitude / 2; // spread + arc the fingers draw
                if (Mathf.Max(twoMove, twoTurn) > TwoLock) two = twoMove > twoTurn ? Two.Move : Two.Turn;
            }
            if (two == Two.Move) Pan((a - da + b - db) / 2, (a + b) / 2);
            else if (two == Two.Turn)
            {
                if (was.magnitude > 1 && now.magnitude > 1) distance = Mathf.Clamp(distance * was.magnitude / now.magnitude, 3, 80);
                yaw += twist; // the table turns with the fingers
            }
            return;
        }
        if (pinched) { hit = false; if (n == 0) pinched = false; return; }
        if (n == 0 && !up) { hit = false; return; } // no finger: no hover box on a phone
        if (down) dragFrom = a;
        Aim(a, true);
        PointerInput(down, n == 1, up && n == 0, a, da, false);
        if (n == 0) hit = false;
    }

    /// <summary>Camera buttons (Geometry Dash's zoom on the left).</summary>
    public void Zoom(int dir) => distance = Mathf.Clamp(distance * Mathf.Pow(0.8f, dir), 3, 80);
    public void TopView() => pitch = pitch > 85 ? 55 : 89.9f;
    /// <summary>The orbit knob dragged by <paramref name="delta"/> pixels: sideways turns, up / down tilts (a screen height = 3/4 turn).</summary>
    public void Orbit(Vector2 delta)
    {
        var d = delta * (270f / Screen.height) * GameManager.Sensitivity;
        yaw += d.x;
        pitch = Mathf.Clamp(pitch - d.y, 15, 89.9f);
    }

    void Keys(Keyboard kb)
    {
        bool ctrl = kb.ctrlKey.isPressed, shift = kb.shiftKey.isPressed;
        if (Mouse.current != null && Mouse.current.rightButton.isPressed) return; // right held: the letters fly the camera
        if (ctrl && kb.zKey.wasPressedThisFrame) { if (shift) Redo(); else Undo(); }
        if (ctrl && kb.yKey.wasPressedThisFrame) Redo();
        if (ctrl && kb.sKey.wasPressedThisFrame) Save();
        if (kb.digit1Key.wasPressedThisFrame) SelectTab(Tab.Build);
        if (kb.digit2Key.wasPressedThisFrame) SelectTab(Tab.Edit);
        if (kb.digit3Key.wasPressedThisFrame) SelectTab(Tab.Delete);
        if ((LevelBuilder.IsOriented(brush) || TurningClip) && !ctrl)
        {
            int step = shift && !TurningClip ? 45 : 90; // a clip only turns by 90
            if (kb.rKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame) Rotate(step);
            if (kb.qKey.wasPressedThisFrame) Rotate(-step);
        }
        if (brush == LevelBuilder.Track && !ctrl && (kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame))
        {
            tilt = Mathf.Clamp(tilt + (kb.wKey.wasPressedThisFrame ? 1 : -1), -1, 1);
            ShowHud();
        }
        if (brush == LevelBuilder.Cannon && !ctrl && (kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame))
        {
            int dir = kb.wKey.wasPressedThisFrame ? 1 : -1;
            if (shift) StepElev(dir); else SetPower(power + dir);
        }
        if (LevelBuilder.Linked(brush) && !ctrl && (kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) StepLink(kb.wKey.wasPressedThisFrame ? 1 : -1);
        if (kb.pKey.wasPressedThisFrame) Pick();
        if (kb.fKey.wasPressedThisFrame && !ctrl) ToggleFill();
        if (kb.xKey.wasPressedThisFrame && TurningClip) Mirror();
        if (kb.gKey.wasPressedThisFrame) ToggleGrid();
        if (kb.pageUpKey.wasPressedThisFrame) ChangeFloor(1);
        if (kb.pageDownKey.wasPressedThisFrame) ChangeFloor(-1);
        if (kb.tKey.wasPressedThisFrame) TopView();
        if (kb.homeKey.wasPressedThisFrame) Frame();
        if (kb.escapeKey.wasPressedThisFrame)
        {
            if (placingStart) { placingStart = false; ShowHud(); }
            else if (rectStart.HasValue) { rectStart = null; stroke = false; }
            else if (picking) TogglePick();
            else if (d.clip != null) CancelClip();
            else Exit();
        }
    }

    // like Unity's Scene view: right drag looks around (the camera turns in place), right + WASD / QE flies (Shift faster),
    // middle drag pans, Alt + left orbits, Alt + right and the wheel zoom; the arrows move the view
    void CameraInput(Keyboard kb, Mouse mouse, bool overUi)
    {
        bool alt = kb != null && kb.altKey.isPressed;
        var delta = mouse.delta.ReadValue();
        float turn = 0.25f * GameManager.Sensitivity;
        bool right = mouse.rightButton.isPressed;
        if (mouse.middleButton.isPressed) Pan(mouse.position.ReadValue() - delta, mouse.position.ReadValue());
        if (alt && mouse.leftButton.isPressed)
        {
            yaw += delta.x * turn;
            pitch = Mathf.Clamp(pitch - delta.y * turn, 15, 89.9f);
        }
        else if (alt && right) distance = Mathf.Clamp(distance * Mathf.Pow(0.995f, delta.x - delta.y), 3, 80);
        else if (right)
        {
            var eye = focus - Quaternion.Euler(pitch, yaw, 0) * Vector3.forward * distance; // the camera stays, the view turns
            yaw += delta.x * turn;
            pitch = Mathf.Clamp(pitch - delta.y * turn, 15, 89.9f);
            focus = eye + Quaternion.Euler(pitch, yaw, 0) * Vector3.forward * distance;
        }
        if (!overUi)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0) distance = Mathf.Clamp(distance * Mathf.Pow(0.9f, Mathf.Sign(scroll)), 3, 80);
        }
        if (kb == null || kb.ctrlKey.isPressed) return;
        var rot = Quaternion.Euler(pitch, yaw, 0);
        var move = Quaternion.Euler(0, yaw, 0) * new Vector3((kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0), 0,
            (kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0));
        if (right) // fly: forward is where the camera looks
            move += rot * new Vector3((kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0), 0, (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0))
                + Vector3.up * ((kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0));
        focus += move * (distance * 0.8f * (kb.shiftKey.isPressed ? 3 : 1) * Time.unscaledDeltaTime);
    }

    void PlaceCamera()
    {
        var rot = Quaternion.Euler(pitch, yaw, 0);
        Camera.main.transform.SetPositionAndRotation(focus - rot * Vector3.forward * distance, rot);
    }

    // the whole level in view, from the near side
    public void Frame()
    {
        yaw = 0;
        pitch = 55;
        if (d.Empty) { focus = Vector3.zero; distance = 20; return; }
        var all = d.AllCells.ToList();
        float x0 = all.Min(k => k.x), x1 = all.Max(k => k.x), z0 = all.Min(k => k.y), z1 = all.Max(k => k.y);
        focus = new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2 - 1.5f); // a bit toward the camera: the panel covers the bottom
        distance = Mathf.Clamp(Mathf.Max(x1 - x0, (z1 - z0) * 1.6f) * 0.9f + 6, 6, 80);
    }

    // a press / hold / release that paints (mouse with Swipe on, or a tap)
    void PaintInput(bool pressed, bool held, bool released, bool shift)
    {
        if (placingStart)
        {
            if (pressed && hit) PlaytestFrom(sub);
            return;
        }
        if (picking)
        {
            if (pressed && hit) { picking = false; if (!PickAnyFloor()) Pick(); ShowHud(); }
            return;
        }
        if (pressed && hit)
        {
            shiftPick = shift;
            if (IsToolBrush)
            {
                // no clip yet (or Shift): drag a selection; with a clip: click drops / pastes it
                if (d.clip == null || shift) rectStart = cell;
                else
                {
                    var before = Snapshot();
                    if (d.Paste(cell, sub))
                    {
                        Push(before);
                        if (brush == LevelDraft.MoveTool) d.CancelClip();
                        Changed();
                    }
                }
            }
            else
            {
                stroke = true;
                strokeSaved = false;
                lastPaint = default;
                if (shift || rect) rectStart = cell; // a ball brush has no rectangle: the click paints on release (or picks)
                else Paint();
            }
        }
        else if (held && stroke && !rectStart.HasValue && hit) Paint();
        if (released)
        {
            if (shiftPick && rectStart == cell && PickAnyFloor()) { rectStart = null; stroke = false; shiftPick = false; ShowHud(); return; }
            shiftPick = false;
            if (IsToolBrush && rectStart.HasValue)
            {
                d.Select(brush, rectStart.Value, cell, sub);
                rectStart = null;
                ShowHud();
            }
            else if (stroke)
            {
                if (IsObjectBrush) rectStart = null;
                if (hit) Paint(); // the Shift rectangle (a ball brush: one ball)
                rectStart = null;
                stroke = false;
                ShowHud();
            }
        }
    }

    void Paint()
    {
        if (!rectStart.HasValue && lastPaint == (cell, sub)) return;
        lastPaint = (cell, sub);
        var before = strokeSaved ? default : Snapshot();
        if (!ApplyBrush()) return;
        if (!strokeSaved) { Push(before); strokeSaved = true; }
        Changed();
        Pop();
    }

    /// <summary>The gate / button brush's color one step on (auto, red, blue, ...).</summary>
    public void StepLink(int dir)
    {
        d.StepLink(dir);
        ShowHud();
    }

    bool Filling => fill && !IsObjectBrush && !IsToolBrush && brush != LevelDraft.BallEraser && !rectStart.HasValue;

    // the brush where the mouse is: the secchiello fills the joined area, anything else is LevelDraft.Apply
    bool ApplyBrush()
    {
        d.column = column;
        return Filling ? d.Fill(cell, erase ? ' ' : PaintBrush, PaintAngle, floor, stack) : d.Apply(PaintBrush, cell, sub, rectStart, PaintAngle, floor, stack, erase);
    }

    // juice of a real paint: cubes of the brush's color hop out, the module just placed bounces, a soft click
    void Pop()
    {
        bool small = IsObjectBrush;
        var at = small ? new Vector3(sub.x, 0, sub.y) / LevelBuilder.Sub : new Vector3(cell.x, 0, cell.y);
        at.y = FloorY + 0.05f;
        var color = erase ? new Color(0.9f, 0.3f, 0.3f)
            : small ? BallArt.ColorOf(brush == '0' ? 0 : brush == '*' ? BallArt.Grey : brush == 'R' ? 8 : System.Convert.ToInt32(brush.ToString(), 16))
            : LevelDraft.Brushes.Where(b => b.c == brush).Select(b => b.color).DefaultIfEmpty(Color.white).First();
        Juice.Dust(at, color);
        if (preview != null && !erase && !small)
            foreach (var s in preview.sheets ?? new List<LevelBuilder.Level> { preview }) Juice.Punch(s, cell - previewMin, new Vector3(1.25f, 1.5f, 1.25f));
        Sfx.Play(erase ? Sfx.Kind.Pocket : Sfx.Kind.Cushion, 0.35f);
    }

    // ---------- preview ----------

    float FloorY => floor * LevelBuilder.FloorStep;

    void Rebuild()
    {
        if (preview != null) Destroy(preview.root.gameObject);
        preview = null;
        GameManager.ApplyWorld(Mathf.Max(0, d.theme));
        if (d.Empty) return;
        var lv = LevelBuilder.Build(d.GetText(out var min), "EditorLevel");
        lv.root.position = new Vector3(min.x, 0, min.y);
        previewMin = min;
        CueController.AimPreview(lv, d.cueAngle);
        LevelBuilder.CannonMarks(lv);
        LevelBuilder.LinkMarks(lv);
        preview = lv;
    }

    // rebuilds the preview as if the brush were applied where the mouse is, then puts the real level back
    void ShowHover()
    {
        bool small = IsObjectBrush || d.clip is { fine: true };
        bool over = hit && !placingStart; // "Da qui" picks a spot, it doesn't paint
        var key = over ? $"{(small ? sub : cell)} {rectStart} {PaintBrush} {PaintAngle} {floor} {stack} {column} {erase} {Filling} {version} {d.clip?.GetHashCode()} {d.clip?.min}" : null;
        Box();
        if (key == hoverKey) return;
        // shortcut: the preview rebuilds the whole level, so it waits for the mouse to settle instead of chasing every cell; rebuild only the touched chunk if big levels still stutter
        if (key != pendingKey) { pendingKey = key; pendingAt = Time.unscaledTime; }
        if (key != null && Time.unscaledTime - pendingAt < HoverDelay) return;
        hoverKey = key;
        if (!over)
        {
            if (ghost) { ghost = false; Rebuild(); }
            return;
        }
        var (real, min) = Snapshot();
        bool applied = ApplyBrush();
        if (applied) Rebuild();
        d.SetText(real, min); // the clip and the pick-up stay
        if (!applied && ghost) Rebuild();
        ghost = applied;
    }

    void HideHover()
    {
        if (box) box.SetActive(false);
        if (arrow) arrow.SetActive(false);
        if (ghost) { ghost = false; hoverKey = null; Rebuild(); }
    }

    void Visuals()
    {
        boxPaint ??= BallArt.Ghost(LevelBuilder.Mat(new Color(0.3f, 0.85f, 1f)));
        boxErase ??= BallArt.Ghost(LevelBuilder.Mat(new Color(1f, 0.25f, 0.25f)));
        boxSelect ??= BallArt.Ghost(LevelBuilder.Mat(new Color(1f, 0.85f, 0.3f)));
        box = Plain(LevelBuilder.Visual("EditorBox", PrimitiveType.Cube, Vector3.zero, Vector3.one, Quaternion.identity, Color.white, transform), boxPaint);
        arrow = Plain(LevelBuilder.Visual("EditorArrow", PrimitiveType.Cube, Vector3.zero, Vector3.one, Quaternion.identity, Color.white, transform), boxPaint);
        grid = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(grid.GetComponent<Collider>()); // no PhysX in the levels
        grid.name = "EditorGrid";
        grid.transform.SetParent(transform, false);
        grid.transform.rotation = Quaternion.Euler(90, 0, 0);
        grid.transform.localScale = Vector3.one * GridSize;
        Plain(grid, GridMaterial());
    }

    static GameObject Plain(GameObject g, Material m)
    {
        foreach (var r in g.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return g;
    }

    const int GridSize = 120;
    static Material gridMat;

    // see-through lines on the tile borders, tiled once per tile
    static Material GridMaterial()
    {
        if (gridMat) return gridMat;
        const int N = 32;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                px[y * N + x] = x == 0 || y == 0 || x == N - 1 || y == N - 1 ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
        tex.SetPixels32(px);
        tex.Apply();
        gridMat = new Material(BallArt.Ghost(LevelBuilder.Mat(Color.white))) { mainTexture = tex, mainTextureScale = Vector2.one * GridSize };
        gridMat.color = new Color(1, 1, 1, 0.35f);
        return gridMat;
    }

    // the grid on the current floor, around the camera's focus, lines on the tile borders
    void Grid()
    {
        if (!grid) return;
        grid.transform.position = new Vector3(Mathf.Round(focus.x) + 0.5f, FloorY + 0.012f, Mathf.Round(focus.z) + 0.5f);
    }

    // tinted box over the area the brush would change (red = erase, yellow = selecting), arrow = rotation
    void Box()
    {
        if (!box) return;
        box.SetActive(hit);
        arrow.SetActive(false);
        if (!hit) return;
        var clip = d.clip;
        bool selecting = IsToolBrush && (clip == null || rectStart.HasValue);
        bool dropping = IsToolBrush && clip != null && !rectStart.HasValue;
        bool small = placingStart || (dropping ? clip.fine : IsObjectBrush);
        float scale = small ? 1f / LevelBuilder.Sub : 1f;
        var a = small ? sub : dropping ? cell + clip.min : rectStart ?? cell;
        var b = small ? sub : dropping ? cell + clip.max : cell;
        var min = (Vector2)Vector2Int.Min(a, b) * scale - Vector2.one * scale / 2;
        var max = (Vector2)Vector2Int.Max(a, b) * scale + Vector2.one * scale / 2;
        float h = small ? 0.6f : 0.5f;
        var mat = erase ? boxErase : selecting ? boxSelect : boxPaint;
        var tint = mat.color;
        tint.a = 0.3f + 0.12f * Mathf.Sin(Time.unscaledTime * 6); // breathes: not painted yet
        mat.color = tint;
        box.transform.position = new Vector3((min.x + max.x) / 2, FloorY + h / 2, (min.y + max.y) / 2);
        box.transform.localScale = new Vector3(max.x - min.x, h, max.y - min.y);
        Plain(box, mat);
        if (small || erase || IsToolBrush || Filling || !LevelBuilder.IsOriented(brush)) return;
        var dir = LevelBuilder.AngleDir(SnappedAngle);
        arrow.SetActive(true);
        arrow.transform.SetPositionAndRotation(box.transform.position + Vector3.up * (h / 2 + 0.05f) + dir * 0.25f, Quaternion.LookRotation(dir));
        arrow.transform.localScale = new Vector3(0.1f, 0.05f, 0.6f);
        Plain(arrow, boxSelect);
    }

    /// <summary>The angle the brush really uses: ramps, platforms, diagonal rails, fans, tracks and saws only turn by 90°.</summary>
    public int SnappedAngle => brush is LevelBuilder.Ramp or LevelBuilder.PlatformTile or LevelBuilder.DiagRail or LevelBuilder.DiagFelt or LevelBuilder.WindFan or LevelBuilder.Track or LevelBuilder.Saw
        ? (Mathf.RoundToInt(angle / 90f) * 90 % 360 + 360) % 360 : angle;

    // ---------- brush icons ----------

    public static readonly Dictionary<char, Texture> icons = new(); // by brush char; EditorIconTests saves them as evidence

    /// <summary>3D thumbnail of a brush (null until MakeIcons has rendered it).</summary>
    public static Texture Icon(char c) => icons.TryGetValue(c, out var t) && t ? t : null;

    /// <summary>Renders every brush (a 3x3 felt patch with the tile in the middle, built far away) into its icon texture, now.</summary>
    public static void MakeIcons()
    {
        var cam = new GameObject("BrushIconCam").AddComponent<Camera>();
        cam.fieldOfView = 30;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 20;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.18f, 0.19f, 0.23f);
#if UNITY_EDITOR
        bool async = UnityEditor.ShaderUtil.allowAsyncCompilation;
        UnityEditor.ShaderUtil.allowAsyncCompilation = false; // or a shader still compiling renders as a placeholder
#endif
        var at = new Vector3(-3000, 0, -3000); // far from the table
        foreach (char c in LevelDraft.Brushes.Select(b => b.c).Concat(LevelDraft.BallChars).Where(c => c != ' ').Distinct())
        {
            var text = c == LevelBuilder.FeltWithRails ? "###\n#.#\n###" : LevelBuilder.IsOriented(c) ? $"...\n.{c}.\n...\n---\n> 1 1 90" : $"...\n.{c}.\n...";
            var lv = LevelBuilder.Build(text, "BrushIcon");
            lv.root.position = at;
            var look = at + new Vector3(1, 0.1f, 1);
            cam.transform.position = look + new Vector3(0, 3.2f, -3.2f) * (c == 'R' ? 1.8f : 1f);
            cam.transform.LookAt(look);
            cam.targetTexture = new RenderTexture(160, 160, 24) { antiAliasing = 2 };
            cam.Render();
            icons[c] = cam.targetTexture;
            Object.DestroyImmediate(lv.root.gameObject);
        }
#if UNITY_EDITOR
        UnityEditor.ShaderUtil.allowAsyncCompilation = async;
#endif
        cam.targetTexture = null; // destroyed with its target still attached, the last render came out black
        Object.DestroyImmediate(cam.gameObject);
    }
}
