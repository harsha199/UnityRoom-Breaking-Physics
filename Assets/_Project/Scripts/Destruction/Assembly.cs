using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A structure made of separate parts held together by joints: a chair (seat, legs, back), a crate
    /// (planks), a printer (trays and covers). Real furniture fails at its joints before its wood does.
    ///
    /// Setup: put this on the root. Each part is a child with its own Rigidbody (at its real mass) and a
    /// Fixed Joint whose Connected Body is the part it is fixed to. That's all.
    ///
    /// Why it's needed: a weapon hitting one chair leg is really hitting a leg that is braced by the whole
    /// chair. This component tells the weapon how much mass is behind the part, and snaps the part off when
    /// the blow is more than its joints can pass on.
    /// </summary>
    [AddComponentMenu("Rage Room/Assembly (jointed structure)")]
    [DisallowMultipleComponent]
    public class Assembly : MonoBehaviour
    {
        [Tooltip("Sounds and effects when a joint gives way. Usually the profile of the material the parts are made of.")]
        public BreakableMaterialProfile profile;

        [Tooltip("The biggest blow (impulse in Ns) a part's joints can pass on to the rest before they snap. Glued chair leg ~15, nailed crate plank ~25, plastic printer tray ~5.")]
        [Min(0.1f)] public float jointStrength = 15f;

        [Tooltip("Falls and things landing on it must be this many times stronger than a weapon blow to snap a joint. Only applies to joints whose Break Force you left at Infinity.")]
        [Min(1f)] public float fallToughness = 2f;

        /// <summary>Raised when a part comes off, for scoring or effects.</summary>
        public event System.Action<Assembly, Rigidbody> PartDetached;

        readonly List<Rigidbody> _parts = new List<Rigidbody>();
        readonly List<Joint> _joints = new List<Joint>();
        readonly List<Rigidbody> _jointOwners = new List<Rigidbody>();
        readonly List<float> _forceImpulse = new List<float>();   // each joint's break force x physics step = impulse limit
        readonly List<float> _torqueImpulse = new List<float>();
        readonly List<Rigidbody> _group = new List<Rigidbody>();
        readonly List<Breakable> _breakables = new List<Breakable>();

        /// <summary>How many joints are still holding.</summary>
        public int IntactJoints
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _joints.Count; i++)
                    if (_joints[i] != null) count++;
                return count;
            }
        }

        void Awake()
        {
            GetComponentsInChildren(true, _parts);

            var found = new List<Joint>();
            GetComponentsInChildren(true, found);
            // The physics engine measures joint load as a force over one physics step; convert our impulse limit.
            float breakForce = jointStrength * fallToughness / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            for (int i = 0; i < found.Count; i++)
            {
                Joint joint = found[i];
                _joints.Add(joint);
                _jointOwners.Add(joint.GetComponent<Rigidbody>());
                if (float.IsPositiveInfinity(joint.breakForce)) joint.breakForce = breakForce;
                if (float.IsPositiveInfinity(joint.breakTorque)) joint.breakTorque = breakForce * 0.25f; // about a 25 cm lever
                // The engine compares force over one physics step. Slow motion shrinks the step, so remember the
                // impulse each joint can take and convert it again whenever the step changes (see OnFixedStepChanged).
                _forceImpulse.Add(joint.breakForce * Time.fixedDeltaTime);
                _torqueImpulse.Add(joint.breakTorque * Time.fixedDeltaTime);

                var part = joint.GetComponent<AssemblyPart>();
                if (part == null) part = joint.gameObject.AddComponent<AssemblyPart>();
                part.owner = this;
            }

            GetComponentsInChildren(true, _breakables);
            for (int i = 0; i < _breakables.Count; i++) _breakables[i].Broken += OnPartBroken;
        }

        void OnDestroy()
        {
            for (int i = 0; i < _breakables.Count; i++)
                if (_breakables[i] != null) _breakables[i].Broken -= OnPartBroken;
        }

        void OnEnable()
        {
            TimeControl.FixedStepChanged += OnFixedStepChanged;
            OnFixedStepChanged(); // the step may have changed while this was switched off
        }

        void OnDisable() => TimeControl.FixedStepChanged -= OnFixedStepChanged;

        /// <summary>
        /// Slow motion shrinks the physics step, and the same blow over a shorter step is a bigger force. Scale every
        /// joint's limits with the step so a joint is exactly as strong in slow motion as at full speed.
        /// </summary>
        void OnFixedStepChanged()
        {
            float step = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            for (int i = 0; i < _joints.Count; i++)
            {
                Joint joint = _joints[i];
                if (joint == null) continue;
                joint.breakForce = _forceImpulse[i] / step;
                joint.breakTorque = _torqueImpulse[i] / step;
            }
        }

        /// <summary>
        /// Total mass of everything still joined to this part (itself included).
        /// Infinite if any of it is bolted down (kinematic, or jointed to the world).
        /// </summary>
        public float ConnectedMass(Rigidbody body)
        {
            if (body == null) return 0f;
            _group.Clear();
            _group.Add(body);
            bool anchored = body.isKinematic;

            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int i = 0; i < _joints.Count; i++)
                {
                    Joint joint = _joints[i];
                    Rigidbody a = _jointOwners[i];
                    if (joint == null || a == null || !a.gameObject.activeInHierarchy) continue; // snapped, or its part is gone
                    bool hasA = _group.Contains(a);
                    Rigidbody b = joint.connectedBody;
                    if (b == null)
                    {
                        if (hasA) anchored = true; // a joint with no connected body is fixed to the world
                        continue;
                    }
                    if (!b.gameObject.activeInHierarchy) continue;
                    bool hasB = _group.Contains(b);
                    if (hasA == hasB) continue;
                    Rigidbody added = hasA ? b : a;
                    _group.Add(added);
                    if (added.isKinematic) anchored = true;
                    grew = true;
                }
            }

            if (anchored) return float.PositiveInfinity;
            float mass = 0f;
            for (int i = 0; i < _group.Count; i++) mass += _group[i].mass;
            return mass;
        }

        /// <summary>
        /// Cut a part loose by removing every joint that holds it. Returns one of the parts it was joined to
        /// (so the caller can give the rest of the structure a shove), or null if nothing was holding it.
        /// </summary>
        public Rigidbody Detach(Rigidbody body, Vector3 point, float loudness)
        {
            if (body == null) return null;
            Rigidbody neighbour = null;
            bool any = false;
            for (int i = 0; i < _joints.Count; i++)
            {
                Joint joint = _joints[i];
                if (joint == null) continue;
                Rigidbody owner = _jointOwners[i];
                Rigidbody other = joint.connectedBody;
                if (owner != body && other != body) continue;

                Rigidbody across = owner == body ? other : owner;
                if (across != null && !across.isKinematic)
                {
                    across.WakeUp();
                    if (neighbour == null) neighbour = across;
                }
                Destroy(joint);     // gone before the next physics step
                _joints[i] = null;  // and gone from our own book-keeping right now
                any = true;
            }
            if (!any) return null;

            if (!body.isKinematic) body.WakeUp();
            PlaySnap(point, loudness);
            PartDetached?.Invoke(this, body);
            return neighbour;
        }

        /// <summary>Called by AssemblyPart when the physics engine itself breaks a joint (a fall, something landing on it).</summary>
        internal void OnJointBrokenByPhysics(AssemblyPart part, float breakForce)
        {
            // Joint load (N) over one physics step is an impulse (Ns), comparable with the profile's loudness scale.
            float impulse = breakForce * Time.fixedDeltaTime;
            float loudness = profile != null ? Mathf.Max(0.3f, profile.Loudness(impulse)) : 0.5f;
            PlaySnap(part.transform.position, loudness);
            PartDetached?.Invoke(this, part.GetComponent<Rigidbody>());
        }

        void OnPartBroken(Breakable breakable, ImpactInfo info)
        {
            // A part that shattered can't hold anything up any more.
            if (breakable.Body != null) Detach(breakable.Body, info.point, 0f);
        }

        void PlaySnap(Vector3 point, float loudness)
        {
            if (profile == null || loudness <= 0f) return;
            ImpactAudio.Play(profile.breakSounds, point, loudness);
            FxPool.Play(profile.breakEffect, point, Quaternion.identity);
        }
    }
}
