using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A thing hung from a hook on a rope or a chain (spec §6.4): a wine bottle, the light bulb, the chandelier, the punching
    /// bag. The load swings on a <see cref="ConfigurableJoint"/> that keeps its hang point within <see cref="length"/> of the
    /// hook and leaves it free to turn; the rope itself is a <see cref="SoftCloth"/> rope pinned to the hook and to the load.
    /// A blade that cuts the rope frees the load (its joint's motions become Free) and <see cref="Released"/> fires; a chain
    /// is never cut, and a blade's edge on it clanks and sparks. If the load breaks, the rope's lower end lets go.
    /// </summary>
    [AddComponentMenu("Rage Room/Hanging Rope")]
    [DisallowMultipleComponent]
    public class HangingRope : MonoBehaviour
    {
        [Tooltip("The hung thing's body. Empty: this object's.")]
        public Rigidbody load;
        [Tooltip("Where the rope meets the load, in the load's own space.")]
        public Vector3 loadHangPoint;
        [Tooltip("The hook. Empty: a fixed hook is made 'length' above the hang point when play starts.")]
        public Transform hook;
        [Min(0.05f)] public float length = 0.6f;
        [Tooltip("Blades can cut it (never a chain).")]
        public bool cuttable = true;
        [Tooltip("A chain: drawn as links, never cut; a blade's edge clanks and sparks on it.")]
        public bool chain;
        [Tooltip("kg per metre: rope 0.05, flex 0.02, chain 0.6.")]
        [Min(0.001f)] public float kgPerMetre = 0.05f;
        public Material ropeMaterial;
        [Header("Chain (SoftBuilder fills these)")]
        public Mesh chainLinkMesh;
        public Material chainLinkMaterial;
        public ParticleSystem sparkEffect;

        /// <summary>The rope was cut (or the load broke): the load is free.</summary>
        public event System.Action Released;

        public ConfigurableJoint Joint { get; private set; }
        public SoftCloth Rope { get; private set; }
        public bool IsReleased { get; private set; }

        /// <summary>A chain link's pitch along the chain (m): the model's 40 mm less its 6 mm wire at each end.</summary>
        public const float LinkPitch = 0.028f;

        const float ClankGap = 0.15f;

        ClothSim _watched;
        System.Action<ClothTearEvent> _onTorn;
        System.Action<Vector3> _onEdge;
        System.Action<Breakable, ImpactInfo> _onBroken;
        Breakable _breakable;
        float _lastClank = -10f;
        Matrix4x4[] _links = new Matrix4x4[0];

        /// <summary>The ropes in the room, for Reset room.</summary>
        internal static readonly System.Collections.Generic.List<HangingRope> s_all = new System.Collections.Generic.List<HangingRope>();
        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        /// <summary>On its hook again after it was cut down or broke. Its load has already been put back.</summary>
        public void Rehang()
        {
            if (Joint == null) return;
            IsReleased = false;
            load.isKinematic = false;
            Joint.xMotion = Joint.yMotion = Joint.zMotion = ConfigurableJointMotion.Limited;
        }

        void Start()
        {
            if (load == null) load = GetComponent<Rigidbody>();
            if (load == null)
            {
                Debug.LogWarning($"HangingRope on {name} has no load to hang.", this);
                enabled = false;
                return;
            }
            load.isKinematic = false; // a fixture or an anchored item still swings once it is hung
            Vector3 hangWorld = load.transform.TransformPoint(loadHangPoint);
            if (hook == null)
            {
                var made = new GameObject(name + " hook");
                made.transform.position = hangWorld + Vector3.up * length;
                hook = made.transform;
            }

            Joint = load.gameObject.AddComponent<ConfigurableJoint>();
            Joint.autoConfigureConnectedAnchor = false;
            Joint.connectedBody = null; // held to the world: the connected anchor is the hook's position
            Joint.anchor = loadHangPoint;
            Joint.connectedAnchor = hook.position;
            Joint.xMotion = Joint.yMotion = Joint.zMotion = ConfigurableJointMotion.Limited;
            Joint.angularXMotion = Joint.angularYMotion = Joint.angularZMotion = ConfigurableJointMotion.Free;
            Joint.linearLimit = new SoftJointLimit { limit = length };

            BuildRope(hangWorld);

            _breakable = load.GetComponent<Breakable>();
            if (_breakable != null)
            {
                _onBroken = OnLoadBroken;
                _breakable.Broken += _onBroken;
            }
        }

        void BuildRope(Vector3 hangWorld)
        {
            var ropeObject = new GameObject(name + (chain ? " chain" : " rope"));
            ropeObject.SetActive(false); // set up before ClothWorld sees it
            Transform t = ropeObject.transform;
            Vector3 down = hangWorld - hook.position;
            float span = Mathf.Max(down.magnitude, 0.05f);
            t.position = hook.position;
            t.rotation = down.sqrMagnitude > 1e-8f ? Quaternion.FromToRotation(Vector3.down, down.normalized) : Quaternion.identity;
            ropeObject.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = ropeObject.AddComponent<MeshRenderer>();
            Rope = ropeObject.AddComponent<SoftCloth>();
            Rope.shape = ClothShapeKind.Rope;
            Rope.size = new Vector3(0f, span, 0f);
            Rope.pins = ClothPins.Ends;
            Rope.cuttable = cuttable && !chain;
            Rope.kgPerSquareMetre = kgPerMetre;
            Rope.fabric = ropeMaterial;
            Rope.highResolution = Mathf.Clamp(Mathf.RoundToInt(span / 0.03f), 8, 24);
            Rope.minResolution = 6;
            bool drawLinks = chain && chainLinkMesh != null && chainLinkMaterial != null;
            meshRenderer.enabled = !drawLinks;
            if (!drawLinks)
            {
                // a rope has no triangles of its own: draw it as a thin tube
                CordTube tube = ropeObject.AddComponent<CordTube>();
                tube.cloth = Rope;
                tube.radius = chain ? 0.01f : 0.006f;
                tube.material = ropeMaterial;
            }
            if (drawLinks) _links = new Matrix4x4[Mathf.Min(1023, Mathf.CeilToInt(span / LinkPitch) + 2)];
            ropeObject.SetActive(true);

            ClothAttachment top = hook.gameObject.AddComponent<ClothAttachment>();
            top.cloth = Rope;
            top.end = ClothAttachEnd.RopeTop;
            ClothAttachment bottom = load.gameObject.AddComponent<ClothAttachment>();
            bottom.cloth = Rope;
            bottom.end = ClothAttachEnd.RopeBottom;

            _onEdge = OnEdgeStopped;
            Rope.EdgeStopped += _onEdge;
        }

        void FixedUpdate()
        {
            ClothSim sim = Rope != null ? Rope.Sim : null;
            if (sim == null || sim == _watched) return;
            if (_onTorn == null) _onTorn = OnTorn;
            if (_watched != null) _watched.Torn -= _onTorn;
            _watched = sim;
            sim.Torn += _onTorn;
        }

        void OnDestroy()
        {
            if (_watched != null && _onTorn != null) _watched.Torn -= _onTorn;
            if (_breakable != null && _onBroken != null) _breakable.Broken -= _onBroken;
            if (Rope != null && _onEdge != null) Rope.EdgeStopped -= _onEdge;
        }

        void OnTorn(ClothTearEvent e) => Release();

        /// <summary>Frees the load: its joint stops holding it (the joint stays, its motions Free). Once.</summary>
        public void Release()
        {
            if (IsReleased) return;
            IsReleased = true;
            if (Joint != null) Joint.xMotion = Joint.yMotion = Joint.zMotion = ConfigurableJointMotion.Free;
            Released?.Invoke();
        }

        void OnLoadBroken(Breakable b, ImpactInfo info)
        {
            Release();
            ClothSim sim = Rope != null ? Rope.Sim : null;
            int last = Rope != null ? Rope.Resolution : -1; // the rope is built alone in its sim: particles 0..Resolution
            if (sim != null && last > 0 && last < sim.ParticleCount && sim.IsPinned(last))
            {
                sim.Unpin(last); // the rope's end falls with nothing on it
                sim.Wake();
            }
        }

        void OnEdgeStopped(Vector3 point)
        {
            if (Time.time - _lastClank < ClankGap) return;
            _lastClank = Time.time;
            SoftSounds.Clank(point, SoftSounds.ClankLoudImpulse);
            FxPool.Play(sparkEffect, point, Quaternion.identity);
        }

        void LateUpdate()
        {
            if (_links.Length == 0 || Rope == null || Rope.Sim == null) return;
            ClothSim sim = Rope.Sim;
            int last = Mathf.Min(Rope.Resolution, sim.ParticleCount - 1);
            int n = 0;
            float carry = 0f;
            for (int i = 0; i < last && n < _links.Length; i++)
            {
                Vector3 a = sim.Position[i], b = sim.Position[i + 1];
                Vector3 d = b - a;
                float seg = d.magnitude;
                if (seg < 1e-5f) continue;
                Vector3 dir = d / seg;
                Quaternion along = Quaternion.FromToRotation(Vector3.down, dir);
                for (float s = carry; s < seg && n < _links.Length; s += LinkPitch)
                {
                    // each link turned a quarter from the last, hanging down along the chain from its top
                    Quaternion r = along * Quaternion.AngleAxis(n % 2 == 0 ? 0f : 90f, Vector3.up) * Quaternion.Euler(180f, 0f, 0f);
                    _links[n++] = Matrix4x4.TRS(a + dir * s, r, Vector3.one);
                    carry = s + LinkPitch - seg;
                }
            }
            if (n > 0) Graphics.RenderMeshInstanced(new RenderParams(chainLinkMaterial), chainLinkMesh, 0, _links, n);
        }

        /// <summary>
        /// The load's period as a pendulum, 2π√(I / (m g d)): d from the hook to its centre of mass, I its moment about a
        /// horizontal axis through the hook (the rope taut and short against the load, as a punching bag's chain is).
        /// </summary>
        public float PendulumPeriod()
        {
            if (load == null) return 0f;
            Vector3 pivot = hook != null ? hook.position : load.transform.TransformPoint(loadHangPoint) + Vector3.up * length;
            float d = (load.worldCenterOfMass - pivot).magnitude;
            float m = load.mass, g = Physics.gravity.magnitude;
            if (d < 1e-4f || m <= 0f || g <= 0f) return 0f;
            Quaternion toLocal = Quaternion.Inverse(load.rotation * load.inertiaTensorRotation);
            Vector3 principal = load.inertiaTensor;
            float About(Vector3 axis)
            {
                Vector3 a = toLocal * axis;
                return principal.x * a.x * a.x + principal.y * a.y * a.y + principal.z * a.z * a.z;
            }
            float centre = 0.5f * (About(Vector3.right) + About(Vector3.forward));
            return 2f * Mathf.PI * Mathf.Sqrt((centre + m * d * d) / (m * g * d));
        }

        /// <summary>
        /// How far (degrees) a load swings out when struck to 'speed' m/s with its centre 'pivotToCentre' m under the hook:
        /// the height its speed can lift it, ½v² = g d (1 − cos θ). An estimate: it leaves out the spin the blow adds.
        /// </summary>
        public static float SwingDegrees(float speed, float pivotToCentre)
        {
            float g = Physics.gravity.magnitude;
            if (pivotToCentre <= 0f || g <= 0f) return 0f;
            float c = 1f - speed * speed / (2f * g * pivotToCentre);
            return Mathf.Acos(Mathf.Clamp(c, -1f, 1f)) * Mathf.Rad2Deg;
        }
    }
}
