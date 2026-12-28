using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

// Real-world physics (spec §6.13): materials, contact pairs, mass properties, drag, rolling, accuracy settings.
static class P_Physics
{
    [Test]
    static void P01_Densities_MatchTheRealWorldTable()
    {
        // §6.13's material table, kg/m³.
        T.Near(MaterialTable.Density(RealMaterial.Glass), 2500f, 0.5f, "soda-lime glass");
        T.Near(MaterialTable.Density(RealMaterial.Porcelain), 2400f, 0.5f, "porcelain");
        T.Near(MaterialTable.Density(RealMaterial.Terracotta), 1900f, 0.5f, "terracotta");
        T.Near(MaterialTable.Density(RealMaterial.Marble), 2700f, 0.5f, "marble");
        T.Near(MaterialTable.Density(RealMaterial.Pine), 500f, 0.5f, "pine");
        T.Near(MaterialTable.Density(RealMaterial.Oak), 750f, 0.5f, "oak");
        T.Near(MaterialTable.Density(RealMaterial.Plywood), 600f, 0.5f, "plywood");
        T.Near(MaterialTable.Density(RealMaterial.Sandstone), 2300f, 0.5f, "sandstone");
        T.Near(MaterialTable.Density(RealMaterial.Steel), 7850f, 0.5f, "steel");
        T.Near(MaterialTable.Density(RealMaterial.CastIron), 7200f, 0.5f, "cast iron");
        T.Near(MaterialTable.Density(RealMaterial.Brass), 8500f, 0.5f, "brass");
        T.Near(MaterialTable.Density(RealMaterial.Aluminium), 2700f, 0.5f, "aluminium");
        T.Near(MaterialTable.Density(RealMaterial.ABS), 1050f, 0.5f, "ABS");
        T.Near(MaterialTable.Density(RealMaterial.HDPE), 950f, 0.5f, "HDPE");
        T.Near(MaterialTable.Density(RealMaterial.Polycarbonate), 1200f, 0.5f, "polycarbonate");
        T.Near(MaterialTable.Density(RealMaterial.Fruit), 850f, 0.5f, "fruit");
        T.Near(MaterialTable.Density(RealMaterial.Cake), 400f, 0.5f, "cake");
        T.Near(MaterialTable.Density(RealMaterial.Watermelon), 960f, 0.5f, "watermelon");
        T.Near(MaterialTable.Density(RealMaterial.Pumpkin), 900f, 0.5f, "pumpkin flesh");
        T.Near(MaterialTable.Density(RealMaterial.PapierMache), 400f, 0.5f, "papier-mache");
        T.Near(MaterialTable.Density(RealMaterial.BowlingResin), 1200f, 0.5f, "bowling ball overall");
        T.Near(MaterialTable.Density(RealMaterial.Leather), 1600f, 0.5f, "sand-filled leather bag");
        foreach (RealMaterial m in MaterialTable.All)
            T.Check(MaterialTable.Density(m) > 0f, $"{m} has a density");
    }

    [Test]
    static void P02_PairTable_IsSymmetric_AndInRealRanges()
    {
        T.Check(MaterialTable.All.Count == Enum.GetValues(typeof(RealMaterial)).Length, "All lists every material once");
        foreach (var a in MaterialTable.All) foreach (var b in MaterialTable.All)
        {
            var p = MaterialTable.Pair(a, b); var q = MaterialTable.Pair(b, a);
            T.Check(p.Equals(q), $"{a}/{b} symmetric");
            T.Check(p.dynamicFriction > 0f && p.dynamicFriction <= p.staticFriction && p.staticFriction <= 1.2f, $"{a}/{b} friction");
            T.Check(p.bounce >= 0f && p.bounce <= 0.9f && p.rollingResistance >= 0f && p.rollingResistance <= 0.1f, $"{a}/{b} bounce, rolling");
        }
    }

    [Test]
    static void P03_BounceAndRolling_MatchTheSpec()
    {
        T.Near(MaterialTable.Pair(RealMaterial.Football, RealMaterial.Concrete).bounce, 0.80f, 0.05f, "football on concrete");
        T.Near(MaterialTable.Pair(RealMaterial.Baseball, RealMaterial.Concrete).bounce, 0.52f, 0.03f, "baseball");
        T.Near(MaterialTable.Pair(RealMaterial.Glass, RealMaterial.Concrete).rollingResistance, 0.005f, 1e-4f, "bottle rolling");
        T.Near(MaterialTable.Pair(RealMaterial.BowlingResin, RealMaterial.Oak).rollingResistance, 0.01f, 1e-4f, "bowling on wood");
        T.Near(MaterialTable.Pair(RealMaterial.Football, RealMaterial.Concrete).rollingResistance, 0.02f, 1e-4f, "football rolling");
        T.Near(MaterialTable.Pair(RealMaterial.Watermelon, RealMaterial.Concrete).rollingResistance, 0.05f, 1e-4f, "fruit rolling");

        // §6.13 "bounce on concrete", per material.
        void OnConcrete(RealMaterial m, float lo, float hi)
        {
            float e = MaterialTable.Pair(m, RealMaterial.Concrete).bounce;
            T.Check(e >= lo - 1e-4f && e <= hi + 1e-4f, $"{m} bounce on concrete {e:F2} in [{lo:F2}, {hi:F2}]");
            T.Near(MaterialTable.BounceOnConcrete(m), e, 1e-4f, $"{m} BounceOnConcrete agrees with the pair");
        }
        OnConcrete(RealMaterial.Glass, 0.2f, 0.3f);
        OnConcrete(RealMaterial.Porcelain, 0.2f, 0.2f);
        OnConcrete(RealMaterial.Terracotta, 0.15f, 0.15f);
        OnConcrete(RealMaterial.Marble, 0.3f, 0.3f);
        OnConcrete(RealMaterial.Pine, 0.4f, 0.4f);
        OnConcrete(RealMaterial.Oak, 0.4f, 0.4f);
        OnConcrete(RealMaterial.Plywood, 0.4f, 0.4f);
        OnConcrete(RealMaterial.Sandstone, 0.3f, 0.3f);
        OnConcrete(RealMaterial.Steel, 0.5f, 0.5f);
        OnConcrete(RealMaterial.CastIron, 0.5f, 0.5f);
        OnConcrete(RealMaterial.Brass, 0.5f, 0.5f);
        OnConcrete(RealMaterial.Aluminium, 0.5f, 0.5f);
        OnConcrete(RealMaterial.ABS, 0.4f, 0.4f);
        OnConcrete(RealMaterial.HDPE, 0.4f, 0.4f);
        OnConcrete(RealMaterial.Polycarbonate, 0.4f, 0.4f);
        OnConcrete(RealMaterial.Fruit, 0.1f, 0.1f);
        OnConcrete(RealMaterial.Watermelon, 0.1f, 0.1f);
        OnConcrete(RealMaterial.Pumpkin, 0.1f, 0.1f);
        OnConcrete(RealMaterial.PapierMache, 0.2f, 0.2f);
        OnConcrete(RealMaterial.Leather, 0.05f, 0.05f);
        OnConcrete(RealMaterial.Football, 0.75f, 0.85f);
        OnConcrete(RealMaterial.Baseball, 0.5f, 0.55f);
        T.Near(MaterialTable.Pair(RealMaterial.BowlingResin, RealMaterial.Oak).bounce, 0.2f, 1e-4f, "bowling ball on wood");
    }

    // ---- Mass, centre of mass and inertia from the mesh (Task 1.2), at density 1000 unless stated ----

    static MassProperties Props(Mesh m, float density = 1000f) => MassProperties.FromMesh(m.vertices, m.triangles, density);

    static void NearRel(float actual, float expected, float relTolerance, string what)
        => T.Near(actual, expected, Math.Abs(expected) * relTolerance, what);

    [Test]
    static void P04_SolidSphere_MassAndMoments()
    {
        const float r = 0.1f;
        MassProperties p = Props(Shapes.Icosphere(r, 4));
        float m = 1000f * 4f / 3f * Mathf.PI * r * r * r;
        NearRel(p.mass, m, 0.01f, "solid sphere mass");
        NearRel(p.volume, m / 1000f, 0.01f, "solid sphere volume");
        T.Near(p.centerOfMass.magnitude, 0f, 1e-4f, "centre of mass at the centre");
        float I = 0.4f * m * r * r;
        NearRel(p.inertiaTensor.x, I, 0.015f, "Ixx"); NearRel(p.inertiaTensor.y, I, 0.015f, "Iyy"); NearRel(p.inertiaTensor.z, I, 0.015f, "Izz");
    }

    [Test]
    static void P05_ThinShell_IsHollow()
    {
        const float R = 0.1f, r = 0.095f;
        MassProperties p = Props(Shapes.HollowSphere(R, r, 4));
        float cubes = R * R * R - r * r * r;
        float m = 1000f * 4f / 3f * Mathf.PI * cubes;
        NearRel(p.mass, m, 0.01f, "shell mass (a bottle is a glass shell)");
        float I = 0.4f * m * (Mathf.Pow(R, 5) - Mathf.Pow(r, 5)) / cubes;
        NearRel(p.inertiaTensor.x, I, 0.02f, "Ixx"); NearRel(p.inertiaTensor.y, I, 0.02f, "Iyy"); NearRel(p.inertiaTensor.z, I, 0.02f, "Izz");
    }

    [Test]
    static void P06_SteelRod_MassAndMomentAboutItsEnd()
    {
        const float r = 0.01f, L = 1f;
        MassProperties p = Props(Shapes.Cylinder(r, L, 64), MaterialTable.Density(RealMaterial.Steel));
        NearRel(p.mass, 2.466f, 0.01f, "1 m × 20 mm steel rod");
        float expected = p.mass * (L * L / 3f + r * r / 4f);
        NearRel(p.MomentAbout(new Vector3(0f, -L / 2f, 0f), Vector3.right), expected, 0.015f, "moment about the end, perpendicular");
    }

    [Test]
    static void P07_OffsetRotatedBox_CentreAndPrincipalAxes()
    {
        var size = new Vector3(0.2f, 0.4f, 0.1f);
        Quaternion rot = Quaternion.AngleAxis(30f, Vector3.forward);
        var offset = new Vector3(0.3f, 0f, 0f);
        MassProperties p = Props(Shapes.Transformed(Shapes.Box(size), rot, offset));
        float m = 1000f * size.x * size.y * size.z;
        NearRel(p.mass, m, 0.001f, "box mass");
        T.Near((p.centerOfMass - offset).magnitude, 0f, 0.001f, "centre of mass is the offset");

        float[] expected = { m / 12f * (size.y * size.y + size.z * size.z), m / 12f * (size.x * size.x + size.z * size.z), m / 12f * (size.x * size.x + size.y * size.y) };
        Vector3[] boxAxes = { rot * Vector3.right, rot * Vector3.up, rot * Vector3.forward };
        float[] got = { p.inertiaTensor.x, p.inertiaTensor.y, p.inertiaTensor.z };
        Vector3[] axes = { p.inertiaTensorRotation * Vector3.right, p.inertiaTensorRotation * Vector3.up, p.inertiaTensorRotation * Vector3.forward };
        float[] sortedExpected = expected.OrderBy(x => x).ToArray(), sortedGot = got.OrderBy(x => x).ToArray();
        for (int i = 0; i < 3; i++) NearRel(sortedGot[i], sortedExpected[i], 0.01f, $"principal moment {i}");
        for (int i = 0; i < 3; i++)
        {
            int j = Enumerable.Range(0, 3).OrderBy(k => Math.Abs(expected[k] - got[i])).First();
            T.Check(Math.Abs(Vector3.Dot(axes[i].normalized, boxAxes[j])) >= 0.999f, $"principal axis {i} lines up with box axis {j}");
        }
    }

    [Test]
    static void P08_Combine_TwoCubesEqualOneBox()
    {
        Mesh cube = Shapes.Box(new Vector3(0.1f, 0.1f, 0.1f));
        MassProperties a = Props(Shapes.Transformed(cube, Quaternion.identity, new Vector3(-0.05f, 0f, 0f)));
        MassProperties b = Props(Shapes.Transformed(cube, Quaternion.identity, new Vector3(0.05f, 0f, 0f)));
        MassProperties both = MassProperties.Combine(new[] { a, b });
        MassProperties box = Props(Shapes.Box(new Vector3(0.2f, 0.1f, 0.1f)));
        NearRel(both.mass, box.mass, 0.01f, "mass");
        NearRel(both.volume, box.volume, 0.01f, "volume");
        T.Near((both.centerOfMass - box.centerOfMass).magnitude, 0f, 1e-4f, "centre of mass");
        float[] got = { both.inertiaTensor.x, both.inertiaTensor.y, both.inertiaTensor.z };
        float[] want = { box.inertiaTensor.x, box.inertiaTensor.y, box.inertiaTensor.z };
        Array.Sort(got); Array.Sort(want);
        for (int i = 0; i < 3; i++) NearRel(got[i], want[i], 0.01f, $"principal moment {i}");
    }

    // ---- Air drag, rolling resistance and paper flutter (Task 1.3): semi-implicit Euler at 1/90 s ----

    const float Dt = 1f / 90f;
    static readonly Vector3 G = new Vector3(0f, -9.81f, 0f);

    static float FallSpeed(float mass, float cd, float area, float seconds, out float max)
    {
        Vector3 v = Vector3.zero;
        max = 0f;
        for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
        {
            v += (G + RealForces.QuadraticDrag(v, cd, area) / mass) * Dt;
            max = Mathf.Max(max, v.magnitude);
        }
        return v.magnitude;
    }

    [Test]
    static void P09_AirDrag_StoneFallsFast_BoxDrifts()
    {
        T.Check(RealForces.QuadraticDrag(Vector3.zero, 0.47f, 0.005f).sqrMagnitude == 0f, "no drag at rest");
        float stone = FallSpeed(0.4f, 0.47f, 0.005f, 30f, out _);
        T.Check(stone > 40f, $"a stone's terminal speed is above 40 m/s (got {stone:F1})");
        NearRel(stone, Mathf.Sqrt(2f * 0.4f * 9.81f / (RealForces.AirDensity * 0.47f * 0.005f)), 0.02f, "stone: textbook terminal speed");
        float box = FallSpeed(0.4f, 1.05f, 0.16f, 10f, out float boxMax);
        T.Check(box < 7f && boxMax < 7f, $"a cardboard box falls below 7 m/s (got {box:F2}, max {boxMax:F2})");
        NearRel(box, Mathf.Sqrt(2f * 0.4f * 9.81f / (RealForces.AirDensity * 1.05f * 0.16f)), 0.02f, "box: textbook terminal speed");
    }

    [Test]
    static void P10_BowlingBall_LosesOnlyAFewPercentOver10m()
    {
        const float m = 6.4f, r = 0.108f, crr = 0.01f;
        float I = 0.38f * m * r * r;
        float aboutContact = I + m * r * r; // rolling without slipping: the floor's friction keeps v = ωr
        var w = new Vector3(7f / r, 0f, 0f); // rolls along +z
        float distance = 0f, v = 7f;
        for (int i = 0; i < 100000 && distance < 10f; i++)
        {
            Vector3 torque = RealForces.RollingResistanceTorque(w, Vector3.up, m * 9.81f, r, crr);
            torque = RealForces.ClampToStop(torque, w, aboutContact, Dt);
            w += torque / aboutContact * Dt;
            v = Vector3.Cross(w, Vector3.up * r).magnitude;
            distance += v * Dt;
        }
        T.Check(distance >= 10f, "the ball covers 10 m");
        float kept = v / 7f;
        T.Check(kept >= 0.97f && kept <= 0.995f, $"keeps 97–99.5% of its speed after 10 m (kept {kept:P1})");
    }

    [Test]
    static void P11_ClampToStop_NeverReversesSpin()
    {
        const float m = 6.4f, r = 0.108f;
        float I = 0.38f * m * r * r;
        foreach (Vector3 axis in new[] { Vector3.right, Vector3.forward, new Vector3(1f, 0f, 1f).normalized, new Vector3(-0.3f, 0f, 0.9f).normalized })
        {
            Vector3 w = axis * 0.01f;
            Vector3 raw = RealForces.RollingResistanceTorque(w, Vector3.up, m * 9.81f, r, 0.1f);
            T.Check(raw.sqrMagnitude > 0f, "rolling resistance acts on a slow roll");
            Vector3 clamped = RealForces.ClampToStop(raw, w, I, Dt);
            Vector3 after = w + clamped / I * Dt;
            T.Check(Vector3.Dot(after, w) >= -1e-9f, $"spin about {axis} doesn't reverse");
            T.Check(after.magnitude <= w.magnitude + 1e-7f, "the resistance never speeds the spin up");
        }
        // Spin about the contact normal (twisting) is not rolling: no rolling resistance.
        T.Check(RealForces.RollingResistanceTorque(Vector3.up * 5f, Vector3.up, 60f, r, 0.1f).sqrMagnitude == 0f, "no rolling torque on a pure twist");
    }

    [Test]
    static void P12_PaperSheet_FlutterAndGlides()
    {
        // Integrated the way the game moves a fluttering body: the air it carries along (added mass and inertia,
        // Andersen–Pesavento–Wang) rides on the body, gravity pulls only on the sheet itself, and spin is capped.
        const float chord = 0.21f, span = 0.297f, m = 0.005f;
        float area = chord * span;
        float carried = m + RealForces.PlateAddedMass(chord, span);
        // Body axes: x along the chord, y the sheet's normal, z along the span.
        var inertia = new Vector3(m / 12f * span * span + RealForces.PlateAddedInertia(span, chord),
                                  m / 12f * (chord * chord + span * span),
                                  m / 12f * chord * chord + RealForces.PlateAddedInertia(chord, span));
        Vector3 p = new Vector3(0f, 1f, 0f), v = Vector3.zero, w = Vector3.zero;
        Quaternion q = Quaternion.AngleAxis(10f, Vector3.forward);
        float t = 0f, maxSpeed = 0f;
        bool landed = false;
        for (int i = 0; i < 90 * 10; i++)
        {
            RealForces.ThinPlate(v, w, q * Vector3.up, area, chord, out Vector3 force, out Vector3 torque);
            T.Check(!float.IsNaN(force.x + force.y + force.z + torque.x + torque.y + torque.z), "no NaN in the air forces");
            v += (G * m + force) / carried * Dt;
            p += v * Dt;
            Vector3 wb = Quaternion.Inverse(q) * w, tb = Quaternion.Inverse(q) * torque;
            Vector3 L = Vector3.Scale(inertia, wb);
            Vector3 dw = tb - Vector3.Cross(wb, L);
            wb += new Vector3(dw.x / inertia.x, dw.y / inertia.y, dw.z / inertia.z) * Dt;
            w = Vector3.ClampMagnitude(q * wb, RealForces.PlateMaxSpin);
            float angle = w.magnitude * Dt * Mathf.Rad2Deg;
            if (angle > 0f) q = Quaternion.AngleAxis(angle, w.normalized) * q;
            t += Dt;
            maxSpeed = Mathf.Max(maxSpeed, v.magnitude);
            T.Check(!float.IsNaN(p.x + p.y + p.z + w.x + w.y + w.z), "no NaN in the motion");
            if (p.y <= 0f) { landed = true; break; }
        }
        T.Check(landed, "the sheet lands within 10 s");
        T.Check(t > 1.0f, $"takes more than 1.0 s to land (free fall takes 0.45 s); took {t:F2} s");
        float drift = new Vector2(p.x, p.z).magnitude;
        T.Check(drift > 0.1f, $"drifts more than 0.1 m sideways (drifted {drift:F2} m)");
        T.Check(maxSpeed <= 1.5f, $"never faster than 1.5 m/s (max {maxSpeed:F2})");
        T.Note($"A4 sheet from 1 m: lands after {t:F2} s, {drift:F2} m away, top speed {maxSpeed:F2} m/s");
    }

    // ---- Accuracy settings, the solver and level budgets (Task 1.4) ----

    [Test]
    static void P13_BodyAccuracy_PerClass()
    {
        Sim.Reset();
        Rigidbody Make(BodyClass c)
        {
            var go = new GameObject(c.ToString());
            go.AddComponent<BoxCollider>();
            Rigidbody body = go.AddComponent<Rigidbody>();
            BodyAccuracy.Apply(body, c);
            return body;
        }
        Rigidbody stacked = Make(BodyClass.Stacked), normal = Make(BodyClass.Default), small = Make(BodyClass.SmallDebris);
        T.Check(stacked.solverIterations == 12 && stacked.solverVelocityIterations == 4, "stacked pieces: 12 position, 4 velocity iterations");
        T.Check(normal.solverIterations == 8 && normal.solverVelocityIterations == 2, "default: 8 and 2");
        T.Check(small.solverIterations == 4 && small.solverVelocityIterations == 1, "small debris: 4 and 1");
        T.Check(small.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative, "small debris uses speculative continuous collision");
        foreach (Rigidbody b in new[] { stacked, normal, small })
            T.Near(b.maxAngularVelocity, 100f, 1e-4f, $"{b.name} may spin at up to 100 rad/s");

        var cup = new GameObject("20 cm item");
        var colliders = new Collider[] { cup.AddComponent<BoxCollider>(), cup.AddComponent<SphereCollider>() };
        foreach (Collider c in colliders) BodyAccuracy.ApplyContactOffset(c, 0.2f);
        foreach (Collider c in colliders) T.Near(c.contactOffset, 0.005f, 1e-6f, "a 20 cm item lies flat: 5 mm contact offset");
        var table = new GameObject("1 m item").AddComponent<BoxCollider>();
        BodyAccuracy.ApplyContactOffset(table, 1f);
        T.Near(table.contactOffset, Physics.defaultContactOffset, 1e-6f, "a large item keeps the default offset");
    }

    [Test]
    static void P14_WorldSettings_AppliedWhenPlayStarts()
    {
        Room.Build();
        T.Near(Physics.defaultMaxAngularSpeed, 100f, 1e-4f, "spin cap raised to 100 rad/s");
        T.Near(Physics.bounceThreshold, 0.5f, 1e-6f, "small bounces still bounce");
        T.Near(Physics.sleepThreshold, 0.001f, 1e-7f, "slow rolls don't stop early");
        T.Near(TimeControl.BaseFixedDeltaTime, 1f / 90f, 1e-6f, "physics step at High is 1/90 s");
        T.Check(LevelBudgets.Current == GraphicsLevel.High, "the level is High");
    }

    [Test]
    static void P15_LevelBudgets_MatchTheTable()
    {
        var rows = new (GraphicsLevel level, int awake, int newBodies, int particles, int tiers, float step, float fx, bool visor, int pooled)[]
        {
            (GraphicsLevel.Low, 120, 40, 300, 3, 1f / 50f, 0.5f, false, 8),
            (GraphicsLevel.Medium, 180, 60, 600, 4, 1f / 60f, 0.75f, true, 12),
            (GraphicsLevel.High, 250, 80, 1000, 4, 1f / 90f, 1f, true, 16),
            (GraphicsLevel.Ultra, 400, 120, 2000, 5, 1f / 120f, 1f, true, 24),
        };
        try
        {
            foreach (var r in rows)
            {
                LevelBudgets.Current = r.level;
                T.Check(LevelBudgets.AwakeBodies == r.awake, $"{r.level}: awake bodies {r.awake}");
                T.Check(LevelBudgets.NewBodiesPerFrame == r.newBodies, $"{r.level}: new bodies per frame {r.newBodies}");
                T.Check(LevelBudgets.Particles == r.particles, $"{r.level}: particles {r.particles}");
                T.Check(LevelBudgets.ChampagneTiers == r.tiers, $"{r.level}: champagne tiers {r.tiers}");
                T.Near(LevelBudgets.PhysicsStep, r.step, 1e-7f, $"{r.level}: physics step");
                T.Near(LevelBudgets.EffectsDensity, r.fx, 1e-6f, $"{r.level}: effects density");
                T.Check(LevelBudgets.VisorRefraction == r.visor, $"{r.level}: visor refraction {r.visor}");
                T.Check(LevelBudgets.PooledSetsPerPrefab == r.pooled, $"{r.level}: pooled sets per prefab {r.pooled}");
            }
        }
        finally { LevelBudgets.Current = GraphicsLevel.High; }
    }

    [Test]
    static void P16_Setup_TurnsOnTemporalGaussSeidel_Once()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
        T.Check(((DynamicsManagerAsset)Sim.DynamicsManager).SolverType == 1, "Project Settings > Physics > Solver Type is Temporal Gauss-Seidel");
        T.Check(Sim.Logs.Count(l => l.Contains("Temporal Gauss-Seidel")) == 1, "the change is logged once");

        Sim.Logs.Clear();
        T.Check(!PhysicsProjectSettings.EnsureTemporalGaussSeidel(), "a second run changes nothing");
        RageRoomSetup.SetupProject(false);
        T.Check(!Sim.Logs.Any(l => l.Contains("Gauss-Seidel")), "and logs nothing");

        // A Unity version without the property: one warning, no error, and the rest of the setup still runs.
        Sim.Reset();
        FakeProject.Reset();
        Sim.DynamicsManager = new UnityEngine.Object { name = "PhysicsManager" };
        RageRoomSetup.SetupProject(false);
        T.Check(Sim.Warnings.Count(w => w.Contains("Solver Type")) == 1, "one warning names the setting to change by hand");
        T.Check(Sim.Errors.Count == 0, "no error");
        T.Check(AssetDatabase.LoadAssetAtPath<FeelProfile>(DefaultContent.FeelProfilePath) != null, "setup carried on after the warning");
    }

    // ---- Per-pair friction, wet patches, drag and rolling at runtime (Task 1.5) ----

    /// <summary>A body set up the way a prefab arrives: fields first, then Awake and OnEnable.</summary>
    static RealBody MakeBody(string name, RealMaterial material, Vector3 size, Vector3 at, Action<RealBody> configure = null, float mass = 1f)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = at;
        go.AddComponent<BoxCollider>().size = size;
        Rigidbody rigidbody = go.AddComponent<Rigidbody>();
        rigidbody.mass = mass;
        rigidbody.useGravity = false;
        var body = go.AddComponent<RealBody>();
        body.material = material;
        configure?.Invoke(body);
        go.SetActive(true);
        return body;
    }

    static Collider FloorOf() => Sim.FindAll<ImpactSurface>().First(s => s.name.StartsWith("Floor")).GetComponent<Collider>();
    static Collider PlywoodWall() => Sim.FindAll<ImpactSurface>().First(s => s.name.StartsWith("Plywood Wall")).GetComponent<Collider>();

    static void ExpectPair(ModifiableContactPair pair, int i, ContactPair expected, float frictionScale, string what)
    {
        T.Near(pair.GetStaticFriction(i), expected.staticFriction * frictionScale, 1e-5f, what + ": static friction");
        T.Near(pair.GetDynamicFriction(i), expected.dynamicFriction * frictionScale, 1e-5f, what + ": sliding friction");
        T.Near(pair.GetBounciness(i), expected.bounce, 1e-5f, what + ": bounce");
    }

    /// <summary>One physics step, checked to be exactly one.</summary>
    static void OneFixedStep()
    {
        int before = Sim.FixedSteps;
        Sim.Step(Sim.FixedDeltaTime);
        T.Check(Sim.FixedSteps == before + 1, "exactly one physics step ran");
    }

    [Test]
    static void P17_PairFriction_GlassBottleOnConcrete()
    {
        Room.Build();
        WetPatches.Clear();
        RealBody bottle = MakeBody("Wine Bottle", RealMaterial.Glass, new Vector3(0.08f, 0.3f, 0.08f), new Vector3(0f, 0.15f, 1f), mass: 0.5f);
        Collider glass = bottle.GetComponent<Collider>(), floor = FloorOf();
        T.Check(PairFriction.TryGetMaterial(glass.GetInstanceID(), out RealMaterial g) && g == RealMaterial.Glass, "the bottle's collider is registered as glass");
        T.Check(PairFriction.TryGetMaterial(floor.GetInstanceID(), out RealMaterial c) && c == RealMaterial.Concrete, "the floor is registered as concrete");

        ModifiableContactPair pair = Sim.RaiseContactModify(glass, floor, false, new Vector3(0.03f, 0f, 1f), new Vector3(-0.03f, 0f, 1f));
        ContactPair expected = MaterialTable.Pair(RealMaterial.Glass, RealMaterial.Concrete);
        for (int i = 0; i < pair.contactCount; i++) ExpectPair(pair, i, expected, 1f, $"contact {i}");

        // the same pair the other way round
        pair = Sim.RaiseContactModify(floor, glass, false, new Vector3(0f, 0f, 1f));
        ExpectPair(pair, 0, expected, 1f, "floor-first pair");
    }

    [Test]
    static void P23_ThePlayersBody_HasNoContactsThatCanShove()
    {
        Room.Build();
        RealBody bottle = MakeBody("Wine Bottle", RealMaterial.Glass, new Vector3(0.08f, 0.3f, 0.08f), new Vector3(0f, 0.15f, 1f), mass: 0.5f);
        var capsule = new GameObject("Person").AddComponent<CharacterController>();
        PairFriction.Person(capsule);
        T.Check(capsule.hasModifiableContacts, "PhysX is asked for the capsule's contacts");
        ModifiableContactPair pair = Sim.RaiseContactModify(bottle.GetComponent<Collider>(), capsule, false, new Vector3(0.03f, 0f, 1f), new Vector3(-0.03f, 0f, 1f));
        T.Check(Ignored(pair, 0) && Ignored(pair, 1), "both contacts with the person are dropped");
        pair = Sim.RaiseContactModify(bottle.GetComponent<Collider>(), FloorOf(), false, new Vector3(0f, 0f, 1f));
        T.Check(!Ignored(pair, 0), "nothing else is");
    }

    static bool Ignored(ModifiableContactPair pair, int i)
        => (bool)typeof(ModifiableContactPair).GetMethod("IsIgnored", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(pair, new object[] { i });

    [Test]
    static void P24_ResetRoom_HoldsAStackStillAgain()
    {
        Room.Build();
        var glass = new GameObject("Coupe");
        glass.AddComponent<BoxCollider>();
        Rigidbody body = glass.AddComponent<Rigidbody>();
        glass.AddComponent<StackHold>().stack = 7;
        Sim.Run(0.1f);
        T.Check(body.isKinematic, "held when the room loads");
        StackHold.ReleaseStack(7);
        T.Check(!body.isKinematic, "disturbed, it goes");
        RoomReset.Run();
        T.Check(body.isKinematic, "held again after Reset room");
        StackHold.ReleaseStack(7);
        T.Check(!body.isKinematic, "and can be disturbed again");
    }

    [Test]
    static void P18_PairFriction_LeavesOthersAlone_FallsBackWhenOff_CoversFastContacts()
    {
        Room.Build();
        WetPatches.Clear();
        RealBody bottle = MakeBody("Wine Bottle", RealMaterial.Glass, new Vector3(0.08f, 0.3f, 0.08f), new Vector3(0f, 0.15f, 1f), mass: 0.5f);
        Collider glass = bottle.GetComponent<Collider>(), floor = FloorOf(), wall = PlywoodWall();

        // Two colliders nobody registered: PhysX's own values stand, even when the event fires for them.
        var boxA = new GameObject("Plain Box A"); Collider a = boxA.AddComponent<BoxCollider>(); boxA.AddComponent<Rigidbody>();
        var boxB = new GameObject("Plain Box B"); Collider b = boxB.AddComponent<BoxCollider>(); boxB.AddComponent<Rigidbody>();
        a.hasModifiableContacts = true;
        ModifiableContactPair plain = Sim.RaiseContactModify(a, b, false, Vector3.zero);
        T.Near(plain.GetStaticFriction(0), 0.6f, 1e-6f, "unregistered pair keeps PhysX's static friction");
        T.Near(plain.GetDynamicFriction(0), 0.6f, 1e-6f, "and sliding friction");
        T.Near(plain.GetBounciness(0), 0f, 1e-6f, "and bounce");

        // Glass against an unregistered body: nothing is invented for the unknown side.
        ModifiableContactPair mixed = Sim.RaiseContactModify(glass, b, false, Vector3.zero);
        PhysicsMaterial glassMaterial = MaterialTable.PhysicsMaterialFor(RealMaterial.Glass);
        T.Near(mixed.GetStaticFriction(0), (glassMaterial.staticFriction + 0.6f) * 0.5f, 1e-5f, "glass against an unknown body keeps PhysX's averaged friction");
        T.Near(mixed.GetBounciness(0), 0f, 1e-6f, "and PhysX's bounce");

        // Only registered dynamic colliders ask PhysX for contact modification.
        T.Check(glass.hasModifiableContacts, "the bottle's collider has modifiable contacts");
        T.Check(!floor.hasModifiableContacts && !wall.hasModifiableContacts, "static scenery doesn't");
        T.Check(!b.hasModifiableContacts, "an unregistered body doesn't");

        // PhysX raises the event on worker threads, where Unity's API is off limits: the stand-in enforces that too.
        Action<PhysicsScene, Unity.Collections.NativeArray<ModifiableContactPair>> careless = (scene, pairs) => glass.GetInstanceID();
        Physics.ContactModifyEvent += careless;
        try
        {
            bool threw = false;
            try { Sim.RaiseContactModify(glass, floor, false, Vector3.zero); }
            catch (UnityException) { threw = true; }
            T.Check(threw, "a contact handler that calls GetInstanceID fails, as it would off the main thread on a device");
        }
        finally { Physics.ContactModifyEvent -= careless; }

        // Fast contacts (continuous collision) get the pair values too.
        ModifiableContactPair fast = Sim.RaiseContactModify(glass, floor, true, new Vector3(0f, 0f, 1f));
        ExpectPair(fast, 0, MaterialTable.Pair(RealMaterial.Glass, RealMaterial.Concrete), 1f, "CCD contact");

        // The runtime material is the fallback: the material's own values against concrete.
        ContactPair onConcrete = MaterialTable.Pair(RealMaterial.Glass, RealMaterial.Concrete);
        T.Check(glass.sharedMaterial == glassMaterial, "the bottle's collider carries the glass physics material");
        T.Check(MaterialTable.PhysicsMaterialFor(RealMaterial.Glass) == glassMaterial, "the runtime material is made once and reused");
        T.Near(glassMaterial.staticFriction, onConcrete.staticFriction, 1e-6f, "glass material: static friction on concrete");
        T.Near(glassMaterial.dynamicFriction, onConcrete.dynamicFriction, 1e-6f, "glass material: sliding friction on concrete");
        T.Near(glassMaterial.bounciness, onConcrete.bounce, 1e-6f, "glass material: bounce on concrete");
        T.Check(glassMaterial.frictionCombine == PhysicsMaterialCombine.Average && glassMaterial.bounceCombine == PhysicsMaterialCombine.Minimum,
            "friction combines by average, bounce by minimum");
        T.Near(MaterialTable.PhysicsMaterialFor(RealMaterial.Concrete).bounciness, MaterialTable.Pair(RealMaterial.Concrete, RealMaterial.Concrete).bounce, 1e-6f,
            "a concrete chunk bounces like concrete on concrete, not with the 1.0 table identity");

        // Switched off: contacts keep PhysX's values, and against plain scenery those are still the per-material ones.
        PairFriction.Enabled = false;
        try
        {
            T.Check(!glass.hasModifiableContacts, "switched off, PhysX stops asking for contact modification (it costs CPU)");
            ModifiableContactPair onWall = Sim.RaiseContactModify(glass, wall, false, Vector3.zero);
            ExpectPair(onWall, 0, onConcrete, 1f, "glass on a plain surface with contact modification off");
            glass.hasModifiableContacts = true; // something else asked for the event: it still changes nothing
            ModifiableContactPair onFloor = Sim.RaiseContactModify(glass, floor, false, Vector3.zero);
            T.Near(onFloor.GetBounciness(0), Mathf.Min(glassMaterial.bounciness, floor.sharedMaterial.bounciness), 1e-6f, "switched off, nothing is changed");
            T.Check(Sim.FindAll<RealBody>().All(r => r.GetComponentsInChildren<Collider>().All(col => col.sharedMaterial == MaterialTable.PhysicsMaterialFor(r.material))),
                "every real body's colliders still carry their material");
        }
        finally { PairFriction.Enabled = true; }
        T.Check(glass.hasModifiableContacts, "switched back on, the bottle asks again");
    }

    [Test]
    static void P19_WetPatch_LowersFriction_AndGrows()
    {
        Room.Build();
        WetPatches.Clear();
        RealBody bottle = MakeBody("Wine Bottle", RealMaterial.Glass, new Vector3(0.08f, 0.3f, 0.08f), new Vector3(1f, 0.15f, 1f), mass: 0.5f);
        Collider glass = bottle.GetComponent<Collider>(), floor = FloorOf();
        ContactPair dry = MaterialTable.Pair(RealMaterial.Glass, RealMaterial.Concrete);
        Vector3 inside = new Vector3(1.2f, 0f, 1f), outside = new Vector3(2f, 0f, 1f);

        int puddle = WetPatches.Add(new Vector3(1f, 0f, 1f), 0.5f);
        ModifiableContactPair pair = Sim.RaiseContactModify(glass, floor, false, inside, outside);
        ExpectPair(pair, 0, dry, WetPatches.WetScale, "inside the puddle");
        ExpectPair(pair, 1, dry, 1f, "outside the puddle");
        T.Near(WetPatches.WetScale, 0.35f, 1e-6f, "wet friction is 0.35 of dry");

        WetPatches.SetRadius(puddle, 1.2f);
        pair = Sim.RaiseContactModify(glass, floor, false, inside, outside);
        ExpectPair(pair, 1, dry, WetPatches.WetScale, "the grown puddle reaches the second point");

        T.Near(WetPatches.FrictionScale(new Vector3(1f, 0.75f, 1f)), 1f, 1e-6f, "a puddle on the floor doesn't wet a table top above it");
        WetPatches.Clear();
        T.Near(WetPatches.FrictionScale(inside), 1f, 1e-6f, "cleared: dry again");
    }

    [Test]
    static void P20_Drag_And_Rolling_AppliedEachStep()
    {
        Room.Build();
        RealBody stone = MakeBody("Stone", RealMaterial.Sandstone, Vector3.one * 0.1f, new Vector3(0f, 1f, 0f), mass: 0.4f);
        RealBody pillow = MakeBody("Pillow", RealMaterial.Cardboard, new Vector3(0.5f, 0.15f, 0.4f), new Vector3(1f, 1f, 0f),
            b => { b.dragCoefficient = 1.05f; b.dragArea = 0.2f; }, mass: 0.5f);
        var damped = MakeBody("Damped", RealMaterial.Oak, Vector3.one * 0.2f, new Vector3(2f, 1f, 0f), b => b.GetComponent<Rigidbody>().linearDamping = 0.5f);
        T.Check(Sim.FindAll<RealBody>().All(r => r.Body.linearDamping == 0f), "every real body has zero linear damping: air drag comes from RealForces");
        T.Check(damped.Body.linearDamping == 0f, "even one that was set up with damping");

        var v = new Vector3(5f, 0f, 0f);
        stone.Body.linearVelocity = v; pillow.Body.linearVelocity = v;
        OneFixedStep();
        T.Near((stone.Body.linearVelocity - v).magnitude, 0f, 1e-6f, "a stone (no drag area) feels no drag");
        Vector3 expected = v + RealForces.QuadraticDrag(v, 1.05f, 0.2f) * (Sim.FixedDeltaTime / 0.5f);
        T.Near((pillow.Body.linearVelocity - expected).magnitude, 0f, 1e-5f, "a pillow slows by quadratic drag");
        T.Check(pillow.Body.linearVelocity.x < v.x, "it does slow down");

        // Rolling resistance: only in a step that had a rolling contact.
        RealBody ball = MakeBody("Bowling Ball", RealMaterial.BowlingResin, Vector3.one * 0.218f, new Vector3(-1f, 0.109f, 0f),
            b => { b.rolls = true; b.rollRadius = 0.109f; }, mass: 6.4f);
        var spin = new Vector3(0f, 0f, -20f);
        ball.Body.angularVelocity = spin;
        OneFixedStep();
        T.Near((ball.Body.angularVelocity - spin).magnitude, 0f, 1e-6f, "no rolling contact: the spin is untouched");

        float normalForce = 6.4f * 9.81f;
        RealWorldPhysics.Instance.ReportRollingContact(ball, Vector3.up, normalForce, RealMaterial.Oak);
        OneFixedStep();
        float crr = MaterialTable.Pair(RealMaterial.BowlingResin, RealMaterial.Oak).rollingResistance;
        float slowed = crr * normalForce * 0.109f * Sim.FixedDeltaTime / ball.Body.inertiaTensor.z;
        T.Near(ball.Body.angularVelocity.z, spin.z + slowed, 1e-5f, "a rolling contact slows the roll by C_rr·N·r");
        Vector3 after = ball.Body.angularVelocity;
        OneFixedStep();
        T.Near((ball.Body.angularVelocity - after).magnitude, 0f, 1e-6f, "the report lasts one step only");

        // The same through the physics engine's own callback: normal force from the contact impulse.
        ball.Body.angularVelocity = spin;
        FakePhysics.SendCollisionStay(ball.GetComponent<Collider>(), FloorOf(), new Vector3(-1f, 0f, 0f), Vector3.up, Vector3.zero,
            Vector3.up * (normalForce * Sim.FixedDeltaTime));
        OneFixedStep();
        float crrFloor = MaterialTable.Pair(RealMaterial.BowlingResin, RealMaterial.Concrete).rollingResistance;
        float slowedOnFloor = crrFloor * normalForce * 0.109f * Sim.FixedDeltaTime / ball.Body.inertiaTensor.z;
        T.Near(ball.Body.angularVelocity.z, spin.z + slowedOnFloor, 1e-5f, "OnCollisionStay reports the floor contact with N = impulse / step");

        // A sleeping or kinematic body is left alone (a push would wake it).
        pillow.Body.linearVelocity = v;
        pillow.Body.Sleep();
        OneFixedStep();
        T.Check(pillow.Body.IsSleeping(), "a sleeping pillow isn't woken by its own drag");
    }

    [Test]
    static void P21_StartAsleep_MassProperties_Accuracy_AndFlutter()
    {
        Room.Build();
        RealBody plate = MakeBody("Stacked Plate", RealMaterial.Porcelain, new Vector3(0.27f, 0.02f, 0.27f), new Vector3(0f, 1f, 0f),
            b => { b.startAsleep = true; b.bodyClass = BodyClass.Stacked; });
        Sim.Step(); // Start
        T.Check(plate.Body.IsSleeping(), "a body that starts asleep is asleep after Start");
        T.Check(plate.Body.solverIterations == 12 && plate.Body.solverVelocityIterations == 4, "its body class's solver iterations are applied at runtime");
        T.Near(plate.GetComponent<Collider>().contactOffset, 0.005f, 1e-6f, "a 27 cm plate gets the 5 mm contact offset at runtime");
        T.Near(plate.Body.maxAngularVelocity, 100f, 1e-4f, "and the 100 rad/s spin cap");

        MassProperties props = MassProperties.FromMesh(Shapes.Box(new Vector3(0.1f, 0.2f, 0.3f)).vertices, Shapes.Box(new Vector3(0.1f, 0.2f, 0.3f)).triangles, 750f);
        props.centerOfMass = new Vector3(0.01f, 0.02f, 0.03f);
        RealBody block = MakeBody("Oak Block", RealMaterial.Oak, new Vector3(0.1f, 0.2f, 0.3f), new Vector3(1f, 1f, 0f), b => b.massProperties = props, mass: 99f);
        T.Near(block.Body.mass, props.mass, 1e-6f, "mass from the mass properties");
        T.Near((block.Body.centerOfMass - props.centerOfMass).magnitude, 0f, 1e-6f, "centre of mass");
        T.Near((block.Body.inertiaTensor - props.inertiaTensor).magnitude, 0f, 1e-9f, "inertia");
        T.Check(Quaternion.Angle(block.Body.inertiaTensorRotation, props.inertiaTensorRotation) < 1e-3f, "inertia rotation");

        // A fluttering sheet carries its air: added mass and inertia ride on the body, gravity only on the sheet.
        const float chord = 0.21f, span = 0.297f, m = 0.005f;
        RealBody sheet = MakeBody("A4 Sheet", RealMaterial.Paper, new Vector3(chord, 0.0001f, span), new Vector3(-1f, 1f, 0f),
            b => { b.flutters = true; b.plateChord = chord; b.dragArea = chord * span; b.massProperties = default; }, mass: m);
        float added = RealForces.PlateAddedMass(chord, span);
        T.Near(sheet.Body.mass, m + added, 1e-7f, "the sheet's body carries the 12 g of air it pushes");
        T.Near(sheet.Body.maxAngularVelocity, RealForces.PlateMaxSpin, 1e-5f, "a sheet's spin is capped at 12 rad/s");
        sheet.Body.useGravity = true;
        sheet.Body.linearVelocity = Vector3.zero;
        OneFixedStep();
        float lift = added * 9.81f * Sim.FixedDeltaTime / (m + added);
        T.Near(sheet.Body.linearVelocity.y, lift, 1e-6f, "at rest, the only push is back against gravity on the carried air");
    }

    [Test]
    static void P22_FabricFoamSandAndCandy_ComeAfterElectronics_WithTheirRows()
    {
        // every 4.0 value keeps its number (prefabs store it)
        T.Check((int)RealMaterial.Concrete == 0 && (int)RealMaterial.Leather == 27 && (int)RealMaterial.Electronics == 28, "the 4.0 materials keep their numbers");
        T.Check((int)RealMaterial.Fabric == 29 && (int)RealMaterial.Foam == 30 && (int)RealMaterial.Sand == 31 && (int)RealMaterial.Candy == 32, "the four new ones follow Electronics, in order");
        var rows = new (RealMaterial m, float density, float bounce, float us, float ud, float roll)[]
        {
            (RealMaterial.Fabric, 1500f, 0.05f, 0.6f, 0.5f, 0.05f),
            (RealMaterial.Foam, 35f, 0.3f, 0.8f, 0.7f, 0.05f),
            (RealMaterial.Sand, 1600f, 0.05f, 0.7f, 0.6f, 0.1f),
            (RealMaterial.Candy, 1500f, 0.3f, 0.4f, 0.3f, 0.01f),
        };
        foreach (var r in rows)
        {
            T.Near(MaterialTable.Density(r.m), r.density, 1e-3f, $"{r.m}: density {r.density} kg/m³");
            T.Near(MaterialTable.BounceOnConcrete(r.m), r.bounce, 1e-6f, $"{r.m}: bounce {r.bounce}");
            foreach (var (other, us, ud, bounce, roll) in new[] { (RealMaterial.Concrete, 0.70f, 0.60f, 1.00f, 0.002f), (RealMaterial.Oak, 0.62f, 0.48f, 0.40f, 0.005f) })
            {
                ContactPair pair = MaterialTable.Pair(r.m, other);
                T.Near(pair.staticFriction, Mathf.Sqrt(r.us * us), 1e-5f, $"{r.m}–{other}: static friction √(μa·μb)");
                T.Near(pair.dynamicFriction, Mathf.Sqrt(r.ud * ud), 1e-5f, $"{r.m}–{other}: sliding friction √(μa·μb)");
                T.Near(pair.bounce, Mathf.Min(r.bounce, bounce), 1e-6f, $"{r.m}–{other}: bounce, the lower of the two");
                T.Near(pair.rollingResistance, Mathf.Max(r.roll, roll), 1e-6f, $"{r.m}–{other}: rolling, the higher of the two");
            }
        }
        T.Check(MaterialTable.Hardness(RealMaterial.Fabric) <= 0.15f && MaterialTable.Hardness(RealMaterial.Foam) <= 0.1f,
            "cloth and foam strike softly (not the 0.7 default)");
    }
}
