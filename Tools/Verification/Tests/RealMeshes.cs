// The calibration items' real meshes (Tools/PhysicsCheck/data/meshes, written by export_meshes.py in Blender) loaded as
// the models Unity would import, so ItemBuilder measures mass, balance and inertia from the real shapes, as in the game.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FakeUnity;
using UnityEngine;

static class RealMeshes
{
    public static string Folder => Path.Combine(FakeProject.KitRoot, "Tools", "PhysicsCheck", "data", "meshes");

    /// <summary>The manifest's asset path for an item id, or null.</summary>
    public static string ManifestPath(string id)
        => FakeProject.Assets.Keys.FirstOrDefault(k => k.StartsWith(ContentStandIns.Root + "/", StringComparison.Ordinal)
                                                       && k.EndsWith("/" + id + ".model.json", StringComparison.Ordinal));

    /// <summary>
    /// Registers &lt;id&gt;.fbx (and &lt;id&gt;_Fractured.fbx when the item breaks) next to its manifest, made from the OBJ files.
    /// False if the manifest or the OBJ of the whole model is missing.
    /// </summary>
    public static bool Import(string id)
    {
        string manifest = ManifestPath(id);
        string whole = Path.Combine(Folder, id + ".obj");
        if (manifest == null || !File.Exists(whole)) return false;
        string folder = manifest.Substring(0, manifest.LastIndexOf('/'));
        FakeProject.ImportModel($"{folder}/{id}.fbx", Load(whole, id));
        string pieces = Path.Combine(Folder, id + "_Fractured.obj");
        if (File.Exists(pieces)) FakeProject.ImportModel($"{folder}/{id}_Fractured.fbx", Load(pieces, id + "_Fractured"));
        return true;
    }

    /// <summary>An OBJ as an imported model: a root at the origin, one child per "o", one submesh per "usemtl s&lt;k&gt;".</summary>
    public static GameObject Load(string path, string rootName)
    {
        var root = new GameObject(rootName);
        var points = new List<Vector3>();
        string name = null;
        var used = new List<int>();          // global indices this object uses, in order
        var local = new Dictionary<int, int>();
        var slots = new SortedDictionary<int, List<int>>();
        int slot = 0;

        void Flush()
        {
            if (name == null) return;
            var mesh = new Mesh { name = name };
            mesh.vertices = used.Select(i => points[i]).ToArray();
            int count = slots.Count == 0 ? 1 : slots.Keys.Max() + 1;
            mesh.subMeshCount = count;
            foreach (var s in slots) mesh.SetTriangles(s.Value.ToArray(), s.Key);
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            used.Clear(); local.Clear(); slots.Clear(); slot = 0;
        }

        int Local(string token)
        {
            int global = int.Parse(token.Split('/')[0], CultureInfo.InvariantCulture) - 1;
            if (!local.TryGetValue(global, out int i)) { i = used.Count; used.Add(global); local[global] = i; }
            return i;
        }

        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.StartsWith("o ", StringComparison.Ordinal)) { Flush(); name = line.Substring(2).Trim(); }
            else if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                points.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
            }
            else if (line.StartsWith("usemtl s", StringComparison.Ordinal)) slot = int.Parse(line.Substring(8), CultureInfo.InvariantCulture);
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (!slots.TryGetValue(slot, out List<int> tris)) slots[slot] = tris = new List<int>();
                for (int k = 2; k + 1 < p.Length; k++) { tris.Add(Local(p[1])); tris.Add(Local(p[k])); tris.Add(Local(p[k + 1])); }
            }
        }
        Flush();
        return root;
    }

    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
}

/// <summary>
/// The arsenal's models, as the kit's builder finds them in the project: the real meshes of every weapon (the same OBJ
/// files the calibration uses), registered next to their manifests. Parsed once, then a copy is registered per room.
/// </summary>
static class WeaponModels
{
    /// <summary>Every weapon model the arsenal is built from (spec §6.6), by model id.</summary>
    public static readonly string[] Ids =
    {
        "baseball_bat", "iron_rod", "crowbar_01", "sledgehammer_01", "ornate_medieval_mace", "ornate_war_hammer",
        "frying_pan", "cross_pein_hammer", "pipe_wrench",
        "antique_katana_01", "wooden_handle_saber", "machete", "wooden_axe", "chef_knife",
        "stone_a", "stone_b", "stone_c", "baseball_01", "football", "bowling_ball", "korean_fire_extinguisher_01",
    };

    static readonly Dictionary<string, GameObject> s_templates = new Dictionary<string, GameObject>();

    /// <summary>Registers every weapon's model in the fake project (it keeps the manifests but not imported models between rooms).</summary>
    public static void Import()
    {
        foreach (string id in Ids)
        {
            string manifest = RealMeshes.ManifestPath(id);
            if (manifest == null) throw new CheckFailed($"{id}: its manifest is in the project");
            if (!s_templates.TryGetValue(id, out GameObject template) || template == null)
            {
                string whole = Path.Combine(RealMeshes.Folder, id + ".obj");
                if (!File.Exists(whole)) throw new CheckFailed($"{id}: its real mesh {whole} was exported");
                template = RealMeshes.Load(whole, id);
                template.SetActive(false);
                s_templates[id] = template;
            }
            string folder = manifest.Substring(0, manifest.LastIndexOf('/'));
            GameObject copy = UnityEngine.Object.Instantiate(template);
            copy.SetActive(true);
            FakeProject.ImportModel($"{folder}/{id}.fbx", copy);
        }
    }
}
