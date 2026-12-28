using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The pool's water: a trigger box whose bodies float or sink by their density, and the wave grid they ripple.
    /// Up to <see cref="MaxFloating"/> bodies get buoyancy (sampled at 27 points each, the surface's ripple included);
    /// any more only feel water drag and sink, which keeps the water under its iPhone budget.
    /// The transform sits at the centre of the basin's floor; still water is `level` metres above it.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class WaterBody : MonoBehaviour
    {
        public const int MaxFloating = 30;
        const int MaxSinking = 64;
        const int GridCells = 128;       // along the pool's longer side
        const float SplashPerMomentum = 0.012f; // m/s of surface push per kg·m/s that hits the water
        const float WakeSpeed = 0.25f;   // m/s: slower than this a floating body leaves no wake

        [SerializeField] Vector2 size = new Vector2(3f, 2f);
        [SerializeField, Min(0.01f)] float level = 0.18f;

        /// <summary>World position and strength (kg·m/s) of anything that enters the water: splash effects and sound listen.</summary>
        public event Action<Vector3, float> Splashed;

        public WaveGrid Grid { get; private set; }
        public Vector2 Size => size;
        public int Floating => _floatingCount;
        public int Sinking => _sinkingCount;

        readonly Rigidbody[] _floating = new Rigidbody[MaxFloating];
        readonly Collider[] _floatingShape = new Collider[MaxFloating];
        readonly float[] _floatingVolume = new float[MaxFloating];
        readonly Rigidbody[] _sinking = new Rigidbody[MaxSinking];
        readonly Vector3[] _points = new Vector3[27];
        int _floatingCount, _sinkingCount;

        public void Configure(Vector2 poolSize, float stillLevel)
        {
            size = poolSize;
            level = stillLevel;
            BuildGrid();
        }

        void Awake()
        {
            if (Grid == null) BuildGrid();
        }

        void BuildGrid()
        {
            float cell = Mathf.Max(size.x, size.y) / GridCells;
            Grid = new WaveGrid(Mathf.CeilToInt(size.x / cell) + 1, Mathf.CeilToInt(size.y / cell) + 1, cell);
        }

        /// <summary>World position of the grid's first node (the pool's -x, -z corner at still-water height).</summary>
        public Vector3 Origin => transform.position + new Vector3(-size.x * 0.5f, level, -size.y * 0.5f);
        public float StillLevel => transform.position.y + level;

        public bool Contains(Vector3 world)
        {
            Vector3 d = world - transform.position;
            return Mathf.Abs(d.x) <= size.x * 0.5f && Mathf.Abs(d.z) <= size.y * 0.5f && d.y <= level + 0.5f && d.y >= -0.05f;
        }

        public Vector2 Local(Vector3 world) => new Vector2(world.x - Origin.x, world.z - Origin.z);

        /// <summary>World height of the surface right now at a point over the pool.</summary>
        public float SurfaceHeight(Vector3 world)
        {
            if (Grid == null) BuildGrid();
            Vector2 p = Local(world);
            return StillLevel + Grid.Height(p.x, p.y);
        }

        /// <summary>Pushes the surface at a world point: a footstep, a swing through the water.</summary>
        public void Ripple(Vector3 world, float radius, float push)
        {
            if (Grid == null) BuildGrid();
            Grid.Disturb(Local(world), radius, push);
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.attachedRigidbody != null) Track(other.attachedRigidbody);
        }

        void OnTriggerExit(Collider other)
        {
            if (other.attachedRigidbody != null) Untrack(other.attachedRigidbody);
        }

        /// <summary>A body has entered the water: it splashes, then floats (while there is room) or sinks.</summary>
        public void Track(Rigidbody body)
        {
            if (body == null || body.isKinematic || IndexOf(_floating, _floatingCount, body) >= 0 || IndexOf(_sinking, _sinkingCount, body) >= 0) return;
            if (Grid == null) BuildGrid();
            if (_floatingCount < MaxFloating)
            {
                Collider shape = body.GetComponentInChildren<Collider>();
                _floating[_floatingCount] = body;
                _floatingShape[_floatingCount] = shape;
                _floatingVolume[_floatingCount] = VolumeOf(body, shape);
                _floatingCount++;
            }
            else if (_sinkingCount < MaxSinking) _sinking[_sinkingCount++] = body;

            float momentum = body.mass * body.linearVelocity.magnitude;
            Vector3 at = body.worldCenterOfMass;
            Grid.Disturb(Local(at), 0.05f + 0.1f * Mathf.Min(1f, momentum), SplashPerMomentum * momentum + 0.01f);
            Splashed?.Invoke(new Vector3(at.x, StillLevel, at.z), momentum);
        }

        public void Untrack(Rigidbody body)
        {
            int i = IndexOf(_floating, _floatingCount, body);
            if (i >= 0)
            {
                _floatingCount--;
                _floating[i] = _floating[_floatingCount]; _floatingShape[i] = _floatingShape[_floatingCount]; _floatingVolume[i] = _floatingVolume[_floatingCount];
                _floating[_floatingCount] = null; _floatingShape[_floatingCount] = null;
                return;
            }
            i = IndexOf(_sinking, _sinkingCount, body);
            if (i >= 0) { _sinkingCount--; _sinking[i] = _sinking[_sinkingCount]; _sinking[_sinkingCount] = null; }
        }

        static int IndexOf(Rigidbody[] list, int count, Rigidbody body)
        {
            for (int i = 0; i < count; i++) if (ReferenceEquals(list[i], body)) return i;
            return -1;
        }

        /// <summary>The water's volume for a body: its material's real volume when the kit knows it, else its collider's box.</summary>
        static float VolumeOf(Rigidbody body, Collider shape)
        {
            RealBody real = body.GetComponent<RealBody>();
            if (real != null && real.massProperties.volume > 0f) return real.massProperties.volume;
            if (shape == null) return body.mass / Buoyancy.WaterDensity;
            Vector3 s = shape.bounds.size;
            return s.x * s.y * s.z;
        }

        const float ShimmerEvery = 0.12f;  // s between the faint pushes that keep real water from going glassy flat
        const float ShimmerPush = 0.06f;   // m/s, either way, so the level doesn't creep
        const float ShimmerRadius = 0.14f; // m
        float _shimmerClock;
        uint _shimmerSeed = 2463534242u;

        float Next01()
        {
            _shimmerSeed ^= _shimmerSeed << 13; _shimmerSeed ^= _shimmerSeed >> 17; _shimmerSeed ^= _shimmerSeed << 5;
            return (_shimmerSeed & 0xFFFFFF) / 16777216f;
        }

        /// <summary>Indoor water is never still (air, the pump, the building): tiny random pushes keep a millimetre shimmer
        /// on it, so its surface always catches the light. Damping keeps it from building up.</summary>
        void Shimmer(float dt)
        {
            _shimmerClock += dt;
            while (_shimmerClock >= ShimmerEvery)
            {
                _shimmerClock -= ShimmerEvery;
                var at = new Vector2(Next01() * size.x, Next01() * size.y);
                Grid.Disturb(at, ShimmerRadius, (Next01() * 2f - 1f) * ShimmerPush);
            }
        }

        void FixedUpdate() => Simulate(Time.deltaTime);

        /// <summary>One physics step of the water: the waves move on, floating bodies get lift and drag, sinking ones drag.</summary>
        public void Simulate(float dt)
        {
            if (Grid == null) BuildGrid();
            Shimmer(dt);
            Grid.Advance(dt);
            Vector3 origin = Origin;
            float still = StillLevel;
            for (int i = _floatingCount - 1; i >= 0; i--)
            {
                Rigidbody body = _floating[i];
                Collider shape = _floatingShape[i];
                if (body == null || shape == null) { Untrack(body); continue; }
                Bounds box = shape.bounds;
                // Unity sends no trigger exit for a body that is switched off (the debris pool took it back) or moved
                // away (reused elsewhere): let go of it here, or dead bodies would keep the 30 places forever.
                if (!shape.enabled || !body.gameObject.activeInHierarchy || !Contains(box.center)) { Untrack(body); continue; }
                float half = Buoyancy.BoxPoints(box, _points);
                float fraction = Buoyancy.Submerged(_points, _points.Length, Grid, origin, still, half);
                if (fraction <= 0f || body.isKinematic) continue; // a held or parked body: the water can't push it
                Vector3 velocity = body.linearVelocity;
                Vector3 s = box.size;
                float area = Mathf.Max(s.x * s.z, Mathf.Max(s.x * s.y, s.y * s.z));
                body.AddForce(Buoyancy.Lift(_floatingVolume[i], fraction) + Buoyancy.Drag(velocity, fraction, area));
                body.angularVelocity *= Mathf.Max(0f, 1f - Buoyancy.AngularDamping * fraction * dt);
                if (fraction < 1f && velocity.sqrMagnitude > WakeSpeed * WakeSpeed)
                    Grid.Disturb(Local(box.center), Mathf.Max(0.04f, Mathf.Min(s.x, s.z) * 0.5f), 0.002f * velocity.magnitude);
            }
            for (int i = _sinkingCount - 1; i >= 0; i--)
            {
                Rigidbody body = _sinking[i];
                if (body == null || !body.gameObject.activeInHierarchy || !Contains(body.worldCenterOfMass)) { Untrack(body); continue; }
                if (body.isKinematic) continue;
                Vector3 velocity = body.linearVelocity;
                body.AddForce(Buoyancy.Drag(velocity, 1f, 0.01f));
            }
        }
    }
}
