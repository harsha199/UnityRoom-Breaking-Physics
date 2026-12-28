using UnityEngine;

namespace RageRoom
{
    /// <summary>Is something under this thing, under its middle or on both sides of it? A thing that only catches a shelf
    /// with one edge is not standing on it.</summary>
    public static class Resting
    {
        const float Reach = 0.09f, Lift = 0.05f, Out = 0.7f;
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        public static bool OnSomething(Transform thing)
        {
            var colliders = thing.GetComponentsInChildren<Collider>();
            if (colliders.Length == 0) return true;
            Bounds b = colliders[0].bounds;
            foreach (Collider c in colliders) b.Encapsulate(c.bounds);
            if (Under(thing, b, 0f, 0f)) return true;
            bool left = false, right = false, back = false, front = false;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    if ((x == 0 && z == 0) || !Under(thing, b, x * Out, z * Out)) continue;
                    left |= x < 0; right |= x > 0; back |= z < 0; front |= z > 0;
                }
            return left && right && back && front;
        }

        static bool Under(Transform thing, Bounds b, float x, float z)
        {
            var from = new Vector3(b.center.x + x * b.extents.x, b.min.y + Lift, b.center.z + z * b.extents.z);
            int n = Physics.RaycastNonAlloc(from, Vector3.down, Hits, Reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!Hits[i].collider.transform.IsChildOf(thing)) return true;
            return false;
        }
    }
}
