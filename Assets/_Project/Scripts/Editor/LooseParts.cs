using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// An imported room shell is one mesh per material, so small things standing on the furniture come baked into it and
    /// would hang in the air when the furniture breaks. This lifts out every separate part lying wholly inside a region
    /// and gives each one a body of its own.
    /// </summary>
    public static class LooseParts
    {
        /// <summary>Thinner colliders than this can pass through the floor between two physics steps (m).</summary>
        const float Thinnest = 0.02f;

        public static List<GameObject> Split(GameObject shell, Bounds region, Transform parent)
        {
            var loose = new List<GameObject>();
            var filter = shell.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return loose;
            Mesh mesh = filter.sharedMesh;
            Matrix4x4 toWorld = shell.transform.localToWorldMatrix;
            Vector3[] world = mesh.vertices.Select(v => toWorld.MultiplyPoint3x4(v)).ToArray();
            int[] triangles = mesh.triangles;

            // Parts are triangles that touch: vertices at the same place count as one (hard edges are split on import).
            var up = Enumerable.Range(0, world.Length).ToArray();
            int Find(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
            void Join(int a, int b) => up[Find(a)] = Find(b);
            var at = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < world.Length; i++)
            {
                var key = (Mathf.RoundToInt(world[i].x * 10000f), Mathf.RoundToInt(world[i].y * 10000f), Mathf.RoundToInt(world[i].z * 10000f));
                if (at.TryGetValue(key, out int same)) Join(i, same); else at[key] = i;
            }
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Join(triangles[t], triangles[t + 1]);
                Join(triangles[t], triangles[t + 2]);
            }

            var kept = new List<int>();
            var renderer = shell.GetComponent<MeshRenderer>();
            foreach (var part in Enumerable.Range(0, triangles.Length / 3).GroupBy(t => Find(triangles[t * 3])))
            {
                int[] corners = part.SelectMany(t => new[] { triangles[t * 3], triangles[t * 3 + 1], triangles[t * 3 + 2] }).ToArray();
                var box = new Bounds(world[corners[0]], Vector3.zero);
                foreach (int i in corners) box.Encapsulate(world[i]);
                if (!region.Contains(box.min) || !region.Contains(box.max)) { kept.AddRange(corners); continue; }
                loose.Add(Body(shell.name, parent, box, Copy(mesh, corners, toWorld, box.center), renderer));
            }
            if (loose.Count == 0) return loose;

            if (kept.Count > 0) filter.sharedMesh = Copy(mesh, kept.ToArray(), Matrix4x4.identity, Vector3.zero);
            else
            {
                if (renderer != null) Object.DestroyImmediate(renderer);
                Object.DestroyImmediate(filter);
            }
            return loose;
        }

        /// <summary>A mesh of those corners only, moved by 'move' and then re-centred on 'origin'.</summary>
        static Mesh Copy(Mesh from, int[] corners, Matrix4x4 move, Vector3 origin)
        {
            var order = new Dictionary<int, int>();
            var used = new List<int>();
            var triangles = new int[corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                if (!order.TryGetValue(corners[i], out int now))
                {
                    order[corners[i]] = now = used.Count;
                    used.Add(corners[i]);
                }
                triangles[i] = now;
            }
            T[] Pick<T>(T[] all) => all != null && all.Length == from.vertexCount ? used.Select(i => all[i]).ToArray() : null;

            Vector3[] vertices = from.vertices, normals = Pick(from.normals);
            var mesh = new Mesh { name = from.name, vertices = used.Select(i => move.MultiplyPoint3x4(vertices[i]) - origin).ToArray() };
            if (normals != null) mesh.normals = normals.Select(n => move.MultiplyVector(n).normalized).ToArray();
            var uv = Pick(from.uv);
            if (uv != null) mesh.uv = uv;
            var lightmap = Pick(from.uv2);
            if (lightmap != null) mesh.uv2 = lightmap;
            mesh.triangles = triangles;
            if (from.tangents != null && from.tangents.Length == from.vertexCount) mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static GameObject Body(string name, Transform parent, Bounds box, Mesh mesh, MeshRenderer look)
        {
            var go = new GameObject("Loose " + name);
            go.transform.SetParent(parent, false);
            go.transform.position = box.center;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            if (look != null) go.AddComponent<MeshRenderer>().sharedMaterial = look.sharedMaterial;

            var collider = go.AddComponent<BoxCollider>();
            float height = Mathf.Max(box.size.y, Thinnest);
            collider.size = new Vector3(box.size.x, height, box.size.z);
            collider.center = new Vector3(0f, 0.5f * (height - box.size.y), 0f); // thickened upwards: it stays resting where it lies

            bool sheet = box.size.y < 0.01f, china = name.EndsWith("cup");
            go.AddComponent<Rigidbody>().mass = china ? 0.25f : sheet ? 0.02f : 0.1f;
            var real = go.AddComponent<RealBody>();
            real.material = china ? RealMaterial.Porcelain : RealMaterial.Paper;
            real.startAsleep = true;
            go.AddComponent<ReturnsOnReset>();
            // Flying pieces of the furniture pass through: a 2 kg lump would carry a 20 g sheet across the room.
            int flying = 0;
            if (RageRoomLayers.Debris >= 0) flying |= 1 << RageRoomLayers.Debris;
            if (RageRoomLayers.FreshDebris >= 0) flying |= 1 << RageRoomLayers.FreshDebris;
            collider.excludeLayers = flying;
            // Air holds paper back: without it a sheet knocked by a falling desk flies like a stone.
            real.dragCoefficient = 1.1f;
            real.dragArea = box.size.x * box.size.z;
            return go;
        }
    }
}
