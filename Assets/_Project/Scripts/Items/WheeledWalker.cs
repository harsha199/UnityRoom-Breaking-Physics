using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A machine that rolls on its own road wheels (<see cref="GearTrain"/>) and, wound up, walks up and down a lane by
    /// itself: from where it was put, so far ahead and so far back. It turns round at each end and when something, or
    /// somebody, is in its way. Push it and it goes faster for a while. It goes on when parts are knocked off, until its
    /// wheels or the one that drives them are gone; then it rolls to a stop.
    /// </summary>
    /// <remarks>
    /// Its wheels don't rub over the floor (<see cref="PairFriction.OnWheels"/>): grip sideways, rolling resistance and
    /// the drive are here, each with a limit, so whatever it bumps into stops it. Walking counts as being shoved: it keeps
    /// upright, and what it bumps into takes no harm. A blow ends that, and a hard one lets it tip over.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GearTrain))]
    public sealed class WheeledWalker : MonoBehaviour
    {
        [Tooltip("How fast it walks by itself, m/s. 0 = only when pushed.")]
        [Min(0f)] public float pace = 0.35f;

        [Tooltip("How far it walks from where it was put, in metres: the way it faces, and back.")]
        [Min(0f)] public float ahead = 1f, back = 1f;

        [Tooltip("From its middle to its nose, and how tall it is, in metres.")]
        [Min(0f)] public float nose = 0.5f, height = 1f;

        const float Drive = 1.5f, Grip = 5f, Rolling = 0.35f, Steer = 4f; // m/s2, and rad/s2 for the steering
        const float TurnRate = 0.9f;        // rad/s
        const float LookEvery = 0.25f, LookAhead = 0.35f, InTheWay = 1f; // s, m, and kg: it pushes lighter things along
        const float Rest = 0.6f;            // s it stands still before it turns away from something
        const float Held = 1f;              // s without getting anywhere, before it backs off; and how long it does
        const float HardBlow = 1f;          // m/s: a blow that sends it off faster than this lets it tip over
        const float LetGo = 1.5f;           // s
        const float Upright = 5f;           // 1/s: how fast it rights itself while it walks or is pushed

        static readonly Collider[] s_seen = new Collider[24];

        Breakable _breakable;
        GearTrain _train;
        readonly System.Collections.Generic.List<Collider> _rolling = new System.Collections.Generic.List<Collider>(8);
        FragmentSet _set;
        Vector3 _home, _way, _mark, _markWay;
        bool _wheels, _homeward, _known, _backward;
        float _still, _look, _free, _since, _off;

        /// <summary>It is walking by itself now, or turning round.</summary>
        public bool Walking { get; private set; }

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            _train = GetComponent<GearTrain>();
            _breakable.keepsItselfUpright = true;
        }

        void OnEnable()
        {
            _breakable.InPieces += OnInPieces;
            _breakable.Damaged += OnDamaged;
            _breakable.Restored += OnRestored;
        }

        void OnDisable()
        {
            _breakable.InPieces -= OnInPieces;
            _breakable.Damaged -= OnDamaged;
            _breakable.Restored -= OnRestored;
            Roll(false);
        }

        void OnInPieces(FragmentSet set)
        {
            Roll(false); // the whole item's shape goes; its wheels carry it now
            _set = set;
        }

        void OnDamaged(Breakable whole, ImpactInfo info)
        {
            Rigidbody body = _breakable.Body;
            if (body != null && info.impulse.magnitude > HardBlow * body.mass) _free = _since = Time.time + LetGo;
        }

        void OnRestored(Breakable whole)
        {
            Roll(false);
            _set = null;
            _known = _homeward = _backward = false;
            _free = _off = 0f;
        }

        void FixedUpdate()
        {
            Walking = false;
            Rigidbody body = _breakable.Body;
            if (body == null || body.isKinematic) return;
            bool wheels = transform.up.y > 0.9f && _train.OnItsWheels;
            if (wheels != _wheels) Roll(wheels);
            for (int i = 0; i < _rolling.Count; i++) PairFriction.OnWheels(_rolling[i], true, transform.position.y);
            if (!wheels || Time.time < _free) return;
            if (!_known) Know();

            Walking = pace > 0f && _train.Runs(0) && ahead + back > 0f;
            if (!Walking && body.IsSleeping()) return;
            float dt = Time.fixedDeltaTime;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 velocity = body.linearVelocity, spin = body.angularVelocity;
            float along = Vector3.Dot(velocity, forward), aside = Vector3.Dot(velocity, side);
            float speed = 0f, turn = 0f;
            if (Walking)
            {
                _breakable.Shoved();
                Steers(forward, body.position, out speed, out turn);
                if (body.IsSleeping()) body.WakeUp();
            }
            // Pushed faster than it walks, it only loses what its wheels lose; otherwise it is driven, and braked.
            along = Mathf.MoveTowards(along, speed, (Walking && along <= pace + 0.001f ? Drive : Rolling) * dt);
            aside = Mathf.MoveTowards(aside, 0f, Grip * dt);
            body.linearVelocity = forward * along + side * aside + Vector3.up * velocity.y;
            Vector3 lean = _breakable.WasShoved ? Vector3.Cross(transform.up, Vector3.up) * Upright : spin;
            body.angularVelocity = new Vector3(lean.x, Mathf.MoveTowards(spin.y, turn, Steer * dt), lean.z);
        }

        /// <summary>Where it was put is the middle of its walk.</summary>
        void Know()
        {
            _known = true;
            _home = _breakable.Body.position;
            _way = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            _still = Time.time + 1f; // a moment after the room starts
        }

        void Steers(Vector3 forward, Vector3 at, out float speed, out float turn)
        {
            speed = turn = 0f;
            float now = Time.time;
            if (now < _still) { _since = now; return; }
            if ((at - _mark).sqrMagnitude > 0.0009f || Vector3.Angle(forward, _markWay) > 5f) // it gets somewhere
            {
                _mark = at;
                _markWay = forward;
                _since = Mathf.Max(_since, now);
            }
            else if (now - _since > Held) // wedged: back a little, and if that is no way out, on
            {
                _backward = !_backward;
                _off = now + Held;
                _since = _off;
            }
            if (now < _off)
            {
                speed = _backward ? -pace : pace;
                return;
            }
            float walked = Vector3.Dot(at - _home, _way);
            if (_homeward ? walked <= -back : walked >= ahead) _homeward = !_homeward;

            Vector3 to = _home + _way * (_homeward ? -back - 0.5f : ahead + 0.5f) - at; // a little past the end, so it arrives going straight
            to.y = 0f;
            float off = Vector3.SignedAngle(forward, to, Vector3.up);
            turn = Mathf.Clamp(off * Mathf.Deg2Rad * 2f, -TurnRate, TurnRate);
            float wide = Mathf.InverseLerp(12f, 45f, Mathf.Abs(off));
            speed = pace * (1f - wide); // on the spot: rolling on, it would need more room than the circle it turns in
            if (wide > 0.5f) return;

            if (now < _look) return;
            _look = now + LookEvery;
            if (InMyWay(forward))
            {
                _homeward = !_homeward;
                _still = now + Rest;
                speed = turn = 0f;
            }
        }

        bool InMyWay(Vector3 forward)
        {
            Vector3 middle = transform.position + forward * (nose + LookAhead * 0.5f) + Vector3.up * (height * 0.55f);
            int n = Physics.OverlapBoxNonAlloc(middle, new Vector3(0.2f, height * 0.33f, LookAhead * 0.5f), s_seen,
                Quaternion.LookRotation(forward), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = s_seen[i];
                s_seen[i] = null;
                if (found || c.transform.IsChildOf(transform)) continue;
                Rigidbody other = c.attachedRigidbody;
                found = other == null || other.isKinematic || other.mass >= InTheWay;
            }
            return found;
        }

        void Roll(bool on)
        {
            _wheels = on;
            for (int i = 0; i < _rolling.Count; i++) PairFriction.OnWheels(_rolling[i], false);
            _rolling.Clear();
            if (!on) return;
            if (_set == null) GetComponentsInChildren(false, _rolling);
            else
                for (int i = 0; i < _train.wheels.Length; i++)
                {
                    Fragment f = _train.wheels[i].onFloor ? _set.PieceAt(_train.wheels[i].piece) : null;
                    if (f != null && f.PieceCollider != null) _rolling.Add(f.PieceCollider);
                }
            for (int i = 0; i < _rolling.Count; i++) PairFriction.OnWheels(_rolling[i], true, transform.position.y);
        }
    }
}
