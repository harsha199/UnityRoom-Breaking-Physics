using UnityEngine;

namespace RageRoom
{
    public enum SoftColliderShape { Box, Capsule, Sphere }

    /// <summary>
    /// A shape cloth rests on and drapes over (spec §6.4): a mattress, a bed frame, a sofa seat, a rail. It follows its
    /// transform; its velocity is taken from how far it moved since the last cloth tick.
    /// </summary>
    public class SoftCollider : MonoBehaviour
    {
        public SoftColliderShape shape = SoftColliderShape.Box;
        [Tooltip("Box: full size (m). Sphere: diameter in x. Capsule: diameter in x and full height in y, along the transform's up.")]
        public Vector3 size = Vector3.one;

        Vector3 _lastPosition;
        bool _hasLast;

        void OnEnable()
        {
            _hasLast = false;
            ClothWorld world = ClothWorld.Instance;
            if (world != null) world.Register(this);
        }

        void OnDisable()
        {
            ClothWorld world = ClothWorld.Existing;
            if (world != null) world.Unregister(this);
        }

        internal void AddTo(ClothColliders colliders, float dt)
        {
            Transform t = transform;
            Vector3 centre = t.position;
            Vector3 velocity = _hasLast && dt > 0f ? (centre - _lastPosition) / dt : Vector3.zero;
            _lastPosition = centre;
            _hasLast = true;
            Vector3 scale = ClothSim.Abs(t.lossyScale);
            switch (shape)
            {
                case SoftColliderShape.Sphere:
                    colliders.AddSphere(centre, 0.5f * size.x * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z)), velocity, false);
                    break;
                case SoftColliderShape.Capsule:
                {
                    float radius = 0.5f * size.x * Mathf.Max(scale.x, scale.z);
                    float halfLine = Mathf.Max(0f, 0.5f * size.y * scale.y - radius);
                    Vector3 up = t.up;
                    colliders.AddCapsule(centre + up * halfLine, centre - up * halfLine, radius, velocity, false);
                    break;
                }
                default:
                    colliders.AddBox(centre, t.rotation, Vector3.Scale(size, scale) * 0.5f, velocity);
                    break;
            }
        }
    }
}
