using UnityEditor;
using UnityEngine.InputSystem;

// Unity Remote: the phone's touches reach the game even when Unity / the Game view is not focused
// (by default the Input System drops pointer input in Play mode without Game view focus).
[InitializeOnLoad]
static class RemoteInput
{
    static RemoteInput()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s != PlayModeStateChange.EnteredPlayMode || EditorSettings.unityRemoteDevice == "None") return;
            // in-memory settings only (no asset written): also mouse/keyboard reach the game while Remote is on
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        };
    }
}
