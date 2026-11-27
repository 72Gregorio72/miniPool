using UnityEngine;

// Cannon ('(') settings and recoil. Read by PoolPhysics: whatever its speed, the ball is loaded into the barrel and fired
// along the cannon's angle in an arc this high that lands this far from the cannon's center (on the cannon's floor).
public class CannonModule : MonoBehaviour
{
    public float range = PoolPhysics.CannonRange;   // tiles from the cannon's center to the landing point
    public float height = PoolPhysics.CannonHeight; // peak of the arc above the felt
    public Transform barrel;                        // kicks back along its axis on every shot (look only)
    public float kick = 0.14f, kickTime = 0.35f;

    Vector3 rest;
    float t = -1;

    /// <summary>Recoil (PoolPhysics, when a ball leaves the muzzle).</summary>
    public void Fire()
    {
        if (!barrel) return;
        if (t < 0) rest = barrel.localPosition;
        t = 0;
    }

    void Update()
    {
        if (t < 0 || !barrel) return;
        t += Time.deltaTime;
        float k = t / kickTime;
        // back at once, then eases forward again
        barrel.localPosition = rest - barrel.localRotation * Vector3.up * (kick * (k < 0.15f ? k / 0.15f : Mathf.Pow(1 - (k - 0.15f) / 0.85f, 2)));
        if (k >= 1) { barrel.localPosition = rest; t = -1; }
    }
}
