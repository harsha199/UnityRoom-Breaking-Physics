using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
#if RAGEROOM_URP
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The test room's look, as assets in Assets/_Project/Generated/Room: its materials (built from the textures in
    /// Assets/_Project/Art/Room, drawn by Tools/ContentGen/make_textures.py), the colour grade (a Volume Profile) and
    /// the light-baking setup (a Lighting Settings asset). It also switches on the few render-pipeline settings the
    /// look needs (Tools > Rage Room > 1 does that).
    ///
    /// The look is neon noir: a near-black room lit by neon. Red by the steel wall, blue over the glassware, magenta,
    /// cyan and blacklight on the other walls, a wet rubber floor that mirrors it all, and haze. Surfaces keep their
    /// real-world brightness (black paint reflects about 3% of light), so the neon does the lighting and the grade
    /// (bloom, ACES, teal shadows and warm highlights, grain) makes it look filmed.
    ///
    /// Same rule as the effects: anything that already exists is left alone. Edit the materials freely, or delete one
    /// to have Tools > Rage Room > 2 rebuild it.
    /// </summary>
    internal static class RoomLook
    {
        internal const string Folder = RageRoomSetup.Root + "/Generated/Room";
        internal const string TextureFolder = RageRoomSetup.Root + "/Art/Room";
        internal const string PostProcessingPath = Folder + "/RageRoom_PostProcessing.asset";
        internal const string LightingPath = Folder + "/RageRoom_Lighting.lighting";
        internal const string ReflectionsPath = Folder + "/RageRoom_Reflections.exr";
        internal const string GarageReflectionsPath = Folder + "/RageRoom_Reflections_Garage.exr";

        // ---- Materials (Folder/<name>.mat) ------------------------------------------------------------------
        // Room surfaces. Their textures repeat at real size: the room's meshes have UVs in metres, and each
        // material's Tiling is 1 / (the size one texture covers).
        internal const string Rubber = "Room_RubberMats";
        internal const string PoolTile = "Room_PoolTiles"; // 4.3: the pool's basin
        internal const string PoolWater = "Room43_Water"; // the pool's surface: clear pale aqua, glossy
        internal const string PoolCaustics = "Room43_Caustics"; // light rippling on the pool floor
        internal const string WetPrint = "Room43_WetPrint"; // 4.3: footprints out of the pool: darker, glossier concrete
        internal const string Concrete = "Room_Concrete"; // 4.3's floor: a photo of worn concrete (the floor wears FloorPatches now)
        internal const string FloorPatches = "Room_FloorPatches"; // the floor: an atlas of 15 Poly Haven floors (TestRoomBuilder.Floor.cs)
        internal const string Plywood = "Room_BlackPlywood";
        internal const string Steel = "Room_SteelPlate";
        internal const string StainedWood = "Room_StainedWood";
        // Things you smash: plain colours, so their broken pieces look right at any size.
        internal const string GlassGreen = "Room_Glass_Green";
        internal const string GlassAmber = "Room_Glass_Amber";
        internal const string GlassClear = "Room_Glass_Clear";
        internal const string Mirror = "Room_Mirror";
        internal const string Porcelain = "Room_Porcelain";
        internal const string RedCeramic = "Room_Ceramic_Red";
        internal const string Terracotta = "Room_Terracotta";
        internal const string BeigePlastic = "Room_Plastic_Beige";
        internal const string DarkPlastic = "Room_Plastic_Dark";
        // The tools in your hand: right in front of the camera, so clean and simple.
        internal const string ToolSteel = "Room_Tool_Steel";
        internal const string ToolAsh = "Room_Tool_Ash";
        internal const string ToolHickory = "Room_Tool_Hickory";
        // Fixtures: neon tubes, the work light, cages and wires, spray paint, haze.
        internal const string BlackMetal = "Room_BlackMetal";
        internal const string NeonRed = "Room_Neon_Red";
        internal const string NeonBlue = "Room_Neon_Blue";
        internal const string NeonMagenta = "Room_Neon_Magenta";
        internal const string NeonCyan = "Room_Neon_Cyan";
        internal const string Blacklight = "Room_Neon_Blacklight";
        internal const string WarmLed = "Room_LED_Warm";
        internal const string LampGlobe = "Room_Lamp_Globe"; // the hanging lamp's frosted globe (one of the free models), lit from inside
        internal const string CrackGlow = "Room_Crack";
        internal const string MarkDent = "Room_Mark_Dent", MarkSplinter = "Room_Mark_Splinter", MarkScuff = "Room_Mark_Scuff";
        internal const string CrackLines = "Room_Crack_Lines"; // the spiderweb a hard hit leaves in glass (Room_Crack_Spider)
        // Things that do something: spilt water (one material for every puddle) and a screen that is on (swapped into a monitor's glass).
        internal const string Water = "Room_Water";
        internal const string ScreenLit = "Room_Screen_Lit";
        internal const string PaintHere = "Room_Paint_Here";
        internal const string PaintSmash = "Room_Paint_Smash";
        internal const string PaintBreak = "Room_Paint_Break";
        internal const string PaintTarget = "Room_Paint_Target";
        internal const string GlowRed = "Room_Glow_Red";
        internal const string GlowBlue = "Room_Glow_Blue";
        internal const string GlowMagenta = "Room_Glow_Magenta";
        internal const string GlowCyan = "Room_Glow_Cyan";
        internal const string GlowViolet = "Room_Glow_Violet";
        internal const string ShaftWarm = "Room_Shaft_Warm";

        /// <summary>
        /// Surface: textured URP Lit. Plain: URP Lit, one colour. Glass: URP Lit, transparent, reflections kept bright.
        /// Neon: URP Lit that glows. Paint: a transparent decal that glows a little (fluorescent spray paint).
        /// Haze: URP Unlit, additive (glow around a tube, a light shaft).
        /// </summary>
        enum Kind { Surface, Plain, Glass, Neon, Paint, Haze }

        sealed class Spec
        {
            public string name;
            public Kind kind;
            public Color color = Color.white;  // base colour as the colour picker shows it (sRGB); alpha = opacity
            public Color plain = Color.white;  // textured surfaces: their average colour, shown while the texture is missing
            public float smoothness = 0.5f;    // textured surfaces: only used if their texture is missing
            public float metallic;
            public string albedo, normal, metalGloss;  // texture names in TextureFolder
            public Vector2 metres = Vector2.one;       // real size of one texture repeat
            public float glow;                         // emission: the colour times this, in linear light (neon ~6-8)
        }

        static readonly Spec[] Specs =
        {
            // 4.3: 2K photo-scanned sets from Poly Haven (CC0; Art/Room/credits_polyhaven_43.json). The mask holds metallic
            // (R), contact shadow (G) and gloss (A); the concrete's gloss has wet patches so the neon shows in the floor.
            new Spec { name = Rubber, kind = Kind.Surface, albedo = "Room43_Rubber_Albedo", normal = "Room43_Rubber_Normal", metalGloss = "Room43_Rubber_Mask",
                metres = new Vector2(2f, 2f), plain = new Color(0.15f, 0.15f, 0.15f), smoothness = 0.45f },
            new Spec { name = Concrete, kind = Kind.Surface, albedo = "Room43_Concrete_Albedo", normal = "Room43_Concrete_Normal", metalGloss = "Room43_Concrete_Mask",
                metres = new Vector2(3f, 3f), plain = new Color(0.3f, 0.3f, 0.3f), smoothness = 0.4f },
            // 15 floor sets in one 4 x 4 atlas (Tools/ContentGen/floor): the meshes' UVs address it, so one repeat is the whole atlas.
            new Spec { name = FloorPatches, kind = Kind.Surface, albedo = "FloorAtlas_Albedo", normal = "FloorAtlas_Normal", metalGloss = "FloorAtlas_Mask",
                plain = new Color(0.3f, 0.3f, 0.3f), smoothness = 0.4f },
            new Spec { name = Plywood, kind = Kind.Surface, albedo = "Room43_Wall_Albedo", normal = "Room43_Wall_Normal", metalGloss = "Room43_Wall_Mask",
                metres = new Vector2(1.6f, 1.6f), color = new Color(2f, 2f, 2f), plain = new Color(0.1f, 0.1f, 0.1f), smoothness = 0.25f }, // the picture is near black (25/255): lifted to dark paint
            new Spec { name = Steel, kind = Kind.Surface, albedo = "Room43_Steel_Albedo", normal = "Room43_Steel_Normal", metalGloss = "Room43_Steel_Mask",
                metres = new Vector2(2f, 2f), plain = new Color(0.47f, 0.47f, 0.48f), smoothness = 0.5f, metallic = 1f },
            new Spec { name = StainedWood, kind = Kind.Surface, albedo = "Room43_Shelf_Albedo", normal = "Room43_Shelf_Normal", metalGloss = "Room43_Shelf_Mask",
                metres = new Vector2(0.74f, 0.74f), color = new Color(0.45f, 0.32f, 0.24f), plain = new Color(0.34f, 0.19f, 0.09f), smoothness = 0.35f },
            new Spec { name = PoolTile, kind = Kind.Surface, albedo = "Room43_PoolTile_Albedo", normal = "Room43_PoolTile_Normal", metalGloss = "Room43_PoolTile_Mask",
                metres = new Vector2(1.5f, 1.5f), plain = new Color(0.8f, 0.82f, 0.82f), smoothness = 0.8f },
            new Spec { name = PoolWater, kind = Kind.Glass, color = new Color(0.1f, 0.46f, 0.5f, 0.32f), smoothness = 0.95f }, // clear pale aqua over white tiles, not a black mirror
            new Spec { name = PoolCaustics, kind = Kind.Paint, albedo = "Room43_Caustics", color = new Color(0.75f, 0.95f, 1f), glow = 0.3f, smoothness = 0.2f },
            new Spec { name = WetPrint, kind = Kind.Glass, color = new Color(0.02f, 0.02f, 0.02f, 0.45f), smoothness = 0.92f },
            new Spec { name = GlassGreen, kind = Kind.Glass, color = new Color(0.12f, 0.42f, 0.18f, 0.6f), smoothness = 0.96f },
            new Spec { name = GlassAmber, kind = Kind.Glass, color = new Color(0.5f, 0.27f, 0.06f, 0.65f), smoothness = 0.96f },
            new Spec { name = GlassClear, kind = Kind.Glass, color = new Color(0.8f, 0.88f, 0.92f, 0.25f), smoothness = 0.98f },
            new Spec { name = Mirror, kind = Kind.Plain, color = new Color(0.9f, 0.92f, 0.94f), smoothness = 1f, metallic = 1f },
            new Spec { name = Porcelain, kind = Kind.Plain, color = new Color(0.93f, 0.93f, 0.91f), smoothness = 0.88f },
            new Spec { name = RedCeramic, kind = Kind.Plain, color = new Color(0.72f, 0.1f, 0.08f), smoothness = 0.82f },
            new Spec { name = Terracotta, kind = Kind.Plain, color = new Color(0.72f, 0.36f, 0.2f), smoothness = 0.12f },
            new Spec { name = BeigePlastic, kind = Kind.Plain, color = new Color(0.78f, 0.74f, 0.64f), smoothness = 0.45f },
            new Spec { name = DarkPlastic, kind = Kind.Plain, color = new Color(0.08f, 0.08f, 0.09f), smoothness = 0.5f },

            new Spec { name = ToolSteel, kind = Kind.Plain, color = new Color(0.56f, 0.57f, 0.6f), smoothness = 0.62f, metallic = 1f },
            new Spec { name = ToolAsh, kind = Kind.Plain, color = new Color(0.72f, 0.55f, 0.36f), smoothness = 0.5f },
            new Spec { name = ToolHickory, kind = Kind.Plain, color = new Color(0.5f, 0.34f, 0.2f), smoothness = 0.4f },

            new Spec { name = BlackMetal, kind = Kind.Plain, color = new Color(0.04f, 0.04f, 0.045f), smoothness = 0.45f, metallic = 0.6f },
            new Spec { name = NeonRed, kind = Kind.Neon, color = new Color(1f, 0.1f, 0.08f), glow = 8f },
            new Spec { name = NeonBlue, kind = Kind.Neon, color = new Color(0.16f, 0.36f, 1f), glow = 7f },
            new Spec { name = NeonMagenta, kind = Kind.Neon, color = new Color(1f, 0.12f, 0.62f), glow = 6f },
            new Spec { name = NeonCyan, kind = Kind.Neon, color = new Color(0.1f, 0.85f, 1f), glow = 6f },
            new Spec { name = Blacklight, kind = Kind.Neon, color = new Color(0.5f, 0.24f, 1f), glow = 5f },
            new Spec { name = WarmLed, kind = Kind.Neon, color = new Color(1f, 0.82f, 0.62f), glow = 5f },
            new Spec { name = LampGlobe, kind = Kind.Neon, color = new Color(1f, 0.87f, 0.7f), glow = 2.2f, smoothness = 0.7f }, // softer than the bare LED
            new Spec { name = CrackGlow, kind = Kind.Neon, color = Color.white, glow = 0.6f },
            new Spec { name = CrackLines, kind = Kind.Paint, albedo = "Room_Crack_Spider", color = new Color(0.86f, 0.94f, 1f), glow = 0.45f, smoothness = 0.9f },
            new Spec { name = MarkDent, kind = Kind.Paint, albedo = "Room_Mark_Dent", color = Color.white, smoothness = 0.6f },
            new Spec { name = MarkSplinter, kind = Kind.Paint, albedo = "Room_Mark_Splinter", color = Color.white, smoothness = 0.15f },
            new Spec { name = MarkScuff, kind = Kind.Paint, albedo = "Room_Mark_Scuff", color = Color.white, smoothness = 0.25f },
            new Spec { name = Water, kind = Kind.Glass, color = new Color(0.55f, 0.75f, 0.88f, 0.3f), smoothness = 0.98f },
            new Spec { name = ScreenLit, kind = Kind.Neon, color = new Color(0.5f, 0.68f, 1f), glow = 1.4f, smoothness = 0.9f },

            new Spec { name = PaintHere, kind = Kind.Paint, albedo = "Room_Graffiti_Here", color = new Color(1f, 0.16f, 0.52f), glow = 1.4f, smoothness = 0.35f },
            new Spec { name = PaintSmash, kind = Kind.Paint, albedo = "Room_Graffiti_Smash", color = new Color(0.6f, 1f, 0.18f), glow = 1.2f, smoothness = 0.35f },
            new Spec { name = PaintBreak, kind = Kind.Paint, albedo = "Room_Graffiti_Break", color = new Color(0.2f, 0.82f, 1f), glow = 1.4f, smoothness = 0.35f },
            new Spec { name = PaintTarget, kind = Kind.Paint, albedo = "Room_Target", color = new Color(1f, 0.42f, 0.1f), glow = 1.1f, smoothness = 0.35f },

            new Spec { name = GlowRed, kind = Kind.Haze, albedo = "Room_Glow", color = new Color(1f, 0.1f, 0.08f, 0.55f) },
            new Spec { name = GlowBlue, kind = Kind.Haze, albedo = "Room_Glow", color = new Color(0.16f, 0.36f, 1f, 0.5f) },
            new Spec { name = GlowMagenta, kind = Kind.Haze, albedo = "Room_Glow", color = new Color(1f, 0.12f, 0.62f, 0.5f) },
            new Spec { name = GlowCyan, kind = Kind.Haze, albedo = "Room_Glow", color = new Color(0.1f, 0.85f, 1f, 0.45f) },
            new Spec { name = GlowViolet, kind = Kind.Haze, albedo = "Room_Glow", color = new Color(0.5f, 0.24f, 1f, 0.45f) },
            new Spec { name = ShaftWarm, kind = Kind.Haze, albedo = "Room_Shaft", color = new Color(1f, 0.85f, 0.7f, 0.1f) },
        };

        const string LitShader = "Universal Render Pipeline/Lit";
        const string UnlitShader = "Universal Render Pipeline/Unlit";

        /// <summary>Names of every material the room uses.</summary>
        internal static IEnumerable<string> MaterialNames
        {
            get { foreach (Spec spec in Specs) yield return spec.name; }
        }

        /// <summary>
        /// A room material's colour as the colour picker shows it, opaque: what a light that shines like that neon
        /// takes as its colour (Light.color is sRGB too). Magenta if the name is unknown.
        /// </summary>
        internal static Color ColourOf(string name)
        {
            Spec spec = System.Array.Find(Specs, s => s.name == name);
            if (spec == null) return Color.magenta;
            Color colour = spec.color;
            colour.a = 1f;
            return colour;
        }

        /// <summary>The named room material, built if it doesn't exist yet. Null if the name is unknown.</summary>
        internal static Material Get(string name)
        {
            Spec spec = System.Array.Find(Specs, s => s.name == name);
            if (spec == null)
            {
                Debug.LogError("Rage Room: there is no room material called " + name);
                return null;
            }

            string path = $"{Folder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                // 4.3: a surface still wearing the kit's 4.2 textures (or none) gets the photo sets; one you retextured is kept.
                if (IsMask(spec) && existing.shader != null && existing.shader.name == LitShader && WearsOldKitTexture(existing))
                {
                    ApplyTextures(existing, spec, onlyEmpty: false);
                    SetKeywords(existing, spec);
                    EditorUtility.SetDirty(existing);
                    return existing;
                }
                // Made before the textures were in the project: give it its textures now (and change nothing else).
                if (existing.shader != null && (existing.shader.name == LitShader || existing.shader.name == UnlitShader)
                    && ApplyTextures(existing, spec, onlyEmpty: true))
                {
                    SetKeywords(existing, spec);
                    EditorUtility.SetDirty(existing);
                }
                return existing;
            }

            Shader shader = Shader.Find(spec.kind == Kind.Haze ? UnlitShader : LitShader);
            bool urp = shader != null;
            if (!urp) shader = Shader.Find(spec.kind == Kind.Haze ? "Sprites/Default" : "Standard"); // not a URP project
            if (shader == null) return null;

            RageRoomSetup.EnsureFolder(Folder);
            var material = new Material(shader) { name = name };
            if (urp) SetUp(material, spec);
            else material.color = spec.kind == Kind.Surface ? spec.plain : spec.color;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static bool IsMask(Spec spec) => spec.metalGloss != null && spec.metalGloss.EndsWith("_Mask");

        static bool WearsOldKitTexture(Material material)
        {
            Texture current = material.GetTexture("_BaseMap");
            if (current == null) return true;
            string path = AssetDatabase.GetAssetPath(current);
            return path.StartsWith(TextureFolder + "/Room_");
        }

        static void SetBaseColour(Material material, Color colour)
        {
            material.SetColor("_BaseColor", colour);
            material.color = colour; // the same property in URP; also what a non-URP fallback reads
        }

        static void SetUp(Material material, Spec spec)
        {
            // A textured surface starts as its plain average colour; its texture, if it's there, brings the real one.
            SetBaseColour(material, spec.kind == Kind.Surface ? spec.plain : spec.color);
            if (spec.kind == Kind.Haze)
            {
                // Light added on top of what's behind it, seen from both sides: haze has no front.
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 2f);   // BaseShaderGUI.BlendMode.Additive
                material.SetFloat("_Cull", 0f);    // UnityEngine.Rendering.CullMode.Off
                ApplyTextures(material, spec, onlyEmpty: false);
                SetKeywords(material, spec);
                return;
            }

            material.SetFloat("_Smoothness", spec.smoothness);
            material.SetFloat("_Metallic", spec.metallic);
            if (spec.kind == Kind.Glass || spec.kind == Kind.Paint)
            {
                material.SetFloat("_Surface", 1f); // Transparent
                material.SetFloat("_Blend", 0f);   // Alpha
                // Glass keeps its reflections at full strength however clear it is. Paint must not: with this on,
                // its glow would ignore the alpha and the whole quad would light up as a rectangle.
                material.SetFloat("_BlendModePreserveSpecular", spec.kind == Kind.Glass ? 1f : 0f);
            }
            if (spec.glow > 0f)
            {
                // [HDR] colours are stored in linear light, so 'glow' is how many times brighter than white it is.
                material.SetColor("_EmissionColor", spec.color.linear * spec.glow);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            ApplyTextures(material, spec, onlyEmpty: false);
            SetKeywords(material, spec);
        }

        /// <summary>
        /// Puts the spec's textures on the material (only into empty slots if onlyEmpty). When a textured surface gets
        /// its textures, they bring its colour (unless you changed the plain stand-in colour) and its smoothness (albedo
        /// alpha, or the metallic map's alpha: wet puddles, polished scrapes); until then it has a plain colour and a
        /// constant smoothness. Returns whether anything changed.
        /// </summary>
        static bool ApplyTextures(Material material, Spec spec, bool onlyEmpty)
        {
            bool albedoSet = false, normalSet = false, metalSet = false;
            bool decal = spec.kind == Kind.Paint || spec.kind == Kind.Haze;
            Texture2D albedo = Texture(spec.albedo, decal ? Use.Decal : Use.Colour);
            if (albedo != null && (!onlyEmpty || material.GetTexture("_BaseMap") == null))
            {
                material.SetTexture("_BaseMap", albedo);
                if (spec.kind == Kind.Paint) material.SetTexture("_EmissionMap", albedo); // the paint glows, not the quad
                albedoSet = true;
            }
            if (decal) return albedoSet;

            if (!onlyEmpty) material.SetTextureScale("_BaseMap", new Vector2(1f / spec.metres.x, 1f / spec.metres.y));
            Texture2D normal = Texture(spec.normal, Use.Normal);
            if (normal != null && (!onlyEmpty || material.GetTexture("_BumpMap") == null))
            {
                material.SetTexture("_BumpMap", normal);
                normalSet = true;
            }
            Texture2D metalGloss = Texture(spec.metalGloss, Use.Data);
            if (metalGloss != null && (!onlyEmpty || material.GetTexture("_MetallicGlossMap") == null))
            {
                material.SetTexture("_MetallicGlossMap", metalGloss); // red = metallic, alpha = smoothness
                if (IsMask(spec)) material.SetTexture("_OcclusionMap", metalGloss); // 4.3 masks: green = contact shadow
                metalSet = true;
            }

            if (spec.kind == Kind.Surface)
            {
                if (albedoSet && material.GetColor("_BaseColor") == spec.plain) SetBaseColour(material, spec.color);
                // Only when the texture holding the smoothness has just arrived, so a _Smoothness you set is kept.
                if (spec.metalGloss != null ? metalSet : albedoSet)
                {
                    material.SetFloat("_SmoothnessTextureChannel", spec.metalGloss != null ? 0f : 1f); // 0 = Metallic Alpha, 1 = Albedo Alpha
                    material.SetFloat("_Smoothness", 1f); // scales the texture's smoothness
                }
            }
            return albedoSet || normalSet || metalSet;
        }

        /// <summary>Keywords, blend states and render queue, set exactly as URP's material Inspector would.</summary>
        static void SetKeywords(Material material, Spec spec)
        {
#if RAGEROOM_URP
            if (spec.kind == Kind.Haze) BaseShaderGUI.SetMaterialKeywords(material); // what URP's Unlit Inspector does
            else BaseShaderGUI.SetMaterialKeywords(material, LitGUI.SetMaterialKeywords);
#endif
        }

        // ---- Textures --------------------------------------------------------------------------------------

        /// <summary>
        /// Colour: albedo (sRGB, alpha = smoothness, so not "alpha is transparency"). Normal: a normal map.
        /// Data: linear numbers (metallic, smoothness). Decal: paint and haze cards (alpha is transparency, clamped).
        /// </summary>
        enum Use { Colour, Normal, Data, Decal }

        /// <summary>One of the kit's room textures, with the import settings its use needs. Null if it's missing.</summary>
        static Texture2D Texture(string name, Use use)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string path = $"{TextureFolder}/{name}.png";
            if (AssetImporter.GetAtPath(path) == null && AssetImporter.GetAtPath($"{TextureFolder}/{name}.jpg") != null)
                path = $"{TextureFolder}/{name}.jpg"; // 4.3's photo sets: JPG colour and normal maps
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                TextureImporterType type = use == Use.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool srgb = use == Use.Colour || use == Use.Decal;
                bool alphaIsTransparency = use == Use.Decal;
                TextureWrapMode wrap = use == Use.Decal ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                const int aniso = 4; // floors and walls are mostly seen at a glancing angle
                if (importer.textureType != type || (use != Use.Normal && importer.sRGBTexture != srgb)
                    || importer.alphaIsTransparency != alphaIsTransparency || importer.wrapMode != wrap || importer.anisoLevel != aniso)
                {
                    importer.textureType = type;
                    if (use != Use.Normal) importer.sRGBTexture = srgb;
                    importer.alphaIsTransparency = alphaIsTransparency;
                    importer.wrapMode = wrap;
                    importer.anisoLevel = aniso;
                    importer.SaveAndReimport();
                }
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) WarnMissing(path);
            return texture;
        }

        static bool s_warned; // one warning for the lot, once per editor session

        static void WarnMissing(string path)
        {
            if (s_warned) return;
            s_warned = true;
            Debug.LogWarning($"Rage Room: room textures are missing (the first: {path}), so the room is built with plain " +
                             "colours and without its spray paint and glow. Copy the kit's Assets/_Project/Art folder into your " +
                             "project, or run Tools/ContentGen/make_textures.py, then run Tools > Rage Room > 2 again.");
        }

        // ---- Baking ------------------------------------------------------------------------------------------

        /// <summary>
        /// How Window > Rendering > Lighting > Generate Lighting bakes the room: lights stay live (so swings and flying
        /// debris catch them) and only their bounce light and the soft shadow in corners are baked. Low resolution,
        /// because bounce light is soft anyway: a 256 px lightmap or so, which phones read cheaply.
        /// </summary>
        internal static LightingSettings Lighting()
        {
            var existing = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            if (existing != null)
            {
                if (existing.mixedBakeMode == MixedLightingMode.IndirectOnly && Mathf.Abs(existing.lightmapResolution - 16f) < 1e-4f
                    && existing.lightmapMaxSize == 1024)
                {
                    SetBake(existing); // the 4.2 setup, untouched: 4.3's replaces it
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssets();
                }
                return existing;
            }

            RageRoomSetup.EnsureFolder(Folder);
            var settings = new LightingSettings { name = "RageRoom_Lighting" };
            SetBake(settings);
            AssetDatabase.CreateAsset(settings, LightingPath);
            return settings;
        }

        /// <summary>
        /// 4.3: sharp enough to read on a phone held close. 40 texels a metre over the room's ~430 m2 of static surface
        /// is about 1.2 M texels: one 2048 map with room to spare (about 4 MB compressed with the shadow mask).
        /// Shadowmask: the work light's shadow is baked for what stays still and drawn live only for what moves.
        /// </summary>
        static void SetBake(LightingSettings settings)
        {
            settings.bakedGI = true;
            settings.realtimeGI = false;                                  // Enlighten: not needed, costly on phones
            settings.mixedBakeMode = MixedLightingMode.Shadowmask;
            settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU; // falls back to the CPU by itself
            settings.lightmapResolution = 40f;
            settings.lightmapMaxSize = 2048;
            settings.lightmapPadding = 2;
            settings.directionalityMode = LightmapsMode.NonDirectional;   // half the memory; bounce light has little direction
            settings.lightmapCompression = LightmapCompression.HighQuality;
            settings.ao = true;                                           // contact shadows where things meet
            settings.aoMaxDistance = 0.5f;
            settings.directSampleCount = 32;
            settings.indirectSampleCount = 256;
            settings.environmentSampleCount = 64;
            settings.maxBounces = 3;
        }

        // ---- Colour grade ------------------------------------------------------------------------------------

#if RAGEROOM_URP
        /// <summary>
        /// The grade, as a Volume Profile: ACES tone mapping, soft bloom on what's brighter than white (neon, sparks,
        /// the hit flash), a touch more contrast and colour, teal shadows and warm highlights, a light vignette and a
        /// little grain. 4.2.1 made it calmer and brighter (the 4.2 grade crushed the room on a phone); a 4.2 grade
        /// still at its old values is rewritten, and one someone changed is kept.
        /// </summary>
        internal static VolumeProfile PostProcessing()
        {
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProcessingPath);
            if (existing != null)
            {
                if (IsOldGrade(existing))
                {
                    SetGrade(existing);
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssets();
                }
                return existing;
            }

            RageRoomSetup.EnsureFolder(Folder);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "RageRoom_PostProcessing";
            AssetDatabase.CreateAsset(profile, PostProcessingPath);
            Add<Tonemapping>(profile);
            Add<Bloom>(profile);
            Add<ColorAdjustments>(profile);
            Add<SplitToning>(profile);
            Add<Vignette>(profile);
            Add<FilmGrain>(profile);
            Add<ChromaticAberration>(profile);
            SetGrade(profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        /// <summary>The 4.2 grade, untouched: its bloom, exposure and fringing exactly as 4.2 made them.</summary>
        static bool IsOldGrade(VolumeProfile profile) =>
            profile.TryGet(out Bloom bloom) && profile.TryGet(out ColorAdjustments colour) && profile.TryGet(out ChromaticAberration fringe)
            && profile.TryGet(out Tonemapping _) && profile.TryGet(out SplitToning _) && profile.TryGet(out Vignette _) && profile.TryGet(out FilmGrain _)
            && Mathf.Abs(bloom.intensity.value - 1.4f) < 1e-4f && Mathf.Abs(colour.postExposure.value - 0.35f) < 1e-4f
            && Mathf.Abs(fringe.intensity.value - 0.06f) < 1e-4f;

        static void SetGrade(VolumeProfile profile)
        {
            profile.TryGet(out Tonemapping tonemapping);
            tonemapping.mode.Override(TonemappingMode.ACES);

            profile.TryGet(out Bloom bloom);
            bloom.threshold.Override(1.2f);     // only HDR brights: the neon tubes, sparks, the hit flash
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.5f);

            profile.TryGet(out ColorAdjustments colour);
            colour.postExposure.Override(0.9f);
            colour.contrast.Override(8f);
            colour.saturation.Override(6f);

            profile.TryGet(out SplitToning split);
            split.shadows.Override(new Color(0.4f, 0.47f, 0.56f));
            split.highlights.Override(new Color(0.58f, 0.52f, 0.46f));
            split.balance.Override(-10f);

            profile.TryGet(out Vignette vignette);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.45f);

            profile.TryGet(out FilmGrain grain);
            grain.type.Override(FilmGrainLookup.Thin2);
            grain.intensity.Override(0.08f);
            grain.response.Override(0.8f);

            profile.TryGet(out ChromaticAberration fringe);
            fringe.intensity.Override(0f);       // it blurred text and edges on a phone
        }

        /// <summary>Adds an override and stores it inside the profile's file, as the Volume Inspector does.</summary>
        static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component = profile.Add<T>();
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
#endif

        // ---- Render pipeline -----------------------------------------------------------------------------------

        /// <summary>
        /// Switches on what the look needs in every URP asset the project uses (the default one and each quality
        /// level's): HDR (neon brighter than white, so bloom can make it glow), reflection-probe box projection (the
        /// wet floor's reflections line up with the walls) and per-pixel extra lights (the neon). Probe blending is
        /// left as it is: the room has one probe. Writes what it changed to the report.
        /// </summary>
        internal static void EnsurePipeline(StringBuilder report)
        {
#if RAGEROOM_URP
            var assets = new List<UniversalRenderPipelineAsset>();
            void Consider(RenderPipelineAsset asset)
            {
                if (asset is UniversalRenderPipelineAsset urp && !assets.Contains(urp)) assets.Add(urp);
            }
            Consider(GraphicsSettings.defaultRenderPipeline);
            for (int i = 0; i < QualitySettings.names.Length; i++) Consider(QualitySettings.GetRenderPipelineAssetAt(i));

            foreach (UniversalRenderPipelineAsset asset in assets)
            {
                // Some of these only have internal setters, so they're set as the Inspector does: by serialized field.
                var serialized = new SerializedObject(asset);
                var changes = new List<string>();
                TurnOn(serialized, "m_SupportsHDR", "HDR", changes);
                TurnOn(serialized, "m_ReflectionProbeBoxProjection", "reflection probe box projection", changes);
                SerializedProperty lights = serialized.FindProperty("m_AdditionalLightsRenderingMode");
                if (lights != null && lights.intValue == (int)LightRenderingMode.Disabled)
                {
                    lights.intValue = (int)LightRenderingMode.PerPixel;
                    changes.Add("per-pixel additional lights");
                }
                TurnOn(serialized, "m_RequireOpaqueTexture", "Opaque Texture", changes); // the safety visor's drops bend what it copies (§6.14)
                if (changes.Count == 0) continue;
                serialized.ApplyModifiedProperties();
                report.AppendLine($"- {asset.name}: turned on {string.Join(", ", changes)}");
            }
            if (assets.Count == 0)
                report.AppendLine("- This project doesn't use URP, so the room will look flat: no HDR, bloom or colour grade.");
#endif
        }

#if RAGEROOM_URP
        static void TurnOn(SerializedObject serialized, string field, string label, List<string> changes)
        {
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null || property.boolValue) return;
            property.boolValue = true;
            changes.Add(label);
        }
#endif
    }
}
