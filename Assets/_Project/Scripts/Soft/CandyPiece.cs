using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// One sweet of the <see cref="CandyPool"/>. Lies still for a second and the pool freezes it (kinematic, so it costs the
    /// physics engine nothing); a weapon, a body hitting it at 1 m/s or more, or the extinguisher's spray wakes it again.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CandyPiece : MonoBehaviour
    {
        public Rigidbody Body { get; internal set; }
        internal CandyPool Pool { get; set; }
        /// <summary>Seconds it has lain still.</summary>
        internal float RestTime { get; set; }
        /// <summary>It is out of the pool (released from a piñata).</summary>
        public bool IsOut { get; internal set; }
        /// <summary>Frozen: kinematic until something wakes it.</summary>
        public bool IsFrozen { get; internal set; }

        /// <summary>Thaw it (if it is frozen); the push that woke it is then the caller's to apply.</summary>
        public bool Wake()
        {
            if (!IsFrozen || Body == null) return false;
            IsFrozen = false;
            RestTime = 0f;
            Body.isKinematic = false;
            Body.WakeUp();
            if (Pool != null) Pool.NoteWoken(this);
            return true;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!IsOut || Pool == null) return;
            Rigidbody other = collision.rigidbody;
            if (IsFrozen)
            {
                if (other == null || other.isKinematic || collision.relativeVelocity.magnitude < CandyPool.WakeSpeed) return;
                Vector3 push = other.linearVelocity * (other.mass / (other.mass + Body.mass)); // it takes its share of the blow
                if (Wake()) Body.linearVelocity = push;
                return;
            }
            if (collision.relativeVelocity.magnitude > CandyPool.LandingSpeed) Pool.NoteLanding(transform.position);
        }
    }
}
