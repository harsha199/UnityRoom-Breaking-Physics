using UnityEngine;

namespace RageRoom
{
    /// <summary>The angles of a hand's fingers right now: 15 curls (degrees) and 5 spreads. One instance is reused, so blending allocates nothing.</summary>
    public sealed class FingerAngles
    {
        public const int Fingers = 5;
        public const int JointsPerFinger = 3;
        public const int CurlCount = Fingers * JointsPerFinger;

        /// <summary>Thumb, index, middle, ring, pinky; three joints each (the thumb's third is always 0).</summary>
        public readonly float[] curl = new float[CurlCount];
        /// <summary>Thumb, index, middle, ring, pinky: sideways at the base joint.</summary>
        public readonly float[] spread = new float[Fingers];

        public void CopyFrom(FingerAngles other)
        {
            for (int i = 0; i < CurlCount; i++) curl[i] = other.curl[i];
            for (int i = 0; i < Fingers; i++) spread[i] = other.spread[i];
        }

        public void SetRelaxed() => GripPose.FillRelaxed(this);

        /// <summary>Eases from one set of angles to another (smoothstep): t = 0 gives 'from', t = 1 exactly 'to'.</summary>
        public static void Blend(FingerAngles from, float[] toCurl, float[] toSpread, float t, FingerAngles into)
        {
            t = Mathf.Clamp01(t);
            float e = t * t * (3f - 2f * t);
            bool done = t >= 1f;
            for (int i = 0; i < CurlCount; i++) into.curl[i] = done ? toCurl[i] : Mathf.Lerp(from.curl[i], toCurl[i], e);
            for (int i = 0; i < Fingers; i++) into.spread[i] = done ? toSpread[i] : Mathf.Lerp(from.spread[i], toSpread[i], e);
        }
    }

    /// <summary>
    /// One way of holding something, as numbers: how far each finger joint is curled and how wide each finger is spread
    /// (degrees, inside the hand's anatomical limits). The numbers are measured offline against the weapon's own model
    /// (Data/Hands/grips.json) so each finger touches the handle, so they can be adjusted without touching code.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Grip Pose", fileName = "GripPose")]
    public class GripPose : ScriptableObject
    {
        public GripKind kind;
        [Tooltip("Thumb, index, middle, ring, pinky; three joints each (the thumb's third is unused).")]
        public float[] curl = new float[FingerAngles.CurlCount];
        [Tooltip("Thumb, index, middle, ring, pinky.")]
        public float[] spread = new float[FingerAngles.Fingers];

        static readonly float[] s_relaxedCurl =
        {
            10f, 14f, 0f,    // thumb
            18f, 24f, 12f,   // index
            20f, 28f, 14f,   // middle
            23f, 30f, 16f,   // ring
            26f, 32f, 18f,   // pinky
        };

        static readonly float[] s_relaxedSpread = { 0f, 3f, 0f, -2f, -6f };
        static FingerAngles s_relaxedAngles;

        /// <summary>The relaxed hand as angles. Shared: read it, never write it.</summary>
        public static FingerAngles Relaxed
        {
            get
            {
                if (s_relaxedAngles == null)
                {
                    s_relaxedAngles = new FingerAngles();
                    FillRelaxed(s_relaxedAngles);
                }
                return s_relaxedAngles;
            }
        }

        /// <summary>The empty, relaxed hand every grip is blended from and released to.</summary>
        public static void FillRelaxed(FingerAngles into)
        {
            for (int i = 0; i < FingerAngles.CurlCount; i++) into.curl[i] = s_relaxedCurl[i];
            for (int i = 0; i < FingerAngles.Fingers; i++) into.spread[i] = s_relaxedSpread[i];
        }

        /// <summary>The pose at time t (0..1) of a grip closing from the relaxed hand: 0 is the relaxed hand, 1 exactly this pose.</summary>
        public void Evaluate(float t, FingerAngles into)
        {
            FingerAngles.Blend(Relaxed, curl, spread, t, into);
        }

        /// <summary>True when the arrays have the right sizes (a hand-edited asset can be wrong).</summary>
        public bool IsWellFormed => curl != null && spread != null && curl.Length == FingerAngles.CurlCount && spread.Length == FingerAngles.Fingers;
    }
}
