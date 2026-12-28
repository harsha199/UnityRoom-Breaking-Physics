using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Marks a <see cref="MeleeWeapon"/> as bladed (spec §6.3): a swing that leads with the edge, fast enough, cuts
    /// what it can and chops into what it can't; the flat or the spine strikes like any blunt tool. All vectors are in
    /// the weapon's local space.
    /// </summary>
    [AddComponentMenu("Rage Room/Blade")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeleeWeapon))]
    public class Blade : MonoBehaviour
    {
        [Tooltip("Where the cutting edge starts (near the hilt), in the weapon's local space.")]
        public Vector3 edgeFrom = new Vector3(0f, 0.2f, 0f);

        [Tooltip("Where the cutting edge ends (the tip), in the weapon's local space.")]
        public Vector3 edgeTo = new Vector3(0f, 0.9f, 0f);

        [Tooltip("The way the edge faces: from the spine (back of the blade) to the edge, in the weapon's local space.")]
        public Vector3 edgeDirection = Vector3.forward;

        [Tooltip("How keen the edge is. 1 = honed: all of the blow goes into the cut. A dull edge crushes instead, so it bites less into wood.")]
        [Range(0f, 1f)] public float sharpness = 0.6f;

        [Tooltip("A swing cuts through at most this many things before it stops cutting.")]
        [Range(1, 8)] public int maxThroughPerSwing = 3;

        /// <summary>The blade's axis in world space (hilt to tip, not normalised).</summary>
        public Vector3 WorldAxis => transform.TransformDirection(edgeTo - edgeFrom);

        /// <summary>The way the edge faces, in world space.</summary>
        public Vector3 WorldEdge => transform.TransformDirection(edgeDirection);
    }
}
