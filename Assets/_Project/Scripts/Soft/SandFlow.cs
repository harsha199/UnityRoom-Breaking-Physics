using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// How fast sand runs out of a slit (spec §6.4). Granular flow through an opening doesn't depend on how high the sand
    /// stands above it (Beverloo's law); for a slot L long and w wide it is 0.58 × ρ × √g × L × w^1.5 kg/s.
    /// </summary>
    public static class SandFlow
    {
        /// <summary>Beverloo's discharge coefficient for a slot.</summary>
        public const float Coefficient = 0.58f;

        /// <summary>Dry sand's bulk density (kg/m³).</summary>
        public const float SandDensity = 1600f;

        /// <summary>kg/s out of a slot 'slitLength' long and 'slitWidth' wide (m).</summary>
        public static float SlotFlow(float slitLength, float slitWidth = 0.02f, float density = SandDensity)
        {
            float w = Mathf.Max(0f, slitWidth);
            return Coefficient * Mathf.Max(0f, density) * Mathf.Sqrt(Physics.gravity.magnitude) * Mathf.Max(0f, slitLength) * w * Mathf.Sqrt(w);
        }

        /// <summary>
        /// How much of 'sandKg', filling the bag 'fillHeight' up from its bottom, lies above a slit 'slitHeight' up: what can
        /// still run out of it (the rest stays below the slit).
        /// </summary>
        public static float PourableAbove(float sandKg, float fillHeight, float slitHeight)
            => fillHeight <= 0f ? 0f : Mathf.Max(0f, sandKg) * Mathf.Max(0f, 1f - slitHeight / fillHeight);
    }
}
