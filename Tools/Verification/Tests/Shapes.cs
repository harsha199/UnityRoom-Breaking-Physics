// Closed test meshes with Unity's winding: each triangle's Cross(b - a, c - a) points out of the solid.
using System;
using System.Collections.Generic;
using UnityEngine;

static class Shapes
{
    /// <summary>A sphere made by subdividing an icosahedron (subdivision 4: 5,120 triangles).</summary>
    public static Mesh Icosphere(float r, int subdivisions)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        AddSphere(verts, tris, r, subdivisions, outward: true);
        return Build(verts, tris, verts.ConvertAll(v => v.normalized));
    }

    /// <summary>A closed spherical shell: an outer sphere and an inner one facing inwards.</summary>
    public static Mesh HollowSphere(float outer, float inner, int subdivisions)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        AddSphere(verts, tris, outer, subdivisions, outward: true);
        int innerStart = verts.Count;
        AddSphere(verts, tris, inner, subdivisions, outward: false);
        var normals = new List<Vector3>();
        for (int i = 0; i < verts.Count; i++) normals.Add(i < innerStart ? verts[i].normalized : -verts[i].normalized);
        return Build(verts, tris, normals);
    }

    /// <summary>A solid cylinder along Y, centred on the origin, with flat caps.</summary>
    public static Mesh Cylinder(float r, float h, int segments)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        float half = h * 0.5f;
        // Side: two rings with radial normals.
        for (int i = 0; i < segments; i++)
        {
            float a = 2f * Mathf.PI * i / segments;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts.Add(dir * r + Vector3.up * half); normals.Add(dir);
            verts.Add(dir * r - Vector3.up * half); normals.Add(dir);
        }
        for (int i = 0; i < segments; i++)
        {
            int j = (i + 1) % segments;
            int t0 = 2 * i, b0 = 2 * i + 1, t1 = 2 * j, b1 = 2 * j + 1;
            Vector3 mid = (verts[t0] + verts[b1]) * 0.5f;
            AddTri(verts, tris, t0, b0, b1, new Vector3(mid.x, 0f, mid.z));
            AddTri(verts, tris, t0, b1, t1, new Vector3(mid.x, 0f, mid.z));
        }
        // Caps: fans with flat normals.
        foreach (float sign in new[] { 1f, -1f })
        {
            int centre = verts.Count;
            verts.Add(Vector3.up * half * sign); normals.Add(Vector3.up * sign);
            int ring = verts.Count;
            for (int i = 0; i < segments; i++)
            {
                float a = 2f * Mathf.PI * i / segments;
                verts.Add(new Vector3(Mathf.Cos(a) * r, half * sign, Mathf.Sin(a) * r)); normals.Add(Vector3.up * sign);
            }
            for (int i = 0; i < segments; i++)
                AddTri(verts, tris, centre, ring + i, ring + (i + 1) % segments, Vector3.up * sign);
        }
        return Build(verts, tris, normals);
    }

    /// <summary>A box centred on the origin: 24 vertices, so each face has flat normals and its own UVs.</summary>
    public static Mesh Box(Vector3 size)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        Vector3 h = size * 0.5f;
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        for (int axis = 0; axis < 3; axis++)
        {
            foreach (float sign in new[] { 1f, -1f })
            {
                Vector3 n = axes[axis] * sign;
                Vector3 u = axes[(axis + 1) % 3], v = axes[(axis + 2) % 3];
                int start = verts.Count;
                for (int k = 0; k < 4; k++)
                {
                    float su = (k == 1 || k == 2) ? 1f : -1f, sv = k >= 2 ? 1f : -1f;
                    verts.Add(Vector3.Scale(n + u * su + v * sv, h));
                    normals.Add(n);
                    uvs.Add(new Vector2(su * 0.5f + 0.5f, sv * 0.5f + 0.5f));
                }
                AddTri(verts, tris, start, start + 1, start + 2, n);
                AddTri(verts, tris, start, start + 2, start + 3, n);
            }
        }
        Mesh m = Build(verts, tris, normals);
        m.uv = uvs.ToArray();
        return m;
    }

    /// <summary>A ring around Y: R from the centre to the tube's middle, r the tube's radius.</summary>
    public static Mesh Torus(float R, float r, int seg, int sides)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            float u = 2f * Mathf.PI * i / seg;
            var ring = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
            for (int j = 0; j < sides; j++)
            {
                float v = 2f * Mathf.PI * j / sides;
                Vector3 n = ring * Mathf.Cos(v) + Vector3.up * Mathf.Sin(v);
                verts.Add(ring * R + n * r);
                normals.Add(n);
            }
        }
        for (int i = 0; i < seg; i++)
        {
            int i1 = (i + 1) % seg;
            for (int j = 0; j < sides; j++)
            {
                int j1 = (j + 1) % sides;
                int a = i * sides + j, b = i1 * sides + j, c = i1 * sides + j1, d = i * sides + j1;
                Vector3 centroid = (verts[a] + verts[c]) * 0.5f;
                Vector3 flat = new Vector3(centroid.x, 0f, centroid.z);
                Vector3 tube = flat.normalized * R;
                AddTri(verts, tris, a, b, c, centroid - tube);
                AddTri(verts, tris, a, c, d, centroid - tube);
            }
        }
        return Build(verts, tris, normals);
    }

    /// <summary>A copy of the mesh rotated by <paramref name="rotation"/>, then moved by <paramref name="offset"/>.</summary>
    public static Mesh Transformed(Mesh source, Quaternion rotation, Vector3 offset)
    {
        Vector3[] v = source.vertices;
        Vector3[] n = source.normals;
        for (int i = 0; i < v.Length; i++) v[i] = rotation * v[i] + offset;
        for (int i = 0; i < n.Length; i++) n[i] = rotation * n[i];
        var m = new Mesh { vertices = v, triangles = source.triangles, normals = n, uv = source.uv };
        return m;
    }

    // ---- helpers ----

    static void AddSphere(List<Vector3> verts, List<int> tris, float r, int subdivisions, bool outward)
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var local = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < local.Count; i++) local[i] = local[i].normalized;
        var faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int s = 0; s < subdivisions; s++)
        {
            var cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int idx)) return idx;
                local.Add(((local[a] + local[b]) * 0.5f).normalized);
                cache[key] = local.Count - 1;
                return local.Count - 1;
            }
            var next = new List<int>(faces.Count * 4);
            for (int f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = next;
        }
        int start = verts.Count;
        foreach (Vector3 p in local) verts.Add(p * r);
        for (int f = 0; f < faces.Count; f += 3)
        {
            int a = start + faces[f], b = start + faces[f + 1], c = start + faces[f + 2];
            Vector3 centroid = (verts[a] + verts[b] + verts[c]) / 3f;
            AddTri(verts, tris, a, b, c, outward ? centroid : -centroid);
        }
    }

    /// <summary>Adds a triangle wound so that its Cross(b - a, c - a) points along <paramref name="outward"/>.</summary>
    static void AddTri(List<Vector3> verts, List<int> tris, int a, int b, int c, Vector3 outward)
    {
        Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
        if (Vector3.Dot(n, outward) < 0f) { int tmp = b; b = c; c = tmp; }
        tris.Add(a); tris.Add(b); tris.Add(c);
    }

    static Mesh Build(List<Vector3> verts, List<int> tris, List<Vector3> normals)
    {
        var m = new Mesh { vertices = verts.ToArray(), triangles = tris.ToArray(), normals = normals.ToArray() };
        return m;
    }
}
