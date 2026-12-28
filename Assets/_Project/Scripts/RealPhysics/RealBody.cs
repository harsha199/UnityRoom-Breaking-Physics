using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Makes a rigidbody behave like the real thing (spec §6.13): its material's friction and bounce against every other
    /// material, its real mass distribution, air drag, rolling resistance, and for sheets, the air's lift and turning
    /// force. Unity doesn't save solver iterations, contact offsets or spin caps with a prefab, so they're applied here,
    /// at runtime. Set the fields before the body is enabled; the item builder fills them from the model's data.
    /// </summary>
    [AddComponentMenu("Rage Room/Real Body")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class RealBody : MonoBehaviour
    {
        [Tooltip("What it's made of: friction, bounce and rolling against every other material come from this.")]
        public RealMaterial material = RealMaterial.Oak;

        [Tooltip("Solver accuracy: Stacked for pieces of towers and shelves, Small Debris for shards.")]
        public BodyClass bodyClass = BodyClass.Default;

        [Tooltip("Mass, centre of mass and inertia from the real meshes (the item builder computes them). Zero mass keeps the Rigidbody's own.")]
        public MassProperties massProperties;

        [Tooltip("Round things that roll (bottles, balls, fruit): they feel rolling resistance, so they don't roll forever.")]
        public bool rolls;

        [Tooltip("Rolling radius, metres.")]
        [Min(0f)] public float rollRadius;

        [Tooltip("The sound of it rolling or sliding (a loop). Its volume and pitch follow the speed.")]
        public SoundSet rollLoop;

        [Tooltip("A heavy round thing (a bowling ball) also thumps once every turn. Leave empty for none.")]
        public SoundSet rollThump;

        [Tooltip("Drag coefficient C_d: sphere 0.47, cube 1.05, flat plate 1.28.")]
        [Min(0f)] public float dragCoefficient;

        [Tooltip("Frontal area for air drag, m². 0 for solid things the air barely slows. For a fluttering sheet, its face area.")]
        [Min(0f)] public float dragArea;

        [Tooltip("A thin sheet such as paper: the air lifts and turns it, so it sways and glides down. Its face is the local XZ plane, its chord along local X.")]
        public bool flutters;

        [Tooltip("A fluttering sheet's width along its local X axis, metres.")]
        [Min(0f)] public float plateChord;

        [Tooltip("On wheels: walking into it brings it up to this speed in m/s, whatever it weighs. 0 = not on wheels: heavy things only creep.")]
        [Min(0f)] public float wheeledSpeed;

        [Tooltip("Starts asleep, so a stack can't creep before it's hit. Contact still wakes it.")]
        public bool startAsleep;

        /// <summary>The Rigidbody this drives.</summary>
        public Rigidbody Body { get; private set; }

        // Rolling contact reported in the last step; RealWorldPhysics applies it once and clears it.
        internal bool rollReported;
        internal Vector3 rollNormal;
        internal float rollNormalForce;
        internal RealMaterial rollSurface;

        /// <summary>Index in RealWorldPhysics' list, or -1.</summary>
        internal int worldIndex = -1;

        /// <summary>A pooled part or sheet, switched on and off all the time: it feels the air every time it is on.</summary>
        internal bool comesAndGoes;

        /// <summary>How long it has been as good as still, s.</summary>
        internal float quietFor;

        Breakable _breakable;
        bool _looked;
        internal Breakable Thing
        {
            get
            {
                if (!_looked) { _looked = true; TryGetComponent(out _breakable); }
                return _breakable;
            }
        }

        /// <summary>For a fluttering sheet: the mass of air it carries along, kg (0 otherwise).</summary>
        internal float carriedAir;

        /// <summary>Which way a fluttering sheet's face points, in this body's frame: up for an item, whatever its model says for a loose part.</summary>
        internal Vector3 plateNormal = Vector3.up;

        Collider[] _colliders;
        static readonly List<Collider> s_found = new List<Collider>(16);

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            if (Body == null)
            {
                Debug.LogWarning($"Smash kit: {name} has a Real Body but no Rigidbody, so nothing can move it.", this);
                enabled = false;
                return;
            }
            if (massProperties.mass > 0f) massProperties.ApplyTo(Body);
            Body.linearDamping = 0f; // §6.13: air drag comes only from RealForces
            BodyAccuracy.Apply(Body, bodyClass);

            _colliders = OwnColliders();
            float size = SizeOf(_colliders);
            PhysicsMaterial physicsMaterial = MaterialTable.PhysicsMaterialFor(material);
            for (int i = 0; i < _colliders.Length; i++)
            {
                _colliders[i].sharedMaterial = physicsMaterial;
                BodyAccuracy.ApplyContactOffset(_colliders[i], size);
            }

            if (flutters)
                CarryAir(massProperties.mass > 0f ? massProperties : new MassProperties
                {
                    mass = Body.mass, centerOfMass = Body.centerOfMass,
                    inertiaTensor = Body.inertiaTensor, inertiaTensorRotation = Body.inertiaTensorRotation,
                }, Quaternion.identity);
            if (rolls && GetComponent<RollingContact>() == null) gameObject.AddComponent<RollingContact>();
            if (rolls && rollLoop != null && rollLoop.HasClips) RollingSounds.Instance?.GetHashCode(); // make sure the player of rolling sounds exists before the first roll
        }

        void Start()
        {
            if (startAsleep) Body.Sleep();
        }

        void OnEnable()
        {
            BodyAccuracy.Apply(Body, bodyClass); // Unity forgets these while a body is switched off
            if (carriedAir > 0f) Body.maxAngularVelocity = RealForces.PlateMaxSpin; // a sheet has its own, lower cap
            for (int i = 0; i < _colliders.Length; i++) PairFriction.Register(_colliders[i], material);
            RealWorldPhysics world = RealWorldPhysics.Instance;
            if (world != null) world.Add(this);
        }

        void OnDisable()
        {
            for (int i = 0; i < _colliders.Length; i++) PairFriction.Unregister(_colliders[i]);
            RealWorldPhysics.Remove(this);
            rollReported = false;
        }

        /// <summary>
        /// On a pooled body (<see cref="DebrisManager"/>): move from now on as this loose part of a broken thing, which
        /// weighs <paramref name="own"/>. The part's directions are in the body's frame.
        /// </summary>
        internal void ActAs(in BreakGraph.Piece part, in MassProperties own)
        {
            material = part.material;
            rolls = part.Rolls;
            rollRadius = part.rollRadius;
            dragCoefficient = part.dragCoefficient;
            dragArea = part.dragArea;
            flutters = part.Flutters;
            plateChord = flutters ? part.sheetChord.magnitude : 0f;
            plateNormal = Vector3.up;
            carriedAir = 0f;
            quietFor = 0f;
            rollReported = false;
            if (!flutters) return;
            plateNormal = part.sheetNormal.normalized;
            CarryAir(own, Quaternion.LookRotation(Vector3.Cross(part.sheetChord, plateNormal), plateNormal)); // x along the chord, y out of the face
        }

        static readonly MassProperties[] s_sheetAndAir = new MassProperties[2];

        /// <summary>
        /// A sheet pushes the air beside it along: that air's mass and moment of inertia ride on the body (Andersen,
        /// Pesavento and Wang), and RealWorldPhysics takes gravity back off the carried part each step.
        /// </summary>
        void CarryAir(MassProperties own, Quaternion plate)
        {
            if (plateChord <= 0f || dragArea <= 0f)
            {
                Debug.LogWarning($"Smash kit: {name} flutters but has no plate chord or face area (drag area), so it falls like a solid.", this);
                return;
            }
            float chord = plateChord, span = dragArea / plateChord;
            carriedAir = RealForces.PlateAddedMass(chord, span);
            var air = new MassProperties
            {
                mass = carriedAir, centerOfMass = own.centerOfMass, inertiaTensorRotation = plate,
                // turning about the chord axis (x) moves air across the span; about the span axis (z), across the chord
                inertiaTensor = new Vector3(RealForces.PlateAddedInertia(span, chord), 0f, RealForces.PlateAddedInertia(chord, span)),
            };
            s_sheetAndAir[0] = own;
            s_sheetAndAir[1] = air;
            MassProperties.Combine(s_sheetAndAir).ApplyTo(Body);
            Body.maxAngularVelocity = RealForces.PlateMaxSpin;
        }

        /// <summary>The solid colliders that belong to this body (not to a real body nested inside it).</summary>
        Collider[] OwnColliders()
        {
            GetComponentsInChildren(true, s_found);
            int count = 0;
            for (int i = 0; i < s_found.Count; i++)
                if (Owns(s_found[i])) count++;
            var own = new Collider[count];
            count = 0;
            for (int i = 0; i < s_found.Count; i++)
                if (Owns(s_found[i])) own[count++] = s_found[i];
            s_found.Clear();
            return own;
        }

        bool Owns(Collider c) => !c.isTrigger && c.GetComponentInParent<RealBody>(true) == this;

        /// <summary>The largest side of the box around all the colliders, from their shapes (bounds aren't ready in Awake).</summary>
        static float SizeOf(Collider[] colliders)
        {
            bool any = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            for (int i = 0; i < colliders.Length; i++)
            {
                if (!LocalBox(colliders[i], out Vector3 center, out Vector3 size)) continue;
                Transform t = colliders[i].transform;
                for (int corner = 0; corner < 8; corner++)
                {
                    var offset = new Vector3((corner & 1) == 0 ? -0.5f : 0.5f, (corner & 2) == 0 ? -0.5f : 0.5f, (corner & 4) == 0 ? -0.5f : 0.5f);
                    Vector3 p = t.TransformPoint(center + Vector3.Scale(size, offset));
                    if (!any) { min = max = p; any = true; }
                    else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                }
            }
            if (!any) return 0f;
            Vector3 extent = max - min;
            return Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z));
        }

        static bool LocalBox(Collider c, out Vector3 center, out Vector3 size)
        {
            switch (c)
            {
                case BoxCollider box:
                    center = box.center; size = box.size; return true;
                case SphereCollider sphere:
                    center = sphere.center; size = Vector3.one * (2f * sphere.radius); return true;
                case CapsuleCollider capsule:
                    center = capsule.center;
                    float length = Mathf.Max(capsule.height, 2f * capsule.radius), width = 2f * capsule.radius;
                    size = new Vector3(capsule.direction == 0 ? length : width, capsule.direction == 1 ? length : width, capsule.direction == 2 ? length : width);
                    return true;
                case MeshCollider mesh when mesh.sharedMesh != null:
                    Bounds b = mesh.sharedMesh.bounds;
                    center = b.center; size = b.size; return true;
                default:
                    center = size = Vector3.zero; return false;
            }
        }
    }
}
