using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// An upholstered surface on a rigid body (spec §6.4): a mattress, a sofa's seat, an ottoman, the punching bag's leather.
    /// Blows and landings press dents that spring back (<see cref="DentField"/>) with a soft thump; a blade's edge cuts a slit
    /// (<see cref="SlitSet"/>), drawn as a dark frayed strip, and the stuffing spills out of every slit for up to
    /// <see cref="PourSeconds"/> seconds. Sand is the <see cref="SandBag"/>'s business: it hears <see cref="Slitted"/>.
    /// </summary>
    [AddComponentMenu("Rage Room/Soft Surface")]
    [DisallowMultipleComponent]
    public class SoftSurface : MonoBehaviour
    {
        [Tooltip("N·s per metre of dent: mattress 300, sofa and ottoman 400.")]
        [Min(1f)] public float stiffness = 300f;
        [Tooltip("The deepest dent (m): mattress 0.08, sofa and ottoman 0.06.")]
        [Min(0.001f)] public float maxDepth = 0.08f;
        public StuffingKind stuffing = StuffingKind.Cotton;
        [Tooltip("Tufts per second per metre of slit.")]
        [Min(0f)] public float stuffingPerMetrePerSecond = 60f;
        [Tooltip("The mesh that dents. Empty: the first MeshFilter on this object or under it.")]
        public MeshFilter surface;
        [Tooltip("The slits' dark strip.")]
        public Material slitMaterial;
        [Tooltip("A frame this rides on (the sofa's seat on its glued frame): held to it by a FixedJoint until the frame breaks.")]
        public Breakable attachTo;

        /// <summary>How long a slit keeps spilling (s).</summary>
        public const float PourSeconds = 30f;
        /// <summary>Collisions softer than this (N·s) leave no dent.</summary>
        public const float MinPress = 0.3f;
        /// <summary>The slit strip's width (m) and its lift off the surface.</summary>
        public const float SlitWidth = 0.012f, SlitLift = 0.002f;
        /// <summary>How fast stuffing leaves a slit (m/s, outward).</summary>
        public const float SpillSpeed = 0.4f;

        /// <summary>A slit was started (new = true) or grew: its index in <see cref="Slits"/>.</summary>
        public event System.Action<SoftSurface, int, bool> Slitted;

        public DentField Dents { get; } = new DentField();
        public SlitSet Slits { get; } = new SlitSet();

        Mesh _mesh;
        Vector3[] _rest, _restNormals, _out;
        bool _warned;
        bool _denting;
        readonly List<float> _slitBorn = new List<float>(8);
        readonly List<Vector3> _slitNormal = new List<Vector3>(8);
        readonly List<object> _slitKey = new List<object>(8);
        MeshFilter _slitFilter;
        Rigidbody _body;

        void Awake()
        {
            _body = GetComponentInParent<Rigidbody>();
            if (surface == null) surface = GetComponentInChildren<MeshFilter>();
        }

        // its own copy of the mesh to dent, made at the first dent (a surface never hit shares its mesh)
        void EnsureMesh()
        {
            if (_mesh != null) return;
            if (surface != null && surface.sharedMesh != null && !surface.sharedMesh.isReadable)
            {
                // a mesh Unity has no CPU copy of cannot be dented: skip the dent (the thump still plays) instead of erroring each frame
                if (!_warned) Debug.LogWarning($"SoftSurface on {name}: its model is not readable (Read/Write is off), so it will not dent. Re-run Tools > Rage Room > 2. Create Test Room Scene.", this);
                _warned = true;
                return;
            }
            if (surface != null && surface.sharedMesh != null)
            {
                _mesh = Instantiate(surface.sharedMesh); // its own copy to dent
                _mesh.name = surface.sharedMesh.name + " (dented)";
                _mesh.MarkDynamic();
                surface.sharedMesh = _mesh;
                _rest = _mesh.vertices;
                _restNormals = _mesh.normals;
                if (_restNormals.Length != _rest.Length)
                {
                    _mesh.RecalculateNormals();
                    _restNormals = _mesh.normals;
                }
                _out = new Vector3[_rest.Length];
            }
        }

        FixedJoint _joint;
        System.Action<Breakable, ImpactInfo> _onFrameBroken;

        /// <summary>The seats that ride a frame, for Reset room.</summary>
        internal static readonly List<SoftSurface> s_riding = new List<SoftSurface>();
        Vector3 _startPosition;
        Quaternion _startRotation;
        bool _rides;

        void Start()
        {
            if (attachTo == null || _body == null) return;
            _startPosition = _body.position;
            _startRotation = _body.rotation;
            _rides = true;
            s_riding.Add(this);
            Fix();
        }

        /// <summary>Back in its place on the frame. Call it after the frame itself has been reset.</summary>
        public void Refix()
        {
            if (!_rides || _body == null) return;
            Loosen();
            _body.transform.SetPositionAndRotation(_startPosition, _startRotation);
            _body.position = _startPosition;
            _body.rotation = _startRotation;
            _body.isKinematic = false;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            Fix();
        }

        void Fix()
        {
            Rigidbody frame = attachTo.GetComponent<Rigidbody>();
            if (frame == null) return;
            _body.isKinematic = false; // it rides the frame now
            _joint = _body.gameObject.AddComponent<FixedJoint>();
            _joint.connectedBody = frame;
            _onFrameBroken = (b, info) => Loosen();
            attachTo.Broken += _onFrameBroken;
        }

        /// <summary>Lets go of the frame (it broke): the seat is its own body again.</summary>
        public void Loosen()
        {
            if (_joint != null) DestroyImmediate(_joint); // gone now: a Reset may make the next one in this same frame
            _joint = null;
            if (attachTo != null && _onFrameBroken != null) attachTo.Broken -= _onFrameBroken;
            _onFrameBroken = null;
        }

        void OnDestroy()
        {
            s_riding.Remove(this);
            if (attachTo != null && _onFrameBroken != null) attachTo.Broken -= _onFrameBroken;
        }

        void OnDisable()
        {
            StuffingPool pool = StuffingPool.Existing;
            if (pool == null) return;
            for (int i = 0; i < _slitKey.Count; i++) pool.Stream(_slitKey[i], stuffing, Vector3.zero, Vector3.zero, 0f);
        }

        /// <summary>The soft surface a collider belongs to, or null.</summary>
        public static SoftSurface Of(Collider c) => c != null ? c.GetComponentInParent<SoftSurface>() : null;

        Transform Space => surface != null ? surface.transform : transform;

        /// <summary>A blow or a landing at a world point: a dent by impulse / stiffness and a thump.</summary>
        public void Press(Vector3 worldPoint, Vector3 worldNormal, float impulse)
        {
            if (!(impulse > 0f)) return;
            Transform t = Space;
            Dents.Press(t.InverseTransformPoint(worldPoint), t.InverseTransformDirection(worldNormal), impulse, stiffness, maxDepth, Time.time);
            EnsureMesh();
            _denting = _mesh != null;
            SoftSounds.Thump(worldPoint, impulse, _body != null ? _body.mass : 1f);
        }

        /// <summary>The depth of the dent at a world point now (m).</summary>
        public float DentDepthAt(Vector3 worldPoint) => Dents.DepthAt(Space.InverseTransformPoint(worldPoint), Time.time);

        /// <summary>A blade's cut from one world point to another across the surface; 'worldNormal' is the surface there.</summary>
        public int Slit(Vector3 worldFrom, Vector3 worldTo, Vector3 worldNormal)
        {
            Transform t = Space;
            int before = Slits.Count;
            int slit = Slits.AddCut(t.InverseTransformPoint(worldFrom), t.InverseTransformPoint(worldTo));
            if (slit < 0) return -1;
            bool started = Slits.Count > before;
            if (started)
            {
                _slitBorn.Add(Time.time);
                _slitNormal.Add(t.InverseTransformDirection(worldNormal).normalized);
                _slitKey.Add(new object()); // its stream's key in the stuffing pool (once per slit)
                SoftSounds.Rip(worldFrom, (worldTo - worldFrom).magnitude);
            }
            else _slitBorn[slit] = Time.time; // a cut that grows a slit opens it again
            RedrawSlits();
            Slitted?.Invoke(this, slit, started);
            return slit;
        }

        /// <summary>The world midpoint of a slit and the surface's outward normal there.</summary>
        public Vector3 SlitMiddle(int slit) => Space.TransformPoint((Slits.FromOf(slit) + Slits.ToOf(slit)) * 0.5f);
        public Vector3 SlitNormal(int slit) => Space.TransformDirection(_slitNormal[slit]);
        public float SlitLength(int slit) => Slits.LengthOf(slit) * Space.lossyScale.x;

        void OnCollisionEnter(Collision collision)
        {
            float impulse = collision.impulse.magnitude;
            if (impulse < MinPress || collision.contactCount == 0) return;
            ContactPoint c = collision.GetContact(0);
            Press(c.point, -c.normal, impulse); // the contact normal points into this body: the surface faces the other way
        }

        void FixedUpdate()
        {
            if (stuffing == StuffingKind.None || stuffing == StuffingKind.Sand || Slits.Count == 0) return;
            StuffingPool pool = StuffingPool.Instance;
            if (pool == null) return;
            float now = Time.time;
            for (int i = 0; i < Slits.Count; i++)
            {
                bool open = now - _slitBorn[i] < PourSeconds;
                float rate = open ? StuffingSim.EmitRate(SlitLength(i), 1f, stuffingPerMetrePerSecond) : 0f;
                Vector3 n = SlitNormal(i);
                pool.Stream(_slitKey[i], stuffing, SlitMiddle(i) + n * 0.01f, n * SpillSpeed, rate);
            }
        }

        void LateUpdate()
        {
            if (!_denting || _mesh == null) return;
            float now = Time.time;
            Dents.Apply(_rest, _restNormals, _out, now);
            _mesh.vertices = _out;
            if (!Dents.Active(now))
            {
                _mesh.vertices = _rest;
                _denting = false;
            }
            _mesh.RecalculateBounds();
        }

        // the slits as one mesh: a dark strip per slit, its long edges frayed in and out, just above the surface
        void RedrawSlits()
        {
            if (_slitFilter == null)
            {
                var go = new GameObject("Slits");
                go.transform.SetParent(Space, false);
                _slitFilter = go.AddComponent<MeshFilter>();
                MeshRenderer r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = slitMaterial;
                _slitFilter.sharedMesh = new Mesh { name = "Slits" };
            }
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var rng = new System.Random(Slits.Count * 7919);
            for (int s = 0; s < Slits.Count; s++)
            {
                Vector3 a = Slits.FromOf(s), b = Slits.ToOf(s), n = _slitNormal[s];
                Vector3 along = b - a;
                float len = along.magnitude;
                if (len < 1e-5f) continue;
                Vector3 side = Vector3.Cross(n, along / len).normalized;
                int steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.01f));
                int first = vertices.Count;
                for (int k = 0; k <= steps; k++)
                {
                    float f = k / (float)steps;
                    float taper = Mathf.Sin(f * Mathf.PI); // closed at both ends
                    float w = SlitWidth * 0.5f * taper;
                    float fray1 = 1f + 0.6f * (float)(rng.NextDouble() - 0.5), fray2 = 1f + 0.6f * (float)(rng.NextDouble() - 0.5);
                    Vector3 p = a + along * f + n * SlitLift;
                    vertices.Add(p + side * (w * fray1));
                    vertices.Add(p - side * (w * fray2));
                    if (k == 0) continue;
                    int i0 = first + (k - 1) * 2;
                    triangles.Add(i0); triangles.Add(i0 + 2); triangles.Add(i0 + 1);
                    triangles.Add(i0 + 1); triangles.Add(i0 + 2); triangles.Add(i0 + 3);
                }
            }
            Mesh mesh = _slitFilter.sharedMesh;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        /// <summary>The slit strip's mesh (for tests and tools): null before the first cut.</summary>
        public Mesh SlitMesh => _slitFilter != null ? _slitFilter.sharedMesh : null;
    }
}
