using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The piñata and its candy (Part 2, Milestone 5).</summary>
static class U_Pinata
{
    const string Manifest = "Assets/Models/Modelled/pinata/pinata.model.json";
    static readonly Vector3 Hook = new Vector3(-3f, 2.2f, -1.5f);

    static HangingRope HangPinata(Vector3 hook)
    {
        T.Check(ItemBuilder.TryLoad(Manifest, out ModelManifest m, out string error), $"its manifest reads ({error})");
        GameObject prefab = SoftBuilder.EnsureHanging(m, out _, out string problem);
        T.Check(prefab != null && problem == null, $"pinata: SoftBuilder hangs it ({problem})");
        HangingRope proto = prefab.GetComponent<HangingRope>();
        GameObject item = Object.Instantiate(prefab);
        item.transform.position = hook + Vector3.down * proto.length - proto.loadHangPoint;
        return item.GetComponent<HangingRope>();
    }

    [Test]
    static void U01_ThePinata_WeighsTwoPointThreeKilos_AndIsPapierMache()
    {
        Room.Build();
        HangingRope rope = HangPinata(Hook);
        Sim.Step();
        Breakable b = rope.GetComponent<Breakable>();
        T.Check(b != null && b.Solver != null, "it has a glue graph");
        T.Note($"mass {rope.load.mass:F2} length {rope.length:F2} bonds {b.Solver.Graph.bonds.Length} pieces {b.Solver.Graph.pieces.Length} profile {b.profile.name} rest {b.profile.restitution} thr {b.profile.damageThreshold} int {b.profile.integrity} bond {b.profile.bondStrength}");
        T.Check(rope.GetComponent<Pinata>() != null, "it is a Pinata");
        T.Check(Mathf.Abs(rope.load.mass - 2.3f) < 0.05f, $"it weighs 2.3 kg shell + candy ({rope.load.mass:F2})");
        PhysicsMaterial pm = rope.GetComponentInChildren<Collider>().sharedMaterial;
        T.Check(pm != null && Mathf.Abs(pm.bounciness - 0.2f) < 0.01f, $"bounce 0.2 ({(pm != null ? pm.bounciness : -1f)})");
        T.Check(b.profile != null && b.profile == DefaultContent.Profile("PapierMache") && Mathf.Abs(b.profile.restitution - 0.2f) < 0.01f, $"papier-mâché preset ({(b.profile != null ? b.profile.name : "none")})");
    }

    /// <summary>The room, a piñata hung from the hook, the pool's four kinds; steps once so Start has run.</summary>
    static HangingRope Begin(float length = -1f)
    {
        X_Calibration.ForgetPrefabs();
        Room.Build();
        HangingRope rope = HangPinata(Hook);
        Sim.Step();
        return rope;
    }

    static Vector3 Around(Breakable b, int seed, out Vector3 dir)
    {
        var rng = new System.Random(seed);
        Bounds box = b.GetComponentsInChildren<Collider>().Select(c => c.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
        float angle = (float)(rng.NextDouble() * Mathf.PI * 2f);
        dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)); // a level swing, as a bat comes in
        Vector3 through = box.center + new Vector3((float)(rng.NextDouble() - 0.5) * 0.2f, (float)(rng.NextDouble() - 0.5) * 0.2f, (float)(rng.NextDouble() - 0.5) * 0.2f);
        return X_Calibration.Facing(b, through, dir);
    }

    /// <summary>The stand-in has no rigid-body solver, so loose sweets are flown down to the floor here, a frame at a time.</summary>
    static void Settle(float seconds)
    {
        for (float t = 0f; t < seconds; t += 1f / 60f)
        {
            foreach (CandyPiece c in Sim.FindAll<CandyPiece>())
                if (c.IsOut && !c.IsFrozen && c.gameObject.activeInHierarchy) Z_Soft.Fly(c.Body, 0.02f);
            Sim.Step();
        }
    }

    [Test]
    static void U02_FullBatSwings_OpenThePinataAfterFourToEight_AndEarlierOnesOnlyCrackIt()
    {
        var counts = new System.Collections.Generic.List<int>();
        var cracked = new System.Collections.Generic.List<int>();
        for (int seed = 1; seed <= 5; seed++)
        {
            HangingRope rope = Begin();
            Breakable b = rope.GetComponent<Breakable>();
            Pinata pinata = rope.GetComponent<Pinata>();
            int n = 0;
            Vector3 rest = rope.load.position;
            Vector3 at = Around(b, seed, out Vector3 dir); // the seeded point, struck again and again
            while (!pinata.IsOpen && n < 12)
            {
                X_Calibration.Swing(X_Calibration.Bat, b, at, dir);
                rope.load.linearVelocity = Vector3.zero; // it swings back to rest before the next swing (the stand-in has no rope to do it)
                rope.load.angularVelocity = Vector3.zero;
                rope.load.position = rest;
                n++;
                Sim.Run(0.1f);
                if (!pinata.IsOpen) T.Check(b.Solver.GroupCount >= 1, $"seed {seed} swing {n}: still hangs");
            }
            T.Note($"seed {seed}: opened after {n} swings ({b.Solver.BrokenBonds} bonds broken)");
            counts.Add(pinata.IsOpen ? n : 99);
            cracked.Add(b.Solver.BrokenBonds);
        }
        string all = string.Join(", ", counts);
        T.Check(counts.All(n => n >= 4 && n <= 8), $"each of the five opens after 4 to 8 swings ({all})");
        T.Check(cracked.All(c => c > 0), $"and the earlier swings cracked it ({string.Join(", ", cracked)} bonds)");
    }

    [Test]
    static void U03_OneKatanaEdgeHit_OpensItAtOnce()
    {
        HangingRope rope = Begin();
        Breakable b = rope.GetComponent<Breakable>();
        Pinata pinata = rope.GetComponent<Pinata>();
        int opened = 0;
        pinata.Opened += () => opened++;
        Vector3 at = Around(b, 7, out Vector3 dir);
        MeleeHit hit = X_Calibration.Swing(X_Calibration.Katana, b, at, dir, Vector3.up);
        T.Check(hit.cut || hit.chopped, $"the edge goes in (cut {hit.cut}, chopped {hit.chopped})");
        T.Check(pinata.IsOpen && opened == 1, $"it is open after one hit ({opened})");
    }

    [Test]
    static void U04_AStoneAtTwentyMetresASecond_DoesNotOpenIt()
    {
        HangingRope rope = Begin();
        Breakable b = rope.GetComponent<Breakable>();
        Pinata pinata = rope.GetComponent<Pinata>();
        Vector3 at = Around(b, 3, out Vector3 dir);
        X_Calibration.Throw(b, "stone_b", 20f, at, dir, 0.4f);
        Sim.Run(0.3f);
        T.Check(!pinata.IsOpen, $"a stone does not open it ({b.Solver.BrokenBonds} bonds broken)");
    }

    [Test]
    static void U05_OpeningLetsOutExactlyTheBudgetsCandy_OnceAtEveryLevel()
    {
        try
        {
            foreach (GraphicsLevel level in new[] { GraphicsLevel.Low, GraphicsLevel.Medium, GraphicsLevel.High, GraphicsLevel.Ultra })
            {
                LevelBudgets.Current = level;
                HangingRope rope = Begin();
                Pinata pinata = rope.GetComponent<Pinata>();
                T.Check(CandyPool.Existing != null && CandyPool.Existing.Capacity == LevelBudgets.Candy, $"{level}: {LevelBudgets.Candy} sweets made ahead");
                float mass = rope.load.mass;
                T.Check(Mathf.Abs(mass - 2.3f) < 0.05f, $"{level}: it weighs {mass:F2} kg full");
                pinata.Open(rope.load.worldCenterOfMass);
                T.Check(pinata.IsOpen && pinata.CandyReleased == LevelBudgets.Candy, $"{level}: it lets out {pinata.CandyReleased} of {LevelBudgets.Candy}");
                int out1 = Sim.FindAll<CandyPiece>().Count(c => c.IsOut && c.gameObject.activeInHierarchy);
                T.Check(out1 == LevelBudgets.Candy, $"{level}: {out1} sweets are in the room");
                T.Check(Mathf.Abs(rope.load.mass - 0.8f) < 0.01f, $"{level}: the shell weighs {rope.load.mass:F2} kg after");
                // each kind has its share
                var kinds = Sim.FindAll<CandyPiece>().Where(c => c.IsOut).GroupBy(c => c.name).Select(g => g.Count()).ToList();
                T.Check(kinds.Count == 4 && kinds.Max() - kinds.Min() <= 1, $"{level}: four kinds in equal shares ({string.Join("/", kinds)})");
                int again = CandyPool.Existing.Release(rope.load.worldCenterOfMass, Vector3.zero, new Bounds(rope.load.worldCenterOfMass, Vector3.one * 0.3f));
                pinata.Open(rope.load.worldCenterOfMass);
                Breakable b = rope.GetComponent<Breakable>();
                X_Calibration.Swing(X_Calibration.Bat, b, Around(b, 5, out Vector3 dir), dir);
                T.Check(again == 0 && CandyPool.Existing.Released == LevelBudgets.Candy, $"{level}: hitting the open piñata releases none ({again}, {CandyPool.Existing.Released})");
            }
        }
        finally { LevelBudgets.Current = GraphicsLevel.High; }
    }

    [Test]
    static void U06_After4Seconds_TheCandyIsFrozen_NotAwake_AndABatWakesOne()
    {
        HangingRope rope = Begin();
        Pinata pinata = rope.GetComponent<Pinata>();
        pinata.Open(rope.load.worldCenterOfMass);
        CandyPool pool = CandyPool.Existing;
        Settle(4f);
        CandyPiece[] candy = Sim.FindAll<CandyPiece>().Where(c => c.IsOut).ToArray();
        int frozen = candy.Count(c => c.IsFrozen && c.Body.isKinematic);
        T.Check(frozen == candy.Length, $"all {candy.Length} have landed and frozen ({frozen}); awake {pool.AwakeCount}");
        T.Check(pool.AwakeCount == 0 && pool.FrozenCount == candy.Length, $"frozen sweets are not awake bodies ({pool.AwakeCount} awake, {pool.FrozenCount} frozen)");
        CandyPiece one = candy[0];
        MeleeWeapon bat = Z_Soft.Tool("bat", blade: false, radius: 0.035f);
        bat.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
        Vector3 at = one.transform.position;
        bat.transform.position = at - Vector3.right * 0.6f - bat.strikePoints[1].position + bat.transform.position;
        bat.BeginStrike();
        for (int i = 0; i < 40 && one.IsFrozen; i++)
        {
            bat.transform.position += Vector3.right * (10f / 60f);
            bat.Sweep(1f / 60f, out _);
            Sim.Step();
        }
        T.Check(!one.IsFrozen && !one.Body.isKinematic, "a bat strike on a frozen sweet wakes it");
        T.Check(pool.AwakeCount >= 1 && pool.AwakeCount + pool.FrozenCount == candy.Length, $"it counts as awake now ({pool.AwakeCount} awake, {pool.FrozenCount} frozen)");
    }

    [Test]
    static void U07_TheExtinguisherFromOneMetre_MovesTheFrozenCandy()
    {
        HangingRope rope = Begin();
        Pinata pinata = rope.GetComponent<Pinata>();
        pinata.Open(rope.load.worldCenterOfMass);
        Settle(4f);
        CandyPiece[] candy = Sim.FindAll<CandyPiece>().Where(c => c.IsOut).ToArray();
        T.Check(candy.All(c => c.IsFrozen), "all frozen first");
        CandyPiece one = candy[0];
        Vector3 before = one.transform.position;
        Room.Equip("korean_fire_extinguisher_01");
        T.Check(Sim.FindAll<Extinguisher>().Count() == 1, "the room has an extinguisher");
        Room.StandAndAim(before, 1f);
        FakeInput.Press(UnityEngine.InputSystem.Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(0.6f);
        FakeInput.Release(UnityEngine.InputSystem.Mouse.current.leftButton);
        Sim.Step();
        T.Check(!one.IsFrozen, "the spray thawed it");
        T.Check(one.Body.linearVelocity.magnitude > 0.1f, $"and pushed it ({one.Body.linearVelocity.magnitude:F2} m/s)");
    }

    [Test]
    static void U08_CuttingTheRope_DropsItOnTheTable_AndItOpensOrRestsWhole()
    {
        HangingRope rope = Begin();
        Breakable b = rope.GetComponent<Breakable>();
        Pinata pinata = rope.GetComponent<Pinata>();
        T.Check(rope.cuttable, "it hangs from a cuttable rope");
        Vector3 hook = Hook;
        MeleeWeapon katana = Z_Soft.Tool("katana", blade: true);
        Sim.Run(0.3f);
        Vector3 from = rope.load.worldCenterOfMass;
        // across the rope, between the hook and the piñata
        Z_Soft.SweepX(katana, hook.y - 0.25f, hook.z, 15f, hook.x - 0.5f, hook.x + 0.5f, along: 0.4f);
        Sim.Run(0.2f);
        T.Check(rope.IsReleased, "the rope is cut");
        Collider floor = Sim.Find("Floor (concrete)").GetComponent<Collider>();
        float drop = rope.load.GetComponentInChildren<Collider>().bounds.min.y - floor.bounds.max.y;
        T.Check(drop >= 0.5f, $"it falls {drop:F2} m (stand-in: no solver)");
        FakePhysics.Drop(rope.load, floor, drop);
        Sim.Run(0.2f);
        T.Check(pinata.IsOpen || !b.IsBroken, $"it opened ({pinata.IsOpen}) or rests whole ({b.Solver.BrokenBonds} bonds broken)");
    }
}
