using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Friction and bounce per pair of materials (spec §6.13), set on every contact through Unity's contact
    /// modification: glass on concrete, steel on steel, and so on, instead of one value per object. Real bodies register
    /// their colliders and ask PhysX for their contacts; scenery registers through <see cref="ImpactSurface"/> so the
    /// pair can be looked up. A pair with an unregistered side keeps PhysX's own values from the physics materials.
    /// </summary>
    /// <remarks>
    /// Thread rule: the registry (and <see cref="WetPatches"/>) is written only on the main thread, outside
    /// Physics.Simulate: Register and Unregister run from OnEnable and OnDisable, and Enabled is set from game code.
    /// <see cref="Modify"/> only reads it, because PhysX may raise ContactModifyEvent on worker threads, where Unity's API
    /// (even GetInstanceID) can't be called. A Dictionary can be read from several threads while nothing writes to it.
    /// </remarks>
    public static class PairFriction
    {
        struct Entry
        {
            public RealMaterial material;
            public Collider collider;
            public bool dynamic;
        }

        static readonly Dictionary<int, Entry> s_registry = new Dictionary<int, Entry>(1024);
        static bool s_enabled = true;
        static int s_person; // the player's capsule
        static readonly Dictionary<int, float> s_wheels = new Dictionary<int, float>(32); // what rolls on wheels of its own, and the height they stand at
        const float WheelStep = 0.02f; // m: what wheels roll over

        /// <summary>
        /// Per-contact pair values on or off. Off, PhysX stops handing over contacts (that costs CPU with many contacts)
        /// and each real body's physics material still gives its own friction and bounce on concrete.
        /// </summary>
        public static bool Enabled
        {
            get => s_enabled;
            set
            {
                if (s_enabled == value) return;
                s_enabled = value;
                foreach (Entry e in s_registry.Values)
                    if (e.dynamic && e.collider != null) e.collider.hasModifiableContacts = value;
            }
        }

        /// <summary>
        /// Records what <paramref name="collider"/> is made of. A collider on a Rigidbody (a real body) also asks PhysX
        /// for its contacts; static scenery doesn't need to, as the moving body on the other side does.
        /// </summary>
        public static void Register(Collider collider, RealMaterial material)
        {
            if (collider == null) return;
            bool dynamic = collider.GetComponentInParent<Rigidbody>(true) != null;
            s_registry[collider.GetInstanceID()] = new Entry { material = material, collider = collider, dynamic = dynamic };
            if (dynamic) collider.hasModifiableContacts = s_enabled;
        }

        /// <summary>Forgets a collider; safe for one already destroyed.</summary>
        public static void Unregister(Collider collider)
        {
            if (ReferenceEquals(collider, null)) return;
            int id = collider.GetInstanceID();
            if (!s_registry.TryGetValue(id, out Entry e)) return;
            s_registry.Remove(id);
            if (e.dynamic && collider != null) collider.hasModifiableContacts = false;
        }

        /// <summary>
        /// PhysX treats the player's capsule as a wall that can't be moved, so walking a chair into the table drove it in
        /// with any force at all, and it ignores a limit set on those contacts. So the capsule has no contacts in the
        /// physics step: walking still stops against things, and only <see cref="PlayerController"/>'s own limited push
        /// moves them. Call outside Physics.Simulate, like Register.
        /// </summary>
        public static void Person(Collider capsule)
        {
            capsule.hasModifiableContacts = true;
            s_person = capsule.GetInstanceID();
        }

        /// <summary>
        /// A collider that stands for wheels doesn't rub over the floor: whatever drives the machine gives it its grip and
        /// its rolling resistance (<see cref="WheeledWalker"/>). Nor does it catch on the floor's own edges: the gaps between
        /// floorboards, a sheet of paper. Its shape has a flat underside, and a round wheel would roll over those.
        /// Call outside Physics.Simulate, like Register; again when the height it stands at changes.
        /// </summary>
        public static void OnWheels(Collider collider, bool rolls, float standsAt = 0f)
        {
            if (collider == null) return;
            int id = collider.GetInstanceID();
            bool known = s_wheels.ContainsKey(id);
            if (rolls) s_wheels[id] = standsAt; else s_wheels.Remove(id);
            if (rolls == known) return;
            collider.hasModifiableContacts = rolls || (s_enabled && s_registry.TryGetValue(id, out Entry e) && e.dynamic);
        }

        static void Roll(ref ModifiableContactPair pair)
        {
            if (s_wheels.Count == 0 || (!s_wheels.TryGetValue(pair.colliderInstanceID, out float floor) && !s_wheels.TryGetValue(pair.otherColliderInstanceID, out floor))) return;
            int count = pair.contactCount;
            for (int i = 0; i < count; i++)
            {
                float up = pair.GetNormal(i).y;
                bool low = pair.GetPoint(i).y < floor + WheelStep;
                if (Mathf.Abs(up) < 0.7f)
                {
                    if (low) pair.IgnoreContact(i); // the end of a floorboard
                    continue; // against its side it rubs like anything else
                }
                if (low) pair.SetNormal(i, up > 0f ? Vector3.up : Vector3.down); // an edge carries it, and doesn't hold it back
                pair.SetStaticFriction(i, 0f);
                pair.SetDynamicFriction(i, 0f);
            }
        }

        static void DropPerson(ref ModifiableContactPair pair)
        {
            if (s_person == 0 || (pair.colliderInstanceID != s_person && pair.otherColliderInstanceID != s_person)) return;
            int count = pair.contactCount;
            for (int i = 0; i < count; i++) pair.IgnoreContact(i);
        }

        /// <summary>What a registered collider is made of. Reads only: safe from contact modification.</summary>
        public static bool TryGetMaterial(int colliderId, out RealMaterial material)
        {
            if (s_registry.TryGetValue(colliderId, out Entry e))
            {
                material = e.material;
                return true;
            }
            material = RealMaterial.Concrete;
            return false;
        }

        /// <summary>
        /// Sets each contact of a pair to <see cref="MaterialTable.Pair"/>'s friction and bounce, with friction lowered
        /// where a contact is in a wet patch. Leaves the pair alone when either side isn't registered or this is off.
        /// </summary>
        public static void Modify(ref ModifiableContactPair pair)
        {
            if (!s_enabled) return;
            if (!s_registry.TryGetValue(pair.colliderInstanceID, out Entry a)) return;
            if (!s_registry.TryGetValue(pair.otherColliderInstanceID, out Entry b)) return;
            ContactPair values = MaterialTable.Pair(a.material, b.material);
            int count = pair.contactCount;
            for (int i = 0; i < count; i++)
            {
                float wet = WetPatches.FrictionScale(pair.GetPoint(i));
                pair.SetStaticFriction(i, values.staticFriction * wet);
                pair.SetDynamicFriction(i, values.dynamicFriction * wet);
                pair.SetBounciness(i, values.bounce);
            }
        }

        /// <summary>
        /// Listens to both of PhysX's contact events: the normal one and the one for continuous collision, so fast
        /// thrown things get pair values too. Safe to call again.
        /// </summary>
        internal static void Install()
        {
            Physics.ContactModifyEvent -= OnContactModify;
            Physics.ContactModifyEventCCD -= OnContactModify;
            Physics.ContactModifyEvent += OnContactModify;
            Physics.ContactModifyEventCCD += OnContactModify;
        }

        static void OnContactModify(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
        {
            for (int i = 0; i < pairs.Length; i++)
            {
                ModifiableContactPair pair = pairs[i];
                Modify(ref pair);
                Roll(ref pair);
                DropPerson(ref pair);
                pairs[i] = pair; // the contacts live in PhysX's buffer, so this is belt and braces
            }
        }

        // Runs at the start of every Play session, including with domain reload off ("Enter Play Mode Options").
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            s_registry.Clear();
            s_wheels.Clear();
            s_enabled = true;
            s_person = 0;
        }
    }
}
