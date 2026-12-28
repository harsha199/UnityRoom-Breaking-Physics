using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Wet patches on the floor (spec §6.13): water from the cooler lowers friction, so things slide further through it.
    /// A patch is a flat disc: a contact counts as wet within its radius and within <see cref="Depth"/> of its height,
    /// so a puddle on the floor doesn't wet a table top above it.
    /// </summary>
    /// <remarks>
    /// Same thread rule as <see cref="PairFriction"/>: written on the main thread, read by contact modification. The
    /// arrays are fixed in size, so a read never sees them replaced.
    /// </remarks>
    public static class WetPatches
    {
        /// <summary>Wet friction as a share of dry friction.</summary>
        public const float WetScale = 0.35f;

        /// <summary>How far above or below a patch a contact still counts as in the water, metres.</summary>
        public const float Depth = 0.05f;

        /// <summary>Most patches at once; adding another replaces the oldest.</summary>
        public const int MaxPatches = 16;

        static readonly Vector3[] s_centres = new Vector3[MaxPatches];
        static readonly float[] s_radii = new float[MaxPatches];
        static readonly int[] s_ids = new int[MaxPatches];
        static int s_count, s_lastId;

        /// <summary>The number of patches.</summary>
        public static int Count => s_count;

        /// <summary>Adds a wet disc on the surface at <paramref name="centre"/>. Returns its id.</summary>
        public static int Add(Vector3 centre, float radius)
        {
            if (s_count == MaxPatches)
            {
                for (int i = 1; i < s_count; i++)
                {
                    s_centres[i - 1] = s_centres[i];
                    s_radii[i - 1] = s_radii[i];
                    s_ids[i - 1] = s_ids[i];
                }
                s_count--;
            }
            s_centres[s_count] = centre;
            s_radii[s_count] = Mathf.Max(0f, radius);
            s_ids[s_count] = ++s_lastId;
            s_count++;
            return s_lastId;
        }

        /// <summary>Grows or shrinks a patch, as a spreading puddle does.</summary>
        public static void SetRadius(int id, float radius)
        {
            for (int i = 0; i < s_count; i++)
                if (s_ids[i] == id)
                {
                    s_radii[i] = Mathf.Max(0f, radius);
                    return;
                }
        }

        /// <summary>The friction scale at a contact point: <see cref="WetScale"/> in a patch, 1 elsewhere.</summary>
        public static float FrictionScale(Vector3 point)
        {
            for (int i = 0; i < s_count; i++)
            {
                Vector3 d = point - s_centres[i];
                if (d.y > Depth || d.y < -Depth) continue;
                float r = s_radii[i];
                if (d.x * d.x + d.z * d.z <= r * r) return WetScale;
            }
            return 1f;
        }

        /// <summary>Dries everything.</summary>
        public static void Clear() => s_count = 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession() => Clear();
    }
}
