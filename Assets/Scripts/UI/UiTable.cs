using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A small pool table as a UI panel: the game's real table (LevelBuilder, the current theme) with six pockets, as many
/// tiles as fit this rect at ~60 canvas units each, filmed from straight above into a texture. Drawn in edit mode too, so the
/// hand-made panels (Resources/UI) look in the editor as in the game.</summary>
[ExecuteAlways]
public class UiTable : RawImage
{
    static readonly Dictionary<Vector2Int, RenderTexture> textures = new(); // one per table shape, drawn again at each use
    RenderTexture tex;
    Vector2Int shape;

    public override Texture mainTexture => tex ? tex : base.mainTexture; // never serialized: the texture is made when shown

    /// <summary>Tiles (columns, rows) of a table panel of this size: at least 5, the long side odd so the middle pockets sit in the middle.</summary>
    public static Vector2Int Shape(Vector2 size)
    {
        int cols = Mathf.Max(5, Mathf.RoundToInt(size.x / 60f)), rows = Mathf.Max(5, Mathf.RoundToInt(size.y / 60f));
        if (size.x >= size.y) cols |= 1; else rows |= 1;
        return new Vector2Int(cols, rows);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Refresh(true);
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        if (isActiveAndEnabled) Refresh(false);
    }

    void Refresh(bool always)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) { UnityEditor.EditorApplication.delayCall += () => Draw(always); return; }
#endif
        Draw(always);
    }

    void Draw(bool always)
    {
        if (!this || !isActiveAndEnabled) return;
        var s = Shape(rectTransform.rect.size);
        if (!always && s == shape && tex) return;
        shape = s;
        if (!Application.isPlaying) LevelBuilder.SetTheme(Worlds.ThemeOf(0)); // while editing: the first world's colors
        tex = Render(s.x, s.y);
        SetMaterialDirty();
    }

    /// <summary>Draws a cols × rows table (rails all around, pockets in the corners and halfway along the long sides) into its texture.</summary>
    public static RenderTexture Render(int cols, int rows)
    {
        var key = new Vector2Int(cols, rows);
        if (!textures.TryGetValue(key, out var rt) || !rt)
            textures[key] = rt = new RenderTexture(cols * 48, rows * 48, 24) { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
        bool wide = cols >= rows;
        var lines = new string[rows];
        for (int z = 0; z < rows; z++)
        {
            var row = new char[cols];
            for (int x = 0; x < cols; x++)
            {
                bool edgeX = x == 0 || x == cols - 1, edgeZ = z == 0 || z == rows - 1;
                bool pocket = (edgeX && edgeZ) || (wide ? edgeZ && x == cols / 2 : edgeX && z == rows / 2);
                row[x] = pocket ? 'O' : edgeX || edgeZ ? '#' : '.';
            }
            lines[z] = new string(row);
        }
        var lv = LevelBuilder.Build(string.Join("\n", lines), "PanelTable");
        var away = new Vector3(-4000, 0, 4000);
        lv.root.position = away;
        var cam = new GameObject("PanelTableCam").AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(away + new Vector3((cols - 1) / 2f, 20, (rows - 1) / 2f), Quaternion.Euler(90, 0, 0));
        cam.orthographic = true;
        cam.orthographicSize = rows / 2f;
        cam.nearClipPlane = 1;
        cam.farClipPlane = 40;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = null;
        DestroyImmediate(cam.gameObject);
        DestroyImmediate(lv.root.gameObject);
        return rt;
    }
}
