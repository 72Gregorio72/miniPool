using UnityEngine;
using UnityEngine.UI;

/// <summary>Pause menu (Resources/UI/Pause.prefab, edited by hand): GameUI.ShowPause wires the buttons, hides Ricomincia online
/// and writes the menu button's label.</summary>
public class PausePanel : MonoBehaviour
{
    [Tooltip("Si apre con un piccolo rimbalzo")] public RectTransform card;
    public Button resume, restart, settings, menu;
}
