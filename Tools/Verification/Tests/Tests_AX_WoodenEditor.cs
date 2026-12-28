using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

static class AX_WoodenEditor
{
    // The Wooden Room's builder is compiled by Unity into another assembly, and not by these checks at all, so
    // everything it calls in the kit's editor code has to be public.
    [Test]
    static void AX01_TheWoodenRoomBuilderOnlyCallsPublicEditorCode()
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "Assets"))) root = Path.GetDirectoryName(root);
        string source = string.Concat(Directory.GetFiles(Path.Combine(root, "Assets/_Project/Rooms/Wooden/Editor"), "*.cs").Select(File.ReadAllText));
        Assembly editor = typeof(RageRoom.EditorTools.RageRoomSetup).Assembly;
        int checkedCalls = 0;
        foreach (Match m in Regex.Matches(source, @"EditorTools\.(\w+)\.(\w+)"))
        {
            Type type = editor.GetType("RageRoom.EditorTools." + m.Groups[1].Value);
            T.Check(type != null && type.IsPublic, m.Value + ": the class is not public");
            T.Check(type.GetMember(m.Groups[2].Value, BindingFlags.Public | BindingFlags.Static).Length > 0, m.Value + " is not public");
            checkedCalls++;
        }
        T.Check(checkedCalls > 0, "found no calls to check");
    }
}
