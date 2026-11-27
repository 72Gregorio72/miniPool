using UnityEngine;

// Vortex ('~') settings and look: radius is read by PoolPhysics (the circle every moving ball on it bends along, clockwise
// from above); the arms turn, only in play mode.
public class VortexModule : MonoBehaviour
{
    public float radius = PoolPhysics.VortexRadius; // tiles
    public float spin = 120; // arms, degrees per second (look only)
    public Transform arms;

    void Update()
    {
        if (arms && Application.isPlaying) arms.Rotate(0, spin * Time.deltaTime, 0, Space.Self);
    }
}
