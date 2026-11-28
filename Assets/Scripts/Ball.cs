using UnityEngine;

// Ball state for PoolPhysics (no Rigidbody).
public class Ball : MonoBehaviour
{
    public const float Radius = 0.25f;

    public int number;          // 0 = cue, 8 = black
    public int owner = -1;      // multiplayer: player that owns this cue / 8 (-1 = shared)
    public Vector3 v, w;        // linear and angular velocity
    public bool falling;
    public bool airborne;       // launched by a fan or rolled off a step down, lands where it comes down
    public Vector2Int? cell;    // last tile it rolled on (modules trigger on entering a tile)
    public bool boostArmed;     // entered a booster, pushes once it reaches the center
    public LevelBuilder.Pocket pocket; // set while dropping into a pocket
    public System.Action<Ball> onCueHit; // set on the cue ball only; null = it hit a penguin (counts as a grey ball, BallArt.Grey)
    public float beltSpeed;             // speed of the last belt it was on
    public bool onBelt, carried;        // on a conveyor this step / carried somewhere by it over the last frame
    public bool windBlocked;            // in a wind fan's air but pressed against something in its direction (set each frame)
    public float loaded;                // seconds left inside a cannon's barrel (hidden, still), then fired with launch
    public Vector3 launch, muzzle;      // cannon: velocity and where it leaves the barrel
    public bool wet;                    // in a liquid on the last step (a splash when it goes in)
    public bool penguin;                // loaded = carried by a penguin from launch (where it was taken) to muzzle (where it is put down)
    public bool worm;                   // loaded = in a sand worm's mouth, flying from launch to muzzle (another worm of its symbol)

    public bool IsMoving => v != Vector3.zero || w != Vector3.zero || carried || loaded > 0;

    public void Stop()
    {
        v = w = Vector3.zero;
        falling = airborne = onBelt = carried = boostArmed = wet = false;
        loaded = 0;
        penguin = worm = false;
        cell = null;
        pocket = null;
    }
}
