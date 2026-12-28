using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The scene's sweets (spec §6.13), made once when the scene loads (<see cref="LevelBudgets.Candy"/>, in four kinds in equal
    /// shares) so nothing is created while you play. <see cref="Release"/> lets them out of a piñata; one that lies still for a
    /// second is frozen, so a floor full of sweets costs no physics. One per scene; the piñata finds it with <see cref="Obtain"/>.
    /// Capacity is fixed by the level budget: a second piñata in the same scene gets only what the first left unreleased.
    /// </summary>
    [AddComponentMenu("Rage Room/Candy Pool")]
    [DisallowMultipleComponent]
    public class CandyPool : MonoBehaviour
    {
        [Tooltip("The sweets' prefabs (Wrapped Sweet, Toffee, Lollipop, Foil Chocolate): equal shares of the budget each.")]
        public GameObject[] kinds = new GameObject[0];

        [Tooltip("Slower than this (m/s) it is lying still.")]
        [Min(0f)] public float stillSpeed = 0.05f;

        [Tooltip("Lying still this long (s), it freezes.")]
        [Min(0.05f)] public float freezeAfter = 1f;

        [Tooltip("How fast a sweet leaves the piñata, beyond the piñata's own speed (m/s).")]
        public Vector2 outwardSpeed = new Vector2(0.5f, 1.5f);

        [Tooltip("Seed of where the sweets start and which way they spin: the same seed pours the same way.")]
        public int seed = 1;

        /// <summary>A body hitting a frozen sweet at least this fast (m/s) wakes it.</summary>
        public const float WakeSpeed = 1f;

        /// <summary>A sweet landing at least this fast (m/s) counts as landing (for the rattle).</summary>
        public const float LandingSpeed = 0.5f;

        /// <summary>This many sweets landing within <see cref="RattleWindow"/> make the rattle.</summary>
        public const int RattleCount = 5;
        public const float RattleWindow = 0.2f;

        static CandyPool s_instance;

        /// <summary>The scene's candy pool if there is one; never creates it.</summary>
        public static CandyPool Existing => s_instance;

        /// <summary>The scene's candy pool, made (and filled from <paramref name="prefabs"/>) if it isn't there yet.</summary>
        public static CandyPool Obtain(GameObject[] prefabs)
        {
            if (s_instance == null)
            {
                if (AppState.Quitting || !Application.isPlaying || prefabs == null || prefabs.Length == 0) return null;
                var go = new GameObject("[Candy Pool]");
                var pool = go.AddComponent<CandyPool>(); // Awake registers it
                pool.kinds = prefabs;
            }
            s_instance.Prewarm();
            return s_instance;
        }

        /// <summary>Sweets in the pool (out or not).</summary>
        public int Capacity => _all.Count;
        /// <summary>Sweets let out so far.</summary>
        public int Released { get; private set; }
        /// <summary>Sweets out and moving (not frozen).</summary>
        public int AwakeCount { get; private set; }
        /// <summary>Sweets out and frozen.</summary>
        public int FrozenCount { get; private set; }

        readonly List<CandyPiece> _all = new List<CandyPiece>();
        readonly List<CandyPiece> _out = new List<CandyPiece>(); // released: the ones FixedUpdate watches
        bool _warm;
        uint _state;
        int _landed;
        float _landWindowStart = float.NegativeInfinity;
        bool _rattled;

        void Awake()
        {
            if (s_instance != null && s_instance != this) { Destroy(gameObject); return; }
            s_instance = this;
        }

        void Start() => Prewarm();

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        /// <summary>Make the budget's sweets, switched off. Does nothing the second time.</summary>
        public void Prewarm()
        {
            if (_warm || kinds == null || kinds.Length == 0) return;
            _warm = true;
            _state = (uint)seed * 2654435761u + 1u;
            int total = LevelBudgets.Candy, share = total / kinds.Length, extra = total % kinds.Length;
            for (int k = 0; k < kinds.Length; k++)
            {
                int count = share + (k < extra ? 1 : 0);
                for (int i = 0; i < count; i++)
                {
                    GameObject go = Instantiate(kinds[k], transform);
                    go.name = kinds[k].name + " (candy)";
                    var piece = go.GetComponent<CandyPiece>();
                    if (piece == null) piece = go.AddComponent<CandyPiece>();
                    piece.Body = go.GetComponent<Rigidbody>();
                    piece.Pool = this;
                    go.SetActive(false);
                    _all.Add(piece);
                }
            }
        }

        float Next01()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (_state & 0xFFFFFF) / 16777216f;
        }

        /// <summary>
        /// Let every sweet still in the pool out, inside <paramref name="inside"/>, moving with <paramref name="velocity"/> (the
        /// piñata's) plus 0.5–1.5 m/s away from <paramref name="centre"/>. Returns how many came out: the whole budget the first
        /// time, then none.
        /// </summary>
        public int Release(Vector3 centre, Vector3 velocity, Bounds inside)
        {
            Prewarm();
            int count = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                CandyPiece piece = _all[i];
                if (piece.IsOut) continue;
                Vector3 at = new Vector3(inside.min.x + Next01() * inside.size.x, inside.min.y + Next01() * inside.size.y, inside.min.z + Next01() * inside.size.z);
                Vector3 away = at - centre;
                if (away.sqrMagnitude < 1e-6f) away = new Vector3(Next01() - 0.5f, Next01() - 0.5f, Next01() - 0.5f);
                away.Normalize();
                piece.IsOut = true;
                piece.IsFrozen = false;
                piece.RestTime = 0f;
                GameObject go = piece.gameObject;
                go.transform.SetParent(transform, true);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(Next01() * 360f, Next01() * 360f, Next01() * 360f));
                go.SetActive(true);
                Rigidbody body = piece.Body;
                body.isKinematic = false;
                body.linearVelocity = velocity + away * Mathf.Lerp(outwardSpeed.x, outwardSpeed.y, Next01());
                body.angularVelocity = new Vector3(Next01() - 0.5f, Next01() - 0.5f, Next01() - 0.5f) * 8f;
                _out.Add(piece);
                count++;
            }
            Released += count;
            AwakeCount += count;
            return count;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            float still2 = stillSpeed * stillSpeed;
            for (int i = 0; i < _out.Count; i++)
            {
                CandyPiece piece = _out[i];
                if (piece.IsFrozen) continue;
                Rigidbody body = piece.Body;
                if (body.linearVelocity.sqrMagnitude < still2)
                {
                    piece.RestTime += dt;
                    if (piece.RestTime >= freezeAfter)
                    {
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                        body.isKinematic = true;
                        piece.IsFrozen = true;
                        AwakeCount--;
                        FrozenCount++;
                    }
                }
                else piece.RestTime = 0f;
            }
        }

        internal void NoteWoken(CandyPiece piece)
        {
            AwakeCount++;
            FrozenCount--;
        }

        internal void NoteLanding(Vector3 at)
        {
            float now = Time.time;
            if (now - _landWindowStart > RattleWindow)
            {
                _landWindowStart = now;
                _landed = 0;
                _rattled = false;
            }
            _landed++;
            if (_landed >= RattleCount && !_rattled)
            {
                _rattled = true;
                SoftSounds.Rattle(at, _landed);
            }
        }
    }
}
