using UnityEngine;
using UnityEngine.Rendering;

namespace RageRoom
{
    /// <summary>
    /// The phone builds are development builds, for the on-screen readout. That also brings Unity's pop-up console, which
    /// covered the menu's Settings and Credits, and the render pipeline's debug menu, which turns touch support on a
    /// second time ("Already added touchscreen"). Both are switched off on a phone; DebugHud still shows the last error.
    /// </summary>
    public static class QuietDevBuild
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Apply()
        {
            if (!Application.isMobilePlatform) return;
            Debug.developerConsoleEnabled = false;
            DebugManager.instance.enableRuntimeUI = false;
        }
    }
}
