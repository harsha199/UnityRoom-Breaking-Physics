// Stand-in for UnityEngine physics types. Queries (ray, sphere sweep, overlap) are computed for real against
// box-shaped approximations of the colliders, and impulses change velocities with real rigid-body maths.
// There is NO solver: nothing falls, collides or sleeps by itself. Tests move things and send collisions explicitly.
#pragma warning disable CS1591, CS0649
using System;
using System.Collections.Generic;
using FakeUnity;

namespace FakeUnity
{
    /// <summary>An oriented box in world space.</summary>
    internal struct Obb
    {
        public UnityEngine.Vector3 center, half;
        public UnityEngine.Quaternion rotation;

        public UnityEngine.Bounds Aabb()
        {
            UnityEngine.Vector3 x = rotation * new UnityEngine.Vector3(half.x, 0f, 0f), y = rotation * new UnityEngine.Vector3(0f, half.y, 0f), z = rotation * new UnityEngine.Vector3(0f, 0f, half.z);
            var e = new UnityEngine.Vector3(Math.Abs(x.x) + Math.Abs(y.x) + Math.Abs(z.x), Math.Abs(x.y) + Math.Abs(y.y) + Math.Abs(z.y), Math.Abs(x.z) + Math.Abs(y.z) + Math.Abs(z.z));
            return new UnityEngine.Bounds(center, e * 2f);
        }

        /// <summary>Ray against this box grown by 'grow' on every side. Returns the travel distance to first touch.</summary>
        public bool Cast(UnityEngine.Vector3 origin, UnityEngine.Vector3 direction, float grow, out float distance, out UnityEngine.Vector3 normal, out bool startsInside)
        {
            distance = 0f; normal = -direction; startsInside = false;
            UnityEngine.Quaternion inverse = UnityEngine.Quaternion.Inverse(rotation);
            UnityEngine.Vector3 o = inverse * (origin - center), d = inverse * direction;
            float[] oo = { o.x, o.y, o.z }, dd = { d.x, d.y, d.z }, hh = { half.x + grow, half.y + grow, half.z + grow };
            float tMin = float.NegativeInfinity, tMax = float.PositiveInfinity;
            int axis = -1; float sign = 0f;
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(dd[i]) < 1e-9f)
                {
                    if (Math.Abs(oo[i]) > hh[i]) return false;
                    continue;
                }
                float t1 = (-hh[i] - oo[i]) / dd[i], t2 = (hh[i] - oo[i]) / dd[i];
                float s = -1f;
                if (t1 > t2) { float swap = t1; t1 = t2; t2 = swap; s = 1f; }
                if (t1 > tMin) { tMin = t1; axis = i; sign = s; }
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax) return false;
            }
            if (tMax < 0f) return false;
            if (tMin < 0f) { startsInside = true; return true; }
            distance = tMin;
            var local = new UnityEngine.Vector3(axis == 0 ? sign : 0f, axis == 1 ? sign : 0f, axis == 2 ? sign : 0f);
            normal = rotation * local;
            return true;
        }

        public UnityEngine.Vector3 ClosestPoint(UnityEngine.Vector3 point)
        {
            UnityEngine.Vector3 p = UnityEngine.Quaternion.Inverse(rotation) * (point - center);
            p = new UnityEngine.Vector3(UnityEngine.Mathf.Clamp(p.x, -half.x, half.x), UnityEngine.Mathf.Clamp(p.y, -half.y, half.y), UnityEngine.Mathf.Clamp(p.z, -half.z, half.z));
            return center + rotation * p;
        }
    }

    /// <summary>Test helpers for physics events the stand-in cannot produce by itself.</summary>
    public static class FakePhysics
    {
        internal static List<UnityEngine.Collider> ActiveColliders(int layerMask, UnityEngine.QueryTriggerInteraction triggers)
        {
            var list = new List<UnityEngine.Collider>();
            foreach (UnityEngine.GameObject go in Sim.Scene)
            {
                if (go._destroyed || !go.activeInHierarchy || (layerMask & (1 << go.layer)) == 0) continue;
                foreach (UnityEngine.Component c in go._components)
                    if (c is UnityEngine.Collider col && !col._destroyed && col.enabled
                        && !(col.isTrigger && triggers != UnityEngine.QueryTriggerInteraction.Collide)) list.Add(col);
            }
            return list;
        }

        /// <summary>What this stand-in's own queries have allocated (Unity's NonAlloc queries allocate nothing), for tests that count bytes.</summary>
        public static long QueryBytes;

        /// <summary>
        /// Deliver OnCollisionEnter to 'self', as Unity would after its physics step.
        /// 'normalTowardSelf' follows Unity's convention: the contact normal points at the object receiving the message.
        /// </summary>
        public static void SendCollisionEnter(UnityEngine.Collider self, UnityEngine.Collider other, UnityEngine.Vector3 point,
            UnityEngine.Vector3 normalTowardSelf, UnityEngine.Vector3 relativeVelocity, UnityEngine.Vector3 impulse)
        {
            var collision = new UnityEngine.Collision
            {
                m_Impulse = impulse, m_RelativeVelocity = relativeVelocity, m_Collider = other,
                m_Contacts = new[] { new UnityEngine.ContactPoint { m_Point = point, m_Normal = normalTowardSelf.normalized, m_ThisCollider = self, m_OtherCollider = other } },
            };
            UnityEngine.Rigidbody body = self.attachedRigidbody;
            Messages.SendAll(body != null ? body.gameObject : self.gameObject, "OnCollisionEnter", collision);
        }

        /// <summary>
        /// A free fall of 'height' metres onto 'ground', then the collision message. 'solverShare' is the part of the
        /// landing momentum the physics solver reports for the first touch (1 = lands flat, ~0.5 = lands on a corner).
        /// </summary>
        public static void Drop(UnityEngine.Rigidbody body, UnityEngine.Collider ground, float height, float solverShare = 1f)
        {
            float speed = (float)Math.Sqrt(2.0 * 9.81 * height);
            UnityEngine.Collider self = body.GetComponentInChildren<UnityEngine.Collider>();
            UnityEngine.Vector3 point = self.bounds.center + UnityEngine.Vector3.down * self.bounds.extents.y;
            body.linearVelocity = UnityEngine.Vector3.zero; // after the solver stopped it
            SendCollisionEnter(self, ground, point, UnityEngine.Vector3.up, new UnityEngine.Vector3(0f, speed, 0f),
                UnityEngine.Vector3.up * (body.mass * speed * solverShare));
        }

/// <summary>Deliver OnCollisionStay to 'self', as Unity does each physics step while two colliders keep touching.</summary>
        public static void SendCollisionStay(UnityEngine.Collider self, UnityEngine.Collider other, UnityEngine.Vector3 point,
            UnityEngine.Vector3 normalTowardSelf, UnityEngine.Vector3 relativeVelocity, UnityEngine.Vector3 impulse)
        {
            var collision = new UnityEngine.Collision
            {
                m_Impulse = impulse, m_RelativeVelocity = relativeVelocity, m_Collider = other,
                m_Contacts = new[] { new UnityEngine.ContactPoint { m_Point = point, m_Normal = normalTowardSelf.normalized, m_ThisCollider = self, m_OtherCollider = other } },
            };
            UnityEngine.Rigidbody body = self.attachedRigidbody;
            Messages.SendAll(body != null ? body.gameObject : self.gameObject, "OnCollisionStay", collision);
        }

                public static void SendControllerHit(UnityEngine.CharacterController controller, UnityEngine.Collider hitCollider, UnityEngine.Vector3 point, UnityEngine.Vector3 moveDirection)
        {
            var hit = new UnityEngine.ControllerColliderHit { m_Controller = controller, m_Collider = hitCollider, m_Point = point, m_MoveDirection = moveDirection.normalized, m_Normal = -moveDirection.normalized };
            Messages.SendAll(controller.gameObject, "OnControllerColliderHit", hit);
        }

        /// <summary>Break a joint the way the physics engine does: tell the owner, then remove the joint.</summary>
        public static void BreakJoint(UnityEngine.Joint joint, float force)
        {
            Messages.SendAll(joint.gameObject, "OnJointBreak", force);
            UnityEngine.Object.DestroyNow(joint);
        }
    }
}

namespace UnityEngine
{
    public enum ForceMode { Force = 0, Acceleration = 5, Impulse = 1, VelocityChange = 2 }
    public enum CollisionDetectionMode { Discrete = 0, Continuous = 1, ContinuousDynamic = 2, ContinuousSpeculative = 3 }
    public enum RigidbodyInterpolation { None = 0, Interpolate = 1, Extrapolate = 2 }
    public enum QueryTriggerInteraction { UseGlobal = 0, Ignore = 1, Collide = 2 }
    [Flags] public enum CollisionFlags { None = 0, Sides = 1, Above = 2, Below = 4 }
    public enum PhysicsMaterialCombine { Average = 0, Minimum = 2, Multiply = 1, Maximum = 3 }

    public class PhysicsMaterial : Object
    {
        public PhysicsMaterial() { }
        public PhysicsMaterial(string name) { this.name = name; }
        public float bounciness { get; set; }
        public float dynamicFriction { get; set; } = 0.6f;
        public float staticFriction { get; set; } = 0.6f;
        public PhysicsMaterialCombine frictionCombine { get; set; }
        public PhysicsMaterialCombine bounceCombine { get; set; }
    }

    [System.Flags]
    public enum RigidbodyConstraints { None = 0, FreezeRotationX = 16, FreezeRotationZ = 64 }

    public class Rigidbody : Component
    {
        Vector3 _linearVelocity, _angularVelocity;
        Vector3? _inertiaOverride;
        [NoClone] internal bool _sleeping;
        [NoClone] internal int _wakeCount;
        [NoClone] internal Vector3 _impulseReceived;

        public float mass { get; set; } = 1f;
        public float linearDamping { get; set; }
        public float angularDamping { get; set; } = 0.05f;
        public bool useGravity { get; set; } = true;
        public bool isKinematic { get; set; }
        public RigidbodyInterpolation interpolation { get; set; }
        public CollisionDetectionMode collisionDetectionMode { get; set; }
        public float maxDepenetrationVelocity { get; set; } = 10f;
        public RigidbodyConstraints constraints { get; set; }
        public float maxLinearVelocity { get; set; } = 1e16f;
        [NoClone] float? _maxAngularVelocity, _sleepThreshold;
        /// <summary>Not serialized by Unity: a new or instantiated body starts at Physics.defaultMaxAngularSpeed.</summary>
        public float maxAngularVelocity { get => _maxAngularVelocity ?? Physics.defaultMaxAngularSpeed; set => _maxAngularVelocity = value; }
        public int solverIterations { get; set; } = 6;
        public int solverVelocityIterations { get; set; } = 1;
        /// <summary>Not serialized by Unity: a new or instantiated body starts at Physics.sleepThreshold.</summary>
        public float sleepThreshold { get => _sleepThreshold ?? Physics.sleepThreshold; set => _sleepThreshold = value; }
        public Vector3 centerOfMass { get; set; }
        public Quaternion inertiaTensorRotation { get; set; } = Quaternion.identity;

        public Vector3 linearVelocity
        {
            get => _linearVelocity;
            set { if (isKinematic && value != Vector3.zero) Sim.Warnings.Add($"Setting linear velocity of a kinematic body is not supported. ({name})"); _linearVelocity = value; }
        }
        public Vector3 angularVelocity
        {
            get => _angularVelocity;
            set
            {
                if (isKinematic && value != Vector3.zero) Sim.Warnings.Add($"Setting angular velocity of a kinematic body is not supported. ({name})");
                _angularVelocity = Vector3.ClampMagnitude(value, maxAngularVelocity); // Unity clamps spin to maxAngularVelocity
            }
        }

        public Vector3 position { get => transform.position; set => transform.position = value; }
        public Quaternion rotation { get => transform.rotation; set => transform.rotation = value; }
        public Vector3 worldCenterOfMass => transform.position + transform.rotation * centerOfMass;

        /// <summary>Solid-box inertia from the first collider's size, unless set explicitly.</summary>
        public Vector3 inertiaTensor
        {
            get
            {
                if (_inertiaOverride.HasValue) return _inertiaOverride.Value;
                Vector3 full = new Vector3(0.1f, 0.1f, 0.1f);
                Collider col = GetComponentInChildren<Collider>(true);
                if (col != null) full = col.WorldBox().half * 2f;
                float k = mass / 12f;
                return new Vector3(k * (full.y * full.y + full.z * full.z), k * (full.x * full.x + full.z * full.z), k * (full.x * full.x + full.y * full.y));
            }
            set => _inertiaOverride = value;
        }

        public void AddForce(Vector3 force) => AddForce(force, ForceMode.Force);
        public void AddForce(Vector3 force, ForceMode mode) => AddForceAtPosition(force, worldCenterOfMass, mode);
        public void AddForceAtPosition(Vector3 force, Vector3 position) => AddForceAtPosition(force, position, ForceMode.Force);
        public void AddForceAtPosition(Vector3 force, Vector3 position, ForceMode mode)
        {
            if (isKinematic) return;
            Vector3 impulse = mode == ForceMode.Impulse ? force : mode == ForceMode.Force ? force * Sim.FixedDeltaTime
                : mode == ForceMode.VelocityChange ? force * mass : force * mass * Sim.FixedDeltaTime;
            _impulseReceived += impulse;
            Quaternion toWorld = transform.rotation * inertiaTensorRotation;
            Vector3 localTorque = Quaternion.Inverse(toWorld) * Vector3.Cross(position - worldCenterOfMass, impulse);
            Vector3 inertia = inertiaTensor;
            var localSpin = new Vector3(Safe(localTorque.x, inertia.x), Safe(localTorque.y, inertia.y), Safe(localTorque.z, inertia.z));
            Kick(impulse / mass, toWorld * localSpin);
            _sleeping = false;
        }

        [NoClone] Vector3 _pendingLinear;
        [NoClone] Vector3 _pendingAngular;

        /// <summary>Real PhysX collects forces and impulses and applies them in the next simulation step, so linearVelocity read right
        /// after AddForce still shows the old value (Sim.DeferredImpulses, on by default, does the same here).</summary>
        void Kick(Vector3 deltaLinear, Vector3 deltaAngular)
        {
            if (Sim.DeferredImpulses) { _pendingLinear += deltaLinear; _pendingAngular += deltaAngular; return; }
            _linearVelocity += deltaLinear;
            _angularVelocity = Vector3.ClampMagnitude(_angularVelocity + deltaAngular, maxAngularVelocity);
        }

        /// <summary>The simulation step: what was added since the last one takes effect now.</summary>
        internal void ApplyPending()
        {
            if (_pendingLinear == Vector3.zero && _pendingAngular == Vector3.zero) return;
            _linearVelocity += _pendingLinear;
            _angularVelocity = Vector3.ClampMagnitude(_angularVelocity + _pendingAngular, maxAngularVelocity);
            _pendingLinear = Vector3.zero;
            _pendingAngular = Vector3.zero;
        }
        static float Safe(float a, float b) => b > 1e-9f ? a / b : 0f;

        public void AddTorque(Vector3 torque) => AddTorque(torque, ForceMode.Force);
        public void AddTorque(Vector3 torque, ForceMode mode)
        {
            if (isKinematic) return;
            Vector3 change;
            if (mode == ForceMode.VelocityChange) change = torque;
            else if (mode == ForceMode.Acceleration) change = torque * Sim.FixedDeltaTime;
            else
            {
                Vector3 angularImpulse = mode == ForceMode.Impulse ? torque : torque * Sim.FixedDeltaTime;
                Quaternion toWorld = transform.rotation * inertiaTensorRotation;
                Vector3 local = Quaternion.Inverse(toWorld) * angularImpulse;
                Vector3 inertia = inertiaTensor;
                change = toWorld * new Vector3(Safe(local.x, inertia.x), Safe(local.y, inertia.y), Safe(local.z, inertia.z));
            }
            Kick(Vector3.zero, change);
            _sleeping = false;
        }

        public Vector3 GetPointVelocity(Vector3 worldPoint) => _linearVelocity + Vector3.Cross(_angularVelocity, worldPoint - worldCenterOfMass);
        public bool IsSleeping() => _sleeping;
        public void WakeUp() { _sleeping = false; _wakeCount++; }
        public void Sleep() { _sleeping = true; }
    }

    public class Collider : Component
    {
        public LayerMask excludeLayers { get; set; }
        public bool enabled { get; set; } = true;
        public bool isTrigger { get; set; }
        public PhysicsMaterial sharedMaterial { get; set; }
        [NoClone] bool _hasModifiableContacts;
        /// <summary>Not serialized: whether PhysX hands this collider's contacts to Physics.ContactModifyEvent.</summary>
        public bool hasModifiableContacts { get => _hasModifiableContacts; set => _hasModifiableContacts = value; }
        [NoClone] float? _contactOffset;
        /// <summary>Not serialized by Unity: colliders start at Physics.defaultContactOffset.</summary>
        public float contactOffset { get => _contactOffset ?? Physics.defaultContactOffset; set => _contactOffset = value; }
        public Rigidbody attachedRigidbody => _gameObject.GetComponentInParent<Rigidbody>(true);
        /// <summary>Unity gives an empty box (zero size) for a collider that is disabled or on an inactive GameObject.</summary>
        public Bounds bounds => enabled && _gameObject.activeInHierarchy ? WorldBox().Aabb() : new Bounds(transform.position, Vector3.zero);
        public Vector3 ClosestPoint(Vector3 position) => WorldBox().ClosestPoint(position);

        internal virtual void LocalBox(out Vector3 center, out Vector3 half) { center = Vector3.zero; half = Vector3.one * 0.5f; }

        internal Obb WorldBox()
        {
            LocalBox(out Vector3 center, out Vector3 half);
            Vector3 s = transform.lossyScale;
            return new Obb
            {
                center = transform.TransformPoint(center),
                rotation = transform.rotation,
                half = new Vector3(Math.Abs(s.x) * half.x, Math.Abs(s.y) * half.y, Math.Abs(s.z) * half.z),
            };
        }
    }

    public class BoxCollider : Collider
    {
        public Vector3 center { get; set; }
        public Vector3 size { get; set; } = Vector3.one;
        internal override void LocalBox(out Vector3 c, out Vector3 half) { c = center; half = size * 0.5f; }
    }

    public class SphereCollider : Collider
    {
        public Vector3 center { get; set; }
        public float radius { get; set; } = 0.5f;
        internal override void LocalBox(out Vector3 c, out Vector3 half) { c = center; half = Vector3.one * radius; }
    }

    public class CapsuleCollider : Collider
    {
        public Vector3 center { get; set; }
        public float radius { get; set; } = 0.5f;
        public float height { get; set; } = 2f;
        public int direction { get; set; } = 1;
        internal override void LocalBox(out Vector3 c, out Vector3 half)
        {
            c = center;
            float h = Math.Max(height * 0.5f, radius);
            half = new Vector3(direction == 0 ? h : radius, direction == 1 ? h : radius, direction == 2 ? h : radius);
        }
    }

    public class MeshCollider : Collider
    {
        public Mesh sharedMesh { get; set; }
        public bool convex { get; set; }
        internal override void LocalBox(out Vector3 c, out Vector3 half)
        {
            if (sharedMesh == null) { c = Vector3.zero; half = Vector3.one * 0.5f; return; }
            Bounds b = sharedMesh.bounds;
            c = b.center; half = b.extents;
        }
    }

    public class CharacterController : Collider
    {
        public float height { get; set; } = 2f;
        public float radius { get; set; } = 0.5f;
        public Vector3 center { get; set; }
        public float stepOffset { get; set; } = 0.3f;
        public float slopeLimit { get; set; } = 45f;
        public float skinWidth { get; set; } = 0.08f;
        public bool isGrounded { get; internal set; }
        public Vector3 velocity { get; internal set; }

        /// <summary>No collision sweep here: moves freely, but never below y = 0 (the floor).</summary>
        public CollisionFlags Move(Vector3 motion)
        {
            Vector3 p = transform.position + motion;
            isGrounded = p.y <= 0f;
            if (isGrounded) p.y = 0f;
            transform.position = p;
            velocity = Sim.DeltaTime > 0f ? motion / Sim.DeltaTime : Vector3.zero;
            return isGrounded ? CollisionFlags.Below : CollisionFlags.None;
        }
        internal override void LocalBox(out Vector3 c, out Vector3 half) { c = center; half = new Vector3(radius, Math.Max(height * 0.5f, radius), radius); }
    }

    public partial class ControllerColliderHit
    {
        internal CharacterController m_Controller; internal Collider m_Collider; internal Vector3 m_Point, m_Normal, m_MoveDirection; internal float m_MoveLength;
        public CharacterController controller => m_Controller;
        public Collider collider => m_Collider;
        public Rigidbody rigidbody => m_Collider.attachedRigidbody;
        public GameObject gameObject => m_Collider.gameObject;
        public Transform transform => m_Collider.transform;
        public Vector3 point => m_Point;
        public Vector3 normal => m_Normal;
        public Vector3 moveDirection => m_MoveDirection;
        public float moveLength => m_MoveLength;
    }

    public class Joint : Component
    {
        public Rigidbody connectedBody { get; set; }
        public Vector3 anchor { get; set; }
        public float breakForce { get; set; } = Mathf.Infinity;
        public float breakTorque { get; set; } = Mathf.Infinity;
        public bool enableCollision { get; set; }
    }
    public class FixedJoint : Joint { }

    public struct JointLimits { public float min, max, bounciness, bounceMinVelocity, contactDistance; }

    /// <summary>A hinge: stored, not solved (nothing in the fake integrates joints). The kit's tests read its settings.</summary>
    public class HingeJoint : Joint
    {
        public Vector3 axis { get; set; } = Vector3.right;
        public bool useLimits { get; set; }
        public JointLimits limits { get; set; }
        public bool autoConfigureConnectedAnchor { get; set; } = true;
        public Vector3 connectedAnchor { get; set; }
    }

    public enum ConfigurableJointMotion { Locked = 0, Limited = 1, Free = 2 }

    public struct SoftJointLimit { public float limit, bounciness, contactDistance; }

    /// <summary>
    /// A configurable joint: stored, not solved (nothing in the fake integrates joints; how a jointed thing moves is
    /// checked in Bullet, Tools/PhysicsCheck). Unity's defaults: every motion Free, connected anchor configured automatically.
    /// </summary>
    public class ConfigurableJoint : Joint
    {
        public ConfigurableJointMotion xMotion { get; set; } = ConfigurableJointMotion.Free;
        public ConfigurableJointMotion yMotion { get; set; } = ConfigurableJointMotion.Free;
        public ConfigurableJointMotion zMotion { get; set; } = ConfigurableJointMotion.Free;
        public ConfigurableJointMotion angularXMotion { get; set; } = ConfigurableJointMotion.Free;
        public ConfigurableJointMotion angularYMotion { get; set; } = ConfigurableJointMotion.Free;
        public ConfigurableJointMotion angularZMotion { get; set; } = ConfigurableJointMotion.Free;
        public SoftJointLimit linearLimit { get; set; }
        public bool autoConfigureConnectedAnchor { get; set; } = true;
        public Vector3 connectedAnchor { get; set; }
        public Vector3 axis { get; set; } = Vector3.right;
        public bool configuredInWorldSpace { get; set; }
    }

    public struct ContactPoint
    {
        internal Vector3 m_Point, m_Normal; internal Collider m_ThisCollider, m_OtherCollider;
        public readonly Vector3 point => m_Point;
        public readonly Vector3 normal => m_Normal;
        public readonly Collider thisCollider => m_ThisCollider;
        public readonly Collider otherCollider => m_OtherCollider;
    }

    public partial class Collision
    {
        internal Vector3 m_Impulse, m_RelativeVelocity; internal Collider m_Collider; internal ContactPoint[] m_Contacts = new ContactPoint[0];
        public Vector3 impulse => m_Impulse;
        public Vector3 relativeVelocity => m_RelativeVelocity;
        public Rigidbody rigidbody => m_Collider != null ? m_Collider.attachedRigidbody : null;
        public Collider collider => m_Collider;
        public Transform transform => m_Collider != null ? m_Collider.transform : null;
        public GameObject gameObject => m_Collider != null ? m_Collider.gameObject : null;
        public int contactCount => m_Contacts.Length;
        public ContactPoint GetContact(int index) => m_Contacts[index];
    }

    public struct RaycastHit
    {
        internal Collider m_Collider;
        Vector3 m_Point, m_Normal; float m_Distance;
        public Vector3 point { readonly get => m_Point; set => m_Point = value; }
        public Vector3 normal { readonly get => m_Normal; set => m_Normal = value; }
        public float distance { readonly get => m_Distance; set => m_Distance = value; }
        public readonly Collider collider => m_Collider;
        public readonly Rigidbody rigidbody => m_Collider != null ? m_Collider.attachedRigidbody : null;
        public readonly Transform transform => m_Collider != null ? m_Collider.transform : null;
    }

    public partial class Physics
    {
        /// <summary>Cooks a mesh's collision data ahead of use (Unity 2019.3+). A no-op here: nothing is cooked.</summary>
        [System.Obsolete("BakeMesh(int, bool) is obsolete. Use BakeMesh(EntityId, bool) instead.")]
        public static void BakeMesh(int meshID, bool convex) { BakedMeshes.Add(meshID); }
        public static void BakeMesh(EntityId meshEntityId, bool convex) { BakedMeshes.Add(meshEntityId); }
        /// <summary>Test hook: the meshes baked so far.</summary>
        public static readonly System.Collections.Generic.List<EntityId> BakedMeshes = new System.Collections.Generic.List<EntityId>();

        public const int IgnoreRaycastLayer = 1 << 2;
        public const int DefaultRaycastLayers = ~IgnoreRaycastLayer;
        public const int AllLayers = ~0;
        public static bool reuseCollisionCallbacks { get; set; } = true;
        // Project-wide defaults, at Unity 6's Physics settings values.
        public static float defaultMaxAngularSpeed { get; set; } = 50f;
        public static float bounceThreshold { get; set; } = 2f;
        public static float sleepThreshold { get; set; } = 0.005f;
        public static float defaultContactOffset { get; set; } = 0.01f;
        public static Vector3 gravity { get; set; } = new Vector3(0f, -9.81f, 0f);
        internal static void ResetDefaults()
        {
            defaultMaxAngularSpeed = 50f; bounceThreshold = 2f; sleepThreshold = 0.005f; defaultContactOffset = 0.01f;
            gravity = new Vector3(0f, -9.81f, 0f);
            ClearContactModifyEvents();
        }

        public static void IgnoreLayerCollision(int layer1, int layer2, bool ignore)
        {
            Sim.IgnoredLayerPairs[layer1, layer2] = ignore;
            Sim.IgnoredLayerPairs[layer2, layer1] = ignore;
        }

        static bool Nearest(Vector3 origin, Vector3 direction, float radius, float maxDistance, int layerMask, QueryTriggerInteraction triggers, out RaycastHit hit)
        {
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            hit = default;
            direction = direction.normalized;
            float best = float.MaxValue;
            foreach (Collider col in FakePhysics.ActiveColliders(layerMask, triggers))
            {
                if (!col.WorldBox().Cast(origin, direction, radius, out float distance, out Vector3 normal, out bool inside)) continue;
                if (inside || distance > maxDistance || distance >= best) continue; // single casts ignore what they start inside
                best = distance;
                hit = Contact(col, origin + direction * distance, radius, normal, distance);
            }
            FakePhysics.QueryBytes += System.GC.GetAllocatedBytesForCurrentThread() - before;
            return best < float.MaxValue;
        }

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
            => Nearest(origin, direction, 0f, maxDistance, layerMask, queryTriggerInteraction, out hitInfo);

        public static bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
            => Nearest(ray.origin, ray.direction, 0f, maxDistance, layerMask, queryTriggerInteraction, out hitInfo);

        public static bool SphereCast(Ray ray, float radius, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
            => Nearest(ray.origin, ray.direction, radius, maxDistance, layerMask, queryTriggerInteraction, out hitInfo);

        public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
            => Nearest(origin, direction, radius, maxDistance, layerMask, queryTriggerInteraction, out hitInfo);

        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] results, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            direction = direction.normalized;
            int count = 0;
            foreach (Collider col in FakePhysics.ActiveColliders(layerMask, queryTriggerInteraction))
            {
                if (count >= results.Length) break;
                if (!col.WorldBox().Cast(origin, direction, 0f, out float distance, out Vector3 normal, out bool inside)) continue;
                if (inside || distance > maxDistance) continue; // rays don't report what they start inside
                results[count++] = new RaycastHit { m_Collider = col, distance = distance, normal = normal, point = origin + direction * distance };
            }
            FakePhysics.QueryBytes += System.GC.GetAllocatedBytesForCurrentThread() - before;
            return count;
        }

        public static int SphereCastNonAlloc(Vector3 origin, float radius, Vector3 direction, RaycastHit[] results, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            direction = direction.normalized;
            int count = 0;
            foreach (Collider col in FakePhysics.ActiveColliders(layerMask, queryTriggerInteraction))
            {
                if (count >= results.Length) break;
                if (!col.WorldBox().Cast(origin, direction, radius, out float distance, out Vector3 normal, out bool inside)) continue;
                if (inside)
                {
                    // Unity: overlapping at the start gives distance 0, point (0,0,0), normal opposite to the sweep.
                    results[count++] = new RaycastHit { m_Collider = col, distance = 0f, normal = -direction, point = Vector3.zero };
                    continue;
                }
                if (distance > maxDistance) continue;
                results[count++] = Contact(col, origin + direction * distance, radius, normal, distance);
            }
            FakePhysics.QueryBytes += System.GC.GetAllocatedBytesForCurrentThread() - before;
            return count;
        }

        /// <summary>Contact of a sphere (centre given) with a box: the point on the box nearest the centre, and the direction back to the centre.</summary>
        static RaycastHit Contact(Collider col, Vector3 centre, float radius, Vector3 faceNormal, float distance)
        {
            if (radius <= 0f) return new RaycastHit { m_Collider = col, distance = distance, normal = faceNormal, point = centre };
            Vector3 onBox = col.WorldBox().ClosestPoint(centre);
            Vector3 away = centre - onBox;
            Vector3 normal = away.sqrMagnitude > 1e-10f ? away.normalized : faceNormal;
            return new RaycastHit { m_Collider = col, distance = distance, normal = normal, point = onBox };
        }

        public static int OverlapBoxNonAlloc(Vector3 center, Vector3 halfExtents, Collider[] results, Quaternion orientation, int mask, QueryTriggerInteraction queryTriggerInteraction)
        {
            var area = new Obb { center = center, half = halfExtents, rotation = orientation }.Aabb();
            int count = 0;
            foreach (Collider col in FakePhysics.ActiveColliders(mask, queryTriggerInteraction))
            {
                if (count >= results.Length) break;
                if (area.Intersects(col.bounds)) results[count++] = col;
            }
            return count;
        }
    }
}
