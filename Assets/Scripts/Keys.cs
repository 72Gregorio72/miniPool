using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Game hotkeys the player can rebind (Impostazioni > Comandi), saved in PlayerPrefs. Mouse buttons, Esc, free-flight
/// WASD and the level editor's keys stay fixed.</summary>
public static class Keys
{
    public enum Act { Undo, AimLeft, AimRight, CueUp, CueDown, TopView, LookBack, FreeFly, Restart, Menu, Next, Outline, Back }

    static readonly Key[] Defaults = { Key.Backspace, Key.LeftArrow, Key.RightArrow, Key.W, Key.S, Key.T, Key.Q, Key.F, Key.R, Key.M, Key.N, Key.F8, Key.B };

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

    public static void Reset()
    {
        foreach (Act a in System.Enum.GetValues(typeof(Act))) PlayerPrefs.DeleteKey("MiniPool.key." + a);
        PlayerPrefs.Save();
    }

    public static bool Down(Act a) => Keyboard.current is { } kb && kb[Get(a)].wasPressedThisFrame;
    public static bool Held(Act a) => Keyboard.current is { } kb && kb[Get(a)].isPressed;

    /// <summary>Key cap text for the hints and the settings ("Backspace", "T", ...).</summary>
    public static string Name(Act a)
    {
        var k = Get(a);
        var shown = Keyboard.current?[k].displayName;
        return string.IsNullOrEmpty(shown) ? k.ToString() : shown.ToUpperInvariant();
    }
}
