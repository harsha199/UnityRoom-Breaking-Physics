using System;
using System.Collections.Generic;

namespace RageRoom
{
    /// <summary>
    /// The screens that are open, one on top. Push hides the screen below and shows the new one; Back walks down
    /// again, and the last Back raises <see cref="Emptied"/> (the pause menu uses that to resume the game).
    /// Only the top screen is ever visible.
    /// </summary>
    public sealed class UiScreenStack
    {
        readonly List<UiScreen> _screens = new List<UiScreen>();

        /// <summary>Raised when the last screen has been popped.</summary>
        public event Action Emptied;

        public int Count => _screens.Count;

        public UiScreen Top => _screens.Count > 0 ? _screens[_screens.Count - 1] : null;

        public void Push(UiScreen screen)
        {
            if (screen == null) return;
            UiScreen below = Top;
            if (below == screen) return;
            if (below != null) below.Hide();
            _screens.Add(screen);
            screen.Show();
        }

        /// <summary>Hide the top screen and show the one below it. Raises Emptied when none is left.</summary>
        public void Pop()
        {
            if (_screens.Count == 0) return;
            UiScreen top = _screens[_screens.Count - 1];
            _screens.RemoveAt(_screens.Count - 1);
            top.Hide();
            if (_screens.Count > 0) _screens[_screens.Count - 1].Show();
            else Emptied?.Invoke();
        }

        /// <summary>Esc, the phone's back gesture or gamepad east.</summary>
        public void Back() => Pop();

        /// <summary>Make the Esc/gamepad-east of a focus handler walk this stack down.</summary>
        public void Bind(UiFocus focus)
        {
            if (focus != null) focus.Back += Back;
        }

        /// <summary>Pop everything without animation callbacks being awaited (used when leaving for another scene).</summary>
        public void Clear()
        {
            while (_screens.Count > 0)
            {
                _screens[_screens.Count - 1].Hide();
                _screens.RemoveAt(_screens.Count - 1);
            }
        }
    }
}
