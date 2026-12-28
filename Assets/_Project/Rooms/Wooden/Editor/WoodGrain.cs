using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RageRoom.WoodenRoom
{
    /// <summary>
    /// The room's wood pictures have their grain along +v. As the room model is imported, each piece's mapping is turned
    /// where needed: a wall panel's grain runs up, a board's or strip's runs along its length. Only the first UVs change,
    /// so the baked light stays good.
    /// </summary>
    public sealed class WoodGrain : AssetPostprocessor
    {
        const float Panel = 0.5f; // m: wider than this both ways, and standing, is a wall panel, not a board

        public override uint GetVersion() => 1; // raise it to have the model imported again

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.EndsWith("/wooden_arch.fbx")) return;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null || mesh.uv.Length != mesh.vertexCount) continue;
                Material[] materials = renderer.sharedMaterials;
                Matrix4x4 toRoom = filter.transform.localToWorldMatrix;
                Vector3[] at = mesh.vertices.Select(v => toRoom.MultiplyPoint3x4(v)).ToArray();
                Vector2[] uv = mesh.uv;
                for (int s = 0; s < mesh.subMeshCount && s < materials.Length; s++)
                    if (materials[s] != null && materials[s].name.Contains("veneer"))
                        uv = Align(at, mesh.GetTriangles(s), uv);
                mesh.uv = uv;
                mesh.RecalculateTangents(); // the bumps turn with the grain
            }
        }

        /// <summary>The UVs with every piece (triangles that share vertices) turned a quarter where its grain ran wrong.</summary>
        public static Vector2[] Align(Vector3[] at, int[] triangles, Vector2[] uv)
        {
            var parent = Enumerable.Range(0, at.Length).ToArray();
            int Find(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            for (int t = 0; t < triangles.Length; t += 3)
            {
                parent[Find(triangles[t + 1])] = Find(triangles[t]);
                parent[Find(triangles[t + 2])] = Find(triangles[t]);
            }
            var turned = (Vector2[])uv.Clone();
            foreach (var piece in Enumerable.Range(0, triangles.Length / 3).GroupBy(t => Find(triangles[t * 3])))
            {
                Vector3 grain = Vector3.zero, normal = Vector3.zero;
                var low = new Vector2(float.MaxValue, float.MaxValue);
                var high = -low;
                foreach (int t in piece)
                {
                    int a = triangles[t * 3], b = triangles[t * 3 + 1], c = triangles[t * 3 + 2];
                    Vector3 e1 = at[b] - at[a], e2 = at[c] - at[a], face = Vector3.Cross(e1, e2);
                    Vector2 d1 = uv[b] - uv[a], d2 = uv[c] - uv[a];
                    float det = d1.x * d2.y - d2.x * d1.y;
                    normal += face;
                    if (Mathf.Abs(det) > 1e-10f) grain += ((e2 * d1.x - e1 * d2.x) / det).normalized * face.magnitude;
                    foreach (int i in new[] { a, b, c })
                    {
                        low = Vector2.Min(low, uv[i]);
                        high = Vector2.Max(high, uv[i]);
                    }
                }
                Vector2 size = high - low; // the models map a metre to 1
                bool wall = Mathf.Abs(normal.normalized.y) < 0.5f && Mathf.Min(size.x, size.y) > Panel;
                bool wrong = wall ? Mathf.Abs(grain.normalized.y) < 0.7f : size.x > size.y * 1.3f;
                if (!wrong) continue;
                foreach (int i in piece.SelectMany(t => new[] { triangles[t * 3], triangles[t * 3 + 1], triangles[t * 3 + 2] }).Distinct())
                    turned[i] = new Vector2(uv[i].y, -uv[i].x);
            }
            return turned;
        }
    }
}
