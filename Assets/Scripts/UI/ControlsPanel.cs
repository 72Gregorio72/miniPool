using UnityEngine;
using UnityEngine.UI;

/// <summary>Settings > Comandi (Resources/UI/Controls.prefab, edited by hand): `row` is the model, copied once per Keys.Act
/// in the same parent (its GridLayoutGroup places them).</summary>
public class ControlsPanel : MonoBehaviour
{
    public RectTransform card;
    public ControlRow row;
    public Button defaults, back;
}
