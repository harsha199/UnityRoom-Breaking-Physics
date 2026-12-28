using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Put this on anything smashable: a collider plus (usually) a Rigidbody set to the object's real mass.
    /// Damage comes from weapon strikes, falls, thrown objects and flying debris, and it breaks the way its
    /// material profile says. Keep the object's own scale at (1,1,1) and model it at real size instead.
    /// For something fixed in place (a mirror bolted to the wall), tick "Is Kinematic" on its Rigidbody.
    /// </summary>
    [AddComponentMenu("Rage Room/Breakable")]
    [DisallowMultipleComponent]
    public class Breakable : MonoBehaviour
    {
        [Tooltip("The material: glass, ceramic, wood... (Tools > Rage Room > 1. Setup Project creates tuned presets).")]
        public BreakableMaterialProfile profile;

        [Tooltip("Pre-fractured version, made with Tools > Rage Room > 3. Build Breakable From Selection. Needed for Shatter mode.")]
        public FragmentSet fracturedPrefab;

        [Tooltip("Real mass in kg, used only when there is no Rigidbody.")]
        [Min(0.01f)] public float massIfNoRigidbody = 5f;

        [Tooltip("Per-object toughness: 2 = twice as strong as its material (a thick vase vs. a thin wine glass).")]
        [Min(0.01f)] public float strengthMultiplier = 1f;
        /// <summary>0: cracks run right through (bottles, vases). 1: they stop short and grow hit by hit (a glass floor). See GlueParams.crackArrest.</summary>
        [Range(0f, 1f)] public float crackArrest;
        /// <summary>A swung blow this hard (N·s) takes the whole item apart wherever it lands. 0: no such rule. Furniture cut
        /// into a few big pieces needs it: how much the glue alone breaks depends on where between them the blow falls.</summary>
        [Min(0f)] public float breaksWholeAt;
        /// <summary>This many solid swung blows (each at least the material's wear impulse) take the whole item apart.
        /// 0: no such rule. For furniture glued from many small pieces, which the glue alone sheds one at a time.</summary>
        [Min(0)] public int breaksAfterBlows;

        [Tooltip("Ignore bumps for this many seconds after appearing, so objects settling onto shelves don't break.")]
        [Min(0f)] public float spawnGracePeriod = 0.5f;

        [Tooltip("Copies of the fractured prefab to prepare in advance, so the first smash doesn't hitch.")]
        [Range(0, 8)] public int prewarm = 1;

        [Tooltip("How the pieces are glued together (spec §6.2). Empty = the fractured prefab's own graph.")]
        public BreakGraph graph;

        [Tooltip("A round thing (a melon, a bust, a gnome): a frying pan's cartoon boing plays on a solid hit to it.")]
        public bool round;

        [Tooltip("Played when a blade cuts this item, instead of its material's cut effect (cake crumbs rather than fruit juice). Empty = the material's.")]
        public ParticleSystem cutEffectOverride;

        /// <summary>Raised for every hit that does damage.</summary>
        public event System.Action<Breakable, ImpactInfo> Damaged;

        /// <summary>Raised once: at the first split or shatter (or when its own body keeps under half), or (CrackOnly) when fully cracked.</summary>
        public event System.Action<Breakable, ImpactInfo> Broken;

        /// <summary>Raised when any Breakable breaks (what the damage bill listens to).</summary>
        public static event System.Action<Breakable, ImpactInfo> AnyBroken;

        [Tooltip("The room layout's id for this item (what the price list is keyed by). Set when the room is built.")]
        public string itemId = "";

        void RaiseBroken(in ImpactInfo info)
        {
            Broken?.Invoke(this, info);
            AnyBroken?.Invoke(this, info);
        }

        /// <summary>Raised whenever parts come off it (a chip, a split, a shatter).</summary>
        public event System.Action<Breakable, BreakEvent> Separated;

        /// <summary>Raised whenever parts come off any breakable.</summary>
        public static event System.Action<Breakable, BreakEvent> AnySeparated;

        /// <summary>Its pieces have just taken the whole's place, and nothing has come off yet: a machine moves its parts to where they are now.</summary>
        internal event System.Action<FragmentSet> InPieces;

        /// <summary>Whole again, at its start (<see cref="ResetToStart"/>).</summary>
        internal event System.Action<Breakable> Restored;

        /// <summary>The glue solver (null for an object without a graph, or in CrackOnly mode).</summary>
        public BondSolver Solver { get; private set; }

        /// <summary>
        /// The breakable a collider belongs to: through a piece's group body first, then up the hierarchy (the
        /// whole object, or a piece riding on its own body). Null for anything else.
        /// </summary>
        public static Breakable Of(Collider c)
        {
            if (c == null) return null;
            Rigidbody body = c.attachedRigidbody;
            if (body != null)
            {
                var group = body.GetComponent<PieceGroup>();
                if (group != null) return group.Owner;
            }
            var fragment = c.GetComponent<Fragment>();
            if (fragment != null && fragment.Group != null) return fragment.Group.Owner;
            return c.GetComponentInParent<Breakable>();
        }

        public Rigidbody Body { get; private set; }
        public float Damage
        {
            get => Solver != null && !CracksOnly ? Solver.Damage01 * Integrity : _damage;
            private set => _damage = value;
        }
        float _damage;
        public bool IsBroken { get; private set; }

        /// <summary>How many cracks are showing on the whole item.</summary>
        public int CrackCount => _cracks.Count;

        /// <summary>A glue item shows a crack once one bond has lost this much of its health to a single blow.</summary>
        internal const float CrackShowsAtLoss = 0.15f;
        /// <summary>A blow this close (m) to a crack grows it, by this factor, up to this many times the marker's size.</summary>
        const float CrackGrowRadius = 0.04f, CrackGrowth = 1.3f, MaxCrackSize = 2.5f;
        public float Mass => Body != null ? Body.mass : massIfNoRigidbody;
        public float Threshold => profile != null ? profile.damageThreshold * strengthMultiplier : float.PositiveInfinity;
        public float Integrity => profile != null ? profile.integrity * strengthMultiplier : float.PositiveInfinity;

        /// <summary>0 = pristine, 1 = about to break (glue path: the share of the glue used up).</summary>
        public float Damage01 => Solver != null && !CracksOnly ? Solver.Damage01 : profile != null ? Mathf.Clamp01(Damage / Integrity) : 0f;

        Collider[] _colliders = new Collider[0];
        readonly List<GameObject> _cracks = new List<GameObject>();
        Vector3 _startPosition;
        Quaternion _startRotation;
        float _enabledTime;
        float _lastFeedbackTime = -10f;
        bool _fullyCracked;

        Vector3 WorldCenter => Body != null ? Body.worldCenterOfMass : transform.position;

        /// <summary>Every breakable that has woken up in the scene, broken or not (Reset room walks this: no scene search).</summary>
        internal static readonly System.Collections.Generic.List<Breakable> s_all = new System.Collections.Generic.List<Breakable>(256);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => s_all.Clear(); // static lists survive play sessions when domain reload is off

        void OnDestroy() => s_all.Remove(this);

        void Awake()
        {
            s_all.Add(this);
            Body = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _lights = GetComponentsInChildren<Light>(true);
            _startPosition = transform.position;
            _startRotation = transform.rotation;
            SaveBody();
            if (graph == null && fracturedPrefab != null) graph = fracturedPrefab.Graph;
            MakeSolver();
        }

        float _solverStrength;
        int _heavyBlows; // laminated glass, or breaksAfterBlows: how near it is to giving way

        bool CracksOnly => profile != null && profile.breakMode == BreakMode.CrackOnly;

        /// <summary>The glue, from the profile and <see cref="strengthMultiplier"/> as they are now.</summary>
        void MakeSolver()
        {
            Solver = null;
            _hasAnchors = false;
            _solverStrength = strengthMultiplier;
            if (profile != null && profile.breakMode == BreakMode.Shatter) MakeGlue();
        }

        void MakeGlue()
        {
            if (graph != null && fracturedPrefab != null)
            {
                Solver = new BondSolver(graph, GlueParams.From(profile, strengthMultiplier, Mathf.Max(crackArrest, profile.crackArrest)));
                // A blow loads the material really there, mass ÷ density, whatever shape stands in for it (test N29).
                float mass = Body != null ? Body.mass : massIfNoRigidbody;
                Solver.SetMaterialVolume(mass / MaterialTable.Density(graph.material));
                for (int i = 0; i < graph.pieces.Length && !_hasAnchors; i++) _hasAnchors = graph.pieces[i].anchor;
            }
        }

        void OnEnable()
        {
            _enabledTime = Time.time;
        }

        void Start()
        {
            if (profile != null)
            {
                // Made with the level, not at the first smash: the effects and the pooled sound voices.
                FxPool.Warm(profile.hitEffect);
                FxPool.Warm(profile.breakEffect);
                FxPool.Warm(profile.smallDebrisEffect);
                FxPool.Warm(cutEffectOverride != null ? cutEffectOverride : profile.cutEffect);
                _ = ImpactAudio.Instance;
            }
            if (profile != null && MarkPrefab != null)
            {
                var marks = MarkPool.Instance;
                if (marks != null) marks.Warm(MarkPrefab);
            }
            if (prewarm > 0 && fracturedPrefab != null && profile != null && (profile.breakMode == BreakMode.Shatter || profile.GivesWay))
            {
                var debris = DebrisManager.Instance;
                if (debris != null) debris.Prewarm(fracturedPrefab, prewarm, transform.position);
            }
        }

        const float SettleSpeed = 0.5f, SettleImpulse = 1f;

        void OnCollisionEnter(Collision collision)
        {
            if (Solver == null && IsBroken) return;
            OnPartCollision(collision, Body);
        }

        // Walking into furniture is not attacking it: for a moment after you shove something, it and whatever it gently
        // bumps take no harm. Anything faster than this still counts as a blow.
        const float ShoveGrace = 1.5f, ShoveGentleSpeed = 2.5f;
        float _shovedUntil;

        /// <summary>The player is leaning on this.</summary>
        public void Shoved()
        {
            _shovedUntil = Time.time + ShoveGrace;
            KeepUpright();
        }

        /// <summary>Furniture this heavy is not overturned by walking into a chair beside it.</summary>
        public const float HeavyFurniture = 10f; // kg

        /// <summary>
        /// Something else holds it upright (<see cref="WheeledWalker"/>). Unity locks rotation about the inertia's own axes,
        /// not the object's: where those lean, a lock on X and Z stops it turning about the vertical too.
        /// </summary>
        internal bool keepsItselfUpright;

        bool _upright;
        RigidbodyConstraints _freeToTurn;

        void KeepUpright()
        {
            if (_upright || keepsItselfUpright || Body == null || Body.isKinematic || Body.mass < HeavyFurniture || TryGetComponent(out Joint _)) return;
            _upright = true;
            _freeToTurn = Body.constraints;
            Body.constraints = _freeToTurn | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }

        /// <summary>Lets it tip again: the shove is over, or something really hit it.</summary>
        internal void LetTip()
        {
            if (!_upright) return;
            _upright = false;
            if (Body != null) Body.constraints = _freeToTurn;
        }

        internal bool WasShoved => Time.time < _shovedUntil;

        /// <summary>A collision on this object or one of its parts (a PieceGroup forwards its own here).</summary>
        internal void OnPartCollision(Collision collision, Rigidbody struck, bool soundsItself = false)
        {
            if (profile == null || collision.contactCount == 0) return;
            if (Time.time - _enabledTime < spawnGracePeriod) return;
            if (Of(collision.collider) == this) return; // two of its own parts touching

            ContactPoint contact = collision.GetContact(0);

            // How hard was that? Two estimates, and the larger one wins:
            //  1) what the physics solver applied. Right when something heavy lands on us while we're pinned
            //     against the floor.
            //  2) reduced mass x closing speed. Right when we land on a corner: the solver spreads that hit over
            //     several steps, but a real bottle that falls a metre onto concrete breaks whichever way it lands.
            float approach = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            float reduced = ImpactPhysics.ReducedMass(MovableMass(struck), MovableMass(collision.rigidbody));
            float impulse = Mathf.Max(collision.impulse.magnitude, reduced * approach);
            if (impulse <= 0f) return;
            Breakable hit = Of(collision.collider);
            // A pushed chair eases into the table: the table is part of the shove from that first touch. It gets what is
            // left of the chair's grace, not a fresh one, or two things resting together would keep it going for ever.
            bool both = hit != null && hit.WasShoved && WasShoved; // two shoved things jostling is still the shove
            bool shove = both || (approach < ShoveGentleSpeed && (WasShoved || (hit != null && hit.WasShoved)));
            if (shove)
            {
                _shovedUntil = Mathf.Max(_shovedUntil, hit != null ? hit._shovedUntil : 0f);
                KeepUpright();
                if (hit != null)
                {
                    hit._shovedUntil = _shovedUntil;
                    hit.KeepUpright();
                }
            }
            // Things settling against each other (a glass coming to rest on a table) are not blows: below half a metre
            // a second and 1 N·s nothing in the room can be hurt, and the glue solver must not see them as hits.
            // Nor is being eased out of a wall or shelf: the solver pushes hard, but nothing came at anything.
            if (approach < SettleSpeed && (impulse < SettleImpulse || collision.rigidbody == null)) return;
            if (shove) return;

            // Unity's contact normal points toward the object receiving the callback; flip it to point out of this one.
            Vector3 outward = -contact.normal;
            Vector3 centre = struck != null ? struck.worldCenterOfMass : WorldCenter;
            if (Vector3.Dot(outward, contact.point - centre) < 0f) outward = -outward; // safety net for odd shapes

            float hardness = ImpactPhysics.HardnessFactor(ImpactSurface.HardnessOf(collision.collider), profile.hardness);
            var info = new ImpactInfo
            {
                point = contact.point,
                normal = outward,
                impulse = Vector3.zero, // the physics engine has already applied this one
                damageImpulse = impulse * hardness,
                peakFactor = ImpactPhysics.FractureImpulse(1f, reduced, approach), // brittle things break at the peak force
                approachSpeed = approach,
                source = ImpactSource.Environment,
            };
            _contactOther = collision.collider; // what we touched: its sound is heard too
            // A chair rocking onto the floor, or onto the table, mid-shove doesn't end the shove; a thrown thing does.
            if (hit == null && collision.rigidbody != null) EndShove();
            _partSounds = soundsItself;
            _bodyFell = struck == Body && approach >= BigPieces.FallSpeed;
            Land(info);
            _partSounds = _bodyFell = false;
            _contactOther = null;
        }

        /// <summary>Apply one hit. Returns true if this hit broke it (glue path: if parts came off).</summary>
        public bool ApplyImpact(in ImpactInfo info)
        {
            EndShove(); // a real blow: whatever it sends flying may fly
            return Land(info);
        }

        void EndShove()
        {
            _shovedUntil = 0f;
            LetTip();
        }

        bool Land(in ImpactInfo info)
        {
            float share = Cushion != null ? Cushion.DamageShare(info.point) : 1f;
            if (share >= 1f) return ApplyUncushioned(info);
            ImpactInfo soft = info;
            soft.damageImpulse *= share;
            return ApplyUncushioned(soft);
        }

        /// <summary>Something soft over part of it (a tyre round its rim). Empty = every blow lands whole.</summary>
        public IImpactCushion Cushion { get; set; }

        bool ApplyUncushioned(in ImpactInfo info)
        {
            if (Solver != null) return CracksOnly ? HitBrokenLaminate(info) : ApplyGlueImpact(info);
            if (IsBroken || profile == null || !isActiveAndEnabled) return false;

            float damage = info.damageImpulse - Threshold;
            if (damage <= 0f)
            {
                // Too gentle to hurt it: it just gets pushed (and maybe goes "thunk").
                Push(info);
                PlayHitFeedback(info, false);
                return false;
            }

            Damage += damage;
            Damaged?.Invoke(this, info);

            if (profile.breakMode == BreakMode.CrackOnly)
            {
                Push(info);
                AddCrack(info);
                if (!_fullyCracked && Damage >= Integrity)
                {
                    _fullyCracked = true;
                    RaiseBroken(info);
                }
                if (profile.GivesWay && Mathf.Abs(info.damageImpulse) >= profile.wearImpulse)
                {
                    _heavyBlows += Mathf.Abs(info.damageImpulse) >= profile.heavyBlow ? 2 : 1;
                    if (_heavyBlows >= profile.givesWayAfter * Mathf.Max(1f, strengthMultiplier)) return GiveWay(info);
                }
                return false;
            }

            if (Damage >= Integrity)
            {
                Break(info);
                return true;
            }

            // Damaged, but holding together.
            Push(info);
            PlayHitFeedback(info, true);
            if (MarkPrefab != null) AddCrack(info);
            return false;
        }

        /// <summary>Laminated glass has taken enough: it gets its pieces, and the ones round this blow come loose.</summary>
        bool GiveWay(in ImpactInfo info)
        {
            MakeGlue();
            return Solver != null && PunchHole(info);
        }

        /// <summary>Laminated glass with a hole in it: a heavy blow knocks more out, any lighter one cracks what's left.</summary>
        bool HitBrokenLaminate(in ImpactInfo info)
        {
            if (!isActiveAndEnabled || info.damageImpulse <= Threshold) return false;
            Damaged?.Invoke(this, info);
            if (Mathf.Abs(info.damageImpulse) >= profile.wearImpulse && PunchHole(info)) return true;
            FindStruck(info.point, out _, out Rigidbody struck, out _);
            PushBody(struck, info);
            if (struck == Body) AddCrack(info);
            return false;
        }

        bool PunchHole(in ImpactInfo info)
        {
            FindStruck(info.point, out Transform frame, out Rigidbody struck, out int group);
            HitOutcome o = Solver.BreakAround(frame.InverseTransformPoint(info.point), profile.holeRadius, group);
            if (o.groupsAfter == o.groupsBefore) return false;
            Separate(o, info, frame, struck, group);
            // The spiderwebs on the glass that left go with it; the rest stay.
            MarkPool pool = MarkPool.Instance;
            for (int i = _cracks.Count - 1; pool != null && i >= 0; i--)
            {
                GameObject mark = _cracks[i];
                if (mark != null && (mark.transform.position - info.point).sqrMagnitude > profile.holeRadius * profile.holeRadius) continue;
                _cracks.RemoveAt(i);
                pool.Release(mark);
            }
            return true;
        }

        /// <summary>Break it right now (also handy for explosions or scripted events).</summary>
        public void Break(in ImpactInfo info)
        {
            if (Solver != null)
            {
                if (!isActiveAndEnabled) return;
                HitOutcome all = Solver.BreakAll();
                if (all.bondsBroken > 0)
                {
                    Damaged?.Invoke(this, info);
                    Separate(all, info, FrameFor(-1), Body, -1);
                }
                return;
            }
            if (IsBroken || profile == null) return;
            IsBroken = true;

            // Only an object with no glue graph gets here (a crack-only one never calls Break itself): it can't come
            // apart, so it just vanishes. Rebuild it with the breakable builder to give it a graph.
            var debris = DebrisManager.Instance;
            Debug.LogWarning(fracturedPrefab == null
                ? $"'{name}' has no Fractured Prefab, so it just disappears. Make one with Tools > Rage Room > 3. Build Breakable From Selection."
                : $"'{name}' has no glue graph (it was built by an older kit), so it just disappears. Rebuild it with Tools > Rage Room > 3. Build Breakable From Selection.", this);

            profile.PlayBreak(BreakKind.Shatter, info.point, info.damageImpulse);
            FxPool.Play(profile.breakEffect, info.point, FacingRotation(info.normal));

            // Anything resting on this object should fall now that it's gone.
            if (debris != null) debris.WakeAround(WorldBounds());

            RaiseBroken(info);
            gameObject.SetActive(false);
        }

        /// <summary>Put it back the way it was at the start (for resetting the room between sessions).</summary>
        public void ResetToStart()
        {
            if (Solver != null) ReturnPieces();
            if (CracksOnly) Solver = null;
            _heavyBlows = 0;
            _lastCutSwing = int.MinValue;
            IsBroken = false;
            _fullyCracked = false;
            Damage = 0f;
            ClearCracks();

            transform.SetPositionAndRotation(_startPosition, _startRotation);
            gameObject.SetActive(true);
            if (Body != null)
            {
                Body.position = _startPosition;
                Body.rotation = _startRotation;
                if (!Body.isKinematic)
                {
                    Body.linearVelocity = Vector3.zero;
                    Body.angularVelocity = Vector3.zero;
                }
            }
            Restored?.Invoke(this);
        }

        // ---------------- Glue path (spec §6.2) ----------------

        Renderer[] _renderers = new Renderer[0];
        Light[] _lights = new Light[0];     // a lamp's bulb: out once it breaks, back on when it's reset
        FragmentSet _set;
        readonly List<Fragment> _ownPieces = new List<Fragment>(32);
        float _startMass;
        Vector3 _startCenterOfMass, _startInertia;
        Quaternion _startInertiaRotation = Quaternion.identity;
        bool _startKinematic;
        bool _hasAnchors;

        static readonly List<PieceGroupInfo> s_groups = new List<PieceGroupInfo>(64);
        static readonly List<MassProperties> s_parts = new List<MassProperties>(64);
        static readonly List<PieceGroup> s_newBodies = new List<PieceGroup>(64);
        static readonly List<PieceGroup> s_carriers = new List<PieceGroup>(16);
        static readonly List<int> s_keepers = new List<int>(16);
        static readonly List<bool> s_keeperMoves = new List<bool>(16);

        /// <summary>Groups smaller than this (about a 4.6 cm cube) get small-debris accuracy.</summary>
        const float SmallDebrisVolume = 1e-4f;

        /// <summary>The pieces riding on this object's own body (after the first separation).</summary>
        internal IReadOnlyList<Fragment> OwnPieces => _ownPieces;

        void SaveBody()
        {
            _startMass = Body != null ? Body.mass : massIfNoRigidbody;
            if (Body == null) return;
            _startCenterOfMass = Body.centerOfMass;
            _startInertia = Body.inertiaTensor;
            _startInertiaRotation = Body.inertiaTensorRotation;
            _startKinematic = Body.isKinematic;
        }

        void RestoreBody()
        {
            if (Body == null) return;
            Body.isKinematic = _startKinematic;
            Body.mass = _startMass;
            Body.centerOfMass = _startCenterOfMass;
            Body.inertiaTensor = _startInertia;
            Body.inertiaTensorRotation = _startInertiaRotation;
        }

        void SetIntactVisible(bool visible)
        {
            for (int i = 0; i < _colliders.Length; i++) if (_colliders[i] != null) _colliders[i].enabled = visible;
            for (int i = 0; i < _renderers.Length; i++) if (_renderers[i] != null) _renderers[i].enabled = visible;
        }

        void SetLightsOn(bool on)
        {
            for (int i = 0; i < _lights.Length; i++)
            {
                Light l = _lights[i];
                if (l == null) continue;
                if (l.gameObject == gameObject) l.enabled = on;
                else l.gameObject.SetActive(on);
            }
        }

        Transform FrameFor(int group) => transform;

        const float TapShare = 0.25f;
        const float KnifeTap = 6f; // N·s: a light knife tap measured 2.9, a hammer blow gives the music box 11

        bool ApplyGlueImpact(in ImpactInfo info)
        {
            if (profile == null || !isActiveAndEnabled) return false;
            // Set up by code after Awake (a builder, a test): the untouched glue takes the strength it was given.
            if (_solverStrength != strengthMultiplier && Solver.Damage01 <= 0f) MakeSolver();
            if (Solver == null) return false;
            FindStruck(info.point, out Transform frame, out Rigidbody struck, out int group);
            // A tap, far under what the material notices, moves it and no more: otherwise a small chip glued by a
            // sliver drops off at a touch. A material that shows cracks (glass) keeps adding light blows up.
            // Glue made weak so that a blow opens something still ignores a knife tap.
            float tap = strengthMultiplier < 1f ? Mathf.Max(profile.damageThreshold * TapShare, KnifeTap) : Threshold * TapShare;
            if (profile.crackDecalPrefab == null && Mathf.Abs(info.damageImpulse) < tap)
            {
                PushBody(struck, info);
                PlayHitFeedback(info, false);
                return false;
            }
            float before = Solver.Damage01;
            float blow = Mathf.Abs(info.damageImpulse);
            bool worn = breaksAfterBlows > 0 && info.source == ImpactSource.Tool && blow >= profile.wearImpulse
                && ++_heavyBlows >= breaksAfterBlows;
            if (worn || profile.burstImpulse > 0f && blow >= profile.burstImpulse
                || breaksWholeAt > 0f && info.source == ImpactSource.Tool && blow >= breaksWholeAt)
            {
                HitOutcome burst = Solver.BreakAll(); // tempered glass: its stored stress takes the whole pane at once
                if (burst.bondsBroken > 0)
                {
                    Damaged?.Invoke(this, info);
                    Separate(burst, info, frame, struck, -1);
                    return true;
                }
            }
            float wear = info.source == ImpactSource.Environment ? 0f : profile.WearFrom(Mathf.Abs(info.damageImpulse), strengthMultiplier);
            HitOutcome o = Solver.ApplyHit(frame.InverseTransformPoint(info.point), info.GlueImpulse, info.contactRadius, group,
                Solver.Glue.falloff, wear, profile.wearInner,
                soft: breaksWholeAt > 0f); // below that number a few big pieces only chip, however fast the weapon
            bool damaged = Solver.Damage01 > before;
            if (damaged) Damaged?.Invoke(this, info);
            if (o.groupsAfter == o.groupsBefore)
            {
                // Nothing came off: it just gets pushed (and goes "thunk", or cracks).
                PushBody(struck, info);
                PlayHitFeedback(info, damaged);
                // A crack shows wherever the glue took a real blow, even before a bond snaps: glass that's been hit
                // hard but held has a small star in it right there, and the next blows there grow it.
                // Other materials take a mark (a dent, splinters) from any damage. Marks ride on this object's own body only.
                if (profile.crackDecalPrefab != null)
                {
                    if (o.bondsBroken > 0 || o.worstHealthLoss >= CrackShowsAtLoss) AddCrack(info, true);
                }
                else if (damaged && frame == transform && struck == Body) PlaceMark(info, true);
                return false;
            }
            Separate(o, info, frame, struck, group);
            return true;
        }

        /// <summary>Which body a world point hit: the whole object, or (once in pieces) the part nearest it.</summary>
        void FindStruck(Vector3 point, out Transform frame, out Rigidbody body, out int group)
        {
            frame = transform;
            body = Body;
            group = -1;
            if (_set == null) return;
            Fragment best = null;
            float bestDistance = float.PositiveInfinity;
            Nearest(_set.Fragments, point, ref best, ref bestDistance);
            Nearest(_set.CutPieces, point, ref best, ref bestDistance);
            if (best == null) return;
            group = Solver.GroupOf(best.PieceIndex);
            if (best.Group != null)
            {
                frame = best.Group.transform;
                body = best.Group.Body;
            }
        }

        void Nearest(IReadOnlyList<Fragment> pieces, Vector3 point, ref Fragment best, ref float bestDistance)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                Fragment f = pieces[i];
                if (f == null || f.PieceIndex < 0 || !Carried(f)) continue;
                float d = f.PieceCollider != null ? SqrDistance(f.PieceCollider.bounds, point) : (f.transform.position - point).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = f; }
            }
        }

        /// <summary>On a body (this object's own, or a group's), not parked as dust.</summary>
        bool Carried(Fragment f) => f.gameObject.activeSelf && (f.Group != null || f.transform.parent == transform);

        /// <summary>The first separation (or cut): swap the whole object for its pieces, exactly where it is. False if no set could be had.</summary>
        bool SwitchToPieces()
        {
            if (_set != null) return true;
            DebrisManager debris = DebrisManager.Instance;
            if (debris == null) return false;
            Bounds area = WorldBounds();
            _set = debris.TakeSet(fracturedPrefab, this);
            if (_set == null) return false;
            _set.Profile = profile;
            _set.onReclaimed = OnSetReclaimed;
            _set.ActivateAsPieces(transform);
            InPieces?.Invoke(_set);
            SetIntactVisible(false);
            if (!CracksOnly) ClearCracks(); // the cracks were drawn on the whole item: it's in pieces now
            _ownPieces.Clear();
            IReadOnlyList<Fragment> all = _set.Fragments;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null) continue;
                all[i].transform.SetParent(transform, true);
                if (profile.fragmentPhysicsMaterial != null && all[i].PieceCollider != null)
                    all[i].PieceCollider.sharedMaterial = profile.fragmentPhysicsMaterial;
                _ownPieces.Add(all[i]);
            }
            debris.WakeAround(area); // anything resting on it should notice
            return true;
        }

        /// <summary>One loose part that rolls or flutters by itself (a gear, a page), as its graph says; not once a blade has cut it.</summary>
        bool MovesByItself(PieceGroupInfo g, Fragment first)
            => g.pieces.Count == 1 && g.pieces[0] < graph.pieces.Length && graph.pieces[g.pieces[0]].MovesByItself && !first.IsCut;

        void Separate(HitOutcome o, in ImpactInfo info, Transform frame, Rigidbody struck, int struckGroup, bool playBreak = true)
        {
            DebrisManager debris = DebrisManager.Instance;
            if (!SwitchToPieces()) return;

            if (o.groupsAfter > o.groupsBefore && !CracksOnly) ClearCracks(); // a mark may sit on a part that is leaving
            Solver.CollectGroups(s_groups); // heaviest first

            // 1) Which group keeps each body: on the object's own body the anchored group, else the heaviest;
            //    on a group body the heaviest. A part that moves by itself needs a body made for that, so it leaves
            //    this one if anything else can stay.
            s_carriers.Clear();
            s_keepers.Clear();
            s_keeperMoves.Clear();
            int ownKeeper = -1;
            bool ownAnchored = false, ownMoves = false;
            for (int k = 0; k < s_groups.Count; k++)
            {
                PieceGroupInfo g = s_groups[k];
                Fragment f = _set.PieceAt(g.pieces[0]);
                if (f == null || !Carried(f)) continue;
                bool moves = MovesByItself(g, f);
                if (f.Group == null)
                {
                    if (ownKeeper < 0 || (g.anchored && !ownAnchored) || (ownMoves && !moves && !ownAnchored))
                    { ownKeeper = g.id; ownAnchored = g.anchored; ownMoves = moves; }
                    continue;
                }
                int c = s_carriers.IndexOf(f.Group);
                if (c < 0)
                {
                    s_carriers.Add(f.Group);
                    s_keepers.Add(g.id);
                    s_keeperMoves.Add(moves);
                }
                else if (s_keeperMoves[c] && !moves)
                {
                    s_keepers[c] = g.id;
                    s_keeperMoves[c] = false;
                }
            }

            // 2) Every other group gets a pooled body, or becomes dust (too small, or over this frame's budget).
            s_newBodies.Clear();
            int newGroups = 0;
            float separatedVolume = 0f;
            for (int k = 0; k < s_groups.Count; k++)
            {
                PieceGroupInfo g = s_groups[k];
                Fragment f0 = _set.PieceAt(g.pieces[0]);
                if (f0 == null || !Carried(f0)) continue;
                PieceGroup carrier = f0.Group;
                int keeper = carrier == null ? ownKeeper : s_keepers[s_carriers.IndexOf(carrier)];
                if (g.id == keeper) continue;
                newGroups++;
                separatedVolume += g.volume;
                Transform from = carrier != null ? carrier.transform : transform;
                Rigidbody fromBody = carrier != null ? carrier.Body : Body;

                PieceGroup body = null;
                BodyClass cls = g.volume < SmallDebrisVolume ? BodyClass.SmallDebris : BodyClass.Default;
                if (debris != null && MovesByItself(g, f0)) body = debris.SpawnPart(this, g.id, GroupMass(g), cls, graph.pieces[g.pieces[0]]);
                else if (!g.dust && debris != null) body = debris.SpawnGroup(this, g.id, GroupMass(g), cls);
                if (body == null)
                {
                    if (debris != null) debris.Dust(from.TransformPoint(g.centroid), profile, g.volume);
                    for (int i = 0; i < g.pieces.Count; i++) Park(_set.PieceAt(g.pieces[i]), carrier);
                    continue;
                }

                body.transform.SetPositionAndRotation(from.position, from.rotation);
                body.Body.position = from.position;
                body.Body.rotation = from.rotation;
                for (int i = 0; i < g.pieces.Count; i++)
                {
                    Fragment f = _set.PieceAt(g.pieces[i]);
                    if (f == null) continue;
                    Detach(f, carrier);
                    body.AddPiece(f);
                }
                if (g.anchored)
                {
                    body.Body.isKinematic = true;
                }
                else if (fromBody != null && !fromBody.isKinematic)
                {
                    // It keeps the motion it had as part of the whole (for a collision, the engine has already
                    // applied the impulse to the whole).
                    body.Body.linearVelocity = SpeedLimit.Cap(fromBody.GetPointVelocity(body.Body.worldCenterOfMass));
                    body.Body.angularVelocity = fromBody.angularVelocity;
                }
                s_newBodies.Add(body);
            }

            float ownShare = ownKeeper >= 0 && graph.TotalVolume > 0f ? FindInfo(ownKeeper).volume / graph.TotalVolume : 0f;
            bool broke = o.kind == BreakKind.Split || o.kind == BreakKind.Shatter || ownShare < 0.5f;

            // 3) Bodies that lost pieces carry only what's left. Anchored pieces stay fixed (spec §6.2: a group that
            //    loses all its anchors falls); an object fixed in place with no anchors in its graph (a bolted mirror,
            //    a hung lamp) holds until it really breaks, then comes down.
            if (Body != null && ownKeeper >= 0)
            {
                GroupMass(FindInfo(ownKeeper)).ApplyTo(Body);
                if (ownAnchored) Body.isKinematic = true;
                else if (_hasAnchors || (_startKinematic && broke)) Body.isKinematic = false;
            }
            for (int c = 0; c < s_carriers.Count; c++)
                GroupMass(FindInfo(s_keepers[c])).ApplyTo(s_carriers[c].Body);

            // 4) Momentum. A weapon gives each part J × its share, at its point nearest the hit (the shares add up
            //    to at most 1). A collision has already been resolved; a fall just sprays the parts sideways.
            if (info.impulse.sqrMagnitude > 0f)
            {
                Vector3 local = frame.InverseTransformPoint(info.point);
                for (int k = 0; k < s_groups.Count; k++)
                {
                    PieceGroupInfo g = s_groups[k];
                    Fragment f0 = _set.PieceAt(g.pieces[0]);
                    if (f0 == null || !Carried(f0)) continue;
                    Rigidbody target = f0.Group != null ? f0.Group.Body : Body;
                    bool fromStruck = target == struck || (f0.Group != null && s_newBodies.Contains(f0.Group));
                    if (!fromStruck || target == null || target.isKinematic) continue;
                    float share = Solver.GroupShare(g.id, local, info.contactRadius);
                    if (share > 0f) target.AddForceAtPosition(info.impulse * share, NearestPoint(g, info.point), ForceMode.Impulse);
                }
            }
            else if (info.approachSpeed > 0f && profile.impactSplash > 0f && info.normal.sqrMagnitude > 1e-6f)
            {
                // A shatter throws every part, the one left on this body included; a split or a chip only the new ones.
                bool keeperToo = o.kind == BreakKind.Shatter && Body != null;
                for (int i = keeperToo ? -1 : 0; i < s_newBodies.Count; i++)
                {
                    Rigidbody r = i < 0 ? Body : s_newBodies[i].Body;
                    if (r.isKinematic) continue;
                    Vector3 along = Vector3.ProjectOnPlane(r.worldCenterOfMass - info.point, info.normal);
                    if (along.sqrMagnitude < 1e-6f) along = Vector3.ProjectOnPlane(Random.onUnitSphere, info.normal);
                    if (along.sqrMagnitude > 1e-8f)
                        r.linearVelocity = SpeedLimit.Splash(r.linearVelocity,
                            along.normalized * (profile.impactSplash * info.approachSpeed * Random.Range(0.5f, 1f)), info.approachSpeed);
                }
            }

            // The biggest parts are heard when they come down, whatever else is going on.
            float kept = broke && ownKeeper >= 0 && Body != null && !Body.isKinematic ? Body.mass : 0f;
            int promised = BigPieces.Promised;
            if (BigPieces.Mark(s_newBodies, kept) && !_landingPromised)
            {
                _landingPromised = true;
                _landingBreak = BigPieces.Break;
                BigPieces.Promised++;
            }
            SoundLog.About(this, null, info.point);
            SoundLog.Broke(BigPieces.Break, this, o.kind, info.point, BigPieces.Promised - promised);

            // 5) Feedback and events (a cut plays its own).
            if (!playBreak) { }
            else if (o.kind == BreakKind.Chip)
            {
                if (profile.HasRecordedBreak)
                {
                    profile.PlayBreak(BreakKind.Chip, info.point, info.damageImpulse, BreakSounds()); // a chip is only the crack
                    FxPool.Play(profile.hitEffect, info.point, FacingRotation(info.normal));
                }
                else PlayHitFeedback(info, true);
            }
            else
            {
                profile.PlayBreak(o.kind, info.point, info.damageImpulse, BreakSounds());
                FxPool.Play(profile.breakEffect, info.point, FacingRotation(info.normal));
            }
            var e = new BreakEvent
            {
                point = info.point,
                impulse = info.impulse,
                kind = o.kind,
                newGroups = newGroups,
                separatedVolume = separatedVolume,
                profile = profile,
                source = info.source,
                newGroupBodies = s_newBodies,
            };
            Separated?.Invoke(this, e);
            AnySeparated?.Invoke(this, e);
            if (broke && !IsBroken)
            {
                IsBroken = true;
                SetLightsOn(false);
                if (!_fullyCracked) RaiseBroken(info); // laminated glass was already billed when it was fully cracked
            }
        }

        // ---------------- Blade cuts (spec §6.3) ----------------

        const int MaxCutDepth = 3;           // cuts a piece's lineage can take
        const int MaxCutTriangles = 2000;    // triangles one cut may slice: inside the 2 ms budget on an iPhone 12
        const float CutPartSpeed = 0.5f;     // m/s each side of a cut is pushed off the cut
        const float ChopLoad = 1.5f;         // a chop loads the glue with 1.5 × its blow
        const float ChopContactRadius = 0.002f;
        const float CapUvTile = 0.1f;        // the interior texture repeats every 10 cm across a cut face

        /// <summary>One piece being sliced: its meshes in its own space, sliced into scratch before anything changes.</summary>
        sealed class SliceJob
        {
            public int piece;
            public float scale;
            public bool ownCollider;
            public Vector3 planePoint, planeNormal;
            public readonly SliceMesh source = new SliceMesh(), above = new SliceMesh(), below = new SliceMesh();
            public readonly SliceMesh colliderSource = new SliceMesh(), colliderAbove = new SliceMesh(), colliderBelow = new SliceMesh();
        }

        static readonly List<SliceJob> s_jobs = new List<SliceJob>(16);
        static readonly List<Rigidbody> s_cutBodies = new List<Rigidbody>(8);
        static bool[] s_sliced = new bool[0];
        static bool[] s_inCut = new bool[0];
        static bool[] s_crossed = new bool[0], s_region = new bool[0];
        static readonly SliceJob s_probe = new SliceJob();
        int _lastCutSwing = int.MinValue;

        /// <summary>
        /// A blade's edge arrives (spec §6.3). False when this item can't take a blade at all (no glue graph, or a material
        /// no blade can cut: glass, ceramic, stone, metal): the weapon then strikes it like any blunt tool, with its narrow
        /// edge, so the edge glances off, cracks glass and chips stone rather than biting in (spec §6.5). Otherwise <paramref name="res"/> says what happened: cut through along the
        /// plane, chopped into (too tough, or it can't be sliced), or neither (it was already cut in this swing, or its
        /// pieces have been cut as deep as they go: the blade passes).
        /// </summary>
        /// <summary>Raised after every cut that went through (what the tutorial listens for).</summary>
        public static event System.Action<Breakable, CutResult> AnyCut;

        public bool Cut(in CutRequest req, out CutResult res)
        {
            bool handled = CutCore(req, out res);
            if (res.cut) AnyCut?.Invoke(this, res);
            return handled;
        }

        bool CutCore(in CutRequest req, out CutResult res)
        {
            res = default;
            if (Solver == null || profile == null || fracturedPrefab == null || !isActiveAndEnabled) return false;
            if (float.IsPositiveInfinity(profile.cutResistance)) return false; // it glances: a blunt blow with the narrow edge
            if (req.swingId == _lastCutSwing) return true;
            _lastCutSwing = req.swingId;

            FindStruck(req.point, out Transform frame, out Rigidbody struck, out int group);
            Vector3 n = frame.InverseTransformDirection(req.planeNormal);
            if (!(n.sqrMagnitude > 1e-12f)) return Chop(req, struck, ref res);
            n.Normalize();
            Vector3 p = frame.InverseTransformPoint(req.point);
            FragmentSet shapes = _set != null ? _set : fracturedPrefab;

            // 1) Find the section the blade goes into: the piece it strikes (the nearest the plane crosses) and what is
            // joined to it across the plane. The plane may cross other parts too (a chair's other legs): not this swing.
            int pieces = Solver.PieceCount;
            if (s_sliced.Length < pieces) s_sliced = new bool[Mathf.Max(pieces, 2 * s_sliced.Length)];
            int most = pieces + Solver.SparePieces;
            if (s_crossed.Length < most) { s_crossed = new bool[2 * most]; s_region = new bool[2 * most]; }
            int seed = -1;
            bool seedCrossed = false;
            float seedDistance = float.PositiveInfinity;
            for (int i = 0; i < pieces; i++)
            {
                s_crossed[i] = false;
                if (group >= 0 && Solver.GroupOf(i) != group) continue;
                Fragment f = shapes.PieceAt(i);
                Mesh mesh = f != null && (_set == null || Carried(f)) ? f.RenderMesh : null;
                if (mesh == null) continue;
                bool crossed = Crosses(f, mesh, p, n, s_probe);
                float d = SqrDistance(mesh.bounds, s_probe.planePoint) * s_probe.scale * s_probe.scale;
                if ((crossed && !seedCrossed) || (crossed == seedCrossed && d < seedDistance)) { seed = i; seedCrossed = crossed; seedDistance = d; }
                s_crossed[i] = crossed;
            }
            Solver.CutRegion(p, n, group, s_crossed, seed, s_region);

            // 2) Slice every piece of that section the plane crosses, into scratch: nothing changes until all have worked.
            int jobs = 0, triangles = 0;
            float section = 0f, above = 0f, below = 0f;
            for (int i = 0; i < pieces; i++)
            {
                s_sliced[i] = false;
                if (!s_region[i]) continue;
                Fragment f = shapes.PieceAt(i);
                if (f == null || (_set != null && !Carried(f))) continue;
                float volume = Solver.PieceVolume(i);
                bool up = Vector3.Dot(Solver.PieceCentroid(i) - p, n) >= 0f;
                Mesh mesh = f.RenderMesh;
                SliceJob job = mesh != null ? Job(jobs) : null;
                if (job == null || !Crosses(f, mesh, p, n, job))
                {
                    // Not crossed (or nothing to slice): it goes whole with its side; the glue to the other side is parted.
                    if (up) above += volume; else below += volume;
                    continue;
                }
                if (!mesh.isReadable) return Chop(req, struck, ref res); // Read/Write is off in its import settings: it can't be sliced
                job.source.FromMesh(mesh);
                triangles += job.source.TriangleCount;
                if (triangles > MaxCutTriangles) return Chop(req, struck, ref res);
                int cap = Mathf.Max(0, mesh.subMeshCount - 1); // the interior: a piece's last submesh
                if (!MeshSlicer.Slice(job.source, job.planePoint, job.planeNormal, cap, CapUvTile / job.scale, job.above, job.below, out string why))
                {
                    if (!MeshSlicer.IsSliver(why)) return Chop(req, struck, ref res); // it can't be sliced (not closed...)
                    if (up) above += volume; else below += volume;                    // the plane only grazes it
                    continue;
                }
                if (Solver.PieceDepth(i) >= MaxCutDepth) return true; // cut as deep as it goes: the blade passes

                job.piece = i;
                job.ownCollider = false;
                Mesh hull = f.ColliderMesh;
                if (hull != null && hull != mesh && hull.isReadable)
                {
                    job.colliderSource.FromMesh(hull);
                    triangles += job.colliderSource.TriangleCount;
                    if (triangles > MaxCutTriangles) return Chop(req, struck, ref res);
                    // A hull the plane only grazes (or can't slice) takes the drawn halves instead: they're as convex as the piece.
                    job.ownCollider = MeshSlicer.Slice(job.colliderSource, job.planePoint, job.planeNormal, 0, 1f, job.colliderAbove, job.colliderBelow, out _);
                }
                float upVolume = job.above.Volume(), downVolume = job.below.Volume();
                float downShare = downVolume / Mathf.Max(upVolume + downVolume, 1e-12f);
                above += volume * (1f - downShare);
                below += volume * downShare;
                section += MeshSlicer.SectionArea(job.source, job.planePoint, job.planeNormal) * job.scale * job.scale;
                s_sliced[i] = true;
                jobs++;
            }
            if (!(Mathf.Min(above, below) >= MeshSlicer.MinVolumeShare * (above + below))) return Chop(req, struck, ref res); // a sliver
            if (jobs > Solver.SparePieces) return Chop(req, struck, ref res);
            section += Solver.GluedSection(p, n, group, s_sliced, s_region);
            section *= Solver.MaterialShare; // a hollow thing is cut through its walls, not its whole shape
            if (!BladeEdge.CutsThrough(req.effectiveMass, req.bladeVelocity.magnitude, profile.cutResistance, section, out float energyLeft))
                return Chop(req, struck, ref res);
            if (!SwitchToPieces()) return Chop(req, struck, ref res);

            // 3) It's cut. Each sliced piece keeps the half on the normal's side; a new piece takes the other.
            if (s_inCut.Length < Solver.PieceCount + Solver.SparePieces) s_inCut = new bool[Solver.PieceCount + Solver.SparePieces];
            for (int i = 0; i < pieces; i++) s_inCut[i] = group < 0 || Solver.GroupOf(i) == group;
            int groupsBefore = Solver.GroupCount;
            for (int j = 0; j < jobs; j++) SplitPiece(s_jobs[j], p, n);
            for (int i = pieces; i < Solver.PieceCount; i++) s_inCut[i] = s_region[i] = true;
            int parted = Solver.CutBonds(p, n, group, s_region);

            var info = new ImpactInfo
            {
                point = req.point,
                normal = req.planeNormal,
                source = ImpactSource.Tool,
                weapon = req.weapon,
                contactRadius = ChopContactRadius,
            };
            Damaged?.Invoke(this, info);
            var outcome = new HitOutcome
            {
                bondsBroken = parted,
                groupsBefore = groupsBefore,
                groupsAfter = Solver.GroupCount,
                kind = Solver.GroupCount > groupsBefore ? BreakKind.Split : BreakKind.Crack,
            };
            Separate(outcome, info, frame, struck, group, playBreak: false);

            // 4) The sides part at 0.5 m/s, and between them take the momentum the blade lost.
            float speed = req.bladeVelocity.magnitude;
            float mass = Mathf.Max(req.effectiveMass, 1e-6f);
            float speedAfter = Mathf.Sqrt(2f * Mathf.Max(0f, energyLeft) / mass);
            Vector3 lost = speed > 1e-6f ? req.bladeVelocity * (mass * Mathf.Max(0f, speed - speedAfter) / speed) : Vector3.zero;
            Vector3 worldNormal = frame.TransformDirection(n);
            s_cutBodies.Clear();
            float partMass = 0f;
            for (int k = 0; k < s_groups.Count; k++)
            {
                PieceGroupInfo g = s_groups[k];
                if (!s_inCut[g.pieces[0]]) continue;
                Fragment f0 = _set.PieceAt(g.pieces[0]);
                if (f0 == null || !Carried(f0)) continue;
                Rigidbody r = f0.Group != null ? f0.Group.Body : Body;
                if (r == null || r.isKinematic || s_cutBodies.Contains(r)) continue;
                float side = Vector3.Dot(g.centroid - p, n) >= 0f ? 1f : -1f;
                r.linearVelocity = SpeedLimit.Cap(r.linearVelocity + worldNormal * (side * CutPartSpeed));
                s_cutBodies.Add(r);
                partMass += r.mass;
            }
            if (partMass > 0f && lost.sqrMagnitude > 0f)
                for (int k = 0; k < s_cutBodies.Count; k++) s_cutBodies[k].linearVelocity = SpeedLimit.Cap(s_cutBodies[k].linearVelocity + lost / partMass);

            FxPool.Play(cutEffectOverride != null ? cutEffectOverride : profile.cutEffect, req.point, FacingRotation(req.planeNormal));
            ImpactAudio.Play(profile.cutSounds, req.point, req.weapon != null && req.weapon.voice != null && req.weapon.voice.Slices ? 0.4f : 0.8f); // a blade with a voice slices itself
            res.cut = true;
            res.energyLeft = energyLeft;
            return true;
        }

        /// <summary>
        /// The blade bites in and sticks (spec §6.3): a dead (e = 0) blow, J = μ·v with μ the reduced mass of the blade
        /// and what it struck, loading the glue with 1.5·J over 2 mm, so nearby bonds take it hard and wood splits part-way.
        /// </summary>
        bool Chop(in CutRequest req, Rigidbody struck, ref CutResult res)
        {
            float speed = req.bladeVelocity.magnitude;
            float m = Mathf.Max(req.effectiveMass, 1e-6f);
            float other = MovableMass(struck);
            float impulse = (float.IsPositiveInfinity(other) ? m : m * other / (m + other)) * speed;
            Vector3 along = speed > 1e-6f ? req.bladeVelocity / speed : Vector3.zero;
            var info = new ImpactInfo
            {
                point = req.point,
                normal = -along,
                impulse = along * impulse,
                damageImpulse = ChopLoad * impulse,
                source = ImpactSource.Tool,
                weapon = req.weapon,
                contactRadius = ChopContactRadius,
            };
            ApplyImpact(info);
            res.cut = false;
            res.chopped = true;
            res.energyLeft = 0f;
            res.impulse = impulse;
            return true;
        }

        static SliceJob Job(int index)
        {
            while (s_jobs.Count <= index) s_jobs.Add(new SliceJob());
            return s_jobs[index];
        }

        /// <summary>
        /// Does the plane (item space) cross this piece? Puts the plane in the piece's own space into the job, then
        /// checks the mesh's bounds and, if those straddle it, every vertex.
        /// </summary>
        static bool Crosses(Fragment f, Mesh mesh, Vector3 p, Vector3 n, SliceJob job)
        {
            Vector3 scale = f.AuthoredScale;
            float s = Mathf.Abs(scale.x) > 1e-6f ? Mathf.Abs(scale.x) : 1f; // pieces are scaled uniformly (the builder warns otherwise)
            Quaternion inverse = Quaternion.Inverse(f.AuthoredRotation);
            job.scale = s;
            job.planePoint = inverse * (p - f.AuthoredPosition) / s;
            job.planeNormal = inverse * n;
            Bounds b = mesh.bounds;
            Vector3 e = b.extents, pn = job.planeNormal;
            float d = Vector3.Dot(b.center - job.planePoint, pn);
            float r = Mathf.Abs(e.x * pn.x) + Mathf.Abs(e.y * pn.y) + Mathf.Abs(e.z * pn.z);
            float tolerance = 1e-5f * Mathf.Max(e.magnitude, 1e-4f);
            return d - r < -tolerance && d + r > tolerance;
        }

        /// <summary>Commits one slice: the piece takes its upper half, a new piece (on the same body) the lower.</summary>
        void SplitPiece(SliceJob job, Vector3 p, Vector3 n)
        {
            Fragment f = _set.PieceAt(job.piece);
            if (f == null) return;
            Mesh upMesh = MeshPool.Get(), downMesh = MeshPool.Get();
            job.above.ToMesh(upMesh);
            job.below.ToMesh(downMesh);
            Mesh upHull = upMesh, downHull = downMesh;
            if (job.ownCollider)
            {
                upHull = MeshPool.Get();
                downHull = MeshPool.Get();
                job.colliderAbove.ToMesh(upHull);
                job.colliderBelow.ToMesh(downHull);
            }

            // Mass from each half's own shape, at the piece's density (its share of the item over its measured volume).
            float s3 = job.scale * job.scale * job.scale;
            float density = Solver.PieceMassFraction(job.piece) * _startMass / Mathf.Max(Mathf.Abs(job.source.Volume()) * s3, 1e-12f);
            MassProperties upMass = HalfMass(job.above, job.scale, density);
            MassProperties downMass = HalfMass(job.below, job.scale, density);
            float downShare = downMass.mass / Mathf.Max(upMass.mass + downMass.mass, 1e-12f);
            Vector3 upCentroid = f.CurrentPosition + f.CurrentRotation * upMass.centerOfMass;
            Vector3 downCentroid = f.CurrentPosition + f.CurrentRotation * downMass.centerOfMass;
            int twin = Solver.SplitPiece(job.piece, p, n, downShare, upCentroid, downCentroid);
            if (twin < 0) { MeshPool.Return(upMesh); MeshPool.Return(downMesh); if (job.ownCollider) { MeshPool.Return(upHull); MeshPool.Return(downHull); } return; }

            float fraction = f.VolumeFraction;
            Physics.BakeMesh(upHull.GetEntityId(), true);
            f.SetCutShape(upMesh, upHull, upMass, fraction * (1f - downShare));

            Fragment other = _set.AddCutPiece(f, twin);
            Physics.BakeMesh(downHull.GetEntityId(), true);
            other.SetCutShape(downMesh, downHull, downMass, fraction * downShare);
            Transform t = other.transform;
            t.SetParent(f.transform.parent, false);
            t.localPosition = f.transform.localPosition;
            t.localRotation = f.transform.localRotation;
            t.localScale = f.transform.localScale;
            if (f.Group != null)
            {
                f.Group.AddPiece(other);
            }
            else
            {
                other.gameObject.SetActive(true);
                _ownPieces.Add(other);
            }
        }

        /// <summary>A half's mass properties in its piece's frame (scaled to metres) at <paramref name="density"/>.</summary>
        static MassProperties HalfMass(SliceMesh half, float scale, float density)
        {
            if (scale != 1f)
                for (int i = 0; i < half.positions.Count; i++) half.positions[i] *= scale;
            return MassProperties.FromMesh(half.positions, half.submeshes, density);
        }

        PieceGroupInfo FindInfo(int id)
        {
            for (int k = 0; k < s_groups.Count; k++) if (s_groups[k].id == id) return s_groups[k];
            return s_groups[0];
        }

        /// <summary>A group's mass properties in its carrier's frame: each piece weighs its share of the object.</summary>
        MassProperties GroupMass(PieceGroupInfo g)
        {
            s_parts.Clear();
            for (int i = 0; i < g.pieces.Count; i++)
            {
                int p = g.pieces[i];
                Fragment f = _set.PieceAt(p);
                if (f != null) s_parts.Add(_set.PieceMassInSetFrame(f, Solver.PieceMassFraction(p) * _startMass));
            }
            return MassProperties.Combine(s_parts);
        }

        Vector3 NearestPoint(PieceGroupInfo g, Vector3 point)
        {
            Vector3 best = point;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < g.pieces.Count; i++)
            {
                Fragment f = _set.PieceAt(g.pieces[i]);
                if (f == null || f.PieceCollider == null) continue;
                Bounds b = f.PieceCollider.bounds;
                Vector3 c = new Vector3(Mathf.Clamp(point.x, b.min.x, b.max.x), Mathf.Clamp(point.y, b.min.y, b.max.y), Mathf.Clamp(point.z, b.min.z, b.max.z));
                float d = (c - point).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = c; }
            }
            return best;
        }

        static float SqrDistance(Bounds b, Vector3 p)
        {
            float dx = Mathf.Max(0f, Mathf.Max(b.min.x - p.x, p.x - b.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(b.min.y - p.y, p.y - b.max.y));
            float dz = Mathf.Max(0f, Mathf.Max(b.min.z - p.z, p.z - b.max.z));
            return dx * dx + dy * dy + dz * dz;
        }

        void Detach(Fragment f, PieceGroup carrier)
        {
            if (carrier != null) carrier.RemovePiece(f);
            else _ownPieces.Remove(f);
        }

        /// <summary>A piece that became dust: hidden, back under its set.</summary>
        void Park(Fragment f, PieceGroup carrier)
        {
            if (f == null) return;
            Detach(f, carrier);
            f.gameObject.SetActive(false);
            f.transform.SetParent(_set.transform, false);
            f.RestoreAuthoredPose();
        }

        void PushBody(Rigidbody body, in ImpactInfo info)
        {
            if (body != null && !body.isKinematic && info.impulse.sqrMagnitude > 0f)
                body.AddForceAtPosition(info.impulse, info.point, ForceMode.Impulse);
        }

        /// <summary>Glue path reset: pieces and groups back to the pool, every bond healed, the whole object back.</summary>
        void ReturnPieces()
        {
            ForgetLanding();
            if (_set != null)
            {
                FragmentSet set = _set;
                _set = null;
                set.onReclaimed = null;
                DebrisManager debris = DebrisManager.Instance;
                if (debris != null) debris.ReleaseSet(set);
                else set.ReturnPieces();
            }
            _ownPieces.Clear();
            Solver.Reset();
            SetIntactVisible(true);
            SetLightsOn(true);
            RestoreBody();
        }

        /// <summary>The DebrisManager took our set back for a newer break (its pool ran dry): we're gone.</summary>
        void OnSetReclaimed()
        {
            ForgetLanding();
            _set = null;
            _ownPieces.Clear();
            gameObject.SetActive(false);
        }

        /// <summary>Mass that can actually move: infinite for static and kinematic things.</summary>
        static float MovableMass(Rigidbody body)
            => body != null && !body.isKinematic ? body.mass : float.PositiveInfinity;

        void Push(in ImpactInfo info)
        {
            if (Body != null && !Body.isKinematic && info.impulse.sqrMagnitude > 0f)
                Body.AddForceAtPosition(info.impulse, info.point, ForceMode.Impulse);
        }

        void PlayHitFeedback(in ImpactInfo info, bool damaged)
        {
            if (_landingPromised && _bodyFell && LandWhatIsLeft(info)) _partSounds = true; // heard: the rest is only the dust
            float loudness = profile.Loudness(info.damageImpulse);
            if (loudness < 0.05f || Time.time - _lastFeedbackTime < 0.08f) return;
            _lastFeedbackTime = Time.time;
            SoundLog.About(this, _contactOther, info.point);
            if (_partSounds) { } // the part that landed is heard by itself (PieceGroup)
            else if (profile.HasRecordedHit) PlayContactSounds(info);
            else ImpactAudio.Play(profile.hitSounds, info.point, loudness);
            if (damaged || loudness > 0.3f) FxPool.Play(profile.hitEffect, info.point, FacingRotation(info.normal));
        }

        /// <summary>
        /// Both sides of a contact sound (spec §6.9): this item's recorded hit, and what it touched (the floor's, another
        /// item's), each at its share of the two hardnesses (steel on rubber: mostly steel). A heavy item adds its thud.
        /// </summary>
        void PlayContactSounds(in ImpactInfo info)
        {
            float own = 1f, other = 0f;
            Collider touched = _contactOther;
            if (touched != null) SoundChoice.SurfaceMix(profile.hardness, MaterialSounds.HardnessTouched(touched, info.point), out own, out other);
            float size = LargestSide();
            float mass = Body != null ? Body.mass : 0f;
            FamilySounds real = SoundsAt(info.point);
            if (real == null) ImpactAudio.PlayLayered(profile.hitLayers, info.point, info.damageImpulse, size, mass, this, own);
            else ImpactAudio.PlayLayered(real.hit, info.point, MaterialSounds.Scaled(info.damageImpulse, profile, real.hit), size, mass, this, own);
            if (touched == null || other <= 0f || touched.TryGetComponent(out Fragment part) && part.Group != null) return; // a loose piece is heard by itself
            LayeredSound theirs = MaterialSounds.Touched(touched, info.point);
            if (theirs != null) ImpactAudio.PlayLayered(theirs, info.point, info.damageImpulse, size, 0f, null, other);
        }

        float LargestSide()
        {
            Bounds bounds = WorldBounds();
            return Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        }

        // What stayed on the item's own body is one of the biggest parts, and it comes down for the first time.
        bool LandWhatIsLeft(in ImpactInfo info)
        {
            FamilySounds real = SoundsAt(info.point);
            if (Body == null || !MaterialSounds.CanLand(profile, real)) return false;
            _landingPromised = false;
            SoundLog.About(this, _contactOther, info.point);
            bool heard = MaterialSounds.Land(new MaterialSounds.Landing
            {
                profile = profile, real = real, on = _contactOther, point = info.point, blow = Mathf.Max(info.damageImpulse, Body.mass * info.approachSpeed),
                size = LargestSide(), mass = Body.mass, part = transform, promised = true,
            });
            BigPieces.Landed(_landingBreak, heard, info.point);
            return true;
        }

        void ForgetLanding()
        {
            if (_landingPromised) BigPieces.Gone(_landingBreak);
            _landingPromised = false;
        }

        /// <summary>The sounds of the material at this point, where the preset's are not right for it; null = the preset's.</summary>
        internal FamilySounds SoundsAt(Vector3 point)
        {
            if (graph == null || graph.pieces == null || MaterialSounds.Bank == null) return null;
            return SoundsOf(graph.HasMixedMaterials ? PieceNear(point) : -1, true);
        }

        /// <summary>The same for one piece of its graph (-1 = the item as a whole).</summary>
        internal FamilySounds SoundsOf(int piece, bool whole = false)
        {
            if (graph == null || graph.pieces == null || MaterialSounds.Bank == null) return null;
            if (piece >= 0 && piece < graph.pieces.Length && graph.pieces[piece].hasMaterial) return MaterialSounds.Instead(profile, graph.pieces[piece].material);
            return whole && MaterialSounds.IsAssembled(profile) ? null : MaterialSounds.Instead(profile, graph.material);
        }

        /// <summary>What it is made of at a point, or in one piece of its graph (-1 = the item as a whole), for the sound log. False if nobody said.</summary>
        internal bool TryMaterial(Vector3 point, out RealMaterial material)
            => TryMaterial(graph != null && graph.pieces != null && graph.HasMixedMaterials ? PieceNear(point) : -1, out material);

        internal bool TryMaterial(int piece, out RealMaterial material)
        {
            material = default;
            if (graph == null || graph.pieces == null)
            {
                if (!TryGetComponent(out RealBody real)) return false;
                material = real.material;
                return true;
            }
            material = piece >= 0 && piece < graph.pieces.Length && graph.pieces[piece].hasMaterial ? graph.pieces[piece].material : graph.material;
            return true;
        }

        LayeredSound BreakSounds() => SoundsOf(-1, true)?.breaks;

        int PieceNear(Vector3 point)
        {
            if (_set != null)
            {
                Fragment best = null;
                float distance = float.PositiveInfinity;
                Nearest(_set.Fragments, point, ref best, ref distance);
                return best != null ? best.PieceIndex : -1;
            }
            Vector3 local = transform.InverseTransformPoint(point);
            int nearest = -1;
            float least = float.PositiveInfinity;
            for (int i = 0; i < graph.pieces.Length; i++)
            {
                float d = (graph.pieces[i].centroid - local).sqrMagnitude;
                if (d < least) { least = d; nearest = i; }
            }
            return nearest;
        }

        bool _partSounds, _bodyFell, _landingPromised;
        int _landingBreak;
        Collider _contactOther;

        void AddCrack(in ImpactInfo info, bool growNearby = false)
        {
            SoundLog.About(this, null, info.point);
            profile.PlayCrack(info.point, info.damageImpulse);
            FxPool.Play(profile.breakEffect, info.point, FacingRotation(info.normal));
            PlaceMark(info, growNearby);
        }

        /// <summary>What a hit leaves here: the material's crack, or failing that its mark.</summary>
        GameObject MarkPrefab => profile.crackDecalPrefab != null ? profile.crackDecalPrefab : profile.markPrefab;

        void PlaceMark(in ImpactInfo info, bool growNearby)
        {
            GameObject prefab = MarkPrefab;
            if (prefab == null || info.normal.sqrMagnitude < 1e-6f) return;

            // On glued things, a blow on (or right beside) a mark grows it rather than starting another, up to
            // 2.5 × its size. (Laminated glass gets a fresh spiderweb for every hit.)
            for (int i = 0; growNearby && i < _cracks.Count; i++)
            {
                GameObject old = _cracks[i];
                if (old == null || (old.transform.position - info.point).sqrMagnitude > CrackGrowRadius * CrackGrowRadius) continue;
                Vector3 grown = old.transform.localScale * CrackGrowth;
                Vector3 limit = MarkScale(prefab, MaxCrackSize);
                if (grown.x <= limit.x) old.transform.localScale = grown;
                return;
            }
            if (_cracks.Count >= profile.maxCracks) return;
            MarkPool pool = MarkPool.Instance;
            if (pool == null) return;
            GameObject mark = pool.Take(prefab, this);

            // Decal projectors project along their forward axis, so aim it into the surface; random roll for variety.
            Quaternion rotation = Quaternion.LookRotation(-info.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            mark.transform.SetParent(transform, false);
            mark.transform.SetPositionAndRotation(info.point + info.normal * 0.002f, rotation);

            // Harder hits leave bigger marks. Divide out our own scale so the mark keeps its real-world size.
            mark.transform.localScale = MarkScale(prefab, Mathf.Lerp(0.7f, 1.5f, profile.Loudness(info.damageImpulse)));
            _cracks.Add(mark);
        }

        /// <summary>A mark's local scale for <paramref name="size"/> × the prefab's own, keeping its real-world size whatever our scale.</summary>
        Vector3 MarkScale(GameObject prefab, float size)
        {
            Vector3 baseScale = prefab.transform.localScale * size;
            Vector3 parentScale = transform.lossyScale;
            return new Vector3(
                baseScale.x / Mathf.Max(parentScale.x, 1e-4f),
                baseScale.y / Mathf.Max(parentScale.y, 1e-4f),
                baseScale.z / Mathf.Max(parentScale.z, 1e-4f));
        }

        /// <summary>The pool moved one of our marks to a newer hit elsewhere.</summary>
        internal void ForgetMark(GameObject mark) => _cracks.Remove(mark);

        void ClearCracks()
        {
            if (_cracks.Count == 0) return;
            MarkPool pool = MarkPool.Instance;
            for (int i = 0; pool != null && i < _cracks.Count; i++) pool.Release(_cracks[i]);
            _cracks.Clear();
        }

        Bounds WorldBounds()
        {
            var bounds = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            for (int i = 0; i < _colliders.Length; i++)
            {
                Collider c = _colliders[i];
                if (c == null || !c.enabled) continue;
                if (!any)
                {
                    bounds = c.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(c.bounds);
                }
            }
            return bounds;
        }

        static Quaternion FacingRotation(Vector3 normal)
            => normal.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(normal) : Quaternion.identity;
    }
}
