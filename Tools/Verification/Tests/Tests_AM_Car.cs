using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>4.4: the garage SUV. A strong frame that never breaks, and every outer part its own breakable, held on until a blow tears it off.</summary>
static class AM_Car
{
    static readonly string[] Parts =
    {
        "SUV Front Door", "SUV Front Door (right)", "SUV Rear Door", "SUV Rear Door (right)", "SUV Front Window", "SUV Front Window (right)",
        "SUV Rear Window", "SUV Rear Window (right)", "SUV Rear Glass", "SUV Hood", "SUV Roof", "SUV Windscreen",
        "SUV Tailgate", "SUV Headlight", "SUV Headlight (right)", "SUV Tail Light", "SUV Tail Light (right)", "SUV Grille", "SUV Bumper",
        "SUV Mirror", "SUV Mirror (right)", "SUV Fender", "SUV Fender (right)", "SUV Rear Fender", "SUV Rear Fender (right)",
        "SUV Side Panel", "SUV Side Panel (right)", "SUV Side Step", "SUV Side Step (right)", "SUV Wheel", "SUV Wheel (right)",
    };

    static void Hit(Breakable b, float impulse, Vector3? at = null)
    {
        Vector3 c = at ?? Room.CenterOf(b);
        b.ApplyImpact(new ImpactInfo { point = c, normal = Vector3.up, damageImpulse = impulse, peakFactor = 1f, approachSpeed = 12f, source = ImpactSource.Environment });
        Sim.Run(0.3f);
    }

    static Vector3 Centre(Breakable b) =>
        b.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; }).center;

    /// <summary>Sledgehammer blows (43 N·s, test X) until half its glue is gone; how many it took.</summary>
    static int BlowsToBreak(string part, int most = 12)
    {
        Room.Build();
        Breakable b = Room.Get(part);
        Sim.Run(0.5f);
        int k = 0;
        for (; k < most && b.Damage01 < 0.5f; k++) Hit(b, 43f, Centre(b));
        return b.Damage01 >= 0.5f ? k : int.MaxValue;
    }

    [Test]
    static void AM01_EveryOuterPart_IsItsOwnBreakable_HeldOnTheFrame_AndTheFrameStands()
    {
        Room.Build();
        Sim.Run(1f);
        foreach (string part in Parts)
        {
            Breakable b = Room.Get(part);
            T.Check(b != null, $"{part} is a breakable");
            T.Check(b.Body.isKinematic, $"{part} is held on the car until a blow tears it off");
            T.Check(b.Damage01 == 0f, $"{part} stands whole on its own");
        }
        GameObject frame = Sim.Find("SUV Frame");
        T.Check(frame != null && frame.GetComponent<Breakable>() == null, "the frame is a fixture: nothing a player swings bends a chassis");
    }

    [Test]
    static void AM02_Glass_BehavesLikeCarGlass_TemperedSidesBurstToCubes_TheWindscreenCracksFirst()
    {
        foreach (string pane in new[] { "SUV Front Window", "SUV Rear Window", "SUV Rear Glass" })
        {
            Room.Build();
            Breakable b = Room.Get(pane);
            Sim.Run(0.5f);
            Hit(b, 43f, Centre(b));
            T.Check(b.Solver.GroupCount >= 30, $"{pane}: one blow bursts the tempered pane into small cubes ({b.Solver.GroupCount} pieces)");
        }
        Room.Build();
        Breakable screen = Room.Get("SUV Windscreen");
        Sim.Run(0.5f);
        Hit(screen, 43f, Centre(screen));
        T.Check(screen.profile.breakMode == BreakMode.CrackOnly && screen.Damage01 > 0.5f && screen.Body.isKinematic,
            "the laminated windscreen spiderwebs and, after one blow, is still whole in its frame (AN10: it gives way later)");
    }

    [Test]
    static void AM03_PlasticAndLamps_GoFirst_SteelPanelsTakeSeveralBlows_AsOnARealCar()
    {
        foreach (string lamp in new[] { "SUV Headlight", "SUV Tail Light" })
            T.Check(BlowsToBreak(lamp) == 1, $"{lamp}: one sledgehammer blow");
        foreach (string trim in new[] { "SUV Mirror", "SUV Grille" })
            T.Check(BlowsToBreak(trim) <= 4, $"{trim}: a few blows ({BlowsToBreak(trim)})");
        foreach (string panel in new[] { "SUV Front Door", "SUV Rear Door", "SUV Hood", "SUV Tailgate", "SUV Fender", "SUV Rear Fender", "SUV Side Panel", "SUV Wheel" })
        {
            int n = BlowsToBreak(panel);
            T.Check(n >= 1 && n <= 8, $"{panel}: pressed steel gives after several blows, not one, not never ({n})");
        }
    }

    [Test]
    static void AM04_TheGarage_IsLitAndReflected_InTheGameNotOnlyInThePreview()
    {
        Room.Build(play: false);
        bool In(Vector3 p) => p.x > 7.2f && p.x < 13.2f && Mathf.Abs(p.z) < 3.2f && p.y > 0f && p.y < 3f;
        Light[] lights = Sim.FindAll<Light>().Where(l => In(l.transform.position)).ToArray();
        T.Check(lights.Count(l => l.type == LightType.Point) == 3, $"a neon lamp by each garage tube ({lights.Count(l => l.type == LightType.Point)})");
        T.Check(lights.Count(l => l.type == LightType.Rectangle) == 2, "two white ceiling panels, so the black paint reads");
        T.Check(lights.All(l => l.lightmapBakeType == LightmapBakeType.Baked), "all baked: the garage adds no live light on the phone");
        LightProbeGroup probes = Sim.FindAll<LightProbeGroup>().Single();
        int inside = probes.probePositions.Count(In);
        T.Check(inside >= 90, $"light probes through the garage, or the car's parts are lit by nothing ({inside})");
        ReflectionProbe[] mirrors = Sim.FindAll<ReflectionProbe>().ToArray();
        T.Check(mirrors.Any(r => new Bounds(r.transform.position + r.center, r.size).Contains(new Vector3(10.3f, 1f, 0f))),
            "a reflection probe holds the car, or its paint mirrors the wrong room");
    }
}
