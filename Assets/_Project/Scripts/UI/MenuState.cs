using System;
using System.Collections.Generic;

namespace RageRoom
{
    /// <summary>
    /// Which full-screen menus are open right now (the weapon menu, the pause menu). The HUD hides while any is open,
    /// so a menu never draws on top of the tutorial banner, the damage bill or the touch buttons.
    /// </summary>
    public static class MenuState
    {
        static readonly HashSet<object> s_open = new HashSet<object>();

        /// <summary>Raised whenever a menu opens or closes.</summary>
        public static event Action Changed;

        public static bool AnyOpen => s_open.Count > 0;

        /// <summary>This menu is open (twice is the same as once).</summary>
        public static void Push(object menu)
        {
            if (menu != null && s_open.Add(menu)) Changed?.Invoke();
        }

        /// <summary>This menu closed.</summary>
        public static void Pop(object menu)
        {
            if (menu != null && s_open.Remove(menu)) Changed?.Invoke();
        }

        /// <summary>Forget every menu (a new scene).</summary>
        public static void Clear()
        {
            if (s_open.Count == 0) return;
            s_open.Clear();
            Changed?.Invoke();
        }
    }
}
