using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>One thrown thing of the <see cref="ThrowablePool"/>.</summary>
    [DisallowMultipleComponent]
    public sealed class Throwable : MonoBehaviour
    {
        public WeaponDef Def { get; internal set; }
        public int Variant { get; internal set; }
        public Rigidbody Body { get; internal set; }
        public Collider[] Colliders { get; internal set; }
        /// <summary>Smallest half-size of its collision (m): how far it can travel in one step before it could skip over a thin pane.</summary>
        public float Radius { get; internal set; }
        /// <summary>The n-th thing the pool has thrown, counting from 1.</summary>
        public int Order { get; internal set; }
        public float ThrownAt { get; internal set; }

        /// <summary>The model's name ("stone_b", "football").</summary>
        public string ModelId => name.EndsWith("(Clone)") ? name.Substring(0, name.Length - 7) : name;
    }

    /// <summary>
    /// Every thing in the world that you threw (spec §6.7), made once and reused: 2 x the pouch of each weapon, so nothing is
    /// created while you play. A thrown thing flies as a real body; the pool keeps it from skipping over a thin pane, picks
    /// it back up when you walk near it once it is at rest, and when there are too many lying about sends the oldest back
    /// to the pouch.
    /// </summary>
    [AddComponentMenu("Rage Room/Throwable Pool")]
    [DisallowMultipleComponent]
    public class ThrowablePool : MonoBehaviour
    {
        [Tooltip("Whoever picks things up: the player. Leave empty to turn pick-up off.")]
        public Transform collector;

        [Tooltip("Walk this near to a thing at rest and you take it back (m).")]
        [Min(0.1f)] public float pickupRadius = ThrowPhysics.PickupRadius;

        [Tooltip("A thing can't be picked up this soon after it was thrown (s): you don't catch your own throw.")]
        [Min(0f)] public float pickupDelay = 0.5f;

        [Tooltip("Faster than this (m/s) it is still flying or rolling, and can't be picked up.")]
        [Min(0f)] public float pickupMaxSpeed = 3f;

        /// <summary>Above this speed (m/s) a thrown thing uses continuous dynamic detection; below it, the cheaper speculative mode.</summary>
        public const float FastSpeed = 2f;

        /// <summary>Asked before a thing is picked up: false while the pouch for it is full.</summary>
        public Func<WeaponDef, bool> canTake;

        /// <summary>Raised when a thing goes back to the pouch (picked up, or the oldest sent back).</summary>
        public event Action<WeaponDef> Returned;

        sealed class Set
        {
            public List<Throwable>[] free;
            public readonly List<Throwable> live = new List<Throwable>(); // oldest first
            public int rotation;
            public int cap;
        }

        readonly Dictionary<WeaponDef, Set> _sets = new Dictionary<WeaponDef, Set>();
        readonly RaycastHit[] _hits = new RaycastHit[8];
        int _order;

        static GameObject[] Models(WeaponDef def) => def.variants != null && def.variants.Length > 0 ? def.variants : new[] { def.prefab };

        /// <summary>Make every thing this weapon can have in the world, ready to throw. Does nothing the second time.</summary>
        public void Warm(WeaponDef def)
        {
            if (def == null || _sets.ContainsKey(def)) return;
            GameObject[] models = Models(def);
            var set = new Set { cap = ThrowPhysics.WorldCap(def.id, def.kind), free = new List<Throwable>[models.Length] };
            _sets[def] = set;
            // Stones are picked at random from their shapes, so each shape gets its share; the balls are chosen by the player,
            // so each ball model has enough for the whole cap.
            int each = ThrowPhysics.PicksShapeAtRandom(def.id) ? Mathf.CeilToInt(set.cap / (float)models.Length) : set.cap;
            for (int v = 0; v < models.Length; v++)
            {
                set.free[v] = new List<Throwable>(each);
                if (models[v] == null) continue;
                for (int i = 0; i < each; i++) set.free[v].Add(Make(def, v, models[v]));
            }
        }

        Throwable Make(WeaponDef def, int variant, GameObject model)
        {
            GameObject item = Instantiate(model, transform);
            item.SetActive(false);
            // Not '?? AddComponent': in the Editor a GetComponent that finds nothing returns a fake null, which '??' keeps.
            if (!item.TryGetComponent(out Throwable t)) t = item.AddComponent<Throwable>();
            t.Def = def;
            t.Variant = variant;
            t.Body = item.GetComponent<Rigidbody>();
            t.Colliders = item.GetComponentsInChildren<Collider>(true);
            float radius = float.MaxValue;
            for (int i = 0; i < t.Colliders.Length; i++)
            {
                radius = Mathf.Min(radius, SmallestHalfSize(t.Colliders[i]));
            }
            t.Radius = radius == float.MaxValue ? 0.05f : Mathf.Max(radius, 0.01f);
            return t;
        }

        /// <summary>
        /// The smallest half-size of a collider's shape (m), read from the shape itself: Unity gives an empty Collider.bounds for a
        /// collider on an inactive GameObject, and the pool keeps everything inactive until it is thrown.
        /// </summary>
        internal static float SmallestHalfSize(Collider c)
        {
            Vector3 s = c.transform.lossyScale;
            s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            float largest = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            switch (c)
            {
                case SphereCollider sphere: return sphere.radius * largest;
                case CapsuleCollider capsule: return capsule.radius * largest;
                case BoxCollider box:
                    Vector3 b = Vector3.Scale(box.size, s) * 0.5f;
                    return Mathf.Min(b.x, Mathf.Min(b.y, b.z));
                case MeshCollider mc when mc.sharedMesh != null:
                    Vector3 m = Vector3.Scale(mc.sharedMesh.bounds.extents, s);
                    return Mathf.Min(m.x, Mathf.Min(m.y, m.z));
                default: return 0.05f;
            }
        }

        /// <summary>Every enabled pool: cloth reads their thrown things each tick (ClothWorld).</summary>
        internal static readonly List<ThrowablePool> s_enabled = new List<ThrowablePool>();

        void OnEnable() { if (!s_enabled.Contains(this)) s_enabled.Add(this); }
        void OnDisable() { s_enabled.Remove(this); }

        /// <summary>Send every thing that is out in the world back to the pouch (Reset room).</summary>
        public void ReturnAll()
        {
            foreach (Set set in _sets.Values)
                for (int i = set.live.Count - 1; i >= 0; i--) Recycle(set, set.live[i]);
        }

        /// <summary>Adds the thrown things out in the world (active, with a moving body) to <paramref name="into"/>.</summary>
        public void InFlight(List<Throwable> into)
        {
            if (into == null) return;
            foreach (Set set in _sets.Values)
                for (int i = 0; i < set.live.Count; i++)
                {
                    Throwable t = set.live[i];
                    if (t != null && t.gameObject.activeInHierarchy && t.Body != null && !t.Body.isKinematic) into.Add(t);
                }
        }

        /// <summary>How many of this weapon are lying in the world.</summary>
        public int InWorld(WeaponDef def) => def != null && _sets.TryGetValue(def, out Set set) ? set.live.Count : 0;

        /// <summary>Throw one: it appears at 'at' with this velocity (m/s) and spin (rad/s). A random shape for stones.</summary>
        public Rigidbody Spawn(WeaponDef def, Vector3 at, Vector3 velocity, Vector3 spin) => Spawn(def, -1, at, velocity, spin);

        /// <summary>As above, of a chosen model (an index into the weapon's variants).</summary>
        public Rigidbody Spawn(WeaponDef def, int variant, Vector3 at, Vector3 velocity, Vector3 spin)
        {
            Warm(def); // normally done up front; this only builds if nobody did
            Set set = _sets[def];
            while (set.live.Count >= set.cap) Recycle(set, set.live[0]);

            int shapes = set.free.Length;
            int wanted = variant >= 0 ? variant % shapes : set.rotation++ % shapes;
            Throwable t = TakeFree(set, wanted);
            if (t == null) return null;

            t.Order = ++_order;
            t.ThrownAt = Time.time;
            Rigidbody body = t.Body;
            Transform tr = t.transform;
            tr.SetPositionAndRotation(at, Quaternion.Euler(UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f)));
            t.gameObject.SetActive(true);
            if (body != null)
            {
                body.maxAngularVelocity = Mathf.Max(Mathf.Max(body.maxAngularVelocity, spin.magnitude * 1.05f), 30f); // a rolled ball spins at 70 rad/s; Unity's default limit is 7
                body.linearVelocity = velocity;
                body.angularVelocity = spin;
                body.collisionDetectionMode = ModeFor(velocity.magnitude);
                body.WakeUp();
            }
            set.live.Add(t);
            return body;
        }

        static Throwable TakeFree(Set set, int wanted)
        {
            for (int k = 0; k < set.free.Length; k++)
            {
                List<Throwable> list = set.free[(wanted + k) % set.free.Length];
                if (list.Count == 0) continue;
                Throwable t = list[list.Count - 1];
                list.RemoveAt(list.Count - 1);
                return t;
            }
            return null;
        }

        /// <summary>Take a thing out of the world and back into the pool, and tell the pouch.</summary>
        public void Return(Throwable t)
        {
            if (t == null || t.Def == null || !_sets.TryGetValue(t.Def, out Set set) || !set.live.Contains(t)) return;
            Recycle(set, t);
        }

        void Recycle(Set set, Throwable t)
        {
            set.live.Remove(t);
            t.gameObject.SetActive(false);
            set.free[t.Variant].Add(t);
            Returned?.Invoke(t.Def);
        }

        static CollisionDetectionMode ModeFor(float speed) => speed > FastSpeed ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.ContinuousSpeculative;

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            foreach (Set set in _sets.Values)
                for (int i = 0; i < set.live.Count; i++)
                {
                    Throwable t = set.live[i];
                    Rigidbody body = t.Body;
                    if (body == null) continue;
                    Vector3 velocity = body.linearVelocity;
                    float speed = velocity.magnitude;
                    CollisionDetectionMode mode = ModeFor(speed);
                    if (body.collisionDetectionMode != mode) body.collisionDetectionMode = mode;
                    if (speed * dt > t.Radius) KeepFromSkipping(t, velocity / speed, speed * dt);
                }
        }

        /// <summary>
        /// A step at 24 m/s is 0.4 m, more than the thickness of a pane of glass, and a pane that is itself a moving body is
        /// not always swept by the physics engine. So a fast thing is swept ahead for the step; if something is in the way it
        /// is put against it, moving at full speed, so the engine resolves the hit in this step instead of after the pane.
        /// </summary>
        void KeepFromSkipping(Throwable t, Vector3 direction, float distance)
        {
            Vector3 centre = t.Colliders.Length > 0 ? t.Colliders[0].bounds.center : t.transform.position;
            int mask = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask;
            int count = Physics.SphereCastNonAlloc(centre, t.Radius, direction, _hits, distance, mask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int k = 0; k < count; k++)
            {
                Collider c = _hits[k].collider;
                if (c == null || c.attachedRigidbody == t.Body) continue;
                if (c.attachedRigidbody != null && c.attachedRigidbody.GetComponent<Throwable>() != null) continue; // stones may touch each other
                if (_hits[k].distance < nearest) nearest = _hits[k].distance;
            }
            if (nearest > 0.002f && nearest < distance) t.Body.position += direction * (nearest - 0.001f);
        }

        void Update()
        {
            if (collector == null) return;
            Vector3 at = collector.position;
            float now = Time.time;
            foreach (Set set in _sets.Values)
                for (int i = set.live.Count - 1; i >= 0; i--)
                {
                    Throwable t = set.live[i];
                    if (now - t.ThrownAt < pickupDelay) continue;
                    if (t.Body != null && t.Body.linearVelocity.magnitude > pickupMaxSpeed) continue;
                    Vector3 offset = t.transform.position - at;
                    if (Mathf.Abs(offset.y) > 2f || new Vector2(offset.x, offset.z).magnitude > pickupRadius) continue;
                    if (canTake != null && !canTake(t.Def)) continue;
                    Recycle(set, t);
                }
        }
    }
}
