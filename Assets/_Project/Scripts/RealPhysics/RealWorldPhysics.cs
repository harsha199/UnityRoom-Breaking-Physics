using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Adds what PhysX leaves out of the real world (spec §6.13) to every enabled <see cref="RealBody"/>, each physics
    /// step: quadratic air drag, the air's lift and turning force on fluttering sheets, and rolling resistance for
    /// bodies that reported a rolling contact in the last step. Created on first use, like the debris manager.
    /// </summary>
    [AddComponentMenu("")]
    public class RealWorldPhysics : MonoBehaviour
    {
        static RealWorldPhysics s_instance;

        /// <summary>The scene's instance, created on first use. Null in edit mode or while quitting.</summary>
        public static RealWorldPhysics Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Real World Physics]").AddComponent<RealWorldPhysics>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>The instance if there is one; never creates it (for teardown and callbacks).</summary>
        internal static RealWorldPhysics Existing => s_instance;

        readonly List<RealBody> _bodies = new List<RealBody>(256);

        /// <summary>Real bodies currently enabled.</summary>
        public int ActiveCount => _bodies.Count;

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Debug.LogWarning("More than one RealWorldPhysics in the scene; removing the extra one.", this);
                Destroy(this);
                return;
            }
            s_instance = this;
        }

        void OnDestroy()
        {
            if (s_instance != this) return;
            for (int i = 0; i < _bodies.Count; i++)
                if (_bodies[i] != null) _bodies[i].worldIndex = -1;
            _bodies.Clear();
            s_instance = null;
        }

        internal void Add(RealBody body)
        {
            if (body.worldIndex >= 0) return;
            body.worldIndex = _bodies.Count;
            _bodies.Add(body);
        }

        internal static void Remove(RealBody body)
        {
            RealWorldPhysics world = s_instance;
            int index = body.worldIndex;
            body.worldIndex = -1;
            if (world == null || index < 0 || index >= world._bodies.Count || world._bodies[index] != body) return;
            int last = world._bodies.Count - 1;
            RealBody moved = world._bodies[last];
            world._bodies[index] = moved;
            moved.worldIndex = index;
            world._bodies.RemoveAt(last);
            // The last body on the list keeps an index here, so Add passes it over once and it feels no air the next time
            // it is switched on: a pooled stone on its first throw. Left so for things that already play that way.
            if (body.comesAndGoes) body.worldIndex = -1;
        }

        /// <summary>
        /// A rolling body touched something this step: from its OnCollisionStay, with the contact normal, the normal
        /// force (impulse / step) and what it touched. The next physics step applies rolling resistance once. Of several
        /// contacts in one step, the one pressing hardest counts.
        /// </summary>
        internal void ReportRollingContact(RealBody body, Vector3 normal, float normalForce, RealMaterial surface)
        {
            if (body == null || normalForce <= 0f) return;
            if (body.rollReported && normalForce <= body.rollNormalForce) return;
            body.rollReported = true;
            body.rollNormal = normal;
            body.rollNormalForce = normalForce;
            body.rollSurface = surface;
        }

        /// <summary>One rolling body's contact in the last physics step, for sound (spec §6.9).</summary>
        internal struct RollingReport
        {
            public RealBody body;
            /// <summary>Where it touches, world space.</summary>
            public Vector3 position;
            /// <summary>How fast the body moves along the surface, m/s.</summary>
            public float groundSpeed;
            /// <summary>How far it turned in the step, radians.</summary>
            public float turn;
            public SoundChoice.ContactMotion motion;
            public RealMaterial surface;
        }

        readonly List<RollingReport> _rollingReports = new List<RollingReport>();

        /// <summary>The rolling bodies that touched something in the last physics step (rebuilt every step, so a stopped body drops out).</summary>
        internal List<RollingReport> RollingReports => _rollingReports;

        /// <summary>Anything this far under the floor has left the room for good.</summary>
        public const float LostBelow = -5f;

        // Contacts keep a stack or a glass twitching at about a centimetre a second, too fast for the solver to let it
        // sleep, and over a minute it creeps off its table. Anything this still for this long is put to sleep.
        const float QuietSpeed = 0.04f, QuietSpin = 1f, QuietSeconds = 1f;

        // Walking into furniture moves it gently. Two shapes wedged into each other can be pushed apart hard enough to
        // throw a table across the room, so what is only being shoved is held to these. Falling is left alone.
        const float ShovedSpeed = 2f, ShovedSpin = 6f, HeavyShovedSpin = 2f, HeavyMass = 10f;

        /// <summary>The player is shoving something here: the heavy furniture around it is part of that, before it is touched.</summary>
        public void SteadyHeavyNear(Vector3 point, float radius)
        {
            for (int i = 0; i < _bodies.Count; i++)
            {
                RealBody body = _bodies[i];
                if (body.Body == null || body.Body.mass < Breakable.HeavyFurniture || body.Thing == null) continue;
                if ((body.Body.worldCenterOfMass - point).sqrMagnitude < radius * radius) body.Thing.Shoved();
            }
        }

        /// <summary>Put back to sleep every item that sleeps when the room loads (after Reset room).</summary>
        public void SleepAsOnLoad()
        {
            for (int i = 0; i < _bodies.Count; i++)
            {
                RealBody body = _bodies[i];
                if (body.startAsleep && body.Body != null && !body.Body.isKinematic) body.Body.Sleep();
            }
        }

        void FixedUpdate()
        {
            _rollingReports.Clear();
            float dt = Time.fixedDeltaTime;
            Vector3 gravity = Physics.gravity;
            for (int i = 0; i < _bodies.Count; i++)
            {
                RealBody body = _bodies[i];
                bool rolled = body.rollReported;
                body.rollReported = false;
                Rigidbody rb = body.Body;
                if (body.Thing != null && !body.Thing.WasShoved) body.Thing.LetTip();
                if (rb == null || rb.isKinematic || rb.IsSleeping()) continue; // a push would wake a sleeping body
                if (rb.position.y < LostBelow)
                {
                    rb.linearVelocity = Vector3.zero; // stop it falling for ever; Reset room brings it back
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                    continue;
                }

                Vector3 velocity = rb.linearVelocity, spin = rb.angularVelocity;
                if (body.Thing != null && body.Thing.WasShoved)
                {
                    var flat = new Vector2(velocity.x, velocity.z);
                    float most = rb.mass >= HeavyMass ? HeavyShovedSpin : ShovedSpin;
                    if (flat.sqrMagnitude > ShovedSpeed * ShovedSpeed || velocity.y > ShovedSpeed || spin.sqrMagnitude > most * most)
                    {
                        flat = Vector2.ClampMagnitude(flat, ShovedSpeed);
                        rb.linearVelocity = velocity = new Vector3(flat.x, Mathf.Min(velocity.y, ShovedSpeed), flat.y);
                        rb.angularVelocity = spin = Vector3.ClampMagnitude(spin, most);
                    }
                }
                bool quiet = velocity.sqrMagnitude < QuietSpeed * QuietSpeed && spin.sqrMagnitude < QuietSpin * QuietSpin;
                body.quietFor = quiet ? body.quietFor + dt : 0f;
                if (body.quietFor >= QuietSeconds && rb.GetComponent<Joint>() == null) // a hung thing is still at the top of each swing
                {
                    body.quietFor = 0f;
                    rb.Sleep();
                    continue;
                }
                if (body.carriedAir > 0f)
                {
                    // A sheet: the air lifts and turns it. Gravity acts on the sheet, not on the air it carries along.
                    RealForces.ThinPlate(velocity, spin, rb.rotation * body.plateNormal, body.dragArea, body.plateChord, out Vector3 force, out Vector3 torque);
                    if (rb.useGravity) force -= gravity * body.carriedAir;
                    rb.AddForce(force);
                    rb.AddTorque(torque);
                }
                else if (body.dragArea > 0f)
                {
                    Vector3 drag = RealForces.QuadraticDrag(velocity, body.dragCoefficient, body.dragArea);
                    if (drag != Vector3.zero) rb.AddForce(drag);
                }

                if (rolled && body.rolls)
                {
                    ReportMotion(body, rb, velocity, spin, dt);
                    float crr = MaterialTable.Pair(body.material, body.rollSurface).rollingResistance;
                    Vector3 torque = RealForces.RollingResistanceTorque(spin, body.rollNormal, body.rollNormalForce, body.rollRadius, crr);
                    float magnitude = torque.magnitude;
                    if (magnitude > 0f)
                    {
                        torque = RealForces.ClampToStop(torque, spin, MomentAbout(rb, torque / magnitude), dt);
                        if (torque != Vector3.zero) rb.AddTorque(torque);
                    }
                }
            }
        }

        // Roll or slide? From the contact point's velocity along the surface against the body's turning there.
        void ReportMotion(RealBody body, Rigidbody rb, Vector3 velocity, Vector3 spin, float dt)
        {
            if (RollingSounds.Instance == null) return; // no audio in edit mode
            Vector3 normal = body.rollNormal;
            float radius = Mathf.Max(body.rollRadius, 1e-3f);
            Vector3 toContact = -normal * radius;
            Vector3 contactVelocity = velocity + Vector3.Cross(spin, toContact);
            Vector3 along = contactVelocity - normal * Vector3.Dot(contactVelocity, normal);
            Vector3 turning = spin - normal * Vector3.Dot(spin, normal);
            Vector3 travel = velocity - normal * Vector3.Dot(velocity, normal);
            _rollingReports.Add(new RollingReport
            {
                body = body,
                position = rb.worldCenterOfMass + toContact,
                groundSpeed = travel.magnitude,
                turn = turning.magnitude * dt,
                motion = SoundChoice.Classify(along.magnitude, turning.magnitude * radius),
                surface = body.rollSurface,
            });
        }

        /// <summary>The body's moment of inertia about a world axis through its centre of mass.</summary>
        static float MomentAbout(Rigidbody body, Vector3 axis)
        {
            Vector3 local = Quaternion.Inverse(body.rotation * body.inertiaTensorRotation) * axis;
            Vector3 inertia = body.inertiaTensor;
            return inertia.x * local.x * local.x + inertia.y * local.y * local.y + inertia.z * local.z * local.z;
        }
    }
}
