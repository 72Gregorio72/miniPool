using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// MiniPool > Skin palline: the cue-ball skins file (Resources/Skins/balls.txt, Gacha.Parse / Format) as a list to edit:
// name, colors, pattern, how it's obtained (a slot machine rarity = in the gacha pool), a turning preview of the ball;
// add / duplicate / delete / move; Salva writes the file. Unity can stay open: it's a .txt in Resources.
// "Scegli foto…" turns any picture into the skin's image (Resources/Skins/Images/<name>.png, BallArt.Skin.image): a 2:1
// picture is wrapped around the whole ball, any other one is a sticker on the two sides over the skin's own colors.
class SkinEditorWindow : EditorWindow
{
    const string FilePath = "Assets/Resources/Skins/balls.txt";
    List<BallArt.Skin> skins;
    int sel;
    bool dirty;
    Vector2 scroll;
    PreviewRenderUtility preview;
    Mesh ballMesh;
    Material ballMat;
    Texture2D tex;
    string texFor; // the skin line the texture was made for
    bool wrapAll; // photo mode: false = sticker on two sides, true = wrapped around the whole ball
    const string ImageDir = "Assets/Resources/" + BallArt.ImageFolder;

    [MenuItem("MiniPool/Skin palline")]
    static void Open() => GetWindow<SkinEditorWindow>("Skin palline");

    void OnEnable()
    {
        Load();
        var go = Resources.Load<GameObject>("Models/Ball");
        ballMesh = go ? go.GetComponentInChildren<MeshFilter>().sharedMesh : Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
        preview = new PreviewRenderUtility();
        preview.camera.fieldOfView = 30;
        preview.camera.nearClipPlane = 0.1f;
        preview.camera.farClipPlane = 20;
        preview.camera.clearFlags = CameraClearFlags.SolidColor;
        preview.camera.backgroundColor = new Color(0.16f, 0.17f, 0.2f);
        preview.lights[0].intensity = 1.2f;
        preview.lights[0].transform.rotation = Quaternion.Euler(40, 40, 0);
        ballMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        ballMat.SetFloat("_Smoothness", 0.5f);
    }

    void OnDisable()
    {
        preview?.Cleanup();
        if (ballMat) DestroyImmediate(ballMat);
        DropTex();
    }

    void DropTex()
    {
        if (tex && !EditorUtility.IsPersistent(tex)) DestroyImmediate(tex); // an image skin's texture is an asset: never destroy it
        tex = null;
    }

    void Load()
    {
        skins = Gacha.Parse(File.Exists(FilePath) ? File.ReadAllText(FilePath) : "");
        sel = Mathf.Clamp(sel, 0, Mathf.Max(0, skins.Count - 1));
        dirty = false;
    }

    void Save()
    {
        File.WriteAllText(FilePath, Gacha.Format(skins));
        AssetDatabase.ImportAsset(FilePath);
        BallArt.ReloadSkins();
        dirty = false;
    }

    void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (GUILayout.Button(dirty ? "Salva *" : "Salva", EditorStyles.toolbarButton, GUILayout.Width(70))) Save();
            if (GUILayout.Button("Ricarica", EditorStyles.toolbarButton, GUILayout.Width(70)) && (!dirty || EditorUtility.DisplayDialog("Skin", "Buttare le modifiche?", "Butta", "Annulla"))) Load();
            GUILayout.FlexibleSpace();
            var pool = Enumerable.Range(0, 4).Select(r => $"{Gacha.Rarities[r]} {skins.Count(s => s.req == BallArt.Req.Gacha && s.n == r)}");
            GUILayout.Label("Slot machine: " + string.Join("  ·  ", pool), EditorStyles.miniLabel);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            List();
            using (new EditorGUILayout.VerticalScope()) if (sel < skins.Count) Details(skins[sel]);
        }
    }

    void List()
    {
        using var v = new EditorGUILayout.VerticalScope(GUILayout.Width(230));
        scroll = EditorGUILayout.BeginScrollView(scroll);
        for (int i = 0; i < skins.Count; i++)
        {
            var s = skins[i];
            var r = EditorGUILayout.GetControlRect(GUILayout.Height(20));
            if (i == sel) EditorGUI.DrawRect(r, new Color(0.25f, 0.45f, 0.8f, 0.5f));
            EditorGUI.DrawRect(new Rect(r.x + 2, r.y + 3, 14, 14), s.body);
            EditorGUI.DrawRect(new Rect(r.x + 2, r.y + 8, 14, 4), s.band);
            string tag = s.req == BallArt.Req.Gacha ? Gacha.Rarities[Mathf.Clamp(s.n, 0, 3)] : Gacha.SourceKeys[(int)s.req];
            if (GUI.Button(new Rect(r.x + 20, r.y, r.width - 20, r.height), $"{s.name}   ({tag})", EditorStyles.label)) { sel = i; GUI.FocusControl(null); }
        }
        EditorGUILayout.EndScrollView();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Nuova")) Insert(new BallArt.Skin { name = Unique("Nuova skin"), body = Color.white, band = Color.white, req = BallArt.Req.Gacha });
            if (GUILayout.Button("Duplica") && sel < skins.Count)
            {
                var s = skins[sel];
                Insert(new BallArt.Skin { name = Unique(s.name), body = s.body, band = s.band, pattern = s.pattern, patternColor = s.patternColor, req = s.req, n = s.n, image = s.image });
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            GUI.enabled = sel > 0;
            if (GUILayout.Button("▲")) Move(-1);
            GUI.enabled = sel < skins.Count - 1;
            if (GUILayout.Button("▼")) Move(1);
            GUI.enabled = skins.Count > 1;
            if (GUILayout.Button("Elimina") && EditorUtility.DisplayDialog("Skin", $"Eliminare {skins[sel].name}? Chi la possiede la perde.", "Elimina", "Annulla"))
            {
                skins.RemoveAt(sel);
                sel = Mathf.Clamp(sel, 0, skins.Count - 1);
                dirty = true;
            }
            GUI.enabled = true;
        }
    }

    void Insert(BallArt.Skin s)
    {
        sel = Mathf.Min(sel + 1, skins.Count);
        skins.Insert(sel, s);
        dirty = true;
    }

    void Move(int d)
    {
        (skins[sel], skins[sel + d]) = (skins[sel + d], skins[sel]);
        sel += d;
        dirty = true;
    }

    string Unique(string name)
    {
        string n = name;
        for (int k = 2; skins.Any(s => s.name == n); k++) n = $"{name} {k}";
        return n;
    }

    void Details(BallArt.Skin s)
    {
        EditorGUI.BeginChangeCheck();
        s.name = EditorGUILayout.TextField("Nome", s.name).Replace("|", "");
        if (skins.Count(k => k.name == s.name) > 1) EditorGUILayout.HelpBox("Nome già usato: i nomi devono essere diversi (il possesso è salvato per nome).", MessageType.Error);
        s.body = EditorGUILayout.ColorField(new GUIContent("Corpo"), s.body, true, false, false);
        s.band = EditorGUILayout.ColorField(new GUIContent("Fascia (= corpo: niente)"), s.band, true, false, false);
        s.pattern = (BallArt.Pattern)EditorGUILayout.Popup("Disegno", (int)s.pattern, Gacha.PatternKeys);
        if (s.pattern != BallArt.Pattern.None) s.patternColor = EditorGUILayout.ColorField(new GUIContent("Colore disegno"), s.patternColor, true, false, false);
        s.req = (BallArt.Req)EditorGUILayout.Popup("Come si ottiene", (int)s.req, Gacha.SourceKeys);
        if (s.req == BallArt.Req.Gacha) s.n = EditorGUILayout.Popup("Rarità (slot machine)", Mathf.Clamp(s.n, 0, 3), Gacha.Rarities);
        else if (s.req != BallArt.Req.Free) s.n = EditorGUILayout.IntField(s.req == BallArt.Req.Coins ? "Monete" : "N", s.n);
        if (EditorGUI.EndChangeCheck()) dirty = true;
        Photo(s);
        if (s.req == BallArt.Req.Gacha && s.n == 3) EditorGUILayout.HelpBox("Leggendaria: in gioco brilla (emissione).", MessageType.None);
        EditorGUILayout.LabelField("Riga nel file", EditorStyles.miniBoldLabel);
        EditorGUILayout.SelectableLabel(Gacha.Line(s), EditorStyles.miniLabel, GUILayout.Height(16));

        string line = Gacha.Line(s);
        if (texFor != line)
        {
            DropTex();
            tex = BallArt.SkinTexture(s);
            texFor = line;
            ballMat.mainTexture = tex;
        }
        var r = GUILayoutUtility.GetRect(220, 220, GUILayout.ExpandWidth(false));
        if (Event.current.type == EventType.Repaint && ballMesh)
        {
            preview.BeginPreview(r, GUIStyle.none);
            preview.camera.transform.SetPositionAndRotation(new Vector3(0, 0.6f, -3.2f), Quaternion.Euler(10, 0, 0));
            var size = ballMesh.bounds.size.x;
            preview.DrawMesh(ballMesh, Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(-15, (float)EditorApplication.timeSinceStartup * 40, 0), Vector3.one / size), ballMat, 0);
            preview.camera.Render();
            GUI.DrawTexture(r, preview.EndPreview(), ScaleMode.StretchToFill, false);
        }
        GUILayout.Space(6);
        GUILayout.Label(tex, GUILayout.Width(256), GUILayout.Height(128)); // the texture flat, if the preview stays dark
    }

    void Photo(BallArt.Skin s)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel("Foto");
            GUILayout.Label(s.image ?? "nessuna (colori e disegno)", GUILayout.Width(150));
            wrapAll = EditorGUILayout.Popup(wrapAll ? 1 : 0, new[] { "Adesivo sui due lati", "Avvolgi tutta (2:1)" }, GUILayout.Width(150)) == 1;
            if (GUILayout.Button("Scegli foto…", GUILayout.Width(100)))
            {
                string path = EditorUtility.OpenFilePanel("Foto della skin", "", "png,jpg,jpeg");
                if (!string.IsNullOrEmpty(path)) MakeImage(s, path);
            }
            if (s.image != null && GUILayout.Button("Togli", GUILayout.Width(50))) { s.image = null; dirty = true; }
        }
        if (s.image != null) EditorGUILayout.HelpBox("Con una foto colori e disegno non si vedono; il colore del corpo serve ai cubetti in buca.", MessageType.None);
    }

    // the picture -> a 1024 x 512 equirectangular PNG with the Ball model's mapping (u around, pos = (cos lon, y, sin lon),
    // front +z at u = 0.25 where the viewer's right is -x); a sticker sits on +z and -z over the skin's own texture
    void MakeImage(BallArt.Skin s, string path)
    {
        var photo = new Texture2D(2, 2);
        if (!photo.LoadImage(File.ReadAllBytes(path))) { EditorUtility.DisplayDialog("Skin", "Immagine non valida.", "OK"); DestroyImmediate(photo); return; }
        const int W = 1024, H = 512;
        float aspect = (float)photo.width / photo.height;
        bool wrap = wrapAll || aspect > 1.8f;
        string keep = s.image;
        s.image = null;
        var under = BallArt.SkinTexture(s); // the colors and pattern under a sticker (readable: made in code)
        s.image = keep;
        float hx = aspect >= 1 ? 0.8f : 0.8f * aspect, hy = aspect >= 1 ? 0.8f / aspect : 0.8f;
        var px = new Color[W * H];
        var sum = Color.clear;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                Color c;
                if (wrap) c = photo.GetPixelBilinear(u, v);
                else
                {
                    c = under.GetPixelBilinear(u, v);
                    float lon = u * 2 * Mathf.PI, lat = (v - 0.5f) * Mathf.PI;
                    var d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    float side = Mathf.Sign(d.z), sx = -d.x * side, sy = d.y;
                    if (Mathf.Abs(d.z) > 0.15f && Mathf.Abs(sx) < hx && Mathf.Abs(sy) < hy)
                    {
                        var p = photo.GetPixelBilinear((sx / hx + 1) / 2, (sy / hy + 1) / 2);
                        c = Color.Lerp(c, p, p.a);
                    }
                }
                c.a = 1;
                px[y * W + x] = c;
                sum += c;
            }
        DestroyImmediate(photo);
        if (!EditorUtility.IsPersistent(under)) DestroyImmediate(under);
        var outTex = new Texture2D(W, H, TextureFormat.RGB24, false);
        outTex.SetPixels(px);
        string file = new string(s.name.Where(char.IsLetterOrDigit).ToArray());
        if (file.Length == 0) file = "Skin";
        Directory.CreateDirectory(ImageDir);
        File.WriteAllBytes(ImageDir + file + ".png", outTex.EncodeToPNG());
        DestroyImmediate(outTex);
        AssetDatabase.ImportAsset(ImageDir + file + ".png");
        s.image = file;
        s.body = s.band = sum / (W * H); // the cubes when it's potted
        texFor = null; // same line, new picture: remake the preview
        BallArt.ReloadSkins();
        dirty = true;
    }

    void Update() => Repaint(); // the preview ball turns
}
