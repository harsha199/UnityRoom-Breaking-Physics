using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// The room's look (Tools > Rage Room > 2 with NeonRoom and RoomLook): what lights it, how its surfaces are textured
/// and tiled, its reflections, haze and colour grade, and that rebuilding it never undoes your changes. The stand-in
/// draws nothing, so these check the scene and assets the tools make, not pixels: how it looks is for Unity to show.
/// </summary>
static class L_Look
{
    static readonly string[] Shells =
    {
        "Floor (concrete)", "Steel Throwing Wall", "Plywood Wall South", "Plywood Wall East", "Plywood Wall West", "Ceiling",
        "Plywood Wall East (south)", "Plywood Wall East (over the garage)", // 4.4: the east wall round the garage opening
    };

    static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{RoomLook.Folder}/{name}.mat");

    static IEnumerable<MeshRenderer> Tiles(GameObject shell)
        => shell.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.gameObject != shell);

    static IEnumerable<MeshRenderer> AllTiles() => Shells.SelectMany(name => Tiles(Sim.Find(name)));

    static float DistanceTo(Bounds b, Vector3 p)
    {
        var closest = new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), Mathf.Clamp(p.y, b.min.y, b.max.y), Mathf.Clamp(p.z, b.min.z, b.max.z));
        return (closest - p).magnitude;
    }

    static bool Has(GameObject go, StaticEditorFlags flags) => (GameObjectUtility.GetStaticEditorFlags(go) & flags) == flags;

    static void FreshProject()
    {
        Sim.Reset();
        FakeProject.Reset();
        ContentStandIns.ImportAll();
        WeaponModels.Import(); // the arsenal's models ship with the kit
        HandModel.Import();
    }

    /// <summary>
    /// A mesh's texture coordinates are world metres along its tangent frame: moving along a face by d metres moves
    /// U and V by the same d in the directions the tangent and bitangent point. Returns the world UV frame's errors.
    /// </summary>
    static void CheckMetres(MeshFilter filter, string what)
    {
        Mesh mesh = filter.sharedMesh;
        Transform t = filter.transform;
        Vector3[] v = mesh.vertices, n = mesh.normals;
        Vector4[] tan = mesh.tangents;
        Vector2[] uv = mesh.uv;
        int[] tris = mesh.triangles;
        T.Check(n.Length == v.Length && tan.Length == v.Length && uv.Length == v.Length, $"{what}: normals, tangents and UVs for every vertex");
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            int a = tris[i], b = tris[i + 1], c = tris[i + 2];
            Vector3 pa = t.TransformPoint(v[a]), pb = t.TransformPoint(v[b]), pc = t.TransformPoint(v[c]);
            Vector3 face = Vector3.Cross(pb - pa, pc - pa).normalized;
            T.Check(Vector3.Dot(face, t.TransformDirection(n[a]).normalized) > 0.999f,
                $"{what}: triangle {i / 3} winds clockwise seen from where its normal points (Unity's front face)");
            foreach (int k in new[] { b, c })
            {
                Vector3 d = t.TransformPoint(v[k]) - pa;
                Vector3 tangent = t.TransformDirection(new Vector3(tan[a].x, tan[a].y, tan[a].z)).normalized;
                Vector3 bitangent = Vector3.Cross(t.TransformDirection(n[a]).normalized, tangent) * tan[a].w;
                T.Near(uv[k].x - uv[a].x, Vector3.Dot(d, tangent), 1e-4f, $"{what}: U is metres along the tangent");
                T.Near(uv[k].y - uv[a].y, Vector3.Dot(d, bitangent), 1e-4f, $"{what}: V is metres along the bitangent");
            }
        }
    }

    [Test]
    static void L01_TheNeonLightsTheRoom_RedByTheSteelWall_BlueOverTheGlass()
    {
        Room.Build(play: false);
        T.Check(Sim.FindAll<Light>().All(l => l.type != LightType.Directional), "no sun in a closed room");
        T.Check(Sim.FindAll<Light>().Count(l => l.type == LightType.Rectangle && l.lightmapBakeType == LightmapBakeType.Baked) == 8,
            "eight ceiling panels, six in the room and two in the garage, all baked");
        List<Light> lights = Sim.FindAll<Light>().Where(l => l.type != LightType.Rectangle).ToList(); // area lights exist only in the bake
        T.Check(lights.Count == 13, $"13 lights: eleven neon lamps, the work light and the hanging lamp over the dining table ({lights.Count})"); // §6.10: bigger room, a lamp for each zone
        T.Check(lights.All(l => l.lightmapBakeType == LightmapBakeType.Mixed || l.transform.parent.name == "Lights"), "4.3: the work light and hanging lamp stay live; the neon lamps are baked (AH01)");
        Light[] shadowed = lights.Where(l => l.shadows != LightShadows.None).ToArray();
        T.Check(shadowed.Length == 1 && shadowed[0].type == LightType.Spot && shadowed[0].name.Contains("work light"),
            "one light casts shadows, the work light's spot: one shadow map (a point light would render six)");

        Color red = RoomLook.ColourOf(RoomLook.NeonRed), blue = RoomLook.ColourOf(RoomLook.NeonBlue);
        Light[] reds = lights.Where(l => l.color == red && l.transform.position.x < 7f).ToArray(); // the garage has its own
        Vector3 target = Sim.Find("Spray paint: target").transform.position;
        T.Check(reds.Length == 1 && reds[0].transform.position.z > 3f && (reds[0].transform.position - target).magnitude < 1.5f,
            "red light, by the steel wall, on the target");
        Vector3 glass = Vector3.zero;
        for (int i = 0; i < 3; i++) glass += Room.Get("Wine Bottle", i).transform.position / 3f; // the three bottles on the party table
        Light over = lights.Where(l => l.color == blue).OrderBy(l => (l.transform.position - glass).magnitude).First();
        Vector3 offset = over.transform.position - glass;
        T.Check(offset.y > 0.8f && new Vector2(offset.x, offset.z).magnitude < 0.3f, "blue light, right over the glassware");
        T.Check(red.r > 0.9f && red.g < 0.2f && blue.b > 0.9f && blue.r < 0.3f, "and they really are red and blue");

        // Each light shines in the colour of a tube near it.
        MeshRenderer[] tubes = Sim.Find("Neon").GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => r.sharedMaterial != null && r.sharedMaterial.IsKeywordEnabled("_EMISSION")).ToArray();
        foreach (Light light in lights.Where(l => l.type == LightType.Point && !l.name.Contains("hanging lamp"))) // the hanging lamp glows from its own globe, not a tube
            T.Check(tubes.Any(t => t.sharedMaterial.color == light.color && DistanceTo(t.bounds, light.transform.position) < 1.5f),
                $"{light.name}: a tube of its colour is right by it");
    }

    [Test]
    static void L02_NoTileIsLitByMoreLights_ThanURPLightsAnObjectWith()
    {
        Room.Build(play: false);
        int limit = FakeProject.MobilePipeline.maxAdditionalLightsCount; // 4: URP's default for Forward
        List<Light> lights = Sim.FindAll<Light>().Where(l => l.lightmapBakeType != LightmapBakeType.Baked).ToList(); // 4.3: baked lights cost nothing live
        T.Check(lights.Count == 2, "live: the work light and the hanging lamp");
        RoomBake.SetLamps(LightmapBakeType.Realtime); // and if the bake fails, the neon goes live at its short range: still at most 4 a tile
        lights = Sim.FindAll<Light>().Where(l => l.type != LightType.Rectangle).ToList();
        var histogram = new int[lights.Count + 1];
        int tiles = 0;
        foreach (string name in Shells)
            foreach (MeshRenderer tile in Tiles(Sim.Find(name)))
            {
                int reaching = lights.Count(l => DistanceTo(tile.bounds, l.transform.position) < l.range);
                histogram[reaching]++;
                tiles++;
                T.Check(reaching <= limit, $"{name}, {tile.name}: within reach of {reaching} lights; URP would drop all but {limit} and leave a seam");
            }
        T.Check(tiles == 318, $"318 tiles ({tiles})");
        T.Check(histogram[0] <= tiles / 4, $"hardly any tile is out of every light's reach ({histogram[0]})");
        T.Note("tiles by number of lights reaching them: " + string.Join(", ", histogram.Select((count, i) => $"{i}: {count}")));
    }

    [Test]
    static void L03_TheFloorReflectsTheRoom_FromABakedBoxProjectedProbe_AndMovingThingsGetBakedLight()
    {
        Room.Build(play: false);
        T.Check(Sim.FindAll<ReflectionProbe>().Count == 2, "a probe for the room and one for the garage");
        ReflectionProbe probe = Sim.FindAll<ReflectionProbe>().Single(p => p.name == NeonRoom.ReflectionProbeName);
        T.Check(probe.mode == ReflectionProbeMode.Custom && probe.boxProjection && probe.hdr,
            "one probe: captured once, box-projected (reflections line up with the walls), HDR (reflected neon still blooms)");
        var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(RoomLook.ReflectionsPath);
        T.Check(cubemap != null && probe.customBakedTexture == cubemap, "its capture is saved to a file and used");
        T.Check(FakeProject.ProbeBakes.Count == 2 && FakeProject.ProbeBakes.Count(b => b.probe == probe) == 1, "each captured once, when the room was built");
        T.Check(ShaderUtil.allowAsyncCompilation, "shader compilation is put back as it was after the capture");
        T.Check(probe.clearFlags == ReflectionProbeClearFlags.SolidColor && probe.backgroundColor == Color.black, "nothing outside the room: black");

        // Where URP blends probes, a surface within the blend distance of the box's edge would take part of its
        // reflection from the (black) sky: every inside face of the room must be further in than that.
        Bounds box = new Bounds(probe.transform.position + probe.center, probe.size);
        float margin = probe.blendDistance;
        float floor = Sim.Find("Floor (concrete)").GetComponent<Collider>().bounds.max.y;
        float ceiling = Sim.Find("Ceiling").GetComponent<Collider>().bounds.min.y;
        float steel = Sim.Find("Steel Throwing Wall").GetComponent<Collider>().bounds.min.z;
        float south = Sim.Find("Plywood Wall South").GetComponent<Collider>().bounds.max.z;
        float east = Sim.Find("Plywood Wall East").GetComponent<Collider>().bounds.min.x;
        float west = Sim.Find("Plywood Wall West").GetComponent<Collider>().bounds.max.x;
        T.Check(box.min.y <= floor - margin && box.max.y >= ceiling + margin && box.min.x <= west - margin && box.max.x >= east + margin
                && box.min.z <= south - margin && box.max.z >= steel + margin,
            $"the probe's box takes in the whole room, blend distance and all (box {box.min} to {box.max}, blend {margin})");
        T.Check(box.size.x - (east - west) <= 0.5f && box.size.y - (ceiling - floor) <= 0.5f,
            "and hugs it: box projection treats the box as the walls");

        LightProbeGroup group = Sim.FindAll<LightProbeGroup>().Single();
        Vector3[] probes = group.probePositions.Select(p => group.transform.TransformPoint(p)).ToArray();
        T.Check(probes.Length >= 50 && probes.All(p => p.y > floor && p.y < ceiling
                && ((p.x > west && p.x < east && p.z > south && p.z < steel) || (p.x > 7.2f && p.x < 13.2f && Mathf.Abs(p.z) < 3.2f))),
            $"{probes.Length} light probes, all inside the room or the garage");
        T.Check(probes.Min(p => p.y) < 0.5f && probes.Max(p => p.y) > 2.2f, "from near the floor (debris) to head height and above (swings)");
    }

    [Test]
    static void L04_TheColourGrade_IsAVolumeProfile_WithEveryOverrideSavedInItsFile()
    {
        Room.Build(play: false);
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(RoomLook.PostProcessingPath);
        Volume volume = Sim.FindAll<Volume>().Single();
        T.Check(profile != null && volume.isGlobal && volume.sharedProfile == profile, "one global volume, using the kit's profile");
        List<Object> stored = FakeProject.SubAssets.TryGetValue(RoomLook.PostProcessingPath, out List<Object> inFile) ? inFile : new List<Object>();
        T.Check(profile.components.Count == 7 && profile.components.All(stored.Contains),
            "all 7 overrides are saved inside the profile's file (otherwise they'd be gone when Unity restarts)");

        T.Check(profile.TryGet(out Bloom bloom) && bloom.threshold.overrideState && bloom.threshold.value >= 1f && bloom.intensity.value > 0.5f,
            "bloom, on what's brighter than white only: neon, sparks, the hit flash");
        T.Check(profile.TryGet(out Tonemapping tone) && tone.mode.overrideState && tone.mode.value == TonemappingMode.ACES, "ACES tone mapping");
        T.Check(profile.TryGet(out ColorAdjustments grade) && grade.contrast.value > 0f, "a little more contrast");
        T.Check(profile.TryGet(out SplitToning split) && split.shadows.value.b > split.shadows.value.r && split.highlights.value.r > split.highlights.value.b,
            "teal in the shadows, warm in the highlights");
        T.Check(profile.TryGet(out Vignette vignette) && vignette.intensity.value > 0f && vignette.intensity.value <= 0.4f, "a vignette, not a tunnel");
        T.Check(profile.TryGet(out FilmGrain grain) && grain.intensity.value > 0f && grain.intensity.value <= 0.35f, "fine grain");
        T.Check(profile.TryGet(out ChromaticAberration fringe) && fringe.intensity.value <= 0.1f, "barely any lens fringing");
    }

    [Test]
    static void L05_Surfaces_WearTheirTextures_AtRealSize_WithTheSettingsEachUseNeeds()
    {
        Room.Build(play: false);
        foreach (string name in RoomLook.MaterialNames)
        {
            RoomLook.Get(name); // §6.10: the room's things are the free models with their own materials, so a palette material no one wears is made on demand
            Material m = Mat(name);
            T.Check(m != null && FakeProject.KeywordSetups.Contains(m), $"{name}: made, with URP's keywords and blend states set as its Inspector would");
        }

        Material rubber = Mat(RoomLook.Rubber);
        T.Check(rubber.shader.name == "Universal Render Pipeline/Lit" && rubber.GetTexture("_BaseMap").name == "Room43_Rubber_Albedo"
                && rubber.GetTexture("_BumpMap").name == "Room43_Rubber_Normal" && rubber.IsKeywordEnabled("_NORMALMAP"), "rubber mats: albedo and normal map"); // 4.3 (AH05)
        T.Near(rubber.GetTextureScale("_BaseMap").x, 0.5f, 1e-5f, "4.3: one repeat of the rubber tiles covers 2 m (Tiling 0.5)");
        T.Check(rubber.GetFloat("_SmoothnessTextureChannel") == 0f && rubber.IsKeywordEnabled("_METALLICSPECGLOSSMAP")
                && rubber.GetFloat("_Smoothness") == 1f, "4.3: gloss from the mask's alpha");
        T.Check(rubber.GetColor("_BaseColor") == Color.white, "the texture brings the colour");

        Material plywood = Mat(RoomLook.Plywood);
        Vector2 sheet = plywood.GetTextureScale("_BaseMap");
        T.Near(1f / sheet.x, 1.6f, 1e-3f, "wall boards: one repeat of the photo is 1.6 m wide"); // §6.10 photo texture
        T.Near(1f / sheet.y, 1.6f, 1e-3f, "and 1.6 m tall");

        Material steel = Mat(RoomLook.Steel);
        T.Check(steel.GetTexture("_MetallicGlossMap").name == "Room43_Steel_Mask" /* 4.3 */ && steel.IsKeywordEnabled("_METALLICSPECGLOSSMAP")
                && steel.GetFloat("_SmoothnessTextureChannel") == 0f, "steel: metal and polish from its map (bright scrapes, dull rust)");

        TextureImporter Importer(string texture) => (TextureImporter)(AssetImporter.GetAtPath($"{RoomLook.TextureFolder}/{texture}.png")
            ?? AssetImporter.GetAtPath($"{RoomLook.TextureFolder}/{texture}.jpg")); // 4.3: photo sets are JPG
        T.Check(Importer("Room43_Rubber_Normal").textureType == TextureImporterType.NormalMap, "normal maps are imported as normal maps");
        TextureImporter albedo = Importer("Room43_Rubber_Albedo");
        T.Check(albedo.sRGBTexture && !albedo.alphaIsTransparency && albedo.wrapMode == TextureWrapMode.Repeat,
            "albedo: colour (sRGB), alpha is smoothness (not transparency), repeats");
        T.Check(!Importer("Room43_Steel_Mask").sRGBTexture, "the metal map is numbers, not colour (linear)");
        TextureImporter graffiti = Importer("Room_Graffiti_Here");
        T.Check(graffiti.alphaIsTransparency && graffiti.wrapMode == TextureWrapMode.Clamp, "paint: alpha is transparency, clamped at the edges");

        Material neon = Mat(RoomLook.NeonRed);
        T.Check(neon.IsKeywordEnabled("_EMISSION") && neon.GetColor("_EmissionColor").maxColorComponent > 4f
                && (neon.globalIlluminationFlags & MaterialGlobalIlluminationFlags.BakedEmissive) != 0,
            "neon glows many times brighter than white (so it blooms), and lights the room when you bake");
        Material paint = Mat(RoomLook.PaintHere);
        T.Check(paint.IsKeywordEnabled("_EMISSION") && paint.GetTexture("_EmissionMap") == paint.GetTexture("_BaseMap")
                && paint.GetFloat("_BlendModePreserveSpecular") == 0f && !paint.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"),
            "spray paint glows faintly, only the letters, never the whole card");
        Material glass = Mat(RoomLook.GlassClear);
        T.Check(glass.GetFloat("_Surface") == 1f && glass.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"), "glass keeps its reflections bright however clear");
        Material haze = Mat(RoomLook.GlowRed);
        T.Check(haze.shader.name == "Universal Render Pipeline/Unlit" && haze.GetFloat("_Blend") == 2f && haze.GetFloat("_Cull") == 0f
                && haze.renderQueue == 3000, "haze: light added on top, seen from both sides");
    }

    [Test]
    static void L06_TheCamera_SeesInHDR_WithTheGrade_SmoothEdges_AndNoBanding()
    {
        Room.Build(play: false);
        Camera cam = Sim.FindAll<Camera>().Single();
        var data = cam.GetComponent<UniversalAdditionalCameraData>();
        T.Check(cam.allowHDR && data != null && data.renderPostProcessing, "HDR and post-processing");
        T.Check(data.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing && data.dithering, "SMAA edges, dithered gradients");
        T.Check(cam.clearFlags == CameraClearFlags.SolidColor && cam.backgroundColor == Color.black, "black beyond the room");
        T.Check(cam.nearClipPlane <= 0.05f && cam.farClipPlane >= 15f && cam.farClipPlane <= 100f,
            "close enough for the tool in your hand, far enough for the room, no further (depth precision for the paint)");
    }

    [Test]
    static void L07_Walls_FloorAndCeiling_AreTiled_FaceIn_AndTheirTexturesRunOnWithoutASeam()
    {
        Room.Build(play: false);
        var expected = new Dictionary<string, (int tiles, string material)>
        {
            ["Floor (concrete)"] = (140, RoomLook.FloorPatches), ["Ceiling"] = (140, RoomLook.Plywood), // §6.10: the room is 14 x 10 x 3 m
            ["Steel Throwing Wall"] = (4, RoomLook.Steel), ["Plywood Wall South"] = (14, RoomLook.Plywood),
            ["Plywood Wall East"] = (4, RoomLook.Plywood) /* north of the garage opening */, ["Plywood Wall West"] = (10, RoomLook.Plywood),
            ["Plywood Wall East (south)"] = (4, RoomLook.Plywood), ["Plywood Wall East (over the garage)"] = (2, RoomLook.Plywood),
        };
        Vector3 middle = new Vector3(0f, 1.5f, 0f);
        foreach (string name in Shells)
        {
            GameObject shell = Sim.Find(name);
            T.Check(shell.GetComponent<BoxCollider>() != null && shell.GetComponent<ImpactSurface>() != null && shell.GetComponent<MeshRenderer>() == null,
                $"{name}: one solid box that you hit and hear; you see its tiles");
            MeshRenderer[] tiles = Tiles(shell).ToArray();
            T.Check(tiles.Length == expected[name].tiles, $"{name}: {expected[name].tiles} tiles ({tiles.Length})");
            var uvAt = new Dictionary<(int, int, int), Vector2>();
            foreach (MeshRenderer tile in tiles)
            {
                string what = $"{name}, {tile.name}";
                T.Check(tile.sharedMaterial == Mat(expected[name].material), $"{what}: {expected[name].material}");
                T.Check(tile.GetComponent<Collider>() == null && Has(tile.gameObject, NeonRoom.Solid), $"{what}: visual only, static (batched, baked, reflected)");
                var filter = tile.GetComponent<MeshFilter>();
                T.Check(FakeProject.Unwrapped.Contains(filter.sharedMesh), $"{what}: has lightmap UVs");
                bool atlas = expected[name].material == RoomLook.FloorPatches; // its UVs pick atlas cells instead (AO01)
                if (!atlas) CheckMetres(filter, what);
                Vector3[] v = filter.sharedMesh.vertices;
                Vector2[] uv = filter.sharedMesh.uv;
                Vector3 normal = tile.transform.TransformDirection(filter.sharedMesh.normals[0]);
                T.Check(Vector3.Dot(normal, middle - tile.transform.TransformPoint(v[0])) > 0f, $"{what}: faces into the room");
                for (int i = 0; i < v.Length && !atlas; i++)
                {
                    Vector3 p = tile.transform.TransformPoint(v[i]);
                    var key = (Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                    if (uvAt.TryGetValue(key, out Vector2 neighbour))
                        T.Check((neighbour - uv[i]).magnitude < 1e-4f, $"{what}: where it meets its neighbour, the texture carries on");
                    else uvAt[key] = uv[i];
                }
            }
        }
        // Up is up: on walls V runs up, so plywood sheets stand upright and paint drips run down.
        MeshFilter wall = Tiles(Sim.Find("Plywood Wall East")).First().GetComponent<MeshFilter>();
        Vector4 tangent = wall.sharedMesh.tangents[0];
        Vector3 up = Vector3.Cross(wall.transform.TransformDirection(wall.sharedMesh.normals[0]), new Vector3(tangent.x, tangent.y, tangent.z)) * tangent.w;
        T.Check(up.y > 0.99f, "on a wall, V points up");
    }

    [Test]
    static void L08_Furniture_IsTexturedAtRealSize_WithTheGrainAlongItsLength()
    {
        Room.Build(play: false);
        GameObject[] pieces = Sim.FindAll<ImpactSurface>().Select(s => s.gameObject)
            .Where(g => g.name.StartsWith("Weapon Rack")) // §6.10: the desk, tables and shelves are now the free models; the pegboard is the one box left
            .ToArray();
        T.Check(pieces.Length == 1, $"the rack's pegboard ({pieces.Length})");
        foreach (GameObject piece in pieces)
        {
            var filter = piece.GetComponent<MeshFilter>();
            var solid = piece.GetComponent<BoxCollider>();
            T.Check(filter != null && solid != null && (filter.sharedMesh.bounds.size - solid.size).magnitude < 1e-4f && piece.transform.localScale == Vector3.one,
                $"{piece.name}: what you see is exactly what you hit");
            T.Check(Has(piece, NeonRoom.Furniture) && FakeProject.Unwrapped.Contains(filter.sharedMesh), $"{piece.name}: static, with lightmap UVs");
            CheckMetres(filter, piece.name);
        }
        // The grain (the texture's U) runs along each piece's longest side.
        foreach (string name in new[] { pieces[0].name })
        {
            GameObject piece = pieces.First(p => p.name == name);
            Mesh mesh = piece.GetComponent<MeshFilter>().sharedMesh;
            Vector3 size = piece.GetComponent<BoxCollider>().size;
            Vector3 length = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            Vector3[] normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            for (int i = 0; i < normals.Length; i++)
                if (Mathf.Abs(Vector3.Dot(normals[i], length)) < 0.5f) // a face the length runs along
                    T.Check(Mathf.Abs(Vector3.Dot(new Vector3(tangents[i].x, tangents[i].y, tangents[i].z), length)) > 0.99f,
                        $"{name}: grain along its length on every side");
        }
        T.Check(pieces[0].GetComponent<MeshRenderer>().sharedMaterial == Mat(RoomLook.StainedWood), "a stained-wood pegboard");
        // The weapons are their own models now, with the materials of their files (Q07 checks their shape): on the rack and in the hand.
        foreach (WeaponPickup slot in Sim.FindAll<WeaponPickup>())
            T.Check(slot.GetComponentsInChildren<MeshRenderer>(true).Length > 0, $"{slot.name}: shows its model");
        foreach (MeleeWeapon tool in Sim.FindAll<SwingController>().Single().loadout)
            T.Check(tool.GetComponentsInChildren<MeshRenderer>(true).Length > 0, $"{tool.name}: drawn with its model");
    }

    [Test]
    static void L09_Atmosphere_DarkHaze_NoSky_AndABakeSetupThatSuitsAPhone()
    {
        Room.Build(play: false);
        T.Check(RenderSettings.skybox == null && RenderSettings.ambientMode == AmbientMode.Flat && RenderSettings.ambientLight.maxColorComponent <= 0.35f, // 4.3.1: raised so nothing falls to black (AG07)
            "no sky; only a low fill so shadows aren't dead black");
        T.Check(RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared && RenderSettings.fogColor.maxColorComponent < 0.1f, "dark haze");
        float far = 1f - Mathf.Exp(-Mathf.Pow(8f * RenderSettings.fogDensity, 2f)); // URP's exponential-squared fog
        T.Check(far > 0.01f && far < 0.3f, $"the far side of the room sinks into it but stays visible ({far:P0} haze at 8 m)");

        LightingSettings bake = Lightmapping.lightingSettings;
        T.Check(bake == AssetDatabase.LoadAssetAtPath<LightingSettings>(RoomLook.LightingPath), "the scene uses the kit's bake setup");
        T.Check(bake.bakedGI && !bake.realtimeGI && bake.mixedBakeMode == MixedLightingMode.Shadowmask, "4.3: bounce light baked with a shadow mask, no realtime GI (AH02)");
        T.Check(bake.lightmapMaxSize <= 2048 && bake.directionalityMode == LightmapsMode.NonDirectional && bake.lightmapResolution <= 40f,
            "4.3: sharper, but still non-directional maps of at most 2048 that a phone reads cheaply (AH02)");
    }

    [Test]
    static void L10_Fixtures_GlowPaintAndDust_AreOutOfReach_FaceTheRoom_AndCostLittle()
    {
        Room.Build(play: false);
        foreach (string group in new[] { "Neon", "Lights", "Work Light (caged LED)", "Spray Paint", "Dust in the air" })
            T.Check(Sim.Find(group).GetComponentsInChildren<Collider>(true).Length == 0, $"{group}: nothing to bump into or hit");

        MeshRenderer[] tubes = Sim.Find("Neon").GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => r.name.StartsWith("Neon") || r.name.StartsWith("Blacklight")).ToArray();
        T.Check(tubes.Length == 13, $"twelve straight tubes (three in the garage) and the ring round the target ({tubes.Length})"); // §6.10: a tube for each zone
        T.Check(tubes.All(t => t.shadowCastingMode == ShadowCastingMode.Off && t.sharedMaterial.IsKeywordEnabled("_EMISSION") && Has(t.gameObject, NeonRoom.Glowing)
                && Has(t.gameObject, StaticEditorFlags.ContributeGI)), "tubes glow, cast no shadows, and (4.3) glow into the bake (AH01)");

        MeshRenderer[] cards = Sim.Find("Neon").GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Glow on the wall").ToArray();
        T.Check(cards.Length == 11 && cards.All(c => c.bounds.max.y < 3f && c.bounds.min.y > 0f), "each wall tube has its glow on the wall, none of it into the ceiling");

        MeshRenderer[] paint = Sim.Find("Spray Paint").GetComponentsInChildren<MeshRenderer>(true);
        T.Check(paint.Length == 4, "HERE, SMASH, BREAK and the target");
        foreach (MeshRenderer decal in paint)
        {
            Vector3 p = decal.transform.position, facing = -decal.transform.forward; // a quad shows its -z side
            bool onSide = Mathf.Abs(p.x) > 6.9f; // §6.10: the side walls are at x +-7; the end walls at z -5 and the steel plate's face at z 4.9
            Vector3 inward = onSide ? new Vector3(-Mathf.Sign(p.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(p.z));
            T.Check(Vector3.Dot(facing, inward) > 0.99f && decal.transform.up.y > 0.99f, $"{decal.name}: upright, facing into the room");
            float offWall = onSide ? 7f - Mathf.Abs(p.x) : (p.z > 0f ? 4.9f - p.z : 5f + p.z);
            T.Check(offWall > 0.005f && offWall < 0.03f, $"{decal.name}: just off its wall ({offWall * 100f:F1} cm)");
        }

        MeshRenderer[] shafts = Sim.Find("Work Light (caged LED)").GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Light in the haze").ToArray();
        T.Check(shafts.Length == 0, "4.2.1: no haze card under the work light (AG07)");

        ParticleSystem dust = Sim.Find("Dust in the air").GetComponent<ParticleSystem>();
        T.Check(dust.main.loop && dust.main.prewarm && dust.main.maxParticles <= 160, "dust: always there, at most 160 motes (the same density as the 8 x 8 room had at 100: §6.10)");
        Material mote = dust.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        T.Check(mote.shader.name == "Universal Render Pipeline/Particles/Simple Lit" && mote.GetFloat("_Blend") == 2f,
            "lit by the room and added on top, so a mote only shows where light falls");
    }

    [Test]
    static void L11_RebuildingTheRoom_MakesNothingNew_AndKeepsYourChanges()
    {
        Room.Build(play: false);
        Material rubber = Mat(RoomLook.Rubber);
        var yours = new Color(0.3f, 0.12f, 0.1f);
        rubber.SetColor("_BaseColor", yours);
        rubber.SetFloat("_Smoothness", 0.7f);
        int assets = FakeProject.Assets.Count, setups = FakeProject.KeywordSetups.Count;
        int stored = FakeProject.SubAssets.Sum(kv => kv.Value.Count);

        TestRoomBuilder.CreateTestRoom();
        T.Check(FakeProject.Assets.Count == assets && FakeProject.SubAssets.Sum(kv => kv.Value.Count) == stored, "nothing new made");
        T.Check(FakeProject.KeywordSetups.Count == setups, "no material set up again");
        T.Check(Mat(RoomLook.Rubber) == rubber && rubber.GetColor("_BaseColor") == yours && rubber.GetFloat("_Smoothness") == 0.7f,
            "your changes to a material are kept");
        T.Check(FakeProject.ProbeBakes.Count == 4 && FakeProject.ProbeBakes.All(b => b.path == RoomLook.ReflectionsPath || b.path == RoomLook.GarageReflectionsPath)
                && FakeProject.ProbeBakes.Select(b => b.path).Distinct().Count() == 2, "reflections re-captured into the same two files");
        T.Check(!FakeProject.Assets.Keys.Any(p => p.StartsWith(RageRoomSetup.Root + "/Generated/Materials/")), "nothing in v2's Generated/Materials");
        var names = new HashSet<string>(RoomLook.MaterialNames);
        string[] made = FakeProject.Assets.Keys.Where(p => p.StartsWith(RoomLook.Folder + "/") && p.EndsWith(".mat")).ToArray();
        T.Check(made.Length > 20 && made.All(p => names.Contains(System.IO.Path.GetFileNameWithoutExtension(p))),
            $"every room material lives in Generated/Room ({made.Length} made; the palette's others are made when something wears them)"); // §6.10
    }

    [Test]
    static void L12_GlassCracksWithASpiderweb_OldMarkersAreReplaced_ButOneOfYourOwnIsKept()
    {
        FreshProject();
        RageRoomSetup.SetupProject(false);
        RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Generated");
        GameObject v2 = PrefabUtility.SaveAsPrefabAsset(new GameObject("Crack Marker"), RageRoomSetup.Root + "/Generated/CrackMarker.prefab");
        BreakableMaterialProfile laminated = DefaultContent.Profile(DefaultContent.LaminatedGlass);
        laminated.crackDecalPrefab = v2;

        BreakableMaterialProfile glass = DefaultContent.Profile(DefaultContent.Glass);
        RageRoomSetup.EnsureFolder(RoomLook.Folder);
        GameObject v3 = PrefabUtility.SaveAsPrefabAsset(new GameObject("Crack Marker (placeholder)"), RoomLook.Folder + "/CrackMarker.prefab");
        glass.crackDecalPrefab = v3;

        TestRoomBuilder.CreateTestRoom();
        GameObject marker = laminated.crackDecalPrefab;
        T.Check(AssetDatabase.GetAssetPath(marker) == RoomLook.Folder + "/CrackSpider.prefab", "v2's marker is swapped for the spiderweb crack");
        T.Check(marker.GetComponent<MeshRenderer>().sharedMaterial == Mat(RoomLook.CrackLines), "drawn in the room's crack-lines material");
        T.Check(Mat(RoomLook.CrackLines).GetTexture("_BaseMap") != null, "which carries the spiderweb texture");
        T.Check(marker.GetComponent<Collider>() == null, "a marker has no collider of its own");
        T.Check(glass.crackDecalPrefab == marker, "plain glass (the glass floor, panes, bottles) cracks with it too, v3's glowing placeholder replaced");

        GameObject mine = PrefabUtility.SaveAsPrefabAsset(new GameObject("My Spiderweb Decal"), RageRoomSetup.Root + "/MySpiderweb.prefab");
        laminated.crackDecalPrefab = mine;
        TestRoomBuilder.CreateTestRoom();
        T.Check(laminated.crackDecalPrefab == mine, "a marker of your own is kept");
    }

    [Test]
    static void L13_Setup_SwitchesOnWhatTheLookNeeds_InEveryQualityLevel_AndSaysSo()
    {
        FreshProject();
        UniversalRenderPipelineAsset[] assets = { FakeProject.MobilePipeline, FakeProject.PcPipeline };
        foreach (UniversalRenderPipelineAsset asset in assets)
        {
            asset.supportsHDR = false;
            asset.additionalLightsRenderingMode = LightRenderingMode.Disabled;
            asset.supportsCameraOpaqueTexture = false;
        }
        RageRoomSetup.SetupProject(true);
        string report = FakeProject.Dialogs.Last();
        foreach (UniversalRenderPipelineAsset asset in assets)
        {
            T.Check(asset.supportsHDR && asset.reflectionProbeBoxProjection && asset.additionalLightsRenderingMode == LightRenderingMode.PerPixel,
                $"{asset.name}: HDR, box-projected reflections and per-pixel lights");
            T.Check(!asset.reflectionProbeBlending, $"{asset.name}: probe blending left as it was (one probe needs none)");
            T.Check(asset.supportsCameraOpaqueTexture, $"{asset.name}: the Opaque Texture the visor's drops bend (spec §6.14)");
            T.Check(report.Contains($"{asset.name}: turned on HDR, reflection probe box projection, per-pixel additional lights, Opaque Texture"), $"the report names {asset.name}");
        }
        RageRoomSetup.SetupProject(true);
        T.Check(!FakeProject.Dialogs.Last().Contains("RPAsset"), "the second time there's nothing to change");
    }

    [Test]
    static void L14_WithoutTheRoomTextures_PlainColoursAndOneWarning_ThenTheTexturesArriveAndAreUsed()
    {
        FreshProject();
        // A project the kit's Art/Room folder wasn't copied into.
        var missing = FakeProject.Assets.Where(kv => kv.Key.StartsWith(RoomLook.TextureFolder + "/")).ToList();
        var importers = missing.ToDictionary(kv => kv.Key, kv => FakeProject.Importers[kv.Key]);
        T.Check(missing.Count == 43, $"the kit has 43 room textures ({missing.Count})"); // + the three hit marks; 4.3: + six photo sets of three // + the floor atlas (three); §6.11: photo concrete, wall boards and shelf wood; HERE for RAGE
        foreach (var kv in missing) { FakeProject.Assets.Remove(kv.Key); FakeProject.Importers.Remove(kv.Key); }
        typeof(RoomLook).GetField("s_warned", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false); // a fresh editor session

        TestRoomBuilder.CreateTestRoom();
        T.Check(Sim.Warnings.Count(w => w.Contains("room textures are missing")) == 1, "one warning, saying how to get them");
        Material rubber = Mat(RoomLook.Rubber);
        T.Check(rubber.GetTexture("_BaseMap") == null && rubber.GetColor("_BaseColor").maxColorComponent < 0.2f && rubber.GetFloat("_Smoothness") < 0.6f,
            "the floor is plain dark rubber, not white");
        T.Check(Mat(RoomLook.Plywood).GetColor("_BaseColor").maxColorComponent < 0.25f, "the walls plain black-ish");
        T.Check(Sim.Find("Spray Paint").GetComponentsInChildren<MeshRenderer>(true).Length == 0
                && !Sim.Find("Neon").GetComponentsInChildren<MeshRenderer>(true).Any(r => r.name == "Glow on the wall")
                && !Sim.Find("Work Light (caged LED)").GetComponentsInChildren<MeshRenderer>(true).Any(r => r.name == "Light in the haze"),
            "no paint or glow cards: without their textures they'd be flat glowing rectangles");
        T.Check(Sim.FindAll<Light>().Count(l => l.type != LightType.Rectangle) == 13
                && Sim.Find("Neon").GetComponentsInChildren<MeshRenderer>(true).Count(r => r.name.StartsWith("Neon")) == 12, // §6.10, + the garage's three
            "the neon and its light are there all the same");
        Sim.Errors.Clear();
        Sim.Warnings.Clear();

        // The textures arrive (copied in, or make_textures.py run), and Tools > Rage Room > 2 is run again.
        foreach (var kv in missing) { FakeProject.Assets[kv.Key] = kv.Value; FakeProject.Importers[kv.Key] = importers[kv.Key]; }
        TestRoomBuilder.CreateTestRoom();
        T.Check(rubber.GetTexture("_BaseMap") != null && rubber.GetColor("_BaseColor") == Color.white
                && rubber.GetFloat("_SmoothnessTextureChannel") == 0f && rubber.GetFloat("_Smoothness") == 1f // 4.3: gloss in the mask
                && rubber.IsKeywordEnabled("_METALLICSPECGLOSSMAP") && rubber.IsKeywordEnabled("_NORMALMAP"),
            "the floor gets its texture, colour, wetness and normal map");
        Material stained = Mat(RoomLook.StainedWood);
        T.Check(stained.GetTexture("_BaseMap") != null && stained.GetColor("_BaseColor").r < 0.5f && stained.GetColor("_BaseColor").r > 0.4f,
            "stained wood: the pine texture with its stain");
        T.Check(Sim.Find("Spray Paint").GetComponentsInChildren<MeshRenderer>(true).Length == 4, "and the paint is up");
        T.Check(Sim.Warnings.Count == 0, "no more warnings");
    }
}
