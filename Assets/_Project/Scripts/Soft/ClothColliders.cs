using UnityEngine;

namespace RageRoom
{
    public enum ClothColliderKind { Plane, Sphere, Capsule, Box }

    /// <summary>
    /// The shapes cloth collides with this tick (spec §6.4). Filled each tick by the caller, read by
    /// <see cref="ClothSim.Step"/>. Storage grows by doubling at registration only, never during a step.
    /// Moving shapes sweep linearly within a step (centre + velocity × t).
    /// </summary>
    public sealed class ClothColliders
    {
        public ClothColliderKind[] Kind = new ClothColliderKind[8];
        /// <summary>Plane: normal. Sphere/box: centre at the start of the step. Capsule: end A.</summary>
        public Vector3[] A = new Vector3[8];
        /// <summary>Capsule: end B. Box: half extents.</summary>
        public Vector3[] B = new Vector3[8];
        public Quaternion[] Rotation = new Quaternion[8];
        /// <summary>Plane: offset. Sphere/capsule: radius.</summary>
        public float[] Size = new float[8];
        public Vector3[] Velocity = new Vector3[8];
        public bool[] Coupled = new bool[8];
        /// <summary>Mass (kg) of the body behind a coupled shape; 0 when unknown. Lets taut cloth hold the body back.</summary>
        public float[] Mass = new float[8];
        internal Vector3[] PushedMomentum = new Vector3[8];

        public int Count { get; private set; }

        public void Clear() { Count = 0; }

        public int AddPlane(Vector3 normal, float offset) =>
            Add(ClothColliderKind.Plane, normal.normalized, Vector3.zero, Quaternion.identity, offset, Vector3.zero, false);

        /// <param name="mass">Mass of the body behind a coupled sphere (kg). With it, cloth pulled taut against its pins
        /// holds the body back as well as being pushed by it.</param>
        public int AddSphere(Vector3 centre, float radius, Vector3 velocity, bool coupled, float mass = 0f) =>
            Add(ClothColliderKind.Sphere, centre, Vector3.zero, Quaternion.identity, radius, velocity, coupled, mass);

        public int AddCapsule(Vector3 a, Vector3 b, float radius, Vector3 velocity, bool coupled, float mass = 0f) =>
            Add(ClothColliderKind.Capsule, a, b, Quaternion.identity, radius, velocity, coupled, mass);

        public int AddBox(Vector3 centre, Quaternion rotation, Vector3 halfExtents, Vector3 velocity) =>
            Add(ClothColliderKind.Box, centre, halfExtents, rotation, 0f, velocity, false);

        /// <summary>
        /// Momentum (N·s) collider <paramref name="index"/> gave the cloth during the last step: Σ m·Δv of what it moved,
        /// plus, when it has a mass, the hold-back of cloth pulled taut against its pins (never more than stops it).
        /// Zero unless coupled. The caller applies −Pushed to the body.
        /// </summary>
        public Vector3 Pushed(int index) => index >= 0 && index < Count ? PushedMomentum[index] : Vector3.zero;

        int Add(ClothColliderKind kind, Vector3 a, Vector3 b, Quaternion rotation, float size, Vector3 velocity, bool coupled, float mass = 0f)
        {
            if (Count == Kind.Length) Grow();
            int i = Count++;
            Kind[i] = kind; A[i] = a; B[i] = b; Rotation[i] = rotation; Size[i] = size;
            Velocity[i] = velocity; Coupled[i] = coupled; Mass[i] = coupled ? Mathf.Max(0f, mass) : 0f; PushedMomentum[i] = Vector3.zero;
            return i;
        }

        void Grow()
        {
            int n = Kind.Length * 2;
            System.Array.Resize(ref Kind, n); System.Array.Resize(ref A, n); System.Array.Resize(ref B, n);
            System.Array.Resize(ref Rotation, n); System.Array.Resize(ref Size, n); System.Array.Resize(ref Velocity, n);
            System.Array.Resize(ref Coupled, n); System.Array.Resize(ref PushedMomentum, n); System.Array.Resize(ref Mass, n);
        }
    }
}
