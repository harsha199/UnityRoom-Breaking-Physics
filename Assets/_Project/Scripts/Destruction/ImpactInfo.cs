using UnityEngine;

namespace RageRoom
{
    public enum ImpactSource
    {
        /// <summary>A swung weapon.</summary>
        Tool,
        /// <summary>A fall, a thrown object, flying debris: anything the physics engine resolved.</summary>
        Environment,
        /// <summary>Your own code (explosions, scripted events).</summary>
        Script
    }

    /// <summary>Everything a Breakable needs to know about one hit.</summary>
    public struct ImpactInfo
    {
        /// <summary>World-space contact point.</summary>
        public Vector3 point;

        /// <summary>Surface normal at the contact, pointing OUT of the object that was hit.</summary>
        public Vector3 normal;

        /// <summary>Impulse (Ns) to apply to the hit object. Zero when the physics engine already applied it.</summary>
        public Vector3 impulse;

        /// <summary>Impulse magnitude (Ns) used for damage, already scaled for surface hardness.</summary>
        public float damageImpulse;

        /// <summary>
        /// How much harder than <see cref="damageImpulse"/> the blow loads the glue: brittle things break at the peak
        /// force, so a fast, light hit counts for more per N·s (spec §6.13, ImpactPhysics.FractureImpulse).
        /// 0 means 1. Sounds, haptics and old-style breakables read the blow itself.
        /// </summary>
        public float peakFactor;

        /// <summary>The impulse the glue takes: the blow times its peak-force factor.</summary>
        public float GlueImpulse => Mathf.Abs(damageImpulse) * (peakFactor > 0f ? peakFactor : 1f);

        /// <summary>Closing speed (m/s) of a fall, throw or flying object. Zero for weapon strikes.</summary>
        public float approachSpeed;

        public ImpactSource source;

        /// <summary>Radius (m) of the contact patch: 0 for a point (a hammer's corner), larger for a flat face (a pan).</summary>
        public float contactRadius;

        /// <summary>The weapon that struck, if any.</summary>
        public MeleeWeapon weapon;
    }
}
