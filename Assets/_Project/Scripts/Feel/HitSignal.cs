using UnityEngine;

namespace RageRoom
{
    /// <summary>The strongest hit of one frame, for everything that answers a hit (ImpactFeel.Felt).</summary>
    public struct HitSignal
    {
        public Vector3 point, normal;
        /// <summary>Strength as felt, 0..1: a break is 0.7 or more.</summary>
        public float impulse, strength, sharpness;
        public HitTier tier;
        public bool broke, shattered, thrown;
        /// <summary>Null for a thrown thing.</summary>
        public MeleeWeapon weapon;
        /// <summary>Null for a wall.</summary>
        public Breakable breakable;
    }
}
