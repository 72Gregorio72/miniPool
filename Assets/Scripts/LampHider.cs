using UnityEngine;

/// <summary>A room lamp (pivot at the shade): it hangs between a high camera (top view, zoomed out) and the table,
/// so it hides while the camera is above it.</summary>
public class LampHider : MonoBehaviour
{
    Renderer[] rends;

    void LateUpdate()
    {
        var cam = Camera.main;
        if (!cam) return;
        rends ??= GetComponentsInChildren<Renderer>();
        bool show = cam.transform.position.y < transform.position.y - 0.3f;
        if (rends.Length > 0 && rends[0].enabled != show) foreach (var r in rends) r.enabled = show;
    }
}
