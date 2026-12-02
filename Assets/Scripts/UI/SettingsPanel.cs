using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Settings (Resources/UI/Settings.prefab, edited by hand): GameUI.ShowSettings reads and writes the values.
/// The sliders' range and steps are the Slider's own (the value used is its normalizedValue).</summary>
public class SettingsPanel : MonoBehaviour
{
    public RectTransform card;
    public Slider volume, music;
    [Tooltip("Percentuale accanto allo slider")] public Text volumeValue, musicValue;
    public Stepper sensitivity, language, touch, fullscreen, resolution;
    [Tooltip("Comandi: nascosto sul telefono")] public Button controls;
    public Button pads, back;
}

/// <summary>A setting changed with ‹ ›; the whole row is hidden where it doesn't apply (fullscreen and resolution on the phone).</summary>
[Serializable]
public class Stepper
{
    public GameObject row;
    public Button prev, next;
    public Text value;
}
