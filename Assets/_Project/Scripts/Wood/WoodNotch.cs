using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The wedge of wood one blow takes out, in the log's space: everything on the inner side of four planes. The first is the
    /// blade's own face, the second is where the wood splits away, the last two are the torn walls past the blade's corners.
    /// </summary>
    public struct WoodNotch
    {
        /// <summary>xyz = the plane's normal, w = its distance: a point is inside when dot(xyz, point) >= w.</summary>
        public Vector4 blade, split, wallA, wallB;
        /// <summary>The middle of the bottom of the notch, and the way the freed wood leaves.</summary>
        public Vector3 bottom, leaves;
        /// <summary>The way over the surface it breaks out.</summary>
        public Vector3 aside;
        /// <summary>The heights it can reach (rows outside are not looked at).</summary>
        public float from, to;
        /// <summary>How rough the torn faces are (m).</summary>
        public float fibre;

        public static Vector4 Plane(Vector3 normal, Vector3 through)
        {
            Vector3 n = normal.normalized;
            return new Vector4(n.x, n.y, n.z, Vector3.Dot(n, through));
        }

        /// <summary>
        /// Along the ray from a ring's centre (x, y, z) outward (dx, dz): where the wood that stays ends, if the notch takes the
        /// surface at 'r'. A hollow under standing wood can't be shown, so up to 'tear' of overhang breaks off with it and a
        /// deeper undercut takes nothing.
        /// </summary>
        public bool Takes(float x, float y, float z, float dx, float dz, float r, float tear, out float stays, out bool torn)
        {
            float low = 0f, high = float.PositiveInfinity;
            torn = false;
            stays = r;
            bool any = Limit(blade, x, y, z, dx, dz, ref low, ref high, out _)
                && Limit(split, x, y, z, dx, dz, ref low, ref high, out bool bySplit) && SetTorn(bySplit, ref torn)
                && Limit(wallA, x, y, z, dx, dz, ref low, ref high, out bool byA) && SetTorn(byA, ref torn)
                && Limit(wallB, x, y, z, dx, dz, ref low, ref high, out bool byB) && SetTorn(byB, ref torn);
            if (!any || low >= r || high < low || high < r - tear) return false;
            stays = low;
            return true;
        }

        static bool SetTorn(bool now, ref bool torn) { torn |= now; return true; }

        static bool Limit(in Vector4 p, float x, float y, float z, float dx, float dz, ref float low, ref float high, out bool raised)
        {
            raised = false;
            float inside = p.x * x + p.y * y + p.z * z - p.w, along = p.x * dx + p.z * dz;
            if (along > 1e-5f)
            {
                float t = -inside / along;
                if (t > low) { low = t; raised = true; }
                return true;
            }
            if (along < -1e-5f) { high = Mathf.Min(high, inside / -along); return high > 0f; }
            return inside >= 0f;
        }
    }
}
