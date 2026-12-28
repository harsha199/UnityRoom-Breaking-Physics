using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Keeps a screen's content inside the part of the display that is not under a notch, a rounded corner or the home
    /// bar. Put it on the root RectTransform of a screen's content; it follows rotation.
    /// </summary>
    [AddComponentMenu("Rage Room/UI Safe Area")]
    public sealed class UiSafeArea : MonoBehaviour
    {
        Rect _lastSafe;
        int _lastWidth, _lastHeight;

        /// <summary>
        /// The anchors (0..1: x and y are the minimum corner, width and height the span) that make a RectTransform cover
        /// 'safe' on a screen of size 'screen'. An empty or non-overlapping safe area gives the whole screen; one bigger
        /// than the screen is clamped to it.
        /// </summary>
        public static Rect Fit(Rect screen, Rect safe)
        {
            if (screen.width <= 0f || screen.height <= 0f) return new Rect(0f, 0f, 1f, 1f);
            float xMin = Mathf.Max(safe.xMin, screen.xMin), xMax = Mathf.Min(safe.xMax, screen.xMax);
            float yMin = Mathf.Max(safe.yMin, screen.yMin), yMax = Mathf.Min(safe.yMax, screen.yMax);
            if (xMax - xMin <= 0f || yMax - yMin <= 0f) return new Rect(0f, 0f, 1f, 1f);
            float ax = (xMin - screen.xMin) / screen.width, ay = (yMin - screen.yMin) / screen.height;
            float bx = (xMax - screen.xMin) / screen.width, by = (yMax - screen.yMin) / screen.height;
            return new Rect(ax, ay, bx - ax, by - ay);
        }

        void Update()
        {
            Rect safe = Screen.safeArea;
            int width = Screen.width, height = Screen.height;
            if (safe == _lastSafe && width == _lastWidth && height == _lastHeight) return;
            _lastSafe = safe;
            _lastWidth = width;
            _lastHeight = height;
            var rect = GetComponent<RectTransform>();
            if (rect == null) return;
            Rect a = Fit(new Rect(0f, 0f, width, height), safe);
            rect.anchorMin = new Vector2(a.xMin, a.yMin);
            rect.anchorMax = new Vector2(a.xMax, a.yMax);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
