using UnityEngine;

namespace RageRoom
{
    public enum HitTier { Tap, Solid, Smash }

    /// <summary>How hard a hit was, 0 to 1, and which of three tiers that is. Vibration, sound and shake all read this.</summary>
    public static class HitStrength
    {
        /// <summary>Solid starts here; a smash is above the second. Under Touch the weapon only brushed something.</summary>
        public const float SolidFrom = 0.3f, SmashAbove = 0.7f, Touch = 0.02f;
        /// <summary>The sledgehammer's full swing (N·s), and how much it counts in every weapon's expected impulse.</summary>
        public const float HeaviestImpulse = 61f, HeaviestShare = 0.25f;

        /// <summary>Mostly the weapon's own full swing, partly the heaviest, so a light weapon can still smash but a knife stays a knife.</summary>
        public static float Expected(float ownFullImpulse)
            => ownFullImpulse <= 0f ? 0f : Mathf.Pow(ownFullImpulse, 1f - HeaviestShare) * Mathf.Pow(HeaviestImpulse, HeaviestShare);

        /// <summary>Impulse over expected, held to the swing's wind-up (an object struck close to the hand is not a smash), then boosted.</summary>
        public static float Of(float impulse, float expected, float power = 1f, float boost = 1f)
            => expected <= 0f ? 0f : Mathf.Clamp01(Mathf.Min(impulse / expected, power) * boost);

        public static float WithBreak(float strength, bool broke) => broke ? SmashAbove + (1f - SmashAbove) * Mathf.Clamp01(strength) : strength;

        public static HitTier TierOf(float strength, bool broke)
            => broke || strength > SmashAbove ? HitTier.Smash : strength >= SolidFrom ? HitTier.Solid : HitTier.Tap;
    }
}
