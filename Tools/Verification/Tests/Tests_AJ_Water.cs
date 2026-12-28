using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>4.3 water: a shallow pool whose surface ripples from everything that touches it, and floats or sinks what
/// falls in by its density.</summary>
static class AJ_Water
{
    // ------------------------------------------------------------------------------------------------ the wave grid

    [Test]
    static void AJ01_ADisturbance_SpreadsAsARing_AtTheWaveSpeed()
    {
        var grid = new WaveGrid(128, 128, 3f / 128f);
        Vector2 centre = new Vector2(1.5f, 1.5f);
        grid.Disturb(centre, 0.06f, 0.5f);
        float seconds = 0.8f;
        for (int i = 0; i < Mathf.RoundToInt(seconds * 60f); i++) grid.Advance(1f / 60f);
        // the crest along a ray from the centre
        float best = 0f, bestR = 0f;
        for (float r = 0.1f; r < 1.4f; r += 0.01f)
        {
            float h = Mathf.Abs(grid.Height(centre.x + r, centre.y));
            if (h > best) { best = h; bestR = r; }
        }
        float expected = WaveGrid.WaveSpeed * seconds;
        T.Check(Mathf.Abs(bestR - expected) < 0.25f * expected, $"the ring is {bestR:F2} m out after {seconds} s (wave speed says {expected:F2} m)");
        T.Check(Mathf.Abs(grid.Height(centre.x, centre.y + bestR)) > 0.3f * best, "and it is a ring: as high across as along");
        Vector3 n = grid.Normal(centre.x + bestR - 0.05f, centre.y);
        T.Check(Mathf.Abs(n.magnitude - 1f) < 1e-3f && n.y > 0.5f && Mathf.Abs(n.x) > 1e-4f, $"the surface tilts on the ring's flank ({n})");
    }

    [Test]
    static void AJ02_RipplesDie_EnergyNeverGrows_AndStillWaterStaysStill()
    {
        var still = new WaveGrid(64, 64, 0.05f);
        for (int i = 0; i < 600; i++) still.Advance(1f / 60f);
        T.Check(still.Energy() == 0f && still.Height(1f, 1f) == 0f, "untouched water stays flat");

        var grid = new WaveGrid(64, 64, 0.05f);
        grid.Disturb(new Vector2(0.4f, 1.6f), 0.1f, 1f);
        grid.Disturb(new Vector2(2.9f, 2.9f), 0.1f, 1f); // in a corner: the edges reflect, they do not add energy
        float last = grid.Energy(), first = last;
        bool grew = false;
        for (int i = 0; i < 600; i++)
        {
            grid.Advance(1f / 60f);
            float e = grid.Energy();
            if (e > last * 1.0001f + 1e-9f) grew = true;
            last = e;
        }
        T.Check(!grew, "the energy never grows from one step to the next");
        T.Check(last < first * 0.05f, $"after 10 s the pool has nearly settled ({last / first:P1} of the energy left)");
        T.Check(!float.IsNaN(grid.Height(1f, 1f)), "and it stays a number");
    }

    [Test]
    static void AJ03_A128By128Step_RunsUnder0_3Milliseconds_AndAllocatesNothing()
    {
        var grid = new WaveGrid(128, 128, 3f / 128f);
        grid.Disturb(new Vector2(1.5f, 1.5f), 0.1f, 1f);
        for (int i = 0; i < 60; i++) grid.Advance(1f / 60f); // warm up
        var watch = new System.Diagnostics.Stopwatch(); // made before measuring: it's a class
        long before = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        for (int i = 0; i < 600; i++) grid.Advance(1f / 60f);
        watch.Stop();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double ms = watch.Elapsed.TotalMilliseconds / 600.0;
        T.Check(bytes == 0, $"{bytes} bytes allocated over 600 steps");
        T.Check(ms < 0.3, $"{ms:F3} ms a step (a desktop core; the iPhone 12 budget is 0.5 ms with buoyancy)");
    }

    // ------------------------------------------------------------------------------------------------ buoyancy

    /// <summary>A cube of side `side` and density `density` dropped into still water 0.2 m deep, integrated in 1D with the
    /// game's own buoyancy and drag. Returns the depth history of its bottom face below the surface.</summary>
    static float[] Drop(float density, float side, float seconds, float startAbove = 0.05f, float floor = -0.2f)
    {
        var points = Buoyancy.CubePoints(side);
        float volume = side * side * side, mass = density * volume;
        float y = startAbove + side * 0.5f, v = 0f; // the centre, relative to the still surface
        var depth = new float[Mathf.RoundToInt(seconds * 60f)];
        var world = new Vector3[points.Length];
        for (int i = 0; i < depth.Length; i++)
        {
            for (int k = 0; k < points.Length; k++) world[k] = points[k] + new Vector3(0f, y, 0f);
            float fraction = Buoyancy.Submerged(world, world.Length, null, Vector3.zero, 0f, side / 6f);
            Vector3 force = Buoyancy.Lift(volume, fraction) + Buoyancy.Drag(new Vector3(0f, v, 0f), fraction, side * side) + Vector3.down * 9.81f * mass;
            v += force.y / mass / 60f;
            y += v / 60f;
            if (y - side * 0.5f < floor) { y = floor + side * 0.5f; v = Mathf.Max(0f, v); } // the basin's bottom
            depth[i] = side * 0.5f - y; // how far the bottom face is under the surface
        }
        return depth;
    }

    [Test]
    static void AJ04_WoodFloatsAtItsDensityRatio_GlassSinks_AndALightBottleBobsThenSettles()
    {
        float side = 0.1f;
        float[] wood = Drop(600f, side, 20f);
        float sunk = wood[wood.Length - 1] / side;
        T.Check(Mathf.Abs(sunk - 0.6f) < 0.08f, $"pine (600 kg/m³) floats {sunk:P0} under (its density ratio is 60 %)");

        float[] glass = Drop(2500f, side, 10f);
        T.Check(glass[glass.Length - 1] >= 0.199f, $"glass sinks to the bottom ({glass[glass.Length - 1]:F3} m down)");

        float[] bottle = Drop(300f, side, 20f, startAbove: 0.3f);
        float early = bottle.Skip(30).Take(120).Max() - bottle.Skip(30).Take(120).Min();
        float late = bottle.Skip(1080).Max() - bottle.Skip(1080).Min();
        T.Check(early > 0.01f, $"a sealed bottle dropped from 30 cm bobs ({early * 100:F1} cm swing in its first two seconds)");
        T.Check(late < 0.1f * early, $"and settles ({late * 1000:F1} mm swing after 18 s)");
        T.Check(Mathf.Abs(bottle[bottle.Length - 1] / side - 0.3f) < 0.06f, "riding at its own density ratio");
    }

    [Test]
    static void AJ05_SixtyBodiesIn_ThirtyFloat_TheRestSink_AndTheWaterStaysUnderHalfAMillisecond()
    {
        var go = new GameObject("Pool water");
        var box = go.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = new Vector3(3f, 0.2f, 2f); box.center = new Vector3(0f, 0.1f, 0f);
        WaterBody water = go.AddComponent<WaterBody>();
        water.Configure(new Vector2(3f, 2f), 0.18f);
        var bodies = new Rigidbody[60];
        for (int i = 0; i < 60; i++)
        {
            var b = new GameObject("float " + i);
            b.transform.position = new Vector3(-1.4f + (i % 10) * 0.3f, 0.12f, -0.9f + (i / 10) * 0.3f);
            b.AddComponent<BoxCollider>().size = Vector3.one * 0.08f;
            bodies[i] = b.AddComponent<Rigidbody>();
            bodies[i].mass = 600f * 0.08f * 0.08f * 0.08f;
            bodies[i].inertiaTensor = Vector3.one * 3e-5f; // Unity computes this once; the stand-in would search the colliders on every force
            water.Track(bodies[i]);
        }
        T.Check(water.Floating == WaterBody.MaxFloating && WaterBody.MaxFloating == 30, $"{water.Floating} bodies float (the cap is 30)");
        T.Check(water.Sinking == 30, $"{water.Sinking} sink straight away");
        Sim.Run(0.5f);
        for (int i = 0; i < 200; i++) water.Simulate(1f / 60f); // warm: .NET recompiles hot methods after ~30 calls
        var watch = new System.Diagnostics.Stopwatch();
        long before = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        for (int i = 0; i < 120; i++) water.Simulate(1f / 60f);
        watch.Stop();
        T.Check(GC.GetAllocatedBytesForCurrentThread() - before == 0, "no allocation in the water's step");
        double ms = watch.Elapsed.TotalMilliseconds / 120.0;
        T.Check(ms < 0.5, $"{ms:F3} ms a step for the grid and 60 bodies");
        T.Check(bodies.Take(30).All(b => b.linearVelocity.y > -0.5f), "the floating ones are held up");
        foreach (Rigidbody b in bodies) water.Untrack(b);
        T.Check(water.Floating == 0 && water.Sinking == 0, "bodies that leave are forgotten");
    }
}
