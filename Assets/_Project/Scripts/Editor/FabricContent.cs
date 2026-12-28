using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
#if RAGEROOM_URP
using UnityEditor.Rendering.Universal.ShaderGUI;
#endif

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The six fabrics soft goods are made of (4.1): cotton, linen, velvet, satin, terry and brown leather, as URP Lit
    /// materials in Assets/_Project/Generated/Fabric, seen from both sides (Render Face: Both: a curtain has two).
    ///
    /// Their textures are Poly Haven's (CC0), fetched by Tools/ContentGen/fetch/fabrics.py into
    /// Assets/_Project/Art/Fabric/&lt;fabric&gt;/&lt;fabric&gt;_albedo.jpg and _normal.jpg. A fabric whose texture is missing
    /// gets a plain colour instead, and one warning lists them all. URP Lit has no roughness slot, so each fabric has
    /// one constant smoothness (satin shines, terry doesn't); the roughness maps are kept beside the others for anyone
    /// who wants a custom shader.
    ///
    /// Same rule as the other content: a material that already exists is left alone, except that a texture that has
    /// since arrived goes into its empty slot.
    /// </summary>
    internal static class FabricContent
    {
        internal const string Folder = RageRoomSetup.Root + "/Generated/Fabric";
        internal const string TextureFolder = RageRoomSetup.Root + "/Art/Fabric";
        const string LitShader = "Universal Render Pipeline/Lit";

        struct Spec
        {
            public string name;
            public Color plain;      // close to the texture's average, so a missing texture looks like the same cloth
            public float smoothness;
            public Spec(string name, Color plain, float smoothness) { this.name = name; this.plain = plain; this.smoothness = smoothness; }
        }

        static readonly Spec[] Specs =
        {
            new Spec("cotton",  new Color(0.80f, 0.78f, 0.74f), 0.15f),
            new Spec("linen",   new Color(0.70f, 0.64f, 0.54f), 0.12f),
            new Spec("velvet",  new Color(0.36f, 0.05f, 0.09f), 0.35f),
            new Spec("satin",   new Color(0.14f, 0.09f, 0.18f), 0.70f),
            new Spec("terry",   new Color(0.84f, 0.84f, 0.86f), 0.05f),
            new Spec("leather", new Color(0.26f, 0.15f, 0.09f), 0.45f),
        };

        /// <summary>The fabric names, in order. Soft manifests name one of these.</summary>
        internal static readonly string[] Fabrics = System.Array.ConvertAll(Specs, s => s.name);

        internal static string MaterialPath(string fabric) => $"{Folder}/Fabric_{fabric}.mat";

        /// <summary>Makes any fabric material that doesn't exist yet. Returns how many it made.</summary>
        internal static int Ensure()
        {
            int made = 0;
            List<string> missing = null;
            foreach (Spec spec in Specs)
            {
                var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(spec.name));
                if (existing != null)
                {
                    if (existing.shader != null && existing.shader.name == LitShader && ApplyTextures(existing, spec, onlyEmpty: true))
                    {
                        SetKeywords(existing);
                        EditorUtility.SetDirty(existing);
                    }
                    continue;
                }
                Material material = Make(spec);
                if (material == null) continue;
                made++;
                if (material.GetTexture("_BaseMap") == null) (missing ??= new List<string>()).Add(spec.name);
            }
            if (missing != null)
                Debug.LogWarning($"Rage Room: fabric textures are missing for {string.Join(", ", missing)}, so those fabrics are plain colours. " +
                                 "Run Tools/ContentGen/fetch/fabrics.py (or copy the kit's Assets/_Project/Art/Fabric folder), then delete " +
                                 $"the materials in {Folder} and run Tools > Rage Room > 2 again.");
            return made;
        }

        /// <summary>The named fabric's material, made if needed. Null for a name that isn't a fabric.</summary>
        internal static Material MaterialFor(string fabric)
        {
            if (System.Array.IndexOf(Fabrics, fabric) < 0) return null;
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(fabric));
            if (material != null) return material;
            Ensure();
            return AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(fabric));
        }

        static Material Make(Spec spec)
        {
            Shader shader = Shader.Find(LitShader);
            bool urp = shader != null;
            if (!urp) shader = Shader.Find("Standard"); // not a URP project
            if (shader == null) return null;
            RageRoomSetup.EnsureFolder(Folder);
            var material = new Material(shader) { name = "Fabric_" + spec.name };
            material.color = spec.plain;
            if (urp)
            {
                material.SetColor("_BaseColor", spec.plain);
                material.SetFloat("_Smoothness", spec.smoothness);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_Cull", 0f); // Render Face: Both (UnityEngine.Rendering.CullMode.Off)
                ApplyTextures(material, spec, onlyEmpty: false);
                SetKeywords(material);
            }
            AssetDatabase.CreateAsset(material, MaterialPath(spec.name));
            return material;
        }

        /// <summary>Puts the fabric's albedo and normal map on (only into empty slots if onlyEmpty). Returns whether anything changed.</summary>
        static bool ApplyTextures(Material material, Spec spec, bool onlyEmpty)
        {
            bool changed = false;
            Texture2D albedo = Texture(spec.name, "albedo", normal: false);
            if (albedo != null && (!onlyEmpty || material.GetTexture("_BaseMap") == null))
            {
                material.SetTexture("_BaseMap", albedo);
                material.SetColor("_BaseColor", Color.white); // the texture brings the colour now
                material.color = Color.white;
                changed = true;
            }
            Texture2D normal = Texture(spec.name, "normal", normal: true);
            if (normal != null && (!onlyEmpty || material.GetTexture("_BumpMap") == null))
            {
                material.SetTexture("_BumpMap", normal);
                changed = true;
            }
            return changed;
        }

        static Texture2D Texture(string fabric, string map, bool normal)
        {
            string path = $"{TextureFolder}/{fabric}/{fabric}_{map}.jpg";
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (importer.textureType != type || importer.wrapMode != TextureWrapMode.Repeat)
                {
                    importer.textureType = type;
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void SetKeywords(Material material)
        {
#if RAGEROOM_URP
            BaseShaderGUI.SetMaterialKeywords(material, LitGUI.SetMaterialKeywords);
#endif
        }
    }
}
