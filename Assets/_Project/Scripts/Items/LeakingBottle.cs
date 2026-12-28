using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The cooler's 19-litre bottle (spec §6.2, §6.13): polycarbonate never comes apart, it cracks. Each crack that a hit
    /// adds lets 0.05 kg of water out every second, until only the empty bottle's 0.7 kg is left. The water makes a
    /// <see cref="Puddle"/> where it first came out, with a running sound while it flows.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Breakable))]
    public sealed class LeakingBottle : MonoBehaviour
    {
        /// <summary>Water let out per crack, kg/s.</summary>
        public const float LeakPerCrack = 0.05f;

        /// <summary>What the bottle weighs with no water in it, kg.</summary>
        public const float EmptyMass = 0.7f;

        [Tooltip("The puddle's water: one shared material, so every puddle can batch with the others.")]
        public Material waterMaterial;

        [Tooltip("The sound of water running out (a loop).")]
        public SoundSet flow = new SoundSet();

        [Tooltip("The pitch the flow sound is played at.")]
        [Range(0.5f, 2f)] public float flowPitch = 0.8f;

        [Range(0f, 1f)] public float flowVolume = 0.5f;

        static readonly RaycastHit[] s_hits = new RaycastHit[16];

        Breakable _breakable;
        Rigidbody _body;
        float _fullMass;
        Vector3 _fullInertia;
        int _loop = -1;
        Vector3 _leakPoint;
        bool _hasLeakPoint;

        /// <summary>The cracks so far.</summary>
        public int Cracks { get; private set; }

        /// <summary>Water out so far, kg.</summary>
        public float Leaked { get; private set; }

        public Puddle Puddle { get; private set; }

        /// <summary>Kilograms of water out per second right now.</summary>
        public float LeakRate => IsLeaking ? Cracks * LeakPerCrack : 0f;

        /// <summary>Is water running out right now?</summary>
        public bool IsLeaking => Cracks > 0 && _body != null && _body.mass > EmptyMass + 1e-4f;

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            _body = GetComponent<Rigidbody>();
            if (_body != null)
            {
                _fullMass = _body.mass;
                _fullInertia = _body.inertiaTensor;
            }
        }

        void OnEnable()
        {
            if (_breakable == null) _breakable = GetComponent<Breakable>();
            _breakable.Damaged += OnDamaged;
        }

        void OnDisable()
        {
            if (_breakable != null) _breakable.Damaged -= OnDamaged;
            StopFlow();
        }

        void OnDamaged(Breakable breakable, ImpactInfo info)
        {
            Cracks++;
            if (_hasLeakPoint) return;
            _leakPoint = info.point;
            _hasLeakPoint = true;
        }

        void Update()
        {
            if (Cracks > 0 && _breakable.Damage <= 0f) Refill(); // put back to the start: full and whole again
            if (!IsLeaking)
            {
                StopFlow();
                return;
            }

            float loss = Mathf.Min(Cracks * LeakPerCrack * Time.deltaTime, _body.mass - EmptyMass);
            if (loss <= 0f) return;
            float before = _body.mass;
            _body.mass = before - loss;
            _body.inertiaTensor *= _body.mass / before; // lighter, so it also spins up more easily
            Leaked += loss;
            if (Puddle == null) Puddle = Puddle.Create(FloorBelow(_leakPoint), waterMaterial);
            Puddle.Add(loss); // a kilogram of water is a litre

            float volume = flowVolume * Mathf.Clamp01(0.3f + Cracks * LeakPerCrack * 4f);
            if (_loop < 0) _loop = ImpactAudio.RequestLoop(this, flow, _leakPoint, volume, flowPitch);
            else ImpactAudio.UpdateLoop(_loop, transform.position, volume, flowPitch);
        }

        void StopFlow()
        {
            if (_loop < 0) return;
            ImpactAudio.ReleaseLoop(_loop);
            _loop = -1;
        }

        void Refill()
        {
            StopFlow();
            Cracks = 0;
            Leaked = 0f;
            _hasLeakPoint = false;
            if (Puddle != null) Destroy(Puddle.gameObject);
            Puddle = null;
            _body.mass = _fullMass;
            _body.inertiaTensor = _fullInertia;
        }

        /// <summary>
        /// Where the water ends up: straight down from the crack, onto the first surface that doesn't move (the floor; not
        /// the cooler it stands on, nor this bottle). Once, when the leak starts.
        /// </summary>
        Vector3 FloorBelow(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.05f, Vector3.down, s_hits, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 floor = new Vector3(point.x, 0f, point.z);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_hits[i];
                Rigidbody body = hit.collider.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;
                if (hit.distance < best) { best = hit.distance; floor = hit.point; }
            }
            return floor;
        }

        void OnDestroy() => StopFlow();
    }
}
