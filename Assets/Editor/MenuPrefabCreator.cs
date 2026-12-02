using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Creates Resources/Menu/Menu.prefab (MenuView): the home and level select layout to edit by hand in Unity.
// Made once (on load if missing, or from the menu); after that the prefab is the source and is never overwritten
// except by "Rigenera prefab menu".
[InitializeOnLoad]
static class MenuPrefabCreator
{
    const string Folder = "Assets/Resources/Menu", Path = Folder + "/Menu.prefab";
    static readonly Color Cream = new(0.96f, 0.92f, 0.84f), Gold = new(0.96f, 0.78f, 0.32f), Ink = new(0.12f, 0.13f, 0.16f),
        Glass = new(1, 1, 1, 0.14f);
    static Font title, body;
    static Sprite rounded, knob;

    static MenuPrefabCreator()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(Path)) Create();
            else Upgrade();
        };
    }

    [MenuItem("MiniPool/Rigenera prefab menu")]
    static void Regenerate()
    {
        if (File.Exists(Path) && !EditorUtility.DisplayDialog("Prefab menu", "Ricreare il prefab del menu? Le modifiche fatte a mano vanno perse.", "Rigenera", "Annulla")) return;
        AssetDatabase.DeleteAsset(Path);
        Create();
    }

    const int Version = 14; // 14: the gacha machine (glass dome) instead of the slot machine, home item "GACHA"; 13: the slot machine left of the cue rack + home item "SLOT MACHINE"; 2: popup = only the preview, world select panel; 3: UI glued to the table, fewer texts;
    // 4: world cards with preview / dots / highlight, skin page on the upright table; 5: the room is the menu (home camera
    // from 3/4, skin tray on a side table); 6: home camera higher and farther, the whole table right of the items; 7: square ball tray; 8: the room
    // as objects in the prefab (placed by hand); 9: room size in MenuView (walls generated), lounge corner right of the
    // cue rack: the skin tray on a low table between two armchairs; 11: the champion poster (profile), the PC desk
    // (multiplayer, friends, community) and the door of "Crea livelli"; 12: the doorway clear (dark box over the chair rail,
    // no painting in front)

    static void LoadAssets()
    {
        title = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/AlfaSlabOne-Regular.ttf");
        body = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/BarlowCondensed-SemiBold.ttf");
        rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
    }

    // shortcut: if the prefab is open in Prefab Mode its auto save can write the old copy back; then close it and run this
    [MenuItem("MiniPool/Aggiorna prefab menu")]
    static void UpgradeNow()
    {
        if (UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()?.assetPath == Path)
        {
            EditorUtility.DisplayDialog("Prefab menu", "Chiudi il prefab Menu (Prefab Mode) e riprova.", "OK");
            return;
        }
        Upgrade();
    }

    // brings a prefab made by an older version up to date, touching only what changed (the rest of the hand edits stay)
    static void Upgrade()
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
        if (!asset || !asset.TryGetComponent(out MenuView current) || current.layoutVersion >= Version) return;
        var root = PrefabUtility.LoadPrefabContents(Path);
        var v = root.GetComponent<MenuView>();
        if (v)
        {
            LoadAssets();
            if (v.layoutVersion < 2)
            {
                if (v.popupName) Object.DestroyImmediate(v.popupName.gameObject);
                if (v.popupInfo) Object.DestroyImmediate(v.popupInfo.gameObject);
                if (v.popupPreview) FillPopup(v.popupPreview);
                if (!v.worlds && v.canvas) BuildWorlds(v, (RectTransform)v.canvas.transform);
            }
            if (v.layoutVersion < 3) GlueToTable(v);
            if (v.layoutVersion < 4)
            {
                if (v.worldCard) CardDetails(v.worldCard);
                if (!v.skins && v.canvas) BuildSkins(v, (RectTransform)v.canvas.transform);
            }
            if (v.layoutVersion < 6) RoomViews(v);
            else if (v.layoutVersion < 7) v.skinColumns = 0;
            if (v.layoutVersion < 10) BakeRoom(v);
            else if (v.layoutVersion < 11 && v.room) { RoomExtras(v, v.room); SaveRoomAssets(v.room, false); }
            else if (v.layoutVersion < 12 && v.room) ClearDoorway(v.room);
            if (v.layoutVersion < 13) SlotItem(v);
            if (v.layoutVersion < 14)
            {
                if (v.layoutVersion >= 10 && v.room) { GachaCorner(v, v.room); SaveRoomAssets(v.room, false); } // older ones got it in BakeRoom
                if (v.homeItems is { Length: > 4 } items && items[4] && items[4].GetComponentInChildren<Text>() is { } t) { items[4].name = t.text = "GACHA"; }
            }
            v.layoutVersion = Version;
            PrefabUtility.SaveAsPrefabAsset(root, Path);
            Debug.Log($"MiniPool: {Path} aggiornato alla versione {Version}");
        }
        PrefabUtility.UnloadPrefabContents(root);
    }

    // v3: the canvas scales with the screen height like the table does (the camera's FOV is vertical) and every element is
    // anchored to the screen center, so the UI stays on the felt on any screen shape (same look on 16:9); home texts move
    // right, off the rail; the captions around MINIPOOL and the controls lines go
    static void GlueToTable(MenuView v)
    {
        var scaler = v.canvas ? v.canvas.GetComponent<CanvasScaler>() : null;
        if (scaler) scaler.matchWidthOrHeight = 1;
        var size = scaler ? scaler.referenceResolution : new Vector2(1920, 1080);
        foreach (var panel in new[] { v.home, v.levels, v.worlds })
        {
            if (!panel) continue;
            foreach (RectTransform rt in panel)
            {
                if (rt.anchorMin != rt.anchorMax) continue; // stretched: already follows the screen
                rt.anchoredPosition += Vector2.Scale(rt.anchorMin - new Vector2(0.5f, 0.5f), size);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                if (panel == v.home) rt.anchoredPosition += new Vector2(HomeShift, 0);
            }
        }
        foreach (var (panel, name) in new[] { (v.home, "Caption"), (v.home, "Subtitle"), (v.home, "Help"), (v.levels, "Help") })
            if (panel && panel.Find(name) is { } t) Object.DestroyImmediate(t.gameObject);
    }

    const float HomeShift = 110;

    // world card: the felt shows the world's first level turning, the number in a dark badge on its corner,
    // a row of dots (one per level) between name and progress, a gold outline on the chosen card
    static void CardDetails(MenuWorldCard card)
    {
        var c = (RectTransform)card.transform;
        if (card.felt && !card.preview)
        {
            var pr = new GameObject("Preview", typeof(RectTransform), typeof(RawImage)).GetComponent<RectTransform>();
            pr.SetParent(card.felt.transform, false);
            pr.SetAsFirstSibling();
            pr.anchorMin = Vector2.zero;
            pr.anchorMax = Vector2.one;
            pr.offsetMin = new Vector2(8, 8);
            pr.offsetMax = new Vector2(-8, -8);
            card.preview = pr.GetComponent<RawImage>();
            card.preview.raycastTarget = false;
        }
        if (card.number && card.felt)
        {
            var badge = Img(card.felt.transform, "Badge", Ink, knob, Vector2.zero, new Vector2(68, 68), new Vector2(0, 1));
            badge.pivot = new Vector2(0.5f, 0.5f);
            badge.anchoredPosition = new Vector2(30, -30);
            var n = card.number.rectTransform;
            n.SetParent(badge, false);
            n.anchorMin = Vector2.zero;
            n.anchorMax = Vector2.one;
            n.pivot = new Vector2(0.5f, 0.5f);
            n.offsetMin = n.offsetMax = Vector2.zero;
            card.number.fontSize = 36;
        }
        if (card.title) card.title.rectTransform.anchoredPosition = new Vector2(0, 112);
        if (card.progress) card.progress.rectTransform.anchoredPosition = new Vector2(0, 26);
        if (!card.dot)
        {
            var row = Rect(c, "Dots", new Vector2(0, 66), new Vector2(330, 16), new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f));
            var g = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = 6;
            g.childAlignment = TextAnchor.MiddleCenter;
            g.childControlWidth = g.childControlHeight = g.childForceExpandWidth = g.childForceExpandHeight = false;
            card.dot = Img(row, "Dot", Cream, knob, Vector2.zero, new Vector2(14, 14), new Vector2(0.5f, 0.5f)).GetComponent<Image>();
        }
        if (!card.highlight && card.frame)
        {
            var o = card.frame.gameObject.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = Gold;
            o.effectDistance = new Vector2(7, 7);
            o.enabled = false;
            card.highlight = o;
        }
    }

    // skin page: its own camera with the table upright (long side up the screen), title on the left, name / state / buttons on the right
    static void BuildSkins(MenuView v, RectTransform canvas)
    {
        v.skinView = new GameObject("SkinCamera").AddComponent<Camera>();
        v.skinView.transform.SetParent(v.transform);
        v.skinView.fieldOfView = 60;
        v.skinView.nearClipPlane = 0.05f;
        v.skinView.depth = 10;
        v.skinView.clearFlags = CameraClearFlags.SolidColor;
        v.skinView.backgroundColor = Worlds.ThemeOf(0).sky;
        v.skinView.enabled = false; // MenuView turns it on while the Skins panel is being edited
        float h = 9.5f * 1.03f / Mathf.Tan(30 * Mathf.Deg2Rad); // 19 tiles from top to bottom of the screen
        v.skinView.transform.SetPositionAndRotation(new Vector3(9, h, 5), Quaternion.Euler(90, 90, 0));

        var center = new Vector2(0.5f, 0.5f);
        v.skins = Panel(canvas, "Skins");
        Txt(v.skins, "Title", "SKIN", title, 130, Cream, new Vector2(-880, 380), new Vector2(700, 160), TextAnchor.MiddleLeft, center);
        v.skinName = Txt(v.skins, "Name", "CLASSICA", title, 64, Cream, new Vector2(380, 80), new Vector2(560, 80), TextAnchor.MiddleLeft, center);
        v.skinState = Txt(v.skins, "State", "IN USO", body, 30, Gold, new Vector2(384, 20), new Vector2(560, 40), TextAnchor.MiddleLeft, center);
        v.tableSkinButton = Btn(v.skins, "Skin tavolo", Glass, rounded, new Vector2(380, -250), new Vector2(300, 70), 30, Color.white, TextAnchor.MiddleCenter, center);
        v.skinBackButton = Btn(v.skins, "Indietro", Glass, rounded, new Vector2(380, -340), new Vector2(300, 70), 30, Color.white, TextAnchor.MiddleCenter, center);
        v.skins.gameObject.SetActive(false);
    }

    // v5, the room is the menu: the home camera sees the table from 3/4 (from the near long side, the table right of the
    // home items), the skin table stands by the -x wall (its tray's rows toward the wall) and the skin camera looks at it
    // from the room, the tray left of the name and buttons
    static void RoomViews(MenuView v)
    {
        v.homeView = Cam(v, v.homeView, "HomeCamera", new Vector3(-7, 15, -15), new Vector3(4, -2, 6), 45);
        if (!v.skinSpot)
        {
            v.skinSpot = new GameObject("SkinSpot").transform;
            v.skinSpot.SetParent(v.transform);
        }
        v.skinSpot.SetPositionAndRotation(new Vector3(-8, -0.6f, 5), Quaternion.Euler(0, -90, 0));
        v.skinView = Cam(v, v.skinView, "SkinCamera", new Vector3(-2.5f, 4.4f, 6.8f), new Vector3(-8, -0.6f, 6.8f), 50);
        (v.skinColumns, v.skinSpacing, v.skinBallScale) = (0, new Vector2(0.75f, 0.75f), 1);
    }

    const string RoomAssets = "Assets/Resources/Menu/RoomAssets.asset";

    // v8: the room LevelBuilder.Room builds around the menu table, copied into the prefab as objects to place by hand
    // (RoomPart keeps each piece's color role: the game repaints it per world). Meshes and materials made in code are
    // saved in RoomAssets.asset, or the prefab would lose them
    static void BakeRoom(MenuView v)
    {
        if (v.room) Object.DestroyImmediate(v.room.gameObject);
        LevelBuilder.SetTheme(Worlds.ThemeOf(0));
        var lv = LevelBuilder.Build(Resources.Load<TextAsset>("PoolTable").text.Split("---")[0], "RoomBake");
        var room = new GameObject("Room").transform;
        room.SetParent(v.transform, false);
        var table = lv.bounds;
        LevelBuilder.RoomFurniture(table, table.center, v.roomSize, room);
        Lounge(v, room, table.center);
        RoomExtras(v, room);
        GachaCorner(v, room);
        LevelBuilder.PaintRoom(room);
        Object.DestroyImmediate(lv.root.gameObject);
        v.room = room;
        SaveRoomAssets(room, true);
    }

    // meshes and materials made in code become sub-assets of RoomAssets.asset (fresh = the old ones go first)
    static void SaveRoomAssets(Transform room, bool fresh)
    {
        var made = new List<Object>();
        foreach (var f in room.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh && !AssetDatabase.Contains(f.sharedMesh) && !made.Contains(f.sharedMesh)) made.Add(f.sharedMesh);
        foreach (var r in room.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
                if (m && !AssetDatabase.Contains(m) && !made.Contains(m)) made.Add(m);
        var main = AssetDatabase.LoadMainAssetAtPath(RoomAssets);
        if (!main)
        {
            main = new Mesh { name = "RoomAssets" }; // just the container
            AssetDatabase.CreateAsset(main, RoomAssets);
        }
        if (fresh)
            foreach (var old in AssetDatabase.LoadAllAssetsAtPath(RoomAssets))
                if (old != main) { AssetDatabase.RemoveObjectFromAsset(old); Object.DestroyImmediate(old, true); }
        foreach (var o in made) AssetDatabase.AddObjectToAsset(o, RoomAssets);
        AssetDatabase.SaveAssets();
    }

    // the lounge corner on the cue rack's wall (+x), right of the rack seen from the room: the skin tray's low table
    // (MenuView.skinSpot, rows toward the wall) between two armchairs against the wall facing it; the skin camera looks
    // at the tray from the room, the tray left of the texts
    static void Lounge(MenuView v, Transform room, Vector3 center)
    {
        const float tableH = 3.2f, half = 3.5f, chair = 6.3f; // 45 cm table, 1 m top (7 units = 1 m), 90 cm armchairs
        float wallX = center.x + v.roomSize.x / 2;
        var spot = new Vector3(wallX - half - 2.5f, -LevelBuilder.TableHeight + tableH, (center.z - LevelBuilder.RackHalf + center.z - v.roomSize.z / 2) / 2); // halfway between the rack and the corner
        if (!v.skinSpot)
        {
            v.skinSpot = new GameObject("SkinSpot").transform;
            v.skinSpot.SetParent(v.transform);
        }
        v.skinSpot.SetPositionAndRotation(spot, Quaternion.Euler(0, 90, 0));
        foreach (int side in new[] { 1, -1 })
        {
            var at = new Vector3(spot.x + 0.5f, -LevelBuilder.TableHeight + 3, spot.z + side * (half + 0.5f + chair / 2));
            LevelBuilder.Visual("Armchair", PrimitiveType.Cube, at, new Vector3(chair, 6, chair), Quaternion.LookRotation(Vector3.back * side), new Color(0.35f, 0.1f, 0.08f), room);
        }
        var look = spot + Vector3.back * 1.8f;
        v.skinView = Cam(v, v.skinView, "SkinCamera", look + new Vector3(-6, 6, 0), look, 50);
    }

    const float M = 7; // units per meter

    // v11: the champion poster on the far wall (+z), the PC desk against the -x wall, the door of "Crea livelli" in the far
    // corner (+z, -x). Each a room object to move by hand; the poster and the monitor carry a world-space canvas (the pages
    // are drawn in its "Screen"), the door its hinge
    static void RoomExtras(MenuView v, Transform room)
    {
        var c = new Vector3(9, 0, 5); // the menu table's center (PoolTable)
        float floor = -LevelBuilder.TableHeight, x0 = c.x - v.roomSize.x / 2, z1 = c.z + v.roomSize.z / 2;
        Transform Obj(string name, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(room, false);
            t.SetPositionAndRotation(pos, rot);
            return t;
        }
        GameObject Part(Transform parent, string model, Vector3 local, Vector3 size, Color color, Quaternion? rot = null) =>
            LevelBuilder.Visual(model, PrimitiveType.Cube, parent.TransformPoint(local), size, parent.rotation * (rot ?? Quaternion.identity), color, parent);

        // poster: frame (inner 2:3 = 0.769 x 0.833 of the model), the canvas in it facing the room
        var toRoom = Quaternion.LookRotation(Vector3.back); // on the +z wall, its front toward the room
        var poster = Obj("Poster", new Vector3(c.x, floor + 12.5f, z1), toRoom);
        float pw = 6, ph = 9;
        Part(poster, "PosterFrame", new Vector3(0, 0, 0.3f), new Vector3(pw / 0.7692f, ph / 0.8333f, 0.6f), new Color(0.85f, 0.65f, 0.25f));
        v.posterScreen = RoomCanvas(poster, "PosterCanvas", new Vector3(0, 0, 0.12f), new Vector2(1080, 1620), pw, new Color(0.16f, 0.05f, 0.06f), false);

        // PC corner: desk against the -x wall (its sitting side toward the room), the computer on it, the chair in front
        var toRoomX = Quaternion.LookRotation(Vector3.right);
        var desk = Obj("PcDesk", new Vector3(x0 + 0.35f + 0.71f * M / 2, floor, c.z), toRoomX);
        Part(desk, "Desk", new Vector3(0, 0.762f * M / 2, 0), new Vector3(1.4f, 0.762f, 0.71f) * M, new Color(0.22f, 0.12f, 0.06f));
        var pc = new GameObject("Computer").transform;
        pc.SetParent(desk, false);
        pc.localPosition = new Vector3(0, 0.762f * M, -0.6f);
        var pcSize = new Vector3(0.64f, 0.5497f, 0.495f) * M; // bounds of Computer.fbx; screen at 0.5, 0.6367 (up), 0.4081 (toward the room) of them
        Part(pc, "Computer", new Vector3(0, pcSize.y / 2, 0), pcSize, new Color(0.85f, 0.82f, 0.72f));
        var screenAt = new Vector3(0, 0.6367f * pcSize.y, (0.4081f - 0.5f) * pcSize.z + 0.03f);
        v.pcScreen = RoomCanvas(pc, "PcCanvas", screenAt, new Vector2(1920, 1080), 0.8594f * pcSize.x, new Color(0.08f, 0.12f, 0.2f), true);
        v.pcTabs = PcBar((RectTransform)v.pcScreen.parent);
        Part(desk, "DeskChair", new Vector3(0, 0.78f * M / 2, 4.2f), new Vector3(0.58f, 0.78f, 0.56f) * M, new Color(0.45f, 0.16f, 0.08f), Quaternion.Euler(0, 180, 0));

        // door in the far corner: frame (opening 0.95 x 2.15 m), a black opening, the leaf on its hinge
        var door = Obj("Door", new Vector3(x0 + 4.5f + 0.65f * M, floor, z1), toRoom);
        Part(door, "DoorFrame", new Vector3(0, 2.37f * M / 2, 0.19f * M / 2), new Vector3(1.3f, 2.37f, 0.19f) * M, new Color(0.22f, 0.12f, 0.06f));
        Part(door, "DoorDark", new Vector3(0, 2.15f * M / 2, 0.16f), new Vector3(0.95f * M, 2.15f * M, 0.28f), new Color(0.01f, 0.01f, 0.01f)); // over the chair rail
        var hinge = new GameObject("DoorHinge").transform;
        hinge.SetParent(door, false);
        hinge.localPosition = new Vector3(-0.475f * M, 0, 0.07f * M);
        Part(hinge, "DoorLeaf", new Vector3(0.95f * M / 2, 2.15f * M / 2, 0), new Vector3(0.95f, 2.15f, 0.22f) * M, new Color(0.22f, 0.12f, 0.06f));
        v.doorHinge = hinge;
        ClearDoorway(room);
    }

    // the opening of the door is dark: its box comes out past the chair rail, and paintings in front of the door go
    static void ClearDoorway(Transform room)
    {
        var door = room.Find("Door");
        if (!door) return;
        if (door.Find("DoorDark") is { } dark)
        {
            dark.localPosition = new Vector3(0, 2.15f * M / 2, 0.16f);
            dark.localScale = new Vector3(dark.localScale.x, dark.localScale.y, 0.28f);
        }
        ClearPaintings(room, door);
    }

    // paintings in front of a room object go
    static void ClearPaintings(Transform room, Transform obj)
    {
        var b = Bounds(obj);
        b.Expand(0.6f);
        for (int i = room.childCount - 1; i >= 0; i--)
            if (room.GetChild(i).name.StartsWith("Painting") && Bounds(room.GetChild(i)).Intersects(b)) Object.DestroyImmediate(room.GetChild(i).gameObject);
    }

    // v14: the gacha machine (GameUI.Slot) where the old slot machine stood (it goes), else in the corner left of the cue rack
    // seen facing it, its back to the rack's wall. Named children the code looks for (numbers from gacha_machine in
    // make_models.py, meters x M; Blender -Y = front = +z here, Blender +x = -x here: x1 on the viewer's left = +x); its camera
    // sees it from the room, the machine left of the page's texts
    static void GachaCorner(MenuView v, Transform room)
    {
        Vector3 pos;
        Quaternion rot;
        var old = v.slotMachine ? v.slotMachine : room.Find("SlotMachine");
        if (old)
        {
            (pos, rot) = (old.position, old.rotation);
            Object.DestroyImmediate(old.gameObject);
        }
        else
        {
            var rack = LevelBuilder.FindDeep(room, "CueRack");
            if (!rack) return;
            var c = new Vector3(9, 0, 5); // the menu table's center (PoolTable)
            var fwd = Vector3.ProjectOnPlane(rack.forward, Vector3.up).normalized; // into the room
            var left = Vector3.ProjectOnPlane(rack.right, Vector3.up).normalized; // left of the rack seen from the room
            float edge = Vector3.Dot(c - rack.position, left) + Mathf.Abs(left.x) * v.roomSize.x / 2 + Mathf.Abs(left.z) * v.roomSize.z / 2; // to the side wall
            pos = rack.position + left * Mathf.Max(LevelBuilder.RackHalf + 4, edge - 5) + fwd * (0.36f * M + 0.15f);
            pos.y = -LevelBuilder.TableHeight;
            rot = Quaternion.LookRotation(fwd);
        }
        var machine = new GameObject("GachaMachine").transform;
        machine.SetParent(room, false);
        machine.SetPositionAndRotation(pos, rot);
        Transform Empty(string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(machine, false);
            t.localPosition = local * M;
            return t;
        }
        GameObject Part(Transform parent, string name, PrimitiveType fallback, Vector3 local, Vector3 size, Color color) =>
            LevelBuilder.Visual(name, fallback, parent.TransformPoint(local * M), size * M, parent.rotation, color, parent);
        Part(machine, "GachaMachine", PrimitiveType.Cube, new Vector3(0, 0.93f, 0.025f), new Vector3(0.72f, 1.86f, 0.67f), new Color(0.85f, 0.12f, 0.14f));
        var dome = Part(machine, "GachaDome", PrimitiveType.Sphere, new Vector3(0, 1.37f, 0), Vector3.one * 0.8f, new Color(0.75f, 0.9f, 1f)).transform;
        GameUI.GlassDome(dome, GameUI.GachaGlass()); // saved in RoomAssets with the room
        Empty("GachaBalls", new Vector3(0, 1.37f, 0)); // the dome's center: the code fills it
        var light = Empty("GachaLight", new Vector3(0, 1.37f, 0)).gameObject.AddComponent<Light>();
        (light.type, light.range, light.intensity, light.shadows, light.enabled) = (LightType.Point, 0.42f * M, 0, LightShadows.None, false); // only the dome
        foreach (var (name, x) in new[] { ("GachaButton1", 0.15f), ("GachaButton10", -0.15f) })
        {
            var push = Empty(name + "Push", new Vector3(x, 0.66f, 0.33f)); // the cap's center at rest; the code pushes it along -forward
            Part(push, name, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.12f, 0.12f, 0.05f), new Color(1f, 0.8f, 0.15f));
        }
        Empty("GachaHole", new Vector3(0, 0.23f, 0.12f)); // a ball (7 cm) at the back of the exit tunnel
        var hl = Empty("GachaHoleLight", new Vector3(0, 0.27f, 0.15f)).gameObject.AddComponent<Light>();
        (hl.type, hl.range, hl.intensity, hl.shadows, hl.enabled) = (LightType.Point, 0.25f * M, 0, LightShadows.None, false);
        Empty("GachaTray", new Vector3(0, 0.23f, 0.27f)); // the won ball's center on the tray (GameUI.SlotBallScale 2: radius 0.5 = 7 cm)
        v.slotMachine = machine;
        v.slotView = Cam(v, v.slotView, "SlotCamera", machine.TransformPoint(new Vector3(-3.2f, 7, 18)), machine.TransformPoint(new Vector3(-3.2f, 5.6f, 0)), 50);
        ClearPaintings(room, machine);
    }

    // v13: "SLOT MACHINE" in the home after "SKIN": a copy of the Skin item one step down, the items after it one step down too
    static void SlotItem(MenuView v)
    {
        var items = v.homeItems;
        if (items == null || items.Length != 6 || !items[3] || !items[4]) return;
        var skin = (RectTransform)items[3].transform;
        var copy = Object.Instantiate(items[3], skin.parent);
        copy.name = "SLOT MACHINE";
        copy.transform.SetSiblingIndex(skin.GetSiblingIndex() + 1);
        var step = ((RectTransform)items[4].transform).anchoredPosition - skin.anchoredPosition;
        ((RectTransform)copy.transform).anchoredPosition = skin.anchoredPosition + step;
        for (int i = 4; i < 6; i++) if (items[i]) ((RectTransform)items[i].transform).anchoredPosition += step;
        var t = copy.GetComponentInChildren<Text>();
        t.text = "SLOT MACHINE";
        t.color = Cream;
        v.homeItems = new[] { items[0], items[1], items[2], items[3], copy, items[4], items[5] };
    }

    static Bounds Bounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // a world-space canvas `width` units wide on `parent` at `local`, facing the room (the parent's +z); returns its "Screen":
    // where the pages go (on the PC: under the tab bar, scaled so the 1920 x 1080 pages fit)
    static RectTransform RoomCanvas(Transform parent, string name, Vector3 local, Vector2 size, float width, Color back, bool bar)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        rt.sizeDelta = size;
        rt.localPosition = local;
        rt.localRotation = Quaternion.Euler(0, 180, 0); // its forward into the wall: seen from the room
        rt.localScale = Vector3.one * width / size.x;
        var bg = new GameObject("Back", typeof(RectTransform), typeof(Image));
        Stretch((RectTransform)bg.transform, rt);
        bg.GetComponent<Image>().color = back;
        var screen = new GameObject("Screen", typeof(RectTransform)).GetComponent<RectTransform>();
        screen.SetParent(rt, false);
        if (!bar) { Stretch(screen, rt); return screen; }
        const float barH = 100, k = 0.9f; // pages are made for 1080 high: scaled to the room under the bar
        screen.anchorMin = screen.anchorMax = new Vector2(0.5f, 0.5f);
        screen.sizeDelta = new Vector2(size.x / k, (size.y - barH) / k);
        screen.localScale = Vector3.one * k;
        screen.anchoredPosition = new Vector2(0, -barH / 2);
        return screen;
    }

    static void Stretch(RectTransform t, RectTransform parent)
    {
        t.SetParent(parent, false);
        t.anchorMin = Vector2.zero;
        t.anchorMax = Vector2.one;
        t.offsetMin = t.offsetMax = Vector2.zero;
    }

    // the PC's tab bar at the top of its canvas: MiniPool Social + Gioca, Amici, Online, Community, Esci
    static Button[] PcBar(RectTransform canvas)
    {
        var bar = new GameObject("TabBar", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        bar.SetParent(canvas, false);
        bar.anchorMin = new Vector2(0, 1);
        bar.anchorMax = Vector2.one;
        bar.pivot = new Vector2(0.5f, 1);
        bar.sizeDelta = new Vector2(0, 100);
        bar.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.1f);
        var logo = BarText(bar, "MiniPool Social", 46, Color.white, title);
        logo.alignment = TextAnchor.MiddleLeft;
        Place((RectTransform)logo.transform, new Vector2(40, 0), new Vector2(500, 100), new Vector2(0, 0.5f));
        string[] tabs = { "Gioca", "Amici", "Online", "Community", "Esci" };
        var buttons = new Button[tabs.Length];
        for (int i = 0; i < tabs.Length; i++)
        {
            var b = new GameObject(tabs[i], typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)b.transform;
            rt.SetParent(bar, false);
            Place(rt, new Vector2(-40 - (tabs.Length - 1 - i) * 250, 0), new Vector2(230, 70), new Vector2(1, 0.5f));
            b.GetComponent<Image>().color = new Color(1, 1, 1, 0.12f);
            var t = BarText(rt, tabs[i], 32, Color.white, body);
            Place((RectTransform)t.transform, Vector2.zero, new Vector2(230, 70), new Vector2(0.5f, 0.5f));
            buttons[i] = b.GetComponent<Button>();
        }
        return buttons;
    }

    // anchored at `anchor` of the parent, pivot on the same point
    static void Place(RectTransform t, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        t.anchorMin = t.anchorMax = t.pivot = anchor;
        t.anchoredPosition = pos;
        t.sizeDelta = size;
    }

    static Text BarText(Transform parent, string s, int size, Color c, Font font)
    {
        var t = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        t.transform.SetParent(parent, false);
        t.text = s;
        t.fontSize = size;
        t.color = c;
        t.font = font;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        return t;
    }

    // a pose for the menu camera (made if missing): off, MenuView turns it on while its panel is being edited
    static Camera Cam(MenuView v, Camera c, string name, Vector3 pos, Vector3 lookAt, float fov)
    {
        if (!c) c = new GameObject(name).AddComponent<Camera>();
        c.transform.SetParent(v.transform);
        c.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
        c.fieldOfView = fov;
        c.nearClipPlane = 0.05f;
        c.depth = 10;
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = Worlds.ThemeOf(0).sky;
        c.enabled = false;
        return c;
    }

    // the level preview fills the card (10 units of border), at full brightness
    static void FillPopup(RawImage img)
    {
        img.color = Color.white;
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(10, 10);
        rt.offsetMax = new Vector2(-10, -10);
    }

    // world select: title, then one card per world (the template, cloned at runtime) in a centered row
    static void BuildWorlds(MenuView v, RectTransform canvas)
    {
        const float x = 212;
        v.worlds = Panel(canvas, "Worlds");
        v.worlds.SetSiblingIndex(v.levels ? v.levels.GetSiblingIndex() : 0);
        Txt(v.worlds, "Caption", "GIOCA", body, 22, Gold, new Vector2(x, -172), new Vector2(800, 30));
        Txt(v.worlds, "Title", "SCEGLI IL MONDO", title, 96, Cream, new Vector2(x - 4, -255), new Vector2(1600, 120));
        var row = Rect(v.worlds, "Cards", new Vector2(0, -90), new Vector2(1600, 460), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var g = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        g.spacing = 48;
        g.childAlignment = TextAnchor.MiddleCenter;
        g.childControlWidth = g.childControlHeight = g.childForceExpandWidth = g.childForceExpandHeight = false;

        var c = Img(row, "Card", new Color(0.36f, 0.22f, 0.13f), rounded, Vector2.zero, new Vector2(360, 440), new Vector2(0.5f, 0.5f));
        c.pivot = new Vector2(0.5f, 0.5f);
        var card = c.gameObject.AddComponent<MenuWorldCard>();
        card.frame = c.GetComponent<Image>();
        card.frame.raycastTarget = true;
        card.button = c.gameObject.AddComponent<Button>();
        var felt = Img(c, "Felt", new Color(0.18f, 0.5f, 0.35f), rounded, Vector2.zero, Vector2.zero, Vector2.zero);
        felt.anchorMin = Vector2.zero;
        felt.anchorMax = Vector2.one;
        felt.offsetMin = new Vector2(20, 150);
        felt.offsetMax = new Vector2(-20, -20);
        card.felt = felt.GetComponent<Image>();
        card.number = Txt(felt, "Number", "1", title, 150, Cream, Vector2.zero, new Vector2(300, 200), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f));
        card.title = Txt(c, "Title", "CLASSICO", title, 40, Cream, new Vector2(0, 100), new Vector2(340, 50), TextAnchor.MiddleCenter, new Vector2(0.5f, 0));
        card.progress = Txt(c, "Progress", "0 / 15", body, 28, Gold, new Vector2(0, 50), new Vector2(340, 36), TextAnchor.MiddleCenter, new Vector2(0.5f, 0));
        v.worldCard = card;
        CardDetails(card);
        v.worlds.gameObject.SetActive(false);
    }

    [MenuItem("MiniPool/Crea prefab menu")]
    static void Create()
    {
        if (File.Exists(Path)) { Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(Path); return; }
        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        LoadAssets();

        var root = new GameObject("Menu");
        var v = root.AddComponent<MenuView>();

        // camera fitted to the regulation table (PoolTable.txt, 19 x 11 tiles centered on (9, 5)) on a 16:9 screen, from straight above
        v.view = new GameObject("MenuCamera").AddComponent<Camera>();
        v.view.transform.SetParent(root.transform);
        v.view.fieldOfView = 60;
        v.view.nearClipPlane = 0.05f;
        v.view.depth = 10; // over the scene's main camera in the Game view while editing
        v.view.clearFlags = CameraClearFlags.SolidColor;
        v.view.backgroundColor = Worlds.ThemeOf(0).sky;
        float h = 5.5f * 1.03f / Mathf.Tan(30 * Mathf.Deg2Rad);
        v.view.transform.SetPositionAndRotation(new Vector3(9, h, 5), Quaternion.Euler(90, 0, 0));

        // level balls in an S: 1-5 left to right, 6-10 back, 11-15 left to right
        var slots = new GameObject("LevelSlots").transform;
        slots.SetParent(root.transform);
        for (int b = 1; b <= 15; b++)
        {
            int row = (b - 1) / 5, col = (b - 1) % 5;
            if (row % 2 == 1) col = 4 - col;
            var s = new GameObject(b.ToString()).transform;
            s.SetParent(slots);
            s.position = new Vector3(9 + (col - 2) * 2.8f, 0, 5 + (1 - row) * 2 - 0.6f);
            v.levelSlots[b - 1] = s;
        }

        var cgo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.transform.SetParent(root.transform);
        v.canvas = cgo.GetComponent<Canvas>();
        v.canvas.renderMode = RenderMode.ScreenSpaceCamera;
        v.canvas.worldCamera = v.view;
        v.canvas.planeDistance = 1;
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        var canvas = (RectTransform)cgo.transform;

        // ---- home: positions from the top left corner, like the reference picture ----
        const float x = 212;
        v.home = Panel(canvas, "Home");
        Txt(v.home, "Caption", "BILIARDO  ·  MINIGOLF", body, 22, Gold, new Vector2(x, -172), new Vector2(800, 30));
        Txt(v.home, "Title", "MINIPOOL", title, 150, Cream, new Vector2(x - 6, -265), new Vector2(1200, 180));
        Txt(v.home, "Subtitle", "Biliardo, minigolf e niente falli.", body, 26, new Color(Cream.r, Cream.g, Cream.b, 0.8f), new Vector2(x, -360), new Vector2(900, 34)).fontStyle = FontStyle.Italic;
        var names = new[] { "GIOCA", "MULTIPLAYER", "CREA LIVELLI", "SKIN", "GACHA", "IMPOSTAZIONI", "ESCI" };
        for (int i = 0; i < names.Length; i++)
        {
            var b = Btn(v.home, names[i], Color.clear, null, new Vector2(x + 40, -472 - i * 68), new Vector2(520, 62), 40, i == 0 ? Gold : Cream, TextAnchor.MiddleLeft);
            b.transition = Selectable.Transition.None;
            var t = (RectTransform)b.GetComponentInChildren<Text>().transform;
            t.offsetMin = new Vector2(38, 0); // text starts a bit right of the hit area: the cue ball sits there
            v.homeItems[i] = b;
        }
        Txt(v.home, "Help", "↑ ↓  SCEGLI   ·   INVIO  CONFERMA   ·   ESC  INDIETRO", body, 20, new Color(Cream.r, Cream.g, Cream.b, 0.75f), new Vector2(x, -925), new Vector2(900, 30));

        // ---- level select ----
        v.levels = Panel(canvas, "Levels");
        v.worldCaption = Txt(v.levels, "Caption", "MONDO 1", body, 22, Gold, new Vector2(x, -172), new Vector2(800, 30));
        v.worldTitle = Txt(v.levels, "Title", Worlds.ThemeOf(0).name.ToUpperInvariant(), title, 110, Cream, new Vector2(x - 4, -250), new Vector2(1200, 130));
        Txt(v.levels, "Help", "PASSA SU UNA PALLA   ·   CLIC GIOCA   ·   ← →  SCEGLI   ·   INVIO  GIOCA   ·   ESC  MENU", body, 20,
            new Color(Cream.r, Cream.g, Cream.b, 0.75f), new Vector2(x, -925), new Vector2(1400, 30));
        v.menuButton = Btn(v.levels, "Menu", Glass, rounded, new Vector2(-430, -200), new Vector2(200, 70), 30, Color.white, TextAnchor.MiddleCenter, new Vector2(1, 1));
        v.hardButton = Btn(v.levels, "Hard mode: no", Glass, rounded, new Vector2(-760, -200), new Vector2(300, 70), 30, Color.white, TextAnchor.MiddleCenter, new Vector2(1, 1));
        v.prevWorld = Btn(v.levels, "‹", Glass, knob, new Vector2(70, -60), new Vector2(80, 80), 56, Color.white, TextAnchor.MiddleCenter, new Vector2(0, 0.5f));
        v.nextWorld = Btn(v.levels, "›", Glass, knob, new Vector2(-150, -60), new Vector2(80, 80), 56, Color.white, TextAnchor.MiddleCenter, new Vector2(1, 0.5f));

        const float W = 460, H = 320;
        v.popup = Img(v.levels, "Popup", Ink, rounded, Vector2.zero, new Vector2(W, H), new Vector2(0.5f, 0.5f));
        v.popup.pivot = new Vector2(0.5f, 0.5f);
        var ptr = Img(v.popup, "Pointer", Ink, null, Vector2.zero, new Vector2(30, 30), new Vector2(0.5f, 0)); // diamond under the card, toward the ball
        ptr.pivot = new Vector2(0.5f, 0.5f);
        ptr.anchoredPosition = Vector2.zero;
        ptr.localRotation = Quaternion.Euler(0, 0, 45);
        var prev = new GameObject("Preview", typeof(RectTransform), typeof(RawImage));
        prev.transform.SetParent(v.popup, false);
        var pr = (RectTransform)prev.transform;
        pr.anchoredPosition = new Vector2(0, 40);
        pr.sizeDelta = new Vector2(W - 20, H - 100);
        v.popupPreview = prev.GetComponent<RawImage>();
        v.popupPreview.raycastTarget = false;
        FillPopup(v.popupPreview);
        v.levels.gameObject.SetActive(false); // turn it on to edit it: the table preview puts the balls on the slots

        BuildWorlds(v, canvas);
        GlueToTable(v);
        BuildSkins(v, canvas);
        RoomViews(v);
        BakeRoom(v);
        v.layoutVersion = Version;
        PrefabUtility.SaveAsPrefabAsset(root, Path);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"MiniPool: creato {Path} (trascinalo nella scena per modificarlo vedendo il Game view)");
    }

    static RectTransform Panel(Transform parent, string name)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    // anchor = point of the parent the position counts from (default top left); MiddleLeft text has its pivot on the left edge
    static RectTransform Rect(Transform parent, string name, Vector2 pos, Vector2 size, Vector2 anchor, Vector2 pivot)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        return rt;
    }

    static Text Txt(Transform parent, string name, string s, Font f, int size, Color c, Vector2 pos, Vector2 box,
        TextAnchor align = TextAnchor.MiddleLeft, Vector2? anchor = null)
    {
        var rt = Rect(parent, name, pos, box, anchor ?? new Vector2(0, 1), align == TextAnchor.MiddleLeft ? new Vector2(0, 0.5f) : new Vector2(0.5f, 0.5f));
        var t = rt.gameObject.AddComponent<Text>();
        t.font = f;
        t.text = s;
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static RectTransform Img(Transform parent, string name, Color c, Sprite sprite, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        var rt = Rect(parent, name, pos, size, anchor, new Vector2(0, 0.5f));
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.sprite = sprite;
        if (sprite == rounded && sprite) img.type = Image.Type.Sliced;
        img.raycastTarget = false;
        return rt;
    }

    static Button Btn(Transform parent, string label, Color bg, Sprite sprite, Vector2 pos, Vector2 size, int fontSize, Color fg, TextAnchor align, Vector2? anchor = null)
    {
        var rt = Img(parent, label, bg, sprite, pos, size, anchor ?? new Vector2(0, 1));
        rt.GetComponent<Image>().raycastTarget = true;
        var b = rt.gameObject.AddComponent<Button>();
        var t = Txt(rt, "Text", label, body, fontSize, fg, Vector2.zero, Vector2.zero, align, Vector2.zero);
        var tr = (RectTransform)t.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.pivot = new Vector2(0.5f, 0.5f);
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        return b;
    }
}
