using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

// Part 2 (4.1 "Soft"): the cloth solver (spec §6.4), plain C# with no Unity objects beyond the maths types.
static class Y_Cloth
{
    const float Dt = 1f / 50f;

    static ClothSim NewSim(int particles = 2048, int links = 16384, int triangles = 8192, ClothSettings settings = null)
        => new ClothSim(particles, links, triangles, settings ?? new ClothSettings());

    static void Run(ClothSim sim, float seconds, ClothColliders colliders = null)
    {
        int steps = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < steps; i++) sim.Step(Dt, colliders);
    }

    static float KineticEnergy(ClothSim sim)
    {
        double e = 0;
        for (int i = 0; i < sim.ParticleCount; i++)
            if (sim.InvMass[i] > 0f) e += 0.5 / sim.InvMass[i] * sim.Velocity[i].sqrMagnitude;
        return (float)e;
    }

    static float PotentialEnergy(ClothSim sim)
    {
        double e = 0;
        for (int i = 0; i < sim.ParticleCount; i++)
            if (sim.InvMass[i] > 0f) e += 9.81 / sim.InvMass[i] * sim.Position[i].y;
        return (float)e;
    }

    /// <summary>A curtain-like grid hanging from a rod at height 2 m, pinned along its top row, built hanging or flat.</summary>
    internal static ClothGridInfo Curtain(ClothSim sim, float width = 1f, float height = 1f, int cols = 20, int rows = 20, float kgPerM2 = 0.3f, bool flat = false)
    {
        Vector3 origin = new Vector3(-width / 2f, 2f, 0f);
        Vector3 down = flat ? Vector3.forward : Vector3.down;
        ClothGridInfo g = ClothShapes.Grid(sim, origin, Vector3.right, down, width, height, cols, rows, kgPerM2);
        for (int c = 0; c < g.cols; c++) sim.Pin(g.Index(c, 0), sim.Position[g.Index(c, 0)]);
        return g;
    }

    [Test]
    static void Y01_APinnedParticle_StaysOnItsPin_AndFollowsANewTarget()
    {
        ClothSim sim = NewSim();
        int first = ClothShapes.Rope(sim, new Vector3(0f, 2f, 0f), new Vector3(0f, 1f, 0f), 10, 0.05f, 0f, true);
        Vector3 pin = sim.Position[first];
        sim.Pin(first, pin);
        T.Check(sim.IsPinned(first) && sim.InvMass[first] == 0f, "a pinned particle has no inverse mass");
        Run(sim, 1000 * Dt);
        T.Check(sim.Position[first] == pin, $"after 1,000 steps it is exactly on its pin ({sim.Position[first]})");
        Vector3 moved = pin + new Vector3(0.3f, 0.1f, 0f);
        sim.SetPinTarget(first, moved);
        sim.Step(Dt, null);
        T.Check(sim.Position[first] == moved, "after SetPinTarget it is at the new target on the next step");
        sim.Unpin(first);
        T.Check(!sim.IsPinned(first) && sim.InvMass[first] > 0f, "unpinned, it has its mass back");
    }

    [Test]
    static void Y02b_AStraightRopePinnedAtBothEnds_StaysFinite_AndSagsAFraction()
    {
        // a hanging rope pinned at the hook and at its load is straight and taut: the chain solve's matrix is singular there
        ClothSim sim = NewSim();
        int first = ClothShapes.Rope(sim, new Vector3(0f, 2f, 0f), new Vector3(0f, 1.4f, 0f), 20, 0.05f, 0f, true);
        sim.Pin(first, sim.Position[first]);
        sim.Pin(first + 20, sim.Position[first + 20]);
        Run(sim, 2f);
        bool finite = true;
        for (int i = 0; i < sim.ParticleCount; i++)
            finite &= !float.IsNaN(sim.Position[i].x) && !float.IsInfinity(sim.Position[i].y) && !float.IsNaN(sim.Position[i].z);
        T.Check(finite, "every particle is a number");
        int alive = 0;
        for (int l = 0; l < sim.LinkCount; l++) if (sim.Links[l].alive) alive++;
        T.Check(alive == sim.LinkCount, $"nothing tears ({sim.LinkCount - alive} links dead)");
        Vector3 mid = sim.Position[first + 10];
        T.Check(Mathf.Abs(mid.x) < 0.01f && Mathf.Abs(mid.z) < 0.01f && Mathf.Abs(mid.y - 1.7f) < 0.02f, $"its middle stays on the line ({mid})");
    }

    [Test]
    static void Y02_AHangingRope_StretchesLessThanOnePercent()
    {
        ClothSim sim = NewSim();
        int first = ClothShapes.Rope(sim, new Vector3(0f, 2f, 0f), new Vector3(0f, 1f, 0f), 20, 0.05f, 0f, true);
        sim.Pin(first, sim.Position[first]);
        Run(sim, 3f);
        float worst = 0f;
        for (int l = 0; l < sim.LinkCount; l++)
        {
            ClothLink k = sim.Links[l];
            if (k.kind != LinkKind.Stretch) continue;
            worst = Mathf.Max(worst, Mathf.Abs((sim.Position[k.a] - sim.Position[k.b]).magnitude / k.rest - 1f));
        }
        T.Note($"worst stretch {worst:P2}");
        T.Check(worst <= 0.01f, "every link is within 1% of its rest length");
        Vector3 end = sim.Position[first + 20];
        T.Check(Mathf.Abs(end.x) < 0.02f && Mathf.Abs(end.z) < 0.02f && Mathf.Abs(end.y - 1f) <= 0.02f, $"the free end hangs straight under the pin, 1 m down ({end})");
    }

    [Test]
    static void Y03_ARopeBetweenTwoPins_SagsToTheCatenary()
    {
        ClothSim sim = NewSim();
        int n = 40;
        int first = ClothShapes.Rope(sim, new Vector3(-1f, 2f, 0f), new Vector3(1f, 2f, 0f), n, 0.05f, 0.05f, true);
        sim.Pin(first, new Vector3(-1f, 2f, 0f));
        sim.Pin(first + n, new Vector3(1f, 2f, 0f));
        Run(sim, 5f);
        // catenary through both pins with length 2.1 m: a·sinh(1/a) = 1.05, sag = a(cosh(1/a) − 1)
        double lo = 0.5, hi = 10;
        for (int i = 0; i < 100; i++) { double a = (lo + hi) / 2; if (a * Math.Sinh(1 / a) > 1.05) lo = a; else hi = a; }
        double aa = (lo + hi) / 2, sag = aa * (Math.Cosh(1 / aa) - 1);
        float lowest = Enumerable.Range(first, n + 1).Min(i => sim.Position[i].y);
        T.Note($"sag {2f - lowest:F3} m, catenary {sag:F3} m");
        T.Near(2f - lowest, (float)sag, 0.03f, "the midpoint sags as the catenary does");
    }

    [Test]
    static void Y04_ASwingingCurtain_SettlesWithoutGainingEnergy()
    {
        ClothSim sim = NewSim();
        Curtain(sim, flat: true);
        float pe0 = PotentialEnergy(sim), peak = 0f, worstGain = float.MinValue;
        for (int i = 0; i < 500; i++)
        {
            sim.Step(Dt, null);
            float ke = KineticEnergy(sim);
            peak = Mathf.Max(peak, ke);
            worstGain = Mathf.Max(worstGain, ke - (pe0 - PotentialEnergy(sim)));
        }
        float last = KineticEnergy(sim);
        T.Note($"peak KE {peak:F4} J, after 10 s {last:F6} J, worst KE − released PE {worstGain:F5} J");
        T.Check(last < 0.01f * peak, "after 10 s it is below 1% of its peak");
        T.Check(worstGain <= 0.01f * (pe0 - PotentialEnergy(sim)) + 1e-4f, "it never has more kinetic energy than the potential energy it released");
    }

    [Test]
    static void Y05_TenThousandSteps_StayFiniteAndInBounds()
    {
        ClothSim sim = NewSim();
        Curtain(sim, flat: true);
        bool finite = true; float worst = 0f, far = 0f;
        for (int s = 0; s < 10000; s++)
        {
            sim.Step(Dt, null);
            if (s % 100 != 99) continue;
            for (int i = 0; i < sim.ParticleCount; i++)
            {
                Vector3 p = sim.Position[i];
                if (float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z)) finite = false;
                far = Mathf.Max(far, (p - new Vector3(Mathf.Clamp(p.x, -0.5f, 0.5f), 2f, 0f)).magnitude);
            }
            for (int l = 0; l < sim.LinkCount; l++)
            {
                ClothLink k = sim.Links[l];
                if (k.alive) worst = Mathf.Max(worst, (sim.Position[k.a] - sim.Position[k.b]).magnitude / k.rest);
            }
        }
        T.Check(finite, "every position stays finite");
        T.Check(worst < 1.8f, $"every link stays under 1.8× rest (worst {worst:F2})");
        T.Check(far <= 1.5f, $"the cloth stays within 1.5 m of the rod (farthest {far:F2} m)");
    }

    [Test]
    static void Y06_AirDrag_SlowsAFallingSheet_ButNotABareParticle()
    {
        ClothSim sim = NewSim();
        ClothGridInfo g = ClothShapes.Grid(sim, new Vector3(-0.25f, 10f, -0.25f), Vector3.right, Vector3.forward, 0.5f, 0.5f, 10, 10, 0.15f);
        // grids are built from origin along right and down; face-down means its normal is vertical
        Run(sim, 2f);
        float vy = 0f;
        for (int i = 0; i < sim.ParticleCount; i++) vy += sim.Velocity[i].y;
        vy /= sim.ParticleCount;
        T.Note($"sheet falls at {-vy:F2} m/s");
        T.Check(-vy >= 0.6f && -vy <= 1.6f, "a light sheet falls at a terminal speed of 0.6–1.6 m/s");

        ClothSim bare = NewSim();
        bare.AddParticle(new Vector3(0f, 10f, 0f), 0.0375f, Vector2.zero);
        Run(bare, 1f);
        T.Check(-bare.Velocity[0].y >= 9f, $"the same mass as one particle falls freely ({-bare.Velocity[0].y:F2} m/s after 1 s)");
    }

    // ---------------------------------------------------------------- Task 1.2: collisions and coupling

    static bool AllAlive(ClothSim sim)
    {
        for (int l = 0; l < sim.LinkCount; l++) if (!sim.Links[l].alive) return false;
        return true;
    }

    static Vector3 Centre(ClothSim sim)
    {
        Vector3 c = Vector3.zero;
        for (int i = 0; i < sim.ParticleCount; i++) c += sim.Position[i];
        return c / sim.ParticleCount;
    }

    [Test]
    static void Y07_ClothOnTheFloor_RestsOnItAndFrictionStopsIt()
    {
        ClothSim sim = NewSim();
        ClothShapes.Grid(sim, new Vector3(-0.5f, 0.3f, -0.5f), Vector3.right, Vector3.forward, 1f, 1f, 15, 15, 0.15f);
        for (int i = 0; i < sim.ParticleCount; i++) sim.Velocity[i] = new Vector3(0.5f, 0f, 0f);
        var floor = new ClothColliders();
        float landedX = float.NaN;
        for (int s = 0; s < 200; s++)
        {
            floor.Clear();
            floor.AddPlane(Vector3.up, 0f);
            sim.Step(Dt, floor);
            if (float.IsNaN(landedX) && Enumerable.Range(0, sim.ParticleCount).Any(i => sim.Position[i].y < 0.02f)) landedX = Centre(sim).x;
        }
        float lowest = Enumerable.Range(0, sim.ParticleCount).Min(i => sim.Position[i].y);
        T.Check(lowest >= sim.settings.thickness - 0.001f, $"no particle sinks below the floor's thickness (lowest {lowest:F4} m)");
        float slid = Centre(sim).x - landedX;
        T.Note($"slid {slid:F3} m after landing");
        T.Check(!float.IsNaN(landedX) && slid < 0.05f, "friction stops it within 5 cm of where it landed");
    }

    [Test]
    static void Y08_ClothDropsOverASphere_AndDrapesOnTop()
    {
        ClothSim sim = NewSim();
        ClothShapes.Grid(sim, new Vector3(-0.6f, 1.0f, -0.6f), Vector3.right, Vector3.forward, 1.2f, 1.2f, 25, 25, 0.15f);
        var cols = new ClothColliders();
        Vector3 c = new Vector3(0f, 0.4f, 0f);
        for (int s = 0; s < 150; s++)
        {
            cols.Clear();
            cols.AddPlane(Vector3.up, 0f);
            cols.AddSphere(c, 0.4f, Vector3.zero, false);
            sim.Step(Dt, cols);
        }
        float deepest = Enumerable.Range(0, sim.ParticleCount).Max(i => 0.4f - (sim.Position[i] - c).magnitude);
        T.Check(deepest <= 0.002f, $"no particle is inside the sphere by more than 2 mm (deepest {deepest * 1000f:F1} mm)");
        Vector3 top = sim.Position[12 * 25 + 12];
        T.Check(Mathf.Abs(top.x) < 0.1f && Mathf.Abs(top.z) < 0.1f && top.y > 0.75f, $"the cloth's centre stays on top ({top})");
    }

    /// <summary>A coupled sphere flown through the cloth by hand: its momentum loses what the cloth gains.</summary>
    static void FlySphere(ClothSim sim, ref Vector3 centre, ref Vector3 velocity, float radius, float mass, float seconds, float dt, ClothColliders cols, System.Action<ClothColliders> more = null)
    {
        int steps = Mathf.RoundToInt(seconds / dt);
        for (int s = 0; s < steps; s++)
        {
            cols.Clear();
            cols.AddPlane(Vector3.up, 0f);
            more?.Invoke(cols);
            int me = cols.AddSphere(centre, radius, velocity, true, mass);
            sim.Step(dt, cols);
            velocity -= cols.Pushed(me) / mass;
            velocity += Physics.gravity * dt;
            centre += velocity * dt;
        }
    }

    [Test]
    static void Y09_AStoneIntoACurtain_BulgesItThenSlowsAndDrops()
    {
        ClothSim sim = NewSim();
        Curtain(sim, cols: 30, rows: 30);
        Run(sim, 2f);
        Vector3 before = Centre(sim);
        Vector3 c = new Vector3(0f, 1.5f, -0.3f), v = new Vector3(0f, 0f, 15f);
        var cols = new ClothColliders();
        FlySphere(sim, ref c, ref v, 0.03f, 0.3f, 0.02f, Dt, cols);        // reaches the curtain
        float bulge = 0f;
        var vAt = new List<float>();
        for (int s = 0; s < 5; s++)
        {
            FlySphere(sim, ref c, ref v, 0.03f, 0.3f, Dt, Dt, cols);
            vAt.Add(v.z);
            bulge = Mathf.Max(bulge, Enumerable.Range(0, sim.ParticleCount).Max(i => sim.Position[i].z));
        }
        float lost = 1f - v.z / 15f;
        T.Note($"stone speed {string.Join(", ", vAt.Select(x => x.ToString("F1")))}; lost {lost:P0}; bulge {bulge:F2} m");
        // spec §6.4: "A stone hitting a curtain makes it bulge, then slows and drops"
        T.Check(lost >= 0.40f, "the cloth takes at least 40% of the stone's speed in 0.1 s");
        T.Check(vAt.Min() >= -1f, "and does not throw it back");
        T.Check(bulge >= 0.10f, "the curtain bulges by at least 10 cm");
        float hitHeight = c.y;
        FlySphere(sim, ref c, ref v, 0.03f, 0.3f, 0.5f, Dt, cols);
        T.Check(c.y < hitHeight - 0.2f, $"then the stone drops ({hitHeight:F2} m → {c.y:F2} m)");
        T.Check(AllAlive(sim), "and nothing is cut");
    }

    [Test]
    static void Y10_ViolentInput_StaysFiniteAndInTheRoom()
    {
        // 1: a 24 m/s stone straight through
        ClothSim a = NewSim();
        Curtain(a, cols: 30, rows: 30);
        var cols = new ClothColliders();
        Vector3 c = new Vector3(0f, 1.5f, -0.5f), v = new Vector3(0f, 0f, 24f);
        FlySphere(a, ref c, ref v, 0.03f, 0.3f, 0.5f, Dt, cols);
        // 2: a box pinning a grid against a wall at 5 m/s
        ClothSim b = NewSim();
        ClothShapes.Grid(b, new Vector3(-0.5f, 1.5f, 0.9f), Vector3.right, Vector3.down, 1f, 1f, 20, 20, 0.3f);
        Vector3 box = new Vector3(0f, 1f, 0.5f);
        for (int s = 0; s < 50; s++)
        {
            cols.Clear();
            cols.AddPlane(Vector3.up, 0f);
            cols.AddPlane(Vector3.back, -1f);   // a wall at z = 1, facing the room
            box.z = Mathf.Min(box.z + 5f * Dt, 0.75f);
            cols.AddBox(box, Quaternion.identity, new Vector3(0.3f, 0.3f, 0.2f), new Vector3(0f, 0f, 5f));
            b.Step(Dt, cols);
        }
        // 3: slow motion, a step of 1/500 s for 1,000 steps
        ClothSim d = NewSim();
        Curtain(d, flat: true);
        for (int s = 0; s < 1000; s++) { cols.Clear(); cols.AddPlane(Vector3.up, 0f); d.Step(1f / 500f, cols); }

        foreach (var (name, sim) in new[] { ("stone", a), ("pinned against the wall", b), ("slow motion", d) })
        {
            bool finite = true; float fastest = 0f, lowest = float.MaxValue;
            for (int i = 0; i < sim.ParticleCount; i++)
            {
                Vector3 p = sim.Position[i];
                if (float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z)) finite = false;
                fastest = Mathf.Max(fastest, sim.Velocity[i].magnitude);
                lowest = Mathf.Min(lowest, p.y);
            }
            T.Check(finite, $"{name}: every position is finite");
            T.Check(fastest <= sim.settings.maxSpeed + 1e-3f, $"{name}: no particle is faster than {sim.settings.maxSpeed} m/s ({fastest:F1})");
            T.Check(lowest >= 0f, $"{name}: nothing is below the floor ({lowest:F3})");
        }
    }

    // ---------------------------------------------------------------- Task 1.3: closed shapes with pressure

    static ClothSim NewPillow(out float height0)
    {
        ClothSim sim = NewSim();
        ClothShapes.Pillow(sim, new Vector3(0f, 0.09f, 0f), Quaternion.identity, new Vector3(0.5f, 0.15f, 0.7f), 12, 0.15f, 0.5f);
        height0 = Height(sim);
        return sim;
    }

    static float Height(ClothSim sim)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < sim.ParticleCount; i++) { lo = Mathf.Min(lo, sim.Position[i].y); hi = Mathf.Max(hi, sim.Position[i].y); }
        return hi - lo;
    }

    static void FloorStep(ClothSim sim, ClothColliders cols, System.Action<ClothColliders> more = null)
    {
        cols.Clear();
        cols.AddPlane(Vector3.up, 0f);
        more?.Invoke(cols);
        sim.Step(Dt, cols);
    }

    [Test]
    static void Y11_APillowOnTheFloor_KeepsItsVolume_AndUnderAWeight()
    {
        ClothSim sim = NewPillow(out _);
        T.Check(sim.HasPressure && sim.RestVolume > 0.02f && sim.RestVolume < 0.0525f, $"a closed pillow with pressure and a sensible rest volume ({sim.RestVolume * 1000f:F1} L)");
        T.Near(sim.Volume(), sim.RestVolume, sim.RestVolume * 0.001f, "it starts at its rest volume");
        var cols = new ClothColliders();
        float worst = 0f;
        for (int s = 0; s < 250; s++)
        {
            FloorStep(sim, cols);
            worst = Mathf.Max(worst, Mathf.Abs(sim.Volume() / sim.RestVolume - 1f));
        }
        T.Note($"resting: worst volume change {worst:P1}");
        T.Check(worst <= 0.05f, "resting on the floor for 5 s it keeps its volume within 5%");
        // a 1 kg weight (a coupled 0.15 m ball, the body flown by hand) laid on top
        float top = Enumerable.Range(0, sim.ParticleCount).Max(i => sim.Position[i].y);
        Vector3 c = new Vector3(0f, top + 0.16f, 0f), v = Vector3.zero;
        worst = 0f;
        for (int s = 0; s < 150; s++)
        {
            int me = -1;
            Vector3 at = c, vel = v;
            FloorStep(sim, cols, k => me = k.AddSphere(at, 0.15f, vel, true, 1f));
            v -= cols.Pushed(me) / 1f;
            v += Physics.gravity * Dt;
            c += v * Dt;
            if (s > 50) worst = Mathf.Max(worst, Mathf.Abs(sim.Volume() / sim.RestVolume - 1f));
        }
        T.Note($"under 1 kg: worst volume change {worst:P1}, ball at {c.y:F3} m");
        T.Check(worst <= 0.15f, "with a 1 kg weight on it, within 15%");
        T.Check(c.y > 0.15f + 0.03f, "and the weight rests on the pillow, not on the floor");
    }

    [Test]
    static void Y12_PressedAndReleased_ThePillowBouncesBack()
    {
        ClothSim sim = NewPillow(out _);
        var cols = new ClothColliders();
        for (int s = 0; s < 50; s++) FloorStep(sim, cols);
        float top = Enumerable.Range(0, sim.ParticleCount).Max(i => sim.Position[i].y);
        float lowest = 1f;
        // press a 0.3 m ball 6 cm into it over 0.3 s, then lift it away over 0.3 s
        for (int s = 0; s < 30; s++)
        {
            float t = s / 15f, depth = t <= 1f ? 0.06f * t : 0.06f * (2f - t);
            Vector3 at = new Vector3(0f, top + 0.15f - depth, 0f);
            Vector3 vel = new Vector3(0f, (t <= 1f ? -0.06f : 0.06f) / 0.3f, 0f);
            FloorStep(sim, cols, k => k.AddSphere(at, 0.15f, vel, false));
            lowest = Mathf.Min(lowest, sim.Volume() / sim.RestVolume);
        }
        float back = -1f;
        for (int s = 0; s < 50 && back < 0f; s++)
        {
            FloorStep(sim, cols);
            if (Mathf.Abs(sim.Volume() / sim.RestVolume - 1f) <= 0.05f) back = (s + 1) * Dt;
        }
        T.Note($"volume dipped to {lowest:P1}; back within 5% after {back:F2} s");
        T.Check(lowest < 0.99f, "pressing it squeezes the volume");
        T.Check(back >= 0f && back <= 1f, "released, it is back within 5% of its volume within 1 s");
    }

    [Test]
    static void Y13_Deflating_ThePillowEmptiesAndLiesFlat()
    {
        ClothSim sim = NewPillow(out float h0);
        var cols = new ClothColliders();
        for (int s = 0; s < 25; s++) FloorStep(sim, cols);
        sim.StartDeflating(2f);
        for (int s = 0; s < 125; s++) FloorStep(sim, cols);
        T.Note($"after 2.5 s: volume {sim.Volume() / sim.RestVolume:P0} of rest, height {Height(sim) * 100f:F1} cm (was {h0 * 100f:F1} cm), pressure scale {sim.PressureScale:F2}");
        T.Check(sim.PressureScale == 0f, "the pressure is gone after 2 s");
        T.Check(sim.Volume() <= 0.25f * sim.RestVolume, "the volume is at most 25% of rest at 2.5 s");
        T.Check(Height(sim) <= 0.04f, "and it lies flat (at most 4 cm high)");
    }

    // ---------------------------------------------------------------- Task 1.4: tearing, splitting the mesh, and pieces

    /// <summary>Möller–Trumbore, written independently of the kit: does segment p→q cross triangle (a, b, c)?</summary>
    static bool SegmentCrosses(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 d = q - p, e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, h);
        if (Mathf.Abs(det) < 1e-12f) return false;
        float f = 1f / det;
        Vector3 s = p - a;
        float u = f * Vector3.Dot(s, h);
        if (u < 0f || u > 1f) return false;
        Vector3 qv = Vector3.Cross(s, e1);
        float v = f * Vector3.Dot(d, qv);
        if (v < 0f || u + v > 1f) return false;
        float t = f * Vector3.Dot(e2, qv);
        return t >= 0f && t <= 1f;
    }

    static HashSet<int> ExpectedCut(ClothSim sim, Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1)
    {
        var set = new HashSet<int>();
        for (int l = 0; l < sim.LinkCount; l++)
        {
            ClothLink k = sim.Links[l];
            if (!k.alive || !k.cuttable) continue;
            Vector3 p = sim.Position[k.a], q = sim.Position[k.b];
            if (SegmentCrosses(p, q, a0, b0, b1) || SegmentCrosses(p, q, a0, b1, a1)) set.Add(l);
        }
        return set;
    }

    // a vertical blade edge from y = 2.2 down to y = 0.8 just right of the middle, swept through the curtain's plane
    static readonly Vector3 VA0 = new Vector3(0.013f, 2.2f, -0.2f), VB0 = new Vector3(0.013f, 0.8f, -0.2f);
    static readonly Vector3 VA1 = new Vector3(0.013f, 2.2f, 0.2f), VB1 = new Vector3(0.013f, 0.8f, 0.2f);
    // a horizontal blade edge across the whole curtain at y = 1.513
    static readonly Vector3 HA0 = new Vector3(-0.8f, 1.513f, -0.2f), HB0 = new Vector3(0.8f, 1.513f, -0.2f);
    static readonly Vector3 HA1 = new Vector3(-0.8f, 1.513f, 0.2f), HB1 = new Vector3(0.8f, 1.513f, 0.2f);

    [Test]
    static void Y14_ABladeCutsExactlyTheLinksItsEdgeSweepsThrough()
    {
        ClothSim sim = NewSim();
        ClothGridInfo g = Curtain(sim);
        sim.SplitHeadroom = 200;
        HashSet<int> expected = ExpectedCut(sim, VA0, VB0, VA1, VB1);
        var events = new List<ClothTearEvent>();
        sim.Torn += e => events.Add(e);
        var cut = new List<int>();
        int n = ClothCut.Cut(sim, VA0, VB0, VA1, VB1, cut);
        T.Note($"{n} links cut, {expected.Count} expected; {events.Count} event(s)");
        T.Check(expected.Count > 0 && n == expected.Count && cut.Count == n && cut.All(expected.Contains), "exactly the links whose segments cross the swept edge, and no others");
        T.Check(cut.All(l => !sim.Links[l].alive), "and they are dead");
        ClothTearEvent blade = events.FirstOrDefault(e => e.links > 0);
        float cell = 1f / (g.rows - 1);
        T.Check(blade.byBlade && blade.links == n, "one blade event reports the cut");
        T.Near(blade.length, 1f, cell, "its length is the cut's length across the cloth (1 m) within one cell");
    }

    [Test]
    static void Y15_ABatOrAStone_NeverCutsCloth()
    {
        foreach (bool stone in new[] { false, true })
        {
            ClothSim sim = NewSim();
            Curtain(sim, cols: 30, rows: 30);
            Run(sim, 1f);
            int torn = 0;
            sim.Torn += e => torn++;
            var cols = new ClothColliders();
            Vector3 c = new Vector3(0f, 1.5f, -0.4f), v = new Vector3(0f, 0f, stone ? 24f : 20f);
            for (int s = 0; s < 25; s++)
            {
                cols.Clear();
                cols.AddPlane(Vector3.up, 0f);
                int me = stone ? cols.AddSphere(c, 0.03f, v, true, 0.3f)
                               : cols.AddCapsule(c + new Vector3(-0.4f, 0f, 0f), c + new Vector3(0.4f, 0f, 0f), 0.035f, v, false);
                sim.Step(Dt, cols);
                if (stone) { v -= cols.Pushed(me) / 0.3f; v += Physics.gravity * Dt; }
                c += v * Dt;
            }
            T.Check(AllAlive(sim) && torn == 0, $"{(stone ? "a 24 m/s stone" : "a 20 m/s bat")} leaves every link whole (§6.4 \"never cuts\")");
        }
    }

    [Test]
    static void Y16_CutAcross_TheLowerPieceFallsAndTheUpperStillHangs()
    {
        ClothSim sim = NewSim();
        Curtain(sim);
        sim.SplitHeadroom = 200;
        var cols = new ClothColliders();
        ClothCut.Cut(sim, HA0, HB0, HA1, HB1, new List<int>());
        T.Check(sim.Pieces.Count == 2, $"a full-width cut leaves two pieces ({sim.Pieces.Count})");
        int upper = sim.Pieces.PieceOf(0), lower = sim.Pieces.PieceOf(sim.ParticleCount / 2 + 10);
        T.Check(upper != lower && sim.Pieces.IsPinned(upper) && !sim.Pieces.IsPinned(lower), "the upper piece keeps the pins, the lower has none");
        for (int s = 0; s < 100; s++) FloorStep(sim, cols);
        float lowerTop = float.MinValue, upperBottom = float.MaxValue;
        for (int i = 0; i < sim.ParticleCount; i++)
        {
            if (sim.Pieces.PieceOf(i) == lower) lowerTop = Mathf.Max(lowerTop, sim.Position[i].y);
            else if (sim.Pieces.PieceOf(i) == upper) upperBottom = Mathf.Min(upperBottom, sim.Position[i].y);
        }
        T.Note($"after 2 s: lower piece's top {lowerTop:F2} m, upper piece's bottom {upperBottom:F2} m");
        T.Check(lowerTop < 0.3f, "after 2 s the lower piece lies in a heap on the floor (it hung from 1.0–1.5 m)");
        T.Check(upperBottom > 1.3f, "and the upper piece still hangs from the rod");
    }

    [Test]
    static void Y17_AfterACut_TheTwoSidesShareNoVertex()
    {
        ClothSim sim = NewSim();
        Curtain(sim);
        sim.SplitHeadroom = 200;
        // expected copies, counted independently: each particle touched by a cut link gets one copy per fan beyond the
        // first, where a fan is that particle's triangles joined by edges from it whose link survives the cut
        HashSet<int> dead = ExpectedCut(sim, HA0, HB0, HA1, HB1);
        var alivePair = new HashSet<(int, int)>();
        for (int l = 0; l < sim.LinkCount; l++)
        {
            ClothLink k = sim.Links[l];
            if (dead.Contains(l) || (k.kind != LinkKind.Stretch && k.kind != LinkKind.Shear)) continue;
            alivePair.Add((Mathf.Min(k.a, k.b), Mathf.Max(k.a, k.b)));
        }
        var touched = new HashSet<int>(dead.SelectMany(l => new[] { sim.Links[l].a, sim.Links[l].b }));
        int expectedCopies = 0;
        foreach (int p in touched)
        {
            var tris = Enumerable.Range(0, sim.TriangleCount).Where(t => Enumerable.Range(0, 3).Any(j => sim.Triangles[t * 3 + j] == p)).ToList();
            var fanOf = tris.ToDictionary(t => t, t => t);
            int Root(int t) { while (fanOf[t] != t) t = fanOf[t]; return t; }
            foreach (int t1 in tris)
                foreach (int t2 in tris)
                {
                    if (t1 >= t2) continue;
                    var shared = Enumerable.Range(0, 3).Select(j => sim.Triangles[t1 * 3 + j]).Intersect(Enumerable.Range(0, 3).Select(j => sim.Triangles[t2 * 3 + j])).Where(q => q != p);
                    if (shared.Any(q => alivePair.Contains((Mathf.Min(p, q), Mathf.Max(p, q))))) fanOf[Root(t1)] = Root(t2);
                }
            expectedCopies += tris.Select(Root).Distinct().Count() - 1;
        }
        int before = sim.ParticleCount;
        ClothCut.Cut(sim, HA0, HB0, HA1, HB1, new List<int>());
        T.Note($"particles {before} → {sim.ParticleCount}, expected {expectedCopies} copies");
        T.Check(sim.ParticleCount - before == expectedCopies && expectedCopies > 0, "the particle count grew by one copy per extra fan on the cut line");
        var verticesOf = new Dictionary<int, HashSet<int>>();
        for (int t = 0; t < sim.TriangleCount; t++)
        {
            int piece = sim.Pieces.PieceOf(sim.Triangles[t * 3]);
            if (!verticesOf.TryGetValue(piece, out var set)) verticesOf[piece] = set = new HashSet<int>();
            for (int j = 0; j < 3; j++) set.Add(sim.Triangles[t * 3 + j]);
        }
        T.Check(verticesOf.Count == 2, $"the triangles fall into two sides ({verticesOf.Count})");
        var sides = verticesOf.Values.ToList();
        T.Check(sides.Count == 2 && !sides[0].Overlaps(sides[1]), "and no triangle on one side shares a particle with a triangle on the other");
    }

    [Test]
    static void Y18_AHeavyWeight_TearsTheClothPastItsLimit()
    {
        ClothSim sim = NewSim();
        ClothGridInfo g = Curtain(sim);
        sim.SplitHeadroom = 200;
        sim.SetMass(g.Index(g.cols / 2, g.rows - 1), 5f);
        var events = new List<ClothTearEvent>();
        sim.Torn += e => events.Add(e);
        Run(sim, 1f);
        T.Note($"{events.Count} tear event(s), {Enumerable.Range(0, sim.LinkCount).Count(l => !sim.Links[l].alive)} links dead");
        T.Check(events.Any(e => !e.byBlade && e.links > 0), "a 5 kg weight tears links past 1.8× rest within 1 s, reported as not by a blade");
    }

    [Test]
    static void Y19_TwoHundredSlashes_StayInsideTheBudget()
    {
        ClothSim sim = NewSim();
        Curtain(sim, cols: 30, rows: 30);
        sim.SplitHeadroom = 400;
        int initial = sim.ParticleCount, capacity = sim.ParticleCapacity, links = sim.Links.Length, tris = sim.Triangles.Length;
        var rnd = new System.Random(7);
        var cut = new List<int>();
        float R(float lo, float hi) => lo + (float)rnd.NextDouble() * (hi - lo);
        bool ok = true, smallPiece = false;
        try
        {
            for (int slash = 0; slash < 200; slash++)
            {
                Vector3 a = new Vector3(R(-0.7f, 0.7f), R(0.9f, 2.1f), -0.2f), b = new Vector3(R(-0.7f, 0.7f), R(0.9f, 2.1f), -0.2f);
                Vector3 sweep = new Vector3(R(-0.1f, 0.1f), R(-0.1f, 0.1f), 0.4f);
                cut.Clear();
                ClothCut.Cut(sim, a, b, a + sweep, b + sweep, cut);
                sim.Step(Dt, null);
                for (int p = 0; p < sim.Pieces.Count; p++) if (sim.Pieces.TrianglesIn(p) < 4) smallPiece = true;
            }
        }
        catch (Exception e) { ok = false; T.Note(e.ToString()); }
        T.Note($"particles {initial} → {sim.ParticleCount}; {sim.Pieces.Count} pieces");
        T.Check(ok, "200 random slashes throw nothing");
        T.Check(sim.ParticleCount <= initial + 400, "particles never exceed the start plus the split headroom");
        T.Check(!smallPiece, "every remaining piece has at least 4 triangles");
        T.Check(sim.ParticleCapacity == capacity && sim.Links.Length == links && sim.Triangles.Length == tris, "no array was reallocated");
        bool finite = Enumerable.Range(0, sim.ParticleCount).All(i => !float.IsNaN(sim.Position[i].x + sim.Position[i].y + sim.Position[i].z));
        T.Check(finite, "and every position is finite");
    }

    // ---------------------------------------------------------------- Task 1.5: sleep, settling, and the cost check

    static float MaxSpeed(ClothSim sim)
    {
        float m = 0f;
        for (int i = 0; i < sim.ParticleCount; i++) if (!sim.IsRemoved(i)) m = Mathf.Max(m, sim.Velocity[i].magnitude);
        return m;
    }

    [Test]
    static void Y20_AStillCurtainFallsAsleep_AndAShapeWakesIt()
    {
        ClothSim sim = NewSim();
        Curtain(sim, flat: true);
        // "stops swinging": the last step on which any point moved faster than 5 cm/s (a single slow step at the
        // turn of a swing doesn't count)
        float lastMoving = 0f, asleep = -1f;
        for (int s = 0; s < 1500 && asleep < 0f; s++)
        {
            sim.Step(Dt, null);
            float t = (s + 1) * Dt;
            if (MaxSpeed(sim) >= 0.05f) lastMoving = t;
            if (sim.Asleep) asleep = t;
        }
        T.Note($"last moved faster than 5 cm/s at {lastMoving:F2} s, asleep at {asleep:F2} s");
        T.Check(asleep > 0f && asleep - lastMoving > 0f && asleep - lastMoving <= 3f, "it falls asleep within 3 s of coming to rest");
        T.Check(sim.ActiveParticles == 0, "asleep, nothing in it counts as active");
        Vector3[] before = (Vector3[])sim.Position.Clone();
        sim.Step(Dt, null);
        T.Check(Enumerable.Range(0, sim.ParticleCount).All(i => sim.Position[i] == before[i]), "a step while asleep moves nothing");
        var cols = new ClothColliders();
        cols.AddSphere(new Vector3(0f, 1.5f, 0.05f), 0.2f, Vector3.zero, false);
        T.Check(sim.Overlaps(cols), "a sphere put into the curtain overlaps it");
        sim.Step(Dt, cols);
        T.Check(!sim.Asleep && sim.ActiveParticles > 0, "and wakes it on the next step");
    }

    [Test]
    static void Y21_ACutOffStripOnTheFloor_SettlesAndStopsCosting()
    {
        ClothSim sim = NewSim();
        Curtain(sim);
        sim.SplitHeadroom = 200;
        var cols = new ClothColliders();
        ClothCut.Cut(sim, HA0, HB0, HA1, HB1, new List<int>());
        int lower = sim.Pieces.PieceOf(sim.ParticleCount / 2 + 10), upper = sim.Pieces.PieceOf(0);
        int lowerCount = Enumerable.Range(0, sim.ParticleCount).Count(i => sim.Pieces.PieceOf(i) == lower);
        int total = Enumerable.Range(0, sim.ParticleCount).Count(i => !sim.IsRemoved(i));
        float settledAt = -1f;
        for (int s = 0; s < 400 && settledAt < 0f; s++)
        {
            // keep the hanging part moving so it stays awake: a gentle sphere sways it
            Vector3 at = new Vector3(0f, 1.8f, 0.1f + 0.05f * Mathf.Sin(s * 0.3f));
            FloorStep(sim, cols, k => k.AddSphere(at, 0.05f, Vector3.zero, false));
            if (sim.ActiveParticles == total - lowerCount) settledAt = (s + 1) * Dt;
        }
        T.Note($"lower piece ({lowerCount} particles) settled at {settledAt:F2} s; active {sim.ActiveParticles} of {total}");
        T.Check(settledAt > 0f, "the strip on the floor settles, and ActiveParticles drops by its particle count");
        T.Check(!sim.Asleep, "the rest of the curtain is still simulating");
        // the particle in front of a sphere pushed into the hanging part (column 10, row 4: 1.79 m up, in the middle)
        int front = 4 * 20 + 10;
        T.Check(sim.Pieces.PieceOf(front) == upper, "the watched particle is in the hanging part");
        Vector3 p0 = sim.Position[front];
        for (int s = 0; s < 10; s++) FloorStep(sim, cols, k => k.AddSphere(new Vector3(0f, 1.79f, 0.1f), 0.15f, Vector3.zero, false));
        T.Check((sim.Position[front] - p0).z < -0.02f, $"and moves when pushed ({(sim.Position[front] - p0).z * 100f:F1} cm)");
    }

    [Test]
    static void Y22_TheMeshWriter_RewritesTrianglesOnlyAfterACut()
    {
        ClothSim sim = NewSim();
        Curtain(sim);
        sim.SplitHeadroom = 200;
        var mesh = new Mesh();
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        bool first = ClothMeshWriter.Write(sim, mesh, positions, normals, uvs, triangles);
        sim.Step(Dt, null);
        bool second = ClothMeshWriter.Write(sim, mesh, positions, normals, uvs, triangles);
        T.Check(first && !second, "the first write sets the triangles; a second with no cut rewrites none");
        T.Check(positions.Count == sim.ParticleCount && normals.Count == sim.ParticleCount && uvs.Count == sim.ParticleCount, "one vertex, normal and UV per particle");
        T.Check(mesh.vertices.Length == sim.ParticleCount && mesh.vertices[5] == sim.Position[5], "the mesh has the particles' positions");
        T.Check(Mathf.Abs(normals[sim.ParticleCount / 2].magnitude - 1f) < 1e-3f && Mathf.Abs(normals[sim.ParticleCount / 2].z) > 0.9f, "normals are unit and face out of the hanging curtain");
        ClothCut.Cut(sim, VA0, VB0, VA1, VB1, new List<int>());
        bool third = ClothMeshWriter.Write(sim, mesh, positions, normals, uvs, triangles);
        T.Check(third && triangles.Count == sim.TriangleCount * 3 && mesh.GetTriangles(0).Length == sim.TriangleCount * 3, "after a cut the triangles are rewritten");
    }

    [Test]
    static void Y23_FiveThousandParticles_StepInBudgetAndAllocateNothing()
    {
        var sims = new List<ClothSim>();
        for (int g = 0; g < 4; g++)
        {
            ClothSim sim = NewSim(1400, 12000, 3000);
            ClothGridInfo grid = ClothShapes.Grid(sim, new Vector3(-0.6f + 2f * g, 2.2f, 0f), Vector3.right, Vector3.down, 1.2f, 1.6f, 35, 36, 0.3f);
            for (int c = 0; c < grid.cols; c++) sim.Pin(grid.Index(c, 0), sim.Position[grid.Index(c, 0)]);
            sims.Add(sim);
        }
        int particles = sims.Sum(x => x.ParticleCount);
        var cols = new ClothColliders();
        float t = 0f;
        void Tick()
        {
            t += Dt;
            float swing = 0.25f * Mathf.Sin(t * 3f);
            cols.Clear();
            cols.AddPlane(Vector3.up, 0f);
            cols.AddSphere(new Vector3(0f, 1.5f, swing), 0.15f, new Vector3(0f, 0f, 0.75f * Mathf.Cos(t * 3f)), false);
            cols.AddSphere(new Vector3(2f, 1.2f, -swing), 0.1f, Vector3.zero, true, 0.5f);
            cols.AddCapsule(new Vector3(3.6f, 1.8f, swing), new Vector3(4.4f, 1.8f, swing), 0.04f, Vector3.zero, false);
            cols.AddBox(new Vector3(6f, 1.4f, swing), Quaternion.identity, new Vector3(0.2f, 0.2f, 0.1f), Vector3.zero);
            cols.AddSphere(new Vector3(6.3f, 0.9f, 0.1f), 0.12f, Vector3.zero, false);
            for (int i = 0; i < sims.Count; i++) sims[i].Step(Dt, cols);
        }
        // the JIT recompiles hot methods for the first ~50 steps; time after that
        for (int s = 0; s < 150; s++) Tick();
        // 200 timed steps in 4 batches of 50; this machine is shared, and noise only ever adds time, so the best
        // batch's median is the cost
        var times = new double[50];
        var sw = new System.Diagnostics.Stopwatch();
        double best = double.MaxValue, worst = 0;
        // bytes allocated inside the steps themselves (the JIT may allocate while it recompiles this loop)
        long grew = 0;
        for (int batch = 0; batch < 4; batch++)
        {
            for (int s = 0; s < times.Length; s++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();
                Tick();
                sw.Stop();
                grew += GC.GetAllocatedBytesForCurrentThread() - before;
                times[s] = sw.Elapsed.TotalMilliseconds;
            }
            Array.Sort(times);
            best = Math.Min(best, times[times.Length / 2]);
            worst = Math.Max(worst, times[times.Length / 2]);
        }
        T.Note($"{particles} particles, {sims[0].settings.substeps} substeps, {cols.Count} colliders: median step {best:F3} ms (noisiest batch {worst:F3} ms); allocated {grew} bytes");
        T.Check(particles >= 5000 && sims.All(x => !x.Asleep), "5,000 awake particles");
        T.Check(best <= 2.0, "the median step is at most 2.0 ms on this machine (a phone core is no slower; budget 2.5 ms)");
        T.Check(grew == 0, "and stepping allocates nothing");
    }
}

