using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Copies a cloth into a mesh: one vertex per particle, area-weighted normals, the particles' UVs, and the triangles.
    /// The caller owns and reuses the four lists (one set per mesh), so a frame allocates nothing in the writer; the
    /// triangle list is rebuilt and re-sent only when the cloth's <see cref="ClothSim.TopologyVersion"/> changed.
    /// </summary>
    public static class ClothMeshWriter
    {
        sealed class Seen { public int version = -1; public ClothSim sim; }

        // keyed by the caller's triangle list (one per mesh); entries go when the list does
        static readonly ConditionalWeakTable<List<int>, Seen> _seen = new ConditionalWeakTable<List<int>, Seen>();

        /// <summary>Writes the cloth into <paramref name="mesh"/>. Returns true when the triangles were rewritten.</summary>
        public static bool Write(ClothSim sim, Mesh mesh, List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> triangles) =>
            Write(sim, mesh, Matrix4x4.identity, positions, normals, uvs, triangles, null);

        /// <summary>
        /// Writes the cloth into <paramref name="mesh"/> with every position and normal taken through
        /// <paramref name="worldToLocal"/> (the renderer's <c>transform.worldToLocalMatrix</c>), and sets the mesh's bounds.
        /// Returns true when the triangles were rewritten.
        /// </summary>
        /// <param name="groups">With two or more lists, one sub-mesh per <see cref="ClothSim.Group"/> (a triangle goes where its first corner's group says); the caller owns the lists.</param>
        public static bool Write(ClothSim sim, Mesh mesh, Matrix4x4 worldToLocal, List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> triangles, List<int>[] groups = null)
        {
            if (sim == null || mesh == null || positions == null || normals == null || uvs == null || triangles == null) return false;
            int n = sim.ParticleCount;
            positions.Clear();
            normals.Clear();
            uvs.Clear();
            Vector3 lo = Vector3.zero, hi = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = worldToLocal.MultiplyPoint3x4(sim.Position[i]);
                if (i == 0) { lo = p; hi = p; }
                else { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                positions.Add(p);
                normals.Add(Vector3.zero);
                uvs.Add(sim.Uv[i]);
            }
            int[] tris = sim.Triangles;
            int count = sim.TriangleCount * 3;
            for (int t = 0; t < count; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                // the cross product's length is twice the area, so summing it weights each face by its area
                Vector3 cross = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                normals[a] += cross;
                normals[b] += cross;
                normals[c] += cross;
            }
            for (int i = 0; i < n; i++)
            {
                Vector3 v = normals[i];
                float m = v.magnitude;
                normals[i] = m > 1e-12f ? v / m : Vector3.up;
            }

            Seen seen = _seen.GetOrCreateValue(triangles);
            bool rewrite = seen.version != sim.TopologyVersion || seen.sim != sim || triangles.Count != count;
            if (rewrite)
            {
                triangles.Clear();
                for (int t = 0; t < count; t++) triangles.Add(tris[t]);
                // triangles go first when the vertex count shrinks is impossible here (particles only grow), so
                // vertices first keeps every index in range
                mesh.SetVertices(positions);
                if (groups != null && groups.Length > 1)
                {
                    for (int g = 0; g < groups.Length; g++) groups[g].Clear();
                    for (int t = 0; t < count; t += 3)
                    {
                        List<int> into = groups[Mathf.Min(sim.Group[tris[t]], groups.Length - 1)];
                        into.Add(tris[t]); into.Add(tris[t + 1]); into.Add(tris[t + 2]);
                    }
                    mesh.subMeshCount = groups.Length;
                    for (int g = 0; g < groups.Length; g++) mesh.SetTriangles(groups[g], g);
                }
                else mesh.SetTriangles(triangles, 0);
                seen.version = sim.TopologyVersion;
                seen.sim = sim;
            }
            else mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            // vertices alone don't refresh a mesh's bounds; a stale box would cull a cloth that has swung or fallen
            mesh.bounds = new Bounds((lo + hi) * 0.5f, hi - lo);
            return rewrite;
        }
    }
}
