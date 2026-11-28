using System.IO;
using NUnit.Framework;
using UnityEngine;

// Run-and-observe for the sand worm: only with Temp/wormshot, shots of it coming up, flying and diving in
// production/qa/evidence/worm-N-<view>.png. Delete Temp/wormshot afterwards.
public class WormShotTests
{
    [Test] public void Shots()
    {
        if (!File.Exists("Temp/wormshot")) Assert.Ignore("solo con Temp/wormshot");
        LevelBuilder.SetTheme(Worlds.ThemeOf(1));
        var lv = LevelBuilder.Build("###########\n#.........#\n#0.|...|..#\n#.........#\n###########\n---\n> 3 2 0 0\n> 7 2 0 0\n", "shot");
        lv.root.position = Vector3.zero;
        var cam = new GameObject("ShotCam").AddComponent<Camera>();
        var light = new GameObject("L").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50, -30, 0);
        var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
        try
        {
            cam.targetTexture = rt;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.3f, 0.35f, 0.4f);
            var b = lv.balls.Find(x => x.number == 0);
            PoolPhysics.Shoot(b, Vector3.right, 3, 0, 0);
            var wm = lv.modules[new Vector2Int(3, 2)].GetComponent<WormModule>();
            var update = typeof(WormModule).GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            int n = 0;
            float total = -1;
            for (int i = 0; i < 400 && n < 4; i++)
            {
                PoolPhysics.Simulate(lv, 0.01f);
                if (!b.worm) continue;
                if (total < 0) total = PoolPhysics.WormTime(b.launch, b.muzzle);
                float t = total - b.loaded;
                if (t < new[] { 0.12f, 0.3f, total * 0.55f, total - 0.15f }[n]) continue;
                update.Invoke(wm, null);
                foreach (var (name, pos) in new[] { ("side", new Vector3(5, 2.2f, -4.5f)), ("high", new Vector3(1.5f, 4, -3)) })
                {
                    cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(5, 0.8f, 2) - pos));
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    RenderTexture.active = null;
                    File.WriteAllBytes($"production/qa/evidence/worm-{n}-{name}.png", tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                }
                n++;
            }
            Assert.AreEqual(4, n);
        }
        finally
        {
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cam.gameObject);
            Object.DestroyImmediate(light.gameObject);
            Object.DestroyImmediate(lv.root.gameObject);
        }
    }
}
