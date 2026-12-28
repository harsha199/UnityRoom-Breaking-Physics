using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

// The Wooden Room's objects, checked before Unity sees them.
static class AO_WoodenRoom
{
    const float Bat = 12f, Sledge = 43f, Tap = 3f;

    internal static string[] Kinds()
    {
        // The study's things, and the ones made for the room since.
        string layout = string.Concat(new[] { "Assets/_Project/Rooms/Wooden/layout.json", "Assets/_Project/Data/Rooms/WoodenRoom.objects.json" }
            .Select(f => System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, f))));
        return Regex.Matches(layout, "\"id\": \"(wd_\\w+)\"").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x).ToArray();
    }

    /// <summary>The ones already cut into pieces (AO01 reports the others).</summary>
    static string[] Built() => Kinds().Where(id => System.IO.File.Exists(System.IO.Path.Combine(FakeProject.KitRoot, $"Assets/Models/Modelled/{id}/{id}.break.json"))).ToArray();

    /// <summary>A fresh project, one object standing on a floor, and Play.</summary>
    static Breakable Stand(string id)
    {
        Room.Build(play: false);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.5f, 100f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);
        GameObject item = TestRoomBuilder.PlaceItem(id, null, new Vector3(0f, 0.002f, 100f), Quaternion.identity, 1f, false, out string problem);
        T.Check(item != null, $"{id}: {problem}");
        string name = item.name;
        Room.Play();
        Sim.Run(0.3f);
        var found = Sim.Find(name).GetComponent<Breakable>();
        Graphs[found] = id;
        return found;
    }

    static bool Apart(Breakable b) => b.IsBroken || (b.Solver != null && b.Solver.GroupCount > 1);

    static float F(Match m, int g) => float.Parse(m.Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);
    static readonly Dictionary<Breakable, string> Graphs = new Dictionary<Breakable, string>();
    static string Path(Breakable b) => $"Assets/Models/Modelled/{Graphs[b]}/{Graphs[b]}.break.json";

    static int Blows(Breakable b, float impulse, int most = 10)
    {
        Bounds box = b.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
        // Strike the thing where it holds together (its broadest joint): the middle of a plant's box is air and leaves.
        Vector3 at = new Vector3(box.center.x, box.max.y, box.center.z);
        if (b.Solver != null)
        {
            var best = Regex.Matches(System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, Path(b))),
                    "\"area\":\\s*([-\\d.eE]+),\\s*\"centroid\":\\s*\\{\\s*\"x\":\\s*([-\\d.eE]+),\\s*\"y\":\\s*([-\\d.eE]+),\\s*\"z\":\\s*([-\\d.eE]+)")
                .Cast<Match>().Select(m => (area: F(m, 1), p: new Vector3(F(m, 2), F(m, 3), F(m, 4)))).OrderByDescending(x => x.area).First();
            at = b.transform.TransformPoint(best.p);
        }
        for (int k = 1; k <= most; k++)
        {
            b.ApplyImpact(new ImpactInfo { point = at, normal = Vector3.up, damageImpulse = impulse, peakFactor = 1f, approachSpeed = 10f, source = ImpactSource.Tool });
            Sim.Run(0.1f);
            if (Apart(b)) return k;
        }
        return 0;
    }

    static void Each(float impulse, int most, string weapon)
    {
        var wrong = new List<string>();
        foreach (string id in Built())
        {
            int blows = Blows(Stand(id), impulse);
            if (blows == 0 || blows > most) wrong.Add($"{id}={(blows == 0 ? "never" : blows.ToString())}");
        }
        T.Check(wrong.Count == 0, $"{weapon}, more than {most} blows: {string.Join(", ", wrong)}");
    }

    [Test] static void AO01_EveryObjectInTheLayout_HasItsModelAndPieces()
    {
        Room.Build(play: false);
        string[] missing = Kinds().Where(id => !System.IO.File.Exists(System.IO.Path.Combine(FakeProject.KitRoot, $"Assets/Models/Modelled/{id}/{id}.break.json"))).ToArray();
        T.Check(Kinds().Length >= 20 && missing.Length == 0, "not cut into pieces: " + string.Join(", ", missing));
    }

    [Test] static void AO02_ASledgehammerBreaksEveryObject() => Each(Sledge, 3, "sledge");
    [Test] static void AO03_ABatBreaksEveryObject() => Each(Bat, 8, "bat");

    [Test] static void AO04_ALightTapBreaksNothing()
    {
        var broke = Built().Where(id => Blows(Stand(id), Tap, 1) != 0).ToList();
        T.Check(broke.Count == 0, "broke from a tap: " + string.Join(", ", broke));
    }

    // On a shelf a row only chipped for a dozen blows and paid nothing: the fifth solid blow now takes it apart.
    [Test] static void AO06_TheFifthSolidBlowTakesABookRowApart()
    {
        Breakable b = Stand("wd_books");
        Vector3 at = b.transform.TransformPoint(b.graph.pieces[0].centroid);
        for (int k = 1; k <= 5; k++)
        {
            T.Check(!b.IsBroken, $"the row was gone before blow {k}");
            b.ApplyImpact(new ImpactInfo { point = at, normal = Vector3.up, damageImpulse = 8f, peakFactor = 1f, approachSpeed = 4f, source = ImpactSource.Tool });
            Sim.Run(0.1f);
        }
        T.Check(b.IsBroken || b.Solver.GroupCount > b.graph.pieces.Length / 2, "the fifth blow leaves the row standing");
    }

    // Their glue is so weak that a knife tap at a corner reached it and chipped them.
    [Test] static void AO04B_AKnifeTapChipsNoneOfTheWeaklyGluedOnes()
    {
        foreach (string id in new[] { "wd_music_box", "wd_unicorn", "wd_grandfather_clock" })
        {
            Breakable b = Stand(id);
            foreach (var piece in b.graph.pieces)
                b.ApplyImpact(new ImpactInfo { point = b.transform.TransformPoint(piece.centroid), normal = Vector3.up, damageImpulse = 3.5f, peakFactor = 1f, contactRadius = 0.01f, source = ImpactSource.Tool });
            T.Check(b.Solver.GroupCount == 1, $"{id}: taps knocked {b.Solver.GroupCount - 1} parts off");
        }
    }

    // Its glue let go of one piece a blow, wherever it fell: six full blows took off 4 of the music box's 48 pieces, too few for the bill.
    [Test] static void AO05_ASledgehammerOpensTheMusicBox_AndTheNextBlowsTakeItApart_TheUnicornAndTheClockToo()
    {
        foreach (var (id, first, all) in new[] { ("wd_music_box", 6, 2), ("wd_unicorn", 1, 4), ("wd_grandfather_clock", 0, 3) })
            foreach (Vector3 way in new[] { Vector3.back, Vector3.left, new Vector3(0.4f, -0.7f, -0.6f) })
            {
                Breakable b = Stand(id);
                Bounds box = b.GetComponentsInChildren<Collider>().Where(c => c.enabled).Select(c => c.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                Vector3 at = b.graph.pieces.Select(p => b.transform.TransformPoint(p.centroid)) // the piece the blow meets first, near the middle
                    .OrderBy(p => Vector3.ProjectOnPlane(p - box.center, way).magnitude + 0.3f * Vector3.Dot(p - box.center, way.normalized)).First();
                MeleeHit hit = X_Calibration.Swing(X_Calibration.Sledgehammer, b, at, way);
                T.Check(b.Solver.GroupCount > first, $"{id} {way}: one blow of {hit.impulse:0} N·s knocks {b.Solver.GroupCount - 1} parts loose");
                if (id == "wd_music_box") T.Check(b.IsBroken, $"{id} {way}: and it is on the bill");
                for (int k = 2; k <= all; k++)
                    b.ApplyImpact(new ImpactInfo { point = b.transform.TransformPoint(b.graph.pieces[0].centroid), normal = Vector3.up, damageImpulse = 24f, peakFactor = 1f, contactRadius = 0.05f, source = ImpactSource.Tool });
                T.Check(b.Solver.GroupCount == b.graph.pieces.Length && b.IsBroken, $"{id}: blow {all} takes it apart: {b.Solver.GroupCount} of {b.graph.pieces.Length}");
            }

        // A prefab Unity made before the manifest had these numbers takes them too, unless somebody set its strength by hand.
        ItemBuilder.TryLoad(RealMeshes.ManifestPath("wd_unicorn"), out ModelManifest m, out _);
        var old = ItemBuilder.EnsureItem(m, out _, out _).GetComponent<Breakable>();
        old.strengthMultiplier = 1f; old.breaksAfterBlows = 0;
        ItemBuilder.EnsureItem(m, out bool built, out _);
        T.Check(!built && old.strengthMultiplier == m.strength && old.breaksAfterBlows == 4, $"the old prefab: {old.strengthMultiplier}, {old.breaksAfterBlows}");
        old.strengthMultiplier = 3f;
        ItemBuilder.EnsureItem(m, out _, out _);
        T.Check(old.strengthMultiplier == 3f, "a strength set by hand stays");
    }
}
