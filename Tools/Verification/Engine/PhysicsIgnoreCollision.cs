namespace UnityEngine
{
    public partial class Physics
    {
        /// <summary>Stand-in for Unity's per-pair ignore (DishwasherDoor). The simulator has no such pairs: a no-op.</summary>
        public static void IgnoreCollision(Collider collider1, Collider collider2, bool ignore = true) { }

        /// <summary>
        /// Stand-in for Unity's penetration query (the room builder's spawn-overlap pass). The simulator reports no
        /// penetration, so editor code that lifts overlapping items leaves them where the layout put them.
        /// </summary>
        public static bool ComputePenetration(Collider colliderA, Vector3 positionA, Quaternion rotationA,
            Collider colliderB, Vector3 positionB, Quaternion rotationB, out Vector3 direction, out float distance)
        {
            direction = Vector3.zero;
            distance = 0f;
            return false;
        }
    }
}
