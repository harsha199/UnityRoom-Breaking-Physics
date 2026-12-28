using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>Report 23: the SUV's prefab listed materials from an older model, so a jack stand had none and drew magenta.</summary>
static class BE_SuvMaterials
{
    [Test]
    static void BE01_TheSuvFramesParts_WearTheModelsOwnMaterials_InTheModelsOrder()
    {
        string dir = Directory.GetCurrentDirectory();
        while (dir != null && !Directory.Exists(Path.Combine(dir, "Assets"))) dir = Path.GetDirectoryName(dir);
        string prefab = File.ReadAllText(Path.Combine(dir, "Assets/_Project/Prefabs/Fixtures/suv_frame.prefab")).Replace("\r\n", "\n");
        string block = Regex.Match(prefab, @"m_Materials:\n((?:  - .*\n)+)").Groups[1].Value;
        string[] have = Regex.Matches(block, @"fileID: (-?\d+)").Select(m => m.Groups[1].Value).ToArray();
        // Unity's ids of the model's materials: Paint_Black, Cabin_Dark, Rim_Gunmetal, Plastic_Trim
        string[] want = { "4851463301140730832", "708264123440181283", "3704830548434998728", "-3857860797493036358" };
        T.Check(have.SequenceEqual(want), string.Join(", ", have));
    }
}
