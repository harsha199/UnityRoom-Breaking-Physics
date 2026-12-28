using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using FakeUnity;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Look-dev: `dotnet run --project Tools/Verification/Tests -- --dump-room &lt;file.json&gt;` builds the full room (with the free
/// models) and writes every visible mesh (its FBX or primitive, world transform, materials), every light, the ambient
/// light, the grade's exposure and the Photo Tour views, for Tools/ContentGen/blender/twin_render.py.
/// </summary>
static class RoomDump
{
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static string F(float v) => v.ToString("0.#####", C);
    static string V(Vector3 v) => $"[{F(v.x)},{F(v.y)},{F(v.z)}]";
    static string Q(Quaternion q) => $"[{F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)}]";
    static string Col(Color c) => $"[{F(c.r)},{F(c.g)},{F(c.b)},{F(c.a)}]";
    static string S(string s) => "\"" + (s ?? "").Replace("\\", "/").Replace("\"", "'") + "\"";
    static string Tex(Material m, string slot) => m.HasProperty(slot) && m.GetTexture(slot) != null ? S(AssetDatabase.GetAssetPath(m.GetTexture(slot))) : "null";

    public static string Write(string file)
    {
        Sim.Reset();
        FakeProject.Reset();
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
        TestRoomBuilder.CreateTestRoom();
        return Dump(file);
    }

    static readonly HashSet<string> Primitives = new HashSet<string> { "Cube", "Cylinder", "Sphere", "Capsule", "Quad", "Plane" };

    public static string Dump(string file)
    {
        var sb = new StringBuilder("{\n \"meshes\": [\n");
        var rows = new List<string>();
        var geo = new Dictionary<Mesh, int>();
        var geoRows = new List<string>();
        foreach (MeshRenderer r in Sim.FindAll<MeshRenderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.GetComponentInParent<Camera>() != null) continue;  // the player's hands and held weapon ride the camera, not the room
            MeshFilter f = r.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null) continue;
            var mats = r.sharedMaterials.Where(m => m != null).Select(m =>
                $"{{\"name\":{S(m.name)},\"shader\":{S(m.shader.name)},\"color\":{Col(m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color)}," +
                $"\"base\":{Tex(m, "_BaseMap")},\"tiling\":[{F(m.GetTextureScale("_BaseMap").x)},{F(m.GetTextureScale("_BaseMap").y)}]," +
                $"\"normal\":{Tex(m, "_BumpMap")},\"mask\":{Tex(m, "_MetallicGlossMap")},\"smoothness\":{F(m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.5f)}," +
                $"\"metallic\":{F(m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f)},\"surface\":{F(m.HasProperty("_Surface") ? m.GetFloat("_Surface") : 0f)}," +
                $"\"emission\":{Col(m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION") ? m.GetColor("_EmissionColor") : Color.black)}}}");
            Transform t = r.transform;
            Mesh mesh = f.sharedMesh;
            int g = -1;
            if (!Primitives.Contains(mesh.name) && !geo.TryGetValue(mesh, out g))
            {
                g = geo.Count; geo[mesh] = g;
                var subs = Enumerable.Range(0, mesh.subMeshCount).Select(i => "[" + string.Join(",", mesh.GetTriangles(i)) + "]");
                geoRows.Add($"  {{\"v\":[{string.Join(",", mesh.vertices.Select(p => $"{F(p.x)},{F(p.y)},{F(p.z)}"))}]," +
                            $"\"uv\":[{string.Join(",", mesh.uv.Select(p => $"{F(p.x)},{F(p.y)}"))}],\"sub\":[{string.Join(",", subs)}]}}");
            }
            rows.Add($"  {{\"name\":{S(r.gameObject.name)},\"geo\":{g},\"fbx\":{S(AssetDatabase.GetAssetPath(f.sharedMesh))},\"mesh\":{S(f.sharedMesh.name)}," +
                     $"\"pos\":{V(t.position)},\"rot\":{Q(t.rotation)},\"scale\":{V(t.lossyScale)},\"materials\":[{string.Join(",", mats)}]}}");
        }
        sb.Append(string.Join(",\n", rows)).Append("\n ],\n \"geometry\": [\n").Append(string.Join(",\n", geoRows)).Append("\n ],\n \"lights\": [\n");
        sb.Append(string.Join(",\n", Sim.FindAll<Light>().Where(l => l.enabled && l.gameObject.activeInHierarchy).Select(l =>
            $"  {{\"name\":{S(l.name)},\"type\":{S(l.type.ToString())},\"pos\":{V(l.transform.position)},\"rot\":{Q(l.transform.rotation)}," +
            $"\"color\":{Col(l.color)},\"intensity\":{F(l.intensity)},\"range\":{F(l.range)},\"spot\":{F(l.spotAngle)},\"bake\":{S(l.lightmapBakeType.ToString())}}}")));
        sb.Append("\n ],\n \"views\": [\n");
        sb.Append(string.Join(",\n", PhotoTour.Views.Select(v => $"  {{\"name\":{S(v.name)},\"pos\":{V(v.position)},\"look\":{V(v.lookAt)}}}")));
        float exposure = 0f;
#if RAGEROOM_URP
        foreach (var vol in Sim.FindAll<UnityEngine.Rendering.Volume>())  // the room's grade; the Brightness child adds the player's offset
            if (vol.gameObject.name != "Brightness" && vol.sharedProfile != null && vol.sharedProfile.TryGet(out UnityEngine.Rendering.Universal.ColorAdjustments ca))
                exposure = ca.postExposure.value;
#endif
        sb.Append($"\n ],\n \"ambient\": {Col(RenderSettings.ambientLight)},\n \"exposure\": {F(exposure)},\n \"fov\": 60\n}}\n");
        System.IO.File.WriteAllText(file, sb.ToString());
        return $"{rows.Count} meshes";
    }
}
