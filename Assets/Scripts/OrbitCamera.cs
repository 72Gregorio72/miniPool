using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Orbit around the cue ball: left mouse drag turns (left/right = aim), wheel zooms,
// arrows fine-turn (Shift = finer), T toggles the top view above the cue ball. Ctrl + left drag turns the camera without moving
// the aim; the view stays turned (following the aim) until Q puts it back behind the aim.
// F toggles free flight (WASD move, Q/E down/up, Shift fast, mouse drag look); F again returns to the aim you left.
public class OrbitCamera : MonoBehaviour
{
    public Vector3 follow;       // what to orbit (set by the game: the cue ball while aiming)
    public Bounds table;
    public LevelBuilder.Level level; // walls the camera stays in front of, liquids it can dive into (set with table)
    public float yaw = 90, pitch = 15, distance = 6;
    public float followSharpness = 4; // higher = tighter follow of the cue ball
    public bool Free { get; private set; }
    public bool wholeTable; // top view of the whole table instead of above the ball (8-ball in hand), set before Top
    const float TopMax = 12; // top view height cap, so big levels don't start miles away

    Vector3 pivot;
    bool top;
    float savedPitch, savedDistance, savedYaw, savedFreePitch, blend = 1;
    bool uiPress; // left press that started on a UI button (hint X): no orbit, no cursor lock
    float look; // Ctrl + left drag: extra camera yaw on top of the aim, so the view turns while the aim stays
    readonly System.Collections.Generic.Dictionary<int, bool> touchOnUi = new(); // finger id -> it went down on a button

    public Vector3 AimDirection => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

    /// <summary>Glide the view back behind the aim (Q / touch button).</summary>
    public void LookBack() { if (look != 0) { look = 0; blend = 0; } }

    public void Snap() { pivot = follow; look = 0; }

    public bool Top { get => top; set { if (value != top) ToggleTop(); } }

    void LateUpdate()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        bool fine = kb != null && kb.shiftKey.isPressed;
        float dt = Time.unscaledDeltaTime;

        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            uiPress = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
        bool left = mouse != null && mouse.leftButton.isPressed && !uiPress;
        if (mouse != null)
            Cursor.lockState = left || mouse.rightButton.isPressed ? CursorLockMode.Locked : CursorLockMode.None;
        if (Keys.Down(Keys.Act.FreeFly)) ToggleFree();

        if (Free)
        {
            if (mouse != null && (left || mouse.rightButton.isPressed))
            {
                var d = mouse.delta.ReadValue() * 0.2f * GameManager.Sensitivity;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -89, 89);
            }
            var pad = Gamepad.current;
            if (pad != null) // right stick looks
            {
                var rs = pad.rightStick.ReadValue() * GameManager.Sensitivity;
                yaw += rs.x * 120 * dt;
                pitch = Mathf.Clamp(pitch - rs.y * 90 * dt, -89, 89);
            }
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var move = Vector3.zero;
            if (kb != null)
            {
                move = rot * new Vector3(
                    (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0), 0,
                    (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
                move.y += (kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0);
            }
            if (pad != null) // left stick flies, the cue up / down buttons (RB / LB) rise and sink
            {
                var ls = pad.leftStick.ReadValue();
                move += rot * new Vector3(ls.x, 0, ls.y);
                move.y += (Keys.Held(Keys.Act.CueUp) ? 1 : 0) - (Keys.Held(Keys.Act.CueDown) ? 1 : 0);
            }
            transform.SetPositionAndRotation(transform.position + move * (fine ? 20f : 6f) * dt, rot);
            Underwater();
            return;
        }

        // right button is the shot (CueController): no orbiting while it is held
        if (mouse != null)
        {
            if (left && !mouse.rightButton.isPressed)
            {
                var raw = mouse.delta.ReadValue();
                var d = raw * (fine ? 0.02f : 0.2f) * GameManager.Sensitivity;
                if (kb != null && kb.ctrlKey.isPressed) look += d.x; // turn the view only, the aim stays
                else yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, 2, 89);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0) distance = Mathf.Clamp(distance * (scroll > 0 ? 0.9f : 1.1f), 1.2f, 40);
        }
        TouchInput();
        PadInput(dt);
        float turn = (Keys.Held(Keys.Act.AimRight) ? 1 : 0) - (Keys.Held(Keys.Act.AimLeft) ? 1 : 0);
        yaw += turn * (fine ? 2f : GamepadInput.Active ? 5f : 30f) * dt + GameUI.TouchTurn * 3f * dt; // touch fine aim: 3 degrees a second
        look += GameUI.TouchLook * 70f * dt; // touch view buttons: the camera turns, the aim stays
        if (Keys.Down(Keys.Act.TopView)) ToggleTop();
        if (Keys.Down(Keys.Act.LookBack)) LookBack();

        var target = top && wholeTable ? table.center : follow;
        // soft follow: lags a fast-rolling ball a little instead of snapping to it
        pivot = Vector3.Lerp(pivot, target, 1 - Mathf.Exp(-followSharpness * dt));
        var orbitRot = Quaternion.Euler(pitch, yaw + look, 0);
        var pos = pivot - orbitRot * Vector3.forward * distance; // goes through rails and blocks: stopping in front of them moved the camera for no visible reason
        // glide back from free flight instead of jumping
        blend = Mathf.MoveTowards(blend, 1, dt * 2);
        float k = blend >= 1 ? (GameUI.TouchMode ? 1 - Mathf.Exp(-20 * dt) : 1) : 1 - Mathf.Exp(-10 * dt); // a finger's steps are smoothed
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pos, k), Quaternion.Slerp(transform.rotation, orbitRot, k));
        transform.position += Juice.ShakeOffset(dt);
        Underwater();
    }

    // camera under a liquid's surface: thick fog of its color instead of the room's (restored on the way out)
    LevelBuilder.Liquid under;
    (FogMode mode, Color color, float start, float end) roomFog;
    void Underwater()
    {
        LevelBuilder.Liquid now = null;
        var p = transform.position;
        if (level?.main != null && level.main.liquids.TryGetValue(LevelBuilder.Level.CellOf(p), out var list))
            foreach (var l in list)
                if (p.y > l.bottom && p.y < l.top) now = l;
        if (now == under) return;
        if (under == null) roomFog = (RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance);
        under = now;
        if (now == null) { (RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance) = roomFog; return; }
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = now.c == LevelBuilder.Lava ? new Color(0.98f, 0.36f, 0.06f) : new Color(0.08f, 0.42f, 0.75f); // the Liquid.shader deep colors
        RenderSettings.fogStartDistance = 0;
        RenderSettings.fogEndDistance = now.c == LevelBuilder.Lava ? 0.8f : 6f;
    }

    void OnDisable() { if (under != null) { under = null; (RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance) = roomFog; } }

    // fingers that went down on the table (not on a button): one drags the orbit, two pinch the zoom
    void TouchInput()
    {
        var ts = Touchscreen.current;
        if (ts == null) return;
        Vector2 a = default, b = default, da = default, db = default;
        int n = 0;
        foreach (var t in ts.touches)
        {
            if (!t.press.isPressed) continue;
            int id = t.touchId.ReadValue();
            if (t.press.wasPressedThisFrame || !touchOnUi.ContainsKey(id))
                touchOnUi[id] = EventSystem.current && EventSystem.current.IsPointerOverGameObject(id);
            if (touchOnUi[id] || id == GameUI.BallFinger) continue; // the finger on the cue ball pulls the shot (CueController)
            if (n == 0) { a = t.position.ReadValue(); da = t.delta.ReadValue(); }
            else if (n == 1) { b = t.position.ReadValue(); db = t.delta.ReadValue(); }
            n++;
        }
        if (n == 1)
        {
            var d = da * (180f / Screen.height) * GameManager.Sensitivity; // a whole screen height = half a turn
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, 2, 89);
        }
        else if (n >= 2)
        {
            float now = (a - b).magnitude, before = ((a - da) - (b - db)).magnitude;
            if (now > 1 && before > 1) distance = Mathf.Clamp(distance * before / now, 1.2f, 40);
        }
    }

    // gamepad: left stick aims (squared: fine near the center; not while LT moves the spin or the stick moves the placing
    // cursor), right stick turns the view without the aim (like Ctrl + left) and tilts it, d-pad up / down zoom (if unbound)
    void PadInput(float dt)
    {
        if (Gamepad.current is not { } g) return;
        float k = GameManager.Sensitivity * dt;
        var ls = g.leftStick.ReadValue();
        var rs = g.rightStick.ReadValue();
        if (!g.leftTrigger.isPressed && !GamepadInput.Cursoring) yaw += ls.x * Mathf.Abs(ls.x) * 90 * k;
        look += rs.x * 120 * k;
        pitch = Mathf.Clamp(pitch - rs.y * 60 * k, 2, 89);
        int zoom = (g.dpad.down.isPressed && Keys.PadFree(1) ? 1 : 0) - (g.dpad.up.isPressed && Keys.PadFree(0) ? 1 : 0);
        if (zoom != 0) distance = Mathf.Clamp(distance * Mathf.Pow(2, zoom * dt), 1.2f, 40);
    }

    void ToggleFree()
    {
        Free = !Free;
        if (Free)
        {
            savedYaw = yaw;
            savedFreePitch = pitch;
        }
        else
        {
            yaw = savedYaw;
            pitch = savedFreePitch;
            blend = 0;
        }
    }

    void ToggleTop()
    {
        top = !top;
        if (top)
        {
            savedPitch = pitch;
            savedDistance = distance;
            pitch = 89;
            float whole = Mathf.Max(table.size.x, table.size.z * 1.8f);
            distance = wholeTable ? whole : Mathf.Min(whole, TopMax);
        }
        else
        {
            pitch = savedPitch;
            distance = savedDistance;
        }
    }
}
