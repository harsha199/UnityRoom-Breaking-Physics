using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>F12 saves a screenshot as PhotoTour/shot_&lt;date_time&gt;.png (next to Assets in the Editor). For comparing looks.</summary>
    public sealed class PhotoKey : MonoBehaviour
    {
        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f12Key.wasPressedThisFrame) return;
#if UNITY_EDITOR
            System.IO.Directory.CreateDirectory("PhotoTour"); // Unity does not make the folder
#endif
            ScreenCapture.CaptureScreenshot("PhotoTour/shot_" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + ".png");
        }
    }
}
