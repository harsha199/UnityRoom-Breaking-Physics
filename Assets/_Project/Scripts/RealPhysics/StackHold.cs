using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Holds a delicate stack (the champagne tower) perfectly still until something disturbs it. Stacked glasses on
    /// thin rims never quite settle in a physics engine and creep apart on their own; a real tower stands forever.
    /// Each piece stays kinematic until it is struck by a weapon, damaged, or touched by a moving body, and then the
    /// whole stack (every hold with the same <see cref="stack"/>) is let go at once, so it falls like the real thing.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class StackHold : MonoBehaviour
    {
        [Tooltip("Pieces with the same number are one stack: disturbing one lets them all go.")]
        public int stack;

        [Tooltip("The least closing speed (m/s) of a moving body that lets the stack go.")]
        [Min(0f)] public float disturbSpeed = 0.15f;

        static readonly List<StackHold> Held = new List<StackHold>();
        static readonly List<StackHold> All = new List<StackHold>(); // every one in the room, held or let go: for Reset room

        Rigidbody _body;
        Breakable _breakable;
        System.Action<Breakable, ImpactInfo> _onDamaged;
        bool _released;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _breakable = GetComponent<Breakable>();
            _body.isKinematic = true;
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            if (!_released) Hook();
        }

        void Hook()
        {
            Held.Add(this);
            MeleeWeapon.AnyStruck += OnStruck;
            if (_breakable != null)
            {
                if (_onDamaged == null) _onDamaged = (b, info) => ReleaseStack(stack);
                _breakable.Damaged += _onDamaged;
            }
        }

        void OnDisable()
        {
            All.Remove(this); // a broken glass is switched back on by Reset room before the stacks are held again
            Unhook();
        }

        /// <summary>Reset room: every stack is back in place, so it is held still again.</summary>
        internal static void HoldAllAgain()
        {
            for (int i = All.Count - 1; i >= 0; i--) All[i].HoldAgain();
        }

        void HoldAgain()
        {
            Unhook();
            _released = false;
            if (!_body.isKinematic)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
                _body.isKinematic = true;
            }
            if (isActiveAndEnabled) Hook();
        }

        void Unhook()
        {
            Held.Remove(this);
            MeleeWeapon.AnyStruck -= OnStruck;
            if (_breakable != null && _onDamaged != null) _breakable.Damaged -= _onDamaged;
        }

        void OnStruck(MeleeHit hit)
        {
            if (hit.collider != null && hit.collider.attachedRigidbody == _body) ReleaseStack(stack);
        }

        void OnCollisionEnter(Collision collision)
        {
            Rigidbody other = collision.rigidbody;
            if (other == null || other.isKinematic) return;
            if (collision.relativeVelocity.sqrMagnitude >= disturbSpeed * disturbSpeed) ReleaseStack(stack);
        }

        /// <summary>Lets every piece of one stack go: from now on they are ordinary bodies.</summary>
        public static void ReleaseStack(int stack)
        {
            for (int i = Held.Count - 1; i >= 0; i--)
            {
                if (i >= Held.Count) continue;
                StackHold hold = Held[i];
                if (hold.stack == stack) hold.Release();
            }
        }

        void Release()
        {
            if (_released) return;
            _released = true;
            Unhook();
            _body.isKinematic = false;
            _body.WakeUp();
        }
    }
}
