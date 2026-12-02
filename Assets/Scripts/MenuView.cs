using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The menu's hand-edited layout (Resources/Menu/Menu.prefab, made by MenuPrefabCreator; the instance in the Menu scene wins).
/// The room is the menu: a camera per place (home = the room from 3/4 with the world's level balls on the table, levels = over
/// the table, skins = the side table with the tray of cue balls); GameUI flies the game camera from one to the other.
/// GameUI only fills texts, wires the buttons and moves things. In edit mode it builds the room (level balls with Home or
/// Levels on, the tray with Skins) as an unsaved preview, and the Game view shows the active panel's camera.
/// The table is always built at the world origin: keep this object's root at (0, 0, 0).
/// </summary>
[ExecuteAlways]
public class MenuView : MonoBehaviour
{
    [Header("Camera e tavolo")]
    [Tooltip("Home: la stanza vista di 3/4 con le palle dei livelli sul tavolo. Al Play la camera principale vola sulla posa della pagina e queste si spengono.")]
    public Camera homeView;
    [Tooltip("Selezione livelli: sopra il tavolo (posizione, rotazione, FOV)")]
    public Camera view;
    [Tooltip("La stanza del menu: ogni pezzo (pareti, pavimento, tappeto, quadri, rastrelliera, lampade) si sposta, ruota, copia o cancella a mano. I colori seguono il mondo (RoomPart). Vuoto = stanza generata dal codice")]
    public Transform room;
    [Tooltip("Misura della stanza del menu: x = larghezza, y = altezza, z = profondità (unità del mondo, 7 = 1 m), centrata sul tavolo. Pavimento, soffitto e pareti si rifanno da soli; i mobili restano dove li metti")]
    public Vector3 roomSize = new(60, 21, 50);
    [Tooltip("Schermi nella stanza (canvas world space): la locandina del campione (profilo) e il monitor del PC (multiplayer, amici, community). Le pagine si disegnano qui dentro e la camera vola davanti")]
    public RectTransform posterScreen, pcScreen;
    [Tooltip("Barra delle schede del PC (Gioca, Amici, Online, Community, Esci): un pulsante per scheda, in quest'ordine")]
    public Button[] pcTabs;
    [Tooltip("Cerniera dell'anta della porta di Crea livelli: si apre girando attorno alla sua y")]
    public Transform doorHinge;
    [Tooltip("Dove stanno le palle dei livelli 1..15, in ordine (si spostano nella Scene view)")]
    public Transform[] levelSlots = new Transform[15];
    public float ballScale = 1.4f;
    [Tooltip("Ingrandimento della palla sotto il mouse")] public float hoverScale = 1.25f;
    [Tooltip("Linea sul panno che unisce le palle in ordine")] public bool joinLine = true;
    public float lineWidth = 0.07f;
    [Tooltip("Colore della linea: 0 = colore del panno, 1 = lineColor")] [Range(0, 1)] public float lineMix = 0.35f;
    public Color lineColor = new(0.96f, 0.92f, 0.84f);

    [Header("UI")]
    public Canvas canvas;
    public RectTransform home, levels;
    [Tooltip("Gioca, Multiplayer, Crea livelli, Skin, Gacha, Impostazioni, Esci: in quest'ordine. Il testo è il primo Text figlio")]
    public Button[] homeItems = new Button[7];
    public Color itemColor = new(0.96f, 0.92f, 0.84f), itemSelected = new(0.96f, 0.78f, 0.32f);
    [Tooltip("Distanza (unità del canvas) della bianca dal bordo sinistro del testo scelto")] public float markerGap = 42;
    public Text worldCaption, worldTitle;
    [Tooltip("{0} = numero del mondo")] public string captionFormat = "MONDO {0}";
    public Button menuButton, hardButton, prevWorld, nextWorld;
    [Tooltip("Finestra sopra la palla sotto il mouse; la posizione la decide il gioco")] public RectTransform popup;
    public RawImage popupPreview;
    public Text popupName, popupInfo;
    [Tooltip("{0} = numero del livello nel mondo")] public string nameFormat = "LIVELLO {0}";
    [Tooltip("Spazio tra la palla e la finestra (unità del canvas). Se sopra non c'è posto la finestra va sotto la palla")] public float popupGap = 36;
    [Tooltip("Pannello della scelta del mondo (prima dei livelli)")] public RectTransform worlds;
    [Tooltip("Carta modello: si copia una volta per mondo nello stesso genitore (es. con un HorizontalLayoutGroup)")] public MenuWorldCard worldCard;
    [Tooltip("Ingrandimento della carta scelta")] public float cardHoverScale = 1.06f;

    [Header("Skin della bianca")]
    [Tooltip("Camera della pagina skin (guarda il tavolino col vassoio)")] public Camera skinView;
    [Tooltip("Centro del piano del tavolino delle skin nella stanza; il vassoio ha le righe verso la sua +z (la prima in fondo)")] public Transform skinSpot;

    /// <summary>Rotation of a tray ball: its front (+z, the face of an image skin) up at the camera above the tray, its top
    /// toward the top of the screen (the camera's up is skinSpot.forward).</summary>
    public Quaternion TrayFace => skinSpot ? Quaternion.LookRotation(Vector3.up, skinSpot.forward) : Quaternion.identity;
    public RectTransform skins;
    public Text skinName, skinState;
    public Button tableSkinButton, skinBackButton;
    [Tooltip("Conche per riga nel vassoio; 0 = vassoio quadrato (righe = colonne, quante bastano per tutte le skin)")] public int skinColumns;
    [Tooltip("Misura di una casella del vassoio (una conca): x lungo la riga, y tra le righe (unità del mondo)")] public Vector2 skinSpacing = new(0.75f, 0.75f);
    public float skinBallScale = 1f;

    [Header("Gacha")]
    [Tooltip("La macchina gacha della stanza (cupola di vetro piena di palline, gacha delle skin): figli GachaDome (vetro), GachaBalls (centro della cupola: il codice ci mette le palline), GachaButton1Push / GachaButton10Push (pulsanti ×1 / ×10, si schiacciano lungo forward), GachaHole (fondo del tunnel d'uscita), GachaTray (dove si ferma la palla vinta), GachaLight / GachaHoleLight (luci spente, le accende il codice). Si sposta a mano")]
    public Transform slotMachine;
    [Tooltip("Camera della pagina Gacha (guarda la macchina, i testi stanno a destra; vede anche la fila delle 10 palline davanti)")] public Camera slotView;

    [HideInInspector] public int layoutVersion; // MenuPrefabCreator.Upgrade

    /// <summary>Rows of the skin tray for `count` balls (skinColumns, 0 = square).</summary>
    public int TrayRows(int count)
    {
        int cols = skinColumns > 0 ? skinColumns : Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
        return skinColumns > 0 ? Mathf.Max(1, (count + cols - 1) / cols) : cols;
    }

    const float TrayCellHeight = 0.4f, TrayBowlDepth = 0.24f; // BallTrayCell in Blender/make_models.py (cell = 1 x 1)
    const float TrayBorder = 0.35f, TrayBaseHeight = 0.15f;

    /// <summary>Builds the side table at skinSpot (wooden top and four legs down to the floor) with the black ball tray on
    /// it: one cell with a bowl per skin in a square grid (BallTrayCell models), on a base with a border. Returns its root and
    /// where each of `count` balls sits (world positions, ball centers), row by row from the far side.</summary>
    public Transform SkinTray(Transform parent, int count, Worlds.Theme t, out Vector3[] spots)
    {
        var root = new GameObject("SkinTable").transform;
        root.SetParent(parent, false);
        spots = new Vector3[count];
        if (!skinSpot) return root;
        int cols = skinColumns > 0 ? skinColumns : Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
        int rows = TrayRows(count);
        var o = skinSpot.position;
        var rot = skinSpot.rotation;
        void Part(string model, Vector3 local, Vector3 size, Color c) =>
            LevelBuilder.Visual(model, PrimitiveType.Cube, o + rot * local, size, rot, c, root);
        var cell = new Vector3(skinSpacing.x, TrayCellHeight * skinSpacing.x, skinSpacing.y);
        var tray = new Vector2(cols * cell.x + 2 * TrayBorder, rows * cell.z + 2 * TrayBorder);
        var top = new Vector2(tray.x + 1.2f, tray.y + 1.2f);
        float h = o.y + LevelBuilder.TableHeight; // the low table (CoffeeTable model): from the floor (y = -TableHeight) to the top
        Part("CoffeeTable", new Vector3(0, -h / 2, 0), new Vector3(top.x, h, top.y), t.darkWood);
        Part("BallTrayBase", new Vector3(0, TrayBaseHeight / 2, 0), new Vector3(tray.x, TrayBaseHeight, tray.y), Color.black);
        float y0 = TrayBaseHeight - 0.02f; // cells sunk a little in the base: its chamfer makes the border's edge
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                Part("BallTrayCell", new Vector3((c - (cols - 1) / 2f) * cell.x, y0 + cell.y / 2, ((rows - 1) / 2f - r) * cell.z), cell, Color.black);
        // the ball rests on the bottom of its bowl
        float ballY = y0 + (TrayCellHeight - TrayBowlDepth) * skinSpacing.x + Ball.Radius * skinBallScale;
        for (int i = 0; i < count; i++)
            spots[i] = o + rot * new Vector3((i % cols - (cols - 1) / 2f) * cell.x, ballY, ((rows - 1) / 2f - i / cols) * cell.z);
        return root;
    }

#if UNITY_EDITOR
    Transform preview;
    int previewState; // 1 = Levels panel on (balls on the slots), 2 = Worlds panel on: empty table, 4 = Skins (its camera; the tray is always there), 8 = Home (balls)

    int PanelState() => (levels && levels.gameObject.activeInHierarchy ? 1 : 0) | (worlds && worlds.gameObject.activeInHierarchy ? 2 : 0)
        | (skins && skins.gameObject.activeInHierarchy ? 4 : 0) | (home && home.gameObject.activeInHierarchy ? 8 : 0);
    readonly List<Transform> previewBalls = new();

    void OnEnable()
    {
        if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += Rebuild;
    }

    void OnValidate() // a changed parameter (spacing, scale...) shows right away
    {
        if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += Rebuild;
    }

    void OnDisable() => Clear();

    void Clear()
    {
        if (preview) DestroyImmediate(preview.gameObject);
        preview = null;
        previewBalls.Clear();
    }

    /// <summary>The menu table of world w (0-based) under Resources, edited with MiniPool > Editor Livelli > Tavoli menu: its balls 1-15
    /// are where that world's level balls sit. Missing = the regulation PoolTable with the LevelSlots.</summary>
    public static string TablePath(int w) => $"MenuTables/world{w + 1}";

    /// <summary>The menu table text of world w and whether it's the world's own (its balls = the slots).</summary>
    public static string TableText(int w, out bool own)
    {
        var t = Resources.Load<TextAsset>(TablePath(w));
        own = t;
        return t ? t.text : Resources.Load<TextAsset>("PoolTable")?.text;
    }

    void Rebuild()
    {
        if (!this || Application.isPlaying || !isActiveAndEnabled) return;
        Clear();
        if (transform.parent == null && transform.position != Vector3.zero) transform.position = Vector3.zero; // the table is built at the origin
        var text = TableText(0, out bool own);
        if (text == null) return;
        previewState = PanelState();
        LevelBuilder.SetTheme(Worlds.ThemeOf(0));
        var lv = LevelBuilder.Build(own ? text : text.Split("---")[0], "MenuPreview"); // the regulation table's triangle isn't in the menu
        preview = lv.root;
        if (room) LevelBuilder.PaintRoom(LevelBuilder.RoomShell(lv.bounds.center, roomSize, preview)); // walls of the chosen size
        else
        {
            LevelBuilder.Room(lv);
            // the lamps hide themselves only in Play (LampHider): here they'd hang between the menu camera and the table
            foreach (var lamp in preview.GetComponentsInChildren<LampHider>()) foreach (var r in lamp.GetComponentsInChildren<Renderer>()) r.enabled = false;
        }
        if (!own) // the world's own table brings its balls (MenuTables), else they go on the prefab's slots
            for (int i = 0; i < levelSlots.Length; i++)
                if (levelSlots[i]) previewBalls.Add(LevelBuilder.SpawnBall(i + 1, levelSlots[i].position, preview).transform);
        {
            SkinTray(preview, BallArt.Skins.Length, Worlds.ThemeOf(0), out var spots);
            for (int i = 0; i < spots.Length; i++)
            {
                var b = LevelBuilder.SpawnBall(0, spots[i], preview);
                b.transform.rotation = TrayFace;
                foreach (var r in b.GetComponentsInChildren<Renderer>()) r.sharedMaterial = BallArt.CueMaterial(i);
                b.transform.localScale = Vector3.one * skinBallScale;
            }
        }
        // each page has its camera: the Game view and the canvas follow the panel being edited
        var shown = (previewState & 4) != 0 && skinView ? skinView : (previewState & 8) != 0 && homeView ? homeView : view;
        foreach (var c in new[] { homeView, view, skinView }) if (c) c.enabled = c == shown;
        if (canvas) canvas.worldCamera = shown;
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(preview.gameObject, gameObject.scene); // prefab mode too
        foreach (var t in preview.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
        Update();
    }

    // edit mode: follows the slots while they are dragged, rebuilds when a panel is turned on / off
    void Update()
    {
        if (Application.isPlaying) return;
        if (previewState != PanelState()) { Rebuild(); return; }
        bool editing = GameObject.Find("LevelEditorPreview"); // the Editor Livelli window shows its own table in the same place
        if (preview && preview.gameObject.activeSelf == editing) preview.gameObject.SetActive(!editing);
        for (int i = 0; i < previewBalls.Count && i < levelSlots.Length; i++)
            if (previewBalls[i] && levelSlots[i])
            {
                previewBalls[i].localScale = Vector3.one * ballScale;
                previewBalls[i].position = new Vector3(levelSlots[i].position.x, Ball.Radius * ballScale, levelSlots[i].position.z);
            }
    }
#endif
}
