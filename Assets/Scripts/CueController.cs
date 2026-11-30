using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Aim = camera direction (OrbitCamera). Hold right mouse and pull the mouse back (down) to load power, release to shoot,
// Esc cancels. While holding right, also hold left: the mouse moves the cue tip on the ball (up follow, down draw, sides english).
// W / S raise / lower the cue butt (elevation): with side english a raised cue curves the ball (swerve, massé).
public class CueController : MonoBehaviour
{
    public float maxSpeed = 40f, pullPixels = 300f, tipPixels = 150f;
    public Ball cue;
    public OrbitCamera orbit;
    public LevelBuilder.Level level;
    public System.Action onShot;
    public System.Action<Vector3, float, Vector2, float> shoot; // multiplayer: send the shot (dir, speed, tip, elevation) instead of applying it here
    public bool guide; // multiplayer: aim lines from a run-ahead of the shot (PoolPhysics.Predict), spin and raised cue included
    public bool guideHit = true; // also the yellow line of the ball that gets hit (off in 8-ball: too easy)
    public GameUI ui; // draws the cue-ball diagram (tip spot, elevation) and the power bar (GameUI.SetCue)

    LineRenderer cueLine, hitLine;
    readonly System.Collections.Generic.List<Vector3> cuePath = new(), hitPath = new();
    float guideAt;
    (Vector3, float, Vector2, float, Vector3) guideKey;

    Transform stick;
    /// <summary>The cue model (the HUD's power bar shows a copy).</summary>
    public Transform Stick => stick;
    bool pulling;
    public bool Pulling => pulling; // onboarding hints (GameManager.Hint)
    /// <summary>Current cue pose, sent to the other players online (MultiplayerGame.SendAim).</summary>
    public (float power, Vector2 tip, float elevation) Aim => (power, tip, elevation);
    float power;
    Vector2 tip; // in ball radii, max 0.5 (beyond that a real cue miscues)
    float elevation; // degrees the butt is raised, 0..PoolPhysics.MaxElevation
    BallArt.CueSkin stats = BallArt.Cues[0]; // the chosen cue (power, spin, control), read in OnEnable
    GamepadInput.Trigger trigger; // gamepad: RT = the cue
    bool padPulling;

    const float CueLength = 1.47f * 7, Tilt = 6f;

    void Awake()
    {
        stick = NewStick(transform);
    }

    /// <summary>A cue model (also the other players' cues online).</summary>
    public static Transform NewStick(Transform parent) =>
        LevelBuilder.Visual("Cue", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.21f, CueLength, 0.21f), Quaternion.identity, new Color(0.85f, 0.7f, 0.45f), parent).transform;

    void OnEnable()
    {
        stats = BallArt.Cues[BallArt.SelectedCue]; // the skin may have changed in the menu
        if (stick) BallArt.PaintCue(stick.gameObject, BallArt.SelectedCue);
        Show(true);
    }

    void OnDisable()
    {
        GameUI.TouchPower = null;
        GameUI.TouchFire = false;
        GameUI.BallFinger = -1;
        pulling = false;
        power = 0;
        Show(false);
    }

    void Show(bool on)
    {
        if (stick) stick.gameObject.SetActive(on);
        if (cueLine) hitLine.enabled = (cueLine.enabled = on && guide) && guideHit;
        if (ui) ui.SetCue(on, tip, power, elevation);
    }

    static LineRenderer Line(string name, Color c, Transform parent)
    {
        var lr = new GameObject(name).AddComponent<LineRenderer>();
        lr.transform.SetParent(parent, false);
        // in builds the shader is there thanks to Resources/BuildShaders (BuildGame)
        lr.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = c };
        lr.widthMultiplier = 0.05f;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return lr;
    }

    // re-runs the shot ahead when the aim, power, tip or elevation changed (at most 10 times a second: it's a full simulation)
    void UpdateGuide(Vector3 dir)
    {
        if (!cueLine)
        {
            cueLine = Line("CueGuide", new Color(1, 1, 1, 1), transform);
            hitLine = Line("HitGuide", new Color(1f, 0.85f, 0.2f), transform);
        }
        cueLine.enabled = true;
        hitLine.enabled = guideHit;
        // not pulling yet: show a medium shot, so spin and massé curves already read
        var (speed, t) = Shot(pulling ? Mathf.Max(power, 0.05f) : 0.6f);
        var key = (dir, speed, t, elevation, cue.transform.position);
        if (key == guideKey || Time.unscaledTime - guideAt < 0.1f) return;
        guideKey = key;
        guideAt = Time.unscaledTime;
        PoolPhysics.Predict(level, cue, dir, speed, t, elevation, cuePath, hitPath);
        cueLine.positionCount = cuePath.Count;
        cueLine.SetPositions(cuePath.ToArray());
        hitLine.positionCount = hitPath.Count;
        hitLine.SetPositions(hitPath.ToArray());
    }

    void Update()
    {
        if (cue == null || orbit == null || level == null) return;
        var mouse = Mouse.current;
        var kb = Keyboard.current;

        if (orbit.Free) { pulling = false; power = 0; Show(false); return; }

        if (kb != null && kb.escapeKey.wasPressedThisFrame) { pulling = false; power = 0; }
        int up = (Keys.Held(Keys.Act.CueUp) ? 1 : 0) - (Keys.Held(Keys.Act.CueDown) ? 1 : 0) + GameUI.TouchElev;
        elevation = Mathf.Clamp(elevation + up * 40 * Time.deltaTime, PoolPhysics.MinElevation, PoolPhysics.MaxElevation);

        // touch (GameUI.Touch): the power bar pulled down, let go = shot; a finger on the HUD ball = the tip spot
        if (GameUI.TouchTip is { } t) tip = t;
        if (GameUI.TouchPower is { } p) { pulling = true; power = p; }
        if (BallDrag()) return;
        if (GameUI.TouchFire)
        {
            GameUI.TouchFire = false;
            pulling = false;
            if (power > 0.01f) { Fire(); return; }
            power = 0;
        }

        if (PadShot()) return;

        if (mouse != null)
        {
            if (mouse.rightButton.wasPressedThisFrame) { pulling = true; power = 0; }
            if (pulling)
            {
                var d = mouse.delta.ReadValue() / stats.control; // more control = more travel, finer
                if (mouse.leftButton.isPressed) tip = Vector2.ClampMagnitude(tip + d / tipPixels, 0.5f);
                else power = Mathf.Clamp01(power - d.y / pullPixels);
            }
            if (pulling && mouse.rightButton.wasReleasedThisFrame)
            {
                pulling = false;
                if (power > 0.01f) { Fire(); return; }
            }
        }

        Show(true); // after the input: the HUD shows this frame's tip and power
        Pose(stick, cue.transform.position, orbit.AimDirection, tip, elevation, power);
        if (guide) UpdateGuide(orbit.AimDirection);
    }

    float ballDragY; // screen y where the finger went down on the cue ball

    // touch: a finger that goes down on the cue ball (on screen) and is dragged down pulls the cue back, lifting it shoots;
    // back up to where it started = no shot. That finger doesn't turn the camera (OrbitCamera skips GameUI.BallFinger).
    // true = it fired this frame
    bool BallDrag()
    {
        var ts = Touchscreen.current;
        if (ts == null) return false;
        var cam = Camera.main;
        bool held = false;
        foreach (var t in ts.touches)
        {
            int id = t.touchId.ReadValue();
            var at = t.position.ReadValue();
            if (GameUI.BallFinger < 0 && t.press.wasPressedThisFrame && !(EventSystem.current && EventSystem.current.IsPointerOverGameObject(id)))
            {
                var c = cam.WorldToScreenPoint(cue.transform.position);
                float r = (cam.WorldToScreenPoint(cue.transform.position + cam.transform.right * Ball.Radius) - c).magnitude;
                if (c.z > 0 && Vector2.Distance(at, c) < Mathf.Max(r * 2.5f, Mathf.Min(Screen.width, Screen.height) * 0.06f)) // a fat finger on a small ball
                {
                    GameUI.BallFinger = id;
                    ballDragY = at.y;
                    pulling = true;
                    power = 0;
                }
            }
            if (id != GameUI.BallFinger || !t.press.isPressed) continue;
            held = true;
            power = Mathf.Clamp01((ballDragY - at.y) / (Mathf.Min(Screen.width, Screen.height) * 0.4f));
        }
        if (GameUI.BallFinger < 0 || held) return false;
        // lifted (its touch slot ended or went to another finger): shoot with the last pull
        GameUI.BallFinger = -1;
        pulling = false;
        if (power > 0.01f) { Fire(); return true; }
        power = 0;
        return false;
    }

    // gamepad: how far RT is pressed = power, let go = shot (GamepadInput.Trigger), B cancels; LT held + left stick moves the
    // tip spot (the aim stays: OrbitCamera skips the stick while LT is held). true = it fired this frame
    bool PadShot()
    {
        if (Gamepad.current is not { } g) return false;
        if (GamepadInput.Cancel) trigger.Cancel();
        if (g.leftTrigger.isPressed) tip = Vector2.ClampMagnitude(tip + g.leftStick.ReadValue() * (0.8f * Time.unscaledDeltaTime / stats.control), 0.5f);
        float shown = trigger.Pull(g.rightTrigger.ReadValue(), Time.unscaledTime, out float fire);
        bool was = padPulling;
        padPulling = trigger.Held;
        if (padPulling) { pulling = true; power = shown; return false; }
        if (!was) return false;
        pulling = false;
        power = fire;
        if (fire > 0.01f) { Fire(); return true; }
        power = 0;
        return false;
    }

    void Fire()
    {
        Sfx.Play(Sfx.Kind.Cue, power * power); // same curve as the shot speed
        var (speed, t) = Shot(power);
        if (shoot != null) shoot(orbit.AimDirection, speed, t, elevation);
        else PoolPhysics.Shoot(cue, orbit.AimDirection, speed, t.x, t.y, elevation);
        power = 0;
        tip = Vector2.zero;
        onShot?.Invoke();
    }

    // squared curve: fine control on soft shots, still a full-power break; the chosen cue's power and spin (BallArt.CueSkin)
    (float speed, Vector2 tip) Shot(float pull) => (pull * pull * maxSpeed * stats.power, tip * stats.spin);

    /// <summary>Level editors: a cue on the cue ball at the level's start aim (made once, posed again on each call). Nothing without a cue ball.</summary>
    public static void AimPreview(LevelBuilder.Level lv, float yaw)
    {
        var cue = lv.balls.Find(b => b.number == 0);
        if (!cue) return;
        var stick = lv.root.Find("AimPreview");
        if (!stick)
        {
            stick = NewStick(lv.root);
            stick.name = "AimPreview";
            BallArt.PaintCue(stick.gameObject, BallArt.SelectedCue);
        }
        Pose(stick, cue.transform.position, Quaternion.Euler(0, yaw, 0) * Vector3.forward, Vector2.zero, 0, 0);
    }

    /// <summary>Puts a cue model behind the ball at <paramref name="from"/>: aim, english, raised butt, pulled back with power.</summary>
    public static void Pose(Transform stick, Vector3 from, Vector3 dir, Vector2 tip, float elevation, float power)
    {
        // stick behind the ball, tilted, tip offset by the english, pulled back with power
        float tilt = Mathf.Max(Tilt, elevation) * Mathf.Deg2Rad;
        var axis = (dir * Mathf.Cos(tilt) + Vector3.down * Mathf.Sin(tilt)).normalized; // butt raised
        var side = Vector3.Cross(Vector3.up, dir).normalized;
        var faceUp = Vector3.Cross(axis, side);
        var tipPos = from + (side * tip.x + faceUp * tip.y) * Ball.Radius - axis * (Ball.Radius + 0.05f + power * 1.5f);
        stick.SetPositionAndRotation(tipPos - axis * CueLength / 2, Quaternion.FromToRotation(Vector3.up, axis));
    }
}
