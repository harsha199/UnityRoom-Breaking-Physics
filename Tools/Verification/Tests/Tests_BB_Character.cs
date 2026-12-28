using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

/// <summary>The player's character, phase 1: its budgets, its files, its poses and the tool that photographs it.</summary>
static class BB_Character
{
    static string Kit(string path) => Path.Combine(FakeProject.KitRoot, path);

    static CharacterBuilder.Facts Facts()
    {
        Sim.Reset();
        FakeProject.Reset();
        CharacterBuilder.Facts facts = CharacterBuilder.ReadFacts();
        T.Check(facts != null, CharacterBuilder.FactsPath + " can be read");
        return facts;
    }

    [Test]
    static void BB01_ItStaysWithinTheTrianglesItWasGiven()
    {
        CharacterBuilder.Facts facts = Facts();
        T.Check(string.Join(" ", facts.levels.Select(l => l.level)) == "High Medium Low", "three levels of detail");
        var most = new Dictionary<string, int> { ["High"] = 40_000, ["Medium"] = 22_000, ["Low"] = 11_000 };
        foreach (CharacterBuilder.LevelFacts level in facts.levels)
        {
            T.Check(level.triangles > 0 && level.triangles <= most[level.level], $"{level.level}: {level.triangles:N0} triangles, at most {most[level.level]:N0}");
            T.Check(level.parts.Sum(p => p.triangles) == level.triangles, level.level + ": the parts add up");
            T.Check(level.parts.Single(p => p.material == "hair").triangles > 1500, level.level + ": still long hair");
        }
        T.Check(facts.arms.Length == 2 && facts.arms[0].trianglesBothArms <= 12_000 && facts.arms[1].trianglesBothArms <= 6_000, "both first-person arms: 12,000 on High, 6,000 on Low");
        T.Check(facts.materials.Length == 7, "seven materials");
        T.Near(facts.heightMetres, 1.75f, 0.01f, "her height");
    }

    [Test]
    static void BB02_ItsPicturesAreThere_NoLargerThan2K_AndFitInMemory()
    {
        CharacterBuilder.Facts facts = Facts();
        foreach (CharacterBuilder.TextureFacts t in facts.textures)
        {
            T.Check(File.Exists(Kit($"{CharacterBuilder.Textures}/{t.name}")), t.name + " is in the project");
            T.Check(t.width <= 2048 && t.height <= 2048, $"{t.name}: {t.width} x {t.height}");
        }
        foreach (string need in new[] { "head_color", "head_normal", "head_mask", "hand_color", "hand_normal", "hand_mask", "eye_color", "hair_color", "hair_data", "shirt_color", "shirt_normal", "trousers_color", "trousers_normal", "shoes_color", "shoes_normal", "weave_normal" })
            T.Check(facts.textures.Any(t => t.name == need + ".png"), need + " is listed");
        T.Check(facts.textures.Length == 16, $"{facts.textures.Length} textures: none that no material uses");
        T.Check(facts.textureMegabytesIPhone <= 32f, $"{facts.textureMegabytesIPhone} MB on a phone");
        T.Check(File.Exists(Kit(CharacterBuilder.ModelPath)) && File.Exists(Kit(CharacterBuilder.ArmPath)), "the two models are in the project");
    }

    [Test]
    static void BB03_TheBaseMeshIsCredited_WithALicenceThatAllowsSelling()
    {
        FakeProject.Reset();
        Credits credits = RageRoomSetup.EnsureCredits(out _);
        Credits.Entry e = credits.entries.FirstOrDefault(x => x.what != null && x.what.StartsWith("MakeHuman", StringComparison.Ordinal));
        T.Check(e.licence == "CC0 1.0" && e.source.StartsWith("https://", StringComparison.Ordinal), "MakeHuman's base mesh, CC0, with its address");
    }

    /// <summary>A little skeleton whose bones are turned any way they like, as an imported model's are.</summary>
    static GameObject Skeleton(CharacterBuilder.Pose pose, bool turned)
    {
        var root = new GameObject("player");
        Transform at = root.transform;
        int k = 0;
        foreach (CharacterBuilder.BoneTurn b in pose.bones)
        {
            Transform t = new GameObject(b.bone).transform;
            t.SetParent(at, false);
            t.localPosition = new Vector3(0.01f * k, 0.05f, 0.02f);
            t.localRotation = turned ? Quaternion.Euler(31f * k, 17f - 9f * k, 5f * k) : Quaternion.identity;
            if (++k % 3 != 0) at = t;
        }
        return root;
    }

    [Test]
    static void BB04_APoseLooksTheSame_WhicheverWayTheModelsBonesAreTurned()
    {
        CharacterBuilder.Facts facts = Facts();
        foreach (string name in new[] { "relaxed", "open", "bat" })
        {
            CharacterBuilder.Pose pose = CharacterBuilder.FindPose(facts, name);
            T.Check(pose != null && pose.bones.Length > 10, name + " is in the file");
            foreach (CharacterBuilder.BoneTurn b in pose.bones)
                T.Near(b.turn.Sum(x => x * x), 1f, 1e-3f, $"{name}, {b.bone}: a turn");
            T.Check(pose.bones.Select(b => b.bone).Distinct().Count() == pose.bones.Length, name + ": each bone once");
            foreach (bool turned in new[] { false, true })
            {
                GameObject body = Skeleton(pose, turned);
                body.transform.rotation = Quaternion.Euler(0f, 130f, 0f);
                var before = body.GetComponentsInChildren<Transform>(true).ToDictionary(t => t.name, t => t.rotation);
                T.Check(CharacterBuilder.SetPose(body, pose), name + ": every bone was found");
                foreach (CharacterBuilder.BoneTurn b in pose.bones)
                {
                    Transform bone = body.GetComponentsInChildren<Transform>(true).Single(t => t.name == b.bone);
                    Quaternion carried = Quaternion.identity;
                    for (Transform t = bone; t != body.transform; t = t.parent)
                    {
                        float[] q = pose.bones.Single(x => x.bone == t.name).turn;
                        carried = new Quaternion(q[0], q[1], q[2], q[3]) * carried;
                    }
                    Quaternion root = body.transform.rotation;
                    T.Near(Quaternion.Angle(bone.rotation, root * carried * Quaternion.Inverse(root) * before[b.bone]), 0f, 0.3f, $"{name}, {b.bone}");
                }
                UnityEngine.Object.DestroyImmediate(body);
            }
        }
        T.Check(!CharacterBuilder.SetPose(new GameObject("empty"), CharacterBuilder.FindPose(facts, "bat")), "a model without the bones says so");
    }

    [Test]
    static void BB05_MaterialsAreMadeOnce_TheLightOnesLeaveTheWeaveOut()
    {
        Facts();
        foreach (CharacterBuilder.TextureFacts t in CharacterBuilder.ReadFacts().textures) FakeProject.ImportTexture($"{CharacterBuilder.Textures}/{t.name}");
        CharacterBuilder.EnsureImports();
        UnityEditor.TextureImporter Importer(string name) => (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath($"{CharacterBuilder.Textures}/{name}.png");
        T.Check(Importer("shirt_normal").textureType == UnityEditor.TextureImporterType.NormalMap && !Importer("head_mask").sRGBTexture && !Importer("hair_data").sRGBTexture && Importer("head_color").sRGBTexture, "normal maps, numbers and colours each as what they are");
        T.Check(Importer("hair_color").mipMapsPreserveCoverage && !Importer("shirt_color").mipMapsPreserveCoverage, "hair does not thin out with distance");
        int before = FakeProject.Reimports($"{CharacterBuilder.Textures}/shirt_normal.png");
        CharacterBuilder.EnsureImports();
        T.Check(FakeProject.Reimports($"{CharacterBuilder.Textures}/shirt_normal.png") == before, "a second run changes nothing");
        Dictionary<string, Material> high = CharacterBuilder.EnsureMaterials(false), low = CharacterBuilder.EnsureMaterials(true);
        T.Check(high != null && low != null && high.Count == 7 && low.Count == 7, "seven each");
        T.Check(ReferenceEquals(high["hair"], CharacterBuilder.EnsureMaterials(false)["hair"]), "made once");
        T.Check(high["shirt"].IsKeywordEnabled("_DETAIL_MULX2") && !low["shirt"].IsKeywordEnabled("_DETAIL_MULX2"), "the weave is for High");
        foreach (string shader in new[] { "Skin", "Hair" })
        {
            string text = File.ReadAllText(Kit($"Assets/_Project/Shaders/{shader}.shader"));
            T.Check(text.Contains($"Shader \"RageRoom/{shader}\"") && text.Contains("_Cheap (") && text.Contains("_BaseMap ("), shader + ".shader has the name and the settings the materials use");
        }
        T.Check(high["skin_hands"].GetFloat("_Cheap") == 0f && low["skin_hands"].GetFloat("_Cheap") == 1f, "skin has a light version");
    }

    [Test]
    static void BB06_TheRoomsAreOnlyLookedAt()
    {
        Room.Build(play: false);
        CharacterBuilder.Facts facts = CharacterBuilder.ReadFacts();
        HandModel.Import(true, CharacterBuilder.ArmPath);
        var every = new CharacterBuilder.Pose { bones = facts.poses.SelectMany(p => p.bones).GroupBy(b => b.bone).Select(g => g.First()).ToArray() };
        FakeProject.ImportModel(CharacterBuilder.ModelPath, Skeleton(every, true));
        string folder = Path.Combine(Path.GetTempPath(), "rageroom_character_" + Guid.NewGuid().ToString("N"));
        try
        {
            Application.dataPath = Path.Combine(folder, "Assets");
            foreach ((string room, string scene) in CharacterScreens.Rooms)
            {
                T.Check(File.Exists(Kit(scene)), scene + " is where the tool looks");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, scene)));
                File.WriteAllText(Path.Combine(folder, scene), room);
            }
            int saved = FakeProject.SavedScenes.Count;
            string problem = CharacterScreens.TakeAll(out int count);
            T.Check(problem == null, problem);
            string[] files = Directory.GetFiles(Path.Combine(folder, CharacterScreens.OutFolder)).Select(Path.GetFileName).ToArray();
            int each = CharacterScreens.Views.Length + 1, standing = CharacterScreens.Views.Count(v => v.pose == "relaxed");
            T.Check(count == 2 * each + standing && files.Length == count, $"{count} pictures: each view once in each room, your own view, and the Wooden Room's turned set");
            T.Check(files.Count(f => f.StartsWith("unity_wooden_turned90_")) == standing && !files.Any(f => f.StartsWith("unity_neon_turned")), "the turned set: every view of her standing, only in the Wooden Room");
            T.Check(FakeProject.SavedScenes.Count == saved, "no scene was saved");
            foreach ((string room, string scene) in CharacterScreens.Rooms) T.Check(File.ReadAllText(Path.Combine(folder, scene)) == room, room + " was not written to");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Test]
    static void BB07_AWallInTheWay_BringsTheCameraIn_AndKeepsTheFraming()
    {
        Sim.Reset();
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0f, 1f, -3f);
        wall.transform.localScale = new Vector3(6f, 4f, 0.2f);
        var me = new GameObject("me").transform;
        Physics.SyncTransforms();
        Vector3 at = new Vector3(0f, 1f, 0f), from = new Vector3(0f, 1f, -4.2f);
        float fov = 26f, seen = Mathf.Tan(13f * Mathf.Deg2Rad) * 4.2f;
        CharacterScreens.PullIn(at, me, ref from, ref fov, new System.Text.StringBuilder(), "back");
        T.Check(from.z > -2.9f && from.z < -2.5f, $"in front of the wall ({from.z:0.00})");
        T.Near(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * -from.z, seen, 0.01f, "as much of her in the picture as before");
        from = new Vector3(0f, 1f, 4.2f);
        fov = 26f;
        CharacterScreens.PullIn(at, me, ref from, ref fov, new System.Text.StringBuilder(), "front");
        T.Check(from.z == 4.2f && fov == 26f, "nothing in the way: nothing changes");
    }

    [Test]
    static void BB08_ALogAcrossHerShins_MovesHerToWhereTheLegsShow()
    {
        Sim.Reset();
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.1f, 0f);
        floor.transform.localScale = new Vector3(20f, 0.2f, 20f);
        var log = GameObject.CreatePrimitive(PrimitiveType.Cube); // low: the line to her chest passes over it
        log.transform.position = new Vector3(0f, 0.25f, 0.8f);
        log.transform.localScale = new Vector3(1.6f, 0.5f, 0.4f);
        var me = new GameObject("me").transform;
        Physics.SyncTransforms();
        T.Check(CharacterScreens.Hidden(Vector3.zero, Quaternion.identity, me) > 0, "the log hides her legs at the start");
        Quaternion facing = Quaternion.identity;
        Vector3 spot = CharacterScreens.ClearSpot(Vector3.zero, ref facing, me, new System.Text.StringBuilder(), "wooden");
        T.Check(CharacterScreens.Hidden(spot, facing, me) == 0, $"all of her shows from {spot}");
        T.Check(spot.magnitude <= 3.5f && Mathf.Abs(spot.y) < 0.05f, $"near the start, on the floor ({spot})");
        UnityEngine.Object.DestroyImmediate(log);
        Physics.SyncTransforms();
        T.Check(CharacterScreens.ClearSpot(Vector3.zero, ref facing, me, new System.Text.StringBuilder(), "wooden") == Vector3.zero, "nothing in the way: she stays");
    }

    [Test]
    static void BB09_HairClothesAndSkinSoftenColouredLight()
    {
        Facts();
        foreach (CharacterBuilder.TextureFacts tex in CharacterBuilder.ReadFacts().textures) FakeProject.ImportTexture($"{CharacterBuilder.Textures}/{tex.name}");
        foreach (bool low in new[] { false, true })
        {
            Dictionary<string, Material> made = CharacterBuilder.EnsureMaterials(low);
            foreach (string name in new[] { "hair", "shirt", "trousers", "shoes" })
                T.Check(made[name].shader.name.StartsWith("RageRoom/") && made[name].GetFloat("_Soften") > 0.4f, name + " softens coloured light");
            T.Check(made["skin_head"].GetFloat("_Soften") > 0.4f && made["skin_hands"].GetFloat("_Soften") > 0.4f, "so does her skin");
            T.Check(made["hair"].GetFloat("_RootLight") >= 0.5f, "the roots on top of her head are not left black");
            T.Check(made["eyes"].GetFloat("_Soften") > 0.4f, "the whites of her eyes stay white");
            T.Check(made["shirt"].GetFloat("_BumpScale") < 0.6f && made["trousers"].GetFloat("_BumpScale") == 1f, "the shirt's ripples are calmed");
        }
        // a material made before this rule is brought up to date, and stays the same asset
        Material shirt = CharacterBuilder.EnsureMaterials(false)["shirt"];
        shirt.shader = Shader.Find(CharacterBuilder.LitShader);
        shirt.SetFloat("_Soften", 0f);
        Material again = CharacterBuilder.EnsureMaterials(false)["shirt"];
        T.Check(ReferenceEquals(again, shirt) && again.shader.name == CharacterBuilder.ClothShader && again.GetFloat("_Soften") > 0.4f, "an older material is updated in place");
    }

    static GameObject Box(Vector3 at, Vector3 size, bool collider = true)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.transform.position = at;
        box.transform.localScale = size;
        if (!collider) UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
        return box;
    }

    static Transform Floored()
    {
        Sim.Reset();
        Box(new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f));
        return new GameObject("me").transform;
    }

    [Test]
    static void BB10_AThingSeenButWithNoColliderYet_StillCounts()
    {
        Transform me = Floored();
        Box(new Vector3(0f, 0.45f, 0.9f), new Vector3(1.8f, 0.9f, 0.5f), collider: false); // a log before Play builds its colliders
        Physics.SyncTransforms();
        T.Check(CharacterScreens.Hidden(Vector3.zero, Quaternion.identity, me) > 0, "the log hides her all the same");
    }

    [Test]
    static void BB11_ATableBehindHerHeels_Counts()
    {
        Transform me = Floored();
        Box(new Vector3(-0.8f, 0.2f, -0.17f), new Vector3(0.3f, 0.4f, 0.1f)); // seen from her left, it covers the heels, not the middle
        Physics.SyncTransforms();
        T.Check(CharacterScreens.Hidden(Vector3.zero, Quaternion.identity, me) > 0, "heels hidden");
    }

    [Test]
    static void BB12_AWallJustBehindHer_MovesHerOut_SoHerHeadIsNotCutOff()
    {
        Transform me = Floored();
        Box(new Vector3(0f, 1.5f, -1f), new Vector3(8f, 3f, 0.2f));
        Physics.SyncTransforms();
        T.Check(CharacterScreens.Hidden(Vector3.zero, Quaternion.identity, me) > 0, "the back camera has no room there");
        Quaternion facing = Quaternion.identity;
        Vector3 spot = CharacterScreens.ClearSpot(Vector3.zero, ref facing, me, new System.Text.StringBuilder(), "neon");
        T.Check(CharacterScreens.Hidden(spot, facing, me) == 0, $"room for every camera at {spot}, turned {facing.eulerAngles.y}");
    }

    [Test]
    static void BB13_ALowRimInFrontOfHerToes_Counts()
    {
        Transform me = Floored();
        Box(new Vector3(0f, 0.04f, 0.35f), new Vector3(1.2f, 0.08f, 0.1f)); // a pool's edge
        Physics.SyncTransforms();
        T.Check(CharacterScreens.Hidden(Vector3.zero, Quaternion.identity, me) > 0, "the soles of her shoes are behind it");
    }

    [Test]
    static void BB14_WhatIsStillInTheWay_IsNamedToBeHidden_NeverTheFloorOrAWall()
    {
        Transform me = Floored();
        GameObject log = Box(new Vector3(0f, 0.45f, 0.9f), new Vector3(1.8f, 0.9f, 0.5f));
        Box(new Vector3(0f, 1.5f, -6f), new Vector3(12f, 3f, 0.2f));
        Physics.SyncTransforms();
        var front = CharacterScreens.Views.First(v => v.name == "front");
        List<Renderer> way = CharacterScreens.InTheWay(Vector3.zero, Quaternion.identity, front, front.from, me);
        T.Check(way.Count == 1 && way[0].gameObject == log, $"just the log ({way.Count})");
    }

    [Test]
    static void BB15_AFlatMagentaPatch_IsFound_NotTheRoomsPinkNeon()
    {
        var picture = new Color32[20 * 10];
        for (int i = 0; i < picture.Length; i++) picture[i] = new Color32(255, 40, 160, 255); // a neon tube
        T.Check(CharacterScreens.MagentaAt(picture, 20, 10) == null, "neon is not a fault");
        for (int y = 2; y < 6; y++)
            for (int x = 4; x < 12; x++) picture[y * 20 + x] = new Color32(255, 0, 255, 255);
        Vector2? at = CharacterScreens.MagentaAt(picture, 20, 10);
        T.Check(at != null, "found");
        T.Near(at.Value.x, 8f / 20f, 0.026f, "across");
        T.Near(at.Value.y, 4f / 10f, 0.051f, "up");
        // something stands in front of its middle: the answer is still a magenta pixel
        for (int y = 3; y < 6; y++)
            for (int x = 6; x < 10; x++) picture[y * 20 + x] = new Color32(90, 90, 90, 255);
        at = CharacterScreens.MagentaAt(picture, 20, 10);
        Color32 there = picture[(int)(at.Value.y * 10f) * 20 + (int)(at.Value.x * 20f)];
        T.Check(there.r == 255 && there.g == 0 && there.b == 255, "on the patch, not on what covers it");
    }

    [Test]
    static void BB16_WhatIsBehindAPixel_IsNamed_NearestFirst()
    {
        Floored();
        GameObject near = Box(new Vector3(0f, 1f, 3f), Vector3.one * 0.3f), far = Box(new Vector3(0f, 1f, 6f), Vector3.one * 2f);
        near.name = "Small Box";
        far.name = "Wall Cupboard";
        string said = CharacterScreens.WhatIsAlong(new Ray(new Vector3(0f, 1f, 0f), Vector3.forward));
        int a = said.IndexOf("Small Box"), b = said.IndexOf("Wall Cupboard");
        T.Check(a >= 0 && b > a, said);
    }

    [Test]
    static void BB17_TheWoodenRoom_AlsoGetsASetTurnedAQuarter()
    {
        var start = Quaternion.Euler(0f, 30f, 0f);
        var wooden = CharacterScreens.Sets("wooden", start);
        T.Check(wooden.Count == 2 && wooden[1].mark == "turned90_", "a second set");
        T.Near(Quaternion.Angle(start, wooden[1].facing), 90f, 0.1f, "with the light where it was in report 21");
        T.Check(CharacterScreens.Sets("neon", start).Count == 1, "only the Wooden Room");
    }

    [Test]
    static void BB18_TheTurnedSet_LooksForItsOwnSpot_AndKeepsItsDirection()
    {
        Transform me = Floored();
        Box(new Vector3(-1f, 1.5f, 0f), new Vector3(0.2f, 3f, 8f)); // facing right, this wall is just behind her
        Physics.SyncTransforms();
        Quaternion right = Quaternion.Euler(0f, 90f, 0f), facing = right;
        var notes = new System.Text.StringBuilder();
        Vector3 spot = CharacterScreens.ClearSpot(Vector3.zero, ref facing, me, notes, "wooden turned90", false);
        T.Check(Quaternion.Angle(facing, right) < 0.1f, "she is not turned back out of the light the set is for");
        T.Check(spot != Vector3.zero && CharacterScreens.Hidden(spot, right, me) == 0, $"a clear spot for this direction ({spot})");
        T.Check(notes.ToString().StartsWith("wooden turned90: she stands") && !notes.ToString().Contains("degrees"), notes.ToString());
    }
}
