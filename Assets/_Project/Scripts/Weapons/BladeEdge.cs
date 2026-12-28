using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Blade cuts (spec §6.3): whether a hit is the edge leading fast enough, whether the swing has the energy to go
    /// through, and how an edge that can't cut (glass, ceramic) loads the glue: along the blade line. Pure math, no
    /// allocation.
    /// </summary>
    public static class BladeEdge
    {
        /// <summary>Slowest edge speed (m/s, across the blade) that counts as a cut.</summary>
        public const float MinEdgeSpeed = 6f;
        /// <summary>Widest angle (degrees) between the motion and the edge direction that still counts.</summary>
        public const float MaxEdgeAngle = 35f;
        /// <summary>An edge on something it can't cut lands as this many hits along the blade...</summary>
        public const int EdgeHits = 3;
        /// <summary>...each over a contact this small (m).</summary>
        public const float EdgeContactRadius = 0.002f;
        /// <summary>
        /// How far an edge's load reaches (m) at most: a knife-edge contact concentrates the stress along the blade line,
        /// where a blunt hit on glass spreads through the whole item.
        /// </summary>
        public const float EdgeFalloff = 0.03f;

        static readonly float CosMaxEdgeAngle = Mathf.Cos(MaxEdgeAngle * Mathf.Deg2Rad);

        /// <summary>
        /// True when the edge leads: the contact velocity, less its part along the blade, is within
        /// <see cref="MaxEdgeAngle"/> of the edge direction and at least <see cref="MinEdgeSpeed"/>.
        /// </summary>
        public static bool IsEdgeHit(Vector3 edgeDirection, Vector3 bladeAxis, Vector3 contactVelocity, out float edgeSpeed)
        {
            edgeSpeed = 0f;
            float axisLength = bladeAxis.magnitude, edgeLength = edgeDirection.magnitude;
            if (!(axisLength > 1e-6f) || !(edgeLength > 1e-6f)) return false;
            Vector3 axis = bladeAxis / axisLength;
            Vector3 across = contactVelocity - axis * Vector3.Dot(contactVelocity, axis);
            float speed = across.magnitude;
            if (!(speed > 1e-6f)) return false;
            float cos = Vector3.Dot(across / speed, edgeDirection / edgeLength);
            if (cos < CosMaxEdgeAngle || speed < MinEdgeSpeed) return false;
            edgeSpeed = speed;
            return true;
        }

        /// <summary>
        /// The swing's energy E = ½·m_eff·v² against the work to part the section, cutResistance (J/m²) × area (m²).
        /// <paramref name="energyLeft"/> is what's left after cutting (≤ 0 when it doesn't get through).
        /// </summary>
        public static bool CutsThrough(float effectiveMass, float speed, float cutResistance, float sectionArea, out float energyLeft)
        {
            float energy = 0.5f * Mathf.Max(0f, effectiveMass) * speed * speed;
            if (float.IsPositiveInfinity(cutResistance) || float.IsNaN(cutResistance))
            {
                energyLeft = float.NegativeInfinity;
                return false;
            }
            energyLeft = energy - Mathf.Max(0f, cutResistance) * Mathf.Max(0f, sectionArea);
            return energyLeft > 0f;
        }

        /// <summary>
        /// The part of the line through <paramref name="localPoint"/> along <paramref name="localEdge"/> that lies inside
        /// the graph's bounds (item space): a box of the graph's size around the middle of its pieces. When the line
        /// misses the box, both ends are the point.
        /// </summary>
        public static void EdgePoints(BreakGraph graph, Vector3 localPoint, Vector3 localEdge, out Vector3 from, out Vector3 to)
        {
            from = to = localPoint;
            if (graph == null || graph.pieces == null || graph.pieces.Length == 0) return;
            float length = localEdge.magnitude;
            if (!(length > 1e-6f)) return;
            Vector3 d = localEdge / length;

            Vector3 min = graph.pieces[0].centroid, max = min;
            for (int i = 1; i < graph.pieces.Length; i++)
            {
                min = Vector3.Min(min, graph.pieces[i].centroid);
                max = Vector3.Max(max, graph.pieces[i].centroid);
            }
            Vector3 centre = (min + max) * 0.5f, half = graph.size * 0.5f;

            float t0 = float.NegativeInfinity, t1 = float.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                float o = localPoint[axis] - centre[axis], v = d[axis], h = half[axis];
                if (Mathf.Abs(v) < 1e-9f)
                {
                    if (o < -h || o > h) return;
                    continue;
                }
                float a = (-h - o) / v, b = (h - o) / v;
                if (a > b) { float t = a; a = b; b = t; }
                t0 = Mathf.Max(t0, a);
                t1 = Mathf.Min(t1, b);
            }
            if (!(t1 >= t0) || float.IsInfinity(t0) || float.IsInfinity(t1)) return;
            from = localPoint + d * t0;
            to = localPoint + d * t1;
        }

        /// <summary>
        /// An edge on something it can't cut: <see cref="EdgeHits"/> hits of J/3 over <see cref="EdgeContactRadius"/>,
        /// reaching at most <see cref="EdgeFalloff"/>, spread evenly along the part of the edge inside the item, so the glass breaks along the blade line. The
        /// outcome adds up the bonds broken; its kind is the most severe of the three.
        /// </summary>
        public static HitOutcome HitAlongEdge(BondSolver solver, BreakGraph graph, Vector3 localPoint, Vector3 localEdge, float impulse)
        {
            var total = new HitOutcome();
            if (solver == null) return total;
            EdgePoints(graph, localPoint, localEdge, out Vector3 from, out Vector3 to);
            total.groupsBefore = solver.GroupCount;
            float each = impulse / EdgeHits;
            float reach = Mathf.Min(solver.Glue.falloff, EdgeFalloff);
            for (int i = 0; i < EdgeHits; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, (i + 0.5f) / EdgeHits);
                HitOutcome o = solver.ApplyHit(p, each, EdgeContactRadius, -1, reach);
                total.bondsBroken += o.bondsBroken;
                if (o.kind > total.kind) total.kind = o.kind;
            }
            total.groupsAfter = solver.GroupCount;
            return total;
        }
    }
}
