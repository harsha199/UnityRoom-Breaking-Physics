using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A mesh as plain lists, for the slicer (spec §6.3): positions, normals, UVs and one triangle list per submesh.
    /// Reused between cuts, so once its lists have grown nothing more is allocated.
    /// </summary>
    public sealed class SliceMesh
    {
        public readonly List<Vector3> positions = new List<Vector3>(256);
        public readonly List<Vector3> normals = new List<Vector3>(256);
        public readonly List<Vector2> uvs = new List<Vector2>(256);
        public readonly List<List<int>> submeshes = new List<List<int>>(4);

        // Submesh lists that were cleared away, kept for reuse.
        readonly List<List<int>> _spare = new List<List<int>>(4);

        /// <summary>Empties it, keeping every list's capacity.</summary>
        public void Clear()
        {
            positions.Clear();
            normals.Clear();
            uvs.Clear();
            for (int i = 0; i < submeshes.Count; i++)
            {
                submeshes[i].Clear();
                _spare.Add(submeshes[i]);
            }
            submeshes.Clear();
        }

        /// <summary>Makes sure there are at least <paramref name="count"/> submeshes (new ones empty).</summary>
        public void EnsureSubmeshes(int count)
        {
            while (submeshes.Count < count)
            {
                List<int> list;
                if (_spare.Count > 0) { list = _spare[_spare.Count - 1]; _spare.RemoveAt(_spare.Count - 1); }
                else list = new List<int>(256);
                submeshes.Add(list);
            }
        }

        public int TriangleCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < submeshes.Count; i++) n += submeshes[i].Count;
                return n / 3;
            }
        }

        /// <summary>Enclosed volume (m³) by the divergence theorem; positive for an outward-wound closed mesh.</summary>
        public float Volume()
        {
            double v = 0;
            for (int s = 0; s < submeshes.Count; s++)
            {
                List<int> t = submeshes[s];
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    Vector3 a = positions[t[i]], b = positions[t[i + 1]], c = positions[t[i + 2]];
                    v += Vector3.Dot(a, Vector3.Cross(b, c));
                }
            }
            return (float)(v / 6.0);
        }

        /// <summary>Reads a Unity mesh (missing normals or UVs are filled with zeros).</summary>
        public void FromMesh(Mesh m)
        {
            Clear();
            m.GetVertices(positions);
            m.GetNormals(normals);
            m.GetUVs(0, uvs);
            while (normals.Count < positions.Count) normals.Add(Vector3.zero);
            while (uvs.Count < positions.Count) uvs.Add(Vector2.zero);
            EnsureSubmeshes(m.subMeshCount);
            for (int s = 0; s < m.subMeshCount; s++) m.GetTriangles(submeshes[s], s);
        }

        /// <summary>Writes into a Unity mesh, replacing what it held.</summary>
        public void ToMesh(Mesh m)
        {
            m.Clear();
            m.SetVertices(positions);
            m.SetNormals(normals);
            m.SetUVs(0, uvs);
            m.subMeshCount = submeshes.Count;
            for (int s = 0; s < submeshes.Count; s++) m.SetTriangles(submeshes[s], s);
            m.RecalculateBounds();
        }
    }
}
