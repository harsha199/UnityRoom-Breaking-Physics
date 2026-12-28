using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Makes blades shine (spec §6.1: "if it is a knife, show reflections on the knife"). A steel part becomes polished
    /// steel; a blade painted on one texture with its handle keeps that texture but turns metallic and glossy. Every
    /// weapon in your hand picks up the room's reflection probe, so the neon slides along the blade as it moves.
    /// The knife is the most polished (a clear mirror), the katana next, then the other blades.
    /// </summary>
    internal static class MetalContent
    {
        internal const string Folder = RageRoomSetup.Root + "/Generated/Metal";
        const string LitShader = "Universal Render Pipeline/Lit";

        /// <summary>How smooth a blade's steel is, 0..1: the knife a clear mirror, the katana a fine polish, the rest a working finish.</summary>
        internal static float SmoothnessFor(string weaponId)
        {
            switch (weaponId)
            {
                case "chef_knife": return 0.96f;
                case "antique_katana_01": return 0.92f;
                default: return 0.85f;
            }
        }

        /// <summary>Plain polished steel for this blade (made once, reused). Null if no Lit shader is found.</summary>
        internal static Material ForBlade(WeaponDef def)
        {
            RageRoomSetup.EnsureFolder(Folder);
            string path = $"{Folder}/Blade_{def.id}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Material m = NewLit($"Blade {def.id}");
            if (m == null) return null;
            Tune(m, SmoothnessFor(def.id), 1f);
            SetColour(m, new Color(0.78f, 0.80f, 0.84f)); // a faint blue-grey: steel
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>
        /// Puts the shine on a weapon's look: slots named like steel get <see cref="ForBlade"/>; for a blade, any other slot
        /// is copied (keeping its textures) and made metallic; handles named like plastic or wood are left as they are.
        /// Every renderer is set to use the room's reflections.
        /// </summary>
        internal static void Apply(GameObject look, WeaponDef def)
        {
            bool blade = Shines(def);
            foreach (Renderer renderer in look.GetComponentsInChildren<Renderer>(true))
            {
                renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
                if (def.id == Axe)
                {
                    Material axe = ForAxe();
                    if (axe != null) renderer.sharedMaterial = axe;
                    continue;
                }
                if (!blade) continue;
                Material[] slots = renderer.sharedMaterials;
                if (slots.Length == 0) slots = new Material[1];
                for (int i = 0; i < slots.Length; i++)
                {
                    Material original = slots[i];
                    if (slots.Length > 1 && original != null && IsHandle(original.name)) continue; // a model with several parts names its handle; one painted on a single texture is shined whole
                    Material shiny = original == null || IsSteel(original.name) ? ForBlade(def) : Textured(original, def, i);
                    if (shiny != null) slots[i] = shiny;
                }
                renderer.sharedMaterials = slots;
            }
        }

        /// <summary>The weapons that are steel from end to end: the four blades. The axe is a steel head on a wooden handle, painted on one texture: it has maps of its own (<see cref="ForAxe"/>).</summary>
        internal static bool Shines(WeaponDef def) => def.kind == WeaponKind.Blade && def.id != Axe;

        const string Axe = "wooden_axe", AxeFolder = RageRoomSetup.Root + "/Art/Axe";

        /// <summary>
        /// The axe in your hands: a mirror-polished edge, darker forged cheeks and the handle as it was, all in its maps
        /// (Tools/ContentGen/wood/make_axe_textures.py). Null if they aren't in the project: then it keeps its own look.
        /// </summary>
        static Material ForAxe()
        {
            string path = $"{Folder}/Blade_{Axe}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Texture2D albedo = AxeMap("Axe_Albedo.jpg", TextureImporterType.Default, true), normal = AxeMap("Axe_Normal.jpg", TextureImporterType.NormalMap, false),
                mask = AxeMap("Axe_Mask.png", TextureImporterType.Default, false);
            if (albedo == null || normal == null || mask == null) return null;
            material = NewLit("Blade " + Axe);
            if (material == null) return null;
            RageRoomSetup.EnsureFolder(Folder);
            SetColour(material, Color.white);
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", mask);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.SetFloat("_Smoothness", 1f); // the map's own
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Texture2D AxeMap(string file, TextureImporterType type, bool colour)
        {
            string path = AxeFolder + "/" + file;
            if (AssetImporter.GetAtPath(path) is TextureImporter importer && (importer.textureType != type || importer.sRGBTexture != colour))
            {
                importer.textureType = type;
                importer.sRGBTexture = colour;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// Gives a machine's gears and shafts the shine of metal: an FBX carries a material's colour but not that it is metal.
        /// Slots named Brass_... and Steel_... get one shared material each and Glass_... one clear, dull glass;
        /// everything else keeps its look.
        /// </summary>
        internal static void ShineParts(GameObject root)
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    Material metal = slots[i] == null ? null : ForPart(slots[i].name);
                    if (metal == null) continue;
                    slots[i] = metal;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = slots;
            }
        }

        /// <summary>Polished brass or steel for a slot of this name (made once, reused), or null if it names neither.</summary>
        internal static Material ForPart(string slot)
        {
            if (slot.StartsWith("Glass_", System.StringComparison.Ordinal)) return PartGlass();
            if (slot == "Steel_Blued") return BluedSteel(); // the clock's hands: bright steel is lost against a cream dial
            bool brass = slot.StartsWith("Brass_", System.StringComparison.Ordinal);
            if (!brass && !slot.StartsWith("Steel_", System.StringComparison.Ordinal)) return null;
            string path = $"{Folder}/{(brass ? "Part_Brass" : "Part_Steel")}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Material m = NewLit(brass ? "Part brass" : "Part steel");
            if (m == null) return null;
            RageRoomSetup.EnsureFolder(Folder);
            Tune(m, brass ? 0.72f : 0.7f, 1f);
            SetColour(m, brass ? new Color(0.91f, 0.78f, 0.53f) : new Color(0.78f, 0.79f, 0.81f)); // sRGB, as polished metal reflects
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material BluedSteel()
        {
            const string path = Folder + "/Part_SteelBlued.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Material m = NewLit("Part_SteelBlued");
            if (m == null) return null;
            RageRoomSetup.EnsureFolder(Folder);
            Tune(m, 0.3f, 0.3f);
            SetColour(m, new Color(0.04f, 0.06f, 0.12f));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>An FBX does not say a material is see-through, so the clock's glass came in solid; and the room's own
        /// glass mirrors the windows so brightly that the dial behind it can't be read.</summary>
        static Material PartGlass()
        {
            const string path = Folder + "/Part_Glass.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Material room = RoomLook.Get(RoomLook.GlassClear);
            if (room == null) return null;
            var m = new Material(room) { name = "Part_Glass" };
            SetColour(m, new Color(0.8f, 0.88f, 0.92f, 0.03f));
            m.SetFloat("_Smoothness", 0.2f);
            m.SetFloat("_Glossiness", 0.2f);
            m.SetFloat("_BlendModePreserveSpecular", 0f); // the glare fades with the alpha
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.SetFloat("_SpecularHighlights", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            RageRoomSetup.EnsureFolder(Folder);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static bool IsSteel(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("steel") || n.Contains("metal") || n.Contains("blade") || n.Contains("iron");
        }

        static bool IsHandle(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("plastic") || n.Contains("wood") || n.Contains("handle") || n.Contains("rubber") || n.Contains("leather");
        }

        /// <summary>A copy of 'original' (its textures kept) as metal: shiny steel in the blade, a fair shine on a handle painted on the same texture.</summary>
        static Material Textured(Material original, WeaponDef def, int slot)
        {
            RageRoomSetup.EnsureFolder(Folder);
            string path = $"{Folder}/Blade_{def.id}_{slot}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var copy = new Material(original) { name = $"Blade {def.id} {slot}" };
            Tune(copy, SmoothnessFor(def.id), 0.9f);
            AssetDatabase.CreateAsset(copy, path);
            return copy;
        }

        static void Tune(Material m, float smoothness, float metallic)
        {
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", null); // uniform values, not a map made for something else
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetFloat("_EnvironmentReflections", 1f);
        }

        static void SetColour(Material m, Color c)
        {
            m.SetColor("_BaseColor", c);
            m.color = c;
        }

        static Material NewLit(string name)
        {
            Shader shader = Shader.Find(LitShader);
            if (shader == null) shader = Shader.Find("Standard");
            return shader == null ? null : new Material(shader) { name = name };
        }
    }
}
