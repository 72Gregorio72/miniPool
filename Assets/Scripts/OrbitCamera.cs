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

    public Vector3 AimDirection => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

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
        if (kb != null && kb.fKey.wasPressedThisFrame) ToggleFree();

        if (Free)
        {
            if (mouse != null && (left || mouse.rightButton.isPressed))
            {
                var d = mouse.delta.ReadValue() * 0.2f * GameManager.Sensitivity;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -89, 89);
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
            transform.SetPositionAndRotation(transform.position + move * (fine ? 20f : 6f) * dt, rot);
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
        if (kb != null)
        {
            float turn = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
            yaw += turn * (fine ? 2f : 30f) * dt;
            if (kb.tKey.wasPressedThisFrame) ToggleTop();
            if (kb.qKey.wasPressedThisFrame && look != 0) { look = 0; blend = 0; } // glide back behind the aim
        }

        var target = top && wholeTable ? table.center : follow;
        // soft follow: lags a fast-rolling ball a little instead of snapping to it
        pivot = Vector3.Lerp(pivot, target, 1 - Mathf.Exp(-followSharpness * dt));
        var orbitRot = Quaternion.Euler(pitch, yaw + look, 0);
        var pos = pivot - orbitRot * Vector3.forward * distance;
        // glide back from free flight instead of jumping
        blend = Mathf.MoveTowards(blend, 1, dt * 2);
        float k = blend >= 1 ? 1 : 1 - Mathf.Exp(-10 * dt);
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pos, k), Quaternion.Slerp(transform.rotation, orbitRot, k));
        transform.position += Juice.ShakeOffset(dt);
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
