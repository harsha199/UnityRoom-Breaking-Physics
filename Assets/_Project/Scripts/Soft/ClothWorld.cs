using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Runs every cloth in the scene (spec §6.4, §6.12): splits the level's cloth particle budget between the
    /// <see cref="SoftCloth"/>s, builds their sims, and steps them at a fixed 50 Hz on scaled time (so cloth slows with
    /// <see cref="TimeControl"/>), at most <see cref="MaxTicksPerFrame"/> ticks a frame. Each tick it rebuilds the
    /// colliders (the room's walls, floor and ceiling and every enabled <see cref="SoftCollider"/>), moves the
    /// <see cref="ClothAttachment"/> pins, and steps each cloth; a sleeping cloth costs nothing until a collider reaches it.
    /// Striking weapons push cloth as capsules and a blade's edge cuts it; thrown things push it as spheres and are
    /// pushed back; the extinguisher's powder blows it. One per scene, created on first use.
    /// </summary>
    public class ClothWorld : MonoBehaviour
    {
        /// <summary>The fixed cloth step (s).</summary>
        public const float TickSeconds = 1f / 50f;

        /// <summary>Most ticks run in one frame; game time beyond that is dropped (a long hitch doesn't snowball).</summary>
        public const int MaxTicksPerFrame = 4;

        /// <summary>Share of the level's cloth budget granted to cloths at build time; the rest is kept for cuts.</summary>
        public const float GrantedShare = 0.8f;

        [Tooltip("The room's inside size (m), centred on x = z = 0 with the floor at y = 0: its walls, floor and ceiling stop cloth.")]
        public Vector3 roomSize = new Vector3(14f, 3f, 10f);

        static ClothWorld s_instance;

        /// <summary>The scene's cloth world, created on first use. Null in edit mode or while quitting.</summary>
        public static ClothWorld Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Cloth World]").AddComponent<ClothWorld>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>Every cloth back to its rest shape, whole (Reset room).</summary>
        public void ResetAll()
        {
            for (int i = 0; i < _cloths.Count; i++)
                if (_cloths[i] != null) _cloths[i].ResetToStart();
        }

        /// <summary>The scene's cloth world if there is one; never creates it.</summary>
        public static ClothWorld Existing => s_instance;

        /// <summary>Raised after every tick with its step (always <see cref="TickSeconds"/>).</summary>
        public event System.Action<float> Ticked;

        /// <summary>Milliseconds the cloth took in the last frame (ticks plus builds).</summary>
        public float LastFrameMs { get; private set; }

        /// <summary>Particles that are simulated (not asleep, not settled) across every cloth.</summary>
        public int ActiveParticles
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _cloths.Count; i++)
                {
                    ClothSim sim = _cloths[i] != null ? _cloths[i].Sim : null;
                    if (sim != null) n += sim.ActiveParticles;
                }
                return n;
            }
        }

        /// <summary>Ticks run since the world started.</summary>
        public int Ticks { get; private set; }

        /// <summary>The colliders of the last tick (room, soft colliders, and later weapons and throws).</summary>
        public ClothColliders Colliders { get; } = new ClothColliders();

        readonly List<SoftCloth> _cloths = new List<SoftCloth>();
        readonly List<SoftCloth> _pending = new List<SoftCloth>();
        readonly List<SoftCollider> _colliders = new List<SoftCollider>();
        readonly List<ClothAttachment> _attachments = new List<ClothAttachment>();
        readonly Dictionary<SoftCloth, int> _grants = new Dictionary<SoftCloth, int>();
        bool _grantsDirty = true;
        GraphicsLevel _grantLevel;
        long _totalHigh;
        double _accumulator;

        // weapons: where each striking one was at the last tick (for its capsule's velocity and its blade's sweep)
        struct Swept { public Vector3 mid, edgeFrom, edgeTo; public bool valid; }
        readonly Dictionary<MeleeWeapon, Swept> _swept = new Dictionary<MeleeWeapon, Swept>();
        readonly List<MeleeWeapon> _sweptKeys = new List<MeleeWeapon>();
        readonly List<int> _cutLinks = new List<int>(256);
        // thrown things in this tick's colliders, and the collider index each got
        readonly List<Throwable> _throws = new List<Throwable>();
        readonly List<int> _throwCollider = new List<int>();
        Vector3[] _throwPush = new Vector3[16];
        // the extinguisher's spray since the last tick
        bool _spraying;
        Vector3 _sprayNozzle, _sprayForward;
        float _sprayRange, _sprayCone, _sprayForce, _sprayMaxSpeed;
        System.Action<ClothTearEvent> _onTorn;
        ClothThreads _threads;

        /// <summary>The frayed threads at cuts, tears and removed scraps (made on first use).</summary>
        public ClothThreads Threads
        {
            get
            {
                if (_threads == null)
                {
                    var go = new GameObject("[Cloth Threads]"); // at the origin: its mesh is in world space
                    go.SetActive(false); // the material is set before Awake, or the threads draw in URP's error pink
                    _threads = go.AddComponent<ClothThreads>();
                    foreach (SoftCloth c in _cloths)
                        if (c != null && c.fabric != null) { _threads.material = c.fabric; break; } // the first fabric in the room: threads are its colour
                    go.SetActive(true);
                }
                return _threads;
            }
        }

        /// <summary>
        /// The extinguisher sprays this physics step (spec §6.7): cloth in the cone gets the push a light thing would, with
        /// the same fade with distance and off the cone's axis, shared over the cloth in the cone, and no particle is
        /// blown faster than <paramref name="maxSpeed"/>. Applied at the next cloth tick.
        /// </summary>
        public void Spray(Vector3 nozzle, Vector3 forward, float range, float coneHalfAngle, float pushForce, float maxSpeed)
        {
            _spraying = true;
            _sprayNozzle = nozzle;
            _sprayForward = forward;
            _sprayRange = range;
            _sprayCone = coneHalfAngle;
            _sprayForce = pushForce;
            _sprayMaxSpeed = maxSpeed;
        }

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Debug.LogWarning("More than one ClothWorld in the scene; removing the extra one.", this);
                Destroy(this);
                return;
            }
            s_instance = this;
            SoftSounds.Listen();
        }

        void OnDestroy()
        {
            if (s_instance != this) return;
            s_instance = null;
            SoftSounds.StopListening();
        }

        /// <summary>Adds a cloth to the budget split; it is built at the next tick. Every grant is recomputed.</summary>
        public void Register(SoftCloth cloth)
        {
            if (cloth == null || _cloths.Contains(cloth)) return;
            _cloths.Add(cloth);
            if (cloth.Sim == null) _pending.Add(cloth);
            _grantsDirty = true;
        }

        public void Unregister(SoftCloth cloth)
        {
            if (cloth == null) return;
            _pending.Remove(cloth);
            if (_cloths.Remove(cloth)) _grantsDirty = true;
        }

        public void Register(SoftCollider c) { if (c != null && !_colliders.Contains(c)) _colliders.Add(c); }
        public void Unregister(SoftCollider c) { _colliders.Remove(c); }
        public void Register(ClothAttachment a) { if (a != null && !_attachments.Contains(a)) _attachments.Add(a); }
        public void Unregister(ClothAttachment a) { _attachments.Remove(a); }

        /// <summary>
        /// The particles <paramref name="cloth"/> may use: its share of 80% of <see cref="LevelBudgets.ClothParticles"/> in
        /// proportion to its particles at High resolution, never fewer than its minimum resolution needs, and never more
        /// than High × (level budget ÷ High's budget). The same for any registration order. 0 for a cloth not registered.
        /// </summary>
        public int Grant(SoftCloth cloth)
        {
            if (_grantsDirty || _grantLevel != LevelBudgets.Current) RecomputeGrants();
            return cloth != null && _grants.TryGetValue(cloth, out int g) ? g : 0;
        }

        /// <summary>Particles kept for <paramref name="cloth"/>'s cuts: its share of the other 20% of the budget.</summary>
        public int HeadroomFor(SoftCloth cloth)
        {
            if (_grantsDirty || _grantLevel != LevelBudgets.Current) RecomputeGrants();
            if (cloth == null || _totalHigh <= 0) return 0;
            return (int)((1f - GrantedShare) * LevelBudgets.ClothParticles * (double)cloth.HighParticles / _totalHigh);
        }

        void RecomputeGrants()
        {
            _grantsDirty = false;
            _grantLevel = LevelBudgets.Current;
            _grants.Clear();
            int n = _cloths.Count;
            var high = new int[n];
            var min = new int[n];
            var atMin = new bool[n];
            _totalHigh = 0;
            for (int i = 0; i < n; i++)
            {
                high[i] = _cloths[i].HighParticles;
                min[i] = Mathf.Min(_cloths[i].MinParticles, high[i]);
                _totalHigh += high[i];
            }
            double budget = GrantedShare * LevelBudgets.ClothParticles;
            // a level richer than High buys finer cloth in proportion; High itself grants each cloth its High resolution
            double cap = LevelBudgets.ClothParticles / (double)HighClothParticles;
            // water-fill: cloths whose share falls under their minimum get the minimum; the rest share what's left.
            // Sums are integers, so the result doesn't depend on the order the cloths registered in.
            double scale = 0;
            for (int pass = 0; pass <= n; pass++)
            {
                long fixedSum = 0, freeHigh = 0;
                for (int i = 0; i < n; i++) { if (atMin[i]) fixedSum += min[i]; else freeHigh += high[i]; }
                scale = freeHigh > 0 ? System.Math.Min(cap, (budget - fixedSum) / freeHigh) : 0;
                bool changed = false;
                for (int i = 0; i < n; i++)
                    if (!atMin[i] && high[i] * scale < min[i]) { atMin[i] = true; changed = true; }
                if (!changed) break;
            }
            for (int i = 0; i < n; i++)
                _grants[_cloths[i]] = atMin[i] ? min[i] : System.Math.Max(min[i], (int)System.Math.Floor(high[i] * scale));
        }

        // the cloth budget at High, where a cloth gets its highResolution
        const int HighClothParticles = 5000;

        void Update()
        {
            _accumulator += Time.deltaTime;
            int ticks = 0;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (_accumulator >= TickSeconds - 1e-7 && ticks < MaxTicksPerFrame)
            {
                _accumulator -= TickSeconds;
                ticks++;
                TickOnce();
            }
            if (_accumulator >= TickSeconds) _accumulator %= TickSeconds;
            LastFrameMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            SoftSounds.Tick(Time.time);
        }

        void TickOnce()
        {
            const float dt = TickSeconds;
            BuildPending();
            for (int i = 0; i < _attachments.Count; i++)
                if (_attachments[i] != null && _attachments[i].isActiveAndEnabled) _attachments[i].Apply();
            RebuildColliders(dt);
            CutWithBlades();
            ApplySpray(dt);
            int substeps = LevelBudgets.ClothSubsteps;
            if (_throwPush.Length < _throws.Count) _throwPush = new Vector3[_throws.Count * 2];
            System.Array.Clear(_throwPush, 0, _throws.Count);
            for (int i = 0; i < _cloths.Count; i++)
            {
                SoftCloth cloth = _cloths[i];
                if (cloth == null || !cloth.isActiveAndEnabled || cloth.Sim == null) continue;
                cloth.Sim.settings.substeps = substeps;
                cloth.Sim.Step(dt, Colliders);
                Swish(cloth);
                // each step reports what the colliders gave this cloth; a thrown thing feels the sum over every cloth
                for (int k = 0; k < _throws.Count; k++) _throwPush[k] += Colliders.Pushed(_throwCollider[k]);
            }
            for (int k = 0; k < _throws.Count; k++)
            {
                Rigidbody body = _throws[k].Body;
                if (body != null && _throwPush[k].sqrMagnitude > 0f) body.AddForce(-_throwPush[k], ForceMode.Impulse);
            }
            Ticks++;
            System.Action<float> ticked = Ticked;
            if (ticked != null) ticked(dt);
        }

        /// <summary>A cloth whose fastest point rises past SoftSounds.SwishSpeed swishes (at most once per SwishSpacing).</summary>
        static void Swish(SoftCloth cloth)
        {
            ClothSim sim = cloth.Sim;
            bool fast = sim.PeakSpeed >= SoftSounds.SwishSpeed;
            if (fast && !cloth.swishFast && Time.time - cloth.lastSwish >= SoftSounds.SwishSpacing && sim.PeakParticle >= 0)
            {
                cloth.lastSwish = Time.time;
                SoftSounds.Swish(sim.Position[sim.PeakParticle], sim.PeakSpeed);
            }
            cloth.swishFast = fast;
        }

        void BuildPending()
        {
            if (_pending.Count == 0) return;
            for (int i = 0; i < _pending.Count; i++)
            {
                SoftCloth cloth = _pending[i];
                if (cloth == null || cloth.Sim != null) continue;
                cloth.Build(Grant(cloth), HeadroomFor(cloth));
                if (_onTorn == null) _onTorn = OnTorn;
                cloth.Sim.Torn += _onTorn;
            }
            _pending.Clear();
        }

        void RebuildColliders(float dt)
        {
            ClothColliders c = Colliders;
            c.Clear();
            Vector3 half = roomSize * 0.5f;
            c.AddPlane(Vector3.up, 0f);
            c.AddPlane(Vector3.down, -roomSize.y);
            c.AddPlane(Vector3.right, -half.x);
            c.AddPlane(Vector3.left, -half.x);
            c.AddPlane(Vector3.forward, -half.z);
            c.AddPlane(Vector3.back, -half.z);
            for (int i = 0; i < _colliders.Count; i++)
                if (_colliders[i] != null && _colliders[i].isActiveAndEnabled) _colliders[i].AddTo(c, dt);
            AddWeapons(c, dt);
            AddThrows(c);
        }

        // every striking weapon is a capsule; it isn't coupled, because the player's swing drives it
        void AddWeapons(ClothColliders c, float dt)
        {
            List<MeleeWeapon> weapons = MeleeWeapon.s_enabled;
            for (int i = weapons.Count - 1; i >= 0; i--)
            {
                MeleeWeapon w = weapons[i];
                if (w == null) { weapons.RemoveAt(i); continue; }
                bool had = _swept.TryGetValue(w, out Swept last);
                if (!w.isActiveAndEnabled || !w.IsStriking)
                {
                    if (had && last.valid) { last.valid = false; _swept[w] = last; }
                    continue;
                }
                // an edge leading the swing cuts what it meets instead of shoving it (the flat or the spine strikes blunt)
                Blade blade = w.GetComponent<Blade>();
                if (blade != null && had && last.valid && EdgeLeads(w, blade, last, out _, out _)) continue;
                w.StrikeCapsule(out Vector3 a, out Vector3 b, out float radius);
                Vector3 mid = (a + b) * 0.5f;
                Vector3 velocity = had && last.valid ? (mid - last.mid) / dt : Vector3.zero;
                c.AddCapsule(a, b, radius, velocity, false); // (to cloth it is at least half a cell thick: ClothSim)
            }
        }

        // every thrown thing is a sphere coupled to its body: it pushes the cloth, and the cloth pushes back
        void AddThrows(ClothColliders c)
        {
            _throws.Clear();
            _throwCollider.Clear();
            List<ThrowablePool> pools = ThrowablePool.s_enabled;
            for (int i = pools.Count - 1; i >= 0; i--)
            {
                if (pools[i] == null) { pools.RemoveAt(i); continue; }
                pools[i].InFlight(_throws);
            }
            for (int k = 0; k < _throws.Count; k++)
            {
                Rigidbody body = _throws[k].Body;
                _throwCollider.Add(c.AddSphere(body.worldCenterOfMass, _throws[k].Radius, body.linearVelocity, true, body.mass));
            }
        }

        // a blade whose edge leads across the cloth between two ticks cuts every link the edge swept through
        void CutWithBlades()
        {
            List<MeleeWeapon> weapons = MeleeWeapon.s_enabled;
            for (int i = 0; i < weapons.Count; i++)
            {
                MeleeWeapon w = weapons[i];
                if (w == null || !w.isActiveAndEnabled || !w.IsStriking) continue;
                w.StrikeCapsule(out Vector3 a, out Vector3 b, out _);
                _swept.TryGetValue(w, out Swept last);
                var now = new Swept { mid = (a + b) * 0.5f, valid = true };
                Blade blade = w.GetComponent<Blade>();
                if (blade != null)
                {
                    bool leads = EdgeLeads(w, blade, last, out now.edgeFrom, out now.edgeTo);
                    if (last.valid)
                    {
                        if (leads)
                            for (int k = 0; k < _cloths.Count; k++)
                            {
                                SoftCloth cloth = _cloths[k];
                                if (cloth == null || !cloth.isActiveAndEnabled || cloth.Sim == null) continue;
                                if (!cloth.cuttable)
                                {
                                    // a chain: the edge rings off it (HangingRope clanks and sparks)
                                    if (ClothCut.Sweeps(cloth.Sim, last.edgeFrom, last.edgeTo, now.edgeFrom, now.edgeTo, out Vector3 hit)) cloth.RaiseEdgeStopped(hit);
                                    continue;
                                }
                                if (ClothCut.Cut(cloth.Sim, last.edgeFrom, last.edgeTo, now.edgeFrom, now.edgeTo, _cutLinks) > 0)
                                {
                                    cloth.Sim.Wake();
                                    w.HearClothCut(now.edgeTo);
                                }
                            }
                    }
                }
                _swept[w] = now;
            }
            // forget weapons that are gone
            if (_swept.Count > weapons.Count + 8)
            {
                _sweptKeys.Clear();
                foreach (MeleeWeapon w in _swept.Keys) if (w == null) _sweptKeys.Add(w);
                for (int i = 0; i < _sweptKeys.Count; i++) _swept.Remove(_sweptKeys[i]);
            }
        }

        // where the blade's edge is now, and whether it leads the motion since the last tick fast enough to cut (§6.3)
        static bool EdgeLeads(MeleeWeapon w, Blade blade, Swept last, out Vector3 edgeFrom, out Vector3 edgeTo)
        {
            Transform t = w.transform;
            edgeFrom = t.TransformPoint(blade.edgeFrom);
            edgeTo = t.TransformPoint(blade.edgeTo);
            if (!last.valid) return false;
            Vector3 edgeVelocity = ((edgeFrom + edgeTo) - (last.edgeFrom + last.edgeTo)) * (0.5f / TickSeconds);
            return BladeEdge.IsEdgeHit(blade.WorldEdge, blade.WorldAxis, edgeVelocity, out _);
        }

        void ApplySpray(float dt)
        {
            if (!_spraying) return;
            _spraying = false;
            for (int k = 0; k < _cloths.Count; k++)
            {
                SoftCloth cloth = _cloths[k];
                ClothSim sim = cloth != null && cloth.isActiveAndEnabled ? cloth.Sim : null;
                if (sim == null) continue;
                // the push a light thing gets, shared over the cloth in the cone: the jet moves the patch it hits as a whole
                float massInCone = 0f;
                for (int i = 0; i < sim.ParticleCount; i++)
                {
                    if (sim.IsRemoved(i) || sim.IsPinned(i)) continue;
                    if (Extinguisher.PushOn(_sprayNozzle, _sprayForward, sim.Position[i], 0f, _sprayRange, _sprayCone, _sprayForce) != Vector3.zero)
                        massInCone += sim.MassOf(i);
                }
                if (massInCone <= 0f) continue;
                sim.Wake();
                float scale = dt / Mathf.Max(massInCone, 0.05f);
                float maxSq = _sprayMaxSpeed * _sprayMaxSpeed;
                for (int i = 0; i < sim.ParticleCount; i++)
                {
                    if (sim.IsRemoved(i) || sim.InvMass[i] <= 0f) continue;
                    Vector3 push = Extinguisher.PushOn(_sprayNozzle, _sprayForward, sim.Position[i], 0f, _sprayRange, _sprayCone, _sprayForce);
                    if (push == Vector3.zero) continue;
                    Vector3 v = sim.Velocity[i] + push * scale;
                    if (v.sqrMagnitude > maxSq) v = v.normalized * _sprayMaxSpeed; // Part 1's clamp: never faster than the powder can blow
                    sim.Velocity[i] = v;
                }
            }
        }

        void OnTorn(ClothTearEvent e)
        {
            if (e.links == 0) { Threads.Spawn(e.point, 0.05f, 2); return; } // a scrap too small to keep goes as a puff of threads
            Threads.Spawn(e.point, e.length, Mathf.Clamp(Mathf.RoundToInt(e.length * 30f), 3, 16));
            if (e.byBlade) ClothThreads.RaiseRipped(e.point, e.length);
        }
    }
}
