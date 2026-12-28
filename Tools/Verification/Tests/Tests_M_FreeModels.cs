using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The things in the neon room (Assets/Models, placed from Data/Rooms/NeonRoom.layout.json): the fixed ones hang where
/// they belong, the hanging lamp lights its table, building the room twice makes nothing twice, and the models' normal
/// maps are fixed when the room is built. 4.0 (spec §6.10) retired the twelve-model tests M01, M02, M07 and M08: W01 to W05
/// check the layout and the room built from it.
/// </summary>
static class M_FreeModels
{
    const string Breakables = "Assets/_Project/Prefabs/Breakables/";
    const string Folder = "Assets/Models/PolyHaven";

    /// <summary>The room's walls, floor and ceiling (their tiles are what L02 counts lights on).</summary>
    static readonly string[] Shells =
    {
        "Floor (concrete)", "Steel Throwing Wall", "Plywood Wall South", "Plywood Wall East", "Plywood Wall West", "Ceiling", "Plywood Wall East (south)", "Plywood Wall East (over the garage)",
    };

    /// <summary>A new project with the kit and every item's model stand-ins, and no room built yet.</summary>
    static void ProjectWithItems()
    {
        Sim.Reset();
        FakeProject.Reset();
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
    }

    static Bounds Union(IEnumerable<Bounds> all)
    {
        Bounds? total = null;
        foreach (Bounds b in all)
        {
            if (total == null) total = b;
            else { Bounds t = total.Value; t.Encapsulate(b); total = t; }
        }
        return total ?? default;
    }

    static Bounds ColliderBounds(Component c) => Union(c.GetComponentsInChildren<Collider>(true).Select(x => x.bounds));

    static float DistanceTo(Bounds b, Vector3 p)
    {
        var closest = new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), Mathf.Clamp(p.y, b.min.y, b.max.y), Mathf.Clamp(p.z, b.min.z, b.max.z));
        return (closest - p).magnitude;
    }

    [Test]
    static void M03_TheMirrorAndClockHangOnTheWall_AndTheDeskLampIsClampedToTheDesk_AllStayPutUntilTheyBreak()
    {
        ProjectWithItems();
        TestRoomBuilder.CreateTestRoom();

        foreach (string name in new[] { "Ornate Mirror", "Wall Clock" })
        {
            Breakable fixedItem = Room.Get(name);
            Rigidbody body = fixedItem.GetComponent<Rigidbody>();
            Bounds b = ColliderBounds(fixedItem);
            T.Check(body.isKinematic, $"the {name} is fixed to the wall (kinematic) until it breaks");
            T.Check(b.max.x > 6.95f && b.max.x < 7.02f, $"the {name}: its back against the east wall ({b.max.x:F3})");
            T.Check(Vector3.Dot(fixedItem.transform.forward, Vector3.left) > 0.99f, $"the {name}: facing into the room");
            T.Check(b.center.y > 1f && b.center.y < 2.2f, $"the {name}: at eye height ({b.center.y:F2} m)");
        }

        Breakable lamp = Room.Get("Desk Lamp");
        Rigidbody lampBody = lamp.GetComponent<Rigidbody>();
        Bounds desk = ColliderBounds(Sim.Find("Office Desk").transform);
        T.Check(lampBody.isKinematic && FakeProject.RecordedModifications.Contains(lampBody), "the desk lamp is clamped on (kinematic), saved with the scene");
        Vector3 clamp = lamp.transform.position;
        T.Near(clamp.y, desk.max.y, 0.01f, "its clamp on the desk top");
        T.Check(clamp.z > desk.min.z - 0.02f && clamp.z < desk.max.z + 0.02f && clamp.x > desk.min.x - 0.02f && clamp.x < desk.max.x + 0.02f, "over the desk");
        Bounds l = ColliderBounds(lamp);
        T.Check(l.min.y < desk.max.y + 0.02f && l.max.y > desk.max.y + 0.5f, "standing up from the desk");
        foreach (var other in new[] { ("Monitor", 0), ("Laptop", 0), ("Keyboard", 0) })
        {
            Bounds ob = ColliderBounds(Room.Get(other.Item1, other.Item2));
            T.Check(!l.Intersects(ob), $"clear of the {other.Item1} {other.Item2}");
        }
    }

    [Test]
    static void M04_TheCeilingLamp_HangsOverTheDiningTable_LightsIt_AndGoesDarkWhenSmashed()
    {
        ProjectWithItems();
        TestRoomBuilder.CreateTestRoom();

        Breakable lamp = Room.Get("Ceiling Lamp");
        Bounds table = ColliderBounds(Sim.Find("Dining Table").transform);
        Vector3 at = lamp.transform.position;
        T.Check(at.x > table.min.x && at.x < table.max.x && at.z > table.min.z && at.z < table.max.z, "over the dining table");
        T.Check(at.y > table.max.y + 0.8f, "high above it");
        T.Check(lamp.GetComponent<Rigidbody>().isKinematic, "fixed up there until it breaks");

        Light light = lamp.GetComponentInChildren<Light>(true);
        T.Check(light != null && light.type == LightType.Point && light.shadows == LightShadows.None && light.color.r > light.color.b,
            "a warm light in the globe, casting no shadows (the work light casts the room's one shadow)");
        T.Check(ColliderBounds(lamp).Contains(light.transform.position), "inside the globe");
        T.Check(light.range > 2f && light.range < 4f, $"reaching the table and the floor around it ({light.range} m)");
        Renderer globe = lamp.GetComponentInChildren<MeshRenderer>(true);
        T.Check(globe.sharedMaterial != null && globe.sharedMaterial == AssetDatabase.LoadAssetAtPath<Material>(RoomLook.Folder + "/Room_Lamp_Globe.mat")
                && globe.sharedMaterial.IsKeywordEnabled("_EMISSION"), "the globe glows");
        T.Check(FakeProject.RecordedModifications.Contains(globe), "and that's saved with the scene");

        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        Sim.Run(0.7f);
        T.Check(light.isActiveAndEnabled, "on while it's whole");
        lamp.Break(new ImpactInfo { point = ColliderBounds(lamp).center, normal = Vector3.back, damageImpulse = 5f });
        T.Check(!light.gameObject.activeInHierarchy, "smash the lamp and its light goes out");
        T.Check(Sim.FindAll<Fragment>().Count(f => f.gameObject.activeInHierarchy && !f.Body.isKinematic) >= 3, "and the glass falls");
        lamp.ResetToStart();
        T.Check(light.isActiveAndEnabled, "reset the room and it's lit again");
    }

    [Test]
    static void M05_BuildingTheRoomAgain_UsesThePrefabsAlreadyBuilt_AndDuplicatesNothing()
    {
        ProjectWithItems();
        TestRoomBuilder.CreateTestRoom();
        int assets = FakeProject.Assets.Count, things = Sim.FindAll<Breakable>().Count;

        TestRoomBuilder.CreateTestRoom();
        T.Check(FakeProject.Assets.Count == assets, $"nothing new made ({FakeProject.Assets.Count - assets} new)");
        T.Check(!FakeProject.Assets.Keys.Any(p => p.EndsWith(" 1.prefab")), "no second copies of any prefab");
        T.Check(Sim.FindAll<Breakable>().Count == things && Sim.FindAll<Transform>().Count(t => t.name == "Kitchen") == 1, $"the same {things} breakables, one group a zone");
        T.Check(FakeProject.Dialogs.Last().Contains("from the room layout"), "and the same report");
    }

    [Test]
    static void M06_APrefabYouChanged_IsUsedAsYouLeftIt()
    {
        ProjectWithItems();
        TestRoomBuilder.CreateTestRoom();
        AssetDatabase.LoadAssetAtPath<Rigidbody>(Breakables + "keyboard.prefab").mass = 25f;

        TestRoomBuilder.CreateTestRoom();
        T.Check(Room.Get("Keyboard").GetComponent<Rigidbody>().mass == 25f, "your change to the prefab is kept, and used");
    }

    [Test]
    static void M09_NoTileOrItemIsWithinReachOfMoreLights_ThanURPLightsAnObjectWith()
    {
        ProjectWithItems();
        TestRoomBuilder.CreateTestRoom();
        int limit = FakeProject.MobilePipeline.maxAdditionalLightsCount;
        RoomBake.SetLamps(LightmapBakeType.Realtime); // 4.3: baked lamps cost nothing live; the live fallback is what must fit
        List<Light> lights = Sim.FindAll<Light>().Where(l => l.type != LightType.Rectangle).ToList(); // area lights exist only in the bake
        var surfaces = Shells.SelectMany(name => Sim.Find(name).GetComponentsInChildren<MeshRenderer>(true).Where(r => r.gameObject.name != name))
            .Concat(Sim.FindAll<Breakable>().SelectMany(b => b.GetComponentsInChildren<MeshRenderer>(true)));
        foreach (MeshRenderer r in surfaces)
        {
            int reaching = lights.Count(l => DistanceTo(r.bounds, l.transform.position) < l.range);
            T.Check(reaching <= limit, $"{r.transform.parent?.name}/{r.name}: within reach of {reaching} lights; URP would drop all but {limit}");
        }
    }

    static void RunDelayCalls()
    {
        EditorApplication.CallbackFunction calls = EditorApplication.delayCall;
        EditorApplication.delayCall = null;
        calls?.Invoke();
    }

    [Test]
    static void M10_WhenTheKitArrives_UnityOffersOnce_ToBuildTheRoom_SoYouCanPressPlay()
    {
        ProjectWithItems();
        Type firstRun = typeof(TestRoomBuilder).Assembly.GetType("RageRoom.EditorTools.FirstRun");
        T.Check(firstRun != null && firstRun.GetCustomAttribute<InitializeOnLoadAttribute>() != null,
            "the kit has an offer that Unity runs when it loads the kit");

        Application.isBatchMode = true; // Unity started by a build server: no one to ask
        T.CallStatic(firstRun, "Queue");
        T.Check(EditorApplication.delayCall == null, "in batch mode it doesn't ask");
        Application.isBatchMode = false;

        T.CallStatic(firstRun, "Queue");
        T.Check(EditorApplication.delayCall != null && FakeProject.Dialogs.Count == 0, "it waits until the editor is ready");
        FakeProject.Updating = true; // still importing the models
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 0 && EditorApplication.delayCall != null, "while Unity is still importing, it waits");
        FakeProject.Updating = false;
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 2 && FakeProject.Dialogs[0].Contains("test room"), "then it asks, once");
        T.Check(FakeProject.SavedScenes.Contains(TestRoomBuilder.ScenePath) && Sim.FindAll<Breakable>().Count >= 60 && FakeProject.Dialogs[1].Contains("Press Play"),
            "you said yes: the room is built from the layout, ready to play");

        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 2, "it doesn't ask again");

        // Another project on the same computer: asked there too. Answer 'Not now' and it leaves you alone.
        Application.dataPath = "D:/Games/AnotherProject/Assets";
        FakeProject.DialogAnswer = false;
        FakeProject.SavedScenes.Clear();
        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 3 && FakeProject.SavedScenes.Count == 0, "asked in the other project; 'Not now' builds nothing");
        T.CallStatic(firstRun, "Queue");
        RunDelayCalls();
        T.Check(FakeProject.Dialogs.Count == 3, "and doesn't ask again");
    }

    /// <summary>
    /// A model's textures as Unity's FBX import leaves them: on the materials of its whole and fractured files (each
    /// FBX embeds its own), and imported as plain textures. Returns the paths of its normal map and colour map.
    /// </summary>
    static (string normal, string colour) Textures(string model)
    {
        string folder = $"{Folder}/{model}";
        string normal = $"{folder}/textures/{model}_nor_gl_2k.jpg", colour = $"{folder}/textures/{model}_diff_2k.jpg";
        Texture2D normalMap = FakeProject.ImportTexture(normal), colourMap = FakeProject.ImportTexture(colour);
        foreach (string file in new[] { $"{folder}/{model}.fbx", $"{folder}/{model}_Fractured.fbx" })
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = model };
            material.SetTexture("_BaseMap", colourMap);
            material.SetTexture("_BumpMap", normalMap);
            foreach (MeshRenderer renderer in AssetDatabase.LoadAssetAtPath<GameObject>(file).GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterial = material;
        }
        return (normal, colour);
    }

    static TextureImporter Importer(string path) => (TextureImporter)AssetImporter.GetAtPath(path);

    [Test]
    static void M11_TheModelsNormalMaps_AreImportedAsNormalMaps_SoTheyShadeRight()
    {
        ProjectWithItems();
        var (normal, colour) = Textures("ceramic_vase_02");
        TestRoomBuilder.CreateTestRoom();
        // 4.0 (spec §6.10): the item builder also caps each texture's phone size, a second re-import of every texture it uses
        T.Check(Importer(normal).textureType == TextureImporterType.NormalMap && FakeProject.Reimports(normal) == 2,
            $"the vase's normal map is imported as a normal map, applied once, plus the phone size cap (re-imported {FakeProject.Reimports(normal)}x)");
        T.Check(Importer(colour).textureType == TextureImporterType.Default && FakeProject.Reimports(colour) == 1, "its colour map is left as it is (only its phone size cap)");
        int again = FakeProject.Reimports(normal);
        TestRoomBuilder.CreateTestRoom();
        T.Check(FakeProject.Reimports(normal) == again, "building the room again re-imports nothing");
    }

    [Test]
    static void M12_AModelBuiltBefore_GetsItsNormalMapFixed_WhenTheRoomIsBuilt()
    {
        ProjectWithItems();
        var (normal, _) = Textures("Television_01_CRT");
        TestRoomBuilder.CreateTestRoom();
        // As a project where an older kit built the TV's prefab (menu 3 in v3.1) left it: prefab there, texture plain.
        Importer(normal).textureType = TextureImporterType.Default;
        TestRoomBuilder.CreateTestRoom();
        T.Check(Importer(normal).textureType == TextureImporterType.NormalMap && FakeProject.Reimports(normal) == 3,
            $"the room uses the TV's existing prefab, and still fixes its normal map (type {Importer(normal).textureType}, re-imported {FakeProject.Reimports(normal)}x)");
    }
}
