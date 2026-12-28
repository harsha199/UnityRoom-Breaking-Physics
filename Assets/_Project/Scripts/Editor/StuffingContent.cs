using UnityEditor;
using UnityEngine;
#if RAGEROOM_URP
using UnityEditor.Rendering.Universal.ShaderGUI;
#endif

namespace RageRoom.EditorTools
{
    /// <summary>
    /// What loose stuffing is drawn with (spec §6.4): a lumpy tuft, a thin curved feather and a sand grain, each a tiny
    /// mesh, and one opaque URP Lit material per kind with GPU instancing on, so <see cref="StuffingPool"/> draws every
    /// tuft of a kind in one call. Saved in Assets/_Project/Generated/FX; anything that exists is left alone.
    /// </summary>
    internal static class StuffingContent
    {
        const string LitShader = "Universal Render Pipeline/Lit";

        internal static string MeshPath(string name) => $"{FxContent.Folder}/Stuffing_{name}.asset";
        internal static string MaterialPath(string name) => $"{FxContent.Folder}/Stuffing_{name}.mat";

        /// <summary>Gives the pool its meshes and materials, making any that don't exist yet.</summary>
        internal static void SetUp(StuffingPool pool)
        {
            pool.tuftMesh = MeshAsset("Tuft", Tuft);
            pool.featherMesh = MeshAsset("Feather", Feather);
            pool.grainMesh = MeshAsset("Grain", Grain);
            pool.tuftMaterial = Lit("Cotton", new Color(0.95f, 0.95f, 0.92f), 0.05f);
            pool.featherMaterial = Lit("Feathers", new Color(0.90f, 0.88f, 0.84f), 0.25f);
            pool.grainMaterial = Lit("Sand", new Color(0.76f, 0.66f, 0.48f), 0.1f);
        }

        static Mesh MeshAsset(string name, System.Func<Mesh> make)
        {
            string path = MeshPath(name);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            RageRoomSetup.EnsureFolder(FxContent.Folder);
            Mesh mesh = make();
            mesh.name = "Stuffing_" + name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>An instanced opaque lit material at Generated/FX (the stuffing, and the chain links of 4.2).</summary>
        internal static Material Lit(string name, Color color, float smoothness)
        {
            string path = MaterialPath(name);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                if (!existing.enableInstancing) { existing.enableInstancing = true; EditorUtility.SetDirty(existing); }
                return existing;
            }
            Shader shader = Shader.Find(LitShader);
            bool urp = shader != null;
            if (!urp) shader = Shader.Find("Standard"); // not a URP project
            if (shader == null) return null;
            RageRoomSetup.EnsureFolder(FxContent.Folder);
            var material = new Material(shader) { name = "Stuffing_" + name, enableInstancing = true };
            material.color = color;
            if (urp)
            {
                material.SetColor("_BaseColor", color);
                material.SetFloat("_Smoothness", smoothness);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_Cull", 0f); // a feather is one sheet: both sides show
#if RAGEROOM_URP
                BaseShaderGUI.SetMaterialKeywords(material, LitGUI.SetMaterialKeywords);
#endif
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>A lumpy ball one unit across: an icosahedron with each corner pushed in or out a little.</summary>
        internal static Mesh Tuft()
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            float[] lump = { 1.05f, 0.85f, 0.95f, 1.1f, 0.9f, 1f, 1.1f, 0.88f, 0.97f, 1.08f, 0.92f, 1.02f };
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized * (0.5f * lump[i]);
            int[] tris =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var mesh = new Mesh { vertices = v, triangles = tris };
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>A feather one unit long: a narrow strip that curves a little along its length.</summary>
        internal static Mesh Feather()
        {
            const int segments = 4;
            var v = new Vector3[(segments + 1) * 2];
            var tris = new int[segments * 6];
            for (int s = 0; s <= segments; s++)
            {
                float u = (float)s / segments;
                float z = u - 0.5f, width = 0.18f * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.15f, 1f, u)), bend = 0.08f * (u - 0.5f) * (u - 0.5f) * 4f;
                v[s * 2] = new Vector3(-width, bend, z);
                v[s * 2 + 1] = new Vector3(width, bend, z);
                if (s == segments) break;
                int a = s * 2, k = s * 6;
                tris[k] = a; tris[k + 1] = a + 2; tris[k + 2] = a + 1;
                tris[k + 3] = a + 1; tris[k + 4] = a + 2; tris[k + 5] = a + 3;
            }
            var mesh = new Mesh { vertices = v, triangles = tris };
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>A sand grain one unit across: a tetrahedron (it is a few pixels on screen).</summary>
        internal static Mesh Grain()
        {
            var v = new[] { new Vector3(0f, 0.5f, 0f), new Vector3(-0.45f, -0.25f, -0.3f), new Vector3(0.45f, -0.25f, -0.3f), new Vector3(0f, -0.25f, 0.5f) };
            var mesh = new Mesh { vertices = v, triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 3, 1, 2, 3 } };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
