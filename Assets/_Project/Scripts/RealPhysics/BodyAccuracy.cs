using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Per-body accuracy settings (spec §6.13). Unity doesn't save these with a prefab, so they're applied at runtime,
    /// when a body is set up or taken from a pool.
    /// </summary>
    public static class BodyAccuracy
    {
        /// <summary>Items smaller than this lie flat with a 5 mm contact offset instead of hovering.</summary>
        public const float SmallItemSize = 0.3f;

        /// <summary>The contact offset for small items, metres.</summary>
        public const float SmallContactOffset = 0.005f;

        /// <summary>Fastest the solver may push two overlapping bodies apart, m/s.</summary>
        public const float MaxPushApart = 1.5f;

        /// <summary>Nothing in the room goes faster (m/s). A bat sends shards off at up to 39; a splinter with next to no
        /// mass could otherwise be flung fast enough to wreck the whole room.</summary>
        public const float MaxSpeed = 40f;

        public static void Apply(Rigidbody body, BodyClass bodyClass)
        {
            if (body == null) return;
            switch (bodyClass)
            {
                case BodyClass.Stacked:
                    body.solverIterations = 12;
                    body.solverVelocityIterations = 4;
                    break;
                case BodyClass.SmallDebris:
                    body.solverIterations = 4;
                    body.solverVelocityIterations = 1;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    break;
                default:
                    body.solverIterations = 8;
                    body.solverVelocityIterations = 2;
                    break;
            }
            // Unity caps spin far lower by default, so shards and stones would turn unnaturally slowly.
            // Two things found inside each other (a book set stood in its shelf) are eased apart. Unity's own 10 m/s
            // throws them across the room, and it saves no other value with the scene.
            body.maxDepenetrationVelocity = MaxPushApart;
            body.maxLinearVelocity = MaxSpeed;
            body.maxAngularVelocity = WorldPhysicsSettings.MaxAngularSpeed;
            body.sleepThreshold = WorldPhysicsSettings.SleepThreshold;
        }

        /// <summary>Gives a small item's collider a 5 mm contact offset; larger items keep the project default.</summary>
        public static void ApplyContactOffset(Collider collider, float objectSize)
        {
            if (collider == null) return;
            if (objectSize < SmallItemSize) collider.contactOffset = SmallContactOffset;
        }
    }
}
