using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The player's character: import settings and materials for what Tools/ContentGen/character makes, and putting one in a
    /// scene at a level of detail and in one of its standing poses (see <see cref="CharacterScreens"/>). The game itself loads
    /// Resources/PlayerCharacter.asset (<see cref="PlayerLook"/>), which <see cref="EnsureLook"/> keeps complete.
    /// </summary>
    internal static class CharacterBuilder
    {
        internal const string Models = "Assets/Models/Character";
        internal const string ModelPath = Models + "/player.fbx";
        internal const string ArmPath = Models + "/player_arm_r.fbx";
        internal const string FactsPath = Models + "/player.json";
        internal const string Textures = Models + "/textures";
        internal const string Folder = RageRoomSetup.Root + "/Generated/Character";
        internal const string SkinShader = "RageRoom/Skin", HairShader = "RageRoom/Hair", ClothShader = "RageRoom/Cloth", LitShader = "Universal Render Pipeline/Lit";
        /// <summary>Alpha below this is a gap between strands; the texture's smaller copies keep the same share of hair at it.</summary>
        internal const float HairCutoff = 0.38f;

        [Serializable] internal sealed class PartFacts { public string material = ""; public int triangles; }
        [Serializable] internal sealed class LevelFacts { public string level = ""; public int triangles; public PartFacts[] parts = new PartFacts[0]; }
        [Serializable] internal sealed class ArmFacts { public string level = ""; public int trianglesBothArms; }
        [Serializable] internal sealed class BoneTurn { public string bone = ""; public float[] turn = new float[4]; }
        [Serializable] internal sealed class Pose { public string name = ""; public BoneTurn[] bones = new BoneTurn[0]; }
        [Serializable] internal sealed class Placement { public float[] position = new float[3]; public float[] rotation = new float[4]; }
        [Serializable] internal sealed class TextureFacts { public string name = ""; public int width, height; public float megabytesIPhone; }
        [Serializable]
        internal sealed class Facts
        {
            public int version;
            public float heightMetres, soleMetres, textureMegabytesIPhone;
            public LevelFacts[] levels = new LevelFacts[0];
            public ArmFacts[] arms = new ArmFacts[0];
            public string[] materials = new string[0];
            public Pose[] poses = new Pose[0];
            public Placement bat = new Placement();
            public TextureFacts[] textures = new TextureFacts[0];
        }

        /// <summary>Counts, poses and sizes written by the last step of the pipeline, or null.</summary>
        internal static Facts ReadFacts()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(FactsPath);
            if (text == null) return null;
            try { return JsonUtility.FromJson<Facts>(text.text); }
            catch (ArgumentException) { return null; }
        }

        // ---- Import settings and materials ------------------------------------------------------------------------------

        /// <summary>Tells Unity what each picture is: a colour, a normal map or numbers. Only changes what is not so yet.</summary>
        internal static void EnsureImports()
        {
            Facts facts = ReadFacts();
            if (facts == null) return;
            foreach (TextureFacts t in facts.textures)
            {
                var importer = AssetImporter.GetAtPath($"{Textures}/{t.name}") as TextureImporter;
                if (importer == null) continue;
                bool normal = t.name.EndsWith("_normal.png", StringComparison.Ordinal);
                bool colour = t.name.EndsWith("_color.png", StringComparison.Ordinal);
                bool strands = t.name.StartsWith("hair_color", StringComparison.Ordinal);
                bool tiles = t.name.StartsWith("weave", StringComparison.Ordinal);
                TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                TextureWrapMode wrap = tiles ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                int aniso = strands || tiles ? 4 : 2;
                if (importer.textureType == type && importer.sRGBTexture == colour && importer.wrapMode == wrap && importer.anisoLevel == aniso
                    && importer.mipMapsPreserveCoverage == strands) continue;
                importer.textureType = type;
                importer.sRGBTexture = colour;
                importer.wrapMode = wrap;
                importer.anisoLevel = aniso;
                importer.mipMapsPreserveCoverage = strands;
                if (strands) importer.alphaTestReferenceValue = HairCutoff;
                importer.SaveAndReimport();
            }
        }

        static Texture2D Picture(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Textures}/{file}.png");

        /// <summary>The seven materials by the names the model uses (made once, then kept as you left them). Null if a shader is missing.</summary>
        internal static Dictionary<string, Material> EnsureMaterials(bool low)
        {
            RageRoomSetup.EnsureFolder(Folder);
            var made = new Dictionary<string, Material>();
            foreach (string name in new[] { "skin_head", "skin_hands", "eyes", "hair", "shirt", "trousers", "shoes" })
            {
                string path = $"{Folder}/{name}{(low ? "_low" : "")}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                Material wanted = MakeMaterial(name, low);
                if (wanted == null) return null;
                if (m == null)
                {
                    m = wanted;
                    AssetDatabase.CreateAsset(m, path);
                }
                else
                {
                    // one made by an older run: the same asset, brought up to date
                    m.shader = wanted.shader;
                    m.CopyPropertiesFromMaterial(wanted);
                    EditorUtility.SetDirty(m);
                    UnityEngine.Object.DestroyImmediate(wanted);
                }
                made[name] = m;
            }
            return made;
        }

        internal const string LookPath = RageRoomSetup.Root + "/Resources/" + PlayerLook.ResourceName + ".asset";

        /// <summary>The asset the game loads the player's character from: made if it is missing, and pointed at what is there now.</summary>
        [MenuItem("Rage Room/Character/Connect The Player's Character", priority = 121)]
        internal static PlayerLook EnsureLook()
        {
            Dictionary<string, Material> high = EnsureMaterials(false), low = EnsureMaterials(true);
            var look = AssetDatabase.LoadAssetAtPath<PlayerLook>(LookPath);
            bool made = look == null;
            if (made) look = ScriptableObject.CreateInstance<PlayerLook>();
            look.body = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            look.arm = AssetDatabase.LoadAssetAtPath<GameObject>(ArmPath);
            look.facts = AssetDatabase.LoadAssetAtPath<TextAsset>(FactsPath);
            look.handSpec = AssetDatabase.LoadAssetAtPath<TextAsset>(HandsBuilder.SpecPath);
            if (high != null && low != null)
            {
                look.materials = new List<Material>(high.Values).ToArray();
                look.lightMaterials = new List<Material>(low.Values).ToArray();
            }
            if (made)
            {
                RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Resources");
                AssetDatabase.CreateAsset(look, LookPath);
            }
            else EditorUtility.SetDirty(look);
            AssetDatabase.SaveAssets();
            if (!look.IsComplete) Debug.LogError("Rage Room: the player's character is not complete, so there is no third person. Assets/Models/Character or Assets/_Project/Data/Hands lacks a file.");
            return look;
        }

        /// <summary>How far coloured light is pulled towards white on the skin, hair and clothes, so a neon room doesn't recolour them.</summary>
        const float SoftenColouredLight = 0.65f;
        /// <summary>Lifts the brown of the hair's picture, which reads as black in a dim room.</summary>
        static readonly Color HairColour = new Color(1.3f, 1.25f, 1.2f, 1f);

        /// <summary>The least light the hair's roots take. The model darkens them to a tenth, which is black on top of the head.</summary>
        const float HairRootLight = 0.55f;

        static Material MakeMaterial(string name, bool low)
        {
            bool skin = name.StartsWith("skin_", StringComparison.Ordinal), hair = name == "hair";
            Shader shader = Shader.Find(skin ? SkinShader : hair ? HairShader : ClothShader);
            if (shader == null) return null;
            var m = new Material(shader) { name = "Player " + name };
            if (skin)
            {
                string part = name == "skin_head" ? "head" : "hand";
                m.SetTexture("_BaseMap", Picture(part + "_color"));
                m.SetTexture("_BumpMap", Picture(part + "_normal"));
                m.SetTexture("_MaskMap", Picture(part + "_mask"));
                m.SetFloat("_Cheap", low ? 1f : 0f);
                m.SetFloat("_Soften", SoftenColouredLight);
                return m;
            }
            if (hair)
            {
                m.SetTexture("_BaseMap", Picture("hair_color"));
                m.SetTexture("_DataMap", Picture("hair_data"));
                m.SetFloat("_Cutoff", HairCutoff);
                m.SetFloat("_Soften", SoftenColouredLight);
                m.SetColor("_BaseColor", HairColour);
                m.SetFloat("_RootLight", HairRootLight);
                m.SetFloat("_Cheap", low ? 1f : 0f);
                return m;
            }
            m.SetTexture("_BaseMap", Picture(name == "eyes" ? "eye_color" : name + "_color"));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", name == "eyes" ? 0.93f : name == "shoes" ? 0.5f : 0.1f);
            m.SetFloat("_Soften", SoftenColouredLight);
            if (name == "eyes") return m;
            // the shirt's baked folds ripple evenly, which a light from the side draws as stripes
            m.SetFloat("_BumpScale", name == "shirt" ? 0.45f : 1f);
            m.SetTexture("_BumpMap", Picture(name + "_normal"));
            m.EnableKeyword("_NORMALMAP");
            if (name == "shoes" || low) return m;
            // the weave: a small normal map repeated over the cloth
            m.SetTexture("_DetailNormalMap", Picture("weave_normal"));
            m.SetFloat("_DetailNormalMapScale", 0.55f);
            m.SetFloat("_WeaveTiling", name == "shirt" ? 60f : 80f);
            m.EnableKeyword("_DETAIL_MULX2");
            return m;
        }

        /// <summary>Gives every renderer below 'root' our materials, by the names the model file has. False if one has no match.</summary>
        internal static bool Dress(GameObject root, Dictionary<string, Material> materials)
        {
            bool all = true;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    string name = slots[i] != null ? slots[i].name.Replace(" (Instance)", "") : "";
                    if (materials.TryGetValue(name, out Material m)) slots[i] = m;
                    else all = false;
                }
                r.sharedMaterials = slots;
            }
            return all;
        }

        // ---- Putting one in a scene -------------------------------------------------------------------------------------

        /// <summary>The character at the origin of 'parent' (or the scene), facing +Z, showing one level: "High", "Medium" or "Low".</summary>
        internal static GameObject Make(Transform parent, string level, Dictionary<string, Material> materials)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) return null;
            GameObject body = UnityEngine.Object.Instantiate(model);
            body.name = "Player Character";
            if (parent != null) body.transform.SetParent(parent, false);
            Dress(body, materials);
            ShowLevel(body, level);
            return body;
        }

        /// <summary>Shows the meshes whose name ends in the level, hides the others.</summary>
        internal static void ShowLevel(GameObject body, string level)
        {
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
                r.gameObject.SetActive(r.name.EndsWith("_" + level, StringComparison.Ordinal));
        }

        /// <summary>
        /// Bends the skeleton from its rest shape into a pose of the facts file. Turns are in the character's own axes and
        /// each is carried along by the bones above it, so it works whatever way the model's bones are oriented.
        /// </summary>
        internal static bool SetPose(GameObject body, Pose pose)
        {
            if (body == null || pose == null) return false;
            var turns = new Dictionary<string, Quaternion>();
            foreach (BoneTurn b in pose.bones) turns[b.bone] = new Quaternion(b.turn[0], b.turn[1], b.turn[2], b.turn[3]);
            Quaternion root = body.transform.rotation, toRoot = Quaternion.Inverse(root);
            var rest = new Dictionary<Transform, Quaternion>();
            foreach (Transform t in body.GetComponentsInChildren<Transform>(true)) rest[t] = toRoot * t.rotation;
            int found = 0;
            for (int i = 0; i < body.transform.childCount; i++) Bend(body.transform.GetChild(i), root, Quaternion.identity, rest, turns, ref found);
            return found == turns.Count;
        }

        static void Bend(Transform bone, Quaternion root, Quaternion carried, Dictionary<Transform, Quaternion> rest, Dictionary<string, Quaternion> turns, ref int found)
        {
            if (turns.TryGetValue(bone.name, out Quaternion turn)) { carried *= turn; found++; }
            bone.rotation = root * carried * rest[bone];
            for (int i = 0; i < bone.childCount; i++) Bend(bone.GetChild(i), root, carried, rest, turns, ref found);
        }

        internal static Pose FindPose(Facts facts, string name)
        {
            foreach (Pose p in facts.poses) if (p.name == name) return p;
            return null;
        }
    }
}
