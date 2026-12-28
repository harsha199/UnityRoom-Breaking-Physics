using UnityEngine;

namespace RageRoom
{
    /// <summary>A blade's edge arriving at a breakable (spec §6.3). Built by <see cref="MeleeWeapon"/>.</summary>
    public struct CutRequest
    {
        /// <summary>Where the edge met the object (world space).</summary>
        public Vector3 point;

        /// <summary>The cut plane's normal (world space): the plane passes through <see cref="point"/> and contains the blade's axis and its velocity.</summary>
        public Vector3 planeNormal;

        /// <summary>The edge's velocity across the blade (world space, m/s): its speed is what the energy check uses.</summary>
        public Vector3 bladeVelocity;

        /// <summary>The swing's effective mass (kg): the blade plus the share of the arm that moves with it.</summary>
        public float effectiveMass;

        /// <summary>The weapon that swung (may be null for scripted cuts).</summary>
        public MeleeWeapon weapon;

        /// <summary>Which swing this is: an object is cut at most once per swing.</summary>
        public int swingId;
    }

    /// <summary>What a blade did to a breakable.</summary>
    public struct CutResult
    {
        /// <summary>It was cut through along the plane.</summary>
        public bool cut;

        /// <summary>It was too tough (or couldn't be sliced): the blade chopped into it instead.</summary>
        public bool chopped;

        /// <summary>After a cut: the swing's energy left (J) to carry on into the next thing.</summary>
        public float energyLeft;

        /// <summary>After a chop: the impulse (N·s) the stuck blade gave the object.</summary>
        public float impulse;
    }
}
