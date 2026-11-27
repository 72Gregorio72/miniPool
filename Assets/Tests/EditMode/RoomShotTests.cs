using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

// Run-and-observe for the room (LevelBuilder.Room): only with Temp/shot holding level numbers ("1 16"). Builds each level
// with its room and saves a few views to production/qa/evidence/room-levelNN-<view>.png. Delete Temp/shot afterwards.
public class RoomShotTests
{
    [Test]
    public void Shots()
    {
        if (!File.Exists("Temp/shot")) Assert.Ignore("solo con Temp/shot");
        Directory.CreateDirectory("production/qa/evidence");
        UnityEditor.ShaderUtil.allowAsyncCompilation = false; // otherwise shaders still compiling render as placeholders
        // a token is a level number, or the path of a level .txt (shot as level 0)
        foreach (var tok in File.ReadAllText("Temp/shot").Split(' ', '\n', '\r').Where(s => s.Length > 0))
        {
            bool file = tok.EndsWith(".txt");
            int n = file ? 0 : int.Parse(tok);
            var theme = Worlds.ThemeOf(Worlds.WorldOf(file ? 1 : n));
            LevelBuilder.SetTheme(theme);
            var lv = LevelBuilder.Build(file ? File.ReadAllText(tok) : Resources.Load<TextAsset>($"Levels/level{n:00}").text, "shot");
            LevelBuilder.Room(lv);
            lv.root.position = new Vector3(5000, 0, 5000); // away from the Level Editor's preview, which lives at the origin
            var cam = new GameObject("ShotCam").AddComponent<Camera>();
            LevelBuilder.LiquidDepth(cam);
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
            try
            {
                cam.targetTexture = rt;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = theme.sky;
                cam.farClipPlane = 300;
                var c = lv.bounds.center + lv.root.position;
                // play view (behind the table, like OrbitCamera's default), a high corner view and a zoomed-out one
                var views = new (string name, Vector3 pos)[]
                {
                    ("play", c + new Vector3(-lv.bounds.size.x / 2 - 6, 2.5f, 0)),
                    ("corner", c + new Vector3(-lv.bounds.size.x / 2 - 8, 9, -lv.bounds.size.z / 2 - 8)),
                    ("out", c + new Vector3(-lv.bounds.size.x - 25, 22, -lv.bounds.size.z - 15)),
                    ("top", c + Vector3.up * Mathf.Max(lv.bounds.size.x, lv.bounds.size.z) * 0.95f),
                };
                // close-up of every pocket, from the table's center side
                for (int i = 0; i < lv.pockets.Count; i++)
                {
                    var hole = new Vector3(lv.pockets[i].center.x, 0, lv.pockets[i].center.y) + lv.root.position;
                    var toFelt = new Vector3(c.x - hole.x, 0, c.z - hole.z).normalized;
                    views = views.Append(($"pocket{i}", hole + toFelt * 2.2f + Vector3.up * 2.2f)).Append(($"pocket{i}-top", hole + Vector3.up * 3.5f)).ToArray();
                }
                foreach (var (name, pos) in views)
                {
                    var at = c;
                    if (name.StartsWith("pocket"))
                    {
                        var pk = lv.pockets[int.Parse(name.Substring(6).Split('-')[0])];
                        at = new Vector3(pk.center.x, 0, pk.center.y) + lv.root.position;
                    }
                    cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(at - pos, name.EndsWith("top") ? Vector3.forward : Vector3.up));
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    RenderTexture.active = null;
                    File.WriteAllBytes($"production/qa/evidence/room-level{n:00}-{name}.png", tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                }
            }
            finally
            {
                Object.DestroyImmediate(cam.gameObject);
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(lv.root.gameObject);
            }
        }
        LevelBuilder.SetTheme(Worlds.Themes[0]);
        UnityEditor.ShaderUtil.allowAsyncCompilation = true;
    }
}
