using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Describes how hard a non-breakable surface is: floor, walls, pedestals, the steel throwing wall.
    /// Black rubber gym mats (~0.3) let a dropped bottle survive; the steel wall (1.0) shatters a thrown mug.
    /// Surfaces without this component count as fully hard (1.0).
    /// </summary>
    [AddComponentMenu("Rage Room/Impact Surface")]
    [DisallowMultipleComponent]
    public class ImpactSurface : MonoBehaviour
    {
        /// <summary>Hardness of a person: a bottle that bounces off you doesn't shatter.</summary>
        public const float BodyHardness = 0.35f;

        [Tooltip("1 = steel or concrete, 0.7 = plywood, 0.3 = thick rubber mat.")]
        [Range(0.05f, 1f)] public float hardness = 1f;

        [Tooltip("What the surface is made of: friction, bounce and rolling of real bodies against it come from the real-material table.")]
        public RealMaterial material = RealMaterial.Concrete;

        [Tooltip("Optional sound when a weapon hits this surface, like the clang of the steel throwing wall.")]
        public SoundSet impactSounds = new SoundSet();

        [Tooltip("The recorded sound of something landing or striking this surface (concrete, wood, a rubber mat), by how hard. Empty = silent.")]
        public LayeredSound hitLayers = new LayeredSound();

        [Tooltip("Impulse (Ns) at which that sound plays at full volume.")]
        [Min(0.01f)] public float loudImpulse = 8f;

        readonly List<Collider> _registered = new List<Collider>(4);
        static readonly List<Collider> s_found = new List<Collider>(8);
        static PhysicsMaterial s_keepOtherSide;

        /// <summary>
        /// For plain scenery colliders: friction 1 combined by multiplying and bounce 1 combined by minimum, so a real
        /// body touching it keeps its own material's values even with contact modification off. Other bodies keep
        /// theirs too (PhysX's default material gives 0.6 × 1 and min(0, 1)).
        /// </summary>
        static PhysicsMaterial KeepOtherSide
        {
            get
            {
                if (s_keepOtherSide == null)
                    s_keepOtherSide = new PhysicsMaterial("Surface (keeps the other side's values)")
                    {
                        staticFriction = 1f, dynamicFriction = 1f, bounciness = 1f,
                        frictionCombine = PhysicsMaterialCombine.Multiply, bounceCombine = PhysicsMaterialCombine.Minimum,
                    };
                return s_keepOtherSide;
            }
        }

        // The static colliders this surface describes (not moving parts, not a nested surface's) go in the pair registry.
        void OnEnable()
        {
            GetComponentsInChildren(true, s_found);
            for (int i = 0; i < s_found.Count; i++)
            {
                Collider c = s_found[i];
                if (c.isTrigger || c.GetComponentInParent<ImpactSurface>(true) != this || c.GetComponentInParent<Rigidbody>(true) != null) continue;
                PairFriction.Register(c, material);
                if (c.sharedMaterial == null) c.sharedMaterial = KeepOtherSide; // a deliberate material (the rubber mat) stays
                _registered.Add(c);
            }
            s_found.Clear();
        }

        void OnDisable()
        {
            for (int i = 0; i < _registered.Count; i++) PairFriction.Unregister(_registered[i]);
            _registered.Clear();
        }

        /// <summary>Hardness of whatever owns this collider: a fragment, a breakable, a surface, the player, or 1.</summary>
        public static float HardnessOf(Collider collider)
        {
            if (collider == null) return 1f;
            if (collider is CharacterController) return BodyHardness;

            var fragment = collider.GetComponent<Fragment>();
            if (fragment != null && fragment.Profile != null) return fragment.Profile.hardness;

            var breakable = Breakable.Of(collider);
            if (breakable != null && breakable.profile != null) return breakable.profile.hardness;

            var surface = collider.GetComponentInParent<ImpactSurface>();
            return surface != null ? surface.hardness : 1f;
        }
    }
}
