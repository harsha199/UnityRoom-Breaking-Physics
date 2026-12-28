using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

// The Wooden Room's new objects: parts that roll and flutter by themselves, the room's one pool of paper, machines whose
// wheels turn by tooth count, things on wheels, and the file the objects stand in.
static class AZ_Objects
{
    static DebrisManager Debris => Sim.FindAll<DebrisManager>().Single();

    // ---------------------------------------------------------------- a small machine made of boxes

    // Pieces: a heavy oak plate, four brass wheels on it, and a sheet of paper.
    const int Plate = 0, Crank = 1, Big = 2, Small = 3, Last = 4, Sheet = 5;
    static readonly Vector3 PlateSize = new Vector3(0.30f, 0.20f, 0.02f), WheelSize = new Vector3(0.06f, 0.06f, 0.008f), SheetSize = new Vector3(0.10f, 0.14f, 0.0005f);
    static readonly Vector3[] Centres =
    {
        Vector3.zero, new Vector3(-0.10f, 0f, -0.024f), new Vector3(-0.10f, 0f, -0.014f), new Vector3(-0.03f, 0f, -0.014f),
        new Vector3(0.04f, 0f, -0.014f), new Vector3(0.10f, 0f, -0.01025f),
    };
    static Vector3 SizeOf(int i) => i == Plate ? PlateSize : i == Sheet ? SheetSize : WheelSize;
    static RealMaterial MaterialOf(int i) => i == Plate ? RealMaterial.Oak : i == Sheet ? RealMaterial.Paper : RealMaterial.Brass;

    static BreakGraph MachineGraph()
    {
        var g = ScriptableObject.CreateInstance<BreakGraph>();
        g.name = "machine_Graph";
        g.material = RealMaterial.Oak;
        g.size = PlateSize;
        g.pieces = new BreakGraph.Piece[Centres.Length];
        float total = 0f;
        for (int i = 0; i < g.pieces.Length; i++)
        {
            Vector3 s = SizeOf(i);
            float volume = s.x * s.y * s.z;
            g.pieces[i] = new BreakGraph.Piece
            {
                name = "machine_piece_" + i.ToString("000"), centroid = Centres[i], volume = volume, material = MaterialOf(i), hasMaterial = i != Plate,
                massFraction = volume * MaterialTable.Density(MaterialOf(i)),
                rollRadius = i >= Big && i <= Last ? 0.03f : 0f,
                dragCoefficient = i == Sheet ? 1.2f : 0f, dragArea = i == Sheet ? s.x * s.y : 0f,
                sheetNormal = i == Sheet ? Vector3.forward : Vector3.zero, sheetChord = i == Sheet ? Vector3.right * s.x : Vector3.zero,
            };
            total += g.pieces[i].massFraction;
        }
        for (int i = 0; i < g.pieces.Length; i++) g.pieces[i].massFraction /= total;
        BreakGraph.Bond Glue(int a, int b) => new BreakGraph.Bond { a = a, b = b, area = 1e-4f, centroid = Centres[b], normal = Vector3.back, betweenChunks = true };
        g.bonds = new[] { Glue(Big, Crank), Glue(Plate, Big), Glue(Plate, Small), Glue(Plate, Last), Glue(Plate, Sheet) };
        return g;
    }

    /// <summary>The machine hanging in the air of a played room, without gravity; its crank drives the wheels: 40, 20 and 10 teeth.</summary>
    static Breakable Machine(float joltSpin = 0f, float roadWheel = 0f, float dustVolume = 0f, bool gears = true)
    {
        Room.Build();
        BreakGraph graph = MachineGraph();
        var root = new GameObject("machine_Fractured");
        var fragments = new Fragment[graph.pieces.Length];
        for (int i = 0; i < fragments.Length; i++)
        {
            var piece = new GameObject(graph.pieces[i].name);
            piece.transform.SetParent(root.transform, false);
            piece.transform.localPosition = Centres[i];
            piece.AddComponent<BoxCollider>().size = SizeOf(i);
            fragments[i] = piece.AddComponent<Fragment>();
            fragments[i].PieceIndex = i;
            fragments[i].LocalMass = Fixtures.Box(SizeOf(i), MaterialTable.Density(MaterialOf(i)));
            fragments[i].VolumeFraction = graph.pieces[i].volume / graph.TotalVolume;
        }
        var set = root.AddComponent<FragmentSet>();
        set.EditorSetup(fragments, PlateSize);
        set.EditorSetGraph(graph);
        if (!AssetDatabase.IsValidFolder("Assets/_Tests")) AssetDatabase.CreateFolder("Assets", "_Tests");
        FragmentSet prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Tests/machine_Fractured.prefab").GetComponent<FragmentSet>();
        UnityEngine.Object.DestroyImmediate(root);

        var go = new GameObject("Machine");
        go.SetActive(false);
        go.transform.SetPositionAndRotation(new Vector3(0f, 1.5f, -3f), Quaternion.Euler(0f, 90f, 0f));
        go.AddComponent<BoxCollider>().size = PlateSize;
        go.AddComponent<MeshRenderer>();
        var body = go.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.mass = Centres.Select((c, i) => { Vector3 s = SizeOf(i); return s.x * s.y * s.z * MaterialTable.Density(MaterialOf(i)); }).Sum();
        var b = go.AddComponent<Breakable>();
        b.profile = Fixtures.Glue(300f, 0.05f, dustVolume: dustVolume);
        b.fracturedPrefab = prefab;
        b.graph = prefab.Graph;
        b.spawnGracePeriod = 0f;
        if (gears)
        {
            var train = go.AddComponent<GearTrain>();
            train.joltSpin = joltSpin;
            train.roadWheelRadius = roadWheel;
            train.slowing = 180f;
            GearTrain.Wheel W(int piece, int teeth, int drivenBy, bool sameShaft)
            {
                var part = new GameObject("part " + piece).transform;
                part.SetParent(go.transform, false);
                part.localPosition = Centres[piece] + new Vector3(0.01f, 0f, 0f); // a mesh needn't sit on its shaft
                part.gameObject.AddComponent<MeshRenderer>();
                return new GearTrain.Wheel { part = part, piece = piece, centre = Centres[piece], axis = Vector3.forward, teeth = teeth, drivenBy = drivenBy, sameShaft = sameShaft };
            }
            train.wheels = new[] { W(Crank, 0, -1, false), W(Big, 40, 0, true), W(Small, 20, 1, false), W(Last, 10, 2, false) };
        }
        go.SetActive(true);
        Sim.Run(0.5f); // the pools fill
        return b;
    }

    /// <summary>One physics step, and what the engine does after it (the stand-in doesn't move bodies): gravity, then a flight along the velocities.</summary>
    internal static void Fly(Rigidbody body)
    {
        float dt = Time.fixedDeltaTime;
        Sim.Step(dt);
        if (body.useGravity) body.linearVelocity += Physics.gravity * dt;
        Vector3 centre = body.position + body.rotation * body.centerOfMass + body.linearVelocity * dt;
        float turn = body.angularVelocity.magnitude * dt;
        if (turn > 0f) body.rotation = body.transform.rotation = Quaternion.AngleAxis(turn * Mathf.Rad2Deg, body.angularVelocity.normalized) * body.rotation;
        body.position = body.transform.position = centre - body.rotation * body.centerOfMass;
    }

    static ImpactInfo Script(Vector3 at) => new ImpactInfo { point = at, normal = Vector3.up, damageImpulse = 5f, peakFactor = 1f, source = ImpactSource.Script };
    static Fragment Piece(Breakable b, int i) => Sim.FindAll<Fragment>().Single(f => f.PieceIndex == i && f.gameObject.activeInHierarchy && f.name.StartsWith("machine"));

    /// <summary>Knocks out only the pieces named, by cutting the glue that holds them.</summary>
    static void KnockOut(Breakable b, params int[] pieces)
    {
        foreach (int p in pieces)
        {
            Vector3 at = b.transform.TransformPoint(Centres[p]);
            for (int k = 0; k < 40 && !(Sim.FindAll<Fragment>().Any(f => f.PieceIndex == p && f.Group != null)); k++)
            {
                b.ApplyImpact(new ImpactInfo { point = at, normal = Vector3.up, damageImpulse = 0.02f * (k + 1), peakFactor = 1f, contactRadius = 0.002f, source = ImpactSource.Tool });
                Sim.Step();
            }
            T.Check(Piece(b, p).Group != null, $"piece {p} came off");
        }
    }

    // ---------------------------------------------------------------- parts that roll and flutter

    const string Json = @"{""version"":1,""name"":""x"",""material"":""Oak"",""size"":{""x"":1,""y"":1,""z"":1},""pieces"":[
      {""name"":""a"",""centroid"":{""x"":0,""y"":0,""z"":0},""volume"":0.001,""chunk"":0,""anchor"":false,""material"":""""},
      {""name"":""b"",""centroid"":{""x"":0,""y"":0.1,""z"":0},""volume"":0.0001,""chunk"":1,""anchor"":false,""material"":""Brass"" ROLL}],
      ""bonds"":[{""a"":0,""b"":1,""area"":0.0001,""centroid"":{""x"":0,""y"":0,""z"":0},""normal"":{""x"":0,""y"":1,""z"":0},""between"":true}]}";

    [Test]
    static void AZ01_APiecesFile_SaysWhetherItRollsOrFlutters_AndOldFilesSayNeither()
    {
        BreakGraph Read(string extra, out string error)
        {
            var g = ScriptableObject.CreateInstance<BreakGraph>();
            return BreakGraphJson.TryRead(Json.Replace("ROLL", extra), g, out error) ? g : null;
        }
        BreakGraph plain = Read("", out string problem);
        T.Check(plain != null && !plain.HasMovingParts && plain.pieces.All(p => !p.MovesByItself), "a file without the new values reads as before: " + problem);
        BreakGraph gear = Read(@", ""rollRadius"": 0.05", out problem);
        T.Check(gear != null && gear.HasMovingParts && gear.pieces[1].Rolls && !gear.pieces[1].Flutters && !gear.pieces[0].MovesByItself, "a gear rolls: " + problem);
        const string sheet = @", ""dragCd"": 1.2, ""dragArea"": 0.02, ""sheetNormal"": {""x"":0,""y"":0,""z"":1}, ""sheetChord"": {""x"":0.1,""y"":0,""z"":0}";
        BreakGraph paper = Read(sheet, out problem);
        T.Check(paper != null && paper.pieces[1].Flutters && !paper.pieces[1].Rolls, "a sheet flutters: " + problem);
        T.Check(Read(@", ""rollRadius"": -1", out problem) == null && problem.Contains("piece 1"), "a radius below 0 is refused: " + problem);
        T.Check(Read(@", ""sheetNormal"": {""x"":0,""y"":0,""z"":1}", out problem) == null && problem.Contains("sheet"), "half a sheet is refused: " + problem);
        T.Check(Read(sheet.Replace(@"""x"":0.1", @"""z"":0.1"), out problem) == null && problem.Contains("chord"), "a chord out of the sheet's face is refused: " + problem);
    }

    [Test]
    static void AZ02_ALooseGearRolls_AndAnOrdinaryPieceIsLeftAsItWas()
    {
        Breakable b = Machine(gears: false);
        T.Check(Debris.PartsCreated == LevelBudgets.MovingParts, $"bodies for moving parts are made while the room loads ({Debris.PartsCreated})");
        T.Check(Debris.GroupsCreated == Debris.GroupPoolSize, "the ordinary pool is as big as it was");
        b.Break(Script(b.transform.position));
        Fragment gear = Piece(b, Big);
        RealBody real = gear.Group.Part;
        T.Check(real != null && real.rolls && real.isActiveAndEnabled && real.GetComponent<RollingContact>() != null, "the gear's body rolls");
        T.Near(real.rollRadius, 0.03f, 1e-6f, "at its own radius");
        T.Check(real.material == RealMaterial.Brass, "as brass");
        T.Near(gear.Group.Body.mass, WheelSize.x * WheelSize.y * WheelSize.z * 8500f, 1e-4f, "at its own weight");
        Fragment crank = Piece(b, Crank);
        T.Check(crank.Group != null && crank.Group.Part == null && crank.Group.GetComponent<RealBody>() == null, "a piece that isn't said to roll gets an ordinary body");
        T.Check(crank.Group.GetComponent<RollingContact>() == null, "which reports no contacts");
        T.Check(Piece(b, Plate).Group == null, "the plate keeps the item's own body");

        // Rolling resistance slows it, and not at once: C_rr·N·r over its moment of inertia.
        Rigidbody body = gear.Group.Body;
        body.useGravity = false;
        body.linearVelocity = Vector3.zero;
        Vector3 axle = gear.transform.forward;
        body.angularVelocity = axle * 20f;
        Sim.Step(Time.fixedDeltaTime);
        float before = Vector3.Dot(body.angularVelocity, axle), weight = body.mass * 9.81f;
        FakePhysics.SendCollisionStay(gear.PieceCollider, Sim.Find("Steel Throwing Wall").GetComponent<Collider>(), gear.transform.position, Vector3.up, Vector3.zero, Vector3.up * weight * Time.fixedDeltaTime);
        Sim.Step(Time.fixedDeltaTime);
        float after = Vector3.Dot(body.angularVelocity, axle);
        T.Check(after < before && after > before * 0.9f, $"touching the ground it loses a little spin: {before:F3} to {after:F3} rad/s");
    }

    [Test]
    static void AZ03_ALooseSheetGlidesDown_AndIsNeverDust()
    {
        float Fall(int piece, out float mass, out RealBody real)
        {
            Breakable b = Machine(gears: false, dustVolume: 1e-5f); // the sheet is 7 cm³: under this material's dust
            b.Break(Script(b.transform.position));
            Fragment f = Piece(b, piece);
            Rigidbody body = f.Group.Body;
            real = f.Group.Part;
            mass = body.mass - (real != null ? real.carriedAir : 0f);
            body.useGravity = true;
            body.position = f.Group.transform.position = new Vector3(0f, 6f, -3f);
            body.rotation = f.Group.transform.rotation = Quaternion.Euler(80f, 0f, 0f); // nearly flat
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            float from = f.Group.transform.position.y, t = 0f;
            while (from - f.Group.transform.position.y < 1.5f && t < 10f) { Fly(body); t += Time.fixedDeltaTime; }
            return t;
        }
        float wheel = Fall(Crank, out _, out RealBody none), sheet = Fall(Sheet, out float grams, out RealBody paper);
        T.Check(none == null && paper != null && paper.flutters && paper.carriedAir > 0f, "the sheet's body flutters");
        T.Near(grams, SheetSize.x * SheetSize.y * SheetSize.z * 800f, 2e-4f, "it keeps its real few grams");
        T.Check(sheet > wheel * 1.6f && sheet < 5f, $"1.5 m down: the brass in {wheel:F2} s, the paper in {sheet:F2} s");
        T.Note($"1.5 m: brass {wheel:F2} s, paper {sheet:F2} s");
    }

    [Test]
    static void AZ04_ASheetsFace_IsTakenFromItsModel_HoweverItStands()
    {
        Breakable b = Machine(gears: false);
        b.Break(Script(b.transform.position));
        Fragment f = Piece(b, Sheet);
        RealBody real = f.Group.Part;
        T.Near(Vector3.Dot(f.Group.Body.rotation * real.plateNormal, b.transform.forward), 1f, 1e-4f, "its face points where the drawing's did");
        T.Near(real.plateChord, 0.10f, 1e-6f, "its shorter side");
        // The carried air resists tipping over the face, not turning in it.
        MassProperties own = Fixtures.Box(SheetSize, 800f);
        T.Check(f.Group.Body.maxAngularVelocity <= RealForces.PlateMaxSpin + 1e-3f, "its spin is capped");
        T.Check(f.Group.Body.inertiaTensor.x + f.Group.Body.inertiaTensor.y + f.Group.Body.inertiaTensor.z > own.inertiaTensor.x + own.inertiaTensor.y + own.inertiaTensor.z, "the air it carries weighs in its turning");
    }

    [Test]
    static void AZ05_TheirBodiesArePooled_AndWhenTheyRunOut_PartsFallLikeAnyPiece()
    {
        Breakable b = Machine(gears: false);
        int made = Debris.PartsCreated, groups = Debris.GroupsCreated;
        int Objects() => Sim.FindAll<PieceGroup>().Count + Sim.FindAll<Fragment>().Count(f => f.name.StartsWith("machine")) + Sim.FindAll<RealBody>().Count;
        int objects = Objects();
        for (int round = 0; round < 3; round++)
        {
            b.Break(Script(b.transform.position));
            T.Check(new[] { Big, Small, Last, Sheet }.All(i => Piece(b, i).Group.Part != null), $"round {round}: every moving part has its body");
            Debris.ClearAll();
            b.ResetToStart();
            Sim.Run(0.1f);
        }
        T.Check(Debris.PartsCreated == made && Debris.GroupsCreated == groups && Objects() == objects, $"nothing was made after loading ({made}, {groups}, {objects}; now {Debris.PartsCreated}, {Debris.GroupsCreated}, {Objects()})");

        var others = new List<PieceGroup>();
        for (int i = 0; i < made - 1; i++) others.Add(Debris.SpawnPart(b, 100 + i, Fixtures.Box(WheelSize, 8500f), BodyClass.Default, b.graph.pieces[Big]));
        Sim.Step();
        b.Break(Script(b.transform.position));
        Fragment[] parts = new[] { Big, Small, Last, Sheet }.Select(i => Piece(b, i)).ToArray();
        T.Check(parts.All(f => f.Group != null) && parts.Count(f => f.Group.Part != null) == 1, "with one body left, one part gets it and the others still come off");
        T.Check(Debris.PartsCreated == made, "no more are made");
    }

    [Test]
    static void AZ15_APooledSheet_FeelsTheAirEveryTimeItIsThrown()
    {
        Room.Build(play: false);
        RoomObjects.PlacePaper(null);
        Room.Play();
        for (int i = 0; i < 3; i++)
        {
            Rigidbody sheet = PaperSheets.Current.Throw(new Vector3(0f, 3f, -3f), Quaternion.identity, Vector3.right * 5f, Vector3.zero);
            for (int k = 0; k < 9; k++) Sim.Step(Time.fixedDeltaTime);
            // Edge first, 5 m/s: in a vacuum gravity would have it at 5.1 by now.
            T.Check(sheet.linearVelocity.magnitude < 4.8f, $"throw {i + 1}: the air slows it ({sheet.linearVelocity.magnitude:F1} m/s)");
            PaperSheets.Current.ClearAll();
        }

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); // the newest body of all: the last in the list
        go.AddComponent<Rigidbody>().useGravity = false;
        var real = go.AddComponent<RealBody>();
        real.comesAndGoes = true;
        real.dragCoefficient = 1f;
        real.dragArea = 0.2f;
        for (int i = 0; i < 2; i++)
        {
            go.SetActive(false);
            go.SetActive(true);
            real.Body.linearVelocity = Vector3.right * 5f;
            Sim.Step(Time.fixedDeltaTime);
            Sim.Step(Time.fixedDeltaTime);
            T.Check(real.Body.linearVelocity.x < 5f, $"switched off and on {i + 1} times, it still slows down in the air");
        }
    }

    // ---------------------------------------------------------------- the room's paper

    [Test]
    static void AZ06_TheRoomHasOnePoolOfPaper_TheOldestIsThrownAgain_AndResetPicksItUp()
    {
        Room.Build(play: false);
        PaperSheets made = RoomObjects.PlacePaper(null);
        T.Check(made != null && made.sheetPrefab != null, "the pool knows the paper item");
        Room.Play();
        PaperSheets paper = PaperSheets.Current;
        T.Check(paper != null && paper.Count == LevelBudgets.PaperSheets && paper.Count == 60 && paper.Out == 0, $"60 sheets at High, all put away ({(paper != null ? paper.Count : 0)})");
        int bodies = Sim.FindAll<Rigidbody>().Count;
        Rigidbody first = paper.Throw(new Vector3(0f, 2f, -3f), Quaternion.identity, Vector3.up, Vector3.zero), second = null, last = null;
        T.Check(first.GetComponent<RealBody>().carriedAir > 0f, "they flutter");
        for (int i = 1; i < 60; i++) { last = paper.Throw(new Vector3(0f, 2f, -3f), Quaternion.identity, Vector3.up, Vector3.zero); if (i == 1) second = last; }
        T.Check(paper.Out == 60 && last != first, "all 60 are out");
        first.position = first.transform.position = new Vector3(3f, 0f, 3f);
        Rigidbody again = paper.Throw(new Vector3(0f, 2f, -3f), Quaternion.identity, Vector3.up, Vector3.zero);
        T.Check(again == first && (first.transform.position - new Vector3(0f, 2f, -3f)).magnitude < 1e-4f, "the next is the one that has been out longest, thrown again");
        T.Check(paper.Throw(Vector3.up, Quaternion.identity, Vector3.up, Vector3.zero) == second, "then the second");
        T.Check(Sim.FindAll<Rigidbody>().Count == bodies, "none were made");
        RoomReset.Run();
        T.Check(paper.Out == 0, "Reset room picks them all up");
        LevelBudgets.Current = GraphicsLevel.Low;
        T.Check(LevelBudgets.PaperSheets == 30 && LevelBudgets.MovingParts == 12, "half of it at Low");
    }

    // ---------------------------------------------------------------- the gear train

    [Test]
    static void AZ07_OneShaftsAngle_TurnsEveryWheelByItsToothCount()
    {
        Breakable b = Machine();
        var train = b.GetComponent<GearTrain>();
        Transform last = train.wheels[3].part, big = train.wheels[1].part;
        Vector3 rest = last.localPosition;
        train.Turn(30.0);
        Sim.Step();
        T.Near(train.AngleOf(0), 30f, 1e-3f, "the crank");
        T.Near(train.AngleOf(1), 30f, 1e-3f, "40 teeth, on the crank's shaft");
        T.Near(train.AngleOf(2), -60f, 1e-3f, "20 teeth: twice as far, the other way");
        T.Near(train.AngleOf(3), 120f, 1e-3f, "10 teeth: four times, the same way again");
        T.Near(Quaternion.Angle(last.localRotation, Quaternion.AngleAxis(120f, Vector3.forward)), 0f, 0.05f, "its mesh turned with it");
        Vector3 want = Centres[Last] + Quaternion.AngleAxis(120f, Vector3.forward) * (rest - Centres[Last]);
        T.Near((last.localPosition - want).magnitude, 0f, 1e-5f, "about its shaft, not about the mesh's own origin");
        train.Turn(3600.0 * 1000.0); // an hour of walking later, teeth still meet
        Sim.Step();
        T.Near(train.AngleOf(3), 120f, 0.1f, "ten thousand turns later the teeth still meet");
        T.Near(Quaternion.Angle(big.localRotation, Quaternion.AngleAxis(30f, Vector3.forward)), 0f, 0.1f, "on every wheel");
    }

    [Test]
    static void AZ08_KnockAWheelOut_AndEveryWheelAfterItStops()
    {
        Breakable b = Machine();
        var train = b.GetComponent<GearTrain>();
        train.Turn(30.0);
        Sim.Step();
        KnockOut(b, Small);
        T.Check(train.Runs(0) && train.Runs(1) && !train.Runs(2) && !train.Runs(3), "the crank and the first gear go on, the rest are out of it");
        float stopped = train.AngleOf(3);
        train.Turn(45.0);
        Sim.Step();
        T.Near(train.AngleOf(1), 75f, 1e-3f, "the first gear still turns");
        T.Near(train.AngleOf(3), stopped, 1e-6f, "the last one stands where it stopped");
        Fragment first = Piece(b, Big), last = Piece(b, Last);
        T.Near(Quaternion.Angle(first.transform.localRotation, Quaternion.AngleAxis(75f, Vector3.forward)), 0f, 0.05f, "and the piece itself turns, now that the machine is in pieces");
        T.Near(Quaternion.Angle(last.transform.localRotation, Quaternion.AngleAxis(120f, Vector3.forward)), 0f, 0.05f, "while the last piece doesn't");
    }

    [Test]
    static void AZ09_ItBreaksFromWhereItIs_NotFromWhereItWasModelled()
    {
        Breakable b = Machine();
        var train = b.GetComponent<GearTrain>();
        train.Turn(30.0);
        Sim.Step();
        b.Break(Script(b.transform.position));
        foreach (var (piece, angle) in new[] { (Crank, 30f), (Big, 30f), (Small, -60f), (Last, 120f) })
        {
            Fragment f = Piece(b, piece);
            T.Near(Quaternion.Angle(f.transform.rotation, b.transform.rotation * Quaternion.AngleAxis(angle, Vector3.forward)), 0f, 0.1f, $"piece {piece} leaves at the angle it had");
            T.Near((f.Group.Body.worldCenterOfMass - f.transform.position).magnitude, 0f, 1e-4f, $"piece {piece}'s weight is where the piece is");
        }
        Debris.ClearAll();
        b.ResetToStart();
        b.Break(Script(b.transform.position));
        T.Near(Quaternion.Angle(Piece(b, Last).transform.rotation, b.transform.rotation), 0f, 0.05f, "and the same pieces start as modelled the next time");
    }

    [Test]
    static void AZ10_ResetPutsEveryWheelBack()
    {
        Breakable b = Machine();
        var train = b.GetComponent<GearTrain>();
        train.Turn(30.0);
        Sim.Step();
        KnockOut(b, Big);
        T.Check(!train.Runs(1) && !train.Runs(2) && train.Runs(0) == (Piece(b, Crank).Group == null), "(the first gear is out)");
        RoomReset.Run();
        Sim.Step();
        T.Check(Enumerable.Range(0, 4).All(train.Runs) && train.Turned == 0.0 && train.Speed == 0f, "all back, and still");
        for (int i = 0; i < 4; i++) T.Near(Quaternion.Angle(train.wheels[i].part.localRotation, Quaternion.identity), 0f, 0.05f, $"wheel {i} as modelled");
        train.Turn(10.0);
        Sim.Step();
        T.Near(Quaternion.Angle(train.wheels[3].part.localRotation, Quaternion.AngleAxis(40f, Vector3.forward)), 0f, 0.05f, "and it works again");
    }

    [Test]
    static void AZ11_AKnockTurnsIt_AndItRunsDownByItself()
    {
        Breakable b = Machine(joltSpin: 300f);
        var train = b.GetComponent<GearTrain>();
        T.Check(train.Speed == 0f && train.Turned == 0.0, "untouched, it stands still");
        b.Body.linearVelocity = b.transform.right * 1f;
        Sim.Step(Time.fixedDeltaTime);
        float speed = train.Speed;
        T.Check(speed > 200f && speed <= 300f, $"knocked to 1 m/s it turns at {speed:F0} degrees a second");
        Sim.Step();
        T.Check(train.AngleOf(1) > 0f, "one way");
        Sim.Run(3f);
        T.Check(train.Speed == 0f, "it has run down");
        double at = train.Turned;
        Sim.Run(0.5f);
        T.Check(train.Turned == at, "and stands");
        T.Check(at > 60.0 && at < 720.0, $"after {at:F0} degrees");
        b.Body.linearVelocity = b.transform.right * -40f;
        Sim.Step(Time.fixedDeltaTime);
        T.Check(train.Speed >= -GearTrain.MaxSpin && train.Speed < -500f, $"however hard it is hit, no faster than {GearTrain.MaxSpin:F0} ({train.Speed:F0})");
    }

    [Test]
    static void AZ12_AGearThatFliesOff_GoesOnTurning()
    {
        Breakable b = Machine();
        var train = b.GetComponent<GearTrain>();
        train.Spin(180f);
        Sim.Step();
        b.Break(Script(b.transform.position));
        Vector3 axle = b.transform.forward;
        T.Near(Vector3.Dot(Piece(b, Big).Group.Body.angularVelocity, axle), train.Speed * Mathf.Deg2Rad, 0.05f, "the first gear at its own speed");
        T.Near(Vector3.Dot(Piece(b, Last).Group.Body.angularVelocity, axle), 4f * train.Speed * Mathf.Deg2Rad, 0.2f, "the last one four times as fast");
        T.Check(Piece(b, Sheet).Group.Body.angularVelocity.magnitude < 0.01f, "the paper doesn't");
    }

    [Test]
    static void AZ13_OnRoadWheels_TheWayItGoesTurnsTheShaft()
    {
        Breakable b = Machine(roadWheel: 0.05f);
        var train = b.GetComponent<GearTrain>();
        double start = train.Turned;
        Vector3 from = b.Body.position;
        b.Body.linearVelocity = b.transform.forward * 0.5f;
        for (int i = 0; i < 45; i++) Fly(b.Body);
        float went = Vector3.Dot(b.Body.position - from, b.transform.forward);
        T.Check(went > 0.1f, $"it rolled {went:F2} m");
        T.Near((float)(train.Turned - start), went / 0.05f * Mathf.Rad2Deg, 6f, "as far as wheels of 5 cm roll");
        b.Body.linearVelocity = b.transform.forward * -0.5f;
        double back = train.Turned;
        for (int i = 0; i < 9; i++) Fly(b.Body);
        T.Check(train.Turned < back, "backwards, the other way");
    }

    // ---------------------------------------------------------------- the real thing: the gear model on the counter

    const string GearModel = "wd_gear_model";

    static string Read(string path) => System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, path));

    /// <summary>The Wooden Room as far as its objects need it: the three markers the shell carries, and a counter under the gear model.</summary>
    internal static GameObject WoodenRoom()
    {
        Room.Build(play: false);
        var env = new GameObject("Wooden Room");
        // The study's (x, y, z) lands at (-x, z, -y); here the room also stands somewhere else, as it may.
        var origin = new Vector3(40f, 0f, 60f);
        void Marker(string name, Vector3 at)
        {
            var m = new GameObject(name);
            m.transform.SetParent(env.transform, false);
            m.transform.position = origin + at;
        }
        Marker("marker_origin", Vector3.zero);
        Marker("marker_x", Vector3.left);
        Marker("marker_y", Vector3.back);
        var counter = GameObject.CreatePrimitive(PrimitiveType.Cube);
        counter.name = "Counter";
        counter.transform.SetParent(env.transform, false);
        counter.transform.localScale = new Vector3(0.5f, 1.2f, 3f);
        counter.transform.position = origin + new Vector3(-3.95f, 0.6f, -5.5f);
        return env;
    }

    [Test]
    static void AZ16_TheMenuStandsTheObjectsInTheFinishedRoom_AndTwiceMakesNoDoubles()
    {
        GameObject env = WoodenRoom();
        Transform counter = env.transform.Find("Counter");
        Vector3 before = counter.position;
        RageRoom.WoodenRoom.WoodenRoomBuilder.GiveObjects();
        RageRoom.WoodenRoom.WoodenRoomBuilder.GiveObjects(); // again: brought up to date, not doubled
        T.Check(FakeProject.SavedScenes.Any(s => s.EndsWith("/WoodenRoom.unity")), "the scene is saved");
        T.Check(env.transform.Cast<Transform>().Count(t => t.name == "Objects") == 1 && counter.position == before, "one group, and nothing else moved");
        Breakable[] things = env.transform.Find("Objects").GetComponentsInChildren<Breakable>();
        Breakable gears = things.Single(b => b.name == "Gear Model");
        T.Near(Vector3.Distance(gears.transform.position, new Vector3(40f - 3.35f, 0.77f, 60f - 8.6f)), 0f, 0.02f, "where the file says");
        T.Near(Vector3.Dot(gears.transform.forward, Vector3.forward), 1f, 0.01f, "on the side table it faces the door");
        PaperSheets paper = env.GetComponentsInChildren<PaperSheets>().Single();
        T.Check(paper.sheetPrefab != null, "the room's loose paper has its sheet");
        Room.Play();
        Sim.Run(1f);
        gears = Sim.FindAll<GearTrain>().Single(t => t.name == "Gear Model").GetComponent<Breakable>();
        T.Check(gears.Body.IsSleeping() && !gears.IsBroken, "it starts asleep, and whole");
        T.Check(PaperSheets.Current != null && PaperSheets.Current.Count == LevelBudgets.PaperSheets && PaperSheets.Current.Out == 0, "the paper is ready");
    }

    [Test]
    static void AZ17_EveryKindInTheRoom_HasItsLineInTheList()
    {
        string list = Read("Docs/OBJECTS.md");
        string[] missing = AO_WoodenRoom.Kinds().Where(id => !list.Contains("`" + id + "`")).ToArray();
        T.Check(missing.Length == 0, "not in Docs/OBJECTS.md: " + string.Join(", ", missing));
        string credits = Read("Assets/_Project/Data/credits.json");
        T.Check(AO_WoodenRoom.Kinds().All(id => credits.Contains("\"" + id + "\"")), "every kind says where it came from");
    }

    /// <summary>The gear model on a floor, in a played room.</summary>
    static Breakable Gears()
    {
        Room.Build(play: false);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.5f, 100f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);
        GameObject item = TestRoomBuilder.PlaceItem(GearModel, null, new Vector3(0f, 0.002f, 100f), Quaternion.identity, 1f, false, out string problem);
        T.Check(item != null && problem == null, problem);
        Room.Play();
        Sim.Run(0.5f);
        return Sim.FindAll<GearTrain>().Single().GetComponent<Breakable>();
    }

    [Test]
    static void AZ18_TheGearModel_TurnsByItsToothCounts()
    {
        Breakable b = Gears();
        var train = b.GetComponent<GearTrain>();
        T.Check(train != null && train.wheels.Length == 8 && train.joltSpin > 0f, "six gears, a crank and its knob");
        int[] teeth = train.wheels.Take(6).Select(w => w.teeth).ToArray();
        T.Check(teeth.SequenceEqual(new[] { 16, 32, 14, 26, 14, 20 }), string.Join(" ", teeth));
        float[] turns = { 1f, -0.5f, 0.5f * 32f / 14f, 0.5f * 32f / 14f, -0.5f * 32f / 14f * 26f / 14f, 0.5f * 32f / 14f * 26f / 20f, 1f, 1f };
        for (int i = 0; i < 8; i++) T.Near(train.Ratio(i), turns[i], 1e-4f, "wheel " + i);
        Quaternion before = train.wheels[1].part.rotation;
        train.Turn(90.0);
        Sim.Step();
        T.Near(Quaternion.Angle(before, train.wheels[1].part.rotation), 45f, 0.1f, "a quarter turn of the crank turns the big gear half as far");
        foreach (GearTrain.Wheel w in train.wheels)
            T.Check(w.part.GetComponentsInChildren<MeshRenderer>().Length == 1 && b.fracturedPrefab.PieceAt(w.piece) != null, "a wheel is one mesh and one piece");
    }

    [Test]
    static void AZ19_TheGearModel_ComesApartIntoWhatItWasMadeOf_AndResetMakesItWhole()
    {
        Breakable b = Gears();
        float whole = b.Body.mass;
        b.Break(Script(b.transform.position + Vector3.up * 0.15f)); // all of it
        Sim.Step();
        PieceGroup[] loose = Sim.FindAll<PieceGroup>().Where(g => g.Owner == b && g.gameObject.activeInHierarchy).ToArray();
        T.Check(loose.Length >= 18, $"in {loose.Length} parts");
        RealBody[] own = loose.Where(g => g.Part != null).Select(g => g.Part).ToArray();
        T.Check(own.Count(r => r.rolls && r.rollRadius > 0.03f) == 6, "six gears that roll");
        T.Check(own.Count(r => r.flutters) == 1, "and one drawing that glides");
        float mass = loose.Sum(g => g.Body.mass) + (b.IsBroken || b.Body.isKinematic || !b.gameObject.activeInHierarchy ? 0f : b.Body.mass);
        T.Check(mass > whole * 0.9f && mass < whole * 1.01f, $"the parts weigh what it weighed: {mass:F3} of {whole:F3} kg");
        PieceGroup drawing = loose.Single(g => g.Part != null && g.Part.flutters);
        T.Check(drawing.Body.mass < 0.006f, $"paper weighs like paper ({drawing.Body.mass * 1000f:F1} g)");
        float[] speed = new float[2];
        for (int k = 0; k < 2; k++)
        {
            Rigidbody body = (k == 0 ? drawing : loose.First(g => g.Part != null && g.Part.rolls && g.Part.rollRadius > 0.06f)).Body;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position += Vector3.up * 10f;
            body.transform.position = body.position;
            body.angularVelocity = Vector3.right * 0.5f; // no piece leaves dead straight
            for (int i = 0; i < 90; i++) Fly(body);
            speed[k] = -body.linearVelocity.y;
        }
        T.Check(speed[0] < 2.5f && speed[1] > 8f, $"after a second the drawing falls at {speed[0]:F1} m/s, a gear at {speed[1]:F1}");
        RoomReset.Run();
        Sim.Step();
        T.Check(!b.IsBroken && b.gameObject.activeInHierarchy && !Sim.FindAll<PieceGroup>().Any(g => g.Owner == b && g.gameObject.activeInHierarchy), "Reset makes it whole");
        T.Check(b.GetComponent<GearTrain>().wheels.All(w => w.part.gameObject.activeInHierarchy && w.part.GetComponentInChildren<MeshRenderer>().enabled), "with every wheel");
    }

    [Test]
    static void AZ20_AMachinesMetalShines_AndNoOtherItemsDoes()
    {
        Room.Build(play: false);
        Material brass = MetalContent.ForPart("Brass_Polished"), steel = MetalContent.ForPart("Steel_Polished");
        T.Check(brass != null && steel != null && brass != steel && brass.GetFloat("_Metallic") == 1f && brass.GetFloat("_Smoothness") > 0.6f, "brass and steel are metal");
        T.Check(MetalContent.ForPart("Brass_Polished") == brass, "made once");
        T.Check(MetalContent.ForPart("walnut_veneergold") == null && MetalContent.ForPart("Interior_Metal") == null, "wood and cut faces keep their look");
    }

    [Test]
    static void AZ21_AMachineSaysWhatIsWrongWithIt()
    {
        Room.Build(play: false);
        string folder = "Assets/Models/Modelled/" + GearModel, good = Read($"{folder}/{GearModel}.model.json");
        string Problem(string json)
        {
            FakeProject.ImportText(folder + "/other.model.json", json.Replace("\"id\": \"" + GearModel + "\"", "\"id\": \"other\""));
            return ItemBuilder.TryLoad(folder + "/other.model.json", out _, out string problem) ? null : problem;
        }
        T.Check(Problem(good) == null, "the gear model itself is fine: " + Problem(good));
        string after = Problem(new System.Text.RegularExpressions.Regex("\"drivenBy\": 0").Replace(good, "\"drivenBy\": 5", 1));
        T.Check(after != null && after.Contains("before it"), "a wheel driven by a later one: " + after);
        string toothless = Problem(good.Replace("\"teeth\": 32", "\"teeth\": 0"));
        T.Check(toothless != null && toothless.Contains("teeth"), "meshing without teeth: " + toothless);
        string still = Problem(good.Replace("\"joltSpin\": 420", "\"joltSpin\": -1"));
        T.Check(still != null, "a negative value: " + still);
    }

    // ---------------------------------------------------------------- walking into something on wheels

    [Test]
    static void AZ14_ThingsOnWheelsRollAlongWithYou_AndNothingElseChanges()
    {
        Room.Build();
        var player = Room.Player.GetComponent<CharacterController>();
        float Push(float kg, float wheeled, out float most)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var body = go.AddComponent<Rigidbody>();
            body.mass = kg;
            body.useGravity = false;
            var real = go.AddComponent<RealBody>();
            real.wheeledSpeed = wheeled;
            most = 0f;
            for (int i = 0; i < 240; i++)
            {
                float before = body.linearVelocity.z;
                FakePhysics.SendControllerHit(player, go.GetComponent<Collider>(), go.transform.position + new Vector3(0f, -0.3f, -0.5f), Vector3.forward);
                Sim.Step(Time.fixedDeltaTime);
                most = Mathf.Max(most, (body.linearVelocity.z - before) * kg / Time.fixedDeltaTime);
                body.angularVelocity = Vector3.zero;
            }
            float speed = body.linearVelocity.z;
            UnityEngine.Object.DestroyImmediate(go);
            return speed;
        }
        float heavy = Push(25f, 0f, out _), rolls = Push(25f, 1.2f, out float newtons), fast = Push(25f, 50f, out _);
        T.Check(heavy < 0.3f, $"25 kg without wheels creeps, as before ({heavy:F2} m/s)");
        T.Near(rolls, 1.2f, 0.03f, "on wheels it comes up to its speed");
        T.Check(fast <= Room.Controller.walkSpeed * Room.Controller.speedMultiplier + 0.02f, $"never faster than you walk ({fast:F2} m/s)");
        T.Check(newtons < 110f, $"with no more than a person's push ({newtons:F0} N)");
    }
}
