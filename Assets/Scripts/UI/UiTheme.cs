using UnityEngine;
using UnityEngine.UI;

/// <summary>A color of the current world's theme (Worlds.Theme) on this Graphic, set by GameUI when the panel opens; alpha stays as edited.</summary>
[RequireComponent(typeof(Graphic))]
public class UiTheme : MonoBehaviour
{
    public enum Part { Felt, Cushion, Wood, DarkWood, Accent }
    public Part part;

    /// <summary>Colors every UiTheme under root with theme t.</summary>
    public static void Apply(Component root, Worlds.Theme t)
    {
        foreach (var p in root.GetComponentsInChildren<UiTheme>(true))
        {
            var g = p.GetComponent<Graphic>();
            var c = p.part switch { Part.Felt => t.felt, Part.Cushion => t.cushion, Part.Wood => t.wood, Part.DarkWood => t.darkWood, _ => t.accent };
            c.a = g.color.a;
            g.color = c;
        }
    }
}
