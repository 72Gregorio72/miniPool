using UnityEngine;

/// <summary>The canvas holding a scene's hand-made panels (Pause, Settings, ...): edit them here (turn one on to see it).
/// In Play they hide: GameUI.Panel shows a copy of the scene's panel when it opens, so the one here stays as it was edited.</summary>
public class UiTemplates : MonoBehaviour
{
    void Awake()
    {
        foreach (Transform t in transform) t.gameObject.SetActive(false);
    }
}
