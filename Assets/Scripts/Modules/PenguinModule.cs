using UnityEngine;

// Penguin ('?') look: follows the ball it carries (PoolPhysics.PenguinPath, the physics moves the ball), facing where it
// walks and waddling, then walks back home. Look only, play mode only.
// shortcut: online clients don't get Carry (only the host simulates), there the ball floats alone; send it in the state if it matters
public class PenguinModule : MonoBehaviour
{
    public Transform body;          // waddles (rolls side to side) while walking
    public float waddle = 12f;      // degrees
    public float waddleSpeed = 14f; // rad/s
    public float backSpeed = 4f;    // walking home, units/s

    Ball ball;
    Vector3 from; // where it took the ball: the ball taken later by another penguin isn't this one's
    Ball[] cues;
    Vector3 home;
    bool started;

    /// <summary>Starts following the ball it has just taken (PoolPhysics).</summary>
    public void Carry(Ball b) => (ball, from) = (b, b.launch);

    void Start()
    {
        home = transform.position;
        cues = System.Array.FindAll(FindObjectsByType<Ball>(FindObjectsSortMode.None), x => x.number == 0);
        started = true;
    }

    void Update()
    {
        if (!started) return; // Start runs only in play mode
        var pos = transform.position;
        bool walking;
        if (ball && ball.penguin && ball.loaded > 0 && ball.launch == from)
        {
            var (feet, _) = PoolPhysics.PenguinPath(ball.launch, ball.muzzle, PoolPhysics.PenguinTime(ball.launch, ball.muzzle) - ball.loaded);
            Face(ball.muzzle - home);
            walking = (feet - pos).sqrMagnitude > 1e-6f;
            transform.position = feet;
        }
        else
        {
            var d = home - pos;
            d.y = 0;
            float step = backSpeed * Time.deltaTime;
            walking = d.magnitude > 0.01f;
            if (walking)
            {
                Face(d);
                var flat = d.magnitude <= step ? home : pos + d.normalized * step;
                float left = new Vector2(home.x - flat.x, home.z - flat.z).magnitude;
                flat.y = home.y + PoolPhysics.PenguinHop * Mathf.Abs(Mathf.Sin(left / PoolPhysics.PenguinStep * Mathf.PI));
                transform.position = flat;
            }
            else // at home it watches the nearest cue ball
            {
                transform.position = home;
                Ball near = null;
                foreach (var c in cues)
                    if (c && c.gameObject.activeSelf && (!near || (c.transform.position - home).sqrMagnitude < (near.transform.position - home).sqrMagnitude)) near = c;
                if (near) Face(near.transform.position - home, 5);
            }
        }
        if (body)
            body.localRotation = walking ? Quaternion.Euler(0, 0, waddle * Mathf.Sin(Time.time * waddleSpeed))
                : Quaternion.Slerp(body.localRotation, Quaternion.identity, 10 * Time.deltaTime);
    }

    void Face(Vector3 d, float rate = 12)
    {
        d.y = 0;
        if (d.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), rate * Time.deltaTime);
    }
}
