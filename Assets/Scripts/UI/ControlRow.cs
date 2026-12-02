using UnityEngine;
using UnityEngine.UI;

/// <summary>One action of the Comandi page: its name, the keyboard key and the gamepad button (each button's first Text is its label).</summary>
public class ControlRow : MonoBehaviour
{
    public Text label;
    public Button key, pad;
}
