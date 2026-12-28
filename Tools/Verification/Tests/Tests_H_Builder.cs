using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Tools > Rage Room > 3. Build Breakable From Selection, fed with stand-ins for Blender exports.</summary>
static class H_Builder
{
    const string Breakables = "Assets/_Project/Prefabs/Breakables/";
    const string Fractured = "Assets/_Project/Prefabs/Fractured/";

    static BreakableMaterialProfile Profile(string name)
        => AssetDatabase.LoadAssetAtPath<BreakableMaterialProfile>($"Assets/_Project/ScriptableObjects/Materials/{name}.asset");

    static void NewProject()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
    }

    /// <summary>A one-mesh model, as imported from an FBX: pivot at its base, not marked readable.</summary>
    static GameObject IntactModel(string name, Vector3 size)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = Mesh.Box(size, new Vector3(0f, size.y * 0.5f, 0f), name);
        go.AddComponent<MeshRenderer>();
        return FakeProject.ImportModel($"Assets/Models/{name}.fbx", go);
    }

    /// <summary>The same shape cut into a grid of pieces, each its own object with its own pivot (like Cell Fracture output).</summary>
    static GameObject FracturedModel(string name, Vector3 size, int nx, int ny, int nz, Vector3 offset = default)
    {
        var root = new GameObject(name);
        var cell = new Vector3(size.x / nx, size.y / ny, size.z / nz);
        for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
                for (int z = 0; z < nz; z++)
                {
                    var piece = new GameObject($"{name}_cell_{x}{y}{z}");
                    piece.transform.SetParent(root.transform, false);
                    piece.transform.localPosition = offset + new Vector3(-size.x * 0.5f + (x + 0.5f) * cell.x, (y + 0.5f) * cell.y, -size.z * 0.5f + (z + 0.5f) * cell.z);
                    piece.AddComponent<MeshFilter>().sharedMesh = Mesh.Box(cell * 0.98f, Vector3.zero, piece.name);
                    piece.AddComponent<MeshRenderer>();
                }
        return FakeProject.ImportModel($"Assets/Models/{name}.fbx", root);
    }

    static void RunTool(params Object[] selection)
    {
        Selection.objects = selection;
        FakeProject.Dialogs.Clear();
        T.CallStatic(typeof(BreakableBuilder), "BuildFromSelection");
    }

    [Test]
    static void H01_TwoModels_BecomeAReadyToSmashPrefab()
    {
        NewProject();
        var size = new Vector3(0.08f, 0.3f, 0.08f);
        GameObject intact = IntactModel("WineBottle", size);
        GameObject fractured = FracturedModel("WineBottle_Fractured", size, 2, 4, 2);
        RunTool(intact, fractured);

        GameObject piecesPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Fractured + "WineBottle_Fractured.prefab");
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Breakables + "WineBottle.prefab");
        T.Check(piecesPrefab != null && prefab != null, "both prefabs were created");
        T.Check(FakeProject.Dialogs.Count == 1 && FakeProject.Dialogs[0].Contains("wine") && !FakeProject.Dialogs[0].Contains("WARNING"), "the tool reported what it guessed, with no warning");

        var set = piecesPrefab.GetComponent<FragmentSet>();
        T.Check(set != null && set.Count == 16, "16 pieces in the fractured prefab");
        T.Near(set.Fragments.Sum(f => f.VolumeFraction), 1f, 1e-4f, "piece volume shares add up to 1");
        T.Check(set.Fragments.All(f => Mathf.Abs(f.VolumeFraction - 1f / 16f) < 1e-4f), "each equal piece is measured as 1/16 of the volume");
        foreach (Fragment f in set.Fragments)
        {
            var collider = f.GetComponent<MeshCollider>();
            T.Check(collider != null && collider.convex && collider.sharedMesh != null, "each piece has a convex mesh collider");
            T.Check(f.GetComponent<Rigidbody>() == null, "and no rigidbody of its own (pieces ride on group bodies)");
            T.Check(f.LocalMass.mass > 0f, "and its shape's mass properties");
        }
        BreakGraph graph = AssetDatabase.LoadAssetAtPath<BreakGraph>(Fractured + "WineBottle_Fractured_Graph.asset");
        T.Check(graph != null && set.Graph == graph, "the glue graph is saved beside the fractured prefab and wired to it");
        T.Check(graph.pieces.Length == 16 && BreakGraphJson.Validate(graph) == null, $"one graph piece per fragment, and a valid graph ({BreakGraphJson.Validate(graph)})");
        T.Check(graph.bonds.Length == 1 * 4 * 2 + 2 * 3 * 2 + 2 * 4 * 1, $"neighbouring pieces are glued face to face ({graph.bonds.Length} bonds)");

        var breakable = prefab.GetComponent<Breakable>();
        var body = prefab.GetComponent<Rigidbody>();
        T.Check(breakable != null && breakable.profile == Profile("Glass"), "the intact prefab is a Breakable made of Glass (guessed from 'wine')");
        T.Check(breakable.fracturedPrefab == set, "wired to its fractured prefab");
        T.Near(body.mass, 0.5f, 1e-4f, "with a wine bottle's real mass (kg)");
        T.Check(body.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative, "and continuous collision detection");
        T.Check(prefab.transform.lossyScale == Vector3.one, "its root is at scale 1");
        var hull = prefab.GetComponentInChildren<MeshCollider>(true);
        T.Check(hull != null && hull.convex, "it has a convex collider around the model");
        T.Check(((ModelImporter)AssetImporter.GetAtPath("Assets/Models/WineBottle.fbx")).isReadable, "the model was made readable so colliders can be built");
        T.Check(intact.GetComponent<Collider>() == null && intact.GetComponent<Breakable>() == null, "the original model was not modified");

        // Use it: drop the prefab into a scene, press Play, break it.
        Sim.NewScene();
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.position = new Vector3(2f, 1f, 3f);
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        Sim.Step();
        Breakable live = instance.GetComponent<Breakable>();
        live.Break(new ImpactInfo { point = instance.transform.position, normal = Vector3.back, damageImpulse = 5f });
        List<Fragment> pieces = Sim.FindAll<Fragment>().Where(f => f.gameObject.activeInHierarchy).ToList();
        T.Check(pieces.Count == 16 && instance.GetComponentsInChildren<Renderer>().Where(r => r.GetComponent<Fragment>() == null).All(r => !r.enabled),
            "in play, breaking it swaps it for its 16 pieces");
        T.Near(pieces.Select(p => p.Body).Distinct().Sum(b => b.mass), 0.5f, 0.01f, "which together weigh 0.5 kg");
        var where = new Bounds(new Vector3(2f, 1.15f, 3f), size + Vector3.one * 0.002f);
        T.Check(pieces.All(p => where.Contains(p.transform.position)), "and sit exactly where the intact bottle was");
    }

    [Test]
    static void H02_ModelsThatDoNotLineUp_AreFlagged()
    {
        NewProject();
        var size = new Vector3(0.26f, 0.02f, 0.26f);
        GameObject intact = IntactModel("DinnerPlate", size);
        GameObject fractured = FracturedModel("DinnerPlate_Fractured", size, 3, 1, 3, new Vector3(0.5f, 0f, 0f)); // moved in Blender before exporting
        RunTool(intact, fractured);
        T.Check(FakeProject.Dialogs.Single().Contains("WARNING") && FakeProject.Dialogs[0].Contains("line up"), "the tool warns that the two models don't line up");
        T.Check(Sim.Warnings.Any(w => w.Contains("don't line up")), "and logs it");
        var breakable = AssetDatabase.LoadAssetAtPath<Breakable>(Breakables + "DinnerPlate.prefab");
        T.Check(breakable != null && breakable.profile == Profile("Ceramic"), "the prefab is still built (Ceramic, from 'plate')");
    }

    [Test]
    static void H03_FracturedModelAlone_BuildsJustTheFracturedPrefab()
    {
        NewProject();
        GameObject fractured = FracturedModel("Vase_Fractured", new Vector3(0.2f, 0.4f, 0.2f), 2, 3, 2);
        RunTool(fractured);
        T.Check(AssetDatabase.LoadAssetAtPath<FragmentSet>(Fractured + "Vase_Fractured.prefab") != null, "the fractured prefab is built");
        T.Check(AssetDatabase.LoadAssetAtPath<FragmentSet>(Fractured + "Vase_Fractured.prefab").Graph != null, "with its glue graph");
        T.Check(!FakeProject.Assets.Keys.Any(k => k.StartsWith(Breakables)), "no intact prefab is invented");
        T.Check(FakeProject.Dialogs.Single().Contains("select the intact model"), "and the tool says how to get the complete breakable next time");

        // running it again doesn't overwrite the first result
        RunTool(fractured);
        T.Check(FakeProject.Assets.ContainsKey(Fractured + "Vase_Fractured 1.prefab"), "a second run creates a new file instead of overwriting");
    }

    [Test]
    static void H04_WrongSelection_ExplainsWhatToSelect()
    {
        NewProject();
        GameObject a = IntactModel("Mug", Vector3.one * 0.1f), b = IntactModel("Jar", Vector3.one * 0.1f);
        int before = FakeProject.Assets.Count;
        RunTool(a, b); // two intact models, nothing fractured
        T.Check(FakeProject.Dialogs.Single().Contains("select the two model files"), "the tool explains what to select");
        T.Check(FakeProject.Assets.Count == before, "and creates nothing");
        RunTool();
        T.Check(FakeProject.Assets.Count == before, "an empty selection creates nothing either");
    }

    [Test]
    static void H05_NamesAreMappedToSensibleMaterialsAndMasses()
    {
        MethodInfo guessFor = typeof(BreakableBuilder).GetMethod("GuessFor", BindingFlags.Static | BindingFlags.NonPublic);
        (string profile, float mass, float strength) Guess(string name)
        {
            object guess = guessFor.Invoke(null, new object[] { name, null });
            Type t = guess.GetType();
            return ((string)t.GetField("profile").GetValue(guess), (float)t.GetField("mass").GetValue(guess), (float)t.GetField("strength").GetValue(guess));
        }
        var expected = new (string name, string profile, float mass)[]
        {
            ("WineBottle_01", "Glass", 0.5f), ("beer_bottle", "Glass", 0.3f), ("MasonJar", "Glass", 0.4f), ("DrinkingGlass", "Glass", 0.25f),
            ("Tall Vase", "Glass", 1.5f), ("Wall_Mirror", "Glass", 6f), ("Car Windshield", "Laminated_Glass", 13f),
            ("DinnerPlate", "Ceramic", 0.6f), ("coffee-mug", "Ceramic", 0.35f), ("Teacup", "Ceramic", 0.2f), ("GardenGnome", "Ceramic", 2f),
            ("Toilet", "Porcelain_Heavy", 35f), ("bathroom_sink", "Porcelain_Heavy", 20f), ("TerracottaPot", "Terracotta", 1f),
            ("OfficePrinter", "Electronics", 10f), ("Keyboard", "Electronics", 0.9f), ("old monitor", "Electronics", 7f), ("DeskPhone", "Electronics", 1f), ("AlarmClock", "Electronics", 0.4f),
            ("PineCrate", "Wood_Light", 3f), ("Pallet", "Wood_Light", 15f), ("AcousticGuitar", "Wood_Light", 2.2f),
            ("WoodenChair", "Wood_Heavy", 5f), ("Stool", "Wood_Heavy", 3f), ("HollowDoor", "Wood_Heavy", 12f), ("SmallDesk", "Wood_Heavy", 20f),
        };
        var wrong = new List<string>();
        foreach (var e in expected)
        {
            var g = Guess(e.name);
            if (g.profile != e.profile || Math.Abs(g.mass - e.mass) > 1e-4f) wrong.Add($"{e.name} -> {g.profile} {g.mass} kg (expected {e.profile} {e.mass})");
        }
        T.Check(wrong.Count == 0, "every item in the design brief maps to the right material and a real-world mass: " + string.Join("; ", wrong));
        T.Check(Guess("Keyboard").strength < 0.5f && Guess("Tall Vase").strength > 1.5f, "flimsy things get a lower strength, thick ones a higher one");
        T.Check(Guess("Mystery_Object").profile == "Ceramic", "an unrecognised name falls back to something sensible");
        T.Note($"{expected.Length} item names from the brief mapped correctly");
    }

    [Test]
    static void H06_AManifestsMaterialAndMass_WinOverTheNameGuess()
    {
        // "table" alone would guess 20 kg of heavy wood; the pipeline measured a 3-6 kg steel table (spec §6.13: real values).
        NewProject();
        string manifest = Item("metal_side_table", "breakable", "Metal", "Steel", 3f, 6f, new Vector3(0.4f, 0.5f, 0.4f),
                               Row(4, 0.04f)); // four steel blocks of 4 cm: 2 kg of steel, so it's raised to the range's 3 kg
        GameObject whole = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsFolder + "metal_side_table/metal_side_table.fbx");
        GameObject pieces = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsFolder + "metal_side_table/metal_side_table_Fractured.fbx");
        RunTool(whole, pieces);

        var breakable = AssetDatabase.LoadAssetAtPath<Breakable>(Breakables + "metal_side_table.prefab");
        T.Check(breakable != null && breakable.profile == Profile("Metal"), "menu 3 builds it from its manifest: Metal, not the 'table' guess of Wood_Heavy");
        var body = breakable.GetComponent<RealBody>();
        T.Check(body != null && body.material == RealMaterial.Steel, "made of real steel");
        T.Near(breakable.GetComponent<Rigidbody>().mass, 3f, 1e-3f, "with the manifest's mass range (3 kg), not the guessed 20 kg");
        T.Check(FakeProject.Dialogs.Count == 1 && FakeProject.Dialogs[0].Contains("manifest"), "and the dialog says it used the item's manifest");
    }

    [Test]
    static void H07_AProjectSetUpBeforeTheMetalPreset_GetsIt_WithSoundsAndSparks_FromTheBuilderAlone()
    {
        NewProject();
        T.Check(FakeProject.Assets.Remove("Assets/_Project/ScriptableObjects/Materials/Metal.asset"), "(set up by an older kit: no Metal preset yet)");
        var size = new Vector3(0.5f, 0.9f, 0.5f);
        RunTool(IntactModel("metal_trash_can", size), FracturedModel("metal_trash_can_Fractured", size, 1, 2, 2));

        BreakableMaterialProfile metal = Profile("Metal");
        var breakable = AssetDatabase.LoadAssetAtPath<Breakable>(Breakables + "metal_trash_can.prefab");
        T.Check(metal != null && breakable != null && breakable.profile == metal, "the builder makes the missing Metal preset and uses it");
        T.Check(metal.breakSounds.HasClips && metal.breakSounds.clips.All(c => c.name.StartsWith("Metal_Clang")), "it clangs");
        T.Check(metal.hitEffect != null && metal.hitEffect.name == FxContent.Sparks, "and sparks, without running Setup again");
        T.Check(FakeProject.Dialogs.Single().Contains("Metal"), "the dialog says it guessed Metal");
    }

    [Test]
    static void H08_AMetalBinsSmallHandles_FlyOffAsPieces_SteelNeverTurnsToCrumbs()
    {
        NewProject();
        GameObject intact = IntactModel("metal_trash_can", new Vector3(0.5f, 0.9f, 0.5f));
        // Body, lid and two riveted side handles, each handle under 0.2% of the volume, like the Poly Haven bin's.
        var root = new GameObject("metal_trash_can_Fractured");
        void Piece(string name, Vector3 size, Vector3 centre)
        {
            var piece = new GameObject($"metal_trash_can_{name}");
            piece.transform.SetParent(root.transform, false);
            piece.transform.localPosition = centre;
            piece.AddComponent<MeshFilter>().sharedMesh = Mesh.Box(size, Vector3.zero, piece.name);
            piece.AddComponent<MeshRenderer>();
        }
        Piece("body", new Vector3(0.44f, 0.78f, 0.5f), new Vector3(0f, 0.39f, 0f));
        Piece("lid", new Vector3(0.5f, 0.12f, 0.5f), new Vector3(0f, 0.84f, 0f));
        Piece("handle_left", new Vector3(0.03f, 0.06f, 0.2f), new Vector3(-0.235f, 0.6f, 0f));
        Piece("handle_right", new Vector3(0.03f, 0.06f, 0.2f), new Vector3(0.235f, 0.6f, 0f));
        RunTool(intact, FakeProject.ImportModel("Assets/Models/metal_trash_can_Fractured.fbx", root));

        var set = AssetDatabase.LoadAssetAtPath<FragmentSet>(Fractured + "metal_trash_can_Fractured.prefab");
        T.Check(set.Fragments.Where(f => f.name.Contains("handle")).All(f => f.VolumeFraction < 0.002f), "(each handle is a tiny share of the volume)");

        Sim.NewScene();
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Breakables + "metal_trash_can.prefab"));
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        Sim.Step();
        instance.GetComponent<Breakable>().Break(new ImpactInfo { point = new Vector3(0.25f, 0.6f, 0f), normal = Vector3.left, damageImpulse = 20f });
        List<Fragment> pieces = Sim.FindAll<Fragment>().Where(f => f.gameObject.activeInHierarchy).ToList();
        T.Check(pieces.Count == 4 && pieces.Count(p => p.name.Contains("handle")) == 2,
            $"a hard blow knocks the lid and both handles off as solid pieces, none turned to sparks ({pieces.Count} pieces)");
        T.Check(pieces.All(p => p.Body != null && !p.Body.isKinematic && p.Body.mass > 0f), "each one a real, falling piece of steel");
    }

    [Test]
    static void H09_ACeilingLamp_HangsWhereYouPutIt_UntilItBreaks_ThenItsPiecesFall()
    {
        NewProject();
        var size = new Vector3(0.3f, 0.3f, 0.3f);
        RunTool(IntactModel("modern_ceiling_lamp_01", size), FracturedModel("modern_ceiling_lamp_01_Fractured", size, 2, 2, 2));
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Breakables + "modern_ceiling_lamp_01.prefab");
        T.Check(prefab.GetComponent<Rigidbody>().isKinematic, "a ceiling lamp is fixed in place (kinematic), so it doesn't drop when you press Play");
        T.Check(FakeProject.Dialogs.Single().Contains("hangs from the ceiling"), "the dialog says so");

        RunTool(IntactModel("desk_lamp_arm_01", size), FracturedModel("desk_lamp_arm_01_Fractured", size, 1, 2, 2));
        T.Check(!AssetDatabase.LoadAssetAtPath<Rigidbody>(Breakables + "desk_lamp_arm_01.prefab").isKinematic, "a desk lamp isn't: you can knock it over");

        Sim.NewScene();
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.position = new Vector3(0f, 2.6f, 0f);
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        for (int i = 0; i < 30; i++) Sim.Step();
        T.Near(instance.transform.position.y, 2.6f, 1e-4f, "it stays where you hung it");
        instance.GetComponent<Breakable>().Break(new ImpactInfo { point = new Vector3(0f, 2.75f, -0.15f), normal = Vector3.forward, damageImpulse = 5f });
        List<Fragment> pieces = Sim.FindAll<Fragment>().Where(f => f.gameObject.activeInHierarchy).ToList();
        T.Check(pieces.Count == 8 && pieces.All(p => !p.Body.isKinematic), "smashed, its pieces fall");
    }

    /// <summary>
    /// The models' materials as Unity's FBX import makes them (one per model file, as each FBX embeds its own): they
    /// share a colour map and a normal map, and both textures are imported as plain textures.
    /// </summary>
    static (string normal, string colour) Textured(params GameObject[] models)
    {
        string normal = $"Assets/Models/textures/{models[0].name}_nor_gl_2k.exr", colour = $"Assets/Models/textures/{models[0].name}_diff_2k.jpg";
        Texture2D normalMap = FakeProject.ImportTexture(normal), colourMap = FakeProject.ImportTexture(colour);
        foreach (GameObject model in models)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = model.name };
            material.SetTexture("_BaseMap", colourMap);
            material.SetTexture("_BumpMap", normalMap);
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = material;
        }
        return (normal, colour);
    }

    [Test]
    static void H10_TheTextureAModelUsesAsItsNormalMap_IsImportedAsANormalMap_SoItShadesRight()
    {
        NewProject();
        var size = new Vector3(0.2f, 0.4f, 0.2f);
        GameObject intact = IntactModel("ceramic_vase_01", size), fractured = FracturedModel("ceramic_vase_01_Fractured", size, 2, 2, 2);
        var (normal, colour) = Textured(intact, fractured);
        RunTool(intact, fractured);

        var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normal);
        T.Check(normalImporter.textureType == TextureImporterType.NormalMap, "the normal map is imported as a normal map (Unity's FBX import leaves it a plain texture)");
        T.Check(FakeProject.Reimports(normal) == 1, $"the change is applied, once, though both models use it (re-imported {FakeProject.Reimports(normal)}x)");
        T.Check(((TextureImporter)AssetImporter.GetAtPath(colour)).textureType == TextureImporterType.Default && FakeProject.Reimports(colour) == 0,
            "the colour map is left as it is");
    }

    // ---------------------------------------------------------------------------------- items with a manifest (4.0)

    const string ModelsFolder = "Assets/Models/Modelled/";

    static string F(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    static string V(Vector3 v) => $"{{\"x\": {F(v.x)}, \"y\": {F(v.y)}, \"z\": {F(v.z)}}}";

    /// <summary>Piece centres for <paramref name="n"/> cubes of edge <paramref name="edge"/> stacked up from the floor.</summary>
    static (Vector3[] centres, float edge) Row(int n, float edge)
        => (Enumerable.Range(0, n).Select(i => new Vector3(0f, (i + 0.5f) * edge, 0f)).ToArray(), edge);

    /// <summary>
    /// An item folder as the Blender pipeline writes it (manifest, break graph) with box stand-ins for its two FBX files.
    /// Breakables get one cube piece per centre, glued in a row. Returns the manifest's path.
    /// </summary>
    static string Item(string id, string kind, string preset, string real, float lo, float hi, Vector3 size,
        (Vector3[] centres, float edge) pieces = default, string bodyClass = "Default", bool rolls = false, float dragCd = 1.05f,
        float dragArea = 0.01f, int phoneMax = 2048)
    {
        string folder = ModelsFolder + id;
        bool breaks = kind == "breakable";
        Vector3 min = new Vector3(-size.x * 0.5f, 0f, -size.z * 0.5f), max = new Vector3(size.x * 0.5f, size.y, size.z * 0.5f);
        string json = $@"{{""version"": 1, ""id"": ""{id}"", ""displayName"": ""{id}"", ""source"": ""modelled:{id}"", ""licence"": ""CC0"",
  ""kind"": ""{kind}"", ""material"": ""{preset}"", ""realMaterial"": ""{real}"", ""massKg"": {F(hi)}, ""massRange"": [{F(lo)}, {F(hi)}],
  ""boundsMin"": {V(min)}, ""boundsMax"": {V(max)}, ""bodyClass"": ""{bodyClass}"", ""rolls"": {(rolls ? "true" : "false")},
  ""rollRadius"": {F(rolls ? size.x * 0.5f : 0f)}, ""dragCd"": {F(dragCd)}, ""dragArea"": {F(dragArea)}, ""flutters"": false,
  ""shell"": [""{id}_Shell""], ""pieces"": {(breaks ? $"\"{id}_Fractured.fbx\"" : "null")}, ""graph"": {(breaks ? $"\"{id}.break.json\"" : "null")},
  ""interior"": {(breaks ? "\"glass\"" : "null")}, ""anchor"": ""none"", ""phoneTextureMax"": {phoneMax}, ""weapon"": null}}";
        FakeProject.ImportText($"{folder}/{id}.model.json", json);
        if (breaks)
        {
            var p = pieces.centres;
            float vol = pieces.edge * pieces.edge * pieces.edge;
            string piecesJson = string.Join(",\n", p.Select((c, i) =>
                $@"{{""name"": ""{id}_piece_{i:000}"", ""centroid"": {V(c)}, ""volume"": {F(vol)}, ""chunk"": 0, ""anchor"": false, ""material"": """"}}"));
            string bondsJson = string.Join(",\n", Enumerable.Range(0, p.Length - 1).Select(i =>
                $@"{{""a"": {i}, ""b"": {i + 1}, ""area"": {F(pieces.edge * pieces.edge)}, ""centroid"": {V((p[i] + p[i + 1]) * 0.5f)}, ""normal"": {V((p[i + 1] - p[i]).normalized)}, ""between"": false}}"));
            FakeProject.ImportText($"{folder}/{id}.break.json",
                $@"{{""version"": 1, ""name"": ""{id}"", ""material"": ""{real}"", ""size"": {V(size)}, ""pieces"": [{piecesJson}], ""bonds"": [{bondsJson}]}}");
        }
        T.Check(ContentStandIns.Import($"{folder}/{id}.model.json"), $"(stand-ins for {id})");
        return $"{folder}/{id}.model.json";
    }

    static GameObject Build(string manifestPath, out bool built, out string problem)
    {
        T.Check(ItemBuilder.TryLoad(manifestPath, out ModelManifest m, out string error), $"the manifest reads ({error})");
        return ItemBuilder.EnsureItem(m, out built, out problem);
    }

    static bool Readable(string path) => ((ModelImporter)AssetImporter.GetAtPath(path)).isReadable;

    [Test]
    static void H11_AnItemsManifest_GivesItsPrefabTheRealMaterialMassShellAndBody()
    {
        NewProject();
        string jar = Item("test_jar", "breakable", "Glass", "Glass", 0.3f, 0.6f, new Vector3(0.1f, 0.15f, 0.1f), Row(4, 0.0342f),
                          bodyClass: "SmallDebris", rolls: true, dragCd: 0.8f, dragArea: 0.012f);
        string crate = Item("test_crate", "breakable", "Wood_Light", "Pine", 2f, 6f, new Vector3(0.4f, 0.3f, 0.3f), Row(4, 0.12f));

        GameObject jarPrefab = Build(jar, out bool built, out string problem);
        T.Check(jarPrefab != null && built && problem == null, $"the jar is built ({problem})");
        var breakable = jarPrefab.GetComponent<Breakable>();
        var real = jarPrefab.GetComponent<RealBody>();
        var body = jarPrefab.GetComponent<Rigidbody>();
        T.Check(breakable.profile == Profile("Glass") && real.material == RealMaterial.Glass, "its preset and real material come from the manifest");
        T.Check(body.mass >= 0.3f && body.mass <= 0.6f && Mathf.Abs(real.massProperties.mass - body.mass) < 1e-4f,
            $"its mass is measured from its pieces and lies in the real range 0.3-0.6 kg ({body.mass:F3} kg)");
        T.Check(real.bodyClass == BodyClass.SmallDebris && real.rolls && Mathf.Abs(real.rollRadius - 0.05f) < 1e-5f, "body class and rolling from the manifest");
        T.Check(Mathf.Abs(real.dragCoefficient - 0.8f) < 1e-6f && Mathf.Abs(real.dragArea - 0.012f) < 1e-6f, "and its drag");
        Transform shell = jarPrefab.GetComponentsInChildren<Transform>(true).SingleOrDefault(t => t.name == "test_jar_Shell");
        T.Check(shell != null && shell.GetComponent<MeshCollider>() is MeshCollider hull && hull.convex && hull.sharedMesh != null,
            "its collision shell is a convex mesh collider");
        T.Check(shell.GetComponent<Renderer>() == null, "and the shell is never drawn");
        T.Check(jarPrefab.GetComponentsInChildren<Collider>(true).All(c => c.transform == shell), "it's the only collider on the whole item");
        T.Check(breakable.fracturedPrefab != null && breakable.fracturedPrefab.Count == 4 && breakable.graph == breakable.fracturedPrefab.Graph
                && breakable.graph.pieces.Length == 4, "it breaks into its 4 pieces, glued by its break graph");
        T.Check(breakable.fracturedPrefab.Fragments.All(f => f.LocalMass.mass > 0f && f.GetComponent<MeshCollider>().convex), "each piece weighs something and has a convex collider");
        T.Check(!Readable(ModelsFolder + "test_jar/test_jar.fbx") && !Readable(ModelsFolder + "test_jar/test_jar_Fractured.fbx"),
            "glass can't be cut, so its meshes stay GPU-only (no Read/Write)");

        GameObject cratePrefab = Build(crate, out built, out problem);
        T.Check(cratePrefab != null && built && cratePrefab.GetComponent<Breakable>().profile == Profile("Wood_Light"), $"the crate is built ({problem})");
        T.Check(Readable(ModelsFolder + "test_crate/test_crate.fbx") && Readable(ModelsFolder + "test_crate/test_crate_Fractured.fbx"),
            "a blade can cut wood, so the crate's meshes keep Read/Write for slicing");

        body.mass = 0.55f; // the owner tunes the prefab
        GameObject again = Build(jar, out built, out problem);
        T.Check(again == jarPrefab && !built && Mathf.Abs(again.GetComponent<Rigidbody>().mass - 0.55f) < 1e-6f, "building again keeps the prefab the owner changed");
    }

    [Test]
    static void H12_SmallItemsTextures_AreCappedAt1024OnIPhone_LargerOnesKeep2048()
    {
        NewProject();
        string small = Item("test_cup", "breakable", "Ceramic", "Porcelain", 0.1f, 0.5f, new Vector3(0.09f, 0.1f, 0.09f), Row(2, 0.04f), phoneMax: 1024);
        string large = Item("test_cabinet", "breakable", "Wood_Heavy", "Oak", 5f, 40f, new Vector3(0.6f, 0.9f, 0.4f), Row(2, 0.25f), phoneMax: 2048);
        Texture2D Paint(string id, string texture, Texture2D shared)
        {
            Texture2D own = FakeProject.ImportTexture($"{ModelsFolder}{id}/textures/{texture}");
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = id };
            material.SetTexture("_BaseMap", own);
            material.SetTexture("_OcclusionMap", shared);
            foreach (string model in new[] { $"{id}.fbx", $"{id}_Fractured.fbx" })
                foreach (MeshRenderer r in AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsFolder}{id}/{model}").GetComponentsInChildren<MeshRenderer>(true))
                    r.sharedMaterial = material;
            return own;
        }
        Texture2D sharedMap = FakeProject.ImportTexture(ModelsFolder + "shared_ao_2k.jpg");
        Paint("test_cup", "cup_diff_2k.jpg", sharedMap);
        Paint("test_cabinet", "cabinet_diff_2k.jpg", sharedMap);
        TextureImporterPlatformSettings Phone(string path) => ((TextureImporter)AssetImporter.GetAtPath(path)).GetPlatformTextureSettings("iPhone");

        Build(small, out _, out _);
        TextureImporterPlatformSettings cup = Phone(ModelsFolder + "test_cup/textures/cup_diff_2k.jpg");
        T.Check(cup.overridden && cup.maxTextureSize == 1024, $"a 10 cm cup's textures are at most 1024 on iPhone (got {cup.maxTextureSize})");
        Build(large, out _, out _);
        TextureImporterPlatformSettings cabinet = Phone(ModelsFolder + "test_cabinet/textures/cabinet_diff_2k.jpg");
        T.Check(cabinet.maxTextureSize == 2048, $"a 90 cm cabinet keeps 2048 (got {cabinet.maxTextureSize})");
        T.Check(Phone(ModelsFolder + "shared_ao_2k.jpg").maxTextureSize == 2048, "a texture both use is sized for the larger item");
        T.Check(Phone(ModelsFolder + "test_cup/textures/cup_diff_2k.jpg").maxTextureSize == 1024, "and the cup's own textures stay at 1024");
    }

    [Test]
    static void H13_AMeshMassOutsideItsRealRange_IsMovedToTheNearerEnd_WithOneLogLine()
    {
        NewProject();
        string heavy = Item("test_brick", "breakable", "Ceramic", "Porcelain", 1f, 2f, new Vector3(0.2f, 0.2f, 0.2f), Row(2, 0.1f));   // 4.8 kg of porcelain
        string light = Item("test_shade", "breakable", "Glass", "Glass", 1f, 2f, new Vector3(0.3f, 0.3f, 0.3f), Row(2, 0.03f));      // 0.135 kg of glass
        Sim.Logs.Clear();
        GameObject brick = Build(heavy, out _, out string problem);
        T.Near(brick.GetComponent<Rigidbody>().mass, 2f, 1e-4f, "4.8 kg measured, 1-2 kg real: it weighs 2 kg");
        T.Check(problem == null && Sim.Errors.Count == 0 && !Sim.Warnings.Any(w => w.Contains("test_brick")), "that's a correction, not an error");
        T.Check(Sim.Logs.Count(l => l.Contains("test_brick")) == 1, $"logged once ({Sim.Logs.Count(l => l.Contains("test_brick"))} lines)");
        GameObject shade = Build(light, out _, out _);
        T.Near(shade.GetComponent<Rigidbody>().mass, 1f, 1e-4f, "0.135 kg measured: raised to 1 kg");
        MassProperties mp = shade.GetComponent<RealBody>().massProperties;
        T.Near(mp.mass, 1f, 1e-4f, "its mass properties are scaled with it");
        T.Check(Sim.Logs.Count(l => l.Contains("test_shade")) == 1, "logged once too");
    }

    [Test]
    static void H16_ACake_CrumblesWhenCut_WhileFruitUsesItsPresetsJuice()
    {
        NewProject();
        string cake = Item("test_cake", "breakable", "Food", "Cake", 0.5f, 3f, new Vector3(0.25f, 0.1f, 0.25f), Row(2, 0.08f));
        string apple = Item("test_apple", "breakable", "Food", "Fruit", 0.05f, 2f, new Vector3(0.08f, 0.08f, 0.08f), Row(2, 0.04f));
        Breakable cakeBody = Build(cake, out _, out string problem).GetComponent<Breakable>();
        T.Check(problem == null && cakeBody.profile == DefaultContent.Profile("Food"), "a cake uses the Food preset");
        T.Check(cakeBody.cutEffectOverride != null && cakeBody.cutEffectOverride.name == "FX_CakeCrumbs", "and crumbles when a blade cuts it (§6.3)");
        Breakable appleBody = Build(apple, out _, out _).GetComponent<Breakable>();
        T.Check(appleBody.cutEffectOverride == null, "an apple sprays the preset's juice");
    }

    [Test]
    static void H17B_ARoundBreakable_IsMarkedRound_ForTheBoingRule_AndABoxIsNot()
    {
        NewProject();
        string melon = Item("test_melon", "breakable", "Food", "Fruit", 3f, 6f, new Vector3(0.25f, 0.25f, 0.25f), Row(2, 0.08f), rolls: true, bodyClass: "SmallDebris");
        string cake = Item("test_slab", "breakable", "Food", "Cake", 0.5f, 3f, new Vector3(0.25f, 0.1f, 0.25f), Row(2, 0.08f));
        T.Check(Build(melon, out _, out _).GetComponent<Breakable>().round, "a rolling, spherical item is round");
        T.Check(!Build(cake, out _, out _).GetComponent<Breakable>().round, "a slab is not");
    }

    /// <summary>A model like the pipeline's: the visible mesh <paramref name="visual"/> and one convex shell around it.</summary>
    static void ModelWith(string id, Mesh visual, Vector3 hullSize)
    {
        var root = new GameObject(id);
        var look = new GameObject(id);
        look.transform.SetParent(root.transform, false);
        look.AddComponent<MeshFilter>().sharedMesh = visual;
        look.AddComponent<MeshRenderer>();
        var shell = new GameObject(id + "_Shell");
        shell.transform.SetParent(root.transform, false);
        shell.AddComponent<MeshFilter>().sharedMesh = Mesh.Box(hullSize, new Vector3(0f, hullSize.y * 0.5f, 0f), id + "_Shell");
        shell.AddComponent<MeshRenderer>();
        FakeProject.ImportModel($"{ModelsFolder}{id}/{id}.fbx", root);
    }

    /// <summary>Two 10 cm cubes 20 cm apart, as one closed mesh: a concave shape whose hull is twice its volume.</summary>
    static Mesh TwoCubes(string name, bool closed)
    {
        Mesh a = Mesh.Box(Vector3.one * 0.1f, new Vector3(-0.1f, 0.05f, 0f)), b = Mesh.Box(Vector3.one * 0.1f, new Vector3(0.1f, 0.05f, 0f));
        Vector3[] v = a.vertices.Concat(b.vertices).ToArray();
        int[] t = a.triangles.Concat(b.triangles.Select(i => i + 8)).ToArray();
        if (!closed) t = t.Take(t.Length - 3).ToArray(); // one triangle missing: a hole, so its volume can't be trusted
        var mesh = new Mesh { name = name };
        mesh.vertices = v;
        mesh.triangles = t;
        return mesh;
    }

    [Test]
    static void H17_ANonBreakingItem_WeighsWhatItsClosedVisibleMeshHolds_NotItsHull()
    {
        NewProject();
        float density = MaterialTable.Density(RealMaterial.Sandstone);
        Item("test_rock", "fixture", "Stone", "Sandstone", 0.01f, 100f, new Vector3(0.3f, 0.1f, 0.1f));
        ModelWith("test_rock", TwoCubes("test_rock", closed: true), new Vector3(0.3f, 0.1f, 0.1f));
        GameObject rock = Build(ModelsFolder + "test_rock/test_rock.model.json", out _, out _);
        T.Near(rock.GetComponent<Rigidbody>().mass, 0.002f * density, 1e-3f, "2 L of sandstone: the pipeline's measure (its hull holds 3 L)");

        Item("test_rock_open", "fixture", "Stone", "Sandstone", 0.01f, 100f, new Vector3(0.3f, 0.1f, 0.1f));
        ModelWith("test_rock_open", TwoCubes("test_rock_open", closed: false), new Vector3(0.3f, 0.1f, 0.1f));
        GameObject open = Build(ModelsFolder + "test_rock_open/test_rock_open.model.json", out _, out _);
        T.Near(open.GetComponent<Rigidbody>().mass, 0.003f * density, 1e-3f, "a visible mesh with a hole: the hull is weighed instead");
    }

    [Test]
    static void H18_ARoundRollingItem_GetsATrueSphere_NotAFacetedHull()
    {
        NewProject();
        string ball = Item("test_ball", "fixture", "Plastic", "BowlingResin", 1f, 10f, new Vector3(0.216f, 0.216f, 0.216f), rolls: true);
        GameObject built = Build(ball, out _, out _);
        var spheres = built.GetComponentsInChildren<SphereCollider>(true);
        T.Check(spheres.Length == 1 && built.GetComponentsInChildren<MeshCollider>(true).Length == 0,
            "one sphere collider and no hull: a faceted hull bumps and bleeds speed as it rolls (Bullet: 82% kept over 10 m)");
        SphereCollider s = spheres[0];
        Vector3 centre = s.transform.TransformPoint(s.center) - built.transform.position;
        T.Near(s.radius * s.transform.lossyScale.x, 0.108f, 1e-4f, "its radius is the manifest's roll radius");
        T.Near(centre.y, 0.108f, 1e-4f, "centred in its bounds");

        string bottle = Item("test_bottle", "fixture", "Glass", "Glass", 0.1f, 2f, new Vector3(0.07f, 0.3f, 0.07f), rolls: true);
        GameObject lying = Build(bottle, out _, out _);
        T.Check(lying.GetComponentsInChildren<SphereCollider>(true).Length == 0 && lying.GetComponentsInChildren<MeshCollider>(true).Length > 0,
            "a bottle rolls too, but it isn't round: it keeps its hull");
    }

    [Test]
    static void H19_AnItemThatDoesntBreak_HitsAsHardAsItsMaterial()
    {
        NewProject();
        GameObject ball = Build(Item("test_football", "fixture", "Rubber_Mat", "Football", 0.3f, 0.6f, new Vector3(0.22f, 0.22f, 0.22f), rolls: true), out _, out _);
        GameObject stone = Build(Item("test_stone", "fixture", "Stone", "Sandstone", 0.1f, 2f, new Vector3(0.1f, 0.06f, 0.08f)), out _, out _);
        var soft = ball.GetComponent<ImpactSurface>();
        var hard = stone.GetComponent<ImpactSurface>();
        T.Check(soft != null && hard != null, "each gets an impact surface (without one, anything thrown hits like steel)");
        T.Check(soft.material == RealMaterial.Football && hard.material == RealMaterial.Sandstone, "made of its real material");
        T.Check(Mathf.Abs(soft.hardness - MaterialTable.Hardness(RealMaterial.Football)) < 1e-6f && soft.hardness <= 0.2f,
            "an inflated football is soft: its blow is spread over a long contact");
        T.Check(hard.hardness >= 0.85f, "a stone is hard");
        GameObject thrown = Object.Instantiate(ball);
        T.Check(ImpactSurface.HardnessOf(thrown.GetComponentInChildren<Collider>()) == soft.hardness, "and that's what a breakable it hits reads");
        GameObject glass = Build(Item("test_glass2", "breakable", "Glass", "Glass", 0.1f, 1f, new Vector3(0.08f, 0.2f, 0.08f), Row(2, 0.04f)), out _, out _);
        T.Check(glass.GetComponent<ImpactSurface>() == null, "a breakable uses its preset's hardness instead");
    }

    [Test]
    static void H14_AModelWithNoManifest_StillBuildsWithTheNameGuesses()
    {
        NewProject();
        var size = new Vector3(0.08f, 0.3f, 0.08f);
        RunTool(IntactModel("WineBottle", size), FracturedModel("WineBottle_Fractured", size, 2, 4, 2));
        var breakable = AssetDatabase.LoadAssetAtPath<Breakable>(Breakables + "WineBottle.prefab");
        T.Check(breakable != null && breakable.profile == Profile("Glass") && Mathf.Abs(breakable.GetComponent<Rigidbody>().mass - 0.5f) < 1e-4f,
            "no manifest beside it: Glass and 0.5 kg, guessed from 'wine'");
        T.Check(FakeProject.Dialogs.Single().Contains("Guessed from the name"), "the dialog says it guessed");

        // The 3.2 guesses for the downloaded models' names, and the same words in other names, still hold.
        MethodInfo guessFor = typeof(BreakableBuilder).GetMethod("GuessFor", BindingFlags.Static | BindingFlags.NonPublic);
        (string profile, float mass) Guess(string name)
        {
            object guess = guessFor.Invoke(null, new object[] { name, null });
            Type t = guess.GetType();
            return ((string)t.GetField("profile").GetValue(guess), (float)t.GetField("mass").GetValue(guess));
        }
        var expected = new (string name, string profile, float mass)[]
        {
            ("painted_wooden_chair_01", "Wood_Heavy", 5f), ("dining_chair_02", "Wood_Heavy", 5f), ("wooden_table_02", "Wood_Heavy", 20f),
            ("classic_laptop", "Electronics", 2.5f), ("Television_01_CRT", "Electronics", 18f), ("desk_lamp_arm_01", "Electronics", 2f),
            ("modern_ceiling_lamp_01", "Glass", 1.5f), ("ornate_mirror_01", "Glass", 6f),
            ("ceramic_vase_01", "Ceramic", 1f), ("antique_ceramic_vase_01", "Ceramic", 1f), ("metal_trash_can", "Metal", 5f),
            ("Laptop", "Electronics", 2.5f), ("crt_monitor", "Electronics", 18f), ("TableLamp", "Electronics", 2f),
            ("pendant light", "Glass", 1.5f), ("Chandelier", "Glass", 1.5f),
            ("TrashCan", "Metal", 5f), ("dustbin", "Metal", 5f), ("garbage_can", "Metal", 5f), ("Rubbish Bin", "Metal", 5f),
        };
        var wrong = expected.Select(e => (e, g: Guess(e.name))).Where(x => x.g.profile != x.e.profile || Math.Abs(x.g.mass - x.e.mass) > 1e-4f)
                            .Select(x => $"{x.e.name} -> {x.g.profile} {x.g.mass} kg (expected {x.e.profile} {x.e.mass})").ToList();
        T.Check(wrong.Count == 0, "a desk lamp is still not a 20 kg desk: " + string.Join("; ", wrong));
    }

    /// <summary>A closed tube along Y centred on the origin: an outer cylinder and an inner one facing inwards.</summary>
    static Mesh Tube(float outer, float inner, float height, int segments)
    {
        Mesh a = Shapes.Cylinder(outer, height, segments), b = Shapes.Cylinder(inner, height, segments);
        Vector3[] va = a.vertices, vb = b.vertices;
        var tris = a.triangles.ToList();
        int[] tb = b.triangles;
        for (int i = 0; i < tb.Length; i += 3) { tris.Add(tb[i] + va.Length); tris.Add(tb[i + 2] + va.Length); tris.Add(tb[i + 1] + va.Length); }
        return new Mesh { vertices = va.Concat(vb).ToArray(), triangles = tris.ToArray() };
    }

    static GameObject Child(GameObject parent, string name, Mesh mesh, Vector3 position)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        go.transform.localPosition = position;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>();
        return go;
    }

    [Test]
    static void H15_RealWeightBalanceAndHollowness_ComeFromTheMeshes()
    {
        NewProject();
        // A glass vase: a 10 cm wide, 20 cm tall tube with 5 mm walls, in two stacked pieces.
        const float R = 0.05f, r = 0.045f, h = 0.2f;
        string vase = Item("test_vase", "breakable", "Glass", "Glass", 0.01f, 10f, new Vector3(2 * R, h, 2 * R), Row(2, 0.05f));
        string folder = ModelsFolder + "test_vase/";
        var whole = new GameObject("test_vase");
        Child(whole, "test_vase", Tube(R, r, h, 48), new Vector3(0f, h / 2, 0f));
        Child(whole, "test_vase_Shell", Shapes.Cylinder(R, h, 48), new Vector3(0f, h / 2, 0f));
        FakeProject.ImportModel(folder + "test_vase.fbx", whole);
        var pieces = new GameObject("test_vase_Fractured");
        Child(pieces, "test_vase_piece_000", Tube(R, r, h / 2, 48), new Vector3(0f, h / 4, 0f));
        Child(pieces, "test_vase_piece_001", Tube(R, r, h / 2, 48), new Vector3(0f, 3 * h / 4, 0f));
        FakeProject.ImportModel(folder + "test_vase_Fractured.fbx", pieces);

        MassProperties mp = Build(vase, out _, out string problem).GetComponent<RealBody>().massProperties;
        float glass = Mathf.PI * (R * R - r * r) * h * 2500f;
        T.Near(mp.mass, glass, glass * 0.02f, $"it weighs what its glass walls weigh ({problem})");
        float solid = 0.5f * mp.mass * R * R;
        float axial = mp.MomentAbout(mp.centerOfMass, Vector3.up);
        T.Check(axial >= 1.5f * solid, $"a hollow vase spins like a tube, not a solid rod: {axial / solid:F2}x a solid cylinder's axial inertia");
        T.Near(mp.centerOfMass.y, h / 2, 0.002f, "balanced at half its height");

        // A sledge: a 4 kg steel head on a 0.5 kg oak handle.
        NewProject();
        string hammer = Item("test_sledge", "weapon", "Metal", "Steel", 3f, 6f, new Vector3(0.16f, 0.53f, 0.04f));
        string json = ((TextAsset)FakeProject.Assets[hammer]).text.Replace("\"weapon\": null",
            $@"""weapon"": null, ""massParts"": [
  {{""name"": ""test_sledge_Mass_head"", ""material"": ""Steel"", ""boundsMin"": {V(new Vector3(-0.08f, 0.45f, -0.02f))}, ""boundsMax"": {V(new Vector3(0.08f, 0.53f, 0.02f))}}},
  {{""name"": ""test_sledge_Mass_handle"", ""material"": ""Oak"", ""boundsMin"": {V(new Vector3(-0.02f, 0f, -0.02f))}, ""boundsMax"": {V(new Vector3(0.02f, 0.45f, 0.02f))}}}]");
        FakeProject.ImportText(hammer, json);
        T.Check(ContentStandIns.Import(hammer), "(stand-ins with the mass parts)");
        GameObject sledge = Build(hammer, out _, out problem);
        T.Check(sledge != null && AssetDatabase.GetAssetPath(sledge) == "Assets/_Project/Prefabs/Weapons/test_sledge.prefab", $"a weapon's prefab goes in Prefabs/Weapons ({problem})");
        MassProperties hm = sledge.GetComponent<RealBody>().massProperties;
        T.Near(hm.mass, 0.16f * 0.08f * 0.04f * 7850f + 0.04f * 0.45f * 0.04f * 750f, 0.01f, "it weighs its steel head plus its oak handle");
        T.Check(hm.centerOfMass.y > 0.45f && hm.centerOfMass.y < 0.53f, $"its centre of mass is inside the head (y = {hm.centerOfMass.y:F3} m)");
        T.Check(sledge.GetComponentsInChildren<Transform>(true).All(t => !t.name.Contains("_Mass_")), "the mass parts only weigh: they're not in the prefab");
    }

    static string SoftManifest(string softBlock)
    {
        var size = new Vector3(0.5f, 0.15f, 0.7f);
        Vector3 min = new Vector3(-0.25f, 0f, -0.35f), max = new Vector3(0.25f, 0.15f, 0.35f);
        return $@"{{""version"": 1, ""id"": ""pillow_test"", ""displayName"": ""Pillow"", ""source"": ""modelled:pillow"", ""licence"": ""CC0"",
  ""kind"": ""throwable"", ""material"": ""Rubber_Mat"", ""realMaterial"": ""Fabric"", ""massKg"": 0.52, ""massRange"": [0.4, 0.7],
  ""boundsMin"": {V(min)}, ""boundsMax"": {V(max)}, ""bodyClass"": ""Default"", ""rolls"": false, ""rollRadius"": 0, ""dragCd"": 1.05,
  ""dragArea"": 0.35, ""flutters"": false, ""shell"": [], ""pieces"": null, ""graph"": null, ""interior"": null, ""anchor"": ""none"",
  ""phoneTextureMax"": 1024, ""weapon"": null{softBlock}}}";
    }

    [Test]
    static void H20_TheManifestReadsASoftBlock_AndA40ManifestStillReads()
    {
        string json = SoftManifest(@", ""soft"": {""kind"": ""pillow"", ""size"": {""x"": 0.5, ""y"": 0.15, ""z"": 0.7}, ""kgPerSquareMetre"": 0.2,
  ""fabric"": ""cotton"", ""stuffing"": ""feathers"", ""hangPoint"": {""x"": 0, ""y"": 0.1, ""z"": 0}, ""surfaceMesh"": ""pillow_Surface""}");
        T.Check(ModelManifest.TryRead(json, out ModelManifest m, out string error), $"a manifest with a soft block reads ({error})");
        ModelManifest.Soft soft = m.soft;
        T.Check(m.HasSoft && soft.kind == "pillow" && soft.fabric == "cotton" && soft.stuffing == "feathers" && soft.surfaceMesh == "pillow_Surface",
            "and keeps its kind, fabric, stuffing and surface mesh");
        T.Check(soft.size == new Vector3(0.5f, 0.15f, 0.7f) && Mathf.Abs(soft.kgPerSquareMetre - 0.2f) < 1e-6f && soft.hangPoint == new Vector3(0f, 0.1f, 0f),
            "its size, areal density and hang point");
        T.Check(ModelManifest.TryRead(SoftManifest(""), out ModelManifest old, out error) && !old.HasSoft, $"a 4.0 manifest without one reads as before ({error})");
        T.Check(!ModelManifest.TryRead(SoftManifest(@", ""soft"": {""kind"": ""balloon"", ""stuffing"": ""none""}"), out _, out error) && error.Contains("balloon"),
            $"an unknown soft kind is refused by name ({error})");
        T.Check(!ModelManifest.TryRead(SoftManifest(@", ""soft"": {""kind"": ""pillow"", ""stuffing"": ""jelly""}"), out _, out error) && error.Contains("jelly"),
            $"so is an unknown stuffing ({error})");
    }

    [Test]
    static void H21_FabricContent_WithoutTextures_MakesSixPlainMaterials_AndSaysSoOnce()
    {
        NewProject();
        // A project without the kit's Art/Fabric folder (since 4.3 the harness imports the kit's JPGs, so remove them).
        foreach (string path in FakeProject.Assets.Keys.Where(p => p.StartsWith(FabricContent.TextureFolder + "/")).ToList())
        {
            FakeProject.Assets.Remove(path);
            FakeProject.Importers.Remove(path);
        }
        Sim.Warnings.Clear();
        int made = FabricContent.Ensure();
        T.Check(made == 6, $"six fabric materials made ({made})");
        foreach (string fabric in FabricContent.Fabrics)
        {
            Material material = FabricContent.MaterialFor(fabric);
            T.Check(material != null, $"{fabric}: a material");
            if (material == null) continue;
            T.Check(material.GetTexture("_BaseMap") == null && material.color.a > 0.99f, $"{fabric}: plain (no texture), opaque colour");
            if (material.shader != null && material.shader.name == "Universal Render Pipeline/Lit")
                T.Check(material.GetFloat("_Cull") == 0f, $"{fabric}: seen from both sides (Render Face: Both)");
        }
        List<string> missing = Sim.Warnings.Where(w => w.Contains("fabric")).ToList();
        T.Check(missing.Count == 1 && missing[0].Contains("cotton") && missing[0].Contains("leather"), $"one warning names the missing textures ({string.Join(" | ", missing)})");
        T.Check(FabricContent.Ensure() == 0 && Sim.Warnings.Count(w => w.Contains("fabric")) == 1, "a second run makes nothing and doesn't repeat it");
    }

    static string SoftItem(string id, string kind, string softKind, Vector3 size, float kg, float kgM2, string fabric, string stuffing)
    {
        string folder = ModelsFolder + id;
        Vector3 min = new Vector3(-size.x * 0.5f, 0f, -size.z * 0.5f), max = new Vector3(size.x * 0.5f, size.y, size.z * 0.5f);
        string json = $@"{{""version"": 1, ""id"": ""{id}"", ""displayName"": ""{id}"", ""source"": ""modelled:{id}"", ""licence"": ""CC0"",
  ""kind"": ""{kind}"", ""material"": ""Rubber_Mat"", ""realMaterial"": ""Fabric"", ""massKg"": {F(kg)}, ""massRange"": [{F(kg)}, {F(kg)}],
  ""boundsMin"": {V(min)}, ""boundsMax"": {V(max)}, ""bodyClass"": ""Default"", ""rolls"": false, ""rollRadius"": 0, ""dragCd"": 1.05,
  ""dragArea"": 0.1, ""flutters"": false, ""shell"": [], ""pieces"": null, ""graph"": null, ""interior"": null, ""anchor"": ""none"",
  ""phoneTextureMax"": 1024, ""weapon"": null, ""soft"": {{""kind"": ""{softKind}"", ""size"": {V(size)}, ""kgPerSquareMetre"": {F(kgM2)},
  ""fabric"": ""{fabric}"", ""stuffing"": ""{stuffing}"", ""hangPoint"": {{""x"": 0, ""y"": 0, ""z"": 0}}, ""surfaceMesh"": """"}}}}";
        FakeProject.ImportText($"{folder}/{id}.model.json", json);
        return $"{folder}/{id}.model.json";
    }

    [Test]
    static void H22_SoftBuilder_MakesClothPillowAndRope_AndTheBedAndNightstandComeOutGlued()
    {
        NewProject();
        GameObject curtain = Build(SoftItem("test_curtain", "fixture", "cloth", new Vector3(1.2f, 1.8f, 0.005f), 0.65f, 0.3f, "velvet", "none"), out bool built, out string problem);
        SoftCloth cloth = curtain != null ? curtain.GetComponent<SoftCloth>() : null;
        T.Check(cloth != null && built && problem == null, $"a cloth manifest becomes a SoftCloth prefab ({problem})");
        if (cloth != null)
        {
            T.Check(cloth.shape == ClothShapeKind.Grid && cloth.pins == ClothPins.TopRow, "a curtain: a grid hung by its top row");
            T.Check(Mathf.Abs(cloth.size.x - 1.2f) < 1e-4f && Mathf.Abs(cloth.size.y - 1.8f) < 1e-4f, $"its size, 1.2 × 1.8 m ({cloth.size})");
            T.Near(cloth.kgPerSquareMetre, 0.3f, 1e-5f, "its areal density");
            T.Check(cloth.fabric != null && cloth.fabric == FabricContent.MaterialFor("velvet"), "in velvet");
            T.Check(AssetDatabase.GetAssetPath(curtain) == SoftBuilder.Folder + "/test_curtain.prefab", "saved with the soft prefabs");
        }

        GameObject pillowPrefab = Build(SoftItem("test_pillow", "throwable", "pillow", new Vector3(0.5f, 0.15f, 0.7f), 0.52f, 0.2f, "cotton", "feathers"), out _, out problem);
        SoftCloth pillow = pillowPrefab != null ? pillowPrefab.GetComponent<SoftCloth>() : null;
        T.Check(pillow != null && pillow.shape == ClothShapeKind.Pillow && pillow.pins == ClothPins.None, $"a pillow: a free stuffed shell ({problem})");
        if (pillow != null)
            T.Near(pillow.fillKg, 0.52f - 0.2f * 2f * (0.5f * 0.15f + 0.15f * 0.7f + 0.5f * 0.7f), 1e-3f, "its filling: the item's mass less its shell's");

        GameObject ropePrefab = Build(SoftItem("test_rope", "fixture", "rope", new Vector3(2f, 0.01f, 0.01f), 0.1f, 0.05f, "", "none"), out _, out problem);
        SoftCloth rope = ropePrefab != null ? ropePrefab.GetComponent<SoftCloth>() : null;
        T.Check(rope != null && rope.shape == ClothShapeKind.Rope && Mathf.Abs(rope.size.x - 2f) < 1e-4f && rope.pins == ClothPins.Ends,
            $"a rope: 2 m, held at both ends ({problem})");

        foreach (string id in new[] { "GothicBed_01", "ClassicNightstand_01" })
        {
            string path = $"Assets/Models/PolyHaven/{id}/{id}.model.json";
            T.Check(ContentStandIns.Import(path), $"({id}'s manifest is in the kit)");
            GameObject prefab = Build(path, out _, out problem);
            Breakable breakable = prefab != null ? prefab.GetComponent<Breakable>() : null;
            T.Check(breakable != null && problem == null, $"{id}: a Breakable ({problem})");
            T.Check(breakable != null && breakable.fracturedPrefab != null && breakable.fracturedPrefab.Graph != null && breakable.profile == Profile("Wood_Heavy"),
                $"{id}: glued oak pieces");
        }
    }

    [Test]
    static void H23_SoftBuilder_HangsThePunchingBagOnAChain_AndTheBulbOnACuttableRope()
    {
        NewProject();
        foreach (string id in new[] { "punching_bag", "light_bulb" })
            T.Check(ContentStandIns.Import($"Assets/Models/Modelled/{id}/{id}.model.json"), $"({id}'s manifest is in the kit)");

        T.Check(ItemBuilder.TryLoad("Assets/Models/Modelled/punching_bag/punching_bag.model.json", out ModelManifest bagM, out _), "the bag's manifest reads");
        GameObject bag = SoftBuilder.EnsureHanging(bagM, out bool built, out string problem);
        HangingRope chain = bag != null ? bag.GetComponent<HangingRope>() : null;
        T.Check(chain != null && built && problem == null, $"the punching bag gets a HangingRope ({problem})");
        if (chain != null)
        {
            T.Check(chain.chain && !chain.cuttable, "on a chain no blade cuts");
            T.Check(chain.load != null && chain.load == bag.GetComponent<Rigidbody>(), "holding the bag's own body");
            T.Check((chain.loadHangPoint - new Vector3(0f, bagM.boundsMax.y, 0f)).magnitude < 1e-3f, $"by the top of the bag ({chain.loadHangPoint})");
            T.Check(chain.length > 0.1f && chain.length < 1f, $"a short chain ({chain.length:F2} m)");
            SandBag sand = bag.GetComponent<SandBag>();
            T.Check(sand != null && Mathf.Abs(sand.sandKg - 25f) < 1e-4f && Mathf.Abs(sand.shellKg - 5f) < 1e-4f, "full of sand: 25 kg in a 5 kg shell");
            T.Check(AssetDatabase.GetAssetPath(bag) == SoftBuilder.Folder + "/punching_bag.prefab", "saved with the soft prefabs");
        }

        T.Check(ItemBuilder.TryLoad("Assets/Models/Modelled/light_bulb/light_bulb.model.json", out ModelManifest bulbM, out _), "the bulb's manifest reads");
        GameObject bulb = SoftBuilder.EnsureHanging(bulbM, out _, out problem);
        HangingRope cord = bulb != null ? bulb.GetComponent<HangingRope>() : null;
        T.Check(cord != null && problem == null, $"the bulb gets a HangingRope ({problem})");
        if (cord != null)
        {
            T.Check(!cord.chain && cord.cuttable, "on a cord a blade cuts");
            T.Check(bulb.GetComponent<SandBag>() == null, "with no sand in it");
            T.Check(bulb.GetComponent<Breakable>() != null, "and it still breaks like Part 1's glass");
        }
        T.Check(!SoftBuilder.Hangs(null) && SoftBuilder.EnsureHanging(null, out _, out problem) == null && problem != null, "no manifest: nothing, and why");
    }

    [Test]
    static void H24_SoftBuilder_MakesTheMattressSofaSeatAndOttoman_SoftSurfaces()
    {
        NewProject();
        var cases = new (string path, float stiffness, float depth)[]
        {
            ("Assets/Models/Modelled/mattress/mattress.model.json", 300f, 0.08f),
            ("Assets/Models/PolyHaven/sofa_02_seat/sofa_02_seat.model.json", 400f, 0.06f),
            ("Assets/Models/PolyHaven/Ottoman_01/Ottoman_01.model.json", 400f, 0.06f),
        };
        foreach (var (path, stiffness, depth) in cases)
        {
            T.Check(ContentStandIns.Import(path), $"({path} is in the kit)");
            T.Check(ItemBuilder.TryLoad(path, out ModelManifest m, out _), $"{path} reads");
            T.Check(SoftBuilder.Surfaces(m), $"{m.id} is a surface");
            GameObject item = SoftBuilder.EnsureSurface(m, out bool built, out string problem);
            SoftSurface s = item != null ? item.GetComponentInChildren<SoftSurface>(true) : null;
            T.Check(s != null && built && problem == null, $"{m.id} gets a SoftSurface ({problem})");
            if (s == null) continue;
            T.Check(Mathf.Abs(s.stiffness - stiffness) < 1e-3f && Mathf.Abs(s.maxDepth - depth) < 1e-5f, $"{m.id}: {s.stiffness} N·s/m, {s.maxDepth} m deep");
            T.Check(s.stuffing == StuffingKind.Cotton && Mathf.Abs(s.stuffingPerMetrePerSecond - 60f) < 1e-3f, $"{m.id}: cotton at 60 tufts/m/s");
            T.Check(s.surface != null && s.surface.sharedMesh != null && s.slitMaterial != null, $"{m.id}: a mesh to dent and a slit material");
            T.Check(item.GetComponent<Rigidbody>() != null, $"{m.id}: on its rigid body");
            T.Check(AssetDatabase.GetAssetPath(item) == SoftBuilder.Folder + "/" + m.id + ".prefab", $"{m.id}: saved with the soft prefabs");
        }
        T.Check(ContentStandIns.Import("Assets/Models/Modelled/punching_bag/punching_bag.model.json"), "(the bag's manifest is in the kit)");
        ItemBuilder.TryLoad("Assets/Models/Modelled/punching_bag/punching_bag.model.json", out ModelManifest bagM, out _);
        GameObject bag = SoftBuilder.EnsureHanging(bagM, out _, out _);
        SoftSurface leather = bag != null ? bag.GetComponentInChildren<SoftSurface>(true) : null;
        T.Check(leather != null && leather.stuffing == StuffingKind.Sand, "the punching bag's leather is a soft surface of sand");
        T.Check(!SoftBuilder.Surfaces(null) && SoftBuilder.EnsureSurface(null, out _, out string why) == null && why != null, "no manifest: nothing, and why");
    }

    [Test]
    static void H25_SoftBuilder_MakesThePleatedCurtain_AndRoom1sClothesline()
    {
        NewProject();
        FabricContent.Ensure();
        GameObject curtain = SoftBuilder.EnsureCurtain(out bool built, out string problem);
        T.Check(curtain != null && built && problem == null, $"the curtain is built ({problem})");
        SoftCloth panel = curtain != null ? curtain.GetComponent<SoftCloth>() : null;
        T.Check(panel != null && panel.shape == ClothShapeKind.Grid && panel.pins == ClothPins.TopRow, "a grid pinned along its top row");
        T.Check(panel != null && Mathf.Abs(panel.size.x - 1f) < 1e-4f && Mathf.Abs(panel.size.y - 2f) < 1e-4f && Mathf.Abs(panel.kgPerSquareMetre - 0.3f) < 1e-4f, "1 × 2 m at 0.3 kg/m²");
        T.Check(panel != null && Mathf.Abs(panel.pleatAmplitude - 0.04f) < 1e-5f && Mathf.Abs(panel.pleatWavelength - 0.15f) < 1e-5f, "folded 0.04 m every 0.15 m");
        T.Check(panel != null && panel.fabric != null && panel.fabric.name.Contains("velvet"), "in velvet");
        T.Check(curtain != null && curtain.GetComponentInChildren<ClothAttachment>(true) != null, "with rings that follow the rod");
        T.Check(SoftBuilder.EnsureCurtain(out bool again, out _) != null && !again, "the second call finds it");

        GameObject line = SoftBuilder.EnsureClothesLine(out built, out problem);
        T.Check(line != null && built && problem == null, $"the clothesline is built ({problem})");
        SoftCloth cloth = line != null ? line.GetComponent<SoftCloth>() : null;
        T.Check(cloth != null && cloth.shape == ClothShapeKind.ClothesLine && cloth.line.hung.Length == 4, "a clothesline with four cloths");
        if (cloth == null) return;
        T.Check(Mathf.Abs(cloth.line.postDistance - 2.2f) < 1e-4f && Mathf.Abs(cloth.line.lineHeight - 1.8f) < 1e-4f && Mathf.Abs(cloth.line.slack - 0.03f) < 1e-5f, "2.2 m between posts, 1.8 m up, 3% slack");
        int sheets = 0, towels = 0;
        foreach (HungCloth h in cloth.line.hung)
        {
            if (Mathf.Abs(h.width - 1.4f) < 1e-4f && Mathf.Abs(h.height - 1.1f) < 1e-4f && Mathf.Abs(h.kgPerSquareMetre - 0.15f) < 1e-4f && h.pegs.Length == 3 && h.fabric.name.Contains("cotton")) sheets++;
            if (Mathf.Abs(h.width - 0.7f) < 1e-4f && Mathf.Abs(h.height - 0.6f) < 1e-4f && Mathf.Abs(h.kgPerSquareMetre - 0.4f) < 1e-4f && h.pegs.Length == 2 && h.fabric.name.Contains("terry")) towels++;
        }
        T.Check(sheets == 2 && towels == 2, $"two cotton sheets with 3 pegs and two terry towels with 2 ({sheets}, {towels})");
    }

    [Test]
    static void H26_SoftBuilder_MakesTheTwoPillows_AndTheDuvet()
    {
        NewProject();
        FabricContent.Ensure();
        foreach (StuffingKind fill in new[] { StuffingKind.Cotton, StuffingKind.Feathers })
        {
            GameObject pillow = SoftBuilder.EnsurePillow(fill, out bool built, out string problem);
            T.Check(pillow != null && built && problem == null, $"the {fill} pillow is built ({problem})");
            SoftCloth c = pillow != null ? pillow.GetComponent<SoftCloth>() : null;
            T.Check(c != null && c.shape == ClothShapeKind.Pillow && c.stuffing == fill && c.pins == ClothPins.None, $"a pillow of {fill}");
            T.Check(c != null && Mathf.Abs(c.size.x - 0.5f) < 1e-4f && Mathf.Abs(c.size.y - 0.15f) < 1e-4f && Mathf.Abs(c.size.z - 0.7f) < 1e-4f, "0.5 × 0.15 × 0.7 m");
            T.Check(c != null && Mathf.Abs(c.kgPerSquareMetre - 0.2f) < 1e-5f && Mathf.Abs(c.fillKg - 0.45f) < 1e-5f, "a 0.2 kg/m² shell and 0.45 kg of fill");
        }
        T.Check(SoftBuilder.EnsurePillow(StuffingKind.Sand, out _, out string why) == null && why != null, "a pillow isn't filled with sand");
        GameObject duvet = SoftBuilder.EnsureDuvet(out bool b, out string p);
        SoftCloth d = duvet != null ? duvet.GetComponent<SoftCloth>() : null;
        T.Check(duvet != null && b && p == null, $"the duvet is built ({p})");
        T.Check(d != null && d.shape == ClothShapeKind.Grid && d.pins == ClothPins.None && d.stuffing == StuffingKind.Cotton, "a free grid with cotton inside");
        T.Check(d != null && Mathf.Abs(d.size.x - 2f) < 1e-4f && Mathf.Abs(d.size.y - 2f) < 1e-4f && Mathf.Abs(d.kgPerSquareMetre - 0.4f) < 1e-5f && d.fabric != null && d.fabric.name.Contains("satin"), "2 × 2 m satin at 0.4 kg/m²");
    }

    static void RunDelayCalls()
    {
        EditorApplication.CallbackFunction calls = EditorApplication.delayCall;
        EditorApplication.delayCall = null;
        calls?.Invoke();
    }

    [Test]
    static void H27_AProjectStamped40_IsOfferedTheNewRoomOnce_AndOneStamped42_IsLeftAlone()
    {
        T.Check(RageRoomSetup.KitVersion == "4.3", $"this kit is 4.3 ({RageRoomSetup.KitVersion})"); // 4.3: stamped-4.2.1 projects are offered the rebuild (AJ09)
        Sim.Reset();
        FakeProject.Reset();
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
        Type firstRun = typeof(TestRoomBuilder).Assembly.GetType("RageRoom.EditorTools.FirstRun");
        string key = "RageRoom.RoomOffered:" + Application.dataPath;

        EditorPrefs.SetString(key, "4.0"); // the project was last offered the room by 4.0
        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 2 && FakeProject.Dialogs[0].Contains("Rage Room 4.3") && FakeProject.Dialogs[0].Contains("test room") && FakeProject.Dialogs[0].Contains("soft things"), "opened as 4.3 from 4.0, it asks once and tells of the soft things too");
        T.Check(FakeProject.SavedScenes.Contains(TestRoomBuilder.ScenePath), "Yes builds the room");
        T.Check(Sim.Find("Pinata") != null && Sim.Find("Duvet") != null && Sim.FindAll<SoftCloth>().Count >= 6, "with the 4.1 furnishing in it: the piñata, the bed linen and the cloths");
        T.Check(Sim.FindAll<Breakable>().Any(b => b.name == "Pinata" && b.GetComponent<Pinata>() != null), "and the piñata is a Pinata");
        List<WeaponCard> cards = Sim.FindAll<WeaponCard>();
        T.Check(cards.Count == 18 && cards.All(c => c.def.thumbnail != null), $"every weapon card has its picture ({cards.Count} cards)");

        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 2, "it does not ask a second time");

        FakeProject.Dialogs.Clear();
        EditorPrefs.SetString(key, "4.3");
        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 0, "a project already stamped 4.3 is left alone");
    }

    [Test]
    static void H29_AProjectStamped41_GetsTheOne42Dialog_NamingTheHomeScreenMenuSettingsAndHands()
    {
        Sim.Reset();
        FakeProject.Reset();
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
        Type firstRun = typeof(TestRoomBuilder).Assembly.GetType("RageRoom.EditorTools.FirstRun");
        string key = "RageRoom.RoomOffered:" + Application.dataPath;
        EditorPrefs.SetString(key, "4.1");
        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 2, "one dialog, and the room is built on Yes");
        string text = FakeProject.Dialogs[0];
        T.Check(text.Contains("Rage Room 4.3") && text.Contains("home screen") && text.Contains("weapon menu") && text.Contains("settings") && text.Contains("hands holding your weapons"), "it says what 4.2 adds: " + text);
        T.Check(!text.Contains("soft things"), "and does not repeat the 4.1 news");
        FakeProject.Dialogs.Clear();
        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 0, "it is asked only once");
    }

    [Test]
    static void H28_ADentableSurfaces_Mesh_StaysReadable_SoItCanBeDented()
    {
        NewProject();
        foreach ((string path, bool hung) in new[]
        {
            ("Assets/Models/Modelled/mattress/mattress.model.json", false),
            ("Assets/Models/PolyHaven/sofa_02_seat/sofa_02_seat.model.json", false),
            ("Assets/Models/PolyHaven/Ottoman_01/Ottoman_01.model.json", false),
            ("Assets/Models/Modelled/punching_bag/punching_bag.model.json", true),
        })
        {
            T.Check(ContentStandIns.Import(path), $"({path} is in the kit)");
            T.Check(ItemBuilder.TryLoad(path, out ModelManifest m, out _), $"{path} reads");
            GameObject prefab = hung ? SoftBuilder.EnsureHanging(m, out _, out string problem) : SoftBuilder.EnsureSurface(m, out _, out problem);
            T.Check(prefab != null, $"{m.id}: built ({problem})");
            if (prefab == null) continue;
            SoftSurface surface = prefab.GetComponentInChildren<SoftSurface>(true);
            T.Check(surface != null && surface.surface != null && surface.surface.sharedMesh != null, $"{m.id}: has a surface mesh");
            if (surface == null || surface.surface == null) continue;
            T.Check(surface.surface.sharedMesh.isReadable, $"{m.id}: its mesh is readable, or the first dent logs errors in Unity");
            // and a dent really works on an instance of it
            GameObject copy = Object.Instantiate(prefab);
            Sim.Step();
            SoftSurface live = copy.GetComponentInChildren<SoftSurface>();
            Sim.Errors.Clear();
            live.Press(live.transform.position + Vector3.up * 0.05f, Vector3.down, 12f);
            Sim.Step();
            T.Check(Sim.Errors.Count == 0, $"{m.id}: a dent raises no errors ({string.Join("; ", Sim.Errors)})");
        }
    }
}
