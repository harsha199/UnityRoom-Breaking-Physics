using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Cuts a closed mesh in two along a plane and caps both cut faces (spec §6.3). It refuses, leaving the source as it
    /// was, when the mesh isn't closed, a cut loop doesn't close, or one side would be a sliver. Main thread only; it
    /// reuses its scratch, so once warm a cut allocates nothing.
    /// </summary>
    public static class MeshSlicer
    {
        /// <summary>A side holding less than this share of the volume is a sliver: the cut is refused.</summary>
        public const float MinVolumeShare = 0.02f;

        /// <summary>How a refusal for a sliver (or a plane that misses the mesh) starts: the mesh is fine, the plane only grazes it.</summary>
        public const string SliverReason = "the cut would leave a sliver";

        /// <summary>True when <paramref name="reason"/> is a sliver refusal: the plane only grazes the mesh, nothing is wrong with it.</summary>
        public static bool IsSliver(string reason) => reason != null && reason.StartsWith(SliverReason, System.StringComparison.Ordinal);
        const float Epsilon = 1e-6f;   // a vertex this close to the plane lies on it
        const float WeldStep = 1e-5f;  // positions this close are the same point

        struct QKey : IEquatable<QKey>
        {
            public int x, y, z;
            public QKey(Vector3 p)
            {
                x = Mathf.RoundToInt(p.x / WeldStep);
                y = Mathf.RoundToInt(p.y / WeldStep);
                z = Mathf.RoundToInt(p.z / WeldStep);
            }
            public bool Equals(QKey o) => x == o.x && y == o.y && z == o.z;
            public override bool Equals(object o) => o is QKey k && Equals(k);
            public override int GetHashCode() => unchecked((x * 73856093) ^ (y * 19349663) ^ (z * 83492791));
        }

        static long Key(int a, int b) => ((long)a << 32) | (uint)b;
        static long Undirected(int a, int b) => a < b ? Key(a, b) : Key(b, a);

        // Welding and edge counting.
        static readonly Dictionary<QKey, int> s_weld = new Dictionary<QKey, int>(1024);
        static readonly List<int> s_weldId = new List<int>(1024);
        static readonly Dictionary<long, int> s_edgeUses = new Dictionary<long, int>(4096);

        // Per source vertex: distance, side, and its index in each output.
        static readonly List<float> s_distance = new List<float>(1024);
        static readonly List<int> s_side = new List<int>(1024);
        static readonly List<int> s_mapAbove = new List<int>(1024), s_mapBelow = new List<int>(1024);

        // Points where an edge crosses the plane, shared by both sides, keyed by the edge.
        static readonly Dictionary<long, int> s_cutSlot = new Dictionary<long, int>(512);
        static readonly List<Vector3> s_cutPosition = new List<Vector3>(512), s_cutNormal = new List<Vector3>(512);
        static readonly List<Vector2> s_cutUv = new List<Vector2>(512);
        static readonly List<int> s_cutAbove = new List<int>(512), s_cutBelow = new List<int>(512);

        // The cut's edges (welded point ids), as directed segments; reversed pairs cancel.
        static readonly Dictionary<QKey, int> s_pointId = new Dictionary<QKey, int>(512);
        static readonly List<Vector3> s_point = new List<Vector3>(512);
        static readonly Dictionary<long, int> s_segments = new Dictionary<long, int>(512);
        static readonly Dictionary<int, int> s_nextPoint = new Dictionary<int, int>(512);
        static readonly List<int> s_starts = new List<int>(64);

        // Loops: flattened point ids, with start and length per loop.
        static readonly List<int> s_loopIds = new List<int>(512), s_loopStart = new List<int>(16), s_loopLength = new List<int>(16);
        static readonly List<float> s_loopArea = new List<float>(16);
        static readonly List<int> s_loopOwner = new List<int>(16);
        static readonly List<List<Vector2>> s_triLoops = new List<List<Vector2>>(8);
        static readonly List<Vector3> s_capPositions = new List<Vector3>(512);
        static readonly List<int> s_capTriangles = new List<int>(1024);

        // A clipped triangle: codes ≥ 0 are source vertices, < 0 are cut slots (−1 − slot).
        static readonly int[] s_polyAbove = new int[4], s_polyBelow = new int[4];

        /// <summary>True when every welded edge is shared by exactly two triangles (no holes, no fins).</summary>
        public static bool IsClosed(SliceMesh mesh)
        {
            if (mesh == null || mesh.TriangleCount == 0) return false;
            WeldSource(mesh);
            s_edgeUses.Clear();
            for (int s = 0; s < mesh.submeshes.Count; s++)
            {
                List<int> t = mesh.submeshes[s];
                for (int i = 0; i + 2 < t.Count; i += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = s_weldId[t[i + e]], b = s_weldId[t[i + (e + 1) % 3]];
                        if (a == b) continue;
                        long k = Undirected(a, b);
                        s_edgeUses.TryGetValue(k, out int uses);
                        s_edgeUses[k] = uses + 1;
                    }
            }
            foreach (KeyValuePair<long, int> kv in s_edgeUses) if (kv.Value != 2) return false;
            return true;
        }

        static void WeldSource(SliceMesh mesh)
        {
            s_weld.Clear();
            s_weldId.Clear();
            for (int i = 0; i < mesh.positions.Count; i++)
            {
                var k = new QKey(mesh.positions[i]);
                if (!s_weld.TryGetValue(k, out int id)) { id = s_weld.Count; s_weld.Add(k, id); }
                s_weldId.Add(id);
            }
        }

        /// <summary>The area (m²) of the cross-section the plane cuts through the mesh.</summary>
        public static float SectionArea(SliceMesh mesh, Vector3 planePoint, Vector3 planeNormal)
        {
            if (mesh == null || !(planeNormal.sqrMagnitude > 1e-12f)) return 0f;
            Vector3 n = planeNormal.normalized;
            Cut(mesh, planePoint, n, -1, null, null);
            Basis(n, out Vector3 u, out Vector3 v);
            double area = 0;
            foreach (KeyValuePair<long, int> kv in s_segments)
            {
                Vector3 p = s_point[(int)(kv.Key >> 32)], q = s_point[(int)(kv.Key & 0xffffffffL)];
                double px = Vector3.Dot(p, u), py = Vector3.Dot(p, v), qx = Vector3.Dot(q, u), qy = Vector3.Dot(q, v);
                area += px * qy - qx * py;
            }
            return (float)Math.Abs(area * 0.5);
        }

        /// <summary>
        /// Cuts <paramref name="source"/> along the plane into <paramref name="above"/> (the side the normal points to) and
        /// <paramref name="below"/>, each closed with a cap in submesh <paramref name="capSubmesh"/>: normals facing out of
        /// its half, UVs measured across the cut face in tiles of <paramref name="capUvTile"/> metres. On refusal both
        /// outputs are empty, <paramref name="reason"/> says why, and the source is untouched.
        /// </summary>
        public static bool Slice(SliceMesh source, Vector3 planePoint, Vector3 planeNormal, int capSubmesh, float capUvTile,
            SliceMesh above, SliceMesh below, out string reason)
        {
            reason = null;
            above.Clear();
            below.Clear();
            if (source == null || !(planeNormal.sqrMagnitude > 1e-12f) || capSubmesh < 0) { reason = "no cut plane"; return false; }
            if (!IsClosed(source)) { reason = "the mesh is not closed (an edge isn't shared by exactly two triangles)"; return false; }
            Vector3 n = planeNormal.normalized;
            int submeshes = Mathf.Max(source.submeshes.Count, capSubmesh + 1);
            above.EnsureSubmeshes(submeshes);
            below.EnsureSubmeshes(submeshes);

            Cut(source, planePoint, n, capSubmesh, above, below);

            if (!Loops(out reason) || !Caps(n, capSubmesh, Mathf.Max(1e-4f, capUvTile), above, below, out reason))
            {
                above.Clear(); below.Clear();
                return false;
            }

            float whole = Mathf.Abs(source.Volume()), up = above.Volume(), down = below.Volume();
            if (!(up >= MinVolumeShare * whole) || !(down >= MinVolumeShare * whole))
            {
                reason = $"{SliverReason} ({100f * Mathf.Min(up, down) / Mathf.Max(whole, 1e-12f):F1}% of the volume)";
                above.Clear(); below.Clear();
                return false;
            }
            return true;
        }

        static void Basis(Vector3 n, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(n, Mathf.Abs(n.x) < 0.9f ? Vector3.right : Vector3.up).normalized;
            v = Vector3.Cross(n, u);
        }

        /// <summary>Steps 1–3: sorts the triangles, splits the ones crossing the plane, collects the cut's edges.</summary>
        static void Cut(SliceMesh source, Vector3 planePoint, Vector3 n, int capSubmesh, SliceMesh above, SliceMesh below)
        {
            bool emit = above != null;
            int count = source.positions.Count;
            s_distance.Clear(); s_side.Clear(); s_mapAbove.Clear(); s_mapBelow.Clear();
            for (int i = 0; i < count; i++)
            {
                float d = Vector3.Dot(source.positions[i] - planePoint, n);
                s_distance.Add(d);
                s_side.Add(d > Epsilon ? 1 : d < -Epsilon ? -1 : 0);
                s_mapAbove.Add(-1);
                s_mapBelow.Add(-1);
            }
            s_cutSlot.Clear(); s_cutPosition.Clear(); s_cutNormal.Clear(); s_cutUv.Clear(); s_cutAbove.Clear(); s_cutBelow.Clear();
            s_pointId.Clear(); s_point.Clear(); s_segments.Clear();

            for (int s = 0; s < source.submeshes.Count; s++)
            {
                List<int> t = source.submeshes[s];
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    int sa = s_side[a], sb = s_side[b], sc = s_side[c];
                    if (sa == 0 && sb == 0 && sc == 0)
                    {
                        // A face lying in the plane bounds whichever side it faces away from.
                        if (!emit) continue;
                        Vector3 face = Vector3.Cross(source.positions[b] - source.positions[a], source.positions[c] - source.positions[a]);
                        SliceMesh into = Vector3.Dot(face, n) > 0f ? below : above;
                        List<int> map = into == above ? s_mapAbove : s_mapBelow;
                        into.submeshes[s].Add(Vertex(source, into, map, a));
                        into.submeshes[s].Add(Vertex(source, into, map, b));
                        into.submeshes[s].Add(Vertex(source, into, map, c));
                        continue;
                    }

                    int na = 0, nb = 0;
                    Clip(source, a, b, ref na, ref nb);
                    Clip(source, b, c, ref na, ref nb);
                    Clip(source, c, a, ref na, ref nb);

                    // The cut's edge: two on-plane points in a row around the part above.
                    for (int k = 0; k < na; k++)
                    {
                        int p = s_polyAbove[k], q = s_polyAbove[(k + 1) % na];
                        if (OnPlane(p) && OnPlane(q) && na >= 3) AddSegment(PointOf(source, p), PointOf(source, q));
                    }
                    if (!emit) continue;
                    Fan(source, above, s_mapAbove, s_cutAbove, s, s_polyAbove, na);
                    Fan(source, below, s_mapBelow, s_cutBelow, s, s_polyBelow, nb);
                }
            }
        }

        static bool OnPlane(int code) => code < 0 || s_side[code] == 0;

        /// <summary>One Sutherland–Hodgman step for both sides at once: edge u→v.</summary>
        static void Clip(SliceMesh source, int u, int v, ref int na, ref int nb)
        {
            int su = s_side[u], sv = s_side[v];
            if (su >= 0) s_polyAbove[na++] = u;
            if (su <= 0) s_polyBelow[nb++] = u;
            if (su * sv < 0)
            {
                int slot = CutSlot(source, u, v);
                s_polyAbove[na++] = -1 - slot;
                s_polyBelow[nb++] = -1 - slot;
            }
        }

        /// <summary>The point where edge u–v crosses the plane, made once per edge (the same from either triangle).</summary>
        static int CutSlot(SliceMesh source, int u, int v)
        {
            long key = Undirected(u, v);
            if (s_cutSlot.TryGetValue(key, out int slot)) return slot;
            int lo = Mathf.Min(u, v), hi = Mathf.Max(u, v);
            float dl = s_distance[lo], dh = s_distance[hi];
            float t = dl / (dl - dh);
            slot = s_cutPosition.Count;
            s_cutPosition.Add(Vector3.Lerp(source.positions[lo], source.positions[hi], t));
            Vector3 nrm = Vector3.Lerp(source.normals[lo], source.normals[hi], t);
            s_cutNormal.Add(nrm.sqrMagnitude > 1e-12f ? nrm.normalized : nrm);
            s_cutUv.Add(Vector2.Lerp(source.uvs[lo], source.uvs[hi], t));
            s_cutAbove.Add(-1);
            s_cutBelow.Add(-1);
            s_cutSlot.Add(key, slot);
            return slot;
        }

        static Vector3 PointOf(SliceMesh source, int code) => code >= 0 ? source.positions[code] : s_cutPosition[-1 - code];

        static int PointId(Vector3 p)
        {
            var k = new QKey(p);
            if (s_pointId.TryGetValue(k, out int id)) return id;
            id = s_point.Count;
            s_point.Add(p);
            s_pointId.Add(k, id);
            return id;
        }

        static void AddSegment(Vector3 p, Vector3 q)
        {
            int a = PointId(p), b = PointId(q);
            if (a == b) return;
            long back = Key(b, a);
            if (s_segments.Remove(back)) return; // a ridge touching the plane from one side: no cut there
            long key = Key(a, b);
            s_segments.TryGetValue(key, out int n);
            s_segments[key] = n + 1;
        }

        static int Vertex(SliceMesh source, SliceMesh into, List<int> map, int i)
        {
            int at = map[i];
            if (at >= 0) return at;
            at = into.positions.Count;
            into.positions.Add(source.positions[i]);
            into.normals.Add(source.normals[i]);
            into.uvs.Add(source.uvs[i]);
            map[i] = at;
            return at;
        }

        static int Code(SliceMesh source, SliceMesh into, List<int> map, List<int> cutMap, int code)
        {
            if (code >= 0) return Vertex(source, into, map, code);
            int slot = -1 - code, at = cutMap[slot];
            if (at >= 0) return at;
            at = into.positions.Count;
            into.positions.Add(s_cutPosition[slot]);
            into.normals.Add(s_cutNormal[slot]);
            into.uvs.Add(s_cutUv[slot]);
            cutMap[slot] = at;
            return at;
        }

        static void Fan(SliceMesh source, SliceMesh into, List<int> map, List<int> cutMap, int submesh, int[] poly, int count)
        {
            if (count < 3) return;
            // Only a part with a corner off the plane is a real piece of surface.
            bool off = false;
            for (int k = 0; k < count && !off; k++) off = !OnPlane(poly[k]);
            if (!off) return;
            int first = Code(source, into, map, cutMap, poly[0]);
            for (int k = 1; k + 1 < count; k++)
            {
                into.submeshes[submesh].Add(first);
                into.submeshes[submesh].Add(Code(source, into, map, cutMap, poly[k]));
                into.submeshes[submesh].Add(Code(source, into, map, cutMap, poly[k + 1]));
            }
        }

        /// <summary>Step 4: chains the cut's edges into closed loops.</summary>
        static bool Loops(out string reason)
        {
            reason = null;
            s_nextPoint.Clear();
            s_starts.Clear();
            foreach (KeyValuePair<long, int> kv in s_segments)
            {
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffffL);
                if (kv.Value != 1 || s_nextPoint.ContainsKey(a)) { reason = "a cut loop doesn't close (the cut runs along a seam twice)"; return false; }
                s_nextPoint.Add(a, b);
                s_starts.Add(a);
            }
            s_loopIds.Clear(); s_loopStart.Clear(); s_loopLength.Clear();
            for (int i = 0; i < s_starts.Count; i++)
            {
                int start = s_starts[i];
                if (!s_nextPoint.ContainsKey(start)) continue; // already in a loop
                int begin = s_loopIds.Count, at = start;
                while (true)
                {
                    if (!s_nextPoint.TryGetValue(at, out int next)) { reason = "a cut loop doesn't close"; return false; }
                    s_nextPoint.Remove(at);
                    s_loopIds.Add(at);
                    at = next;
                    if (at == start) break;
                    if (s_loopIds.Count - begin > s_segments.Count) { reason = "a cut loop doesn't close"; return false; }
                }
                s_loopStart.Add(begin);
                s_loopLength.Add(s_loopIds.Count - begin);
            }
            if (s_loopStart.Count == 0) { reason = SliverReason + " (the plane misses the mesh)"; return false; }
            return true;
        }

        static Vector2 Flat(int id, Vector3 u, Vector3 v) => new Vector2(Vector3.Dot(s_point[id], u), Vector3.Dot(s_point[id], v));

        /// <summary>Steps 5–7: sorts loops into outlines and holes, fills each outline, adds the caps to both halves.</summary>
        static bool Caps(Vector3 n, int capSubmesh, float tile, SliceMesh above, SliceMesh below, out string reason)
        {
            reason = null;
            Basis(n, out Vector3 u, out Vector3 v);
            int loops = s_loopStart.Count;
            s_loopArea.Clear(); s_loopOwner.Clear();
            int biggest = 0;
            for (int l = 0; l < loops; l++)
            {
                double area = 0;
                for (int k = 0; k < s_loopLength[l]; k++)
                {
                    Vector2 p = Flat(s_loopIds[s_loopStart[l] + k], u, v), q = Flat(s_loopIds[s_loopStart[l] + (k + 1) % s_loopLength[l]], u, v);
                    area += (double)p.x * q.y - (double)q.x * p.y;
                }
                s_loopArea.Add((float)(area * 0.5));
                s_loopOwner.Add(-1);
                if (Mathf.Abs(s_loopArea[l]) > Mathf.Abs(s_loopArea[biggest])) biggest = l;
            }
            // Outlines wind the way the biggest loop does; the others are holes, each in the smallest outline around it.
            float outward = Mathf.Sign(s_loopArea[biggest]);
            for (int h = 0; h < loops; h++)
            {
                if (Mathf.Sign(s_loopArea[h]) == outward) continue;
                Vector2 probe = Flat(s_loopIds[s_loopStart[h]], u, v);
                float best = float.PositiveInfinity;
                for (int o = 0; o < loops; o++)
                {
                    if (Mathf.Sign(s_loopArea[o]) != outward || Mathf.Abs(s_loopArea[o]) >= best || !Inside(o, probe, u, v)) continue;
                    best = Mathf.Abs(s_loopArea[o]);
                    s_loopOwner[h] = o;
                }
                if (s_loopOwner[h] < 0) { reason = "a cut loop doesn't close (a hole outside every outline)"; return false; }
            }

            for (int o = 0; o < loops; o++)
            {
                if (Mathf.Sign(s_loopArea[o]) != outward) continue;
                int used = 0;
                s_capPositions.Clear();
                AddLoop(o, used++, u, v);
                for (int h = 0; h < loops; h++) if (s_loopOwner[h] == o) AddLoop(h, used++, u, v);
                for (int k = used; k < s_triLoops.Count; k++) s_triLoops[k].Clear();
                while (s_triLoops.Count > used) s_triLoops.RemoveAt(s_triLoops.Count - 1);
                if (!CapTriangulator.Triangulate(s_triLoops, s_capTriangles)) { reason = "a cut loop doesn't close (the cut face can't be filled)"; return false; }
                AddCap(below, capSubmesh, n, false, u, v, tile);
                AddCap(above, capSubmesh, -n, true, u, v, tile);
            }
            return true;
        }

        static readonly List<List<Vector2>> s_loopPool = new List<List<Vector2>>(8);

        static void AddLoop(int loop, int slot, Vector3 u, Vector3 v)
        {
            while (s_loopPool.Count <= slot) s_loopPool.Add(new List<Vector2>(128));
            List<Vector2> list = s_loopPool[slot];
            list.Clear();
            for (int k = 0; k < s_loopLength[loop]; k++)
            {
                int id = s_loopIds[s_loopStart[loop] + k];
                list.Add(Flat(id, u, v));
                s_capPositions.Add(s_point[id]);
            }
            if (s_triLoops.Count <= slot) s_triLoops.Add(list);
            else s_triLoops[slot] = list;
        }

        static bool Inside(int loop, Vector2 p, Vector3 u, Vector3 v)
        {
            bool inside = false;
            int start = s_loopStart[loop], count = s_loopLength[loop];
            for (int k = 0, j = count - 1; k < count; j = k++)
            {
                Vector2 a = Flat(s_loopIds[start + k], u, v), b = Flat(s_loopIds[start + j], u, v);
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>Counter-clockwise in (u, v) faces +n: the cap below keeps that winding, the one above reverses it.</summary>
        static void AddCap(SliceMesh into, int submesh, Vector3 normal, bool reverse, Vector3 u, Vector3 v, float tile)
        {
            int baseIndex = into.positions.Count;
            for (int i = 0; i < s_capPositions.Count; i++)
            {
                Vector3 p = s_capPositions[i];
                into.positions.Add(p);
                into.normals.Add(normal);
                into.uvs.Add(new Vector2(Vector3.Dot(p, u) / tile, Vector3.Dot(p, v) / tile));
            }
            List<int> t = into.submeshes[submesh];
            for (int i = 0; i + 2 < s_capTriangles.Count; i += 3)
            {
                t.Add(baseIndex + s_capTriangles[i]);
                t.Add(baseIndex + (reverse ? s_capTriangles[i + 2] : s_capTriangles[i + 1]));
                t.Add(baseIndex + (reverse ? s_capTriangles[i + 1] : s_capTriangles[i + 2]));
            }
        }
    }
}
