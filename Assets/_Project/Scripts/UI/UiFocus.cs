using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>
    /// Keyboard and controller navigation for one screen: arrows, WASD (only while a menu is open, which is when
    /// this is enabled), the d-pad, Tab and Shift+Tab; Enter, Space or gamepad south press the focused button; Esc
    /// or gamepad east go back. A touch or mouse move hides the focus ring and a key brings it back, so a phone
    /// never shows a ring and a keyboard player always does. Every button it holds is also tappable on its own:
    /// this only adds a second way in.
    /// </summary>
    [AddComponentMenu("Rage Room/UI Focus")]
    public sealed class UiFocus : MonoBehaviour
    {
        sealed class Node
        {
            public GameObject target;
            public Action<bool> onFocus;
        }

        readonly UiFocusGraph _graph = new UiFocusGraph();
        readonly List<Node> _nodes = new List<Node>();

        /// <summary>The focused node, or -1.</summary>
        public int Current { get; private set; } = -1;

        /// <summary>False after a touch or mouse move; true after a key or d-pad press.</summary>
        public bool RingVisible { get; private set; }

        /// <summary>Esc or gamepad east.</summary>
        public event Action Back;

        /// <summary>The focus moved: (old id, new id).</summary>
        public event Action<int, int> FocusChanged;

        /// <summary>Adds a button. 'target' needs an IPointerClickHandler; 'onFocus' is told when it gains or loses focus.</summary>
        public int Register(Rect rect, GameObject target, Action<bool> onFocus = null)
        {
            _nodes.Add(new Node { target = target, onFocus = onFocus });
            return _graph.Add(rect);
        }

        public void SetRect(int id, Rect rect) => _graph.SetRect(id, rect);

        public void SetEnabled(int id, bool enabled)
        {
            _graph.SetEnabled(id, enabled);
            if (!enabled && Current == id) Focus(-1);
        }

        /// <summary>Forget every button (a screen being rebuilt).</summary>
        public void Clear()
        {
            Focus(-1);
            _graph.Clear();
            _nodes.Clear();
        }

        /// <summary>True when every enabled button can be reached with the arrow keys.</summary>
        public bool IsReachableByKeyboard() => _graph.AllReachable(out _);

        public void Focus(int id)
        {
            if (id >= _nodes.Count) id = -1;
            if (id == Current) return;
            int old = Current;
            Current = id;
            if (old >= 0 && old < _nodes.Count) _nodes[old].onFocus?.Invoke(false);
            if (id >= 0) _nodes[id].onFocus?.Invoke(true);
            FocusChanged?.Invoke(old, id);
        }

        void OnDisable()
        {
            Focus(-1);
        }

        void Update()
        {
            if (TouchedOrMoved()) RingVisible = false;
            Keyboard keyboard = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (keyboard != null) ReadKeyboard(keyboard);
            if (pad != null) ReadPad(pad);
        }

        static bool TouchedOrMoved()
        {
            // the home screen has no player to turn touch on, and reading touches while it is off throws
            if (UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.enabled && UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches.Count > 0) return true;
            Mouse mouse = Mouse.current;
            return mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.delta.ReadValue().sqrMagnitude > 0.25f);
        }

        void ReadKeyboard(Keyboard k)
        {
            if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) Step(UiDir.Up);
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) Step(UiDir.Down);
            if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) Step(UiDir.Left);
            if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) Step(UiDir.Right);
            if (k.tabKey.wasPressedThisFrame) Cycle(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed ? -1 : 1);
            if (k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) Activate();
            if (k.escapeKey.wasPressedThisFrame) Back?.Invoke();
        }

        void ReadPad(Gamepad p)
        {
            if (p.dpad.up.wasPressedThisFrame) Step(UiDir.Up);
            if (p.dpad.down.wasPressedThisFrame) Step(UiDir.Down);
            if (p.dpad.left.wasPressedThisFrame) Step(UiDir.Left);
            if (p.dpad.right.wasPressedThisFrame) Step(UiDir.Right);
            if (p.buttonSouth.wasPressedThisFrame) Activate();
            if (p.buttonEast.wasPressedThisFrame) Back?.Invoke();
        }

        void Step(UiDir dir)
        {
            RingVisible = true;
            if (Current < 0) { Focus(_graph.First()); return; }
            int next = _graph.Move(Current, dir);
            if (next >= 0) Focus(next);
        }

        /// <summary>Tab order is the order buttons were added, skipping disabled ones, wrapping at the ends.</summary>
        void Cycle(int step)
        {
            RingVisible = true;
            int n = _nodes.Count;
            if (n == 0) return;
            int i = Current;
            for (int tries = 0; tries < n; tries++)
            {
                i = i < 0 ? (step > 0 ? 0 : n - 1) : (i + step + n) % n;
                if (_graph.IsEnabled(i)) { Focus(i); return; }
            }
        }

        void Activate()
        {
            if (Current < 0 || Current >= _nodes.Count) return;
            GameObject target = _nodes[Current].target;
            if (target == null) return;
            IPointerClickHandler click = target.GetComponent<IPointerClickHandler>();
            if (click != null) click.OnPointerClick(new PointerEventData(EventSystem.current));
        }
    }
}
