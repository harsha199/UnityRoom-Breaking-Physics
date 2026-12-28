using UnityEngine;

namespace RageRoom
{
    /// <summary>The easing curves the UI uses.</summary>
    public enum UiEase { Linear, OutCubic, InOutCubic, OutBack }

    /// <summary>Easing maths for UI motion. t is clamped to 0..1; every curve starts at 0 and ends at 1.</summary>
    public static class UiTween
    {
        const float BackOvershoot = 1.70158f;

        public static float Ease(UiEase ease, float t)
        {
            if (float.IsNaN(t)) t = 0f;
            t = Mathf.Clamp01(t);
            switch (ease)
            {
                case UiEase.OutCubic:
                {
                    float u = 1f - t;
                    return 1f - u * u * u;
                }
                case UiEase.InOutCubic:
                {
                    if (t < 0.5f) return 4f * t * t * t;
                    float u = -2f * t + 2f;
                    return 1f - u * u * u * 0.5f;
                }
                case UiEase.OutBack:
                {
                    float u = t - 1f;
                    return 1f + (BackOvershoot + 1f) * u * u * u + BackOvershoot * u * u;
                }
                default:
                    return t;
            }
        }
    }
}
