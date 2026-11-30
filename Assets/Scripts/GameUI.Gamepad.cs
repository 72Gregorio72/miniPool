using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Gamepad in the menus. Panels made of uGUI buttons (pause, settings, results, lobby, lists...) use uGUI's own navigation
// (InputSystemUIInputModule: d-pad / stick move, A submits): here a button gets selected as soon as the pad drives, the one
// nearest to the last selected (a page rebuilt after a change keeps its place). The pages with 3D items (home, map, levels,
// skins, cues) step with GamepadInput.Step in Update instead, so nothing is selected there.
public partial class GameUI
{
    Vector2 lastSelected = new(float.NaN, 0); // screen point of the last selected button
    static readonly Selectable[] selectables = new Selectable[256];

    bool OwnNav => screen is Page.Home or Page.Intro or Page.Worlds or Page.Levels or Page.Skins or Page.Cues or Page.Pads or Page.Editor;

    void UpdatePad()
    {
        GamepadInput.Update();
        var es = EventSystem.current;
        if (!es || screen == Page.Editor) return;
        var sel = es.currentSelectedGameObject;
        bool valid = sel && sel.activeInHierarchy && sel.TryGetComponent<Selectable>(out var s) && s.IsInteractable();
        bool waitPad = rebinding != null && rebindPad;
        if (valid && !GamepadInput.Claimed && !OwnNav && !waitPad) { lastSelected = ScreenOf(sel.transform); return; }
        if (!GamepadInput.Active) return;
        if (GamepadInput.Claimed || OwnNav || waitPad) // a match, a 3D page, waiting for a pad button: A must not press a leftover button
        {
            if (sel) es.SetSelectedGameObject(null);
            return;
        }
        var best = Pick();
        if (best) es.SetSelectedGameObject(best.gameObject);
    }

    // the button to select: nearest to the last one, else the top left one (text fields only by moving onto them)
    Selectable Pick()
    {
        Selectable best = null;
        float bestScore = float.MaxValue;
        int n = Selectable.AllSelectablesNoAlloc(selectables);
        for (int i = 0; i < n; i++)
        {
            var s = selectables[i];
            if (!s || !s.IsInteractable() || s.navigation.mode == Navigation.Mode.None || s is InputField) continue;
            var p = ScreenOf(s.transform);
            if (p.x < 0 || p.y < 0 || p.x > Screen.width || p.y > Screen.height) continue;
            float score = float.IsNaN(lastSelected.x) ? -p.y * 4 + p.x : (p - lastSelected).sqrMagnitude;
            if (score < bestScore) { bestScore = score; best = s; }
        }
        Array.Clear(selectables, 0, n);
        return best;
    }

    static Vector2 ScreenOf(Transform t)
    {
        var c = t.GetComponentInParent<Canvas>();
        var cam = c && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.rootCanvas.worldCamera : null;
        return RectTransformUtility.WorldToScreenPoint(cam, t.position);
    }

    // a slider row (SliderRow) for the pad: selectable going up / down, left / right move it by 5%; the knob grows while selected
    static void PadSlider(GameObject hit, RectTransform knob, Func<float> get, Action<float> set)
    {
        var sel = hit.AddComponent<Selectable>();
        sel.transition = Selectable.Transition.None;
        sel.navigation = new Navigation { mode = Navigation.Mode.Vertical };
        var trigger = hit.GetComponent<EventTrigger>() ?? hit.AddComponent<EventTrigger>();
        void Add(EventTriggerType type, Action<BaseEventData> a)
        {
            var e = new EventTrigger.Entry { eventID = type };
            e.callback.AddListener(d => a(d));
            trigger.triggers.Add(e);
        }
        Add(EventTriggerType.Move, d =>
        {
            if (d is not AxisEventData m || m.moveDir is not (MoveDirection.Left or MoveDirection.Right)) return;
            set(Mathf.Clamp01(Mathf.Round(get() * 20 + (m.moveDir == MoveDirection.Right ? 1 : -1)) / 20));
            Sfx.Play(Sfx.Kind.Click, 1);
        });
        Add(EventTriggerType.Select, _ => knob.localScale = Vector3.one * 1.25f);
        Add(EventTriggerType.Deselect, _ => knob.localScale = Vector3.one);
    }

    // the 3D items of a menu page as screen points, for the up / down step (GamepadInput.Nearest); keys in the same order
    int PadStep(Dictionary<int, Transform> items, int current, Vector2Int dir)
    {
        if (dir == Vector2Int.zero) return current;
        var keys = new List<int>();
        var points = new List<Vector2>();
        foreach (var (k, t) in items)
        {
            if (!t) continue;
            keys.Add(k);
            points.Add(cam.WorldToScreenPoint(t.position));
        }
        int i = GamepadInput.Nearest(points, keys.IndexOf(current), dir);
        return i < 0 ? current : keys[i];
    }
}
