using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Rage Room's floor: randomly laid patches of 15 Poly Haven floor textures (CC0), all in one atlas so the floor
/// stays one material (one static batch) and costs no more texture memory than the single concrete set it replaced.
/// </summary>
static class AO_Floor
{
    static readonly string[] Ids =
    {
        "concrete_floor_worn_02", "garage_floor", "hangar_concrete_floor", "damaged_concrete_floor_03", "cracked_concrete",
        "metal_plate", "metal_plate_02", "green_metal_rust", "floor_klinkers_04", "brick_floor", "interior_tiles",
        "anti_skid_tiles", "brown_floor_tiles", "dark_wooden_planks", "old_wooden_floor_03",
    };

    static MeshRenderer[] Tiles(string shell) => Sim.Find(shell).GetComponentsInChildren<MeshRenderer>(true);

    /// <summary>The atlas cell (0-15, left to right from the top) a tile's UVs lie in; fails if they leave it.</summary>
    static int Cell(MeshRenderer tile)
    {
        Vector2[] uv = tile.GetComponent<MeshFilter>().sharedMesh.uv;
        int column = (int)(uv.Average(p => p.x) * 4f), row = (int)((1f - uv.Average(p => p.y)) * 4f);
        const float gutter = 8f / 2048f; // at least this far inside the cell, so mipmaps don't pick up the neighbour
        foreach (Vector2 p in uv)
            T.Check(p.x >= column * 0.25f + gutter && p.x <= (column + 1) * 0.25f - gutter
                && p.y >= 1f - (row + 1) * 0.25f + gutter && p.y <= 1f - row * 0.25f - gutter, $"{tile.name}: UV {p} stays inside its cell");
        return row * 4 + column;
    }

    static string Layout() => string.Join(";", new[] { "Floor (concrete)", "Garage Floor (concrete)" }.SelectMany(Tiles)
        .Select(t => t.name + "=" + string.Join(",", t.GetComponent<MeshFilter>().sharedMesh.uv.Select(p => $"{p.x:F4}/{p.y:F4}"))));

    [Test]
    static void AO01_TheFloorIsPatchesOfFifteenTextures_InOneMaterial_TheSameOnEveryRebuild()
    {
        Room.Build(play: false);
        Material m = null;
        foreach (string shell in new[] { "Floor (concrete)", "Garage Floor (concrete)" })
            foreach (MeshRenderer tile in Tiles(shell))
            {
                if (m == null) m = tile.sharedMaterial;
                T.Check(tile.sharedMaterial == m, $"{shell}, {tile.name}: one material for the whole floor");
            }
        T.Check(m.name == "Room_FloorPatches", "the floor wears the patch atlas: " + m.name);
        foreach ((string slot, string texture) in new[] { ("_BaseMap", "FloorAtlas_Albedo"), ("_BumpMap", "FloorAtlas_Normal"), ("_MetallicGlossMap", "FloorAtlas_Mask") })
            T.Check(m.GetTexture(slot) != null && m.GetTexture(slot).name == texture, $"{slot} is {texture}");
        T.Check(m.GetTextureScale("_BaseMap") == Vector2.one, "the UVs address the atlas directly");

        MeshRenderer[] main = Tiles("Floor (concrete)");
        var at = main.ToDictionary(t => (Mathf.RoundToInt(t.transform.position.x * 100f), Mathf.RoundToInt(t.transform.position.z * 100f)), Cell);
        T.Check(at.Values.Distinct().OrderBy(c => c).SequenceEqual(Enumerable.Range(0, 15)), $"all 15 textures are on the floor ({at.Values.Distinct().Count()})");
        float brick = at.Values.Count(c => c == 8) / (float)main.Length;
        T.Check(brick > 0.47f && brick < 0.53f, $"floor_klinkers_04 is half the floor: {brick:P0}");
        T.Check(at.Values.Where(c => c != 8).GroupBy(c => c).All(g => g.Count() <= main.Length / 10), "none of the others takes over the rest");
        MeshRenderer[] garageTiles = Tiles("Garage Floor (concrete)");
        float garageBrick = garageTiles.Count(t => Cell(t) == 8) / (float)garageTiles.Length;
        T.Check(garageBrick > 0.4f && garageBrick < 0.6f, $"and about half the garage bay: {garageBrick:P0}");
        // The bricks all run one way, so neighbouring brick patches read as one floor.
        T.Check(main.Where(t => Cell(t) == 8).Select(t => t.GetComponent<MeshFilter>().sharedMesh.tangents[0].x).All(x => x > 0.9f), "bricks are not turned");
        int[] xs = at.Keys.Select(k => k.Item1).Distinct().OrderBy(v => v).ToArray(), zs = at.Keys.Select(k => k.Item2).Distinct().OrderBy(v => v).ToArray();
        int pairs = 0, same = 0;
        for (int i = 0; i < xs.Length; i++)
        for (int j = 0; j < zs.Length; j++)
        {
            if (i + 1 < xs.Length) { pairs++; if (at[(xs[i], zs[j])] == at[(xs[i + 1], zs[j])]) same++; }
            if (j + 1 < zs.Length) { pairs++; if (at[(xs[i], zs[j])] == at[(xs[i], zs[j + 1])]) same++; }
        }
        float share = same / (float)pairs;
        T.Check(share > 0.3f && share < 0.75f, $"patches, not confetti or slabs: {share:P0} of neighbouring tiles match");

        // Turned patches turn their normal map with them: the tangent is the way u increases.
        foreach (MeshRenderer tile in main)
        {
            Mesh mesh = tile.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] v = mesh.vertices;
            Vector2[] uv = mesh.uv;
            for (int i = 1; i < v.Length; i++)
            {
                if (Mathf.Abs(uv[i].x - uv[0].x) < 0.05f || Mathf.Abs(uv[i].y - uv[0].y) > 0.05f) continue;
                Vector4 t = mesh.tangents[0];
                T.Check(Vector3.Dot((v[i] - v[0]) * Mathf.Sign(uv[i].x - uv[0].x), new Vector3(t.x, t.y, t.z)) > 0.5f, $"{tile.name}: tangent follows u");
            }
        }

        // The garage floor reaches 10 cm under the room's at the doorway: two different textures mustn't flicker there.
        foreach (MeshRenderer garage in Tiles("Garage Floor (concrete)"))
            foreach (MeshRenderer room in main)
                if (garage.bounds.min.x < room.bounds.max.x - 0.001f && garage.bounds.min.z < room.bounds.max.z && garage.bounds.max.z > room.bounds.min.z)
                    T.Check(room.bounds.max.y - garage.bounds.max.y >= 0.001f, $"{garage.name}: lies just under the room's floor where they overlap");

        // The floor you hit is untouched.
        Collider floor = Sim.Find("Floor (concrete)").GetComponent<Collider>();
        T.Check(floor.sharedMaterial.name == "Concrete_Floor" && ((BoxCollider)floor).size == new Vector3(14.4f, 0.2f, 10.4f), "same collider and physics material");

        string first = Layout();
        Room.Build(play: false);
        T.Check(Layout() == first, "the same layout on every rebuild");
    }

    [Test]
    static void AO02_TheFloorTextures_AreCreditedCC0_AndTheOldConcreteSetIsNoLongerUsed()
    {
        Room.Build(play: false);
        var credits = AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        foreach (string id in Ids)
            T.Check(credits.entries.Any(e => e.source.EndsWith("/" + id) && e.licence == "CC0"), $"{id}: credited as CC0");
        // W15 leaves Room43_Concrete_* out of the texture memory: nothing in the room may draw with it.
        foreach (Renderer r in Sim.FindAll<Renderer>())
            foreach (Material m in r.sharedMaterials.Where(x => x != null))
                T.Check(m.GetTexture("_BaseMap") == null || !m.GetTexture("_BaseMap").name.StartsWith("Room43_Concrete_"), r.name + " still draws the old concrete");
    }
}

static class AO_StoneFloor
{
    [Test]
    static void AO03_WoodenRoom_StonePatchesCoverFortyPercent_WithAllTenStones_Irregularly()
    {
        const float W = 8.2f, L = 10.6f;
        var patches = StoneFloor.Layout(W, L, 911);
        float area = 0f;
        foreach (var p in patches) area += p.rect.width * p.rect.height;
        T.Check(Mathf.Abs(area / (W * L) - 0.4f) < 0.03f, $"stone covers {area / (W * L):P0} of the floor");
        var used = new System.Collections.Generic.HashSet<int>();
        foreach (var p in patches)
        {
            used.Add(p.stone);
            T.Check(p.rect.xMin >= -1e-3f && p.rect.yMin >= -1e-3f && p.rect.xMax <= W + 1e-3f && p.rect.yMax <= L + 1e-3f, "inside the room");
        }
        T.Check(used.Count == 10, $"all ten stones show ({used.Count})");
        var widths = new System.Collections.Generic.HashSet<int>();
        var starts = new System.Collections.Generic.HashSet<int>();
        for (int i = 0; i < patches.Count; i++)
        {
            Rect a = patches[i].rect;
            widths.Add(Mathf.RoundToInt(a.width * 10f)); starts.Add(Mathf.RoundToInt(a.xMin * 10f));
            T.Check(a.width <= 1.401f && a.height <= 1.401f, "no quad is bigger than one repeat of its stone, so nothing stretches");
            for (int j = i + 1; j < patches.Count; j++)
            {
                Rect b = patches[j].rect;
                float overX = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), overY = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                T.Check(!(overX > 0.001f && overY > 0.001f), "patches never overlap");
            }
        }
        T.Check(widths.Count >= 6 && starts.Count >= 12, $"irregular, not a chessboard ({widths.Count} widths, {starts.Count} left edges)");
        Mesh mesh = StoneFloor.Build(patches, new Vector3(-4f, 0.1f, 2f), W, L);
        T.Check(mesh.vertexCount == patches.Count * 4 && mesh.triangles.Length == patches.Count * 6 && mesh.normals[0] == Vector3.up, "one flat mesh, two triangles a patch");
    }
}
