using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Extended position-based dynamics for one cloth (spec §6.4): particles, distance links, pins, gravity, air drag and
    /// lift, damping. Plain C# over flat arrays sized once at build time, so a step allocates nothing and a later Burst job
    /// per cloth is a drop-in. It knows no Unity object beyond the maths types.
    /// </summary>
    public sealed class ClothSim
    {
        public readonly ClothSettings settings;

        public readonly Vector3[] Position, Previous, Velocity;
        public readonly Vector2[] Uv;
        public readonly float[] InvMass;
        /// <summary>Which sub-mesh (fabric) each particle is drawn in: 0 unless a builder says otherwise; a split keeps its original's.</summary>
        public readonly byte[] Group;
        public readonly ClothLink[] Links;
        /// <summary>Three particle indices per triangle.</summary>
        public readonly int[] Triangles;

        public int ParticleCount { get; private set; }
        public int LinkCount { get; private set; }
        public int TriangleCount { get; private set; }
        public int ParticleCapacity => Position.Length;

        readonly float[] _mass;
        readonly bool[] _pinned;
        readonly Vector3[] _pinTarget;
        readonly Vector3[] _aero;

        // long-range tethers (Kim, Chentanez & Müller 2012): each free particle may be no farther from its nearest pin
        // than the distance along the cloth, so hanging cloth and rope cannot stretch however few the substeps
        readonly int[] _tetherPin;
        readonly float[] _tetherLength;
        readonly int[] _adjStart, _adjNext, _adjTo;
        readonly float[] _adjLength;
        readonly int[] _heap;
        bool _tethersDirty;
        /// <summary>Newton steps per substep on each chain; two keep a rope exact at two substeps.</summary>
        const int ChainNewtonSteps = 2;

        // pressure: one XPBD volume constraint over every triangle (a pillow, a cushion)
        readonly Vector3[] _volumeGrad;
        float _pressureLambda, _deflatePerSecond;
        // P·h: times ∂V/∂x_i (an area vector) it is the impulse the fill gives particle i this substep
        float _pressureImpulse;

        /// <summary>True for a closed shape that holds its volume (set by <see cref="EnablePressure"/>).</summary>
        public bool HasPressure { get; private set; }
        /// <summary>The volume the shape holds at full pressure (m³).</summary>
        public float RestVolume { get; private set; }
        /// <summary>1 = full; falls to 0 while deflating. The shape holds PressureScale × RestVolume.</summary>
        public float PressureScale { get; private set; } = 1f;

        // cuts and tears
        readonly bool[] _removed, _pushed;
        readonly ClothPieces _pieces = new ClothPieces();
        bool _piecesDirty = true, _hadTriangles, _anyPushed;
        // seconds left in which stretch can't tear: a blunt shape touched the cloth (§6.4: a bat or a stone never tears it)
        float _bluntGrace;
        const float BluntGraceSeconds = 0.3f;
        readonly List<int> _touched = new List<int>(256), _tris = new List<int>(32), _fan = new List<int>(32), _fanSize = new List<int>(32),
            _dropTris = new List<int>(64), _tearScratch = new List<int>(128), _ring = new List<int>(32);
        readonly HashSet<int> _touchedSet = new HashSet<int>();
        readonly HashSet<long> _stretchPairs = new HashSet<long>();

        /// <summary>Raised after a cut or tear (and, with links = 0, for each scrap too small to keep).</summary>
        public event System.Action<ClothTearEvent> Torn;

        /// <summary>Particles left for splitting the mesh along cuts; set by the owner (Task 2.1). At 0 a cut deletes triangles instead.</summary>
        public int SplitHeadroom;

        /// <summary>The separate pieces the cloth is in, rebuilt after any cut or tear.</summary>
        // sleep and settling (§6.4, §6.13): a cloth whose every particle has stayed below sleepSpeed for sleepTime sleeps
        // until Wake(); an unpinned piece lying still on the floor is frozen in place ("settled") and costs nothing
        readonly float[] _still;
        readonly bool[] _onFloor, _frozen;
        readonly int[] _pieceFlags;
        bool _anyFrozen;
        readonly bool[] _calm;
        readonly float[] _pieceFastest;
        Vector3 _frozenMin, _frozenMax, _sleepMin, _sleepMax;

        /// <summary>True while the cloth sleeps: Step returns at once until <see cref="Wake"/> or a shape overlaps it.</summary>
        public bool Asleep { get; private set; }

        /// <summary>The fastest particle's speed (m/s) after the last step, and which particle it is; 0 and -1 asleep.</summary>
        public float PeakSpeed { get; private set; }
        public int PeakParticle { get; private set; } = -1;

        /// <summary>Goes up whenever particles, links or triangles change (adds, cuts, tears); mesh writers compare it.</summary>
        public int TopologyVersion { get; private set; }

        /// <summary>Particles the next step will simulate: 0 asleep, else all but removed and settled ones.</summary>
        public int ActiveParticles
        {
            get
            {
                if (Asleep) return 0;
                int n = 0;
                for (int i = 0; i < ParticleCount; i++) if (!_removed[i] && !_frozen[i]) n++;
                return n;
            }
        }

        /// <summary>True for a particle in a piece that has settled on the floor and is no longer simulated.</summary>
        public bool IsSettled(int i) => _frozen[i];

        /// <summary>Wakes a sleeping cloth and its settled pieces; their still timers start again.</summary>
        public void Wake()
        {
            Asleep = false;
            System.Array.Clear(_calm, 0, ParticleCount);
            System.Array.Clear(_still, 0, ParticleCount);
            if (!_anyFrozen) return;
            _anyFrozen = false;
            for (int i = 0; i < ParticleCount; i++)
            {
                if (!_frozen[i]) continue;
                _frozen[i] = false;
                InvMass[i] = _pinned[i] || _removed[i] ? 0f : 1f / _mass[i];
            }
        }

        /// <summary>True when any shape other than a plane reaches into the cloth's bounds (a cheap test used to wake it).</summary>
        public bool Overlaps(ClothColliders colliders)
        {
            if (colliders == null || ParticleCount == 0) return false;
            UpdateShapeMargin();
            Vector3 lo, hi;
            if (Asleep) { lo = _sleepMin; hi = _sleepMax; }
            else if (!Bounds(false, out lo, out hi)) return false;
            return OverlapsBox(colliders, lo, hi, 0f);
        }

        bool Bounds(bool frozenOnly, out Vector3 lo, out Vector3 hi)
        {
            lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            hi = -lo;
            bool any = false;
            for (int i = 0; i < ParticleCount; i++)
            {
                if (_removed[i] || (frozenOnly && !_frozen[i])) continue;
                lo = Vector3.Min(lo, Position[i]);
                hi = Vector3.Max(hi, Position[i]);
                any = true;
            }
            return any;
        }

        bool OverlapsBox(ClothColliders c, Vector3 lo, Vector3 hi, float dt)
        {
            float pad = settings.thickness;
            for (int k = 0; k < c.Count; k++)
            {
                Vector3 cmin, cmax;
                switch (c.Kind[k])
                {
                    case ClothColliderKind.Sphere:
                    {
                        Vector3 r = Vector3.one * Round(c, k);
                        cmin = c.A[k] - r; cmax = c.A[k] + r;
                        break;
                    }
                    case ClothColliderKind.Capsule:
                    {
                        Vector3 r = Vector3.one * Round(c, k);
                        cmin = Vector3.Min(c.A[k], c.B[k]) - r; cmax = Vector3.Max(c.A[k], c.B[k]) + r;
                        break;
                    }
                    case ClothColliderKind.Box:
                    {
                        Quaternion q = c.Rotation[k];
                        Vector3 h = c.B[k];
                        Vector3 e = Abs(q * Vector3.right) * h.x + Abs(q * Vector3.up) * h.y + Abs(q * Vector3.forward) * h.z;
                        cmin = c.A[k] - e; cmax = c.A[k] + e;
                        break;
                    }
                    default: continue;
                }
                Vector3 move = c.Velocity[k] * dt;
                cmin = Vector3.Min(cmin, cmin + move);
                cmax = Vector3.Max(cmax, cmax + move);
                if (cmin.x - pad > hi.x || cmax.x + pad < lo.x) continue;
                if (cmin.y - pad > hi.y || cmax.y + pad < lo.y) continue;
                if (cmin.z - pad > hi.z || cmax.z + pad < lo.z) continue;
                return true;
            }
            return false;
        }

        internal static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>After a step: still timers, falling asleep, and freezing pieces that lie still on the floor.</summary>
        void UpdateRest(float dt)
        {
            float sleepSq = settings.sleepSpeed * settings.sleepSpeed, sleepTime = settings.sleepTime;
            bool allStill = true, anyRested = false;
            float peakSq = 0f;
            int peak = -1;
            for (int i = 0; i < ParticleCount; i++)
            {
                if (_removed[i] || _frozen[i]) continue;
                float speedSq = Velocity[i].sqrMagnitude;
                if (speedSq > peakSq) { peakSq = speedSq; peak = i; }
                if (speedSq < sleepSq) _still[i] += dt; else _still[i] = 0f;
                if (_still[i] < sleepTime) allStill = false;
                else if (!_pinned[i] && _onFloor[i]) anyRested = true;
            }
            PeakSpeed = Mathf.Sqrt(peakSq);
            PeakParticle = peak;
            if (allStill)
            {
                Asleep = true;
                PeakSpeed = 0f;
                PeakParticle = -1;
                System.Array.Clear(Velocity, 0, ParticleCount);
                Bounds(false, out _sleepMin, out _sleepMax);
                return;
            }
            // per piece: is any particle still moving (bit 1), does it touch the floor (bit 2), and its fastest speed
            ClothPieces pieces = Pieces;
            System.Array.Clear(_pieceFlags, 0, pieces.Count);
            System.Array.Clear(_pieceFastest, 0, pieces.Count);
            for (int i = 0; i < ParticleCount; i++)
            {
                if (_removed[i] || _frozen[i]) continue;
                int k = pieces.PieceOf(i);
                if (k < 0) continue;
                if (_still[i] < sleepTime) _pieceFlags[k] |= 1;
                if (_onFloor[i]) _pieceFlags[k] |= 2;
                float vsq = Velocity[i].sqrMagnitude;
                if (vsq > _pieceFastest[k]) _pieceFastest[k] = vsq;
            }
            float calmSq = settings.restSpeed * settings.restSpeed;
            bool froze = false;
            for (int i = 0; i < ParticleCount; i++)
            {
                if (_removed[i] || _frozen[i]) continue;
                int k = pieces.PieceOf(i);
                if (k < 0) { _calm[i] = false; continue; }
                // a piece moving slower than restSpeed everywhere is calm and gets restDamping (a swaying curtain doesn't
                // slow a strip that has already landed)
                _calm[i] = _pieceFastest[k] < calmSq;
                if (!anyRested || _pieceFlags[k] != 2 || pieces.IsPinned(k)) continue;
                _frozen[i] = true;
                InvMass[i] = 0f;
                Velocity[i] = Vector3.zero;
                Previous[i] = Position[i];
                froze = true;
            }
            if (froze) { _anyFrozen = true; Bounds(true, out _frozenMin, out _frozenMax); }
        }

        public ClothPieces Pieces { get { if (_piecesDirty) { _pieces.Rebuild(this); _piecesDirty = false; } return _pieces; } }

        /// <summary>True for a particle taken out of the solver (part of a scrap too small to keep).</summary>
        public bool IsRemoved(int i) => _removed[i];

        // chains (ropes): runs of stretch links end to end, solved directly each substep (tridiagonal, Thomas algorithm)
        int[] _chainFirst = new int[4], _chainLength = new int[4];
        int _chainCount;
        readonly float[] _triDiag, _triUpper, _triRhs;
        readonly Vector3[] _triNormal;

        public ClothSim(int particleCapacity, int linkCapacity, int triangleCapacity, ClothSettings settings)
        {
            this.settings = settings ?? new ClothSettings();
            Position = new Vector3[particleCapacity];
            Previous = new Vector3[particleCapacity];
            Velocity = new Vector3[particleCapacity];
            Uv = new Vector2[particleCapacity];
            InvMass = new float[particleCapacity];
            Group = new byte[particleCapacity];
            _mass = new float[particleCapacity];
            _pinned = new bool[particleCapacity];
            _pinTarget = new Vector3[particleCapacity];
            _aero = new Vector3[particleCapacity];
            Links = new ClothLink[linkCapacity];
            Triangles = new int[triangleCapacity * 3];
            _tetherPin = new int[particleCapacity];
            _tetherLength = new float[particleCapacity];
            _adjStart = new int[particleCapacity];
            _adjNext = new int[linkCapacity * 2];
            _adjTo = new int[linkCapacity * 2];
            _adjLength = new float[linkCapacity * 2];
            _heap = new int[linkCapacity * 2 + particleCapacity];
            _triDiag = new float[linkCapacity];
            _triUpper = new float[linkCapacity];
            _triRhs = new float[linkCapacity];
            _triNormal = new Vector3[linkCapacity];
            _volumeGrad = new Vector3[particleCapacity];
            _removed = new bool[particleCapacity];
            _pushed = new bool[particleCapacity];
            _still = new float[particleCapacity];
            _onFloor = new bool[particleCapacity];
            _frozen = new bool[particleCapacity];
            _pieceFlags = new int[particleCapacity];
            _pieceFastest = new float[particleCapacity];
            _calm = new bool[particleCapacity];
            _live = new int[linkCapacity];
            _overTime = new float[linkCapacity];
            _pa = new int[linkCapacity];
            _pb = new int[linkCapacity];
            _prest = new float[linkCapacity];
            _pcomp = new float[linkCapacity];
            _pcompress = new float[linkCapacity];
        }

        /// <summary>Signed volume enclosed by the triangles (m³); positive when they wind outward.</summary>
        public float Volume()
        {
            double v = 0;
            for (int t = 0; t < TriangleCount * 3; t += 3)
                v += Vector3.Dot(Position[Triangles[t]], Vector3.Cross(Position[Triangles[t + 1]], Position[Triangles[t + 2]]));
            return (float)(v / 6.0);
        }

        /// <summary>Makes the triangles a closed shape that holds the volume it has now.</summary>
        public void EnablePressure()
        {
            HasPressure = true;
            RestVolume = Volume();
            PressureScale = 1f;
            _deflatePerSecond = 0f;
        }

        /// <summary>The pressure falls linearly to nothing over <paramref name="seconds"/> (a burst seam, a slash).</summary>
        public void StartDeflating(float seconds)
        {
            if (!HasPressure) return;
            Wake();
            _deflatePerSecond = seconds > 0f ? PressureScale / seconds : float.PositiveInfinity;
        }

        /// <summary>
        /// Marks <paramref name="count"/> links from <paramref name="firstLink"/> as one chain (each link's b is the next
        /// link's a). A chain is solved exactly every substep, so a rope or clothesline does not stretch under its tension.
        /// </summary>
        public void AddChain(int firstLink, int count)
        {
            if (_chainCount == _chainFirst.Length)
            {
                System.Array.Resize(ref _chainFirst, _chainCount * 2);
                System.Array.Resize(ref _chainLength, _chainCount * 2);
            }
            _chainFirst[_chainCount] = firstLink;
            _chainLength[_chainCount++] = count;
        }

        public int AddParticle(Vector3 position, float mass, Vector2 uv)
        {
            int i = ParticleCount++;
            Position[i] = Previous[i] = position;
            _still[i] = 0f;
            _frozen[i] = false;
            _calm[i] = false;
            Velocity[i] = Vector3.zero;
            Uv[i] = uv;
            Group[i] = 0;
            _mass[i] = Mathf.Max(mass, 1e-6f);
            InvMass[i] = 1f / _mass[i];
            _pinned[i] = false;
            _removed[i] = false;
            _piecesDirty = true; TopologyVersion++;
            return i;
        }

        /// <summary>A link between two particles; its rest length is their distance now, its compliance the settings' for its kind.</summary>
        public int AddLink(int a, int b, LinkKind kind, int mid = -1, bool cuttable = true)
        {
            int l = LinkCount++;
            _overTime[l] = 0f;
            _tethersDirty = true;
            _piecesDirty = true; TopologyVersion++;
            Links[l] = new ClothLink
            {
                a = a, b = b, mid = mid, kind = kind, cuttable = cuttable, alive = true,
                rest = (Position[a] - Position[b]).magnitude,
                compliance = settings.ComplianceFor(kind),
            };
            return l;
        }

        public void AddTriangle(int a, int b, int c)
        {
            _hadTriangles = true;
            _piecesDirty = true; TopologyVersion++;
            int t = TriangleCount++ * 3;
            Triangles[t] = a;
            Triangles[t + 1] = b;
            Triangles[t + 2] = c;
        }

        public float MassOf(int i) => _mass[i];

        /// <summary>Sets a particle's mass (builders lump the cloth's area onto its particles after the triangles exist).</summary>
        public void SetMass(int i, float mass)
        {
            if (_frozen[i]) Wake();
            _mass[i] = Mathf.Max(mass, 1e-6f);
            if (!_pinned[i]) InvMass[i] = 1f / _mass[i];
        }

        /// <summary>The pin particle <paramref name="i"/> is tethered to, or −1; and the tether's length (distance along the cloth).</summary>
        public int TetherOf(int i, out float length)
        {
            if (_tethersDirty) RebuildTethers();
            length = _tetherLength[i];
            return _tetherPin[i];
        }

        /// <summary>Call after editing <see cref="Links"/> directly (a tear, a new rest length): tethers, pieces and the
        /// solver's link order are rebuilt before the next step.</summary>
        public void MarkTopologyChanged() { _tethersDirty = true; _piecesDirty = true; TopologyVersion++; }

        public void Pin(int i, Vector3 target)
        {
            Wake();
            _pinned[i] = true;
            _pinTarget[i] = target;
            InvMass[i] = 0f;
            Position[i] = Previous[i] = target;
            Velocity[i] = Vector3.zero;
            _tethersDirty = true;
            _piecesDirty = true; TopologyVersion++;
        }

        public void SetPinTarget(int i, Vector3 target)
        {
            if (_pinTarget[i] != target && Asleep) Wake();
            _pinTarget[i] = target;
        }

        public void Unpin(int i)
        {
            Wake();
            _pinned[i] = false;
            InvMass[i] = 1f / _mass[i];
            _tethersDirty = true;
        }

        public bool IsPinned(int i) => _pinned[i];

        /// <summary>One step of <paramref name="dt"/> seconds in settings.substeps substeps. <paramref name="colliders"/> may be null.</summary>
        // shapes whose swept bounds reach the cloth's this step; the rest are skipped by every collision pass
        bool[] _near = new bool[16];

        /// <summary>Marks the colliders that can reach the cloth during a step of dt; false when none can.</summary>
        bool MarkNear(ClothColliders c, float dt)
        {
            if (c == null || c.Count == 0) return false;
            if (_near.Length < c.Count) _near = new bool[System.Math.Max(c.Count, _near.Length * 2)];
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            float fastest = 0f;
            bool anyParticle = false;
            for (int i = 0; i < ParticleCount; i++)
            {
                if (_removed[i] || _frozen[i]) continue;
                lo = Vector3.Min(lo, Position[i]);
                hi = Vector3.Max(hi, Position[i]);
                float vsq = Velocity[i].sqrMagnitude;
                if (vsq > fastest) fastest = vsq;
                anyParticle = true;
            }
            if (!anyParticle) return false;
            // how far a particle can get this step on its own: its speed plus what gravity adds, and a centimetre;
            // anything a shape pushes it further is covered by that shape's own sweep
            float pad = settings.thickness + (Mathf.Sqrt(fastest) + settings.gravity.magnitude * dt) * dt + 0.01f;
            lo -= new Vector3(pad, pad, pad);
            hi += new Vector3(pad, pad, pad);
            Vector3 centre = (lo + hi) * 0.5f, extent = (hi - lo) * 0.5f;
            bool any = false;
            for (int k = 0; k < c.Count; k++)
            {
                bool near;
                if (c.Kind[k] == ClothColliderKind.Plane)
                {
                    Vector3 n = c.A[k];
                    float reach = Mathf.Abs(n.x) * extent.x + Mathf.Abs(n.y) * extent.y + Mathf.Abs(n.z) * extent.z;
                    near = Vector3.Dot(n, centre) - reach < c.Size[k];
                }
                else
                {
                    Vector3 e;
                    if (c.Kind[k] == ClothColliderKind.Box)
                    {
                        Quaternion q = c.Rotation[k];
                        Vector3 hb = c.B[k];
                        e = Abs(q * Vector3.right) * hb.x + Abs(q * Vector3.up) * hb.y + Abs(q * Vector3.forward) * hb.z;
                    }
                    else e = Vector3.one * Round(c, k);
                    Vector3 move = c.Velocity[k] * dt;
                    Vector3 b = c.Kind[k] == ClothColliderKind.Capsule ? c.B[k] : c.A[k];
                    if (c.Kind[k] == ClothColliderKind.Box) b = c.A[k];
                    Vector3 cmin = Vector3.Min(Vector3.Min(c.A[k], b), Vector3.Min(c.A[k] + move, b + move)) - e;
                    Vector3 cmax = Vector3.Max(Vector3.Max(c.A[k], b), Vector3.Max(c.A[k] + move, b + move)) + e;
                    near = cmin.x <= hi.x && cmax.x >= lo.x && cmin.y <= hi.y && cmax.y >= lo.y && cmin.z <= hi.z && cmax.z >= lo.z;
                }
                _near[k] = near;
                any |= near;
            }
            return any;
        }

        public void Step(float dt, ClothColliders colliders)
        {
            if (dt <= 0f || ParticleCount == 0) return;
            UpdateShapeMargin();
            if (Asleep)
            {
                // a shape that will reach the cloth at any time during this step wakes it (a thrown stone crosses a
                // curtain in one step)
                if (colliders == null || !OverlapsBox(colliders, _sleepMin, _sleepMax, dt)) return;
                Wake();
            }
            else if (_anyFrozen && colliders != null && OverlapsBox(colliders, _frozenMin, _frozenMax, dt)) Wake();
            if (_tethersDirty) RebuildTethers();
            if (_deflatePerSecond > 0f) PressureScale = Mathf.Max(0f, PressureScale - _deflatePerSecond * dt);
            int substeps = Mathf.Max(1, settings.substeps);
            float h = dt / substeps;
            if (colliders != null) System.Array.Clear(colliders.PushedMomentum, 0, colliders.Count);
            System.Array.Clear(_pushed, 0, ParticleCount);
            _anyPushed = false;
            System.Array.Clear(_onFloor, 0, ParticleCount);
            bool any = MarkNear(colliders, dt);
            // air forces change slowly next to a substep: once per step, from the velocities the step starts with
            Aerodynamics();
            for (int s = 0; s < substeps; s++)
            {
                Predict(h);
                _pressureLambda = 0f;
                if (HasPressure) SolvePressure(h);
                SolveLinks(h);
                for (int it = 0; it < ChainNewtonSteps; it++) for (int c = 0; c < _chainCount; c++) SolveChain(_chainFirst[c], _chainLength[c]);
                // bodies push first; then the cloth's pins and the static room get the last word, and whatever a body is
                // still pressing into is held by them, so the body is held back
                if (any) Collide(colliders, h * s, h * (s + 1), h, true);
                SolveTethers(h);
                if (any) { Collide(colliders, h * s, h * (s + 1), h, false); HoldBodies(colliders, h * (s + 1), h); }
                UpdateVelocities(h);
            }
            _bluntGrace = _anyPushed ? BluntGraceSeconds : Mathf.Max(0f, _bluntGrace - dt);
            if (_bluntGrace <= 0f) TearOverstretchedInternal(dt);
            else System.Array.Clear(_overTime, 0, LinkCount);
            if (!Asleep) UpdateRest(dt);
        }

        // ---- the substep ---------------------------------------------------------------------------------------------

        /// <summary>
        /// Air drag and lift per triangle (spec §6.13): F = ½ρC_d·A·(v·n)² against the normal velocity, and C_l times that
        /// along the in-plane velocity, split over the triangle's three particles. Stored as forces in _aero.
        /// </summary>
        void Aerodynamics()
        {
            System.Array.Clear(_aero, 0, ParticleCount);
            float k = 0.5f * settings.airDensity, dragC = settings.dragCoefficient, liftC = settings.liftCoefficient;
            for (int t = 0; t < TriangleCount * 3; t += 3)
            {
                int a = Triangles[t], b = Triangles[t + 1], c = Triangles[t + 2];
                Vector3 cross = Vector3.Cross(Position[b] - Position[a], Position[c] - Position[a]);
                float c2 = cross.sqrMagnitude;
                if (c2 < 1e-24f) continue;
                Vector3 v = (Velocity[a] + Velocity[b] + Velocity[c]) * (1f / 3f);
                // with cross = 2A·n: ½ρ·A·(v·n)² = ½ρ·½(v·cross)²/|cross|, so the drag needs no square root
                float vc = Vector3.Dot(v, cross);
                if (vc == 0f) continue;
                float invC2 = 1f / c2;
                float pressureTimesC = k * 0.5f * vc * vc;                 // pressure × |cross|
                // drag along −n·sign(v·n): −Cd·pressure·cross/|cross| = −Cd·(pressure×|cross|)·cross/|cross|²
                Vector3 force = cross * (-(vc > 0f ? 1f : -1f) * dragC * pressureTimesC * invC2);
                Vector3 tangential = v - cross * (vc * invC2);
                float t2 = tangential.sqrMagnitude;
                // lift against the in-plane velocity: Cl·pressure / |t|, with pressure = (pressure×|cross|)/|cross|
                if (t2 > 1e-12f) force -= tangential * (liftC * pressureTimesC / Mathf.Sqrt(c2 * t2));
                force *= 1f / 3f;
                _aero[a] += force;
                _aero[b] += force;
                _aero[c] += force;
            }
        }

        void Predict(float h)
        {
            float keep = Mathf.Max(0f, 1f - settings.damping * h), keepCalm = Mathf.Max(0f, 1f - (settings.damping + settings.restDamping) * h);
            float max = settings.maxSpeed;
            Vector3 gravityH = settings.gravity * h;
            for (int i = 0; i < ParticleCount; i++)
            {
                if (_frozen[i]) { Previous[i] = Position[i]; continue; }
                if (_pinned[i])
                {
                    Previous[i] = Position[i];
                    Position[i] = _pinTarget[i];
                    continue;
                }
                Vector3 v = Velocity[i];
                // the air can stop a particle relative to it, never push it backwards past that
                Vector3 dvAir = _aero[i] * (InvMass[i] * h);
                float vsq = v.sqrMagnitude, dsq = dvAir.sqrMagnitude;
                if (dsq > vsq && dsq > 0f) dvAir *= Mathf.Sqrt(vsq / dsq);
                v += gravityH + dvAir;
                v *= _calm[i] ? keepCalm : keep;
                float sq = v.sqrMagnitude;
                if (sq > max * max) v *= max / Mathf.Sqrt(sq);
                Previous[i] = Position[i];
                Position[i] += v * h;
            }
        }

        // the solver's hot link data, packed: the live links in their creation order (a Gauss–Seidel sweep that carries a
        // correction along a whole row, which is what lets a cloth catch a stone in three substeps), but taken from
        // LinkLanes contiguous blocks in turn, so consecutive links rarely share a particle and the CPU overlaps them
        // instead of each one waiting on the last one's write
        const int LinkLanes = 4;
        readonly int[] _pa, _pb, _live;
        readonly float[] _overTime;
        readonly float[] _prest, _pcomp, _pcompress;
        int _packedCount, _orderVersion = -1, _orderCount = -1;

        // Cloth collides at its particles. A sphere or capsule thinner than the gaps between them (a 7 cm stone, a
        // blade's flat, against a curtain whose particles are 7–10 cm apart) would pass between them, so to the cloth
        // it is at least half a cell thick, whatever the resolution.
        float _shapeMargin;
        int _marginVersion = -1, _marginCount = -1;

        float Round(ClothColliders c, int k)
        {
            ClothColliderKind kind = c.Kind[k];
            return kind == ClothColliderKind.Sphere || kind == ClothColliderKind.Capsule ? Mathf.Max(c.Size[k], _shapeMargin) : c.Size[k];
        }

        void UpdateShapeMargin()
        {
            if (_marginVersion == TopologyVersion && _marginCount == LinkCount) return;
            _marginVersion = TopologyVersion;
            _marginCount = LinkCount;
            double sum = 0;
            int n = 0;
            for (int l = 0; l < LinkCount; l++)
                if (Links[l].alive && Links[l].kind == LinkKind.Stretch) { sum += Links[l].rest; n++; }
            _shapeMargin = n > 0 ? (float)(0.5 * sum / n) : 0f;
        }

        void PackLinks()
        {
            int live = 0;
            for (int l = 0; l < LinkCount; l++) if (Links[l].alive) _live[live++] = l;
            int block = (live + LinkLanes - 1) / LinkLanes, o = 0;
            for (int j = 0; j < block; j++)
                for (int lane = 0; lane < LinkLanes; lane++)
                {
                    int src = lane * block + j;
                    if (src >= live) continue;
                    ref ClothLink k = ref Links[_live[src]];
                    _pa[o] = k.a;
                    _pb[o] = k.b;
                    _prest[o] = k.rest;
                    _pcomp[o] = k.compliance;
                    // fabric buckles rather than resisting being squeezed along its weave
                    _pcompress[o] = k.kind == LinkKind.Stretch || k.kind == LinkKind.Shear ? Mathf.Max(k.compliance, settings.compressCompliance) : k.compliance;
                    o++;
                }
            _packedCount = o;
            _orderVersion = TopologyVersion;
            _orderCount = LinkCount;
        }

        /// <summary>One XPBD pass over the links; chains and tethers then remove what one pass leaves of the stretch.</summary>
        void SolveLinks(float h)
        {
            float invH2 = 1f / (h * h);
            if (_orderVersion != TopologyVersion || _orderCount != LinkCount) PackLinks();
            Vector3[] pos = Position;
            float[] invMass = InvMass, rest = _prest, comp = _pcomp, compress = _pcompress;
            int[] la = _pa, lb = _pb;
            int count = _packedCount;
            for (int o = 0; o < count; o++)
            {
                int ia = la[o], ib = lb[o];
                float wa = invMass[ia], wb = invMass[ib], w = wa + wb;
                if (w <= 0f) continue;
                Vector3 pa = pos[ia], pb = pos[ib];
                float dx = pa.x - pb.x, dy = pa.y - pb.y, dz = pa.z - pb.z;
                float sq = dx * dx + dy * dy + dz * dz;
                if (sq < 1e-18f) continue;
                float len = Mathf.Sqrt(sq);
                float alpha = (len < rest[o] ? compress[o] : comp[o]) * invH2;
                // one pass per substep ("small steps" XPBD), so the accumulated λ is always 0 here and needn't be kept;
                // Δλ/len folded into one division
                float f = (rest[o] - len) / ((w + alpha) * len), fa = f * wa, fb = f * wb;
                pos[ia] = new Vector3(pa.x + dx * fa, pa.y + dy * fa, pa.z + dz * fa);
                pos[ib] = new Vector3(pb.x - dx * fb, pb.y - dy * fb, pb.z - dz * fb);
            }
        }

        /// <summary>
        /// One Newton step on a chain's stretch constraints together: (J W Jᵀ) Δλ = −C is tridiagonal for a chain, so it is
        /// solved exactly in O(n). A cut link's row decouples, splitting the chain where it broke.
        /// </summary>
        const float ChainPivotFloor = 1e-3f;

        void SolveChain(int first, int count)
        {
            for (int j = 0; j < count; j++)
            {
                ClothLink k = Links[first + j];
                Vector3 d = Position[k.b] - Position[k.a];
                float len = d.magnitude;
                bool live = k.alive && len > 1e-9f && InvMass[k.a] + InvMass[k.b] > 0f;
                _triNormal[j] = live ? d / len : Vector3.zero;
                _triDiag[j] = live ? InvMass[k.a] + InvMass[k.b] : 1f;
                _triRhs[j] = live ? -(len - k.rest) : 0f;
            }
            for (int j = 0; j + 1 < count; j++)
                _triUpper[j] = -InvMass[Links[first + j].b] * Vector3.Dot(_triNormal[j], _triNormal[j + 1]);
            if (count > 0) _triUpper[count - 1] = 0f;
            // Thomas algorithm (the matrix is symmetric: lower = upper). A straight chain pinned at both ends (a taut rope
            // between a hook and its load) is singular: no move of its free particles changes its length. Each pivot is
            // kept at least a thousandth of its own diagonal, which leaves that chain as it is instead of dividing by zero.
            for (int j = 1; j < count; j++)
            {
                float m = _triUpper[j - 1] / _triDiag[j - 1];
                float own = _triDiag[j];
                _triDiag[j] = Mathf.Max(own - m * _triUpper[j - 1], ChainPivotFloor * own);
                _triRhs[j] -= m * _triRhs[j - 1];
            }
            for (int j = count - 1; j >= 0; j--)
            {
                float next = j + 1 < count ? _triUpper[j] * _triRhs[j + 1] : 0f;
                _triRhs[j] = (_triRhs[j] - next) / _triDiag[j];
            }
            for (int j = 0; j < count; j++)
            {
                ClothLink k = Links[first + j];
                Vector3 push = _triNormal[j] * _triRhs[j];
                Position[k.a] -= push * InvMass[k.a];
                Position[k.b] += push * InvMass[k.b];
            }
        }

        /// <summary>
        /// C = V − PressureScale × RestVolume as one XPBD constraint: ∂V/∂x for a triangle's corner is the cross product of
        /// the other two corners over 6, summed over the corner's triangles.
        /// </summary>
        void SolvePressure(float h)
        {
            System.Array.Clear(_volumeGrad, 0, ParticleCount);
            double v = 0;
            for (int t = 0; t < TriangleCount * 3; t += 3)
            {
                int a = Triangles[t], b = Triangles[t + 1], c = Triangles[t + 2];
                Vector3 pa = Position[a], pb = Position[b], pc = Position[c];
                v += Vector3.Dot(pa, Vector3.Cross(pb, pc));
                _volumeGrad[a] += Vector3.Cross(pb, pc);
                _volumeGrad[b] += Vector3.Cross(pc, pa);
                _volumeGrad[c] += Vector3.Cross(pa, pb);
            }
            float C = (float)(v / 6.0) - PressureScale * RestVolume;
            float denom = 0f;
            for (int i = 0; i < ParticleCount; i++)
            {
                _volumeGrad[i] *= 1f / 6f;
                denom += InvMass[i] * _volumeGrad[i].sqrMagnitude;
            }
            float alpha = settings.pressureCompliance / (h * h);
            if (denom + alpha <= 1e-12f) return;
            float dl = (-C - alpha * _pressureLambda) / (denom + alpha);
            _pressureLambda += dl;
            // the fill's pressure by its constitutive law, P = deficit / compliance (one XPBD pass under-reports it as λ/h²)
            _pressureImpulse = Mathf.Max(0f, -C) / Mathf.Max(settings.pressureCompliance, 1e-9f) * h;
            for (int i = 0; i < ParticleCount; i++) Position[i] += _volumeGrad[i] * (InvMass[i] * dl);
        }

        // ---- cuts, tears and pieces ------------------------------------------------------------------------------------

        /// <summary>
        /// Tears the cuttable stretch and shear links that have been past tearStretch for settings.tearTime (a load, not a
        /// solver transient in an impact); with <paramref name="dt"/> = 0, everything past it now.
        /// </summary>
        internal int TearOverstretchedInternal(float dt)
        {
            _tearScratch.Clear();
            float limit = settings.tearStretch, tearTime = dt > 0f ? settings.tearTime : 0f;
            Vector3 sum = Vector3.zero;
            for (int l = 0; l < LinkCount; l++)
            {
                ref ClothLink k = ref Links[l];
                if (!k.alive || !k.cuttable || (k.kind != LinkKind.Stretch && k.kind != LinkKind.Shear)) continue;
                if (_pushed[k.a] || _pushed[k.b]) continue;
                Vector3 d = Position[k.a] - Position[k.b];
                if (d.sqrMagnitude <= limit * limit * k.rest * k.rest) { _overTime[l] = 0f; continue; }
                _overTime[l] += dt;
                if (_overTime[l] < tearTime) continue;
                k.alive = false;
                _tearScratch.Add(l);
                sum += (Position[k.a] + Position[k.b]) * 0.5f;
            }
            if (_tearScratch.Count == 0) return 0;
            float length = 0f;
            Vector3 c = sum / _tearScratch.Count;
            for (int i = 0; i < _tearScratch.Count; i++)
            {
                ClothLink k = Links[_tearScratch[i]];
                length = Mathf.Max(length, 2f * ((Position[k.a] + Position[k.b]) * 0.5f - c).magnitude);
            }
            int n = _tearScratch.Count;
            ApplyCuts(_tearScratch, false, c, length);
            return n;
        }

        /// <summary>
        /// After links died: splits the render mesh along them by duplicating vertices (spec §6.4), drops bend links that
        /// lost a half, rebuilds tethers and pieces, removes scraps under 4 triangles, and raises <see cref="Torn"/>.
        /// </summary>
        internal void ApplyCuts(List<int> deadLinks, bool byBlade, Vector3 point, float length)
        {
            Wake();
            _touched.Clear();
            _touchedSet.Clear();
            for (int i = 0; i < deadLinks.Count; i++)
            {
                ClothLink k = Links[deadLinks[i]];
                if (_touchedSet.Add(k.a)) _touched.Add(k.a);
                if (_touchedSet.Add(k.b)) _touched.Add(k.b);
            }
            for (int i = 0; i < _touched.Count; i++) SplitAt(_touched[i]);
            DropBrokenBends();
            _tethersDirty = true;
            _piecesDirty = true; TopologyVersion++;
            RemoveScraps();
            Torn?.Invoke(new ClothTearEvent { point = point, length = length, byBlade = byBlade, links = deadLinks.Count });
        }

        static long Pair(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        /// <summary>
        /// Groups p's triangles into fans (joined across an edge from p whose link is alive). The largest fan keeps p; each
        /// other fan gets a copy of p, with p's live links into that fan moved to the copy. A fan p reaches by no live link
        /// (a triangle straddling the cut) gets a copy tied to that fan's corners by new links, so it stays a flap on its
        /// side. With no headroom left, the smaller fans' triangles are deleted instead.
        /// </summary>
        void SplitAt(int p)
        {
            _tris.Clear();
            for (int t = 0; t < TriangleCount; t++)
                if (Triangles[t * 3] == p || Triangles[t * 3 + 1] == p || Triangles[t * 3 + 2] == p) _tris.Add(t);
            if (_tris.Count < 2) return;
            // live surface links from p, as the set of their other ends
            _ring.Clear();
            for (int l = 0; l < LinkCount; l++)
            {
                ClothLink k = Links[l];
                if (!k.alive || (k.kind != LinkKind.Stretch && k.kind != LinkKind.Shear)) continue;
                if (k.a == p) _ring.Add(k.b); else if (k.b == p) _ring.Add(k.a);
            }
            _fan.Clear();
            for (int i = 0; i < _tris.Count; i++) _fan.Add(i);
            for (int i = 0; i < _tris.Count; i++)
                for (int j = i + 1; j < _tris.Count; j++)
                    if (ShareLiveEdge(_tris[i], _tris[j], p)) Join(i, j);
            // fan sizes, and the largest
            _fanSize.Clear();
            for (int i = 0; i < _tris.Count; i++) _fanSize.Add(0);
            int fans = 0, keep = -1;
            for (int i = 0; i < _tris.Count; i++) { int r = Root(i); if (_fanSize[r]++ == 0) fans++; }
            if (fans < 2) return;
            for (int i = 0; i < _tris.Count; i++) if (Root(i) == i && (keep < 0 || _fanSize[i] > _fanSize[keep])) keep = i;
            float mass = _mass[p];
            int total = _tris.Count;
            _dropTris.Clear();
            for (int f = 0; f < _tris.Count; f++)
            {
                if (Root(f) != f || f == keep) continue;
                bool canCopy = SplitHeadroom > 0 && ParticleCount < ParticleCapacity;
                bool reached = false;
                for (int i = 0; i < _tris.Count && !reached; i++)
                    if (Root(i) == f) for (int j = 0; j < 3; j++) { int v = Triangles[_tris[i] * 3 + j]; if (v != p && _ring.Contains(v)) { reached = true; break; } }
                int newLinks = 0;
                if (!reached) for (int i = 0; i < _tris.Count; i++) if (Root(i) == f) newLinks += 2;
                if (canCopy && !reached && LinkCount + newLinks > Links.Length) canCopy = false;
                if (!canCopy)
                {
                    for (int i = 0; i < _tris.Count; i++) if (Root(i) == f) _dropTris.Add(_tris[i]);
                    continue;
                }
                SplitHeadroom--;
                int copy = AddParticle(Position[p], mass * _fanSize[f] / total, Uv[p]);
                Previous[copy] = Previous[p];
                Group[copy] = Group[p];
                Velocity[copy] = Velocity[p];
                if (_pinned[p]) Pin(copy, _pinTarget[p]);
                // the fan's triangles now use the copy
                for (int i = 0; i < _tris.Count; i++)
                {
                    if (Root(i) != f) continue;
                    int t = _tris[i] * 3;
                    for (int j = 0; j < 3; j++) if (Triangles[t + j] == p) Triangles[t + j] = copy;
                }
                if (reached)
                {
                    // live links from p whose other end is only in this fan move to the copy
                    for (int l = 0; l < LinkCount; l++)
                    {
                        ref ClothLink k = ref Links[l];
                        if (!k.alive || (k.a != p && k.b != p)) continue;
                        int q = k.a == p ? k.b : k.a;
                        if (InFan(q, f, p) && !InOtherFans(q, f, p)) { if (k.a == p) k.a = copy; else k.b = copy; }
                    }
                }
                else
                {
                    // a straddling triangle: tie the copy to its corners so it hangs as a flap on that side
                    for (int i = 0; i < _tris.Count; i++)
                    {
                        if (Root(i) != f) continue;
                        int t = _tris[i] * 3;
                        for (int j = 0; j < 3; j++)
                        {
                            int q = Triangles[t + j];
                            if (q == copy) continue;
                            int l = AddLink(copy, q, LinkKind.Stretch);
                            Links[l].rest = Mathf.Min(Links[l].rest, RestBetween(p, q));
                        }
                    }
                }
            }
            SetMass(p, mass * _fanSize[keep] / total);
            if (_dropTris.Count > 0) DropTriangles(_dropTris);
        }

        int Root(int i) { while (_fan[i] != i) { _fan[i] = _fan[_fan[i]]; i = _fan[i]; } return i; }
        void Join(int i, int j) { int a = Root(i), b = Root(j); if (a != b) _fan[b] = a; }

        bool ShareLiveEdge(int t1, int t2, int p)
        {
            for (int a = 0; a < 3; a++)
            {
                int q = Triangles[t1 * 3 + a];
                if (q == p || !_ring.Contains(q)) continue;
                for (int b = 0; b < 3; b++) if (Triangles[t2 * 3 + b] == q) return true;
            }
            return false;
        }

        bool InFan(int q, int f, int p)
        {
            for (int i = 0; i < _tris.Count; i++)
                if (Root(i) == f) for (int j = 0; j < 3; j++) if (Triangles[_tris[i] * 3 + j] == q) return true;
            return false;
        }

        bool InOtherFans(int q, int f, int p)
        {
            for (int i = 0; i < _tris.Count; i++)
            {
                if (Root(i) == f) continue;
                for (int j = 0; j < 3; j++) if (Triangles[_tris[i] * 3 + j] == q) return true;
            }
            return false;
        }

        /// <summary>The rest length of the (possibly dead) link between p and q, or their distance now.</summary>
        float RestBetween(int p, int q)
        {
            for (int l = 0; l < LinkCount; l++)
            {
                ClothLink k = Links[l];
                if ((k.a == p && k.b == q) || (k.a == q && k.b == p)) return k.rest;
            }
            return (Position[p] - Position[q]).magnitude;
        }

        void DropTriangles(List<int> triangles)
        {
            triangles.Sort();
            for (int i = triangles.Count - 1; i >= 0; i--)
            {
                if (i + 1 < triangles.Count && triangles[i] == triangles[i + 1]) continue;
                int t = triangles[i] * 3, last = (TriangleCount - 1) * 3;
                Triangles[t] = Triangles[last];
                Triangles[t + 1] = Triangles[last + 1];
                Triangles[t + 2] = Triangles[last + 2];
                TriangleCount--;
            }
            _piecesDirty = true; TopologyVersion++;
        }

        /// <summary>A bend link lives only while both its halves (a–mid and mid–b) are alive on the same copy of mid.</summary>
        void DropBrokenBends()
        {
            _stretchPairs.Clear();
            for (int l = 0; l < LinkCount; l++)
            {
                ClothLink k = Links[l];
                if (k.alive && k.kind == LinkKind.Stretch) _stretchPairs.Add(Pair(k.a, k.b));
            }
            for (int l = 0; l < LinkCount; l++)
            {
                ref ClothLink k = ref Links[l];
                if (!k.alive || k.kind != LinkKind.Bend || k.mid < 0) continue;
                if (!_stretchPairs.Contains(Pair(k.a, k.mid)) || !_stretchPairs.Contains(Pair(k.mid, k.b))) k.alive = false;
            }
        }

        /// <summary>Pieces under 4 triangles leave the solver (frozen, links dead, triangles gone) and are reported as scraps.</summary>
        void RemoveScraps()
        {
            if (!_hadTriangles) return;
            ClothPieces pieces = Pieces;
            bool any = false;
            for (int piece = 0; piece < pieces.Count; piece++)
            {
                if (pieces.TrianglesIn(piece) >= 4) continue;
                any = true;
                Vector3 sum = Vector3.zero;
                int n = 0;
                for (int i = 0; i < ParticleCount; i++)
                {
                    if (pieces.PieceOf(i) != piece) continue;
                    sum += Position[i];
                    n++;
                }
                Torn?.Invoke(new ClothTearEvent { point = n > 0 ? sum / n : Vector3.zero, length = 0f, byBlade = false, links = 0 });
            }
            if (!any) return;
            _dropTris.Clear();
            for (int t = 0; t < TriangleCount; t++)
                if (pieces.TrianglesIn(pieces.PieceOf(Triangles[t * 3])) < 4) _dropTris.Add(t);
            for (int l = 0; l < LinkCount; l++)
            {
                ref ClothLink k = ref Links[l];
                if (k.alive && pieces.PieceOf(k.a) >= 0 && pieces.TrianglesIn(pieces.PieceOf(k.a)) < 4) k.alive = false;
            }
            for (int i = 0; i < ParticleCount; i++)
            {
                int piece = pieces.PieceOf(i);
                if (piece < 0 || pieces.TrianglesIn(piece) >= 4) continue;
                _removed[i] = true;
                _pinned[i] = true;
                _pinTarget[i] = Position[i];
                InvMass[i] = 0f;
                Velocity[i] = Vector3.zero;
            }
            if (_dropTris.Count > 0) DropTriangles(_dropTris);
            _tethersDirty = true;
            _piecesDirty = true; TopologyVersion++;
        }

        /// <summary>
        /// Each free particle back within its tether. A tether holds at most settings.tearForce: a heavier load than the
        /// cloth can bear lets it go, and the links alone take the load (and tear past tearStretch).
        /// </summary>
        void SolveTethers(float h)
        {
            float maxShift = settings.tearForce * h * h;
            for (int i = 0; i < ParticleCount; i++)
            {
                int pin = _tetherPin[i];
                if (pin < 0 || _pinned[i]) continue;
                Vector3 d = Position[i] - Position[pin];
                float sq = d.sqrMagnitude, max = _tetherLength[i];
                if (sq <= max * max) continue;
                float len = Mathf.Sqrt(sq);
                if ((len - max) * _mass[i] > maxShift) continue;
                Position[i] = Position[pin] + d * (max / len);
            }
        }

        /// <summary>
        /// Shortest distance along live stretch links from every particle to its nearest pin (multi-source Dijkstra over
        /// arrays sized at construction). Runs when pins or links change, never in a step otherwise.
        /// </summary>
        void RebuildTethers()
        {
            _tethersDirty = false;
            int n = ParticleCount;
            for (int i = 0; i < n; i++) { _adjStart[i] = -1; _tetherPin[i] = -1; _tetherLength[i] = float.MaxValue; }
            int e = 0;
            for (int l = 0; l < LinkCount; l++)
            {
                ClothLink k = Links[l];
                if (!k.alive || k.kind != LinkKind.Stretch) continue;
                _adjTo[e] = k.b; _adjLength[e] = k.rest; _adjNext[e] = _adjStart[k.a]; _adjStart[k.a] = e++;
                _adjTo[e] = k.a; _adjLength[e] = k.rest; _adjNext[e] = _adjStart[k.b]; _adjStart[k.b] = e++;
            }
            int size = 0;
            for (int i = 0; i < n; i++)
                if (_pinned[i]) { _tetherPin[i] = i; _tetherLength[i] = 0f; HeapPush(ref size, i); }
            // a peg ties its cloth's particle (a) to the line's (b), which moves: a is tethered to b at the peg's length, and the
            // cloth below hangs from a as a pinned cloth hangs from its pins
            for (int l = 0; l < LinkCount; l++)
            {
                ClothLink k = Links[l];
                if (!k.alive || k.kind != LinkKind.Peg || _pinned[k.a] || k.rest >= _tetherLength[k.a]) continue;
                _tetherPin[k.a] = k.b;
                _tetherLength[k.a] = k.rest;
                HeapPush(ref size, k.a);
            }
            while (size > 0)
            {
                int u = HeapPop(ref size);
                float du = _tetherLength[u];
                for (int a = _adjStart[u]; a >= 0; a = _adjNext[a])
                {
                    int v = _adjTo[a];
                    float dv = du + _adjLength[a];
                    if (dv >= _tetherLength[v]) continue;
                    _tetherLength[v] = dv;
                    _tetherPin[v] = _tetherPin[u];
                    if (size < _heap.Length) HeapPush(ref size, v);
                }
            }
            for (int i = 0; i < n; i++) if (_pinned[i]) _tetherPin[i] = -1;
        }

        // a binary min-heap on _tetherLength with lazy duplicates (a particle may sit in it more than once)
        void HeapPush(ref int size, int item)
        {
            int c = size++;
            _heap[c] = item;
            while (c > 0)
            {
                int p = (c - 1) >> 1;
                if (_tetherLength[_heap[p]] <= _tetherLength[_heap[c]]) break;
                (_heap[p], _heap[c]) = (_heap[c], _heap[p]);
                c = p;
            }
        }

        int HeapPop(ref int size)
        {
            int top = _heap[0];
            _heap[0] = _heap[--size];
            int c = 0;
            while (true)
            {
                int l = 2 * c + 1, r = l + 1, m = c;
                if (l < size && _tetherLength[_heap[l]] < _tetherLength[_heap[m]]) m = l;
                if (r < size && _tetherLength[_heap[r]] < _tetherLength[_heap[m]]) m = r;
                if (m == c) break;
                (_heap[m], _heap[c]) = (_heap[c], _heap[m]);
                c = m;
            }
            return top;
        }

        /// <summary>
        /// Pushes every free particle out of every shape (plus the cloth's thickness) at the shape's position at the end
        /// of the substep, then applies Coulomb friction against the shape's own motion. A moving sphere or capsule that
        /// swept past a particle during the substep carries it on its front face instead of letting it through.
        /// Coupled shapes record m·Δv of everything they moved.
        /// </summary>
        void Collide(ClothColliders c, float t0, float t1, float h, bool coupled)
        {
            float thick = settings.thickness, mu = settings.friction, invH = 1f / h;
            for (int k = 0; k < c.Count; k++)
            {
                if (c.Coupled[k] != coupled || !_near[k]) continue;
                ClothColliderKind kind = c.Kind[k];
                Vector3 vel = c.Velocity[k];
                Vector3 a0 = c.A[k] + vel * t0, a1 = c.A[k] + vel * t1;
                Vector3 b1 = c.B[k] + vel * t1;
                float speed = vel.magnitude;
                Vector3 dir = speed > 1e-6f ? vel / speed : Vector3.zero;
                Quaternion inv = Quaternion.Inverse(c.Rotation[k]);
                float hold = 0f;
                Vector3 pressure = Vector3.zero;
                // the shape's swept bounds this substep: a particle whose own move (Previous → Position) stays outside
                // them can't be pushed by the exact test below, so it is skipped for the price of a few compares
                Vector3 cmin, cmax;
                bool cull = kind != ClothColliderKind.Plane;
                if (kind == ClothColliderKind.Box)
                {
                    Quaternion q = c.Rotation[k];
                    Vector3 hb = c.B[k];
                    Vector3 e = Abs(q * Vector3.right) * hb.x + Abs(q * Vector3.up) * hb.y + Abs(q * Vector3.forward) * hb.z
                              + new Vector3(thick, thick, thick);
                    cmin = a1 - e; cmax = a1 + e;
                }
                else
                {
                    float rr = Round(c, k) + thick;
                    Vector3 e = new Vector3(rr, rr, rr), b0 = c.B[k] + vel * t0;
                    Vector3 lo = Vector3.Min(a0, a1), hi = Vector3.Max(a0, a1);
                    if (kind == ClothColliderKind.Capsule) { lo = Vector3.Min(lo, Vector3.Min(b0, b1)); hi = Vector3.Max(hi, Vector3.Max(b0, b1)); }
                    cmin = lo - e; cmax = hi + e;
                }
                for (int i = 0; i < ParticleCount; i++)
                {
                    if (_pinned[i] || _frozen[i]) continue;
                    Vector3 p = Position[i];
                    if (cull)
                    {
                        Vector3 q = Previous[i];
                        if ((p.x < q.x ? p.x : q.x) > cmax.x || (p.x > q.x ? p.x : q.x) < cmin.x) continue;
                        if ((p.y < q.y ? p.y : q.y) > cmax.y || (p.y > q.y ? p.y : q.y) < cmin.y) continue;
                        if ((p.z < q.z ? p.z : q.z) > cmax.z || (p.z > q.z ? p.z : q.z) < cmin.z) continue;
                    }
                    Vector3 n;
                    float depth;
                    switch (kind)
                    {
                        case ClothColliderKind.Plane:
                        {
                            n = c.A[k];
                            depth = c.Size[k] + thick - Vector3.Dot(n, p);
                            break;
                        }
                        case ClothColliderKind.Sphere:
                        case ClothColliderKind.Capsule:
                        {
                            float r = Round(c, k) + thick;
                            Vector3 centre = kind == ClothColliderKind.Sphere ? a1 : ClosestOnSegment(p, a1, b1);
                            if (!RoundPush(p, Previous[i], centre, a0 - a1, r, dir, out n, out depth)) continue;
                            break;
                        }
                        default:
                        {
                            Vector3 local = inv * (p - a1);
                            Vector3 e = c.B[k] + new Vector3(thick, thick, thick);
                            float dx = e.x - Mathf.Abs(local.x), dy = e.y - Mathf.Abs(local.y), dz = e.z - Mathf.Abs(local.z);
                            if (dx <= 0f || dy <= 0f || dz <= 0f) continue;
                            Vector3 ln;
                            if (dx <= dy && dx <= dz) { ln = new Vector3(Mathf.Sign(local.x), 0f, 0f); depth = dx; }
                            else if (dy <= dz) { ln = new Vector3(0f, Mathf.Sign(local.y), 0f); depth = dy; }
                            else { ln = new Vector3(0f, 0f, Mathf.Sign(local.z)); depth = dz; }
                            n = c.Rotation[k] * ln;
                            break;
                        }
                    }
                    if (depth <= 0f) continue;
                    if (kind != ClothColliderKind.Plane) { _pushed[i] = true; _anyPushed = true; }
                    else _onFloor[i] = true;
                    Vector3 moved = n * depth;
                    // Coulomb friction: the tangential slip against the shape this substep shrinks by μ·depth, to zero if smaller
                    Vector3 slip = (p + moved - Previous[i]) - vel * h;
                    slip -= n * Vector3.Dot(slip, n);
                    float sm = slip.magnitude, stop = mu * depth;
                    moved -= sm <= stop ? slip : slip * (stop / sm);
                    Vector3 to = p + moved;
                    if (coupled && c.Mass[k] > 0f && speed > 1e-6f && _tetherPin[i] >= 0)
                    {
                        // cloth taut against its pin cannot follow the body: the particle stays on its tether and the
                        // body is held back by what it would have had to stretch
                        Vector3 pin = Position[_tetherPin[i]], r = to - pin;
                        float len = r.magnitude, max = _tetherLength[i];
                        if (len > max)
                        {
                            Vector3 held = pin + r * (max / len);
                            hold = Mathf.Max(hold, Vector3.Dot(to - held, dir));
                            to = held;
                        }
                    }
                    if (coupled)
                    {
                        c.PushedMomentum[k] += (to - p) * (_mass[i] * invH);
                        // the fill's pressure on this particle presses on the body that is pressing on it
                        if (HasPressure && _pressureImpulse > 0f)
                        {
                            float into = -Vector3.Dot(_volumeGrad[i], n);
                            if (into > 0f) pressure += n * (_pressureImpulse * into);
                        }
                    }
                    Position[i] = to;
                }
                if (hold > 0f) AddHold(c, k, dir, hold, h);
                float pm = pressure.magnitude;
                if (pm > 0f) AddCapped(c, k, pressure / pm, pm, MaxPushBack);
            }
        }

        /// <summary>Adds a hold-back of <paramref name="distance"/> along <paramref name="dir"/> to body k, capped so that over the step it at most stops the body's approach.</summary>
        static void AddHold(ClothColliders c, int k, Vector3 dir, float distance, float h) => AddCapped(c, k, dir, c.Mass[k] * distance / h, 0f);

        /// <summary>The fastest a pillow's fill may push a body back out (m/s); the room and pins never push back.</summary>
        const float MaxPushBack = 1f;

        /// <summary>
        /// Adds <paramref name="momentum"/> along <paramref name="dir"/> to what body k gave the cloth, capped so that over
        /// the step the cloth at most stops the body's approach and sends it back at <paramref name="pushBack"/> m/s.
        /// </summary>
        static void AddCapped(ClothColliders c, int k, Vector3 dir, float momentum, float pushBack)
        {
            if (c.Mass[k] <= 0f) return;
            Vector3 pm = c.PushedMomentum[k];
            float cap = c.Mass[k] * (Mathf.Max(0f, Vector3.Dot(c.Velocity[k], dir)) + pushBack);
            float add = Mathf.Min(momentum, Mathf.Max(0f, cap - Vector3.Dot(pm, dir)));
            if (add > 0f) c.PushedMomentum[k] = pm + dir * add;
        }

        /// <summary>
        /// Two-way coupling for bodies with a mass: cloth still inside a body after the pins and the room had their say is
        /// held by them, so the body must give way. It is moved back (as momentum on Pushed) by the deepest such overlap,
        /// in the direction the overlaps point, capped so that over the step it at most stops the body's approach.
        /// </summary>
        void HoldBodies(ClothColliders c, float t1, float h)
        {
            float thick = settings.thickness;
            // (the overlap test is the same continuous one the push used)
            for (int k = 0; k < c.Count; k++)
            {
                if (!_near[k] || !c.Coupled[k] || c.Mass[k] <= 0f || c.Kind[k] == ClothColliderKind.Plane || c.Kind[k] == ClothColliderKind.Box) continue;
                Vector3 vel = c.Velocity[k], a1 = c.A[k] + vel * t1, b1 = c.B[k] + vel * t1, back = -vel * h;
                float speed = vel.magnitude;
                Vector3 dirMove = speed > 1e-6f ? vel / speed : Vector3.zero;
                float r = Round(c, k) + thick;
                Vector3 sum = Vector3.zero;
                float deepest = 0f;
                for (int i = 0; i < ParticleCount; i++)
                {
                    Vector3 centre = c.Kind[k] == ClothColliderKind.Sphere ? a1 : ClosestOnSegment(Position[i], a1, b1);
                    if (!RoundPush(Position[i], Previous[i], centre, back, r, dirMove, out Vector3 n, out float depth)) continue;
                    sum += n * depth;
                    if (depth > deepest) deepest = depth;
                }
                float sm = sum.magnitude;
                if (deepest <= 0f || sm < 1e-9f) continue;
                AddHold(c, k, sum / sm, deepest, h);
            }
        }

        /// <summary>
        /// Push-out from a round shape of radius r centred at <paramref name="centre"/> now (<paramref name="back"/> is
        /// where that centre was at the start of the substep, relative to now). Continuous: a particle that started the
        /// substep ahead of the shape and is now behind its front face — passed over by the shape, or pulled back through
        /// it by the cloth — goes to the front face.
        /// </summary>
        static bool RoundPush(Vector3 p, Vector3 prev, Vector3 centre, Vector3 back, float r, Vector3 dir, out Vector3 n, out float depth)
        {
            Vector3 d = p - centre;
            float along = Vector3.Dot(d, dir);
            // only a particle that began the substep in front of the shape and outside it can have been passed over
            Vector3 fromStart = prev - (centre + back);
            bool wasAhead = dir != Vector3.zero && Vector3.Dot(fromStart, dir) >= 0f && fromStart.sqrMagnitude >= 0.81f * r * r;
            if (wasAhead && along < r)
            {
                Vector3 lateral = d - dir * along;
                float lm2 = lateral.sqrMagnitude;
                float front = lm2 < r * r ? Mathf.Sqrt(r * r - lm2) : -1f;
                if (front > 0f && along < front)
                {
                    Vector3 target = centre + lateral + dir * Mathf.Sqrt(r * r - lm2);
                    Vector3 move = target - p;
                    depth = move.magnitude;
                    n = depth > 1e-9f ? move / depth : dir;
                    return depth > 0f;
                }
            }
            float m2 = d.sqrMagnitude;
            if (m2 >= r * r) { n = Vector3.zero; depth = 0f; return false; }
            float m = Mathf.Sqrt(m2);
            n = m > 1e-9f ? d / m : (dir != Vector3.zero ? dir : Vector3.up);
            depth = r - m;
            return true;
        }

        static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float l2 = ab.sqrMagnitude;
            if (l2 < 1e-12f) return a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2);
        }

        void UpdateVelocities(float h)
        {
            float inv = 1f / h, max = settings.maxSpeed;
            for (int i = 0; i < ParticleCount; i++)
            {
                Vector3 v = (Position[i] - Previous[i]) * inv;
                float sq = v.sqrMagnitude;
                if (sq > max * max) v *= max / Mathf.Sqrt(sq);
                Velocity[i] = _pinned[i] || _frozen[i] ? Vector3.zero : v;
            }
        }
    }
}
