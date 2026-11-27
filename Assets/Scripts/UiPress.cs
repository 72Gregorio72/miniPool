using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Button feel (GameUI.Btn, the menu prefab's buttons): it lifts a little under the mouse and sinks onto its thick
/// edge (a Shadow, if it has one) when pressed, like a low poly tile. Unscaled time: it works in pause.</summary>
public class UiPress : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    /// <summary>Edge thickness at rest, canvas units.</summary>
    public const float Edge = 7;
    /// <summary>Mouse on (true) / off (false) the button.</summary>
    public System.Action<bool> hover;
    /// <summary>Finger or button down on it.</summary>
    public System.Action press;

    Shadow edge;
    bool over, down;
    float t; // -1 pressed, 0 rest, 1 hovered

    void Awake() => edge = GetComponent<Shadow>();

    public void OnPointerEnter(PointerEventData e) { over = true; hover?.Invoke(true); }
    public void OnPointerExit(PointerEventData e) { over = down = false; hover?.Invoke(false); }
    public void OnPointerDown(PointerEventData e) { down = true; press?.Invoke(); }
    public void OnPointerUp(PointerEventData e) => down = false;

    void OnDisable()
    {
        over = down = false;
        t = 0;
        Apply();
    }

    void Update()
    {
        t = Mathf.MoveTowards(t, down ? -1 : over ? 1 : 0, Time.unscaledDeltaTime * 10);
        Apply();
    }

    void Apply()
    {
        transform.localScale = Vector3.one * (1 + 0.035f * t);
        if (edge) edge.effectDistance = new Vector2(0, -Edge * (t < 0 ? 1 + t * 0.75f : 1 + t * 0.4f)); // pressed: sits on its edge
    }
}
