using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>
/// Breaking feels natural: how many heavy blows each thing takes. A bat blow is 12 N·s of damage impulse and a
/// sledgehammer's 43; each lands on the item's surface. Light taps and thrown stones break nothing, and every blow
/// that breaks nothing leaves a mark, from a pool.
/// </summary>
static class AN_Breaking
{
    const float Bat = 12f, Sledge = 43f, Tap = 3f, Stone = 6f;

    /// <summary>Item, the most bat blows and the most sledge blows before something comes off.</summary>
    static readonly (string name, int bat, int sledge)[] Bounds =
    {
        ("Dining Table", 5, 2), ("Dining Chair", 5, 2), ("Painted Chair", 5, 2), ("Round Table", 5, 2), ("Low Table", 5, 2),
        ("Office Desk", 6, 3), ("Pine Crate", 3, 2), ("Gothic Bed", 5, 2), ("Nightstand", 5, 2),
        ("Trash Can", 6, 3), ("Brass Pan", 6, 3), ("Kettle", 6, 3), ("Enamel Pot", 6, 3), ("Stapler", 6, 3), ("Dishwasher", 6, 3),
        ("Aquarium", 3, 1), ("Water Cooler", 4, 2), ("Wet Floor Sign", 4, 2), ("Microwave", 5, 2),
        ("SUV Fender", 6, 3), ("SUV Side Panel", 6, 3), ("SUV Front Door", 6, 3), ("SUV Rear Door", 6, 3), ("SUV Hood", 6, 3),
        ("SUV Roof", 6, 3), ("SUV Tailgate", 6, 3),
    };

    /// <summary>A point on the item's surface: from above, else from a side.</summary>
    static void SurfacePoint(Breakable b, out Vector3 at, out Vector3 normal)
    {
        Bounds box = b.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
        at = box.center;
        normal = Vector3.up;
        foreach (Vector3 side in new[] { Vector3.up, Vector3.left, Vector3.back, Vector3.right, Vector3.forward })
        {
            float reach = box.extents.magnitude + 0.3f;
            if (Physics.Raycast(box.center + side * reach, -side, out RaycastHit h, reach * 2f, ~0, QueryTriggerInteraction.Ignore)
                && h.collider.GetComponentInParent<Breakable>() == b) { at = h.point; normal = h.normal; return; }
        }
    }

    static bool Apart(Breakable b) => b.IsBroken || (b.Solver != null && b.Solver.GroupCount > 1);

    static void Blow(Breakable b, Vector3 at, Vector3 n, float impulse, ImpactSource source = ImpactSource.Tool)
    {
        b.ApplyImpact(new ImpactInfo { point = at, normal = n, damageImpulse = impulse, peakFactor = 1f, approachSpeed = 10f, source = source });
        Sim.Run(0.1f);
    }

    /// <summary>A fresh room, then blows on one spot until something comes off; 0 if nothing did.</summary>
    static int BlowsToBreak(string name, float impulse)
    {
        Room.Build();
        Breakable b = Room.Get(name);
        Sim.Run(0.3f);
        SurfacePoint(b, out Vector3 at, out Vector3 n);
        for (int k = 1; k <= 10; k++)
        {
            Blow(b, at, n, impulse);
            if (Apart(b)) return k;
        }
        return 0;
    }

    static void Check(string weapon, float impulse, System.Func<(string name, int bat, int sledge), int> most)
    {
        var wrong = new List<string>();
        var counts = new List<string>();
        foreach (var row in Bounds)
        {
            int blows = BlowsToBreak(row.name, impulse);
            counts.Add($"{row.name} {blows}");
            if (blows < 1 || blows > most(row)) wrong.Add($"{row.name}: {blows} (want 1-{most(row)})");
        }
        T.Note($"{weapon}: {string.Join(", ", counts)}");
        T.Check(wrong.Count == 0, $"{weapon} blows to break: {string.Join("; ", wrong)}");
    }

    [Test]
    static void AN01_ABatBreaksThingsInAFewBlows() => Check("bat", Bat, r => r.bat);

    [Test]
    static void AN02_ASledgehammerBreaksThingsInOneToThreeBlows() => Check("sledge", Sledge, r => r.sledge);

    [Test]
    static void AN03_LightTapsAndThrownStones_BreakNothing()
    {
        Room.Build();
        var wrong = new List<string>();
        foreach (var row in Bounds)
        {
            Breakable b = Room.Get(row.name);
            SurfacePoint(b, out Vector3 at, out Vector3 n);
            for (int k = 0; k < 10; k++)
            {
                Blow(b, at, n, Tap);
                Blow(b, at, n, Stone, ImpactSource.Environment);
            }
            if (Apart(b)) wrong.Add(row.name);
        }
        T.Check(wrong.Count == 0, $"nothing comes off: {string.Join(", ", wrong)}");
    }

    /// <summary>The car's panes and the way out of the car from each.</summary>
    static readonly (string name, Vector3 out_)[] Tempered =
    {
        ("SUV Front Window", Vector3.back), ("SUV Front Window (right)", Vector3.forward),
        ("SUV Rear Window", Vector3.back), ("SUV Rear Window (right)", Vector3.forward), ("SUV Rear Glass", Vector3.right),
    };

    static Bounds BoxOf(Breakable b) =>
        b.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });

    /// <summary>A point on a pane's outer face: u along its width, v up it, each -1..1 (±0.9 is by the frame).</summary>
    static Vector3 OnPane(Breakable b, Vector3 outward, float u, float v)
    {
        Bounds box = BoxOf(b);
        Vector3 across = Vector3.Cross(Vector3.up, outward);
        float half = Mathf.Abs(Vector3.Dot(box.extents, across)), deep = Mathf.Abs(Vector3.Dot(box.extents, outward));
        return box.center + across * (u * half) + Vector3.up * (v * box.extents.y) + outward * deep;
    }

    static readonly (float u, float v)[] Points = { (0f, 0f), (-0.9f, 0f), (0.9f, 0f), (0f, 0.9f), (0f, -0.9f), (-0.9f, -0.9f), (0.9f, 0.9f) };

    [Test]
    static void AN08_OneBatSwing_AnywhereOnATemperedPane_ShattersIt()
    {
        var wrong = new List<string>();
        foreach (var (name, outward) in Tempered)
        {
            Room.Build();
            Breakable b = Room.Get(name);
            foreach (var (u, v) in Points)
            {
                b.ResetToStart();
                Sim.Run(0.1f);
                // A real swing, with the car's frame and the other parts round the pane in the way.
                X_Calibration.Swing(X_Calibration.Bat, b, OnPane(b, outward, u, v), -outward);
                if (b.Solver.GroupCount < 30) wrong.Add($"{name} at ({u}, {v}): {b.Solver.GroupCount} pieces");
            }
        }
        T.Check(wrong.Count == 0, string.Join("; ", wrong));
    }

    [Test]
    static void AN09_ALightTap_LeavesTemperedGlassWhole()
    {
        Room.Build();
        foreach (var (name, outward) in Tempered)
        {
            Breakable b = Room.Get(name);
            for (int k = 0; k < 10; k++) Blow(b, OnPane(b, outward, 0f, 0f), outward, Tap);
            T.Check(b.Solver.GroupCount == 1, $"{name} stays whole ({b.Solver.GroupCount})");
        }
    }

    /// <summary>Real swings at the windscreen until a piece comes off it; checks the spiderweb from the first one.</summary>
    static int SwingsThroughTheWindscreen(bool bat)
    {
        Room.Build();
        Breakable w = Room.Get("SUV Windscreen");
        var tool = bat ? X_Calibration.Bat : X_Calibration.Sledgehammer;
        for (int k = 1; k <= 14; k++)
        {
            Vector3 at = OnPane(w, Vector3.left, k % 3 * 0.15f - 0.15f, 0f); // not quite the same spot each time
            X_Calibration.Swing(tool, w, at, Vector3.right);
            if (k == 1) T.Check(w.CrackCount >= 1, "a spiderweb from the first blow");
            if (Apart(w)) return k;
        }
        return 0;
    }

    [Test]
    static void AN10_TheWindscreen_SpiderwebsThenGivesWay()
    {
        int bat = SwingsThroughTheWindscreen(true);
        T.Check(bat >= 6 && bat <= 10, $"the bat: 6-10 blows ({bat})");
        int sledge = SwingsThroughTheWindscreen(false);
        T.Check(sledge >= 3 && sledge <= 5, $"the sledgehammer: 3-5 blows ({sledge})");

        Breakable w = Room.Get("SUV Windscreen");
        T.Check(w.Body.isKinematic && w.gameObject.activeInHierarchy, "what's left stays in the frame");
        T.Check(w.CrackCount >= 1, $"and stays cracked ({w.CrackCount})");
        int loose = w.Solver.GroupCount;
        X_Calibration.Swing(X_Calibration.Sledgehammer, w, OnPane(w, Vector3.left, 0.6f, 0f), Vector3.right);
        T.Check(w.Solver.GroupCount > loose, $"another blow knocks more out ({loose} to {w.Solver.GroupCount})");

        w.ResetToStart();
        T.Check(w.Solver == null && !w.IsBroken && w.CrackCount == 0 && w.GetComponentsInChildren<Renderer>().All(r => r.enabled), "a reset makes it whole");
    }

    [Test]
    static void AN11_TapsAndStones_NeverOpenTheWindscreen()
    {
        Room.Build();
        Breakable w = Room.Get("SUV Windscreen");
        for (int k = 0; k < 30; k++)
        {
            Blow(w, OnPane(w, Vector3.left, 0f, 0f), Vector3.left, Tap);
            Blow(w, OnPane(w, Vector3.left, 0f, 0f), Vector3.left, Stone, ImpactSource.Environment);
        }
        T.Check(!Apart(w), "still whole");
    }

    [Test]
    static void AN05_EveryBlowThatBreaksNothing_LeavesAMark()
    {
        var wrong = new List<string>();
        foreach (var (name, _, _) in Bounds)
        {
            Room.Build();
            Breakable b = Room.Get(name);
            SurfacePoint(b, out Vector3 at, out Vector3 n);
            Blow(b, at, n, Bat);
            if (!Apart(b) && b.CrackCount == 0) wrong.Add(name);
        }
        T.Check(wrong.Count == 0, $"a bat blow that breaks nothing still shows: {string.Join(", ", wrong)}");
    }

    [Test]
    static void AN06_MarksArePooled_AndComeBackOnReset()
    {
        Room.Build();
        Breakable desk = Room.Get("Office Desk");
        SurfacePoint(desk, out Vector3 at, out Vector3 n);
        Blow(desk, at, n, Bat);
        T.Check(desk.CrackCount == 1, $"one mark ({desk.CrackCount})");
        int made = MarkPool.Instance.Made;
        for (int k = 0; k < 200; k++) // far more marks than the pool holds
        {
            desk.ResetToStart();
            T.Check(desk.CrackCount == 0, "reset takes the marks away");
            SurfacePoint(desk, out at, out n);
            Blow(desk, at, n, Bat);
            T.Check(desk.CrackCount == 1, $"and it marks again ({desk.CrackCount})");
        }
        T.Check(MarkPool.Instance.Made == made, $"no mark is instantiated per hit ({MarkPool.Instance.Made - made})");

        // More marked things than the pool holds: the oldest mark moves, nothing is made.
        List<Breakable> marked = Sim.FindAll<Breakable>().Where(b => b.gameObject.activeInHierarchy && b.profile.markPrefab != null).ToList();
        made = MarkPool.Instance.Made;
        for (int round = 0; round < 4; round++)
            foreach (Breakable b in marked)
                MarkPool.Instance.Take(b.profile.markPrefab, b);
        T.Check(MarkPool.Instance.Made == made, $"a full pool recycles ({MarkPool.Instance.Made - made} made)");
    }

    [Test]
    static void AN07_WearingTheStruckPiece_AllocatesNothing()
    {
        Room.Build();
        Breakable desk = Room.Get("Office Desk");
        SurfacePoint(desk, out Vector3 at, out _);
        Vector3 local = desk.transform.InverseTransformPoint(at);
        desk.Solver.ApplyHit(local, Bat, 0f, -1, desk.profile.loadFalloff, 0.05f, 0.75f);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 30; k++) desk.Solver.ApplyHit(local, Bat, 0f, -1, desk.profile.loadFalloff, 0.05f, 0.75f);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
        T.Check(desk.Solver.GroupCount > 1, "the blows wore it apart");
        T.Check(allocated == 0, $"no allocation (got {allocated} bytes)");
    }
}
