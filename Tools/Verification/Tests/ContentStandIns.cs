// Stand-ins for the Blender pipeline's FBX files, made from the real manifests and break graphs in Assets/Models.
// The fake project has no FBX importer, so each model becomes boxes in the right places: the item's bounds, its
// collision shells, its weapon mass parts, and one box per fractured piece at the piece's real centroid and volume.
using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using UnityEngine;

static class ContentStandIns
{
    public const string Root = "Assets/Models";

    // Read with a DTO of the harness's own (not the kit's ModelManifest), so a bug in the kit's reader can't hide here.
#pragma warning disable 0649
    [Serializable] sealed class Manifest
    {
        public string id = "", kind = "", pieces = "", graph = "";
        public Vector3 boundsMin, boundsMax;
        public string[] shell = new string[0];
        public Part[] massParts = new Part[0];
        public WeaponPart weapon = new WeaponPart();
        public MachinePart machine = new MachinePart();
    }
    [Serializable] sealed class MachinePart { public WheelPart[] wheels = new WheelPart[0], swings = new WheelPart[0]; }
    [Serializable] sealed class WheelPart { public string part = ""; public Vector3 centre; }
    [Serializable] sealed class WeaponPart { public string thumbnail = ""; }
    [Serializable] sealed class Part { public string name = ""; public Vector3 boundsMin, boundsMax; }
    [Serializable] sealed class Graph { public GraphPiece[] pieces = new GraphPiece[0]; }
    [Serializable] sealed class GraphPiece { public string name = ""; public Vector3 centroid; public float volume; }
#pragma warning restore 0649

    /// <summary>Registers the two model stand-ins of every manifest under Assets/Models (already imported as text).</summary>
    public static int ImportAll()
    {
        int items = 0;
        foreach (string path in FakeProject.Assets.Keys.Where(k => k.StartsWith(Root + "/", StringComparison.Ordinal)
                                                                  && k.EndsWith(".model.json", StringComparison.Ordinal)).ToList())
            if (Import(path)) items++;
        return items;
    }

    /// <summary>The stand-ins for one manifest. False if the manifest can't be read (the kit's own checks report why).</summary>
    public static bool Import(string manifestPath)
    {
        if (!(FakeProject.Assets.TryGetValue(manifestPath, out UnityEngine.Object asset) && asset is TextAsset text)) return false;
        Manifest m;
        try { m = JsonUtility.FromJson<Manifest>(text.text); }
        catch (ArgumentException) { return false; }
        if (m == null || string.IsNullOrEmpty(m.id)) return false;
        string folder = manifestPath.Substring(0, manifestPath.LastIndexOf('/'));

        // <item>.fbx: the visible model, its collision shells and its mass parts, each its own object as Unity imports an FBX.
        var whole = new GameObject(m.id);
        AddBox(whole.transform, m.id, m.boundsMin, m.boundsMax);
        int shells = Math.Max(1, m.shell.Length);
        float step = (m.boundsMax.x - m.boundsMin.x) / shells;
        for (int i = 0; i < m.shell.Length; i++)   // several hulls side by side along X, together filling the bounds
            AddBox(whole.transform, m.shell[i], new Vector3(m.boundsMin.x + i * step, m.boundsMin.y, m.boundsMin.z),
                   new Vector3(m.boundsMin.x + (i + 1) * step, m.boundsMax.y, m.boundsMax.z));
        if (m.id == "kitchen_shelves") // boards and sides, as the model has them: what stands in its bays is not inside a solid
        {
            foreach (Transform old in whole.transform.Cast<Transform>().Where(t => t.name.Contains("_Shell_")).ToList()) UnityEngine.Object.DestroyImmediate(old.gameObject);
            AddBox(whole.transform, "kitchen_shelves_Shell_0", new Vector3(-0.6f, 0f, -0.15f), new Vector3(-0.582f, 1.6f, 0.15f));
            AddBox(whole.transform, "kitchen_shelves_Shell_1", new Vector3(0.582f, 0f, -0.15f), new Vector3(0.6f, 1.6f, 0.15f));
            float[] levels = { 0f, 0.52f, 1.04f, 1.582f };
            for (int k = 0; k < levels.Length; k++)
                AddBox(whole.transform, "kitchen_shelves_Shell_" + (k + 2), new Vector3(-0.6f, levels[k], -0.15f), new Vector3(0.6f, levels[k] + 0.018f, 0.15f));
        }
        if (m.id == "suv_frame") // the body and the cabin as the pipeline boxes them (suv_items.py), so a blow at the glass meets what it would
        {
            foreach (Transform old in whole.transform.Cast<Transform>().Where(t => t.name.Contains("_Shell_")).ToList()) UnityEngine.Object.DestroyImmediate(old.gameObject);
            AddBox(whole.transform, "suv_frame_Shell_0", new Vector3(-0.93f, 0.5f, -2.45f), new Vector3(0.93f, 1.22f, 2.45f));
            AddBox(whole.transform, "suv_frame_Shell_1", new Vector3(-0.94f, 1.22f, -2.42f), new Vector3(0.94f, 1.82f, 0.99f));
        }
        if (m.id == "suv_wheel" || m.id == "suv_wheel_r") // round, as modelled (suv_items.py): a tyre has something to flatten
            whole.GetComponentInChildren<MeshFilter>().sharedMesh = Wheel(m.boundsMin, m.boundsMax, m.id);
        foreach (Part part in m.massParts) AddBox(whole.transform, part.name, part.boundsMin, part.boundsMax);
        foreach (WheelPart wheel in m.machine.wheels.Concat(m.machine.swings)) AddBox(whole.transform, wheel.part, wheel.centre - Vector3.one * 0.01f, wheel.centre + Vector3.one * 0.01f);
        FakeProject.ImportModel($"{folder}/{m.id}.fbx", whole);

        // A weapon's menu picture ships beside its manifest; Unity imports it as a plain texture (only if the file is there).
        string root = FakeProject.KitRoot;
        if (!string.IsNullOrEmpty(m.weapon.thumbnail) && root != null
            && System.IO.File.Exists(System.IO.Path.Combine(root, folder, m.weapon.thumbnail)))
            FakeProject.ImportTexture($"{folder}/{m.weapon.thumbnail}");

        // <item>_Fractured.fbx: one box per piece at its centroid, edge ∛volume, with a surface and an interior submesh.
        if (!string.IsNullOrEmpty(m.pieces) && !string.IsNullOrEmpty(m.graph)
            && FakeProject.Assets.TryGetValue($"{folder}/{m.graph}", out UnityEngine.Object g) && g is TextAsset graphText)
        {
            Graph graph;
            try { graph = JsonUtility.FromJson<Graph>(graphText.text); }
            catch (ArgumentException) { return true; }
            var fractured = new GameObject(System.IO.Path.GetFileNameWithoutExtension(m.pieces));
            foreach (GraphPiece piece in graph.pieces)
            {
                float edge = Mathf.Pow(Mathf.Max(piece.volume, 1e-9f), 1f / 3f);
                var go = new GameObject(piece.name);
                go.transform.SetParent(fractured.transform, false);
                go.transform.localPosition = piece.centroid;
                go.AddComponent<MeshFilter>().sharedMesh = TwoSubmeshBox(Vector3.one * edge, piece.name);
                go.AddComponent<MeshRenderer>();
            }
            FakeProject.ImportModel($"{folder}/{m.pieces}", fractured);
        }
        return true;
    }

    /// <summary>A 28-sided tyre along X (two end rings and their centres) filling the bounds.</summary>
    static Mesh Wheel(Vector3 min, Vector3 max, string name)
    {
        const int Sides = 28;
        Vector3 c = (min + max) * 0.5f;
        float r = (max.y - min.y) * 0.5f;
        var v = new Vector3[Sides * 2 + 2];
        var t = new System.Collections.Generic.List<int>();
        v[Sides * 2] = new Vector3(min.x, c.y, c.z);
        v[Sides * 2 + 1] = new Vector3(max.x, c.y, c.z);
        for (int i = 0; i < Sides; i++)
        {
            float a = i * Mathf.PI * 2f / Sides;
            var rim = new Vector3(0f, -Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            v[i] = new Vector3(min.x, c.y, c.z) + rim;
            v[Sides + i] = new Vector3(max.x, c.y, c.z) + rim;
            int j = (i + 1) % Sides;
            t.AddRange(new[] { i, Sides + i, Sides + j, i, Sides + j, j, Sides * 2, i, j, Sides * 2 + 1, Sides + j, Sides + i });
        }
        return new Mesh { name = name, vertices = v, triangles = t.ToArray() };
    }

    static void AddBox(Transform parent, string name, Vector3 min, Vector3 max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = Mesh.Box(max - min, (min + max) * 0.5f, name);
        go.AddComponent<MeshRenderer>();
    }

    /// <summary>A box whose last face is a second submesh, like a fractured piece's skin and its cut (interior) faces.</summary>
    static Mesh TwoSubmeshBox(Vector3 size, string name)
    {
        Mesh mesh = Mesh.Box(size, Vector3.zero, name);
        int[] all = mesh.triangles;
        int split = all.Length - 6;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(all.Take(split).ToArray(), 0);
        mesh.SetTriangles(all.Skip(split).ToArray(), 1);
        return mesh;
    }
}
