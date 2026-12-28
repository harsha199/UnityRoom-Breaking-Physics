using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;

namespace RageRoom
{
    /// <summary>
    /// On a phone, Unity's App UI package (it comes with the AI tools) switches enhanced touch on so early that the Input
    /// System then clears its own touch state while still listening for screens. The screen that appears afterwards gets
    /// no fingers ("'InputUpdateType.None' is not a valid update mask"), and walking and looking read nothing. Switching
    /// it on once more, after that clearing, sets the state up properly. It is never switched off again.
    /// </summary>
    public static class TouchSetup
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AtStart()
        {
            if (Application.isMobilePlatform) Apply();
        }

        public static void Apply() => EnhancedTouchSupport.Enable();
    }
}
