using System.Collections.Generic;
using RageRoom.EditorTools;

// The same picture sits in many item folders. The app must carry it once.
static class Tests_AY_SharedTextures
{
    static Dictionary<string, string> Map(params (string path, long size, string hash)[] files)
    {
        var size = new Dictionary<string, long>();
        var hash = new Dictionary<string, string>();
        foreach (var f in files) { size[f.path] = f.size; hash[f.path] = f.hash; }
        return SharedTexturePlan.Map(size.Keys, p => size[p], p => hash[p]);
    }

    [Test]
    static void AY01_CopiesPointAtOneFirstPath()
    {
        var map = Map(("Assets/Models/c/oak.jpg", 10, "a"), ("Assets/Models/a/oak.jpg", 10, "a"), ("Assets/Models/b/oak.jpg", 10, "a"));
        T.Check(map.Count == 2, "two of the three copies are redirected");
        T.Check(map["Assets/Models/b/oak.jpg"] == "Assets/Models/a/oak.jpg" && map["Assets/Models/c/oak.jpg"] == "Assets/Models/a/oak.jpg", "to the first path");
    }

    [Test]
    static void AY04_ARoomsOwnPictureIsTheOneKept()
    {
        var map = Map(("Assets/Models/a/pine.jpg", 10, "a"), ("Assets/_Project/Art/shelf.jpg", 10, "a"));
        T.Check(map.Count == 1 && map["Assets/Models/a/pine.jpg"] == "Assets/_Project/Art/shelf.jpg", "rooms use their own file directly, so models move to it");
    }

    [Test]
    static void AY02_DifferentPicturesStayApart()
    {
        var map = Map(("Assets/Models/a/x.jpg", 10, "a"), ("Assets/Models/b/x.jpg", 10, "b"), ("Assets/Models/c/x.jpg", 11, "a"));
        T.Check(map.Count == 0, "same name is not enough: size and content must both match");
    }

    [Test]
    static void AY03_TheKeptCopyLosesNoQuality()
    {
        T.Check(SharedTexturePlan.Largest(new[] { 512, 2048, 1024 }) == 2048, "the kept copy takes the largest size any copy had");
    }
}
