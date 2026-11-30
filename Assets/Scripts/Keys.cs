using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>Game hotkeys the player can rebind (Impostazioni > Comandi), saved in PlayerPrefs: a key and a gamepad button per
/// action. Mouse buttons, Esc, free-flight WASD, the level editor's keys and the pad's sticks, triggers, B and Start stay fixed.</summary>
public static class Keys
{
    public enum Act { Undo, AimLeft, AimRight, CueUp, CueDown, TopView, LookBack, FreeFly, Restart, Menu, Next, Outline, Back }

    static readonly Key[] Defaults = { Key.Backspace, Key.LeftArrow, Key.RightArrow, Key.W, Key.S, Key.T, Key.Q, Key.F, Key.R, Key.M, Key.N, Key.F8, Key.B };
    // GamepadButton values, -1 = none: X undo, d-pad fine aim, RB / LB cue, Y top view, RS camera back, LS free flight, Select restart
    static readonly int[] PadDefaults = { 7, 2, 3, 11, 10, 4, 9, 8, 13, -1, -1, -1, -1 };

    /// <summary>Settings page: the name of each action (Italian, translated by Lang).</summary>
    public static readonly string[] Names =
    {
        "Annulla tiro", "Mira a sinistra", "Mira a destra", "Alza stecca", "Abbassa stecca", "Vista dall'alto",
        "Camera dietro la mira", "Volo libero", "Ricomincia", "Menu", "Livello dopo", "Contorni", "Checkpoint precedente",
    };

    public static Key Get(Act a) => (Key)PlayerPrefs.GetInt("MiniPool.key." + a, (int)Defaults[(int)a]);

    public static void Set(Act a, Key k)
    {
        PlayerPrefs.SetInt("MiniPool.key." + a, (int)k);
        PlayerPrefs.Save();
    }

    /// <summary>The action's gamepad button (a GamepadButton), -1 = none.</summary>
    public static int GetPad(Act a) => PlayerPrefs.GetInt("MiniPool.pad." + a, PadDefaults[(int)a]);

    public static void SetPad(Act a, int button)
    {
        PlayerPrefs.SetInt("MiniPool.pad." + a, button);
        PlayerPrefs.Save();
    }

    /// <summary>No action uses this pad button (the d-pad up / down zoom only when free).</summary>
    public static bool PadFree(int button)
    {
        foreach (Act a in System.Enum.GetValues(typeof(Act)))
            if (GetPad(a) == button) return false;
        return true;
    }

    /// <summary>Gives <paramref name="a"/> the key / button <paramref name="value"/>; the action that had it gets a's old one
    /// (one already used swaps). get / set = the keyboard or the pad bindings.</summary>
    public static void Bind(Act a, int value, System.Func<Act, int> get, System.Action<Act, int> set)
    {
        int old = get(a);
        foreach (Act o in System.Enum.GetValues(typeof(Act)))
            if (o != a && get(o) == value) set(o, old);
        set(a, value);
    }

    public static void Reset()
    {
        foreach (Act a in System.Enum.GetValues(typeof(Act)))
        {
            PlayerPrefs.DeleteKey("MiniPool.key." + a);
            PlayerPrefs.DeleteKey("MiniPool.pad." + a);
        }
        PlayerPrefs.Save();
    }

    static UnityEngine.InputSystem.Controls.ButtonControl Pad(Act a) => GetPad(a) is var b && b >= 0 && Gamepad.current is { } g ? g[(GamepadButton)b] : null;

    public static bool Down(Act a) => (Keyboard.current is { } kb && kb[Get(a)].wasPressedThisFrame) || (Pad(a)?.wasPressedThisFrame ?? false);
    public static bool Held(Act a) => (Keyboard.current is { } kb && kb[Get(a)].isPressed) || (Pad(a)?.isPressed ?? false);

    /// <summary>Key cap text for the hints and the settings ("Backspace", "T", ...); the pad button while the pad drives.</summary>
    public static string Name(Act a) => GamepadInput.Active ? GamepadInput.Name(GetPad(a)) : KeyName(a);

    public static string KeyName(Act a)
    {
        var k = Get(a);
        var shown = Keyboard.current?[k].displayName;
        return string.IsNullOrEmpty(shown) ? k.ToString() : shown.ToUpperInvariant();
    }
}
