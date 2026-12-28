using FakeUnity;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class I_SceneScripts
{
    [Test]
    static void I03_EveryComponentABuilderSavesInAScene_HasAFileWithItsOwnName()
    {
        string assets = Path.Combine(FakeProject.KitRoot, "Assets");
        string[] all = Directory.GetFiles(assets, "*.cs", SearchOption.AllDirectories);
        var files = all.Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var ours = all.SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\bclass (\w+)\s*:").Select(m => m.Groups[1].Value)).ToHashSet();
        // what the editor's room and menu builders add is what ends up saved in the scenes
        var added = all.Where(f => f.Replace('\\', '/').Contains("/Editor/"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"AddComponent<(?:RageRoom\.)?(\w+)>").Select(m => m.Groups[1].Value))
            .Where(ours.Contains).Distinct().ToArray();
        T.Check(added.Contains("BallToggle"), "the builders' components were found");
        string[] without = added.Where(c => !files.Contains(c)).ToArray();
        T.Check(without.Length == 0, "no file of its own: " + string.Join(", ", without));
    }
}
