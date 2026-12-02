using UnityEngine;
using UnityEngine.UI;

/// <summary>Level won (Resources/UI/Results.prefab, edited by hand): GameUI.ShowResults fills the numbers, puts the level's ball
/// on `ball` and the next level's on the UiBall inside `next` (hidden when there's none).</summary>
public class ResultsPanel : MonoBehaviour
{
    public RectTransform card;
    [Tooltip("La palla del livello (outline dorato se c'è la corona)")] public UiBall ball;
    public Text shots, shotsLabel, lives, attempts, time;
    [Tooltip("Note del livello (record, monete...), vuoto se non ce ne sono")] public Text note;
    [Tooltip("Riquadro delle vite: legno scuro e numero nel colore del mondo se se ne sono usate")] public Image livesBox;
    public Button menu, again, next, saveReplay;
}
