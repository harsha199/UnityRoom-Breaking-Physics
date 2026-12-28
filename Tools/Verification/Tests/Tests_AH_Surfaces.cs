using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>4.3 surfaces: photo-scanned 2K sets on every big room surface.</summary>
static class AH_Surfaces
{
    static readonly string[] Surfaces = { RoomLook.Concrete, RoomLook.Plywood, RoomLook.Steel, RoomLook.Rubber, RoomLook.StainedWood, RoomLook.PoolTile };

    [Test]
    static void AH05_EveryRoomSurface_HasColourNormalAndMask_AtAtLeast512PixelsAMetre()
    {
        Room.Build(play: false);
        foreach (string name in Surfaces)
        {
            Material m = RoomLook.Get(name);
            var colour = m.GetTexture("_BaseMap") as Texture2D;
            var normal = m.GetTexture("_BumpMap") as Texture2D;
            var mask = m.GetTexture("_MetallicGlossMap") as Texture2D;
            T.Check(colour != null && colour.name.StartsWith("Room43_") && normal != null && normal.name.StartsWith("Room43_") && mask != null,
                $"{name}: a photo colour map, a normal map and a mask ({(colour == null ? "none" : colour.name)})");
            T.Check(m.GetTexture("_OcclusionMap") == mask, name + ": the mask's green is its contact shadow");
            T.Check(m.GetFloat("_SmoothnessTextureChannel") == 0f && m.GetFloat("_Smoothness") == 1f, name + ": gloss from the mask's alpha");
            float metres = 1f / m.GetTextureScale("_BaseMap").x;
            T.Check(colour.width >= 2048 && colour.width / metres >= 512f, $"{name}: {colour.width / metres:F0} pixels a metre");
            T.Check(((TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal))).textureType == TextureImporterType.NormalMap, name + ": normal map imported as one");
            T.Check(!((TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mask))).sRGBTexture, name + ": mask read as numbers, not colour");
        }
    }

    [Test]
    static void AH05b_ARoomBuiltWith4_2_GetsTheNewSurfaces_ButOneYouRetexturedIsKept()
    {
        Room.Build(play: false);
        Material floor = RoomLook.Get(RoomLook.Concrete), wall = RoomLook.Get(RoomLook.Plywood);
        floor.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(RoomLook.TextureFolder + "/Room_Concrete_Albedo.png")); // as 4.2 left it
        floor.SetTexture("_MetallicGlossMap", null);
        var mine = new Texture2D(64, 64) { name = "my_wallpaper" };
        wall.SetTexture("_BaseMap", mine);
        RoomLook.Get(RoomLook.Concrete);
        RoomLook.Get(RoomLook.Plywood);
        T.Check(floor.GetTexture("_BaseMap").name == "Room43_Concrete_Albedo" && floor.GetTexture("_MetallicGlossMap") != null, "the 4.2 floor gets the 4.3 photo set");
        T.Check(wall.GetTexture("_BaseMap") == mine, "a wall you retextured keeps your texture");
    }

    [Test]
    static void AH06_TheCredits_NameEveryPolyHavenSet()
    {
        string file = System.IO.Path.Combine(FakeProject.KitRoot, "Assets/_Project/Art/Room/credits_polyhaven_43.json");
        string json = System.IO.File.ReadAllText(file);
        foreach (string id in new[] { "concrete_floor_worn_001", "black_painted_planks", "coated_pine", "rubber_tiles", "metal_plate_02", "floor_tiles_08" })
            T.Check(json.Contains("\"" + id + "\"") && json.Contains("CC0"), id + " is credited");
    }
}
