using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Fills a cut face (spec §6.3): an outer loop with any holes, by ear clipping after bridging each hole into the
    /// outer loop. Main thread only; reuses its scratch lists, so it allocates nothing once warm.
    /// </summary>
    public static class CapTriangulator
    {
        static readonly List<Vector2> s_points = new List<Vector2>(256);
        static readonly List<int> s_poly = new List<int>(256), s_scratch = new List<int>(256);
        static readonly List<int> s_prev = new List<int>(256), s_next = new List<int>(256);
        static readonly List<int> s_holeStart = new List<int>(8), s_holeCount = new List<int>(8), s_holeOrder = new List<int>(8);
        static float s_eps;

        /// <summary>
        /// <paramref name="loops"/>[0] is the outer loop, the rest are holes inside it (either winding). Writes triangles
        /// as indices into all the loops' points in order (loop 0's first, then loop 1's...), counter-clockwise.
        /// False if it can't (a broken loop); <paramref name="triangles"/> is then left empty.
        /// </summary>
        public static bool Triangulate(List<List<Vector2>> loops, List<int> triangles)
        {
            triangles.Clear();
            if (loops == null || loops.Count == 0 || loops[0].Count < 3) return false;

            s_points.Clear();
            for (int l = 0; l < loops.Count; l++) s_points.AddRange(loops[l]);
            Vector2 min = s_points[0], max = s_points[0];
            for (int i = 1; i < s_points.Count; i++) { min = Vector2.Min(min, s_points[i]); max = Vector2.Max(max, s_points[i]); }
            float size = Mathf.Max(max.x - min.x, max.y - min.y);
            if (!(size > 0f)) return false;
            s_eps = size * size * 1e-9f;

            // The outer loop, counter-clockwise.
            s_poly.Clear();
            int count0 = loops[0].Count;
            bool ccw = Area(0, count0) > 0f;
            for (int i = 0; i < count0; i++) s_poly.Add(ccw ? i : count0 - 1 - i);

            // Holes, clockwise, rightmost first.
            s_holeStart.Clear(); s_holeCount.Clear(); s_holeOrder.Clear();
            for (int l = 1, start = count0; l < loops.Count; start += loops[l].Count, l++)
            {
                if (loops[l].Count < 3) continue;
                s_holeStart.Add(start);
                s_holeCount.Add(loops[l].Count);
                s_holeOrder.Add(s_holeStart.Count - 1);
            }
            s_holeOrder.Sort((a, b) => MaxX(b).CompareTo(MaxX(a)));
            for (int h = 0; h < s_holeOrder.Count; h++)
                if (!Bridge(s_holeOrder[h], h)) return false;

            return Clip(triangles);
        }

        static float Area(int start, int count)
        {
            float a = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = s_points[start + i], q = s_points[start + (i + 1) % count];
                a += p.x * q.y - q.x * p.y;
            }
            return a * 0.5f;
        }

        static float MaxX(int hole)
        {
            float m = float.NegativeInfinity;
            for (int i = 0; i < s_holeCount[hole]; i++) m = Mathf.Max(m, s_points[s_holeStart[hole] + i].x);
            return m;
        }

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        static bool Same(Vector2 a, Vector2 b) => (a - b).sqrMagnitude <= s_eps * 1e-3f;

        /// <summary>True when segments ab and cd cross at a point that isn't an end they share.</summary>
        static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            if (Same(a, c) || Same(a, d) || Same(b, c) || Same(b, d)) return false;
            float d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
            return ((d1 > s_eps && d2 < -s_eps) || (d1 < -s_eps && d2 > s_eps)) && ((d3 > s_eps && d4 < -s_eps) || (d3 < -s_eps && d4 > s_eps));
        }

        /// <summary>Splices hole <paramref name="hole"/> into the outer polygon through its rightmost point.</summary>
        static bool Bridge(int hole, int order)
        {
            int start = s_holeStart[hole], count = s_holeCount[hole];
            bool holeCcw = Area(start, count) > 0f;
            int m = 0;
            for (int i = 1; i < count; i++) if (s_points[start + i].x > s_points[start + m].x) m = i;
            Vector2 pm = s_points[start + m];

            int best = -1;
            float bestDistance = float.PositiveInfinity;
            for (int k = 0; k < s_poly.Count; k++)
            {
                Vector2 pk = s_points[s_poly[k]];
                float d = (pk - pm).sqrMagnitude;
                if (d >= bestDistance || !Visible(pm, pk, order)) continue;
                best = k;
                bestDistance = d;
            }
            if (best < 0) return false;

            // poly[..best], then the hole from m round to m (clockwise), then poly[best] again and the rest.
            s_scratch.Clear();
            for (int k = 0; k <= best; k++) s_scratch.Add(s_poly[k]);
            for (int i = 0; i <= count; i++)
            {
                int step = holeCcw ? -i : i; // walk it clockwise
                s_scratch.Add(start + ((m + step) % count + count) % count);
            }
            for (int k = best; k < s_poly.Count; k++) s_scratch.Add(s_poly[k]);
            s_poly.Clear();
            s_poly.AddRange(s_scratch);
            return true;
        }

        /// <summary>The bridge pm–pk crosses no edge of the polygon so far nor of any hole still to come.</summary>
        static bool Visible(Vector2 pm, Vector2 pk, int order)
        {
            for (int k = 0; k < s_poly.Count; k++)
                if (Crosses(pm, pk, s_points[s_poly[k]], s_points[s_poly[(k + 1) % s_poly.Count]])) return false;
            for (int h = order; h < s_holeOrder.Count; h++)
            {
                int start = s_holeStart[s_holeOrder[h]], count = s_holeCount[s_holeOrder[h]];
                for (int i = 0; i < count; i++)
                    if (Crosses(pm, pk, s_points[start + i], s_points[start + (i + 1) % count])) return false;
            }
            return true;
        }

        /// <summary>Ear clipping over s_poly (counter-clockwise, holes bridged in).</summary>
        static bool Clip(List<int> triangles)
        {
            int n = s_poly.Count;
            s_prev.Clear(); s_next.Clear();
            for (int i = 0; i < n; i++) { s_prev.Add((i + n - 1) % n); s_next.Add((i + 1) % n); }

            int left = n, cursor = 0, sinceEar = 0;
            bool allowFlat = false;
            while (left > 3)
            {
                if (IsEar(cursor, allowFlat))
                {
                    int a = s_prev[cursor], c = s_next[cursor];
                    triangles.Add(s_poly[a]); triangles.Add(s_poly[cursor]); triangles.Add(s_poly[c]);
                    s_next[a] = c; s_prev[c] = a;
                    left--;
                    cursor = c;
                    sinceEar = 0;
                    allowFlat = false;
                    continue;
                }
                cursor = s_next[cursor];
                if (++sinceEar > left)
                {
                    if (allowFlat) { triangles.Clear(); return false; }
                    allowFlat = true; // only flat (collinear) corners are left to clip
                    sinceEar = 0;
                }
            }
            int x = s_prev[cursor], z = s_next[cursor];
            triangles.Add(s_poly[x]); triangles.Add(s_poly[cursor]); triangles.Add(s_poly[z]);
            return true;
        }

        static bool IsEar(int i, bool allowFlat)
        {
            int ia = s_prev[i], ic = s_next[i];
            Vector2 a = s_points[s_poly[ia]], b = s_points[s_poly[i]], c = s_points[s_poly[ic]];
            float turn = Cross(a, b, c);
            if (allowFlat ? turn < -s_eps : turn <= s_eps) return false;

            // No other corner that could poke in (a reflex or flat one) may lie in or on the triangle.
            for (int j = s_next[ic]; j != ia; j = s_next[j])
            {
                Vector2 p = s_points[s_poly[j]];
                if (Same(p, a) || Same(p, b) || Same(p, c)) continue;
                if (Cross(s_points[s_poly[s_prev[j]]], p, s_points[s_poly[s_next[j]]]) > s_eps) continue; // convex: can't be inside
                if (Cross(a, b, p) >= -s_eps && Cross(b, c, p) >= -s_eps && Cross(c, a, p) >= -s_eps) return false;
            }
            return true;
        }
    }
}
