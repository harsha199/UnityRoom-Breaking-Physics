using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>Blade cuts and overstretch tears (spec §6.4). Only a blade's edge cuts; a bat or stone never does.</summary>
    public static class ClothCut
    {
        /// <summary>
        /// Cuts every live, cuttable link whose segment crosses the quad the blade's edge swept this step (its edge before
        /// and now, as two triangles). Fills <paramref name="cutLinks"/>, splits the mesh, rebuilds the pieces and raises
        /// <see cref="ClothSim.Torn"/>. Returns how many links it cut.
        /// </summary>
        public static int Cut(ClothSim sim, Vector3 edgeFromBefore, Vector3 edgeToBefore, Vector3 edgeFromNow, Vector3 edgeToNow, List<int> cutLinks)
        {
            cutLinks.Clear();
            // the tear's length is the span of the points cut: along the edge for a stab or a chop, across the swing
            // for a slash (the edge faces the motion, so the cut runs where the blade travelled)
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            Vector3 sum = Vector3.zero;
            for (int l = 0; l < sim.LinkCount; l++)
            {
                ClothLink k = sim.Links[l];
                if (!k.alive || !k.cuttable) continue;
                Vector3 p = sim.Position[k.a], q = sim.Position[k.b];
                if (!Crosses(p, q, edgeFromBefore, edgeToBefore, edgeToNow, out Vector3 hit) &&
                    !Crosses(p, q, edgeFromBefore, edgeToNow, edgeFromNow, out hit)) continue;
                cutLinks.Add(l);
                lo = Vector3.Min(lo, hit);
                hi = Vector3.Max(hi, hit);
                sum += hit;
            }
            if (cutLinks.Count == 0) return 0;
            for (int i = 0; i < cutLinks.Count; i++) sim.Links[cutLinks[i]].alive = false;
            sim.ApplyCuts(cutLinks, true, sum / cutLinks.Count, (hi - lo).magnitude);
            return cutLinks.Count;
        }

        /// <summary>
        /// Whether the blade's swept quad crosses any live link at all, cuttable or not (a chain the blade can't cut), and
        /// where the first one is crossed. Cuts nothing.
        /// </summary>
        public static bool Sweeps(ClothSim sim, Vector3 edgeFromBefore, Vector3 edgeToBefore, Vector3 edgeFromNow, Vector3 edgeToNow, out Vector3 hit)
        {
            for (int l = 0; l < sim.LinkCount; l++)
            {
                ClothLink k = sim.Links[l];
                if (!k.alive) continue;
                Vector3 p = sim.Position[k.a], q = sim.Position[k.b];
                if (Crosses(p, q, edgeFromBefore, edgeToBefore, edgeToNow, out hit) || Crosses(p, q, edgeFromBefore, edgeToNow, edgeFromNow, out hit))
                    return true;
            }
            hit = Vector3.zero;
            return false;
        }

        /// <summary>
        /// Tears every live, cuttable stretch or shear link longer than tearStretch × rest, except where a shape pushed the
        /// cloth this step (pushing moves cloth, it never tears it). Called by <see cref="ClothSim.Step"/>.
        /// </summary>
        public static int TearOverstretched(ClothSim sim) => sim.TearOverstretchedInternal(0f);

        /// <summary>Möller–Trumbore: does the segment p→q cross triangle (a, b, c), and where.</summary>
        internal static bool Crosses(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c, out Vector3 hit)
        {
            hit = Vector3.zero;
            Vector3 d = q - p, e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float f = 1f / det;
            Vector3 s = p - a;
            float u = f * Vector3.Dot(s, h);
            if (u < 0f || u > 1f) return false;
            Vector3 qv = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(d, qv);
            if (v < 0f || u + v > 1f) return false;
            float t = f * Vector3.Dot(e2, qv);
            if (t < 0f || t > 1f) return false;
            hit = p + d * t;
            return true;
        }
    }
}
