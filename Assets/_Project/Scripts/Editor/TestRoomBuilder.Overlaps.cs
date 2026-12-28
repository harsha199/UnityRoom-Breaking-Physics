using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Nothing may start the game sunk into something else: PhysX would shove the two apart at once and the room would
    /// jump and break before the player touches it. After placing, every pair of placed things whose colliders overlap
    /// by more than a centimetre is settled here:
    ///  - an upholstered part (a mattress, a sofa's seat) lying in its frame rides the frame (SoftSurface.attachTo: a
    ///    fixed joint, and jointed bodies never collide with each other);
    ///  - anything else: the higher one is lifted out of the lower one.
    /// </summary>
    public static partial class TestRoomBuilder
    {
        const float OverlapTolerance = 0.01f;
        const int OverlapPasses = 4;

        static void ResolveSpawnOverlaps(List<Placed> placed, List<string> problems)
        {
            var items = new List<GameObject>();
            foreach (Placed p in placed) if (p.instance != null && p.instance.GetComponentInChildren<Rigidbody>(true) != null) items.Add(p.instance);

            for (int pass = 0; pass < OverlapPasses; pass++)
            {
                Physics.SyncTransforms();
                bool moved = false;
                for (int i = 0; i < items.Count; i++)
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        float depth = Penetration(items[i], items[j]);
                        if (depth <= OverlapTolerance) continue;
                        if (Attach(items[i], items[j]) || Attach(items[j], items[i])) continue;
                        if (Jointed(items[i], items[j])) continue;
                        GameObject upper = items[i].transform.position.y >= items[j].transform.position.y ? items[i] : items[j];
                        upper.transform.position += Vector3.up * (depth + RestGap);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(upper.transform);
                        moved = true;
                    }
                foreach (GameObject item in items)
                {
                    float sunk = SunkIntoFixed(item);
                    if (sunk <= OverlapTolerance) continue;
                    item.transform.position += Vector3.up * (sunk + RestGap);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
                    moved = true;
                }
                if (!moved) return;
            }
            problems.Add("some things still start overlapping after lifting (they may jump when the game starts)");
        }

        /// <summary>The deepest overlap between two things' solid colliders (0 if they don't touch).</summary>
        static float Penetration(GameObject a, GameObject b)
        {
            float deepest = 0f;
            foreach (Collider ca in a.GetComponentsInChildren<Collider>())
            {
                if (!ca.enabled || ca.isTrigger) continue;
                Bounds ba = ca.bounds;
                foreach (Collider cb in b.GetComponentsInChildren<Collider>())
                {
                    if (!cb.enabled || cb.isTrigger || !ba.Intersects(cb.bounds)) continue;
                    if (Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation,
                                                   cb, cb.transform.position, cb.transform.rotation, out Vector3 _, out float d) && d > deepest)
                        deepest = d;
                }
            }
            return deepest;
        }

        static readonly Collider[] FixedHits = new Collider[32];

        /// <summary>How deep a thing starts in a fixed collider below it (a floor, the gym mat), pushing up; 0 if none.</summary>
        static float SunkIntoFixed(GameObject item)
        {
            float deepest = 0f;
            foreach (Collider c in item.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger) continue;
                Bounds b = c.bounds;
                int n = Physics.OverlapBoxNonAlloc(b.center, b.extents, FixedHits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Collider o = FixedHits[i];
                    if (o.attachedRigidbody != null) continue;
                    if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation,
                                                   o, o.transform.position, o.transform.rotation, out Vector3 dir, out float d)
                        && dir.y > 0.9f && d > deepest)
                        deepest = d;
                }
            }
            return deepest;
        }

        /// <summary>If <paramref name="soft"/> is an upholstered part with no frame yet and <paramref name="frame"/> is breakable, it now rides that frame.</summary>
        static bool Attach(GameObject soft, GameObject frame)
        {
            SoftSurface surface = soft.GetComponentInChildren<SoftSurface>(true);
            Breakable breakable = frame.GetComponentInChildren<Breakable>(true);
            if (surface == null || breakable == null || breakable.GetComponent<Rigidbody>() == null) return false;
            if (surface.attachTo != null) return surface.attachTo == breakable;
            surface.attachTo = breakable;
            PrefabUtility.RecordPrefabInstancePropertyModifications(surface);
            return true;
        }

        /// <summary>Already held together by a joint (the dishwasher's door): jointed bodies don't collide.</summary>
        static bool Jointed(GameObject a, GameObject b)
        {
            DishwasherDoor door = a.GetComponent<DishwasherDoor>();
            if (door != null && door.body != null && door.body.transform.IsChildOf(b.transform)) return true;
            door = b.GetComponent<DishwasherDoor>();
            if (door != null && door.body != null && door.body.transform.IsChildOf(a.transform)) return true;
            foreach (Joint joint in a.GetComponentsInChildren<Joint>(true))
                if (joint.connectedBody != null && joint.connectedBody.transform.IsChildOf(b.transform)) return true;
            foreach (Joint joint in b.GetComponentsInChildren<Joint>(true))
                if (joint.connectedBody != null && joint.connectedBody.transform.IsChildOf(a.transform)) return true;
            return false;
        }
    }
}
