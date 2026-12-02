using System.IO;
using NUnit.Framework;
using UnityEngine;

// Run-and-observe for the world select map (WorldMap.Build): only with Temp/shot. Builds the menu table, its room and the
// map with one ball per tournament, renders from the menu prefab's camera and saves production/qa/evidence/world-map.png
// (and world-map-close.png, the camera pulled toward the chosen world as GameUI does). Delete Temp/shot afterwards.
public class WorldMapShotTests
{
    [Test]
    public void Shot_SavesWorldMapPng()
    {
        if (!File.Exists("Temp/shot")) Assert.Ignore("solo con Temp/shot");
        Directory.CreateDirectory("production/qa/evidence");
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
        var theme = Worlds.Themes[0];
        LevelBuilder.SetTheme(theme);
        var lv = LevelBuilder.Build(Resources.Load<TextAsset>("PoolTable").text.Split("---")[0], "shot");
        LevelBuilder.Room(lv);
        foreach (var lamp in lv.root.GetComponentsInChildren<LampHider>()) Object.DestroyImmediate(lamp.gameObject);
        WorldMap.Build(lv.root, theme.felt, 2);
        var away = new Vector3(5000, 0, 5000); // away from the Level Editor's preview, which lives at the origin
        for (int w = 0; w < Worlds.Themes.Length; w++)
            LevelBuilder.SpawnBall(w + 1, WorldMap.Pin(w) + Vector3.up * Ball.Radius, lv.root);
        lv.root.position = away;
        var menu = Resources.Load<MenuView>("Menu/Menu");
        var cam = new GameObject("ShotCam").AddComponent<Camera>();
        var rt = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 };
        try
        {
            cam.targetTexture = rt;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = theme.sky;
            cam.fieldOfView = menu.view.fieldOfView;
            cam.nearClipPlane = 0.05f;
            var from = menu.view.transform;
            Save(cam, rt, from.position + away, from.rotation, "world-map");
            var (pos, rot) = WorldMap.CameraOn(1, from.position, from.rotation);
            Save(cam, rt, pos + away, rot, "world-map-close");
        }
        finally
        {
            Object.DestroyImmediate(cam.gameObject);
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(lv.root.gameObject);
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
        }
    }

    static void Save(Camera cam, RenderTexture rt, Vector3 pos, Quaternion rot, string name)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        RenderTexture.active = null;
        File.WriteAllBytes($"production/qa/evidence/{name}.png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }
}
