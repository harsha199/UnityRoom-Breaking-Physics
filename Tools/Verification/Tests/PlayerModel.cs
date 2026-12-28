// A stand-in for the player's FBX (the fake project has no FBX importer): the bones player.json lists, at their resting
// places and turned any way, and one renderer per part and level of detail as the real file has them.
using System;
using System.Collections.Generic;
using System.IO;
using FakeUnity;
using RageRoom;
using UnityEngine;

static class PlayerModel
{
    public const string Path = "Assets/Models/Character/player.fbx";
    public const string FactsPath = "Assets/Models/Character/player.json";
    public const string ArmPath = "Assets/Models/Character/player_arm_r.fbx", AssetPath = "Assets/_Project/Resources/PlayerCharacter.asset";
    public static readonly string[] Parts = { "Body", "Arms", "Head", "Hair" }, Levels = { "High", "Medium", "Low" };

    public static BodyFacts Facts() => BodyFacts.Read(File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, FactsPath)));

    public static GameObject Make(bool turned = true)
    {
        BodyFacts facts = Facts();
        var root = new GameObject("player");
        var armature = new GameObject("Armature");
        armature.transform.SetParent(root.transform, false);
        armature.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // as Blender's exports have it
        var made = new Dictionary<string, Transform>();
        int k = 0;
        foreach (BodyFacts.Bone b in facts.bones)
        {
            Transform t = new GameObject(b.name).transform;
            t.SetParent(string.IsNullOrEmpty(b.parent) ? armature.transform : made[b.parent], false);
            t.SetPositionAndRotation(BodyFacts.V(b.head), turned ? Quaternion.Euler(37f + 11f * k, -12f + 7f * k, 55f - 5f * k) : Quaternion.identity);
            made[b.name] = t;
            k++;
        }
        foreach (string part in Parts)
            foreach (string level in Levels)
            {
                var o = new GameObject($"{part}_{level}");
                o.transform.SetParent(root.transform, false);
                o.AddComponent<SkinnedMeshRenderer>();
            }
        return root;
    }

    static readonly string[] s_slots = { "skin_head", "skin_hands", "eyes", "hair", "shirt", "trousers", "shoes" };

    static Material[] Slots(params string[] names)
    {
        var m = new Material[names.Length];
        for (int i = 0; i < m.Length; i++) m[i] = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = names[i] };
        return m;
    }

    /// <summary>Puts the character into the project as the kit has it: both models and Resources/PlayerCharacter.asset.</summary>
    public static PlayerLook Import()
    {
        GameObject body = Make();
        foreach (SkinnedMeshRenderer r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            r.sharedMaterials = r.name.StartsWith("Body") ? Slots("shirt", "trousers", "shoes") : r.name.StartsWith("Arms") ? Slots("skin_hands", "shirt")
                : r.name.StartsWith("Head") ? Slots("skin_head", "eyes") : Slots("hair");
        FakeProject.ImportModel(Path, body);
        HandModel.Import(true, ArmPath);
        var arm = (GameObject)FakeProject.Assets[ArmPath];
        foreach (string level in new[] { "High", "Low" })
        {
            var o = new GameObject("Arm_" + level);
            o.transform.SetParent(arm.transform, false);
            o.AddComponent<SkinnedMeshRenderer>().sharedMaterials = Slots("skin_hands", "shirt");
        }
        UnityEngine.Object.DestroyImmediate(arm.transform.Find("Hand_R").gameObject);
        var look = ScriptableObject.CreateInstance<PlayerLook>();
        look.name = PlayerLook.ResourceName;
        look.body = body;
        look.arm = arm;
        look.facts = (TextAsset)FakeProject.Assets[FactsPath];
        look.handSpec = (TextAsset)FakeProject.Assets[HandModel.SpecPath];
        look.materials = Slots(s_slots);
        look.lightMaterials = Slots(Array.ConvertAll(s_slots, s => s + "_low"));
        FakeProject.Assets[AssetPath] = look;
        return look;
    }
}
