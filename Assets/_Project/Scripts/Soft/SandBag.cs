using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The sand inside a punching bag (spec §6.4). Every FixedUpdate each slit pours at Beverloo's rate
    /// (<see cref="SandFlow.SlotFlow"/>) for as long as sand stands above it; the body gets lighter and its centre of mass
    /// sinks with the sand, grains run out of the slit (<see cref="StuffingPool"/>) and the pour loop plays.
    /// The bag's own space has its bottom at <see cref="bottomY"/> and its axis along y.
    /// </summary>
    [AddComponentMenu("Rage Room/Sand Bag")]
    [RequireComponent(typeof(Rigidbody))]
    public class SandBag : MonoBehaviour
    {
        [Min(0f)] public float sandKg = 25f;
        [Min(0.1f)] public float shellKg = 5f;
        [Tooltip("The bag's bottom in its own space (m).")]
        public float bottomY;
        [Tooltip("How high the sand stands when the bag is full (m).")]
        [Min(0.1f)] public float height = 1.2f;
        [Tooltip("The bag's radius (m): slits open on its surface.")]
        [Min(0.01f)] public float radius = 0.175f;

        /// <summary>A slit's width as a blade opens it (m).</summary>
        public const float SlitWidth = 0.02f;

        /// <summary>Grains drawn per second from one slit at most: the pool is shared with cotton and feathers.</summary>
        public const float MaxGrainsPerSecond = 200f;

        /// <summary>Sand that has run out so far (kg).</summary>
        public float PouredKg { get; private set; }

        /// <summary>How fast sand ran out over the last step, all slits together (kg/s).</summary>
        public float FlowKgPerSecond { get; private set; }

        struct Slit { public float height, length; public Vector3 local, outward; public object stream; }
        readonly List<Slit> _slits = new List<Slit>();
        Rigidbody _body;
        float _full;
        bool _pouring;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _full = sandKg;
            Apply();
        }

        /// <summary>Opens a slit 'heightFromBottom' up the bag, 'length' long (m). Returns its index.</summary>
        public int AddSlit(float heightFromBottom, float length)
        {
            float around = _slits.Count * 137.5f * Mathf.Deg2Rad; // each new slit on another side
            var outward = new Vector3(Mathf.Sin(around), 0f, Mathf.Cos(around));
            _slits.Add(new Slit
            {
                height = Mathf.Clamp(heightFromBottom, 0f, height),
                length = Mathf.Max(0f, length),
                local = new Vector3(0f, bottomY + heightFromBottom, 0f) + outward * radius,
                outward = outward,
                stream = new object(),
            });
            return _slits.Count - 1;
        }

        public int SlitCount => _slits.Count;

        /// <summary>Opens a slit at a point of the bag (local), facing 'localOutward', 'length' long. Returns its index.</summary>
        public int AddSlitAt(Vector3 localPoint, Vector3 localOutward, float length)
        {
            Vector3 outward = new Vector3(localOutward.x, 0f, localOutward.z);
            outward = outward.sqrMagnitude > 1e-8f ? outward.normalized : Vector3.forward;
            _slits.Add(new Slit
            {
                height = Mathf.Clamp(localPoint.y - bottomY, 0f, height),
                length = Mathf.Max(0f, length),
                local = localPoint,
                outward = outward,
                stream = new object(),
            });
            return _slits.Count - 1;
        }

        /// <summary>A slit that grew (another cut along it).</summary>
        public void SetSlitLength(int i, float length)
        {
            Slit s = _slits[i];
            s.length = Mathf.Max(s.length, length);
            _slits[i] = s;
        }

        SoftSurface _surface;
        readonly List<int> _slitOfSurface = new List<int>(4);
        System.Action<SoftSurface, int, bool> _onSlitted;

        void OnEnable()
        {
            _surface = GetComponentInChildren<SoftSurface>();
            if (_surface == null) return;
            if (_onSlitted == null) _onSlitted = OnSurfaceSlitted;
            _surface.Slitted += _onSlitted;
        }

        // a blade slit the leather: the sand runs out of it
        void OnSurfaceSlitted(SoftSurface surface, int slit, bool started)
        {
            Vector3 local = transform.InverseTransformPoint(surface.SlitMiddle(slit));
            Vector3 outward = transform.InverseTransformDirection(surface.SlitNormal(slit));
            float length = surface.SlitLength(slit);
            while (_slitOfSurface.Count <= slit) _slitOfSurface.Add(-1);
            if (started || _slitOfSurface[slit] < 0) _slitOfSurface[slit] = AddSlitAt(local, outward, length);
            else SetSlitLength(_slitOfSurface[slit], length);
        }

        /// <summary>Where slit 'i' is in the world.</summary>
        public Vector3 SlitPoint(int i) => transform.TransformPoint(_slits[i].local);

        void FixedUpdate()
        {
            if (_slits.Count == 0) return;
            float dt = Time.fixedDeltaTime;
            float total = 0f;
            StuffingPool pool = null;
            for (int i = 0; i < _slits.Count; i++)
            {
                Slit s = _slits[i];
                float fill = _full > 0f ? height * sandKg / _full : 0f; // where the top of the sand is now
                float rate = SandFlow.SlotFlow(s.length, SlitWidth);
                float kg = Mathf.Min(rate * dt, SandFlow.PourableAbove(sandKg, fill, s.height));
                if (pool == null) pool = StuffingPool.Instance;
                if (kg <= 0f)
                {
                    if (pool != null) pool.Stream(s.stream, StuffingKind.Sand, Vector3.zero, Vector3.zero, 0f);
                    continue;
                }
                sandKg -= kg;
                PouredKg += kg;
                total += kg;
                if (pool != null)
                {
                    Vector3 at = SlitPoint(i), outward = transform.TransformDirection(s.outward);
                    float grains = Mathf.Min(MaxGrainsPerSecond, rate / StuffingSim.SandMass);
                    pool.Stream(s.stream, StuffingKind.Sand, at + outward * 0.01f, outward * 0.3f + _body.linearVelocity, grains);
                }
            }
            FlowKgPerSecond = total / dt;
            if (total > 0f || _pouring)
            {
                SoftSounds.PourLoop(this, transform.TransformPoint(new Vector3(0f, bottomY + height * 0.5f, 0f)), FlowKgPerSecond);
                _pouring = total > 0f;
            }
            if (total > 0f) Apply();
        }

        void OnDisable()
        {
            if (_surface != null && _onSlitted != null) _surface.Slitted -= _onSlitted;
            if (_pouring) SoftSounds.PourLoop(this, transform.position, 0f);
            _pouring = false;
        }

        // the body: the shell plus the sand left, its centre of mass between the shell's middle and the sand's
        void Apply()
        {
            if (_body == null) return;
            float fill = _full > 0f ? height * sandKg / _full : 0f;
            float mass = shellKg + sandKg;
            float y = (shellKg * (bottomY + height * 0.5f) + sandKg * (bottomY + fill * 0.5f)) / Mathf.Max(mass, 1e-4f);
            _body.mass = mass;
            _body.centerOfMass = new Vector3(0f, y, 0f);
        }
    }
}
