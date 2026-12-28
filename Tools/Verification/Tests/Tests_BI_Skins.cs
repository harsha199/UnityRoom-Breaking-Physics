using FakeUnity;
using RageRoom.EditorTools;
using UnityEngine;

// Models whose FBX links no colour picture came in white: their slots get the picture that lies beside them.
static class BI_Skins
{
    [Test] static void BI_AWhiteSlotGetsThePictureBesideItsModel()
    {
        Room.Build(play: false);
        // The stand-in lists no pictures under Assets/Models: hand it the ones that are on disk.
        foreach (string id in new[] { "wd_desk", "wd_bench", "wd_ladder", "wd_tv" })
            foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(FakeProject.KitRoot, $"Assets/Models/Modelled/{id}/textures"), "*.jpg"))
            {
                string path = $"Assets/Models/Modelled/{id}/textures/{System.IO.Path.GetFileName(file)}";
                FakeProject.Assets[path] = new Texture2D(4, 4) { name = System.IO.Path.GetFileNameWithoutExtension(file) };
            }
        foreach (var (id, slot) in new[] { ("wd_desk", "oak_veneer_02.001"), ("wd_desk", "walnut_veneer.001"), ("wd_bench", "smoked_walnut_veneer.001"), ("wd_ladder", "oak_veneer_02.001"), ("wd_tv", "Television_01") })
        {
            ItemBuilder.TryLoad(RealMeshes.ManifestPath(id), out ModelManifest m, out _);
            var bare = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = slot };
            Material skin = ItemBuilder.Skin(bare, m);
            T.Check(skin != null && skin.GetTexture("_BaseMap") != null, $"{id} {slot} stays white");
            T.Check(ItemBuilder.Skin(skin, m) == null, $"{id} {slot}: a slot with a picture is left alone");
        }
        ItemBuilder.TryLoad(RealMeshes.ManifestPath("wd_desk"), out ModelManifest desk, out _);
        T.Check(ItemBuilder.Skin(new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "iron" }, desk) == null, "iron has no picture");
    }

    // The desk is not in the objects file: it stayed white until placing the objects also looked at the room's older things.
    [Test] static void BI_PlacingTheObjectsPutsPicturesOnTheDeskBuiltEarlier()
    {
        Room.Build(play: false);
        foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(FakeProject.KitRoot, "Assets/Models/Modelled/wd_desk/textures"), "*.jpg"))
            FakeProject.Assets["Assets/Models/Modelled/wd_desk/textures/" + System.IO.Path.GetFileName(file)] = new Texture2D(4, 4);
        FakeProject.Assets[RoomObjects.LayoutPath] = new TextAsset(System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, RoomObjects.LayoutPath)));
        ItemBuilder.TryLoad(RealMeshes.ManifestPath("wd_desk"), out ModelManifest m, out _);
        GameObject desk = ItemBuilder.EnsureItem(m, out _, out string problem);
        T.Check(desk != null, $"the desk builds: {problem}");
        Renderer renderer = desk.GetComponentsInChildren<Renderer>(true)[0];
        renderer.sharedMaterials = new[] { new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "walnut_veneer" } };
        RoomObjects.Place(new GameObject("room").transform, (x, y, z) => new Vector3(x, z, -y));
        T.Check(renderer.sharedMaterials[0].GetTexture("_BaseMap") != null, "the desk built earlier stays white");
    }
}
