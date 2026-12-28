using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A vehicle's body on its tyres. As tyres go flat the body comes down and leans toward them, as one on four equal
    /// springs would (the plane that best fits how far each corner has dropped): one flat corner leans it that way, two
    /// on a side roll or pitch it, all of them let it down level. A damped spring takes it there, so it settles with a
    /// small bounce. The parts still held on go with it; what has been torn off stays where it fell. The wheels are not
    /// moved: each <see cref="VehicleTyre"/> bends its own. Still, it costs nothing each frame, and moving it allocates
    /// nothing.
    /// </summary>
    [AddComponentMenu("Rage Room/Vehicle Sag")]
    [DisallowMultipleComponent]
    public class VehicleSag : MonoBehaviour
    {
        [Tooltip("The frame and every part that rides on it (not the wheels).")]
        public Transform[] body = new Transform[0];

        [Tooltip("The wheels it stands on.")]
        public VehicleTyre[] tyres = new VehicleTyre[0];

        [Tooltip("How quickly the body follows the tyres (rad/s).")]
        [Min(1f)] public float stiffness = 11f;
        [Tooltip("1 = no bounce.")]
        [Range(0.2f, 1f)] public float damping = 0.55f;

        internal static readonly List<VehicleSag> s_all = new List<VehicleSag>(4);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => s_all.Clear();

        /// <summary>The body is on its way down.</summary>
        public bool Moving { get; private set; }
        /// <summary>How far the middle of the body has come down (m).</summary>
        public float Heave => _state.y;

        Vector3[] _position;
        Quaternion[] _rotation;
        Rigidbody[] _rigid;
        Vector3 _pivot;
        // x, z: drop gained per metre along world x and z; y: drop at the pivot
        Vector3 _state, _speed;
        Bounds _area;

        void Awake()
        {
            s_all.Add(this);
            _position = new Vector3[body.Length];
            _rotation = new Quaternion[body.Length];
            _rigid = new Rigidbody[body.Length];
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] == null) continue;
                _position[i] = body[i].position;
                _rotation[i] = body[i].rotation;
                _rigid[i] = body[i].GetComponent<Rigidbody>();
            }
        }

        void Start()
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < tyres.Length; i++)
            {
                if (tyres[i] == null) continue;
                tyres[i].vehicle = this;
                sum += tyres[i].Hub;
                count++;
            }
            _pivot = count > 0 ? sum / count : transform.position;
            _area = new Bounds(_pivot, Vector3.one);
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] == null) continue;
                Renderer[] renderers = body[i].GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++) _area.Encapsulate(renderers[r].bounds);
            }
        }

        void OnDestroy() => s_all.Remove(this);

        /// <summary>A tyre was punctured: start moving.</summary>
        internal void Wake()
        {
            Moving = true;
            WakeWhatRestsOnIt();
        }

        void WakeWhatRestsOnIt()
        {
            DebrisManager debris = DebrisManager.Instance;
            if (debris != null) debris.WakeAround(_area); // whatever lies on the car must not be left in the air
        }

        /// <summary>The plane through the corners' drops, least squares (see the fields for its three numbers).</summary>
        Vector3 Target(out bool deflating)
        {
            deflating = false;
            int count = 0;
            float mean = 0f, xx = 0f, xz = 0f, zz = 0f, xd = 0f, zd = 0f;
            for (int i = 0; i < tyres.Length; i++)
            {
                VehicleTyre t = tyres[i];
                if (t == null) continue;
                Vector3 at = t.Hub - _pivot;
                float d = t.Drop;
                if (t.Punctured && !t.IsFlat) deflating = true;
                count++;
                mean += d;
                xx += at.x * at.x;
                xz += at.x * at.z;
                zz += at.z * at.z;
                xd += at.x * d;
                zd += at.z * d;
            }
            if (count == 0) return Vector3.zero;
            mean /= count;
            float det = xx * zz - xz * xz;
            if (det < 1e-6f) return new Vector3(0f, mean, 0f);
            return new Vector3((xd * zz - zd * xz) / det, mean, (zd * xx - xd * xz) / det);
        }

        void Update()
        {
            if (!Moving) return;
            Vector3 target = Target(out bool deflating);
            float left = Mathf.Min(Time.deltaTime, 0.1f);
            while (left > 0f)
            {
                float dt = Mathf.Min(left, 1f / 120f);
                left -= dt;
                _speed += ((target - _state) * (stiffness * stiffness) - _speed * (2f * damping * stiffness)) * dt;
                _state += _speed * dt;
            }
            if (!deflating && (target - _state).sqrMagnitude < 1e-8f && _speed.sqrMagnitude < 1e-6f)
            {
                _state = target;
                _speed = Vector3.zero;
                Moving = false;
            }
            Pose();
            if (!Moving) WakeWhatRestsOnIt();
        }

        void Pose()
        {
            // the body's floor falls by _state.x per metre of x: its up leans that way
            Quaternion lean = Quaternion.FromToRotation(Vector3.up, new Vector3(_state.x, 1f, _state.z).normalized);
            Vector3 down = new Vector3(0f, -_state.y, 0f);
            for (int i = 0; i < body.Length; i++)
            {
                Transform part = body[i];
                if (part == null) continue;
                Rigidbody rigid = _rigid[i];
                if (rigid != null && !rigid.isKinematic) continue; // torn off: it's on its own now
                Vector3 position = _pivot + lean * (_position[i] - _pivot) + down;
                Quaternion rotation = lean * _rotation[i];
                part.SetPositionAndRotation(position, rotation);
                if (rigid != null)
                {
                    rigid.position = position;
                    rigid.rotation = rotation;
                }
            }
        }

        /// <summary>Back up on full tyres (Reset room, after the breakables are whole).</summary>
        public void ResetToStart()
        {
            for (int i = 0; i < tyres.Length; i++)
                if (tyres[i] != null) tyres[i].ResetToStart();
            _state = _speed = Vector3.zero;
            Moving = false;
            Pose();
        }
    }
}
