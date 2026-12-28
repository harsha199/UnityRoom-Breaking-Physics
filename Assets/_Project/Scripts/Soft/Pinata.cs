using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The piñata (spec §6.13). Hangs whole, full of 1.5 kg of sweets, and cracks a little with each blow; it opens, once, when a
    /// piece first comes off it (a hole) or a blade's edge goes into it. Opening lets the sweets out (<see cref="CandyPool"/>),
    /// takes their weight off the body and cracks.
    /// </summary>
    [AddComponentMenu("Rage Room/Pinata")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Breakable))]
    public class Pinata : MonoBehaviour
    {
        /// <summary>The papier-mâché shell alone (kg) and the sweets inside it (kg).</summary>
        public const float ShellKg = 0.8f, CandyKg = 1.5f;

        [Tooltip("The sweets' prefabs (four kinds); the scene's candy pool is made from them.")]
        public GameObject[] candyKinds = new GameObject[0];

        [Tooltip("The sweets start inside a cube this big (m) around the piñata's centre.")]
        [Min(0.05f)] public float pourSize = 0.3f;

        /// <summary>Raised once, when it opens.</summary>
        public event System.Action Opened;

        public bool IsOpen { get; private set; }
        /// <summary>How many sweets its opening let out.</summary>
        public int CandyReleased { get; private set; }

        Breakable _breakable;
        Rigidbody _body;

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            _body = GetComponent<Rigidbody>();
            _breakable.Separated += OnSeparated;
            MeleeWeapon.AnyStruck += OnStruck;
        }

        // The breakable has noted its own mass (the shell's) by now: put the sweets on top of it.
        void Start()
        {
            if (!IsOpen && _body != null) _body.mass = ShellKg + CandyKg;
            if (CandyPool.Existing == null) CandyPool.Obtain(candyKinds); // pre-warm the sweets while the room loads
        }

        void OnDestroy()
        {
            MeleeWeapon.AnyStruck -= OnStruck;
            if (_breakable != null) _breakable.Separated -= OnSeparated;
        }

        void OnSeparated(Breakable b, BreakEvent e)
        {
            if (e.newGroups > 0) Open(e.point);
        }

        void OnStruck(MeleeHit hit)
        {
            if (hit.breakable == _breakable && (hit.cut || hit.chopped)) Open(hit.point);
        }

        /// <summary>Open it now (once).</summary>
        public void Open(Vector3 at)
        {
            if (IsOpen) return;
            IsOpen = true;
            if (_body != null)
            {
                _body.mass = ShellKg;
                CandyPool pool = CandyPool.Obtain(candyKinds);
                if (pool != null)
                {
                    Vector3 centre = _body.worldCenterOfMass;
                    CandyReleased = pool.Release(centre, _body.linearVelocity, new Bounds(centre, Vector3.one * pourSize));
                }
            }
            SoftSounds.Crack(at, 6f);
            Opened?.Invoke();
        }
    }
}
