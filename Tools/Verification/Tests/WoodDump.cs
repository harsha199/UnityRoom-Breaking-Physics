using System.IO;
using System.Linq;
using RageRoom;
using UnityEngine;

/// <summary>
/// Look-dev: chops the two logs with the kit's own code and writes the very meshes the game would draw, for
/// Tools/ContentGen/wood/render_log.py. Usage: dotnet run --project Tools/Verification/Tests -- --dump-wood folder
/// </summary>
static class WoodDump
{
    static string s_folder;

    public static string Write(string folder)
    {
        s_folder = folder;
        Directory.CreateDirectory(folder);
        WoodProfile p = ScriptableObject.CreateInstance<WoodProfile>();
        Log("big", 0.17f, 1.2f, 160, 2, true, p, new[]
        {
            (0.02f, 0.30f, -0.02f), (-0.05f, -0.35f, 0.03f), (0.06f, 0.35f, 0.01f), (-0.03f, -0.30f, -0.03f), (0.03f, 0.35f, 0.02f), (0.45f, 0f, 0f),
        });
        Log("small", 0.14f, 0.45f, 60, 5, false, p, new[] { (0.02f, 0.3f, 0f), (-0.03f, -0.3f, 0.02f), (0.03f, 0.3f, -0.02f) });
        return "wrote " + folder;
    }

    static void Log(string name, float radius, float length, int rows, int seed, bool lies, WoodProfile p, (float at, float lean, float aside)[] blows)
    {
        var bark = new WoodBark(radius, length, 128, rows, seed, lies);
        var log = new WoodField(bark);
        var cutter = new WoodCutter(128, rows);
        log.Fill();
        Field(name + "_whole", log);
        int chip = 0;
        foreach (var (at, lean, aside) in blows)
        {
            var motion = new Vector3(1f, -lean, 0f).normalized;
            Vector3 middle = new Vector3(-radius, at, aside) - motion * 0.12f;
            var blow = new WoodBlow { edgeFrom = middle - Vector3.forward * 0.056f, edgeTo = middle + Vector3.forward * 0.056f, motion = motion, energy = p.fullBlow };
            if (!WoodChop.Bite(log, blow, p, out WoodBite bite)) continue;
            WoodNotch notch = WoodChop.Notch(bite, p, Vector3.zero, false);
            if (!log.Cut(notch, cutter.Old, out int from, out int to)) continue;
            cutter.Splinter(cutter.Begin(log, from, to), chip % 3 == 2 ? 6 : 1, chip);
            for (int k = 0; k < cutter.Parts; k++)
                if (cutter.Build(k, p.density)) Mesh(name + "_chip" + chip++, cutter.Vertices.Take(cutter.VertexCount).ToArray(), cutter.Indices.Take(cutter.IndexCount).ToArray());
            log.Recentre(from, to);
        }
        Field(name + "_cut", log);
    }

    static void Field(string name, WoodField f)
    {
        var v = new WoodVertex[WoodField.VertexCount(f.Angles, f.Bark.Rows)];
        f.WriteRows(v, 0, f.Rows - 1);
        f.WriteCap(v, 0, out _);
        f.WriteCap(v, 1, out _);
        Mesh(name, v, WoodField.Triangles(f.Angles, f.Rows));
    }

    static void Mesh(string name, WoodVertex[] v, ushort[] t)
    {
        using var w = new BinaryWriter(File.Create(Path.Combine(s_folder, name + ".wood")));
        w.Write(v.Length);
        w.Write(t.Length);
        foreach (WoodVertex x in v)
        {
            Vector3 n = WoodVertex.Unpack(x.normal);
            foreach (float q in new[] { x.position.x, x.position.y, x.position.z, n.x, n.y, n.z, WoodVertex.IsSawnEnd(x.normal) ? 1f : 0f, x.wood.x, x.wood.y, x.wood.z, x.wood.w }) w.Write(q);
        }
        foreach (ushort i in t) w.Write(i);
    }
}
