using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>Gamepad: which device drove the game last (hints, key caps and menu selection follow it, like GameUI.TouchMode for the
/// finger), menu steps with repeat, the analog trigger shot, the cursor for placing online and the step between 3D items on the
/// menu pages. The pure parts (Dir, Repeat, Trigger, Nearest, Name) are tested in GamepadTests.</summary>
public static class GamepadInput
{
    public const float Deadzone = 0.5f, RepeatDelay = 0.4f, RepeatRate = 0.12f;

    /// <summary>The last input came from a gamepad (any mouse move, key or finger turns it off).</summary>
    public static bool Active { get; private set; }
    /// <summary>This frame's menu step from the d-pad or the left stick (y up = +1), repeated while held.</summary>
    public static Vector2Int Step { get; private set; }
    /// <summary>Screen point the pad moves when placing (online pieces, ball in hand).</summary>
    public static Vector2 Cursor;

    static int updated = -1, claimed = -10, cursorFrame = -10;
    static Repeat nav;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear() // statics survive Play without a domain reload
    {
        Active = false;
        Step = Vector2Int.zero;
        updated = -1;
        claimed = cursorFrame = -10;
        nav = default;
    }

    /// <summary>Once a frame (GameUI.Update): who drives now, and the menu step.</summary>
    public static void Update()
    {
        if (updated == Time.frameCount) return;
        updated = Time.frameCount;
        var g = Gamepad.current;
        bool pad = g != null && (g.leftStick.ReadValue().magnitude > Deadzone || g.rightStick.ReadValue().magnitude > Deadzone
                                 || g.leftTrigger.ReadValue() > 0.3f || g.rightTrigger.ReadValue() > 0.3f || AnyButton(g));
        var m = Mouse.current;
        var kb = Keyboard.current;
        var ts = Touchscreen.current;
        bool other = (m != null && (m.delta.ReadValue().sqrMagnitude > 9 || m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame
                                    || m.scroll.ReadValue().y != 0))
                     || (kb != null && kb.anyKey.wasPressedThisFrame) || (ts != null && ts.primaryTouch.press.wasPressedThisFrame);
        if (pad) Active = true;
        else if (other) Active = false;
        Step = g == null ? Vector2Int.zero : nav.Step(Dir(g.dpad.ReadValue() + g.leftStick.ReadValue()), Time.unscaledTime);
    }

    static bool AnyButton(Gamepad g)
    {
        for (int b = 0; b <= (int)GamepadButton.Select; b++)
            if (g[(GamepadButton)b].wasPressedThisFrame) return true;
        return false;
    }

    public static bool Down(GamepadButton b) => Gamepad.current is { } g && g[b].wasPressedThisFrame;
    public static bool Held(GamepadButton b) => Gamepad.current is { } g && g[b].isPressed;
    /// <summary>A = confirm (menus) / place (online).</summary>
    public static bool Submit => Down(GamepadButton.South);
    /// <summary>B = back, like Esc (in a match it cancels the shot being loaded).</summary>
    public static bool Cancel => Down(GamepadButton.East);
    /// <summary>Start = pause / match menu.</summary>
    public static bool Start => Down(GamepadButton.Start);

    /// <summary>A match reads the pad this frame (GameManager, MultiplayerGame): no menu selection, A doesn't press buttons.</summary>
    public static void Claim() => claimed = Time.frameCount;
    public static bool Claimed => Time.frameCount - claimed <= 1;
    /// <summary>The left stick moves the placing cursor (MultiplayerGame), not the aim.</summary>
    public static bool Cursoring => Time.frameCount - cursorFrame <= 1;

    /// <summary>Where the player points: the pad's cursor (moved by the left stick) while the pad drives, else the mouse / finger.
    /// Null without either.</summary>
    public static Vector2? Point(Pointer p)
    {
        if (!Active || Gamepad.current is not { } g)
        {
            if (p == null) return null;
            return Cursor = p.position.ReadValue(); // the pad's cursor starts where the mouse was
        }
        if (cursorFrame != Time.frameCount)
        {
            var s = g.leftStick.ReadValue();
            Cursor += s * s.magnitude * Screen.height * 0.8f * Time.unscaledDeltaTime; // squared: slow near the center
            Cursor = new Vector2(Mathf.Clamp(Cursor.x, 0, Screen.width), Mathf.Clamp(Cursor.y, 0, Screen.height));
            if (Cursor == Vector2.zero) Cursor = new Vector2(Screen.width, Screen.height) / 2;
        }
        cursorFrame = Time.frameCount;
        return Cursor;
    }

    /// <summary>Stick / d-pad to one of the four directions (y up = +1), zero inside the dead zone.</summary>
    public static Vector2Int Dir(Vector2 v)
    {
        if (v.magnitude < Deadzone) return Vector2Int.zero;
        return Mathf.Abs(v.x) >= Mathf.Abs(v.y) ? new Vector2Int(v.x > 0 ? 1 : -1, 0) : new Vector2Int(0, v.y > 0 ? 1 : -1);
    }

    /// <summary>One step when a direction is pushed, then again every RepeatRate after RepeatDelay while it is held.</summary>
    public struct Repeat
    {
        Vector2Int held;
        float next;

        public Vector2Int Step(Vector2Int dir, float now)
        {
            if (dir != held)
            {
                held = dir;
                next = now + RepeatDelay;
                return dir;
            }
            if (dir == Vector2Int.zero || now < next) return Vector2Int.zero;
            next = now + RepeatRate;
            return dir;
        }
    }

    /// <summary>The right trigger as the cue: how far it is pressed = power; letting go shoots. A trigger let go springs back
    /// through lower values for a few frames, so the shot takes the highest pull of the last Window seconds.</summary>
    public struct Trigger
    {
        public const float On = 0.12f, Window = 0.15f;
        float peak, peakAt;
        bool held, cancelled;

        /// <summary>Pulling (and not cancelled).</summary>
        public bool Held => held && !cancelled;

        /// <summary>v = the trigger now. Returns the power to show (0 when not pulling); fire = the power of the shot when it was
        /// let go this frame, else 0.</summary>
        public float Pull(float v, float now, out float fire)
        {
            fire = 0;
            if (v < On)
            {
                if (held && !cancelled) fire = peak;
                held = cancelled = false;
                peak = 0;
                return 0;
            }
            held = true;
            if (cancelled) return 0;
            if (v >= peak || now - peakAt > Window) { peak = v; peakAt = now; }
            return v;
        }

        /// <summary>B while pulling: no shot until the trigger is let go and pressed again.</summary>
        public void Cancel()
        {
            if (held) cancelled = true;
            peak = 0;
        }
    }

    /// <summary>The item to step to from <paramref name="from"/> going <paramref name="dir"/> (screen points): the nearest ahead,
    /// sideways distance counting double. -1 when nothing is that way.</summary>
    public static int Nearest(IReadOnlyList<Vector2> points, int from, Vector2 dir)
    {
        if (from < 0 || from >= points.Count) return -1;
        dir.Normalize();
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < points.Count; i++)
        {
            var d = points[i] - points[from];
            float along = Vector2.Dot(d, dir), across = Mathf.Abs(d.x * dir.y - d.y * dir.x);
            if (i == from || along <= 1e-3f) continue;
            float score = along + 2 * across;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    /// <summary>Button cap text (Xbox names), "—" = none. shortcut: Xbox letters on every pad, a PlayStation layout if asked.</summary>
    public static string Name(int button) => button switch
    {
        0 => "↑", 1 => "↓", 2 => "←", 3 => "→", 4 => "Y", 5 => "B", 6 => "A", 7 => "X",
        8 => "LS", 9 => "RS", 10 => "LB", 11 => "RB", 12 => "Start", 13 => "Select", _ => "—",
    };

    /// <summary>Settings > Comandi: the button pressed for an action waiting for one, -1 = none. B (back) and Start (pause)
    /// stay fixed; triggers and sticks are the shot, the aim and the camera.</summary>
    public static int Pressed()
    {
        if (Gamepad.current is not { } g) return -1;
        for (int b = 0; b <= (int)GamepadButton.Select; b++)
            if (b != (int)GamepadButton.East && b != (int)GamepadButton.Start && g[(GamepadButton)b].wasPressedThisFrame) return b;
        return -1;
    }
}
