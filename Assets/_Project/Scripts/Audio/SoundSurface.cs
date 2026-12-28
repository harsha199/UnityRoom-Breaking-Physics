using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What a floor, a wall or a shelf sounds like, and nothing else: unlike <see cref="ImpactSurface"/> it does not change
    /// how hard the thing is, how it rubs or what breaks on it. A floor may have patches of another material (the stones
    /// among the Wooden Room's boards). The room builders add it.
    /// </summary>
    [AddComponentMenu("Rage Room/Sound Surface")]
    [DisallowMultipleComponent]
    public sealed class SoundSurface : MonoBehaviour
    {
        public RealMaterial material = RealMaterial.Oak;

        [Tooltip("Areas of the floor (world x and z) made of the patch material.")]
        public Rect[] patches = new Rect[0];
        public RealMaterial patchMaterial = RealMaterial.Sandstone;

        /// <summary>The material at a point in the world.</summary>
        public RealMaterial At(Vector3 point)
        {
            var flat = new Vector2(point.x, point.z);
            for (int i = 0; i < patches.Length; i++) if (patches[i].Contains(flat)) return patchMaterial;
            return material;
        }

        /// <summary>What is known about a collider's sound. The search climbs the object tree, so a room's own colliders are remembered.</summary>
        internal struct Found
        {
            public ImpactSurface surface;
            public SoundSurface sound;
            public RealBody body;

            public bool TryMaterial(Vector3 point, out RealMaterial material)
            {
                material = default;
                if (sound != null) material = sound.At(point);
                else if (surface != null) material = surface.material;
                else if (body != null) material = body.material;
                else return false;
                return true;
            }
        }

        static readonly Dictionary<Collider, Found> s_known = new Dictionary<Collider, Found>(128);

        internal static Found Of(Collider collider)
        {
            if (collider == null) return default;
            if (s_known.TryGetValue(collider, out Found found)) return found;
            found.surface = collider.GetComponentInParent<ImpactSurface>();
            found.sound = collider.GetComponentInParent<SoundSurface>();
            Rigidbody body = collider.attachedRigidbody;
            if (body != null) body.TryGetComponent(out found.body); // a thing that moves may change hands (pools): looked up each time
            else s_known[collider] = found;
            return found;
        }

        /// <summary>The room is gone, and its colliders with it.</summary>
        internal static void Forget() => s_known.Clear();
    }
}
