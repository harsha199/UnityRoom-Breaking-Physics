using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The air in a vehicle's wheel. A blade's strike on the rubber lets it out at once; blunt blows add up until the
    /// tyre gives (a hard one counts only so much, so no tyre goes to a single blow). Thrown things do nothing: only a
    /// weapon in the hand is heard. It then hisses flat over a couple of seconds: the mesh's hub comes down, the rubber
    /// under it lies flat on the ground and bulges, and <see cref="VehicleSag"/> lets the body down with it. The wheel's
    /// own transform never moves, so its break pieces still fit. No mesh in the project is changed: a copy is bent.
    /// </summary>
    [AddComponentMenu("Rage Room/Vehicle Tyre")]
    [DisallowMultipleComponent]
    public class VehicleTyre : MonoBehaviour, IImpactCushion
    {
        [Tooltip("The axle's direction, in the wheel's own space.")]
        public Vector3 axle = Vector3.right;

        [Tooltip("Outer radius (m). 0 = half the height of the wheel's renderers.")]
        [Min(0f)] public float radius;

        [Tooltip("The rim's radius as a share of the tyre's: a strike inside it is on metal and punctures nothing.")]
        [Range(0.2f, 0.95f)] public float rimShare = 0.6f;

        [Tooltip("How far a flat lets the hub down, as a share of the rubber's height (radius less the rim's).")]
        [Range(0.1f, 0.95f)] public float dropShare = 0.7f;

        [Tooltip("How far the flattened rubber bulges out to each side (m).")]
        [Min(0f)] public float bulge = 0.03f;

        [Header("Blunt blows")]
        [Tooltip("Blows (N·s) softer than this bounce off and are forgotten.")]
        [Min(0f)] public float minBlow = 4f;
        [Tooltip("The most one blow counts for (N·s).")]
        [Min(0.1f)] public float maxPerBlow = 20f;
        [Tooltip("Blows adding up to this (N·s) burst the tyre: about two of a sledgehammer's, three of a pan's, five of a bat's.")]
        [Min(0.1f)] public float punctureImpulse = 30f;

        [Tooltip("What the glue feels of a blow on the rubber.")]
        [Range(0f, 1f)] public float rubberDamageShare = 0.25f;

        [Header("Deflating")]
        [Min(0.1f)] public float deflateSeconds = 2.6f;
        [Min(0.1f)] public float bladeDeflateSeconds = 1.8f;
        public SoundSet hiss = new SoundSet();

        /// <summary>A swing can touch the wheel more than once: strikes closer together than this are one.</summary>
        const float OneBlow = 0.15f;

        /// <summary>Punctured (it may still be going down).</summary>
        public bool Punctured { get; private set; }
        /// <summary>Flat and still.</summary>
        public bool IsFlat => Punctured && _progress >= 1f;
        /// <summary>How far the hub has come down so far (m).</summary>
        public float Drop { get; private set; }
        /// <summary>How far it comes down once flat (m).</summary>
        public float FlatDrop { get { Measure(); return (_radius - _radius * rimShare) * dropShare; } }
        public float Radius { get { Measure(); return _radius; } }
        /// <summary>The hub with air in the tyre (world).</summary>
        public Vector3 Hub { get { Measure(); return _hub; } }

        internal VehicleSag vehicle;

        Breakable _breakable;
        Rigidbody _body;
        bool _measured;
        Vector3 _hub, _axle;
        float _radius;

        struct Part
        {
            public MeshFilter filter;
            public MeshCollider hull;
            public Mesh original, hullOriginal, bent;
            public Vector3[] rest, work, world; // local at rest, local now, world at rest
        }

        Part[] _parts = new Part[0];
        float _damage, _lastBlow = float.NegativeInfinity, _progress, _seconds;
        int _loop = -1;

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            _body = GetComponent<Rigidbody>();
        }

        void OnEnable()
        {
            MeleeWeapon.AnyStruck += OnStruck;
            if (_breakable != null) _breakable.Cushion = this;
        }

        void OnDisable()
        {
            MeleeWeapon.AnyStruck -= OnStruck;
            StopHiss();
        }

        void Start() => Prepare();

        void Measure()
        {
            if (_measured) return;
            _measured = true;
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            var bounds = new Bounds(transform.position, Vector3.zero);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (i == 0) bounds = renderers[i].bounds;
                else bounds.Encapsulate(renderers[i].bounds);
            }
            _hub = bounds.center;
            _radius = radius > 0f ? radius : Mathf.Max(bounds.extents.y, 0.01f);
            _axle = transform.TransformDirection(axle).normalized;
        }

        /// <summary>The bendable copies, made once before play needs them: deflating then allocates nothing.</summary>
        void Prepare()
        {
            Measure();
            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
            var parts = new System.Collections.Generic.List<Part>(filters.Length);
            foreach (MeshFilter filter in filters)
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || filter.GetComponent<Fragment>() != null) continue;
                if (!mesh.isReadable)
                {
                    Debug.LogWarning($"'{name}': its mesh has Read/Write off, so it can't be seen to go flat. Run Tools > Rage Room > 2 again.", this);
                    continue;
                }
                var part = new Part { filter = filter, original = mesh, rest = mesh.vertices };
                part.work = (Vector3[])part.rest.Clone();
                part.world = new Vector3[part.rest.Length];
                for (int i = 0; i < part.rest.Length; i++) part.world[i] = filter.transform.TransformPoint(part.rest[i]);
                part.bent = Instantiate(mesh);
                part.bent.name = mesh.name + " (tyre)";
                part.bent.MarkDynamic();
                part.hull = filter.GetComponent<MeshCollider>();
                part.hullOriginal = part.hull != null ? part.hull.sharedMesh : null;
                parts.Add(part);
            }
            _parts = parts.ToArray();
        }

        float Radial(Vector3 point)
        {
            Vector3 from = point - _hub;
            return (from - _axle * Vector3.Dot(from, _axle)).magnitude;
        }

        /// <summary>Is this on the rubber (outside the rim)?</summary>
        public bool OnRubber(Vector3 point)
        {
            Measure();
            return Radial(point - Vector3.down * Drop) > _radius * rimShare + 0.01f;
        }

        // Torn off and rolling about, it is no longer where its hub was measured: it takes a blow whole.
        public float DamageShare(Vector3 point) => (_body == null || _body.isKinematic) && OnRubber(point) ? rubberDamageShare : 1f;

        void OnStruck(MeleeHit hit)
        {
            if (_breakable == null || hit.breakable != _breakable) return;
            Strike(hit.point, hit.impulse, hit.weapon != null && hit.weapon.TryGetComponent(out Blade _));
        }

        /// <summary>A weapon in the hand lands here. True if this is the blow that punctured the tyre.</summary>
        public bool Strike(Vector3 point, float impulse, bool bladed)
        {
            if (Punctured || !isActiveAndEnabled || !OnRubber(point)) return false;
            if (_body != null && !_body.isKinematic) return false; // torn off the car: it holds nothing up
            if (!bladed)
            {
                if (impulse < minBlow || Time.time - _lastBlow < OneBlow) return false;
                _lastBlow = Time.time;
                _damage += Mathf.Min(impulse, maxPerBlow);
                if (_damage < punctureImpulse) return false;
            }
            Puncture(bladed ? bladeDeflateSeconds : deflateSeconds);
            return true;
        }

        void Puncture(float seconds)
        {
            Punctured = true;
            _seconds = Mathf.Max(0.1f, seconds);
            _progress = 0f;
            for (int i = 0; i < _parts.Length; i++)
                if (_parts[i].filter != null) _parts[i].filter.sharedMesh = _parts[i].bent;
            _loop = ImpactAudio.RequestLoop(this, hiss, _hub, hiss != null ? hiss.volume : 0f, 1f);
            if (vehicle != null) vehicle.Wake();
        }

        void Update()
        {
            if (!Punctured || _progress >= 1f) return;
            _progress = Mathf.Min(1f, _progress + Time.deltaTime / _seconds);
            float left = 1f - _progress;
            float gone = 1f - left * left; // the pressure is highest at first, so it goes down fastest then
            Drop = FlatDrop * gone;
            Bend();
            if (_progress < 1f)
            {
                if (_loop >= 0) ImpactAudio.UpdateLoop(_loop, _hub, hiss.volume * (0.15f + 0.85f * left), 0.85f + 0.3f * left);
                return;
            }
            StopHiss();
            for (int i = 0; i < _parts.Length; i++)
            {
                MeshCollider hull = _parts[i].hull;
                if (hull == null) continue;
                _parts[i].bent.RecalculateNormals();
                hull.sharedMesh = null; // a fresh cook: the collider is the flat tyre now
                hull.sharedMesh = _parts[i].bent;
            }
        }

        /// <summary>Every vertex comes down with the hub; what would go through the ground lies on it and bulges out.</summary>
        void Bend()
        {
            float ground = _hub.y - _radius, flat = Mathf.Max(FlatDrop, 1e-4f);
            for (int p = 0; p < _parts.Length; p++)
            {
                Part part = _parts[p];
                if (part.filter == null) continue;
                Transform t = part.filter.transform;
                for (int i = 0; i < part.world.Length; i++)
                {
                    Vector3 v = part.world[i];
                    float side = Vector3.Dot(v - _hub, _axle);
                    v.y -= Drop;
                    if (v.y < ground)
                    {
                        float pressed = Mathf.Clamp01((ground - v.y) / flat);
                        v.y = ground;
                        v += _axle * (side >= 0f ? bulge * pressed : -bulge * pressed);
                    }
                    part.work[i] = t.InverseTransformPoint(v);
                }
                part.bent.vertices = part.work;
                part.bent.RecalculateBounds();
            }
        }

        void StopHiss()
        {
            if (_loop < 0) return;
            ImpactAudio.ReleaseLoop(_loop);
            _loop = -1;
        }

        /// <summary>Full of air again (Reset room).</summary>
        public void ResetToStart()
        {
            StopHiss();
            Punctured = false;
            _progress = 0f;
            _damage = 0f;
            _lastBlow = float.NegativeInfinity;
            Drop = 0f;
            for (int i = 0; i < _parts.Length; i++)
            {
                Part part = _parts[i];
                if (part.filter == null) continue;
                part.filter.sharedMesh = part.original;
                if (part.hull != null) part.hull.sharedMesh = part.hullOriginal;
                System.Array.Copy(part.rest, part.work, part.rest.Length);
                part.bent.vertices = part.work;
                part.bent.RecalculateBounds();
                part.bent.RecalculateNormals();
            }
        }

        void OnDestroy()
        {
            for (int i = 0; i < _parts.Length; i++)
                if (_parts[i].bent != null) Destroy(_parts[i].bent);
        }
    }
}
