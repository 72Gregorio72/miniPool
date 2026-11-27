using UnityEngine;

/// <summary>Portal ('T' / 'Y') look: spins the spiral arms. Look only, the teleport is in PoolPhysics.</summary>
public class PortalModule : MonoBehaviour
{
    public float spin = 150; // degrees per second, positive = clockwise from above: the arms wind inward counter-clockwise, so they suck in
    public Transform swirl;

    void Update()
    {
        if (swirl && Application.isPlaying) swirl.Rotate(0, spin * Time.deltaTime, 0, Space.Self);
    }
}
