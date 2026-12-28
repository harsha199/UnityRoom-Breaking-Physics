using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// How the kit chooses what to play for a hit (spec §6.9): which of a sound's light, medium or heavy recordings fits
    /// how hard the blow was, how loud, how pitched, which side of a contact is heard, and what the room does to it with
    /// distance. Pure arithmetic, so each choice is tested without playing anything.
    /// </summary>
    public static class SoundChoice
    {
        /// <summary>The three strengths a hit or a break is recorded at.</summary>
        public enum Layer { Light, Medium, Heavy }

        /// <summary>How a contact moves: rolling (turning without slipping), sliding, or neither.</summary>
        public enum ContactMotion { None, Rolling, Sliding }

        /// <summary>Each layer's band reaches this far (fraction) either side of its threshold; inside the overlap either layer can play.</summary>
        public const float OverlapFraction = 0.15f;

        /// <summary>The recording's pitch follows size as the square root of the size ratio, kept within this fraction.</summary>
        public const float MaxSizePitch = 0.25f, PitchJitter = 0.04f;

        /// <summary>From this mass up a landing carries a thud.</summary>
        public const float HeavyThudMass = 5f;

        /// <summary>Distances (m) between which the room's low-pass and reverb change.</summary>
        public const float NearDistance = 1f, FarDistance = 15f;
        public const float NearCutoff = 22000f, FarCutoff = 5000f, NearReverb = 0.1f, FarReverb = 0.8f;

        /// <summary>A sound is dropped when its loudness divided by its distance falls below this.</summary>
        public const float AudibleFloor = 0.01f;

        /// <summary>
        /// The layer for a blow of 'impulse' N·s: Light below 'mediumAt', Medium from there to 'heavyAt', Heavy above. Each
        /// threshold has a band 15% either side where the two layers overlap: inside it the upper layer plays with a chance
        /// that rises from 0 to 1 across the band, and 'random01' (0 up to 1) is the draw (the upper layer plays when it is
        /// below the chance).
        /// </summary>
        public static Layer PickLayer(float impulse, float mediumAt, float heavyAt, float random01)
        {
            if (BandChoice(impulse, heavyAt, random01)) return Layer.Heavy;
            return BandChoice(impulse, mediumAt, random01) ? Layer.Medium : Layer.Light;
        }

        // True when 'impulse' is in the upper layer of the threshold's overlap band (or above it).
        static bool BandChoice(float impulse, float threshold, float random01)
        {
            float low = threshold * (1f - OverlapFraction), high = threshold * (1f + OverlapFraction);
            if (impulse >= high) return true;
            if (impulse < low) return false;
            float chance = (impulse - low) / (high - low);
            return random01 < chance;
        }

        /// <summary>Volume for a blow: 1 at the sound's loud impulse, falling by 0.5 for each tenfold weaker, 0 at a hundredth.</summary>
        public static float Volume(float impulse, float loudImpulse)
        {
            if (!(impulse > 0f) || !(loudImpulse > 0f)) return 0f;
            return Mathf.Clamp01(1f + 0.5f * Mathf.Log10(impulse / loudImpulse));
        }

        /// <summary>
        /// Pitch for a piece of this size (m): the reference size's recording at 1, a smaller piece higher by the square root
        /// of the ratio (a 5 cm shard rings higher than a 30 cm bottle), within ±25%, then up to ±4% either way at random
        /// ('random01' 0 to 1) so no two pieces sound alike. Never beyond ±29% in all.
        /// </summary>
        public static float SizePitch(float size, float referenceSize, float random01)
        {
            float ratio = size > 1e-4f && referenceSize > 1e-4f ? Mathf.Sqrt(referenceSize / size) : 1f;
            ratio = Mathf.Clamp(ratio, 1f - MaxSizePitch, 1f + MaxSizePitch);
            return ratio + PitchJitter * (2f * Mathf.Clamp01(random01) - 1f);
        }

        /// <summary>True for something heavy enough (5 kg) to land with a thud.</summary>
        public static bool HeavyThud(float mass) => mass >= HeavyThudMass;

        /// <summary>
        /// How loud each side of a contact is heard: each gets its share of the two hardnesses, scaled so the louder side is
        /// 1 (steel on rubber: the steel rings, the rubber barely sounds).
        /// </summary>
        public static void SurfaceMix(float objectHardness, float surfaceHardness, out float objectGain, out float surfaceGain)
        {
            float o = Mathf.Max(0f, objectHardness), s = Mathf.Max(0f, surfaceHardness);
            float loudest = Mathf.Max(o, s);
            if (loudest <= 1e-6f) { objectGain = surfaceGain = 1f; return; }
            objectGain = o / loudest;
            surfaceGain = s / loudest;
        }

        /// <summary>
        /// Rolling when the contact point barely slips (&lt; 0.05 m/s) while the body turns (&gt; 0.05 m/s at the contact),
        /// Sliding when it slips faster than 0.2 m/s, otherwise neither (resting, or in between).
        /// </summary>
        public static ContactMotion Classify(float slipSpeed, float spinSpeedAtContact)
        {
            if (slipSpeed > 0.2f) return ContactMotion.Sliding;
            if (slipSpeed < 0.05f && spinSpeedAtContact > 0.05f) return ContactMotion.Rolling;
            return ContactMotion.None;
        }

        static float DistanceFraction(float distance)
        {
            float d = Mathf.Clamp(distance, NearDistance, FarDistance);
            return Mathf.Log(d / NearDistance) / Mathf.Log(FarDistance / NearDistance);
        }

        /// <summary>The cutoff (Hz) of the distance filter: 22,000 at 1 m or nearer, 5,000 at 15 m or further, log-linear between.</summary>
        public static float LowPassCutoff(float distance)
            => Mathf.Exp(Mathf.Lerp(Mathf.Log(NearCutoff), Mathf.Log(FarCutoff), DistanceFraction(distance)));

        /// <summary>How much of the room's reverb is heard: 0.1 at 1 m or nearer rising to 0.8 at 15 m or further.</summary>
        public static float ReverbMix(float distance) => Mathf.Lerp(NearReverb, FarReverb, DistanceFraction(distance));

        /// <summary>True if the sound would still be heard: its loudness over its distance (nearer than 1 m counts as 1 m) is at least 0.01.</summary>
        public static bool Audible(float loudness, float distance) => loudness / Mathf.Max(distance, 1f) >= AudibleFloor;
    }
}
