using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Reports a rolling body's contacts to <see cref="RealWorldPhysics"/> for rolling resistance. <see cref="RealBody"/>
    /// adds it at runtime only to bodies that roll: Unity calls OnCollisionStay every step for every touching body whose
    /// scripts have it, which would be wasted on hundreds of shards that never roll.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public class RollingContact : MonoBehaviour
    {
        RealBody _body;

        void Awake() => _body = GetComponent<RealBody>();

        void OnCollisionStay(Collision collision)
        {
            if (_body == null || !_body.isActiveAndEnabled || !_body.rolls) return;
            RealWorldPhysics world = RealWorldPhysics.Existing;
            float step = Time.fixedDeltaTime;
            int count = collision.contactCount;
            if (world == null || count == 0 || step <= 0f) return;

            Vector3 normal = Vector3.zero;
            for (int i = 0; i < count; i++) normal += collision.GetContact(i).normal;
            if (normal.sqrMagnitude < 1e-12f) return;
            normal.Normalize();

            float normalForce = Mathf.Abs(Vector3.Dot(collision.impulse, normal)) / step;
            Collider other = collision.collider;
            RealMaterial surface = RealMaterial.Concrete; // unregistered: count it as the floor
            if (other != null) PairFriction.TryGetMaterial(other.GetInstanceID(), out surface);
            world.ReportRollingContact(_body, normal, normalForce, surface);
        }
    }
}
