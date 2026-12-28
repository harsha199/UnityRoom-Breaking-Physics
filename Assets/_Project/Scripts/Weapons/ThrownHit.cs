using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Lets a thrown thing's hit be felt: the first contact of a throw, and after it any contact within a few seconds
    /// that breaks something. Arm it at every throw.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ThrownHit : MonoBehaviour
    {
        const float Listens = 5f;
        const float SettleSpeed = 0.5f, SettleImpulse = 1f; // as Breakable: things settling are not blows

        Rigidbody _body;
        float _expected, _until = float.NegativeInfinity;
        bool _first;

        public static void Arm(Rigidbody body, float fullSpeed)
        {
            if (body == null) return;
            if (!body.TryGetComponent(out ThrownHit t)) t = body.gameObject.AddComponent<ThrownHit>();
            t._body = body;
            t._expected = HitStrength.Expected(body.mass * fullSpeed);
            t._until = Time.time + Listens;
            t._first = true;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Time.time > _until || collision.contactCount == 0) return;
            Collider other = collision.collider;
            if (other == null || (RageRoomLayers.PlayerMask & (1 << other.gameObject.layer)) != 0) return;
            if (other.attachedRigidbody != null && other.attachedRigidbody.GetComponent<Throwable>() != null) return;

            ContactPoint contact = collision.GetContact(0);
            float approach = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            float reduced = collision.rigidbody != null && !collision.rigidbody.isKinematic
                ? ImpactPhysics.ReducedMass(_body.mass, collision.rigidbody.mass) : _body.mass;
            float impulse = Mathf.Max(collision.impulse.magnitude, reduced * approach);
            if (approach < SettleSpeed && impulse < SettleImpulse) return;

            var hit = new MeleeHit
            {
                collider = other,
                breakable = Breakable.Of(other),
                point = contact.point,
                normal = contact.normal,
                impulse = impulse,
                strength = HitStrength.Of(impulse, _expected),
            };
            ImpactFeel.FeelThrown(hit, _first, Breakable.Of(GetComponentInChildren<Collider>()));
            _first = false;
        }
    }
}
