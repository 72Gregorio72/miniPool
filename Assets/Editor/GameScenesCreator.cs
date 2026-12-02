using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Creates the game's scenes through the Unity API (never hand-edited YAML): Menu (the menu prefab + the panels the menus use),
// Level (the game's levels: pause, results...), Editor ("Crea livelli"). Each has a camera, a light and a "UI" canvas
// (UiTemplates) with the hand-made panels as prefab instances, turned off: turn one on to edit it. Made once each (on load
// if missing, or from the menu); then the scene is the source. They go first in the build list, Menu first (GameManager.Away).
[InitializeOnLoad]
static class GameScenesCreator
{
    const string Folder = "Assets/Scenes";

    static readonly (string scene, string[] panels)[] Scenes =
    {
        (GameManager.MenuScene, new[] { "Settings", "Controls" }),
        (GameManager.LevelScene, new[] { "Pause", "Results", "Settings", "Controls" }),
        (GameManager.EditorScene, new[] { "Pause", "Settings", "Controls" }),
    };

    static GameScenesCreator()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) CreateMissing();
        };
    }

    [MenuItem("MiniPool/Crea scene mancanti (Menu, Level, Editor)")]
    static void CreateMissing()
    {
        // an untitled scene can't stay open beside a new one: an empty one is replaced (then Menu opens), one with changes waits
        bool untitled = false;
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            if (EditorSceneManager.GetSceneAt(i) is var open && string.IsNullOrEmpty(open.path))
            {
                if (open.isDirty) return; // try again from the menu once it's saved
                untitled = true;
            }
        bool made = false;
        foreach (var (name, panels) in Scenes)
        {
            var path = $"{Folder}/{name}.unity";
            if (File.Exists(path)) continue;
            Create(path, name, panels, untitled);
            untitled = false;
            made = true;
        }
        if (made) BuildList();
    }

    static void Create(string path, string name, string[] panels, bool replace)
    {
        // additive + close: the scene the user has open is not touched (replace: the empty untitled one gives its place)
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, replace ? NewSceneMode.Single : NewSceneMode.Additive);
        if (name == GameManager.MenuScene && Resources.Load<MenuView>("Menu/Menu") is { } menu)
            PrefabUtility.InstantiatePrefab(menu.gameObject, scene);

        var ui = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(UiTemplates));
        SceneManager.MoveGameObjectToScene(ui, scene);
        ui.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        ui.GetComponent<Canvas>().sortingOrder = 10; // over the menu prefab's canvas in the Game view
        var scaler = ui.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); // as GameUI's canvas, where the copies go
        scaler.matchWidthOrHeight = 0.5f;
        foreach (var p in panels)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/UI/{p}.prefab");
            if (!prefab) { Debug.LogWarning($"MiniPool: manca Resources/UI/{p}.prefab (MiniPool > Rigenera prefab UI)"); continue; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ui.transform);
            go.SetActive(false);
        }
        EditorSceneManager.SaveScene(scene, path);
        if (!replace) EditorSceneManager.CloseScene(scene, true);
        Debug.Log($"MiniPool: creata {path}");
    }

    // Menu, Level, Editor first (Menu = the scene a build starts in), the others after as they were
    static void BuildList()
    {
        var ours = Scenes.Select(s => $"{Folder}/{s.scene}.unity").ToList();
        EditorBuildSettings.scenes = ours.Select(p => new EditorBuildSettingsScene(p, true))
            .Concat(EditorBuildSettings.scenes.Where(s => !ours.Contains(s.path))).ToArray();
    }
}
