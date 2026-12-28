using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Floating, as pure maths: how much of a body is under the (rippling) surface, the lift that water gives it and the
    /// drag it puts on a body moving through it. A body is sampled as a 3 x 3 x 3 lattice of points, each standing for a
    /// slab `halfHeight` above and below it, so the submerged fraction changes smoothly as the body sinks.
    /// </summary>
    public static class Buoyancy
    {
        public const float WaterDensity = 1000f;  // kg/m³
        public const float Gravity = 9.81f;
        public const float DragCoefficient = 1.0f; // a blunt body
        public const float LinearDrag = 0.1f;      // m/s: the slow part of water's resistance, which settles a bobbing body
        public const float AngularDamping = 3f;    // per second when fully under

        /// <summary>The 27 lattice points of a cube of side `side` about its centre.</summary>
        public static Vector3[] CubePoints(float side)
        {
            var points = new Vector3[27];
            int k = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        points[k++] = new Vector3(x, y, z) * (side / 3f);
            return points;
        }

        /// <summary>Fills `points` with the 27 lattice points of a world-space box; returns the slab half-height.</summary>
        public static float BoxPoints(Bounds box, Vector3[] points)
        {
            Vector3 step = box.size / 3f;
            int k = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        points[k++] = box.center + Vector3.Scale(new Vector3(x, y, z), step);
            return step.y * 0.5f;
        }

        /// <summary>
        /// The fraction (0-1) of the body under water: for each point, how much of its slab lies below the surface,
        /// which is `level` (world y of still water) plus the grid's ripple at that point (grid may be null: still water).
        /// `origin` is the world position of the grid's first node.
        /// </summary>
        public static float Submerged(Vector3[] points, int count, WaveGrid grid, Vector3 origin, float level, float halfHeight = 0f)
        {
            if (count <= 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = points[i];
                float surface = level + (grid != null ? grid.Height(p.x - origin.x, p.z - origin.z) : 0f);
                if (halfHeight <= 0f) sum += p.y < surface ? 1f : 0f;
                else sum += Mathf.Clamp01((surface - (p.y - halfHeight)) / (2f * halfHeight));
            }
            return sum / count;
        }

        /// <summary>Archimedes: the weight of the water the body pushes aside, straight up.</summary>
        public static Vector3 Lift(float volume, float fraction) => Vector3.up * (WaterDensity * Gravity * volume * Mathf.Clamp01(fraction));

        /// <summary>Water resistance on a body moving at `velocity` with `area` m² facing the flow, scaled by how much is under.</summary>
        public static Vector3 Drag(Vector3 velocity, float fraction, float area)
        {
            float speed = velocity.magnitude;
            return -velocity * (0.5f * WaterDensity * area * Mathf.Clamp01(fraction) * (DragCoefficient * speed + 2f * LinearDrag));
        }
    }
}
