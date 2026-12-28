using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>
    /// Drives the held weapon: hold to wind up (longer = harder, up to a full charge), release to swing.
    /// Mouse: hold and release the left button (after clicking into the game to capture the cursor).
    /// Touch: the on-screen SwingButton.
    /// Put this on a "hand pivot" under the camera; the weapons are children of the same pivot.
    ///
    /// Aim with your eyes. When you swing, the controller does what your body does without thinking:
    ///  - it reaches: the hands move out, in or down so the striking part of the weapon passes through whatever
    ///    is under the crosshair, up to 'maxReach' away (so you can hit a pot on the floor);
    ///  - it picks the swing: a sideways swing for things standing in front of you, an overhead chop when you
    ///    look down at something or when a sideways swing would hit something else first (a mirror on a wall,
    ///    a keyboard lying on a desk). It tries each in its head and uses the one that lands on your target.
    /// </summary>
    [AddComponentMenu("Rage Room/Swing Controller")]
    [DisallowMultipleComponent]
    public class SwingController : MonoBehaviour
    {
        [Tooltip("Weapons you can switch between (children of this pivot). The first one starts in your hands.")]
        public MeleeWeapon[] loadout = new MeleeWeapon[0];

        [Tooltip("While this holds something, the button throws it: no swinging.")]
        public Grabber grabber;

        /// <summary>Plays every swing and recovery this much quicker. Blows are still measured at the old pace, so they
        /// hit and break exactly as hard as before.</summary>
        public const float SwingSpeed = 1.25f;

        [Header("Timing (seconds, before each weapon's Swing Time Scale)")]
        [Min(0.05f)] public float fullChargeTime = 0.7f;
        [Min(0.05f)] public float fastestSwing = 0.18f;
        [Min(0.05f)] public float slowestSwing = 0.45f;
        [Min(0.05f)] public float recoverTime = 0.3f;

        [Tooltip("How far (degrees) a blow that is stopped dead knocks the weapon back along its swing, at full force. It snaps back and settles while you recover. 0 = no rebound.")]
        [Range(0f, 45f)] public float reboundDegrees = 16f;

        [Tooltip("Power of a quick tap with no wind-up (0..1).")]
        [Range(0f, 1f)] public float minimumPower = 0.35f;

        [Tooltip("Speed over the swing: accelerating into the middle, where you hit things, then easing into the follow-through, like a real swing.")]
        public AnimationCurve swingCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Aim and reach")]
        [Tooltip("The view you aim with. Leave empty to use the camera this object sits under.")]
        public Camera aimCamera;

        [Tooltip("Furthest you can hit, measured from your eyes (m). Arms, a step and a lean: about 2 m lets you reach the floor in front of you.")]
        [Min(0.5f)] public float maxReach = 2f;

        [Tooltip("Closest you can hit (m). Nearer targets are struck at this distance.")]
        [Min(0.1f)] public float minReach = 0.55f;

        [Tooltip("How forgiving the aim is (m): the swing goes for the nearest thing within this distance of the crosshair line. Bigger helps on touch screens.")]
        [Range(0f, 0.4f)] public float aimAssistRadius = 0.1f;

        [Tooltip("Most the hands may shift sideways or up and down to bring the swing onto the aim point (m).")]
        [Min(0f)] public float maxAimShift = 0.6f;

        [Tooltip("Look down more steeply than this (degrees below level) and you swing overhead instead of sideways: the natural way to hit something low or lying flat.")]
        [Range(0f, 80f)] public float chopBelowAngle = 30f;

        [Tooltip("Degrees of swing per hit-detection step. A swing is checked in slices this size, however low the frame rate.")]
        [Range(2f, 30f)] public float degreesPerStep = 8f;

        [Header("Input")]
        [Tooltip("Use the left mouse button (desktop and Editor).")]
        public bool mouseInput = true;

        public MeleeWeapon Current => _current >= 0 && _current < loadout.Length ? loadout[_current] : null;

        /// <summary>0..1 how wound-up the current swing is (handy for a UI power meter).</summary>
        public float Charge01 { get; private set; }

        public bool IsBusy => _state != State.Idle;

        /// <summary>True while winding up (button held, swing not yet started).</summary>
        public bool IsCharging => _state == State.Charging;

        /// <summary>True from letting go until the blow is stopped or has gone right through: the weapon can hit.</summary>
        public bool IsSwinging => _state == State.Swinging;

        /// <summary>0..1 how far along its arc the swing is.</summary>
        public float Through01 => _state == State.Swinging ? swingCurve.Evaluate(Mathf.Clamp01(_timer)) : 0f;

        /// <summary>True while the weapon comes back to rest after a swing.</summary>
        public bool IsRecovering => _state == State.Recovering;

        /// <summary>0..1 how far back to rest it is.</summary>
        public float Recovered01 => _state == State.Recovering ? Mathf.Clamp01(_timer) : 0f;

        /// <summary>True while winding up for, or making, an overhead chop (false = sideways swing).</summary>
        public bool IsChop => _chop;

        enum State { Idle, Charging, Swinging, Recovering }

        /// <summary>What the player is looking at, in the space the hand pivot moves in (its parent's).</summary>
        struct Aim
        {
            public Vector3 eye, forward;
            public float lookDown;      // degrees below level
            public bool hasTarget;
            public Vector3 target;      // point to strike, already limited to your reach
            public Collider collider;
            public Rigidbody body;
        }

        struct Plan
        {
            public Vector3 to;          // pose the swing ends in
            public Vector3 reach;       // hand offset that brings the swing onto the target
            public float blendEnd;      // share of the swing by which the hands have finished reaching
            public bool lands;          // rehearsal says: the first thing this swing touches is the target
        }

        const int PathSamples = 32;
        const int RehearsalSteps = 24;
        const float StyleCheckInterval = 0.15f;

        State _state = State.Idle;
        float _timer;
        float _swingDuration;
        float _swingAngle;
        Vector3 _pose;
        Vector3 _windup;         // wind-up pose currently being shown (blends between sideways and overhead)
        Vector3 _swingFrom;
        Vector3 _swingTo;
        Vector3 _recoverFrom;
        Vector3 _basePosition;
        Vector3 _reach;          // hand offset planned for this swing (in the pivot's parent space)
        Vector3 _reachNow;       // hand offset applied right now
        Vector3 _reachRecoverFrom;
        Vector3 _rebound;        // knock-back (pose degrees) played over the recovery after a blocked hit
        float _reachBlendEnd = 0.3f;
        bool _chop;
        float _nextStyleCheck;
        int _current;
        Vector3[] _strikeLocal = new Vector3[0];
        Vector3[] _strikePrevious = new Vector3[0];

        void Awake()
        {
            _basePosition = transform.localPosition;
            if (GetComponent<SwingVoice>() == null) gameObject.AddComponent<SwingVoice>(); // rooms built before it existed get it too
        }

        void Start()
        {
            for (int i = 0; i < loadout.Length; i++)
                if (loadout[i] != null) loadout[i].gameObject.SetActive(i == _current);
            MeleeWeapon weapon = Current;
            _pose = weapon != null ? weapon.idlePose : Vector3.zero;
            ApplyPose();
        }

        /// <summary>Start winding up (button pressed).</summary>
        public void BeginCharge()
        {
            MeleeWeapon weapon = Current;
            if (_state != State.Idle || weapon == null) return;
            if (grabber != null && grabber.Held != null) return;
            _state = State.Charging;
            _timer = 0f;
            Charge01 = 0f;
            _chop = ChooseStyle(weapon);
            _windup = _chop ? weapon.chopWindupPose : weapon.windupPose;
            _nextStyleCheck = Time.time + StyleCheckInterval;
        }

        /// <summary>Give up a charge without swinging (the pause menu came up in the middle of it).</summary>
        public void Abort()
        {
            if (_state != State.Charging) return;
            _state = State.Idle;
            Charge01 = 0f;
        }

        /// <summary>Let go and swing (button released).</summary>
        public void Release()
        {
            if (_state == State.Charging) StartSwing();
        }

        /// <summary>Switch to another weapon in the loadout (only while not swinging).</summary>
        public void Equip(int index)
        {
            if (index < 0 || index >= loadout.Length || loadout[index] == null) return;
            if (index == _current || _state != State.Idle) return;
            MeleeWeapon old = Current;
            if (old != null)
            {
                old.EndStrike();
                old.gameObject.SetActive(false);
            }
            _current = index;
            Current.gameObject.SetActive(true);
            _pose = Current.idlePose;
            _reachNow = Vector3.zero;
            ApplyPose();
        }

        /// <summary>Put the weapon in hand away and hold nothing (for a thrown or sprayed weapon). Only while not swinging.</summary>
        public void Holster()
        {
            if (_state != State.Idle) return;
            MeleeWeapon old = Current;
            if (old != null)
            {
                old.EndStrike();
                old.gameObject.SetActive(false);
            }
            _current = -1;
            _reachNow = Vector3.zero;
        }

        /// <summary>Where a weapon is in the loadout, or -1.</summary>
        public int IndexOf(MeleeWeapon weapon)
        {
            for (int i = 0; i < loadout.Length; i++)
                if (loadout[i] == weapon) return i;
            return -1;
        }

        void Update()
        {
            if (mouseInput) ReadMouse();
            MeleeWeapon weapon = Current;
            float dt = Time.deltaTime;
            if (weapon == null || dt <= 0f) return;

            switch (_state)
            {
                case State.Idle:
                {
                    float ease = 1f - Mathf.Exp(-10f * dt);
                    _pose = Vector3.Lerp(_pose, weapon.idlePose, ease);
                    _reachNow = Vector3.Lerp(_reachNow, Vector3.zero, ease);
                    break;
                }

                case State.Charging:
                {
                    _timer += dt;
                    Charge01 = Mathf.Clamp01(_timer / (fullChargeTime * weapon.SwingTimeScale));
                    // You may look somewhere else while winding up: keep the wind-up matching the swing you'd make.
                    if (Time.time >= _nextStyleCheck)
                    {
                        _nextStyleCheck = Time.time + StyleCheckInterval;
                        _chop = ChooseStyle(weapon);
                    }
                    Vector3 wanted = _chop ? weapon.chopWindupPose : weapon.windupPose;
                    _windup = Vector3.Lerp(_windup, wanted, 1f - Mathf.Exp(-14f * dt));
                    _pose = Vector3.Lerp(weapon.idlePose, _windup, Smooth(Charge01));
                    break;
                }

                case State.Swinging:
                {
                    float t0 = Mathf.Clamp01(_timer);
                    _timer += dt * SwingSpeed / _swingDuration;
                    float t1 = Mathf.Clamp01(_timer);

                    // Slice the frame's share of the swing into small steps, so hit detection follows the arc
                    // (not a straight line cutting its corner) even when the frame rate drops.
                    float degrees = Mathf.Abs(swingCurve.Evaluate(t1) - swingCurve.Evaluate(t0)) * _swingAngle;
                    int steps = Mathf.Clamp(Mathf.CeilToInt(degrees / degreesPerStep), 1, 12);
                    bool stopped = false;
                    MeleeHit blockingHit = default;
                    for (int i = 1; i <= steps && !stopped; i++)
                    {
                        float progress = swingCurve.Evaluate(Mathf.Lerp(t0, t1, (float)i / steps));
                        // Interpolate the angles themselves (not quaternions) so the swing always travels through the front.
                        _pose = Vector3.LerpUnclamped(_swingFrom, _swingTo, progress);
                        _reachNow = _reach * Smooth(Mathf.Clamp01(progress / _reachBlendEnd));
                        ApplyPose();
                        stopped = !weapon.Sweep(dt * SwingSpeed / steps, out blockingHit);
                    }
                    if (stopped) BeginRecover(ReboundFor(weapon, blockingHit)); // stopped dead: bounce back
                    else if (t1 >= 1f) BeginRecover(Vector3.zero);             // swung through
                    return;
                }

                case State.Recovering:
                {
                    _timer += dt * SwingSpeed / (recoverTime * weapon.SwingTimeScale);
                    float ease = Smooth(Mathf.Clamp01(_timer));
                    _pose = Vector3.Lerp(_recoverFrom, weapon.idlePose, ease) + _rebound * ReboundCurve(Mathf.Clamp01(_timer));
                    _reachNow = Vector3.Lerp(_reachRecoverFrom, Vector3.zero, ease);
                    if (_timer >= 1f) _state = State.Idle;
                    break;
                }
            }
            ApplyPose();
        }

        void StartSwing()
        {
            MeleeWeapon weapon = Current;
            float power = Mathf.Lerp(minimumPower, 1f, Charge01);
            _swingDuration = Mathf.Max(0.02f, Mathf.Lerp(slowestSwing, fastestSwing, power) * weapon.SwingTimeScale);
            _swingFrom = _pose; // a partial wind-up means a shorter arc, so a weaker hit

            // Make the swing you wound up for (sideways or overhead was decided while winding up); only the
            // reach is worked out afresh, from where the weapon is right now.
            _swingTo = _chop ? weapon.chopFollowThroughPose : weapon.followThroughPose;
            Plan plan = FindAim(weapon, out Aim aim)
                ? PlanSwing(weapon, _pose, _swingTo, aim, false)
                : new Plan { to = _swingTo, blendEnd = 0.3f };
            _reach = plan.reach;
            _reachBlendEnd = plan.blendEnd;
            _swingAngle = (_swingTo - _swingFrom).magnitude;

            _timer = 0f;
            _state = State.Swinging;
            weapon.BeginStrike(power);
        }

        // ------------------------------------------------------------------------------ aiming and planning

        /// <summary>
        /// Sideways or overhead? Start with what the view suggests (looking down = overhead) and rehearse it; if it
        /// would not land on the target but the other style would, use the other. Returns true for overhead.
        /// Cost: at most two rehearsals (RehearsalSteps x strike points sphere casts each), every StyleCheckInterval.
        /// </summary>
        bool ChooseStyle(MeleeWeapon weapon)
        {
            if (!FindAim(weapon, out Aim aim)) return false;
            bool overheadFirst = aim.lookDown > chopBelowAngle;
            if (!aim.hasTarget || Lands(weapon, overheadFirst, aim)) return overheadFirst;
            return Lands(weapon, !overheadFirst, aim) ? !overheadFirst : overheadFirst;
        }

        /// <summary>Would a full swing in this style, from its wind-up pose, land on the target first?</summary>
        bool Lands(MeleeWeapon weapon, bool overhead, in Aim aim) => overhead
            ? PlanSwing(weapon, weapon.chopWindupPose, weapon.chopFollowThroughPose, aim, true).lands
            : PlanSwing(weapon, weapon.windupPose, weapon.followThroughPose, aim, true).lands;

        /// <summary>Where the player is looking and what is there, within reach.</summary>
        bool FindAim(MeleeWeapon weapon, out Aim aim)
        {
            aim = default;
            Camera cam = aimCamera != null ? aimCamera : GetComponentInParent<Camera>();
            if (cam == null) cam = Camera.main;
            if (cam == null) return false;

            Transform view = cam.transform;
            Transform parent = transform.parent;
            aim.eye = parent != null ? parent.InverseTransformPoint(view.position) : view.position;
            aim.forward = parent != null ? parent.InverseTransformDirection(view.forward).normalized : view.forward;
            aim.lookDown = Mathf.Asin(Mathf.Clamp(-view.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

            // A fat ray, so near misses still count (kind to thumbs).
            var ray = new Ray(view.position, view.forward);
            RaycastHit hit;
            bool found = aimAssistRadius > 0.001f
                ? Physics.SphereCast(ray, aimAssistRadius, out hit, maxReach + 0.5f, weapon.hitMask, QueryTriggerInteraction.Ignore)
                : Physics.Raycast(ray, out hit, maxReach + 0.5f, weapon.hitMask, QueryTriggerInteraction.Ignore);
            if (!found || hit.collider.transform.root == transform.root) return true; // looking at nothing you can reach

            aim.hasTarget = true;
            aim.collider = hit.collider;
            aim.body = hit.rigidbody;
            // Strike the point that was actually found (it can be a little off the centre line), no further than you can reach.
            Vector3 struck = hit.point;
            WoodPiece wood = WoodPiece.Of(hit.rigidbody);
            if (wood != null && wood.InNotch(view.position, view.forward, maxReach + 0.5f, out Vector3 floor)) struck = floor;
            Vector3 target = parent != null ? parent.InverseTransformPoint(struck) : struck;
            float depth = Vector3.Dot(target - aim.eye, aim.forward);
            aim.target = target + aim.forward * (Mathf.Clamp(depth, minReach, maxReach) - depth);
            return true;
        }

        /// <summary>
        /// Plans one swing from pose 'from' to pose 'to':
        /// 1) find its "sweet spot": where the middle of the striking part passes closest to the view line;
        /// 2) the hand offset is whatever moves that spot onto the target;
        /// 3) optionally rehearse it to see what it would touch first.
        /// </summary>
        Plan PlanSwing(MeleeWeapon weapon, Vector3 from, Vector3 to, in Aim aim, bool rehearse)
        {
            var plan = new Plan { to = to, blendEnd = 0.3f };
            int count = CacheStrikePoints(weapon);
            if (count == 0) return plan;
            Vector3 striker = Vector3.zero;
            for (int i = 0; i < count; i++) striker += _strikeLocal[i];
            striker /= count;

            float bestMiss = float.MaxValue, bestProgress = 0.5f, bestDepth = 0f;
            Vector3 bestPoint = Vector3.zero;
            for (int i = 0; i <= PathSamples; i++)
            {
                float progress = (float)i / PathSamples;
                Vector3 p = _basePosition + Quaternion.Euler(Vector3.LerpUnclamped(from, to, progress)) * striker;
                Vector3 fromEye = p - aim.eye;
                float depth = Vector3.Dot(fromEye, aim.forward);
                if (depth < 0.2f) continue; // beside or behind you
                float miss = (fromEye - aim.forward * depth).sqrMagnitude;
                if (miss < bestMiss)
                {
                    bestMiss = miss;
                    bestProgress = progress;
                    bestDepth = depth;
                    bestPoint = p;
                }
            }
            if (bestMiss == float.MaxValue) return plan; // this swing never comes round to the front

            Vector3 target = aim.hasTarget ? aim.target : aim.eye + aim.forward * bestDepth;
            Vector3 offset = target - bestPoint;
            float along = Vector3.Dot(offset, aim.forward);
            Vector3 sideways = Vector3.ClampMagnitude(offset - aim.forward * along, maxAimShift);
            plan.reach = sideways + aim.forward * along;
            // The hands finish reaching exactly as the sweet spot comes round, so the reach adds no speed to the hit.
            plan.blendEnd = Mathf.Clamp(bestProgress, 0.1f, 1f);
            plan.lands = rehearse && aim.hasTarget && Rehearse(weapon, from, plan, aim, count);
            return plan;
        }

        /// <summary>
        /// Runs the planned swing through the physics scene without hitting anything. True if it reaches the target
        /// before anything solid enough to stop the weapon gets in the way.
        /// </summary>
        bool Rehearse(MeleeWeapon weapon, Vector3 from, in Plan plan, in Aim aim, int count)
        {
            Transform parent = transform.parent;
            for (int step = 0; step <= RehearsalSteps; step++)
            {
                float progress = (float)step / RehearsalSteps;
                Vector3 hand = _basePosition + plan.reach * Smooth(Mathf.Clamp01(progress / plan.blendEnd));
                Quaternion rotation = Quaternion.Euler(Vector3.LerpUnclamped(from, plan.to, progress));

                float reachesTarget = float.MaxValue, stopped = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = hand + rotation * _strikeLocal[i];
                    if (parent != null) p = parent.TransformPoint(p);
                    if (step > 0)
                    {
                        weapon.Probe(_strikePrevious[i], p, aim.collider, aim.body, out float targetAt, out float stoppedAt);
                        if (targetAt < reachesTarget) reachesTarget = targetAt;
                        if (stoppedAt < stopped) stopped = stoppedAt;
                    }
                    _strikePrevious[i] = p;
                }
                if (reachesTarget != float.MaxValue && reachesTarget <= stopped) return true; // gets there first
                if (stopped != float.MaxValue) return false;                                  // something solid is in the way
            }
            return false; // never reaches it
        }

        /// <summary>Strike point positions in the hand pivot's own space. Returns how many there are.</summary>
        int CacheStrikePoints(MeleeWeapon weapon)
        {
            int total = weapon.strikePoints.Length;
            if (_strikeLocal.Length < total)
            {
                _strikeLocal = new Vector3[total];
                _strikePrevious = new Vector3[total];
            }
            int count = 0;
            for (int i = 0; i < total; i++)
                if (weapon.strikePoints[i] != null) _strikeLocal[count++] = transform.InverseTransformPoint(weapon.strikePoints[i].position);
            return count;
        }

        void BeginRecover(Vector3 rebound)
        {
            MeleeWeapon weapon = Current;
            if (weapon != null) weapon.EndStrike();
            _recoverFrom = _pose;
            _reachRecoverFrom = _reachNow;
            _rebound = rebound;
            _timer = 0f;
            Charge01 = 0f;
            _state = State.Recovering;
        }

        /// <summary>Knock-back for a blow that was stopped dead: back along the swing, more for a harder blow.</summary>
        Vector3 ReboundFor(MeleeWeapon weapon, in MeleeHit hit)
        {
            if (hit.chopped) return Vector3.zero; // a blade that bit into wood stays in: no bounce
            Vector3 back = _swingFrom - _swingTo;
            if (reboundDegrees <= 0f || back.sqrMagnitude < 1e-6f) return Vector3.zero;
            return back.normalized * (reboundDegrees * Mathf.Clamp01(hit.impulse / weapon.loudImpulse));
        }

        /// <summary>0 at the impact, a fast kick out (peak at about a fifth of the recovery), settling to exactly 0.</summary>
        static float ReboundCurve(float t)
        {
            float x = t / 0.18f;
            return x * Mathf.Exp(1f - x) * (1f - t);
        }

        void ReadMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame && !PauseMenu.ClosedThisFrame) BeginCharge();
            // A release always counts: the cursor can be freed mid-wind-up (Esc, the weapon menu), and the wind-up must still end.
            if (mouse.leftButton.wasReleasedThisFrame) { if (PauseMenu.AnyOpen) Abort(); else Release(); }
        }

        void ApplyPose()
        {
            transform.localRotation = Quaternion.Euler(_pose);
            transform.localPosition = _basePosition + _reachNow;
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);
    }
}
