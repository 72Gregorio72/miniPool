using UnityEngine;
using UnityEngine.UI;

/// <summary>Where a 3D pool ball goes on a hand-made panel (Resources/UI): at runtime GameUI puts the real ball on this rect
/// (inside a Button it grows and rolls under the mouse) and hides the circle, which only shows the spot while editing.</summary>
[RequireComponent(typeof(Image))]
public class UiBall : MonoBehaviour
{
    [Tooltip("0 = la bianca con la skin in uso, 1-15 = palla, -1 = niente palla: icona casa (torna al menu)")]
    public int number;
    [Tooltip("Gira su se stessa")] public bool spin;

#if UNITY_EDITOR
    void OnValidate()
    {
        if (TryGetComponent(out Image i)) i.color = number < 0 ? new Color(0.12f, 0.13f, 0.16f) : BallArt.ColorOf(Mathf.Clamp(number, 0, 15));
    }
#endif
}
