using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Hand edits made in Play mode (inspector, Rect Tool, Move Tool: whatever goes through Undo) are not lost: leaving
/// Play a dialog lists the objects and "Tieni" writes the same values on the same objects of the scene. A copy made by
/// GameUI.Panel ("PausePanel(Clone)") writes on its template in the scene's UI canvas. Code-driven changes are ignored
/// (they don't go through Undo). Scenes already open are only marked dirty (Ctrl+S); scenes not open are opened, saved, closed.</summary>
[InitializeOnLoad]
static class PlayModeKeeper
{
    const string Key = "MiniPool.playEdits";
    const string Clone = "(Clone)";

    static PlayModeKeeper()
    {
        Undo.postprocessModifications += Record;
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.ExitingEditMode) SessionState.EraseString(Key);
            if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Apply;
        };
    }

    // one line per change: scene path \t object path \t component type ("" = the GameObject) \t index among same type \t property \t value
    static UndoPropertyModification[] Record(UndoPropertyModification[] mods)
    {
        if (!EditorApplication.isPlaying) return mods;
        var sb = new System.Text.StringBuilder(SessionState.GetString(Key, ""));
        foreach (var m in mods)
        {
            var p = m.currentValue;
            if (p == null || p.objectReference) continue; // references to Play objects mean nothing outside Play
            var t = p.target is Component c ? c.transform : p.target is GameObject g ? g.transform : null;
            if (!t || !Locate(t, out var scene, out var path)) continue;
            string type = "", idx = "0";
            if (p.target is Component comp)
            {
                type = comp.GetType().AssemblyQualifiedName;
                idx = System.Array.IndexOf(comp.GetComponents(comp.GetType()), comp).ToString();
            }
            sb.Append(string.Join("\t", scene, path, type, idx, p.propertyPath, p.value ?? "")).Append('\n');
        }
        SessionState.SetString(Key, sb.ToString());
        return mods;
    }

    // scene and hierarchy path of t; inside a "X(Clone)" the path of the scene's X (the template it was copied from)
    static bool Locate(Transform t, out string scene, out string path)
    {
        scene = path = null;
        var names = new List<string>();
        for (var x = t; x; x = x.parent)
        {
            if (x.name.EndsWith(Clone))
            {
                if (names.Any(n => n.EndsWith(Clone))) return false; // a copy inside a copy (rows of a list): no single template
                string name = x.name.Substring(0, x.name.Length - Clone.Length);
                var src = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                    .FirstOrDefault(o => o.name == name && !Path(o).Contains(Clone) && !string.IsNullOrEmpty(o.gameObject.scene.path));
                if (!src) return false;
                scene = src.gameObject.scene.path;
                names.Reverse();
                path = string.Join("/", new[] { Path(src) }.Concat(names));
                return true;
            }
            names.Add(x.name);
        }
        scene = t.gameObject.scene.path;
        path = Path(t);
        return !string.IsNullOrEmpty(scene); // DontDestroyOnLoad objects have no scene to write in
    }

    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;

    static void Apply()
    {
        var text = SessionState.GetString(Key, "");
        SessionState.EraseString(Key);
        var edits = text.Split('\n').Where(l => l != "").Select(l => l.Split('\t')).Where(f => f.Length == 6)
            .GroupBy(f => string.Join("\t", f.Take(5))).Select(g => g.Last()).ToList(); // last value of each property
        if (edits.Count == 0) return;
        var objects = edits.Select(f => f[1]).Distinct().ToList();
        if (!EditorUtility.DisplayDialog("Modifiche fatte in Play",
            $"Tenere le modifiche fatte a mano in Play su {objects.Count} oggetti?\n\n" + string.Join("\n", objects.Take(20)) + (objects.Count > 20 ? "\n..." : ""),
            "Tieni", "Butta")) return;
        var missed = new List<string>();
        foreach (var byScene in edits.GroupBy(f => f[0]))
        {
            var scene = SceneManager.GetSceneByPath(byScene.Key);
            bool opened = false;
            if (!scene.isLoaded)
            {
                if (!File.Exists(byScene.Key)) { missed.AddRange(byScene.Select(f => f[1])); continue; }
                scene = EditorSceneManager.OpenScene(byScene.Key, OpenSceneMode.Additive);
                opened = true;
            }
            foreach (var f in byScene)
                if (!Write(scene, f)) missed.Add($"{f[1]} {f[4]}");
            EditorSceneManager.MarkSceneDirty(scene);
            if (opened)
            {
                EditorSceneManager.SaveScene(scene);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
        Debug.Log($"PlayModeKeeper: tenute {edits.Count - missed.Count} modifiche" + (missed.Count > 0 ? ", non trovate: " + string.Join(", ", missed.Distinct()) : ""));
    }

    static bool Write(Scene scene, string[] f)
    {
        var parts = f[1].Split(new[] { '/' }, 2);
        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
        var t = !root ? null : parts.Length == 1 ? root.transform : root.transform.Find(parts[1]);
        if (!t) return false;
        Object target = t.gameObject;
        if (f[2] != "")
        {
            var type = System.Type.GetType(f[2]);
            var all = type == null ? null : t.GetComponents(type);
            if (all == null || !int.TryParse(f[3], out int i) || i < 0 || i >= all.Length) return false;
            target = all[i];
        }
        var so = new SerializedObject(target);
        var p = so.FindProperty(f[4]);
        if (p == null || !Set(p, f[5])) return false;
        so.ApplyModifiedProperties();
        return true;
    }

    /// <summary>Writes a PropertyModification value (invariant text) on a leaf property; false for kinds it can't hold.</summary>
    internal static bool Set(SerializedProperty p, string v)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (p.propertyType)
        {
            case SerializedPropertyType.Float:
                if (!double.TryParse(v, NumberStyles.Float, inv, out var d)) return false;
                p.doubleValue = d;
                return true;
            case SerializedPropertyType.Integer:
                if (!long.TryParse(v, NumberStyles.Integer, inv, out var n)) return false;
                p.longValue = n;
                return true;
            case SerializedPropertyType.Enum:
            case SerializedPropertyType.LayerMask:
            case SerializedPropertyType.Character:
                if (!int.TryParse(v, NumberStyles.Integer, inv, out var k)) return false;
                p.intValue = k;
                return true;
            case SerializedPropertyType.Boolean:
                p.boolValue = v == "1" || v.ToLowerInvariant() == "true";
                return true;
            case SerializedPropertyType.String:
                p.stringValue = v;
                return true;
            default:
                return false;
        }
    }
}
