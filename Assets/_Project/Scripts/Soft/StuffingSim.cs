using UnityEngine;

namespace RageRoom
{
    /// <summary>What comes out of a slit or a burst seam (spec §6.4).</summary>
    public enum StuffingKind { None, Cotton, Feathers, Sand }

    /// <summary>
    /// The stuffing in the air and on the floor (spec §6.4), with no scene in it: a fixed pool of tufts in flat arrays.
    /// Each falls under gravity against quadratic air drag set by its kind's terminal speed (cotton 0.5 m/s, feathers
    /// 0.3 m/s, sand none), stops on the floor with friction, and is settled once it lies still (under 0.02 m/s).
    /// When the pool is full, a new tuft takes the place of the oldest settled one, then of the oldest one still in the air.
    /// Nothing is allocated after construction.
    /// </summary>
    public sealed class StuffingSim
    {
        public const float CottonTerminal = 0.5f, FeathersTerminal = 0.3f;

        /// <summary>A tuft on the floor slower than this (m/s) is settled.</summary>
        public const float SettleSpeed = 0.02f;

        /// <summary>A settled tuft this close to the nozzle (m) is lifted by the extinguisher; further ones stay put.</summary>
        public const float LiftRange = 1f;

        /// <summary>Mass of one tuft, feather or grain (kg): what the extinguisher's push is divided by.</summary>
        public const float CottonMass = 0.0005f, FeathersMass = 0.0002f, SandMass = 0.002f;

        public readonly Vector3[] Position, Velocity;
        readonly StuffingKind[] _kind;
        readonly bool[] _alive, _settled;
        readonly int[] _born;
        readonly float[] _spin;
        int _serial;
        uint _rng = 2463534242u;

        public int Capacity => Position.Length;
        public int Alive { get; private set; }
        public int Settled { get; private set; }

        public StuffingSim() : this(LevelBudgets.Stuffing) { }

        public StuffingSim(int capacity)
        {
            capacity = Mathf.Max(1, capacity);
            Position = new Vector3[capacity];
            Velocity = new Vector3[capacity];
            _kind = new StuffingKind[capacity];
            _alive = new bool[capacity];
            _settled = new bool[capacity];
            _born = new int[capacity];
            _spin = new float[capacity];
        }

        public bool IsAlive(int i) => _alive[i];
        public bool IsSettled(int i) => _alive[i] && _settled[i];
        public StuffingKind KindOf(int i) => _kind[i];

        /// <summary>A per-tuft value 0..1 that never changes while it lives (the renderer turns it into a rotation).</summary>
        public float SpinOf(int i) => _spin[i];

        /// <summary>Tufts a second from a slit (§6.4 "rate ∝ slit length × pressure"): k × length × pressure.</summary>
        public static float EmitRate(float slitLength, float pressure01, float perMetrePerSecond)
            => Mathf.Max(0f, slitLength) * Mathf.Clamp01(pressure01) * Mathf.Max(0f, perMetrePerSecond);

        public static float TerminalSpeed(StuffingKind kind)
            => kind == StuffingKind.Cotton ? CottonTerminal : kind == StuffingKind.Feathers ? FeathersTerminal : 0f;

        public static float MassOf(StuffingKind kind)
            => kind == StuffingKind.Cotton ? CottonMass : kind == StuffingKind.Feathers ? FeathersMass : SandMass;

        /// <summary>
        /// 'count' tufts at 'at' with 'velocity', each nudged by up to 'spread' m/s in a random direction. Returns how many
        /// were placed (all of them: when full, the oldest settled tufts, then the oldest airborne ones, make room).
        /// </summary>
        public int Emit(StuffingKind kind, Vector3 at, Vector3 velocity, int count, float spread)
        {
            if (kind == StuffingKind.None || count <= 0) return 0;
            for (int n = 0; n < count; n++)
            {
                int slot = FreeSlot();
                if (_alive[slot] && _settled[slot]) Settled--;
                if (!_alive[slot]) Alive++;
                _alive[slot] = true;
                _settled[slot] = false;
                _kind[slot] = kind;
                _born[slot] = ++_serial;
                _spin[slot] = Next01();
                Position[slot] = at;
                Velocity[slot] = velocity + RandomInBall() * spread;
            }
            return count;
        }

        int FreeSlot()
        {
            int oldestSettled = -1, oldestAir = -1;
            for (int i = 0; i < Position.Length; i++)
            {
                if (!_alive[i]) return i;
                if (_settled[i]) { if (oldestSettled < 0 || _born[i] < _born[oldestSettled]) oldestSettled = i; }
                else if (oldestAir < 0 || _born[i] < _born[oldestAir]) oldestAir = i;
            }
            return oldestSettled >= 0 ? oldestSettled : oldestAir;
        }

        /// <summary>Removes one tuft (it landed on the visor, say).</summary>
        public void Kill(int i)
        {
            if (!_alive[i]) return;
            if (_settled[i]) Settled--;
            _alive[i] = false;
            _settled[i] = false;
            Alive--;
        }

        public void Clear()
        {
            System.Array.Clear(_alive, 0, _alive.Length);
            System.Array.Clear(_settled, 0, _settled.Length);
            Alive = Settled = 0;
        }

        /// <summary>One step: gravity against drag (implicit), then the floor.</summary>
        public void Step(float dt, float floorY)
        {
            if (dt <= 0f || Alive == 0) return;
            Vector3 g = Physics.gravity;
            float gLen = g.magnitude;
            for (int i = 0; i < Position.Length; i++)
            {
                if (!_alive[i] || _settled[i]) continue;
                Vector3 v = Velocity[i];
                float vt = TerminalSpeed(_kind[i]);
                v += g * dt;
                if (vt > 0f)
                {
                    // a = g - k|v|v with k = g / vt², solved for the new speed s: s (1 + k s dt) = |v + g dt|.
                    // Exact at terminal speed (s = vt) for any step, and a fast burst never overshoots.
                    float u = v.magnitude;
                    float kdt = gLen / (vt * vt) * dt;
                    if (u > 1e-6f && kdt > 1e-9f)
                    {
                        float speed = (Mathf.Sqrt(1f + 4f * kdt * u) - 1f) / (2f * kdt);
                        v *= speed / u;
                    }
                }
                Vector3 p = Position[i] + v * dt;
                if (p.y <= floorY)
                {
                    p.y = floorY;
                    if (v.y < 0f) v.y = 0f;
                    float friction = _kind[i] == StuffingKind.Sand ? 12f : 8f; // a tuft or a grain on boards stops quickly
                    float keep = Mathf.Exp(-friction * dt);
                    v.x *= keep;
                    v.z *= keep;
                    if (v.sqrMagnitude < SettleSpeed * SettleSpeed)
                    {
                        v = Vector3.zero;
                        _settled[i] = true;
                        Settled++;
                    }
                }
                Position[i] = p;
                Velocity[i] = v;
            }
        }

        /// <summary>
        /// The extinguisher's powder (spec §6.7): every tuft in the cone is pushed away from the nozzle with
        /// <see cref="Extinguisher.PushOn"/>'s fade (stronger near the nozzle and on the axis), never past 'maxSpeed'.
        /// A settled tuft only lifts within <see cref="LiftRange"/> of the nozzle.
        /// </summary>
        public void Spray(Vector3 nozzle, Vector3 forward, float range, float coneHalfAngle, float pushForce, float maxSpeed, float dt)
        {
            if (Alive == 0 || dt <= 0f) return;
            float maxSq = maxSpeed * maxSpeed;
            for (int i = 0; i < Position.Length; i++)
            {
                if (!_alive[i]) continue;
                if (_settled[i] && (Position[i] - nozzle).sqrMagnitude > LiftRange * LiftRange) continue;
                float mass = MassOf(_kind[i]);
                Vector3 push = Extinguisher.PushOn(nozzle, forward, Position[i], mass, range, coneHalfAngle, pushForce);
                if (push == Vector3.zero) continue;
                Vector3 v = Velocity[i] + push * (dt / mass);
                if (v.sqrMagnitude > maxSq) v = v.normalized * maxSpeed;
                if (_settled[i])
                {
                    _settled[i] = false;
                    Settled--;
                    if (v.y < 0.2f * v.magnitude) v.y = 0.2f * v.magnitude; // blown off the boards, not into them
                    Position[i] += Vector3.up * 0.001f;
                }
                Velocity[i] = v;
            }
        }

        float Next01()
        {
            // xorshift32: no allocation, no shared state with UnityEngine.Random
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216f;
        }

        Vector3 RandomInBall()
        {
            for (int tries = 0; tries < 8; tries++)
            {
                var p = new Vector3(Next01() * 2f - 1f, Next01() * 2f - 1f, Next01() * 2f - 1f);
                if (p.sqrMagnitude <= 1f) return p;
            }
            return Vector3.zero;
        }
    }
}
