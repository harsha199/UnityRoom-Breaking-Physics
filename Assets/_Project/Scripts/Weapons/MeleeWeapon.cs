using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>What happened when a weapon struck something.</summary>
    public struct MeleeHit
    {
        public Collider collider;
        public Breakable breakable;
        public Vector3 point;
        public Vector3 normal;

        /// <summary>How hard it was, 0..1, before the break rule (HitStrength).</summary>
        public float strength;

        /// <summary>Impulse delivered along the contact normal (Ns).</summary>
        public float impulse;

        /// <summary>The hit broke something off (on the glue path: at least one part separated).</summary>
        public bool broke;

        /// <summary>True if the blow snapped a jointed part off its structure (a chair leg, a printer tray).</summary>
        public bool snappedOff;

        /// <summary>True if the swing was stopped dead: a wall, or something too heavy for this tool.</summary>
        public bool blocked;

        /// <summary>A blade's edge cut it through (spec §6.3).</summary>
        public bool cut;

        /// <summary>A blade's edge chopped into it (too tough to cut, or it couldn't be sliced): the blade sticks.</summary>
        public bool chopped;

        /// <summary>It took a chip out of a log, or cracked it: a solid blow, however hard. Only wood coming apart is a smash.</summary>
        public bool chipped;

        /// <summary>The weight of a log that fell in two at this blow (kg): slow motion goes by it.</summary>
        public float brokenMass;

        /// <summary>0..1: how much of the tool's speed this hit took away (1 = stopped dead or bounced back).</summary>
        public float resistance;

        /// <summary>The weapon that struck.</summary>
        public MeleeWeapon weapon;
    }

    /// <summary>
    /// A hand-held smashing tool. Hit detection sweeps small spheres along the striking part between frames,
    /// so even a 30 m/s swing can't skip through a thin pane of glass. The impulse comes from real collision
    /// physics (see ImpactPhysics): a sledgehammer cracks a toilet that a golf club just bounces off.
    /// Weapons have no colliders of their own; all their contact goes through Sweep().
    /// </summary>
    [AddComponentMenu("Rage Room/Melee Weapon")]
    [DisallowMultipleComponent]
    public class MeleeWeapon : MonoBehaviour
    {
        [Header("Real-world physics")]
        [Tooltip("Effective striking mass (kg): the tool plus the share of your arm that moves with it. Golf club ~0.6, bat ~1.5, crowbar ~2, steel pipe ~2.5, sledgehammer ~5.5.")]
        [Min(0.05f)] public float strikeMass = 1.5f;

        [Header("Physics from the model (spec §6.6)")]
        [Tooltip("Moment of inertia about the grip (kg·m²), measured from the weapon's model. Above 0, a blow carries I ÷ r² at the contact " +
                 "and the swing and wind-up scale with it; 0 uses the hand-set strike mass and swing time scale.")]
        [Min(0f)] public float gripInertia;

        [Tooltip("Where the hand holds it. The distance r in I ÷ r² runs from here.")]
        public Transform grip;

        [Header("Hands (spec §6.1)")]
        [Tooltip("The right hand's grip point on the model, and how its fingers close there.")]
        public Transform gripMain;
        public GripPose gripPose;
        [Tooltip("The left hand's second grip, for a weapon held in two hands; empty for one hand.")]
        public Transform gripOff;
        public GripPose gripPoseOff;

        [Tooltip("1 = steel, 0.9 = aluminium, 0.75 = wood, 0.3 = rubber mallet.")]
        [Range(0.05f, 1f)] public float hardness = 0.75f;

        [Tooltip("Bounce of the strike (coefficient of restitution). Golf club heads are springy (~0.5); sledgehammers are dead (~0.1).")]
        [Range(0f, 1f)] public float restitution = 0.3f;

        [Tooltip("How much a glancing blow drags things sideways.")]
        [Range(0f, 1.5f)] public float friction = 0.4f;

        [Tooltip("Safety cap on striking speed (m/s). A pro baseball swing peaks around 35 m/s; this stops a wild mouse flick from making absurd hits.")]
        [Min(1f)] public float maxStrikeSpeed = 35f;

        [Header("Hit detection")]
        [Tooltip("Points along the striking part (bat barrel, hammer head). A sphere is swept from each point's last position to its current one.")]
        public Transform[] strikePoints = new Transform[0];

        [Min(0.005f)] public float strikeRadius = 0.035f;

        [Tooltip("What the weapon can hit. The Player layer, and anything on the same root object as the weapon, is always left out.")]
        public LayerMask hitMask = Physics.DefaultRaycastLayers;

        [Header("Swing poses (hand pivot rotation in degrees: x = pitch, y = yaw, z = roll)")]
        [Tooltip("Resting on your shoulder.")]
        public Vector3 idlePose = new Vector3(-55f, 25f, 0f);
        [Tooltip("Sideways swing, wound up behind you. The swing runs from here to the follow-through; the hands shift by themselves so it passes through the point you're aiming at.")]
        public Vector3 windupPose = new Vector3(-22f, 105f, 0f);
        public Vector3 followThroughPose = new Vector3(-18f, -115f, 0f);

        [Tooltip("Overhead chop, raised behind your head. Used by itself when you look down at something, or when a sideways swing would hit something else first. For a tool that only chops (a sledgehammer), give both pairs the same poses.")]
        public Vector3 chopWindupPose = new Vector3(-140f, -10f, 0f);
        public Vector3 chopFollowThroughPose = new Vector3(55f, -12f, 0f);

        [Tooltip("Heavier tools swing slower: sledgehammer ~2, steel pipe ~1.2, golf club ~0.8.")]
        [Min(0.1f)] public float swingTimeScale = 1f;

        [Header("Feedback")]
        [Tooltip("The weapon's own sounds. The Arsenal sets it from the weapon's definition; without one, the shared sounds below play.")]
        public WeaponVoice voice;

        [Tooltip("The tool's own sound when it hits something it doesn't break (wooden thunk, metal clang).")]
        public SoundSet impactSounds = new SoundSet();

        [Tooltip("The swing's pitch (the middle of its range). Its clips only play, once as the swing starts, if the project has no swing loops (SwingVoice).")]
        public SoundSet swingSounds = new SoundSet();

        [Tooltip("The recorded whoosh, by how fast the swing is: light, medium, heavy. Used like the swing sound above, and before it.")]
        public LayeredSound whoosh = new LayeredSound();

        [Tooltip("The recorded sound of the weapon's own material (wood knock, metal ring) on each hit, by how hard. Empty = the impact sound above.")]
        public LayeredSound ownHit = new LayeredSound();

        [Tooltip("A blade drawn through something.")]
        public SoundSet sliceSounds = new SoundSet();

        [Tooltip("A glancing hit that drags along something hard.")]
        public SoundSet scrapeSounds = new SoundSet();

        [Tooltip("The thunk when a chop sticks.")]
        public SoundSet chopSounds = new SoundSet();

        [Tooltip("Cartoon boing on a solid hit to a round thing (the frying pan). Turned off by Settings > Feel > Comic sounds.")]
        public SoundSet boingSounds = new SoundSet();

        [Tooltip("Motion trail along the striking part, shown only while swinging. Create Test Room Scene adds one.")]
        public TrailRenderer trail;

        [Tooltip("Impulse (Ns) that plays the impact sound at full volume.")]
        [Min(0.01f)] public float loudImpulse = 20f;

        /// <summary>The impulse of a hit at full strength (Ns). WeaponBuilder fills it; 0 falls back to loudImpulse.</summary>
        [Min(0f)] public float expectedImpulse;
        float _power = 1f;

        /// <summary>The strength of an impulse delivered by the swing in progress.</summary>
        public float StrengthOf(float impulse) => HitStrength.Of(impulse, expectedImpulse > 0f ? expectedImpulse : loudImpulse, _power, HitScale);

        void Raise(ref MeleeHit hit)
        {
            hit.strength = StrengthOf(hit.impulse);
            if (hit.chipped) hit.strength = Mathf.Clamp(hit.strength, HitStrength.SolidFrom, HitStrength.SmashAbove);
            Struck?.Invoke(hit);
            SoundLog.Hit(hit, false);
            AnyStruck?.Invoke(hit);
        }

        /// <summary>Raised for every object struck. Hook up haptics, camera shake or scoring here.</summary>
        public event System.Action<MeleeHit> Struck;

        /// <summary>Raised for every object struck by any weapon (ImpactFeel listens here).</summary>
        public static event System.Action<MeleeHit> AnyStruck;

        /// <summary>What a hit's strength is multiplied by (Overdrive). 1 = as swung.</summary>
        public static float HitScale { get; set; } = 1f;

        /// <summary>Raised when any weapon starts a swing, with its power (0..1).</summary>
        public static event System.Action<MeleeWeapon, float> AnyStrikeBegan;

        public bool IsStriking { get; private set; }

        /// <summary>
        /// The mass a blow at <paramref name="worldPoint"/> carries: I_grip ÷ r² when the weapon has a grip inertia (so the
        /// same swing hits harder at the tip of a long head than near the hand), else the hand-set strike mass.
        /// </summary>
        public float EffectiveMassAt(Vector3 worldPoint)
        {
            if (gripInertia <= 0f) return strikeMass;
            Vector3 pivot = grip != null ? grip.position : transform.position;
            return WeaponPhysics.EffectiveMass(gripInertia, Vector3.Distance(pivot, worldPoint));
        }

        /// <summary>The effective mass at the middle of the striking part: what stops a swing and what the menu quotes.</summary>
        float NominalMass()
        {
            if (gripInertia <= 0f) return strikeMass;
            Transform middle = strikePoints != null && strikePoints.Length > 0 ? strikePoints[strikePoints.Length / 2] : null;
            return EffectiveMassAt(middle != null ? middle.position : transform.position);
        }

        /// <summary>How much slower the swing and wind-up run than the bat's: from the inertia if it has one, else the hand-set scale.</summary>
        public float SwingTimeScale => gripInertia > 0f ? WeaponPhysics.SwingTimeFactor(gripInertia) : swingTimeScale;

        struct Candidate
        {
            public Collider collider;
            public Rigidbody body;
            public Vector3 point;
            public Vector3 normal;
            public Vector3 velocity;
            public float time;
        }

        sealed class EarliestFirst : IComparer<Candidate>
        {
            public static readonly EarliestFirst Instance = new EarliestFirst();
            public int Compare(Candidate a, Candidate b) => a.time.CompareTo(b.time);
        }

        /// <summary>Something this many times heavier than the weapon stops a swing dead (see the 'blocked' rule in Resolve).</summary>
        const float StopsSwingMassRatio = 2f;

        RaycastHit[] _castHits = new RaycastHit[16]; // grows when a query fills it: see SphereCastAll
        readonly List<Candidate> _candidates = new List<Candidate>(32);
        readonly HashSet<Object> _struckThisSwing = new HashSet<Object>();
        Vector3[] _previous = new Vector3[0];
        float _momentum = 1f;
        /// <summary>Edge speed (m/s) that drives a chop: a quick tap, and a full wind-up.</summary>
        const float QuickChopSpeed = 13.5f, FullChopSpeed = 20f;

        /// <summary>The mass a blow has to move: the body (or the structure it is joined into); infinite when it can't move.</summary>
        static float ItemMass(Rigidbody body, float connectedMass)
            => body != null && !body.isKinematic ? Mathf.Max(body.mass, connectedMass) : float.PositiveInfinity;

        // Blade (spec §6.3): null for a blunt tool.
        Blade _blade;
        int _swingId;
        int _cutsThisSwing;
        static int s_swings;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            // Static events survive between play sessions when domain reload is off; old scenes' listeners must go.
            AnyStruck = null;
            AnyStrikeBegan = null;
            HitScale = 1f;
            s_enabled.Clear();
        }

        /// <summary>Every enabled weapon: cloth reads the striking ones each tick (ClothWorld).</summary>
        internal static readonly List<MeleeWeapon> s_enabled = new List<MeleeWeapon>();

        Collider[] _ownColliders;

        void OnEnable()
        {
            if (!s_enabled.Contains(this)) s_enabled.Add(this);
        }

        /// <summary>
        /// The weapon's strike volume in world space now (cloth uses it, spec §6.4): from the grip to the farthest point of
        /// its colliders along its length (grip to farthest strike point), with the largest collider half-thickness as the
        /// radius. A weapon whose colliders are off (held) or that has none uses its strike points and strike radius.
        /// </summary>
        public void StrikeCapsule(out Vector3 a, out Vector3 b, out float radius)
        {
            a = grip != null ? grip.position : transform.position;
            Vector3 far = a;
            float farSq = 0f;
            for (int i = 0; i < strikePoints.Length; i++)
            {
                if (strikePoints[i] == null) continue;
                Vector3 p = strikePoints[i].position;
                float d = (p - a).sqrMagnitude;
                if (d > farSq) { farSq = d; far = p; }
            }
            float reach = Mathf.Sqrt(farSq);
            Vector3 axis = reach > 1e-4f ? (far - a) / reach : transform.up;
            radius = strikeRadius;
            if (_ownColliders == null) _ownColliders = GetComponentsInChildren<Collider>(true);
            float thickest = 0f;
            for (int i = 0; i < _ownColliders.Length; i++)
            {
                Collider c = _ownColliders[i];
                if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                Bounds box = c.bounds;
                Vector3 e = box.extents;
                reach = Mathf.Max(reach, Vector3.Dot(box.center - a, axis) + Mathf.Abs(axis.x) * e.x + Mathf.Abs(axis.y) * e.y + Mathf.Abs(axis.z) * e.z);
                thickest = Mathf.Max(thickest, ThrowablePool.SmallestHalfSize(c));
            }
            if (thickest > 0f) radius = thickest;
            b = a + axis * reach;
        }

        void Awake()
        {
            hitMask = hitMask & ~RageRoomLayers.PlayerMask;
            if (trail != null) trail.emitting = false;
        }

        void OnDisable()
        {
            s_enabled.Remove(this);
            IsStriking = false;
            if (trail != null)
            {
                trail.emitting = false;
                trail.Clear(); // put away mid-swing: don't leave a streak hanging in the air
            }
        }

        /// <summary>Start of a full-power swing: from now on Sweep() can hit things.</summary>
        public void BeginStrike() => BeginStrike(1f);

        /// <summary>Start of a swing of the given power (0..1): trail on, and from now on Sweep() can hit things. SwingVoice makes its sound.</summary>
        public void BeginStrike(float power)
        {
            IsStriking = true;
            _momentum = 1f;
            _swingId = ++s_swings;
            _cutsThisSwing = 0;
            _blade = GetComponent<Blade>(); // once a swing: a blade fitted at runtime counts from its next swing
            _struckThisSwing.Clear();
            RememberPositions();

            power = Mathf.Clamp01(power);
            _power = power;
            Vector3 middle = strikePoints.Length > 0 && strikePoints[strikePoints.Length / 2] != null
                ? strikePoints[strikePoints.Length / 2].position : transform.position;
            if (!SwingVoice.Hears(this)) // no swing loops in the project: the one whoosh, from the wind-up
            {
                if (whoosh != null && whoosh.HasClips)
                    ImpactAudio.PlayLayered(whoosh, middle, Mathf.Lerp(0.15f, 1f, power), whoosh.referenceSize, 0f, null);
                else
                    ImpactAudio.Play(swingSounds, middle, Mathf.Lerp(0.3f, 1f, power));
            }
            if (trail != null)
            {
                trail.Clear();
                trail.emitting = true;
            }
            AnyStrikeBegan?.Invoke(this, power);
        }

        /// <summary>End of the swing (finished, or stopped by something). The trail fades out by itself.</summary>
        public void EndStrike()
        {
            IsStriking = false;
            if (trail != null) trail.emitting = false;
        }

        /// <summary>
        /// Sweep the strike points from their last positions to the current ones and resolve hits in the order
        /// they happen. Returns false if something stopped the swing.
        /// </summary>
        public bool Sweep(float deltaTime, out MeleeHit blockingHit)
        {
            blockingHit = default;
            if (!IsStriking || deltaTime <= 0f || _previous.Length != strikePoints.Length)
            {
                RememberPositions();
                return true;
            }

            Transform wielder = transform.root;
            _candidates.Clear();
            for (int i = 0; i < strikePoints.Length; i++)
            {
                Transform point = strikePoints[i];
                if (point == null) continue;
                Vector3 from = _previous[i];
                Vector3 delta = point.position - from;
                float distance = delta.magnitude;
                if (distance < 1e-5f) continue;

                Vector3 direction = delta / distance;
                Vector3 velocity = Vector3.ClampMagnitude(delta / deltaTime, maxStrikeSpeed);
                int count = SphereCastAll(from, direction, distance, hitMask);
                for (int k = 0; k < count; k++)
                {
                    RaycastHit h = _castHits[k];
                    if (h.collider == null || h.collider.transform.root == wielder) continue; // never hit yourself
                    if (h.rigidbody != null && h.rigidbody.GetComponent<WoodChip>() != null) continue; // a loose chip doesn't stop a swing
                    Vector3 contact = h.point;
                    Vector3 normal = h.normal;
                    if (h.distance <= 0f && contact == Vector3.zero)
                    {
                        // Already touching at the start of the sweep: Unity reports no contact point, so estimate one.
                        contact = SupportsClosestPoint(h.collider) ? h.collider.ClosestPoint(from) : from;
                        normal = -direction;
                    }
                    _candidates.Add(new Candidate
                    {
                        collider = h.collider,
                        body = h.rigidbody,
                        point = contact,
                        normal = normal,
                        velocity = velocity,
                        time = h.distance / distance,
                    });
                }
            }
            RememberPositions();
            if (_candidates.Count == 0) return true;

            _candidates.Sort(EarliestFirst.Instance);
            bool stopped = false;
            for (int c = 0; c < _candidates.Count; c++)
            {
                Candidate candidate = _candidates[c];
                Object key = candidate.body != null ? (Object)candidate.body : candidate.collider;
                if (_struckThisSwing.Contains(key)) continue; // each object is struck once per swing

                // Not a strike if the weapon is only brushing past (moving away from that surface). It may still
                // drive into the same object a moment later, so don't count it as struck yet.
                if (!Resolve(candidate, out MeleeHit hit)) continue;
                _struckThisSwing.Add(key);

                // If something stops the swing, still resolve the rest of this slice: a weapon is a rigid bar, so
                // everything it reaches in the same few centimetres of travel is struck at the same moment. A bat
                // coming down on a keyboard hits the keyboard and the desk under it together.
                if (hit.blocked && !stopped)
                {
                    stopped = true;
                    blockingHit = hit;
                }
            }
            return !stopped;
        }

        /// <summary>
        /// Rehearsal query for the swing controller. If a strike point moved from 'from' to 'to': when (0..1 along
        /// the move) would it first touch the target, and when would it first touch something else solid enough to
        /// stop this weapon (a wall, fixed furniture, anything much heavier than the weapon)? Light things in the
        /// way (a bottle, loose debris) don't count: the swing ploughs through them. float.MaxValue means "not
        /// during this move". Nothing is hit or changed, and it is the same sweep a real swing uses, so the
        /// rehearsal and the swing agree (including about things the weapon is already touching).
        /// </summary>
        public void Probe(Vector3 from, Vector3 to, Collider targetCollider, Rigidbody targetBody, out float targetAt, out float stoppedAt)
        {
            targetAt = float.MaxValue;
            stoppedAt = float.MaxValue;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 1e-5f) return;

            Transform wielder = transform.root;
            int mask = hitMask & ~RageRoomLayers.PlayerMask;
            int count = SphereCastAll(from, delta / distance, distance, mask);
            for (int k = 0; k < count; k++)
            {
                RaycastHit h = _castHits[k];
                if (h.collider == null || h.collider.transform.root == wielder) continue;
                float when = h.distance / distance;
                Rigidbody body = h.rigidbody;
                bool isTarget = targetBody != null ? body == targetBody : h.collider == targetCollider;
                if (isTarget)
                {
                    if (when < targetAt) targetAt = when;
                }
                else if (when < stoppedAt && StopsSwing(h.collider, body))
                {
                    stoppedAt = when;
                }
            }
        }

        /// <summary>Would hitting this stop the swing? Walls and heavy things do; debris and light objects don't.</summary>
        bool StopsSwing(Collider collider, Rigidbody body)
        {
            if (body == null) return true; // part of the room
            int layer = collider.gameObject.layer;
            if (layer == RageRoomLayers.Debris || layer == RageRoomLayers.FreshDebris) return false;
            // Settled debris is frozen (kinematic) until something touches it, and a swing thaws what it touches.
            if (body.isKinematic)
            {
                PieceGroup group = body.GetComponent<PieceGroup>();
                if (group != null) return !group.IsFrozen; // a frozen group thaws; an anchored one is held fast
                if (body.TryGetComponent(out CandyPiece _)) return false; // a frozen sweet is wakened by the swing, not a wall to it
                return body.GetComponent<Fragment>() == null;
            }
            return body.mass >= NominalMass() * StopsSwingMassRatio;
        }

        bool Resolve(in Candidate candidate, out MeleeHit hit)
        {
            hit = default;
            float mass = EffectiveMassAt(candidate.point);
            Rigidbody body = candidate.body;
            if (body != null)
            {
                var fragment = body.GetComponent<Fragment>();
                if (fragment != null) fragment.Thaw();
                var group = body.GetComponent<PieceGroup>();
                if (group != null && group.IsFrozen) group.Thaw();
                if (body.TryGetComponent(out CandyPiece candy)) candy.Wake(); // a sweet lying on the floor is frozen until something touches it
            }

            Vector3 velocity = candidate.velocity * _momentum;
            Breakable breakable = Breakable.Of(candidate.collider);
            BreakableMaterialProfile profile = breakable != null ? breakable.profile : null;
            SoftSurface soft = breakable == null ? SoftSurface.Of(candidate.collider) : null;
            if (_blade != null && soft != null && SlitSoft(candidate, soft, velocity, mass, out hit))
            {
                Raise(ref hit);
                return true;
            }
            if (_blade != null && breakable != null)
            {
                int edge = Edge(candidate, breakable, velocity, out hit);
                if (edge == EdgeIgnored) return true;
                if (edge == EdgeStruck)
                {
                    Raise(ref hit);
                    return true;
                }
            }
            WoodPiece wood = WoodPiece.Of(body);
            if (wood != null)
            {
                if (ChopWood(candidate, wood, velocity, mass, out hit, out bool notThereYet))
                {
                    Raise(ref hit);
                    return true;
                }
                // the edge is in a notch the collider blocks bridge: not a strike yet, it may bite further into this swing
                if (notThereYet) return false;
            }
            float e = profile != null ? Mathf.Min(restitution, profile.restitution) : restitution;
            if (profile == null && body != null)
            {
                // an unbreakable real body (4.1: the sand-filled punching bag) is as dead as its material: sand barely bounces
                RealBody real = body.GetComponent<RealBody>();
                if (real != null) e = Mathf.Min(e, MaterialTable.BounceOnConcrete(real.material));
            }

            // How much mass is behind what we hit? A part that is jointed into a structure (a chair leg) is
            // braced by everything it is joined to, not just its own few hundred grams.
            float inverseMass = ImpactPhysics.InverseEffectiveMass(body, candidate.point, candidate.normal);
            Assembly assembly = body != null && !body.isKinematic ? body.GetComponentInParent<Assembly>() : null;
            float connectedMass = 0f;
            if (assembly != null)
            {
                connectedMass = assembly.ConnectedMass(body);
                if (connectedMass > body.mass) inverseMass = Mathf.Min(inverseMass, 1f / connectedMass);
                else assembly = null; // nothing is joined to it any more: an ordinary free object
            }

            if (!ImpactPhysics.ComputeStrike(mass, velocity, body, inverseMass, candidate.point, candidate.normal, e, friction,
                    out Vector3 impulse, out float normalImpulse))
                return false;

            // Is it braced from behind? A keyboard lying on a desk, or a plate on a pedestal struck from above,
            // can't be knocked away, so it takes the whole blow, like something on an anvil. That decides how
            // hard it is hit; how it then moves still follows from its own mass (the 'impulse' above).
            // A light loose thing that can't break (a cup on a desk) never stops a swing: the weapon goes on to what is under it.
            if (body != null && !body.isKinematic && assembly == null && body.GetComponent<Fragment>() == null
                && body.GetComponent<PieceGroup>() == null && (breakable != null || StopsSwing(candidate.collider, body)))
            {
                float braced = BracedInverseMass(body, candidate, inverseMass);
                if (braced < inverseMass)
                    ImpactPhysics.ComputeStrike(mass, velocity, body, braced, candidate.point, candidate.normal, e, friction,
                        out _, out normalImpulse);
            }

            // Can the joints pass that blow on to the rest of the structure? If not, the part snaps off.
            bool snappedOff = false;
            if (assembly != null)
            {
                float throughJoints = normalImpulse * (1f - body.mass / connectedMass);
                if (throughJoints > assembly.jointStrength)
                {
                    Rigidbody neighbour = assembly.Detach(body, candidate.point, Mathf.Clamp01(normalImpulse / loudImpulse));
                    snappedOff = true;
                    // The rest of the structure gets as much of a shove as the joints could carry...
                    if (neighbour != null)
                        neighbour.AddForceAtPosition(-candidate.normal * assembly.jointStrength, candidate.point, ForceMode.Impulse);
                    // ...and the part is now a free object: work the blow out again for the part alone.
                    inverseMass = ImpactPhysics.InverseEffectiveMass(body, candidate.point, candidate.normal);
                    ImpactPhysics.ComputeStrike(mass, velocity, body, inverseMass, candidate.point, candidate.normal, e, friction,
                        out impulse, out normalImpulse);
                }
            }

            bool broke = false;
            if (breakable != null && profile != null)
            {
                var info = new ImpactInfo
                {
                    point = candidate.point,
                    normal = candidate.normal,
                    impulse = impulse,
                    damageImpulse = normalImpulse * ImpactPhysics.HardnessFactor(hardness, profile.hardness),
                    // Brittle things break at the peak force: a fast, light head hits harder per N·s (spec §6.13). Scored
                    // by the whole item's mass, as falls and the calibration (X03-X11) are, wherever along it the blow lands.
                    peakFactor = ImpactPhysics.FractureImpulse(1f, ImpactPhysics.ReducedMass(mass, ItemMass(body, connectedMass)),
                                     Mathf.Max(0f, -Vector3.Dot(velocity, candidate.normal))),
                    source = ImpactSource.Tool,
                    weapon = this,
                    contactRadius = strikeRadius, // the head's size spreads the blow (spec §6.2 load)
                };
                info.damageImpulse *= HitScale;
                broke = breakable.ApplyImpact(info);
            }
            else if (body != null && !body.isKinematic)
            {
                body.AddForceAtPosition(impulse, candidate.point, ForceMode.Impulse);
            }
            WoodOutcome bump = wood != null ? wood.Bump(candidate.point, velocity, 0.5f * mass * velocity.sqrMagnitude * HitScale) : default;
            if (soft != null) soft.Press(candidate.point, candidate.normal, normalImpulse); // a dent and a soft thump

            // How much did that slow the tool down? Change in speed = impulse / mass.
            float approach = Mathf.Max(0.01f, -Vector3.Dot(velocity, candidate.normal));
            float speedLost = normalImpulse / mass;
            if (broke) speedLost *= profile.breakMomentumAbsorption;
            float kept = 1f - speedLost / approach;
            bool blocked = kept <= 0.2f; // stopped dead or bounced back
            if (!blocked) _momentum *= Mathf.Clamp01(kept);

            hit = new MeleeHit
            {
                collider = candidate.collider,
                breakable = breakable,
                point = candidate.point,
                normal = candidate.normal,
                impulse = normalImpulse,
                broke = broke,
                snappedOff = snappedOff,
                blocked = blocked,
                resistance = blocked ? 1f : Mathf.Clamp01(1f - kept),
                weapon = this,
            };
            MarkWood(ref hit, bump);

            if (!broke && soft == null) PlayHitSounds(breakable, candidate.collider, candidate.point, candidate.normal, normalImpulse, SlipSpeed(velocity, candidate.normal));
            else
            {
                if (broke) PlayOwn(candidate.point, normalImpulse, UnderBreak);
                PlayBoing(breakable, candidate.point, normalImpulse);
            }

            Raise(ref hit);
            return true;
        }

        /// <summary>
        /// The edge lands in a log: how deep, and what comes off, is the wood's business (<see cref="WoodPiece"/>). The blade
        /// stops in it and the log takes the blow. False: the flat or the back of the blade, or the edge passed it by.
        /// </summary>
        bool ChopWood(in Candidate candidate, WoodPiece wood, Vector3 velocity, float mass, out MeleeHit hit, out bool notThereYet)
        {
            hit = default;
            notThereYet = false;
            if (_blade == null || Vector3.Dot(velocity, candidate.normal) >= 0f) return false;
            Vector3 axis = _blade.WorldAxis;
            // Wood is forgiving: an edge that comes in askew still bites, with only the part of the speed that drives it in.
            Vector3 across = Vector3.ProjectOnPlane(velocity, axis), edge = _blade.WorldEdge.normalized;
            float speed = Vector3.Dot(across, edge);
            if (speed < MinWoodEdgeSpeed || speed < 0.5f * across.magnitude) return false; // 60 degrees off: the flat of the blade
            // How hard it bites comes from how long you held, not from the measured speed: that includes the hands'
            // quick shift onto the target, which made a tap arrive faster than a full swing.
            float drive = Mathf.Lerp(QuickChopSpeed, FullChopSpeed, Mathf.InverseLerp(0.35f, 1f, _power)) * _momentum;
            Transform t = _blade.transform;
            // ...and the weight behind it is taken at the middle of the edge, not wherever on the head happened to touch.
            mass = EffectiveMassAt(t.TransformPoint(Vector3.Lerp(_blade.edgeFrom, _blade.edgeTo, 0.5f)));
            float energy = 0.5f * mass * drive * drive * Mathf.Lerp(0.3f, 1f, _blade.sharpness) * HitScale;
            WoodOutcome outcome = wood.Strike(t.TransformPoint(_blade.edgeFrom), t.TransformPoint(_blade.edgeTo),
                Vector3.ProjectOnPlane(velocity, axis), candidate.point, energy, voice != null ? voice.chop : null);
            if (outcome.result == WoodResult.None)
            {
                notThereYet = true;
                return false;
            }
            float impulse = mass * drive;
            if (wood.Body != null && !wood.Body.isKinematic && wood.gameObject.activeInHierarchy)
                wood.Body.AddForceAtPosition(velocity.normalized * impulse, candidate.point, ForceMode.Impulse);
            hit = new MeleeHit
            {
                collider = candidate.collider,
                point = candidate.point,
                normal = candidate.normal,
                weapon = this,
                impulse = impulse,
                blocked = true,
                chopped = true,
                resistance = 1f,
            };
            MarkWood(ref hit, outcome);
            return true;
        }

        /// <summary>Slowest edge speed (m/s) that bites into a log.</summary>
        const float MinWoodEdgeSpeed = 3f;

        static void MarkWood(ref MeleeHit hit, in WoodOutcome outcome)
        {
            if (outcome.result == WoodResult.None) return;
            bool apart = outcome.result == WoodResult.Shatter || outcome.result == WoodResult.Broke;
            hit.chipped = !apart;
            hit.snappedOff |= apart;
            hit.broke |= apart;
            hit.brokenMass = outcome.brokenMass;
        }

        const int EdgeBlunt = 0, EdgeIgnored = 1, EdgeStruck = 2;

        /// <summary>
        /// The blade path (spec §6.3). An edge leading the swing, fast enough, cuts what it can (the swing carries on with
        /// the energy left, through at most <see cref="Blade.maxThroughPerSwing"/> things) and chops into what it can't (the
        /// blade sticks, unless the blow breaks it apart). EdgeBlunt: not an edge hit, or nothing a blade can work on, so
        /// the blunt path strikes it with this tool's own effective mass. EdgeIgnored: the blade is already through it.
        /// </summary>
        /// <summary>How much of its speed a blade keeps through upholstery (it cuts cloth and foam, it doesn't stop).</summary>
        const float SoftCutKeeps = 0.9f;

        /// <summary>
        /// A blade's edge across a soft surface (4.1): the slit runs along the edge, laid on the surface at the contact and
        /// clipped to the surface's bounds (along the cut's direction instead, if the blade went in point first).
        /// </summary>
        bool SlitSoft(in Candidate candidate, SoftSurface soft, Vector3 velocity, float mass, out MeleeHit hit)
        {
            hit = default;
            if (Vector3.Dot(velocity, candidate.normal) >= 0f) return false;
            Vector3 axis = _blade.WorldAxis;
            if (!BladeEdge.IsEdgeHit(_blade.WorldEdge, axis, velocity, out _)) return false;
            Vector3 n = candidate.normal.normalized, c = candidate.point;
            Transform bt = _blade.transform;
            Vector3 a = bt.TransformPoint(_blade.edgeFrom), b = bt.TransformPoint(_blade.edgeTo);
            a -= n * Vector3.Dot(a - c, n);
            b -= n * Vector3.Dot(b - c, n);
            if ((b - a).magnitude < 0.05f)
            {
                Vector3 along = Vector3.ProjectOnPlane(velocity, n);
                if (along.sqrMagnitude < 1e-8f) return false;
                along = along.normalized * 0.05f;
                a = c - along;
                b = c + along;
            }
            Bounds box = candidate.collider.bounds;
            box.Expand(0.002f);
            if (!ClipToBox(ref a, ref b, box)) return false;
            if (soft.Slit(a, b, n) < 0) return false;
            float speed = velocity.magnitude;
            PlaySlice(c);
            _momentum *= SoftCutKeeps;
            hit = new MeleeHit
            {
                collider = candidate.collider,
                point = c,
                normal = candidate.normal,
                weapon = this,
                impulse = mass * speed * (1f - SoftCutKeeps),
                cut = true,
                resistance = 1f - SoftCutKeeps,
            };
            return true;
        }

        /// <summary>Clips segment ab to an axis-aligned box (slab method); false if it misses.</summary>
        static bool ClipToBox(ref Vector3 a, ref Vector3 b, Bounds box)
        {
            Vector3 d = b - a, lo = box.min, hi = box.max;
            float t0 = 0f, t1 = 1f;
            for (int k = 0; k < 3; k++)
            {
                float o = a[k], dk = d[k];
                if (Mathf.Abs(dk) < 1e-9f) { if (o < lo[k] || o > hi[k]) return false; continue; }
                float u = (lo[k] - o) / dk, v = (hi[k] - o) / dk;
                if (u > v) { float s = u; u = v; v = s; }
                t0 = Mathf.Max(t0, u);
                t1 = Mathf.Min(t1, v);
                if (t0 > t1) return false;
            }
            Vector3 start = a + d * t0;
            b = a + d * t1;
            a = start;
            return true;
        }

        int Edge(in Candidate candidate, Breakable breakable, Vector3 velocity, out MeleeHit hit)
        {
            hit = default;
            float mass = EffectiveMassAt(candidate.point);
            if (_cutsThisSwing >= _blade.maxThroughPerSwing) return EdgeBlunt;
            if (Vector3.Dot(velocity, candidate.normal) >= 0f) return EdgeBlunt; // brushing past: the blunt path skips it too
            Vector3 axis = _blade.WorldAxis;
            if (!BladeEdge.IsEdgeHit(_blade.WorldEdge, axis, velocity, out _)) return EdgeBlunt;
            Vector3 across = Vector3.ProjectOnPlane(velocity, axis); // the edge's own motion, across the blade
            Vector3 planeNormal = Vector3.Cross(axis, across);           // the plane holds the blade and its motion
            if (planeNormal.sqrMagnitude < 1e-12f) return EdgeBlunt;

            int groupsBefore = breakable.Solver != null ? breakable.Solver.GroupCount : 0;
            var request = new CutRequest
            {
                point = candidate.point,
                planeNormal = planeNormal.normalized,
                bladeVelocity = across,
                effectiveMass = mass * HitScale, // Overdrive cuts harder too
                weapon = this,
                swingId = _swingId,
            };
            if (!breakable.Cut(request, out CutResult result)) return EdgeBlunt;
            if (!result.cut && !result.chopped) return EdgeIgnored;

            float speed = across.magnitude;
            hit = new MeleeHit
            {
                collider = candidate.collider,
                breakable = breakable,
                point = candidate.point,
                normal = candidate.normal,
                weapon = this,
            };
            if (result.cut)
            {
                // Through: v' = sqrt(2·E_left / m_eff).
                float after = Mathf.Sqrt(2f * Mathf.Max(0f, result.energyLeft) / mass);
                float kept = speed > 1e-6f ? Mathf.Clamp01(after / speed) : 0f;
                _momentum *= kept;
                _cutsThisSwing++;
                hit.impulse = mass * Mathf.Max(0f, speed - after);
                hit.broke = true;
                hit.cut = true;
                hit.resistance = 1f - kept;
                if (IsWood(breakable) && voice != null && voice.Chops) ImpactAudio.Play(voice.chop, candidate.point, Mathf.Clamp01(hit.impulse / loudImpulse));
                else PlaySlice(candidate.point);
                return EdgeStruck;
            }

            // Chopped: the blade sticks, unless the blow broke it apart (glass) and goes on through the pieces.
            bool separated = breakable.Solver != null && breakable.Solver.GroupCount > groupsBefore;
            float keep = 0f;
            if (separated && breakable.profile != null && speed > 1e-6f)
                keep = Mathf.Clamp01(1f - breakable.profile.breakMomentumAbsorption * result.impulse / mass / speed);
            bool blocked = keep <= 0.2f;
            if (!blocked) _momentum *= keep;
            hit.impulse = result.impulse / HitScale; // the cut already had Overdrive; strength adds it once
            hit.broke = separated;
            hit.blocked = blocked;
            hit.chopped = true;
            hit.resistance = blocked ? 1f : 1f - keep;
            PlayChop(breakable, candidate.point, result.impulse, separated);
            return EdgeStruck;
        }

        /// <summary>How fast the strike point slides along the surface it hit (its speed with the normal part taken away), m/s.</summary>
        static float SlipSpeed(Vector3 velocity, Vector3 normal) => (velocity - normal * Vector3.Dot(velocity, normal)).magnitude;

        /// <summary>
        /// What a hit sounds like when it didn't break its target (spec §6.9): the weapon's own material by how hard (a wood
        /// knock, a metal ring), the surface's own sound, a scrape when a glancing blow drags along something hard, and the
        /// frying pan's boing.
        /// </summary>
        internal void PlayHitSounds(Breakable breakable, Collider collider, Vector3 point, Vector3 normal, float impulse, float slipSpeed)
        {
            SoundLog.About(breakable, collider, point);
            if (voice != null && voice.Hits) PlayOwn(point, impulse, 1f);
            else if (ownHit != null && ownHit.HasClips) ImpactAudio.PlayLayered(ownHit, point, impulse, ownHit.referenceSize, 0f, this);
            else ImpactAudio.Play(impactSounds, point, Mathf.Clamp01(impulse / loudImpulse));

            if (breakable == null && collider != null)
            {
                ImpactSurface surface = SoundSurface.Of(collider).surface;
                if (surface != null) ImpactAudio.Play(surface.impactSounds, point, Mathf.Clamp01(impulse / surface.loudImpulse));
                LayeredSound struck = MaterialSounds.Touched(collider, point); // what it is made of, by how hard
                if (struck != null) ImpactAudio.PlayLayered(struck, point, impulse, struck.referenceSize, 0f, null);
                // dragged along something hard rather than struck square on
                if (scrapeSounds != null && scrapeSounds.HasClips && slipSpeed > ScrapeSlipSpeed && impulse < ScrapeShare * loudImpulse
                    && ImpactSurface.HardnessOf(collider) >= 0.7f)
                    ImpactAudio.Play(scrapeSounds, point, Mathf.Clamp01(slipSpeed / 6f));
            }
            PlayBoing(breakable, point, impulse);
        }

        /// <summary>A glancing hit slides faster than this (m/s) and is softer than this share of the loud impulse.</summary>
        const float ScrapeSlipSpeed = 1.5f, ScrapeShare = 0.3f;

        /// <summary>The frying pan's cartoon layer: on a solid hit (40% of loud) to a round thing, if comic sounds are on.</summary>
        void PlayBoing(Breakable breakable, Vector3 point, float impulse)
        {
            if (breakable == null || !breakable.round || boingSounds == null || !boingSounds.HasClips) return;
            if (!FeelSettings.ComicSoundsEnabled || impulse < 0.4f * loudImpulse) return;
            ImpactAudio.Play(boingSounds, point, Mathf.Clamp01(impulse / loudImpulse));
        }

        /// <summary>How loud the weapon is under the sound of what it breaks: you hear both, and the break leads.</summary>
        const float UnderBreak = 0.5f;

        /// <summary>The weapon's own knock (nothing for a weapon without a voice): one per blow, however many things it meets at once.</summary>
        void PlayOwn(Vector3 point, float impulse, float gain)
        {
            if (voice != null && voice.Hits) ImpactAudio.PlayLayered(voice.hit, point, impulse / loudImpulse, voice.hit.referenceSize, 0f, this, gain);
        }

        void PlaySlice(Vector3 point)
        {
            if (voice != null && voice.Slices) ImpactAudio.Play(voice.slice, point, 1f);
        }

        int _clothSwing;

        /// <summary>The edge is going through hanging cloth (<see cref="ClothWorld"/> cuts it, a little every step): one slice a swing.</summary>
        internal void HearClothCut(Vector3 point)
        {
            if (_clothSwing == _swingId) return;
            _clothSwing = _swingId;
            PlaySlice(point);
        }

        static bool IsWood(Breakable breakable)
        {
            if (!breakable.TryGetComponent(out RealBody real)) return false;
            return real.material == RealMaterial.Pine || real.material == RealMaterial.Oak || real.material == RealMaterial.Plywood;
        }

        /// <summary>
        /// A blade driven into something it can't cut: in wood the bite of its edge, in anything else its own knock. If the
        /// blow broke the thing apart, that break leads and the blade is under it.
        /// </summary>
        void PlayChop(Breakable breakable, Vector3 point, float impulse, bool separated)
        {
            if (voice == null) { if (!separated) PlayChopThunk(point, impulse); }
            else if (voice.Chops && IsWood(breakable)) ImpactAudio.Play(voice.chop, point, Mathf.Clamp01(impulse / loudImpulse) * (separated ? UnderBreak : 1f));
            else PlayOwn(point, impulse, separated ? UnderBreak : 1f);
        }

        /// <summary>The thunk of a chop that sticks.</summary>
        internal void PlayChopThunk(Vector3 point, float impulse)
        {
            if (chopSounds != null && chopSounds.HasClips) ImpactAudio.Play(chopSounds, point, Mathf.Clamp01(impulse / loudImpulse));
            else ImpactAudio.Play(impactSounds, point, Mathf.Clamp01(impulse / loudImpulse));
        }

        /// <summary>
        /// Looks straight through the struck object for whatever it is resting against. Returns 1 / (the mass that
        /// resists the blow): 0 if it is backed by something that can't move, less than its own if backed by
        /// another loose object, unchanged if there is nothing behind it.
        /// </summary>
        float BracedInverseMass(Rigidbody body, in Candidate candidate, float freeInverseMass)
        {
            const float Lead = 0.02f; // start just outside the surface that was hit
            const float Gap = 0.03f;  // how close behind something must be to count as bracing it

            Vector3 into = -candidate.normal;
            Vector3 extents = candidate.collider.bounds.extents;
            float thickness = 2f * (Mathf.Abs(into.x) * extents.x + Mathf.Abs(into.y) * extents.y + Mathf.Abs(into.z) * extents.z);
            int count = RaycastAll(candidate.point + candidate.normal * Lead, into, Lead + thickness + Gap, hitMask);

            Transform wielder = transform.root;
            float nearest = float.MaxValue;
            Rigidbody support = null;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _castHits[i];
                if (h.collider == null || h.rigidbody == body || h.collider.transform.root == wielder) continue;
                if (h.distance >= nearest) continue;
                nearest = h.distance;
                support = h.rigidbody;
                found = true;
            }
            if (!found) return freeInverseMass;
            if (support == null || support.isKinematic) return 0f; // floor, wall, fixed furniture
            return Mathf.Min(freeInverseMass, 1f / (body.mass + support.mass));
        }

        /// <summary>
        /// Every hit of a sphere swept by a strike point. Unity's NonAlloc queries return hits in no particular order
        /// and silently drop whatever doesn't fit the buffer, so in a deep pile of debris a fixed buffer could leave
        /// out the very bottle you swing at. When a query fills the buffer, double it and ask again: that allocates
        /// only the first time a pile gets that deep, and the bigger buffer is reused from then on.
        /// </summary>
        int SphereCastAll(Vector3 from, Vector3 direction, float distance, int mask)
        {
            while (true)
            {
                int count = Physics.SphereCastNonAlloc(from, strikeRadius, direction, _castHits, distance, mask, QueryTriggerInteraction.Ignore);
                if (count < _castHits.Length) return count;
                _castHits = new RaycastHit[_castHits.Length * 2];
            }
        }

        /// <summary>Every hit along a ray, growing the buffer the same way.</summary>
        int RaycastAll(Vector3 from, Vector3 direction, float distance, int mask)
        {
            while (true)
            {
                int count = Physics.RaycastNonAlloc(from, direction, _castHits, distance, mask, QueryTriggerInteraction.Ignore);
                if (count < _castHits.Length) return count;
                _castHits = new RaycastHit[_castHits.Length * 2];
            }
        }

        /// <summary>Collider.ClosestPoint only works on these shapes; on others (a non-convex mesh) it logs an error.</summary>
        static bool SupportsClosestPoint(Collider collider)
        {
            if (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider) return true;
            return collider is MeshCollider mesh && mesh.convex;
        }

        void RememberPositions()
        {
            if (_previous.Length != strikePoints.Length) _previous = new Vector3[strikePoints.Length];
            for (int i = 0; i < strikePoints.Length; i++)
                if (strikePoints[i] != null) _previous[i] = strikePoints[i].position;
        }
    }
}
