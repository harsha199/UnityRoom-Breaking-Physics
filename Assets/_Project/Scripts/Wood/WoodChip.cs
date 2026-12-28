using UnityEngine;

namespace RageRoom
{
    /// <summary>A loose bit of log in the air or on something that moves. Made once and used again and again; <see cref="WoodDebris"/> runs it.</summary>
    [AddComponentMenu("Rage Room/Wood Chip")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class WoodChip : MonoBehaviour
    {
        public Rigidbody Body { get; internal set; }
        public Mesh Mesh { get; internal set; }
        public float Mass => Body.mass;

        internal BoxCollider box;
        internal WoodDebris owner;
        internal readonly WoodVertex[] vertices = new WoodVertex[WoodCutter.MaxVertices];
        internal readonly ushort[] indices = new ushort[WoodCutter.MaxIndices];
        internal int vertexCount, indexCount;
        internal float born, stillSince;
        internal bool fresh;

        void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (speed > 0.6f) ImpactAudio.PlayDebris(owner.Profile.chipLands, transform.position, Mathf.Clamp01(speed / 5f), Mathf.Lerp(1.25f, 0.85f, Mathf.Clamp01(Mass / 0.15f)), transform);
        }
    }
}
