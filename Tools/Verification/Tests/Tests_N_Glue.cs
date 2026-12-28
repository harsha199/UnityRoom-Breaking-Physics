using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEditor;
using UnityEngine;

// The glue solver (spec §6.2): break graphs, bonds, damage, crack growth and groups.
static class N_Glue
{
    static string Fixture(string name) => File.ReadAllText(Path.Combine(FakeProject.KitRoot, "Tools", "Verification", "Tests", "Fixtures", name));

    static BreakGraph Read(string fixture, out bool ok, out string error)
    {
        var graph = ScriptableObject.CreateInstance<BreakGraph>();
        ok = BreakGraphJson.TryRead(Fixture(fixture), graph, out error);
        return graph;
    }

    [Test]
    static void N27_BreakGraph_ReadsWhatTheBlenderPipelineWrites()
    {
        // pipeline_cube8.break.json is written by Tools/ContentGen/blender/tests/run_tests.py (T5): a real 2 × 2 × 2
        // fracture of a 0.2 m cube, through fracture2, bonds and manifest (Task 5.1).
        Sim.Reset();
        BreakGraph cube = Read("pipeline_cube8.break.json", out bool ok, out string error);
        T.Check(ok && error == null, $"the pipeline's JSON reads ({error})");
        T.Check(BreakGraphJson.Validate(cube) == null, "and is valid");
        T.Check(cube.pieces.Length == 8 && cube.bonds.Length == 12, $"8 pieces, 12 bonds (got {cube.pieces.Length}, {cube.bonds.Length})");
        T.Near(cube.pieces.Sum(p => p.massFraction), 1f, 1e-4f, "mass fractions add up to 1");
        T.Near((cube.size - new Vector3(0.2f, 0.2f, 0.2f)).magnitude, 0f, 1e-6f, "size");
        for (int i = 0; i < 8; i++)
        {
            T.Check(cube.pieces[i].name == $"pipeline_cube8_piece_{i:000}", $"piece {i} is named for its FBX mesh");
            T.Check(cube.BondsOf(i).Count == 3, $"piece {i} touches 3 others");
            Vector3 c = cube.pieces[i].centroid;
            T.Near(Mathf.Abs(c.x) + Mathf.Abs(c.y) + Mathf.Abs(c.z), 0.15f, 0.002f, $"piece {i} sits in its octant");
        }
        T.Check(cube.pieces[0].centroid.y > 0 && cube.pieces[7].centroid.y < 0, "pieces run top to bottom (Unity y is up)");
        foreach (BreakGraph.Bond b in cube.bonds)
        {
            T.Near(b.area, 0.01f, 0.0002f, "each bond is a 10 × 10 cm face");
            Vector3 d = cube.pieces[b.b].centroid - cube.pieces[b.a].centroid;
            T.Near(Vector3.Dot(b.normal, d.normalized), 1f, 0.01f, "bond normals point from a to b in Unity axes");
        }
    }

    [Test]
    static void N02_EveryShippedBreakGraph_IsValid_ItsManifestNamesIt_AndItsPiecesAreThere()
    {
        Sim.Reset();
        FakeProject.Reset();
        int items = ContentStandIns.ImportAll();
        List<string> graphs = FakeProject.Assets.Keys.Where(k => k.StartsWith("Assets/Models/") && k.EndsWith(".break.json")).OrderBy(k => k).ToList();
        T.Check(graphs.Count >= 70 && items >= 100, $"(the Part 1 models are in the kit: {graphs.Count} break graphs, {items} manifests)");
        var wrong = new List<string>();
        foreach (string path in graphs)
        {
            string folder = path.Substring(0, path.LastIndexOf('/')), file = path.Substring(folder.Length + 1);
            var graph = ScriptableObject.CreateInstance<BreakGraph>();
            if (!BreakGraphJson.TryRead(((TextAsset)FakeProject.Assets[path]).text, graph, out string error)) { wrong.Add($"{file}: {error}"); continue; }
            string invalid = BreakGraphJson.Validate(graph);
            if (invalid != null) { wrong.Add($"{file}: {invalid}"); continue; }

            string manifestPath = FakeProject.Assets.Keys.FirstOrDefault(k => k.StartsWith(folder + "/") && k.EndsWith(".model.json"));
            if (manifestPath == null || !RageRoom.EditorTools.ModelManifest.TryRead(((TextAsset)FakeProject.Assets[manifestPath]).text,
                    out RageRoom.EditorTools.ModelManifest m, out string why))
            {
                wrong.Add($"{file}: no readable manifest beside it");
                continue;
            }
            if (m.graph != file) { wrong.Add($"{file}: its manifest names '{m.graph}'"); continue; }
            GameObject pieces = AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{m.pieces}");
            int count = pieces != null ? pieces.GetComponentsInChildren<MeshFilter>(true).Length : -1;
            if (count != graph.pieces.Length) wrong.Add($"{file}: {graph.pieces.Length} pieces, but {m.pieces} has {count}");
        }
        T.Check(wrong.Count == 0, "every shipped break graph reads, validates, is named by its manifest and matches its pieces: " + string.Join("; ", wrong.Take(8)));
        List<string> unread = FakeProject.Assets.Keys.Where(k => k.StartsWith("Assets/Models/") && k.EndsWith(".model.json"))
            .Where(k => !RageRoom.EditorTools.ModelManifest.TryRead(((TextAsset)FakeProject.Assets[k]).text, out _, out _)).ToList();
        T.Check(unread.Count == 0, "and every shipped manifest, weapons and fixtures too, passes the kit's checks: " + string.Join(", ", unread.Take(8)));
        T.Note($"{graphs.Count} break graphs checked against {items} manifests");
    }

    [Test]
    static void N01_BreakGraph_ReadsAndValidates()
    {
        Sim.Reset();
        BreakGraph cube = Read("cube8.break.json", out bool ok, out string error);
        T.Check(ok && error == null, $"cube8 reads ({error})");
        T.Check(cube.pieces.Length == 8, $"8 pieces (got {cube.pieces.Length})");
        T.Check(cube.bonds.Length == 12, $"12 bonds (got {cube.bonds.Length})");
        T.Near(cube.pieces.Sum(p => p.massFraction), 1f, 1e-4f, "mass fractions add up to 1");
        foreach (BreakGraph.Bond b in cube.bonds) T.Near(b.area, 0.01f, 1e-7f, "each bond is a 10 × 10 cm face");
        T.Check(BreakGraphJson.Validate(cube) == null, "cube8 is valid");
        T.Near(cube.TotalVolume, 0.008f, 1e-7f, "total volume 8 × 1 litre");
        T.Near((cube.size - new Vector3(0.2f, 0.2f, 0.2f)).magnitude, 0f, 1e-6f, "size");
        T.Check(cube.pieces[0].name == "cube8_piece_000", "piece names");
        T.Check(cube.BondsOf(0).Count == 3, "a corner cell touches 3 others");
        T.Check(cube.BondsOf(0).All(i => cube.bonds[i].a == 0 || cube.bonds[i].b == 0), "and those are its bonds");

        Read("bad_index.break.json", out ok, out error);
        T.Check(!ok && error != null && error.Contains("bond 3: piece 9 out of range"), $"bad index is named ({error})");

        Read("disconnected.break.json", out ok, out error);
        T.Check(!ok && error != null && error.Contains("not connected"), $"a graph in two parts is refused ({error})");

        // A piece with its own material weighs by its own density: glass screen in a plastic case.
        string mixed = Fixture("cube8.break.json").Replace("\"material\": \"Glass\"", "\"material\": \"ABS\"");
        int first = mixed.IndexOf("\"material\": \"\"", StringComparison.Ordinal);
        mixed = mixed.Substring(0, first) + "\"material\": \"Glass\"" + mixed.Substring(first + "\"material\": \"\"".Length);
        var graph = ScriptableObject.CreateInstance<BreakGraph>();
        T.Check(BreakGraphJson.TryRead(mixed, graph, out error), $"mixed materials read ({error})");
        T.Check(graph.pieces[0].hasMaterial && graph.pieces[0].material == RealMaterial.Glass && !graph.pieces[1].hasMaterial, "the glass piece knows its material");
        float glass = 2500f, abs = 1050f;
        T.Near(graph.pieces[0].massFraction, glass / (glass + 7f * abs), 1e-5f, "it weighs by glass's density");

        // Broken input gives a message, never an exception.
        T.Check(!BreakGraphJson.TryRead("{ not json", ScriptableObject.CreateInstance<BreakGraph>(), out error) && error != null, $"bad JSON is an error ({error})");
        T.Check(!BreakGraphJson.TryRead(Fixture("cube8.break.json").Replace("\"Glass\"", "\"Unobtainium\""), ScriptableObject.CreateInstance<BreakGraph>(), out error)
                && error.Contains("Unobtainium"), $"an unknown material is named ({error})");
        T.Check(!BreakGraphJson.TryRead(Fixture("cube8.break.json").Replace("\"version\": 1", "\"version\": 2"), ScriptableObject.CreateInstance<BreakGraph>(), out error)
                && error.Contains("version 2"), $"an unknown version is named ({error})");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");

        // GlueParams come from the material profile; Breakable.strengthMultiplier scales the strength only.
        var profile = ScriptableObject.CreateInstance<BreakableMaterialProfile>();
        profile.bondStrength = 2e4f; profile.loadFalloff = 0.06f; profile.crackShare = 0.5f; profile.dustVolume = 3e-6f;
        GlueParams glue = GlueParams.From(profile, 2f);
        T.Near(glue.strength, 4e4f, 1e-2f, "strength × the breakable's multiplier");
        T.Near(glue.falloff, 0.06f, 1e-7f, "falloff");
        T.Near(glue.crackShare, 0.5f, 1e-7f, "crack share");
        T.Near(glue.betweenChunkFactor, 0.6f, 1e-7f, "between chunks 0.6 (§6.2)");
        T.Near(glue.noEffectFraction, 0.1f, 1e-7f, "under 10% of capacity does nothing (§6.2)");
        T.Near(glue.dustVolume, 3e-6f, 1e-12f, "dust volume");
        T.Near(glue.glassBondFactor, 0.3f, 1e-7f, "glass bonds inside other items");
    }
}

// Task 2.2: capacity, load, damage and crack growth.
static class N_Glue_Solver
{
    static GlueParams Glue(float strength = 1e4f, float falloff = 0.05f, float crackShare = 0.5f)
        => new GlueParams { strength = strength, falloff = falloff, crackShare = crackShare, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, dustVolume = 0f, glassBondFactor = 0.3f };

    // Two 5 cm cells glued by one 5 × 5 cm face at the origin: capacity 1e4 × 0.0025 = 25.
    static BondSolver PairSolver() => new BondSolver(Graphs.Grid(2, 1, 1, new Vector3(0.1f, 0.05f, 0.05f), new Vector3Int(2, 1, 1)), Glue());

    [Test]
    static void N03_BondSolver_BetweenChunkBondsAreWeaker()
    {
        Sim.Reset();
        // Four 10 cm cells in two chunks of two: bonds 0–1 and 2–3 inside a chunk, 1–2 between them.
        BreakGraph g = Graphs.Grid(4, 1, 1, new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(2, 1, 1));
        var solver = new BondSolver(g, Glue());
        int within = -1, between = -1;
        for (int i = 0; i < g.bonds.Length; i++) if (g.bonds[i].betweenChunks) between = i; else within = i;
        T.Check(within >= 0 && between >= 0, "the grid has both kinds of bond");
        T.Near(solver.Capacity(within), 1e4f * 0.01f, 1e-3f, "capacity = strength × area");
        T.Near(solver.Capacity(between), 0.6f * solver.Capacity(within), 1e-3f, "between chunks: 0.6 × (§6.2)");

        // A glass piece inside a plastic item glues at glassBondFactor (a TV screen in its case).
        BreakGraph tv = Graphs.Grid(2, 1, 1, new Vector3(0.2f, 0.1f, 0.1f), new Vector3Int(2, 1, 1), RealMaterial.ABS);
        tv.pieces[0].material = RealMaterial.Glass; tv.pieces[0].hasMaterial = true;
        T.Near(new BondSolver(tv, Glue()).Capacity(0), 0.3f * 1e4f * 0.01f, 1e-3f, "glass in a plastic item: × glassBondFactor");
        BreakGraph allGlass = Graphs.Grid(2, 1, 1, new Vector3(0.2f, 0.1f, 0.1f), new Vector3Int(2, 1, 1), RealMaterial.Glass);
        T.Near(new BondSolver(allGlass, Glue()).Capacity(0), 1e4f * 0.01f, 1e-3f, "but a glass item's own bonds are full strength");
    }

    [Test]
    static void N04_BondSolver_LoadFallsOffWithDistance()
    {
        // A hit is a stress σ = J·ℓ/V_w on the material around it (V_w: the piece volume within its reach ℓ); a bond at
        // distance d takes σ·e^(−d²/λ²) over its face.
        Sim.Reset();
        BondSolver s = PairSolver();
        float cap = s.Capacity(0);
        var p = new Vector3(0f, 0.05f, 0f);                         // d = λ from the bond
        float perJ = s.StressPerImpulse(p, 0f);
        float j = 0.5f * cap * Mathf.Exp(1f) / (perJ * s.Area(0));  // so that the load at d = λ is half the capacity
        s.ApplyHit(p, j, 0f);
        T.Near(1f - s.Health(0), j * perJ * Mathf.Exp(-1f) * s.Area(0) / cap, 1e-4f, "the stress at d = λ is σ·e⁻¹");
        T.Near(1f - s.Health(0), 0.5f, 1e-4f, "which here is half the capacity");
        T.Check(!s.IsBroken(0) && s.BrokenBonds == 0, "half the capacity doesn't break it");

        s.Reset();
        T.Check(s.Health(0) == 1f, "Reset restores health");
        // A wide contact spreads the same impulse over more material: a lower stress at the centre.
        float wide = s.StressPerImpulse(Vector3.zero, 0.05f), narrow = s.StressPerImpulse(Vector3.zero, 0f);
        s.ApplyHit(Vector3.zero, j, 0.05f);
        T.Near(1f - s.Health(0), j * wide * s.Area(0) / cap, 1e-4f, "a wide contact loads the bond with its own stress");
        T.Check(wide < narrow, $"which is lower than a point contact's ({wide:F0} vs {narrow:F0} per N·s)");
    }

    [Test]
    static void N41_AHitThatOnlyWeakensABond_ReportsHowMuch()
    {
        // A crack shows where a hit weakened the glue, before anything snaps (glass floor, §6.13): the hit reports the
        // most health any one bond lost to it, so the item can draw a hairline crack there.
        Sim.Reset();
        BondSolver s = PairSolver();
        var p = new Vector3(0f, 0.05f, 0f);
        float j = 0.5f * s.Capacity(0) * Mathf.Exp(1f) / (s.StressPerImpulse(p, 0f) * s.Area(0));
        HitOutcome first = s.ApplyHit(p, j, 0f);
        T.Check(first.bondsBroken == 0, "half the capacity breaks nothing");
        T.Near(first.worstHealthLoss, 0.5f, 1e-3f, "but the hit reports that a bond lost half its health");
        HitOutcome second = s.ApplyHit(p, j, 0f);
        T.Check(second.bondsBroken == 1, "the same blow again breaks it: the damage added up");
        T.Near(second.worstHealthLoss, 0.5f, 1e-3f, "and reports its own share of the loss");
        s.Reset();
        T.Check(s.ApplyHit(p, j * 0.01f, 0f).worstHealthLoss == 0f, "a load under the no-effect floor reports no loss");
    }

    [Test]
    static void N05_BondSolver_SmallLoadsDoNothing()
    {
        Sim.Reset();
        BondSolver s = PairSolver();
        float j = Graphs.Impulse(s, 0.09f, Vector3.zero);
        for (int i = 0; i < 100; i++) s.ApplyHit(Vector3.zero, j, 0f);
        T.Check(s.Health(0) == 1f, $"100 hits at 9% of capacity leave health at exactly 1 (got {s.Health(0)})");
        T.Check(s.Damage01 == 0f, "and no damage");
    }

    [Test]
    static void N06_BondSolver_DamageAddsUp()
    {
        Sim.Reset();
        BondSolver s = PairSolver();
        float j = Graphs.Impulse(s, 0.4f, Vector3.zero);
        HitOutcome first = s.ApplyHit(Vector3.zero, j, 0f);
        T.Check(!s.IsBroken(0) && first.bondsBroken == 0 && first.kind == BreakKind.None, "first hit: holds");
        s.ApplyHit(Vector3.zero, j, 0f);
        T.Check(!s.IsBroken(0), "second hit: holds");
        HitOutcome third = s.ApplyHit(Vector3.zero, j, 0f);
        T.Check(s.IsBroken(0) && third.bondsBroken == 1 && s.BrokenBonds == 1, "third hit: breaks");
        T.Check(third.groupsBefore == 1 && third.groupsAfter == 2, $"one piece became two ({third.groupsBefore} → {third.groupsAfter})");
        T.Check(s.Damage01 == 1f, "all the glue is gone");
    }

    [Test]
    static void N07_BondSolver_WideContactBreaksLess()
    {
        Sim.Reset();
        // 2.5 cm cells, so a 5 cm contact spans several bonds.
        BreakGraph g = Graphs.Grid(16, 16, 1, new Vector3(0.4f, 0.4f, 0.025f), new Vector3Int(16, 16, 1));
        var point = new BondSolver(g, Glue());
        var wide = new BondSolver(g, Glue());
        float j = Graphs.Impulse(point, 2.5f, Vector3.zero, 0, 0.005f);
        point.ApplyHit(Vector3.zero, j, 0.005f);
        wide.ApplyHit(Vector3.zero, j, 0.05f);
        T.Check(wide.BrokenBonds > 0, $"the wide hit still breaks something ({wide.BrokenBonds})");
        T.Check(wide.BrokenBonds < point.BrokenBonds, $"a frying pan breaks fewer bonds than a hammer's point ({wide.BrokenBonds} < {point.BrokenBonds})");

        // A harder hit never breaks less, for either contact, on a flat grid and on a 72-piece block.
        BreakGraph block = Graphs.Grid(6, 4, 3, new Vector3(0.3f, 0.2f, 0.15f), new Vector3Int(2, 2, 3));
        foreach ((BreakGraph graph, Vector3 at) in new[] { (g, Vector3.zero), (block, new Vector3(0.01f, 0.02f, 0.03f)) })
            foreach (float radius in new[] { 0.005f, 0.05f })
            {
                int last = 0;
                for (float m = 1f; m <= 8f; m += 0.25f)
                {
                    var s = new BondSolver(graph, Glue());
                    s.ApplyHit(at, Graphs.Impulse(s, m, at, 0, radius), radius);
                    T.Check(s.BrokenBonds >= last, $"{graph.pieces.Length} pieces, r {radius}: {m}× capacity breaks {s.BrokenBonds}, not fewer than {last}");
                    last = s.BrokenBonds;
                }
            }
    }

    [Test]
    static void N26_BondSolver_ACrackSpreadsAcrossItsOwnPlane()
    {
        // A glass column standing on its end, 3 × 6 × 3 cells, lands on the middle of its base. The crack starts in
        // the bonds just above the base and runs across that layer, so the base comes away whole. Without spreading
        // through its own plane, a crack can only hop from bond to bond through shared pieces, so it climbs the
        // column's edges and the base never separates.
        Sim.Reset();
        BreakGraph column = Graphs.Grid(3, 6, 3, new Vector3(0.08f, 0.3f, 0.08f), new Vector3Int(3, 6, 3));
        var s = new BondSolver(column, Glue(falloff: 0.1f, crackShare: 0.5f));
        Vector3 p = new Vector3(0f, -0.15f, 0f);
        var layer = new List<int>();
        float need = 0f;
        for (int i = 0; i < column.bonds.Length; i++)
        {
            BreakGraph.Bond b = column.bonds[i];
            if (Mathf.Abs(b.normal.y) < 0.9f || Mathf.Abs(b.centroid.y + 0.1f) > 0.001f) continue;
            layer.Add(i);
            float reach = Mathf.Exp(-(b.centroid - p).sqrMagnitude / (0.1f * 0.1f));
            if (Mathf.Abs(b.centroid.x) < 0.001f && Mathf.Abs(b.centroid.z) < 0.001f) need = Graphs.Impulse(s, 1f, p, i) / reach;
        }
        T.Check(layer.Count == 9 && need > 0f, $"(the layer above the base has 9 bonds: {layer.Count})");

        // Just enough to break the middle bond of that layer outright.
        s.ApplyHit(p, need * 1.02f, 0f);
        int broken = layer.Count(i => s.IsBroken(i));
        T.Check(broken == 9, $"the crack runs across the whole layer ({broken} of 9 bonds)");
        T.Check(s.GroupOf(0) != s.GroupOf(column.pieces.Length - 1), "the base comes away from the rest");

        // A strip one cell wide has no plane to spread through, so the crack only runs on along it (as in N08).
        BreakGraph strip = Graphs.Grid(16, 1, 1, new Vector3(0.8f, 0.05f, 0.006f), new Vector3Int(16, 1, 1));
        var runs = new BondSolver(strip, Glue(falloff: 0.06f, crackShare: 0.5f));
        runs.ApplyHit(strip.bonds[0].centroid, Graphs.Impulse(runs, 1.5f, strip.bonds[0].centroid), 0f);
        T.Check(runs.BrokenBonds == 2, $"along a strip the crack still runs to just the next bond ({runs.BrokenBonds})");
    }

    [Test]
    static void N08_BondSolver_GlassCracksFurtherThanWood()
    {
        Sim.Reset();
        BreakGraph pane = Graphs.Pane(1.0f, 0.6f, 0.006f, 20, 12);
        var glass = new BondSolver(pane, Glue(falloff: 0.06f, crackShare: 0.5f));
        var glassNoCracks = new BondSolver(pane, Glue(falloff: 0.06f, crackShare: 0f));
        var wood = new BondSolver(pane, Glue(falloff: 0.03f, crackShare: 0.2f));
        float j = Graphs.Impulse(glass, 5f, Vector3.zero);
        glass.ApplyHit(Vector3.zero, j, 0f);
        glassNoCracks.ApplyHit(Vector3.zero, j, 0f);
        wood.ApplyHit(Vector3.zero, j, 0f);
        T.Check(wood.BrokenBonds > 0, $"the hit breaks wood too ({wood.BrokenBonds})");
        T.Check(glass.BrokenBonds > wood.BrokenBonds, $"glass breaks more bonds than wood ({glass.BrokenBonds} > {wood.BrokenBonds})");

        // Crack growth carries the break past where the hit itself reached, outward.
        T.Check(glass.BrokenBonds > glassNoCracks.BrokenBonds, $"cracks add to the break ({glass.BrokenBonds} > {glassNoCracks.BrokenBonds})");
        double direct = 0, grown = 0; int nDirect = 0, nGrown = 0;
        for (int i = 0; i < pane.bonds.Length; i++)
        {
            if (!glass.IsBroken(i)) continue;
            float d = pane.bonds[i].centroid.magnitude;
            if (glassNoCracks.IsBroken(i)) { direct += d; nDirect++; } else { grown += d; nGrown++; }
        }
        T.Check(nGrown > 0 && grown / nGrown > direct / nDirect, $"the crack-grown bonds lie further out ({grown / Math.Max(1, nGrown):F3} m > {direct / Math.Max(1, nDirect):F3} m)");

        // Along a strip one cell wide, a crack runs on from where the hit broke it.
        BreakGraph strip = Graphs.Grid(16, 1, 1, new Vector3(0.8f, 0.05f, 0.006f), new Vector3Int(16, 1, 1));
        var runs = new BondSolver(strip, Glue(falloff: 0.06f, crackShare: 0.5f));
        var stays = new BondSolver(strip, Glue(falloff: 0.06f, crackShare: 0f));
        float js = Graphs.Impulse(runs, 1.5f, strip.bonds[0].centroid);
        runs.ApplyHit(strip.bonds[0].centroid, js, 0f);
        stays.ApplyHit(strip.bonds[0].centroid, js, 0f);
        T.Check(stays.BrokenBonds == 1 && runs.BrokenBonds == 2 && runs.IsBroken(1), $"the crack runs on to the next bond ({runs.BrokenBonds} vs {stays.BrokenBonds})");
    }

    [Test]
    static void N09_BondSolver_IsFastAndDoesNotAllocate()
    {
        Sim.Reset();
        BreakGraph g = Graphs.Grid(6, 4, 3, new Vector3(0.3f, 0.2f, 0.15f), new Vector3Int(2, 2, 3));
        T.Check(g.pieces.Length == 72, "72 pieces");
        var s = new BondSolver(g, Glue());
        var rng = new System.Random(7);
        Vector3 RandomPoint() => new Vector3((float)(rng.NextDouble() - 0.5) * 0.3f, (float)(rng.NextDouble() - 0.5) * 0.2f, (float)(rng.NextDouble() - 0.5) * 0.15f);
        float cap = s.Capacity(0);
        s.ApplyHit(RandomPoint(), 2f * cap, 0.01f);                    // first hit may build lazy tables
        s.Reset();
        var points = new Vector3[1000];
        var impulses = new float[1000];
        for (int i = 0; i < points.Length; i++) { points[i] = RandomPoint(); impulses[i] = (float)rng.NextDouble() * 4f * cap; }
        var watch = new System.Diagnostics.Stopwatch();               // made before measuring: it's a class
        long before = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        int broken = 0;
        for (int i = 0; i < points.Length; i++)
        {
            if (i % 25 == 0) s.Reset();
            broken += s.ApplyHit(points[i], impulses[i], 0.01f).bondsBroken;
        }
        watch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        double perHit = watch.Elapsed.TotalMilliseconds / points.Length;
        T.Check(broken > 0, $"the hits break bonds ({broken})");
        T.Check(perHit < 0.5, $"under 0.5 ms a hit (got {perHit:F4} ms)");
        T.Check(allocated == 0, $"no allocation after the first hit (got {allocated} bytes)");
    }
}

// Task 2.3: groups, momentum shares, anchors, dust and kinds.
static class N_Glue_Groups
{
    static GlueParams Glue(float dustVolume = 0f, float falloff = 0.05f, float crackShare = 0.5f)
        => new GlueParams { strength = 1e4f, falloff = falloff, crackShare = crackShare, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, dustVolume = dustVolume, glassBondFactor = 0.3f };

    /// <summary>Four 10 cm cubes in a row; bond i joins cells i and i+1.</summary>
    static BreakGraph Row(int n = 4) => Graphs.Grid(n, 1, 1, new Vector3(0.1f * n, 0.1f, 0.1f), new Vector3Int(n, 1, 1));

    /// <summary>Break exactly one bond with a hit right on it.</summary>
    static HitOutcome Snap(BondSolver s, int bond)
    {
        HitOutcome o = s.ApplyHit(s.Graph.bonds[bond].centroid, Graphs.Impulse(s, 1.2f, s.Graph.bonds[bond].centroid, bond), 0f);
        T.Check(s.IsBroken(bond), $"bond {bond} snapped");
        return o;
    }

    [Test]
    static void N25_ASliverFace_IsNoWeakLink()
    {
        // Voronoi cuts leave slivers: faces a thousandth the size of their neighbours. A hit is a stress on the material
        // there, so a sliver takes the same damage a full face in its place would: it is no weak link.
        Sim.Reset();
        BreakGraph full = Row(5), sliver = Row(5);
        sliver.bonds[1].area *= 1e-4f;
        var a = new BondSolver(full, Glue());
        var b = new BondSolver(sliver, Glue());
        a.ApplyHit(full.bonds[1].centroid, 50f, 0f);
        b.ApplyHit(sliver.bonds[1].centroid, 50f, 0f);
        T.Check(a.Health(1) < 1f, $"the hit hurts the face ({a.Health(1):F3})");
        T.Near(b.Health(1), a.Health(1), 1e-4f, "and hurts the sliver in its place exactly as much");
    }

    /// <summary>The smallest impulse (N·s) at the block's middle that parts it, to within 2%.</summary>
    static float PartingImpulse(BreakGraph g, GlueParams glue)
    {
        float lo = 1e-3f, hi = 1e4f;
        for (int i = 0; i < 60 && hi > 1.02f * lo; i++)
        {
            float mid = Mathf.Sqrt(lo * hi);
            var s = new BondSolver(g, glue);
            if (s.ApplyHit(Vector3.zero, mid, 0f).groupsAfter > 1) hi = mid; else lo = mid;
        }
        return hi;
    }

    [Test]
    static void N26_HowFinelyAnItemIsCut_DoesntChangeHowHardItIs()
    {
        // The same 20 × 10 × 10 cm glass block, cut by the pipeline into 2 pieces or into 128: equally hard to break.
        Sim.Reset();
        var size = new Vector3(0.2f, 0.1f, 0.1f);
        GlueParams glue = Glue(); glue.falloff = 0.3f; glue.crackShare = 0f;
        float coarse = PartingImpulse(Graphs.Grid(2, 1, 1, size, new Vector3Int(2, 1, 1)), glue);
        float fine = PartingImpulse(Graphs.Grid(8, 4, 4, size, new Vector3Int(8, 4, 4)), glue);
        T.Note($"parting impulse: 2 pieces {coarse:F2} N·s, 128 pieces {fine:F2} N·s");
        T.Check(fine >= 0.67f * coarse && fine <= 1.5f * coarse, "the finely cut block is within half again of the coarse one");
    }

    [Test]
    static void N10_BondSolver_FindsGroupsHeaviestFirst()
    {
        Sim.Reset();
        var s = new BondSolver(Row(), Glue());
        T.Check(s.GroupCount == 1, "intact: one group");
        Snap(s, 2);                                                   // between cells 3 and 4
        T.Check(s.BrokenBonds == 1 && s.GroupCount == 2, $"one cut, two groups ({s.BrokenBonds} broken, {s.GroupCount} groups)");
        T.Check(s.GroupOf(0) == s.GroupOf(1) && s.GroupOf(1) == s.GroupOf(2) && s.GroupOf(3) != s.GroupOf(0), "cells 1–3 together, cell 4 alone");
        var groups = new List<PieceGroupInfo>();
        s.CollectGroups(groups);
        T.Check(groups.Count == 2, "two infos");
        T.Check(groups[0].pieces.Count == 3 && groups[1].pieces.Count == 1 && groups[1].pieces[0] == 3, "the heavier comes first");
        T.Near(groups[0].massFraction, 0.75f, 1e-5f, "three quarters of the mass");
        T.Near(groups[0].volume, 3e-3f, 1e-8f, "three litres");
        T.Near((groups[0].centroid - new Vector3(-0.05f, 0f, 0f)).magnitude, 0f, 1e-5f, "centroid of cells 1–3");
        T.Check(groups[0].id == s.GroupOf(0) && groups[1].id == s.GroupOf(3), "ids match GroupOf");

        // Collecting again reuses the same objects (pooled inside the solver).
        PieceGroupInfo first = groups[0];
        s.CollectGroups(groups);
        T.Check(groups.Count == 2 && ReferenceEquals(groups[0], first), "pooled");
    }

    [Test]
    static void N11_BondSolver_MomentumSharesAddUpToAtMostOne()
    {
        Sim.Reset();
        var s = new BondSolver(Row(), Glue());
        Snap(s, 1);                                                   // two equal halves: cells 1–2 and 3–4
        int left = s.GroupOf(0), right = s.GroupOf(3);
        foreach (Vector3 p in new[] { new Vector3(0.15f, 0f, 0f), Vector3.zero, new Vector3(-0.2f, 0.05f, 0f), new Vector3(1f, 0f, 0f) })
            foreach (float r in new[] { 0f, 0.02f, 0.2f })
            {
                float sum = s.GroupShare(left, p, r) + s.GroupShare(right, p, r);
                T.Check(sum <= 1f + 1e-5f && sum >= 0f, $"shares at {p} r {r} add up to {sum} ≤ 1");
            }
        Vector3 nearRight = new Vector3(0.15f, 0f, 0f);               // cell 4's centre
        T.Check(s.GroupShare(right, nearRight, 0.01f) > s.GroupShare(left, nearRight, 0.01f), "the half nearer the hit gets more");
        // One piece at the hit point with all the mass would get k = λ²/(λ²+r²).
        var whole = new BondSolver(Graphs.Grid(1, 1, 1, new Vector3(0.1f, 0.1f, 0.1f), new Vector3Int(1, 1, 1)), Glue());
        T.Near(whole.GroupShare(0, Vector3.zero, 0.05f), 0.5f, 1e-5f, "k at the centre");
    }

    [Test]
    static void N12_BondSolver_AnchorsHoldTheirGroup()
    {
        Sim.Reset();
        // A wall: three columns wide, two rows deep along z; the back row (z = 1) is bolted to the wall.
        BreakGraph wall = Graphs.Grid(3, 1, 2, new Vector3(0.3f, 0.1f, 0.2f), new Vector3Int(3, 1, 2));
        for (int i = 0; i < wall.pieces.Length; i++) wall.pieces[i].anchor = i % 2 == 1;
        var s = new BondSolver(wall, Glue());
        // Break off the front-left cell (piece 0): its bonds to piece 2 (x) and piece 1 (z).
        for (int b = 0; b < wall.bonds.Length; b++)
            if (wall.bonds[b].a == 0 || wall.bonds[b].b == 0) { s.ApplyHit(wall.bonds[b].centroid, Graphs.Impulse(s, 1.2f, wall.bonds[b].centroid, b), 0f); }
        T.Check(s.GroupOf(0) != s.GroupOf(1), $"piece 0 came off ({s.GroupCount} groups)");
        var groups = new List<PieceGroupInfo>();
        s.CollectGroups(groups);
        PieceGroupInfo off = groups.Find(g => g.pieces.Contains(0)), rest = groups.Find(g => g.pieces.Contains(1));
        T.Check(!off.anchored, "the broken-off piece falls");
        T.Check(rest.anchored, "the rest stays on the wall");
    }

    [Test]
    static void N13_BondSolver_TinyGroupsAreDust()
    {
        Sim.Reset();
        var s = new BondSolver(Row(), Glue(dustVolume: 2e-3f));       // each cell is 1 litre
        Snap(s, 2);
        var groups = new List<PieceGroupInfo>();
        s.CollectGroups(groups);
        T.Check(groups[1].dust && groups[1].pieces.Count == 1, "a one-litre group under the 2-litre dust size is dust");
        T.Check(!groups[0].dust, "the three-litre group isn't");
    }

    /// <summary>A 95% body with five 1% chips glued round one corner.</summary>
    static BreakGraph Chipped()
    {
        var g = ScriptableObject.CreateInstance<BreakGraph>();
        g.material = RealMaterial.Porcelain;
        g.size = new Vector3(0.3f, 0.3f, 0.3f);
        var pieces = new BreakGraph.Piece[6];
        pieces[0] = new BreakGraph.Piece { name = "body", centroid = Vector3.zero, volume = 0.95e-3f, massFraction = 0.95f, material = RealMaterial.Porcelain };
        var bonds = new BreakGraph.Bond[5];
        for (int i = 1; i <= 5; i++)
        {
            var at = new Vector3(0.1f, 0.1f, 0.1f) + 0.004f * new Vector3(i - 3, (i % 2) - 0.5f, 0f);
            pieces[i] = new BreakGraph.Piece { name = "chip" + i, centroid = at * 1.1f, volume = 0.01e-3f, massFraction = 0.01f, material = RealMaterial.Porcelain };
            bonds[i - 1] = new BreakGraph.Bond { a = 0, b = i, area = 1e-4f, centroid = at, normal = at.normalized };
        }
        g.pieces = pieces;
        g.bonds = bonds;
        return g;
    }

    [Test]
    static void N14_BondSolver_NamesTheKindOfBreak()
    {
        Sim.Reset();
        // None: nothing broke.
        var row = new BondSolver(Row(), Glue());
        T.Check(row.ApplyHit(Vector3.zero, Graphs.Impulse(row, 0.05f, Vector3.zero), 0f).kind == BreakKind.None, "None");

        // Crack: a ring of four cells loses one bond and is still one piece.
        var ring = new BondSolver(Graphs.Grid(2, 2, 1, new Vector3(0.2f, 0.2f, 0.1f), new Vector3Int(2, 2, 1)), Glue(crackShare: 0f));
        HitOutcome crack = ring.ApplyHit(ring.Graph.bonds[0].centroid, Graphs.Impulse(ring, 1.2f, ring.Graph.bonds[0].centroid), 0f);
        T.Check(crack.bondsBroken == 1 && crack.groupsAfter == 1 && crack.kind == BreakKind.Crack, $"Crack ({crack.kind}, {crack.bondsBroken} broken)");

        // Chip: five chips holding 5% of the volume between them — still a chip, not a shatter.
        var chipped = new BondSolver(Chipped(), Glue());
        HitOutcome chip = chipped.ApplyHit(new Vector3(0.1f, 0.1f, 0.1f), Graphs.Impulse(chipped, 5f, new Vector3(0.1f, 0.1f, 0.1f)), 0f);
        T.Check(chip.bondsBroken == 5 && chip.groupsAfter == 6 && chip.kind == BreakKind.Chip, $"Chip ({chip.kind}, {chip.groupsAfter} groups)");

        // Split: a row of four snaps in the middle: one new group, half the volume.
        var halves = new BondSolver(Row(), Glue());
        HitOutcome split = Snap(halves, 1);
        T.Check(split.groupsAfter == 2 && split.kind == BreakKind.Split, $"Split ({split.kind})");

        // Shatter by count: a row of five loses all four bonds at once.
        var five = new BondSolver(Row(5), Glue(falloff: 0.5f, crackShare: 0f));
        HitOutcome burst = five.ApplyHit(Vector3.zero, Graphs.Impulse(five, 10f, Vector3.zero), 0f);
        T.Check(burst.groupsAfter == 5 && burst.kind == BreakKind.Shatter, $"Shatter: 4 new groups ({burst.kind}, {burst.groupsAfter} groups)");

        // Shatter by size: a row of three loses both bonds; the largest part left is a third.
        var three = new BondSolver(Row(3), Glue(falloff: 0.5f, crackShare: 0f));
        HitOutcome thirds = three.ApplyHit(Vector3.zero, Graphs.Impulse(three, 10f, Vector3.zero), 0f);
        T.Check(thirds.groupsAfter == 3 && thirds.kind == BreakKind.Shatter, $"Shatter: largest left under 50% ({thirds.kind})");

        // A later hit that breaks nothing is None, even on an item already in pieces.
        T.Check(halves.ApplyHit(Vector3.zero, Graphs.Impulse(halves, 0.05f, Vector3.zero), 0f).kind == BreakKind.None, "a tap on the halves: None");
    }
}

// Task 3.1: group bodies, budgets and pools in the DebrisManager.
static class N_Glue_Debris
{
    static DebrisManager Debris => Sim.FindAll<DebrisManager>().Single();

    /// <summary>A body for one piece of a set, placed where the piece is, as Breakable will do.</summary>
    static PieceGroup Lift(DebrisManager debris, FragmentSet set, int piece)
    {
        Fragment f = set.PieceAt(piece);
        PieceGroup g = debris.SpawnGroup(null, piece, set.PieceMassInSetFrame(f, 0.05f), BodyClass.SmallDebris);
        if (g == null) return null;
        g.transform.SetPositionAndRotation(set.transform.position, set.transform.rotation);
        g.AddPiece(f);
        return g;
    }

    static Transform Spot(string name, Vector3 at)
    {
        var go = new GameObject(name);
        go.transform.position = at;
        return go.transform;
    }

    [Test]
    static void N16_DebrisManager_GroupBudget_OldestShrinkFirst()
    {
        Room.Build();
        DebrisManager debris = Debris;
        FragmentSet prefab = Fixtures.MakeGridSet("n16", new Vector3(0.3f, 0.3f, 0.3f), new Vector3Int(3, 3, 3));
        Sim.Run(1f);                                                     // pools warm
        T.Check(debris.GroupsCreated == debris.GroupPoolSize, $"the group pool is prewarmed ({debris.GroupsCreated} of {debris.GroupPoolSize})");
        debris.awakeBodiesOverride = 10;

        FragmentSet set = debris.TakeSet(prefab, null);
        set.ActivateAsPieces(Spot("n16 spot", new Vector3(0f, 2f, 0f)));
        var spawned = new List<PieceGroup>();
        for (int i = 0; i < 15; i++)
        {
            spawned.Add(Lift(debris, set, i));
            T.Check(debris.LiveCount <= 10, $"live groups never exceed the budget ({debris.LiveCount} after {i + 1})");
            Sim.Step();
        }
        T.Check(spawned.All(g => g != null), "every spawn got a body");
        T.Check(spawned.Take(5).All(g => g.state != PieceGroup.State.Live) && spawned.Skip(5).All(g => g.state == PieceGroup.State.Live),
            "the five oldest made room for the newest");
        Sim.Run(1f);
        T.Check(debris.LiveCount == 10 && Enumerable.Range(0, 5).All(i => !set.PieceAt(i).gameObject.activeSelf), "the evicted pieces have shrunk away");

        // The per-frame cap: one frame hands out at most NewBodiesPerFrame bodies.
        debris.awakeBodiesOverride = 0;
        debris.ClearAll();
        int got = 0;
        var sets = new List<FragmentSet>();
        for (int k = 0; k < 4; k++)
        {
            FragmentSet s = debris.TakeSet(prefab, null);
            s.ActivateAsPieces(Spot("n16 cap " + k, new Vector3(k, 2f, 1f)));
            sets.Add(s);
            for (int i = 0; i < 27; i++) if (Lift(debris, s, i) != null) got++;
        }
        T.Check(got == LevelBudgets.NewBodiesPerFrame && debris.NewBodiesThisFrame == got, $"108 asked for in one frame, {got} given (cap {LevelBudgets.NewBodiesPerFrame})");
        Sim.Step();
        T.Check(debris.NewBodiesThisFrame == 0, "the cap resets next frame");
        T.Check(debris.GroupsCreated == debris.GroupPoolSize, "and no group body was created after the prewarm");
    }

    [Test]
    static void N23_DebrisManager_SetsArePooledPerPrefab_NothingInstantiated()
    {
        Room.Build();
        DebrisManager debris = Debris;
        FragmentSet prefab = Fixtures.MakeGridSet("coupe", new Vector3(0.1f, 0.15f, 0.1f), new Vector3Int(2, 2, 2));
        var spots = new List<Transform>();
        for (int i = 0; i < 30; i++)
        {
            spots.Add(Spot("coupe " + i, new Vector3(i * 0.2f, 1.5f, 2f)));
            debris.Prewarm(prefab, 1, spots[i].position);
        }
        Sim.Run(3f);
        List<FragmentSet> pooled() => Sim.FindAll<FragmentSet>().Where(s => s.SourcePrefab == prefab).ToList();
        T.Check(LevelBudgets.PooledSetsPerPrefab == 16 && pooled().Count == 16, $"30 breakables share 16 prewarmed sets ({pooled().Count})");
        int setsBefore = Sim.FindAll<FragmentSet>().Count, piecesBefore = Sim.FindAll<Fragment>().Count, groupsBefore = debris.GroupsCreated;

        var taken = new List<FragmentSet>();
        for (int i = 0; i < 30; i++)
        {
            FragmentSet set = debris.TakeSet(prefab, null);
            T.Check(set != null, $"break {i + 1} gets a set");
            set.ActivateAsPieces(spots[i]);
            Lift(debris, set, 0);
            taken.Add(set);
            T.Check(pooled().Count(s => s.InUse) <= 16, $"no more than 16 sets live ({pooled().Count(s => s.InUse)} at break {i + 1})");
            if (i == 15) T.Check(taken[0].recycling && taken[0].PieceAt(0).Group != null && taken[0].PieceAt(0).Group.state == PieceGroup.State.Shrinking,
                "taking the last free set starts the oldest set shrinking away");
            if (i == 16) T.Check(ReferenceEquals(set, taken[0]) && taken.Count(s => ReferenceEquals(s, set)) == 2, "the 17th break reuses the first set");
            Sim.Run(2f / 30f);
        }
        Sim.Run(1f);
        T.Check(Sim.FindAll<FragmentSet>().Count == setsBefore && Sim.FindAll<Fragment>().Count == piecesBefore && debris.GroupsCreated == groupsBefore,
            "breaking all 30 over 2 s instantiated nothing");
    }
}

// Task 3.2: Breakable on the glue path.
static class N_Glue_Import
{
    [Test]
    static void N25_Importer_MakesAGraphAssetFromBreakJson_AndReportsBadFiles()
    {
        Sim.Reset();
        FakeProject.Reset();
        if (!AssetDatabase.IsValidFolder("Assets/_Tests")) AssetDatabase.CreateFolder("Assets", "_Tests");
        string dir = Path.Combine(FakeProject.KitRoot, "Tools", "Verification", "Tests", "Fixtures");
        BreakGraph g = RageRoom.EditorTools.BreakGraphImporter.EnsureGraph(Path.Combine(dir, "cube8.break.json"), "Assets/_Tests/cube8_Graph.asset", out string error);
        T.Check(error == null && g != null && g.pieces.Length == 8, $"cube8 imports ({error})");
        T.Check(AssetDatabase.LoadAssetAtPath<BreakGraph>("Assets/_Tests/cube8_Graph.asset") == g, "and is saved as an asset");
        BreakGraph again = RageRoom.EditorTools.BreakGraphImporter.EnsureGraph(Path.Combine(dir, "cube8.break.json"), "Assets/_Tests/cube8_Graph.asset", out error);
        T.Check(again == g && error == null, "importing again updates the same asset");
        T.Check(RageRoom.EditorTools.BreakGraphImporter.EnsureGraph(Path.Combine(dir, "disconnected.break.json"), "Assets/_Tests/bad_Graph.asset", out error) == null
                && error != null && error.Contains("separate groups"), $"a bad file is refused with the reason ({error})");
        T.Check(RageRoom.EditorTools.BreakGraphImporter.EnsureGraph(Path.Combine(dir, "missing.break.json"), "Assets/_Tests/none_Graph.asset", out error) == null
                && error != null && error.Contains("missing.break.json"), $"a missing file names the file ({error})");
        T.Check(AssetDatabase.LoadAssetAtPath<BreakGraph>("Assets/_Tests/bad_Graph.asset") == null, "nothing is saved for a bad file");
    }
}

static class N_Glue_Breakable
{
    static DebrisManager Debris => Sim.FindAll<DebrisManager>().Single();

    static void Setup()
    {
        Room.Build();
        Fixtures.Reset();
    }

    /// <summary>A hit with no impulse of its own (the physics engine has applied it), as a collision is.</summary>
    static ImpactInfo Knock(Vector3 point, float j) => new ImpactInfo { point = point, normal = Vector3.up, damageImpulse = j, source = ImpactSource.Environment };

    /// <summary>A weapon hit: impulse J along -normal.</summary>
    static ImpactInfo Strike(Vector3 point, Vector3 j) => new ImpactInfo { point = point, normal = -j.normalized, impulse = j, damageImpulse = j.magnitude, source = ImpactSource.Tool };

    static List<PieceGroup> GroupsOf(Breakable b) => Sim.FindAll<PieceGroup>().Where(g => g.state == PieceGroup.State.Live && g.Owner == b).ToList();

    /// <summary>A row of n 10 cm cells along x (bond i joins cells i and i+1), 1 kg, glue that only breaks the bond it's hit on.</summary>
    static Breakable Row(string name, int n, Vector3 at, int[] anchors = null)
        => Fixtures.MakeGridBreakable(name, new Vector3(0.1f * n, 0.1f, 0.1f), new Vector3Int(n, 1, 1), Fixtures.Glue(100f, 0.01f), at, 1f, anchors);

    /// <summary>World point of bond i's centre, while the item is whole.</summary>
    static Vector3 BondPoint(Breakable b, int bond) => b.transform.TransformPoint(b.graph.bonds[bond].centroid);

    /// <summary>J that breaks exactly one bond of a Row when struck on it: 1.2 × its capacity (100 × 0.01).</summary>
    const float Snap = 1.2f;

    [Test]
    static void N15_Breakable_ThirtyBreaksInOneFrame_StayInBudget()
    {
        Setup();
        DebrisManager debris = Debris;
        BreakableMaterialProfile glue = Fixtures.Glue(10f, 0.5f, 0f, 0f);
        var all = new List<Breakable>();
        for (int i = 0; i < 30; i++)
            all.Add(Fixtures.MakeGridBreakable("glass block", new Vector3(0.2f, 0.2f, 0.2f), new Vector3Int(2, 2, 2), glue, new Vector3(-2f + (i % 6) * 0.4f, 1f + (i / 6) * 0.3f, 2f)));
        Sim.Run(2f);                                                    // prewarm (16 sets of the shared prefab, the group pool)
        int groupsBefore = debris.GroupsCreated, setsBefore = Sim.FindAll<FragmentSet>().Count;
        float dusted = 0f;
        debris.Dusted += (p, prof, v) => dusted += v;

        Sim.Step();
        int frame = Time.frameCount;
        foreach (Breakable b in all) b.ApplyImpact(Knock(b.transform.position, 50f));   // every bond of every block breaks
        T.Check(Time.frameCount == frame, "all 30 in one frame");
        // Count bodies handed out, not bodies still live: blocks 17-30 reclaim the sets (and so the groups) of blocks 1-14.
        int taken = debris.NewBodiesThisFrame;
        T.Check(taken > 0 && taken <= LevelBudgets.NewBodiesPerFrame, $"at most {LevelBudgets.NewBodiesPerFrame} group bodies in a frame ({taken})");
        T.Check(Sim.FindAll<PieceGroup>().Count(g => g.state == PieceGroup.State.Live) == debris.LiveCount, "live groups match the manager's count");
        T.Check(all.Count(b => b.IsBroken) >= 16, "the blocks broke (16 have sets; the rest reclaim older ones)");
        // 8 cells each: one keeps the block's own body, 7 want new bodies.
        float cell = 0.001f;
        int wanted = 7 * 30;
        T.Near(dusted, (wanted - taken) * cell, 1e-6f, $"every group over the cap became dust of its own volume ({wanted - taken} groups)");
        Sim.Run(1f);
        T.Check(debris.GroupsCreated == groupsBefore && Sim.FindAll<FragmentSet>().Count == setsBefore, "nothing created or destroyed after the prewarm");
        T.Check(Sim.Errors.Count == 0, "no exception or error");
    }

    [Test]
    static void N17_Breakable_FirstSeparation_IsSeamless()
    {
        Setup();
        Breakable b = Fixtures.MakeGridBreakable("box", new Vector3(0.2f, 0.2f, 0.2f), new Vector3Int(2, 2, 2), Fixtures.Glue(10f, 0.5f), new Vector3(0.5f, 1.2f, 1f), 1f);
        b.transform.rotation = Quaternion.Euler(0f, 30f, 10f);
        Sim.Run(0.5f);
        Vector3 position = b.transform.position;
        Quaternion rotation = b.transform.rotation;
        b.ApplyImpact(Knock(position, 50f));
        FragmentSet set = Sim.FindAll<FragmentSet>().Single(s => s.InUse && s.Owner == b);
        foreach (Fragment f in set.Fragments)
        {
            Vector3 want = position + rotation * b.graph.pieces[f.PieceIndex].centroid;
            T.Near((f.transform.position - want).magnitude, 0f, 1e-4f, $"piece {f.PieceIndex} is where it was in the whole box");
            T.Check(Quaternion.Angle(f.transform.rotation, rotation) <= 0.01f, $"and turned the same way");
        }
        T.Check(!b.GetComponent<BoxCollider>().enabled && !b.GetComponent<MeshRenderer>().enabled, "the whole box's collider and renderer are off");
        float mass = b.Body.mass + GroupsOf(b).Sum(g => g.Body.mass);
        T.Near(mass, 1f, 0.01f, "the groups weigh what the box did");
    }

    [Test]
    static void N18_Breakable_GroupsRideOnBodies_HeaviestKeepsTheOwn()
    {
        Setup();
        // A row of 12: snapping the last bond chips off 1/12 (8%), a chip; snapping bond 5 then splits it.
        Breakable row = Row("row12", 12, new Vector3(0f, 1.2f, 1f));
        Sim.Run(0.5f);
        int broken = 0;
        var kinds = new List<BreakKind>();
        row.Broken += (x, i) => broken++;
        row.Separated += (x, e) => kinds.Add(e.kind);
        row.ApplyImpact(Knock(BondPoint(row, 10), Snap));
        T.Check(kinds.SequenceEqual(new[] { BreakKind.Chip }) && !row.IsBroken && broken == 0, $"a chip ({string.Join(",", kinds)}) leaves it unbroken");
        PieceGroup chip = GroupsOf(row).Single();
        T.Check(chip.Pieces.Count == 1 && chip.Pieces[0].PieceIndex == 11, "the chip is the last cell, on its own body");
        T.Near(chip.Body.mass, 1f / 12f, 1e-4f, "weighing its share");
        T.Near(row.Body.mass, 11f / 12f, 1e-4f, "the rest keeps the row's own body, with the rest of the mass");

        row.ApplyImpact(Knock(BondPoint(row, 5), Snap));
        T.Check(kinds.Last() == BreakKind.Split && row.IsBroken && broken == 1, "a split breaks it, and Broken fires");
        PieceGroup half = GroupsOf(row).Single(g => g != chip);
        T.Check(half.Pieces.Count == 5 && half.Pieces.All(f => f.PieceIndex >= 6 && f.PieceIndex <= 10), "cells 7–11 ride on one new body");
        T.Check(half.Pieces.All(f => f.PieceCollider.attachedRigidbody == half.Body), "sharing its Rigidbody (a compound collider)");
        var parts = half.Pieces.Select(f => f.Set.PieceMassInSetFrame(f, 1f / 12f)).ToList();
        MassProperties combined = MassProperties.Combine(parts);
        T.Near(half.Body.mass, combined.mass, 1e-5f, "its mass is the pieces' combined");
        T.Near((half.Body.centerOfMass - combined.centerOfMass).magnitude, 0f, 1e-5f, "and so is its centre of mass");
        T.Check(row.Body.mass > half.Body.mass, "the heavier half (6 cells) kept the row's body");
        row.ApplyImpact(Knock(BondPoint(row, 2), Snap));
        T.Check(broken == 1, "Broken fires once");

        // With an anchor, the anchored group keeps the body (kinematic) even when it is the lighter part.
        Breakable shelf = Row("shelf", 4, new Vector3(1f, 1.2f, 1f), new[] { 3 });
        Sim.Run(0.5f);
        shelf.ApplyImpact(Knock(BondPoint(shelf, 2), Snap));
        PieceGroup fell = GroupsOf(shelf).Single();
        T.Check(fell.Pieces.Count == 3 && !fell.Body.isKinematic, "the three free cells fall as a new body");
        T.Check(shelf.Body.isKinematic && shelf.GetComponentsInChildren<Fragment>().Single().PieceIndex == 3, "the anchored cell keeps the shelf's body, held in place");
    }

    [Test]
    static void N19_Breakable_HittingAGroupSplitsItFurther()
    {
        Setup();
        Breakable row = Row("row4", 4, new Vector3(0f, 1.2f, 1f));
        Sim.Run(0.5f);
        Vector3 bond0 = BondPoint(row, 0);
        row.ApplyImpact(Knock(BondPoint(row, 1), Snap));
        PieceGroup half = GroupsOf(row).Single();
        T.Check(half.Pieces.Select(f => f.PieceIndex).OrderBy(i => i).SequenceEqual(new[] { 0, 1 }) || half.Pieces.Select(f => f.PieceIndex).OrderBy(i => i).SequenceEqual(new[] { 2, 3 }), "two halves");
        bool leftFlew = half.Pieces.Any(f => f.PieceIndex == 0);
        Vector3 at = leftFlew ? half.transform.TransformPoint(row.graph.bonds[0].centroid) : bond0;
        T.Check(Breakable.Of(half.Pieces[0].PieceCollider) == row, "the half still belongs to the row");
        row.ApplyImpact(Knock(at, Snap));
        T.Check(row.Solver.GroupCount == 3 && row.Solver.IsBroken(0), $"the owner's solver split the half again ({row.Solver.GroupCount} groups)");
        T.Check(GroupsOf(row).Count == 2, "and the new part has a body of its own");
        T.Check(!row.Solver.IsBroken(2), "the other half's bond wasn't touched");
    }

    [Test]
    static void N43_WithCrackArrest_ABlowTwiceTheLimitCracksAndStops_AHardOneRunsOn()
    {
        Sim.Reset();
        BreakGraph pane = Graphs.Pane(1.0f, 0.6f, 0.006f, 20, 12);
        GlueParams runs = new GlueParams { strength = 1e4f, falloff = 0.06f, crackShare = 0.5f, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, glassBondFactor = 0.3f };
        GlueParams arrests = runs; arrests.crackArrest = 1f;
        var free = new BondSolver(pane, runs);
        int nearest = Enumerable.Range(0, pane.bonds.Length).OrderBy(i => pane.bonds[i].centroid.sqrMagnitude).First();
        Vector3 p = pane.bonds[nearest].centroid;
        float j = Graphs.Impulse(free, 2f, p, nearest);
        free.ApplyHit(p, j, 0f);
        var stops = new BondSolver(pane, arrests);
        stops.ApplyHit(p, j, 0f);
        T.Check(stops.BrokenBonds >= 1, $"twice the limit: it cracks ({stops.BrokenBonds})");
        T.Check(stops.BrokenBonds < free.BrokenBonds, $"and the crack stops short ({stops.BrokenBonds}) where one without arrest runs on ({free.BrokenBonds})");
        var hard = new BondSolver(pane, arrests);
        hard.ApplyHit(p, 3f * j, 0f);
        T.Check(hard.BrokenBonds > stops.BrokenBonds, $"a blow three times as hard runs further ({hard.BrokenBonds})");
    }

    [Test]
    static void N44_ABlowOnACrackDrivesItOn_IntoTheWholeGlueAroundIt()
    {
        Sim.Reset();
        BreakGraph pane = Graphs.Pane(1.0f, 0.6f, 0.006f, 20, 12);
        GlueParams g = new GlueParams { strength = 1e4f, falloff = 0.06f, crackShare = 0.5f, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, glassBondFactor = 0.3f, crackArrest = 1f };
        var s = new BondSolver(pane, g);
        int nearest = Enumerable.Range(0, pane.bonds.Length).OrderBy(i => pane.bonds[i].centroid.sqrMagnitude).First();
        Vector3 p = pane.bonds[nearest].centroid;
        float j = Graphs.Impulse(s, 1.05f, p, nearest);
        s.ApplyHit(p, j, 0f);
        int first = s.BrokenBonds;
        s.ApplyHit(p, 0.8f * j, 0f);
        T.Check(s.BrokenBonds > first, $"a softer blow on the crack still lengthens it ({first} -> {s.BrokenBonds})");
    }

    [Test]
    static void N42_AHitThatOnlyWeakensTheGlue_LeavesAGrowingCrackWhereItLanded_UntilItComesApart()
    {
        // Glass that's hit hard but not hard enough shows a small crack exactly there; more blows there grow it, and the
        // one that finally snaps the glue takes the cracks away with the whole pane (spec §6.13, the glass floor).
        Setup();
        Breakable b = Row("cracking pane", 3, new Vector3(0f, 1f, 2f), new[] { 0, 1, 2 });
        b.profile.crackDecalPrefab = new GameObject("Crack");
        Vector3 at = BondPoint(b, 0);
        Sim.Run(0.5f);
        Vector3 local = b.transform.InverseTransformPoint(at);
        float full = b.Solver.Capacity(0) / (b.Solver.StressPerImpulse(local, 0f) * b.Solver.Area(0)); // J that just breaks bond 0

        b.ApplyImpact(Knock(at, full * 0.03f));
        T.Check(b.CrackCount == 0, "a tap that barely loads the glue leaves no mark");

        b.ApplyImpact(Knock(at, full * 0.3f));
        T.Check(b.Solver.BrokenBonds == 0 && b.CrackCount == 1, $"a blow at 30% of the glue's strength cracks it without breaking it ({b.Solver.BrokenBonds} bonds broken, {b.CrackCount} cracks)");
        Transform crack = b.transform.Cast<Transform>().First(t => t.name.StartsWith("Crack"));
        T.Near((crack.position - at).magnitude, 0f, 0.01f, "the crack is exactly where it was hit");
        float first = crack.localScale.x;

        b.ApplyImpact(Knock(at + new Vector3(0f, 0.003f, 0f), full * 0.3f));
        T.Check(b.CrackCount == 1 && crack.localScale.x > first * 1.1f, $"another blow on the same spot grows that crack ({first:F3} → {crack.localScale.x:F3}) instead of adding one");

        b.ApplyImpact(Knock(at, full * 0.5f));
        T.Check(b.Solver.BrokenBonds == 1, "the damage added up: the next blow snaps the glue there");
        T.Check(b.CrackCount == 0, "and once it's in pieces the cracks go with the whole pane");
    }

    [Test]
    static void N20_Breakable_ResetToStart_MakesItWhole()
    {
        Setup();
        Breakable b = Fixtures.MakeGridBreakable("box", new Vector3(0.2f, 0.2f, 0.2f), new Vector3Int(2, 2, 2), Fixtures.Glue(10f, 0.5f), new Vector3(0f, 1.2f, 1f), 1f);
        Sim.Run(0.5f);
        Vector3 start = b.transform.position;
        b.ApplyImpact(Knock(start, 50f));
        b.Body.position += Vector3.right;
        b.transform.position += Vector3.right;
        Sim.Run(0.3f);
        T.Check(b.IsBroken && GroupsOf(b).Count > 0, "broken into groups");
        b.ResetToStart();
        T.Check(!b.IsBroken && (b.transform.position - start).magnitude < 1e-5f, "whole again, where it started");
        T.Check(Enumerable.Range(0, b.graph.bonds.Length).All(i => b.Solver.Health(i) == 1f) && b.Damage01 == 0f, "every bond healed");
        T.Check(GroupsOf(b).Count == 0, "no live groups");
        T.Check(Sim.FindAll<FragmentSet>().All(s => s.Owner != b && !(s.InUse && s.Owner == b)), "its set is back in the pool");
        T.Check(b.GetComponent<BoxCollider>().enabled && b.GetComponent<MeshRenderer>().enabled && b.GetComponentsInChildren<Fragment>().Length == 0, "the whole box is back, with no pieces on it");
        T.Near(b.Body.mass, 1f, 1e-5f, "at its full mass");
        b.ApplyImpact(Knock(b.transform.position, 50f));
        T.Check(b.IsBroken, "and it can break again");
    }

    [Test]
    static void N21_Breakable_MomentumGoesToTheGroups()
    {
        Setup();
        // A weapon: the shares of J add up to at most J, and the group nearest the hit gets the most.
        Breakable b = Fixtures.MakeGridBreakable("box", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(10f, 0.5f), new Vector3(0f, 1.2f, 1f), 1f);
        Sim.Run(0.5f);
        Vector3 at = b.transform.TransformPoint(new Vector3(-0.2f, 0f, 0f));       // the left end
        var j = new Vector3(0f, 0f, 4f);
        b.ApplyImpact(Strike(at, j));
        var bodies = GroupsOf(b).Select(g => g.Body).Append(b.Body).ToList();
        T.Check(bodies.Count == 4, $"four groups ({bodies.Count})");
        Sim.SimulateStep(); // PhysX applies the blow in the next simulation step
        float sum = bodies.Sum(r => (r.linearVelocity * r.mass).magnitude);
        T.Check(sum <= j.magnitude + 1e-4f && sum > 0.1f * j.magnitude, $"Σ|Δp| = {sum:F3} ≤ |J| = {j.magnitude}");
        Rigidbody nearest = bodies.OrderBy(r => (r.worldCenterOfMass - at).magnitude).First();
        T.Check(bodies.All(r => r == nearest || (r.linearVelocity * r.mass).magnitude < (nearest.linearVelocity * nearest.mass).magnitude), "the nearest group gets the largest share");

        // A collision: each group keeps the body's velocity at its centre, v + ω × r.
        Breakable c = Fixtures.MakeGridBreakable("falling box", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(10f, 0.5f), new Vector3(2f, 1.2f, 1f), 1f);
        Sim.Run(0.5f);
        var v = new Vector3(0.5f, -3f, 0f);
        var w = new Vector3(0f, 0f, 2f);
        c.Body.linearVelocity = v;
        c.Body.angularVelocity = w;
        Vector3 centre = c.Body.worldCenterOfMass;
        c.ApplyImpact(Knock(c.transform.position + Vector3.down * 0.05f, 50f));
        foreach (PieceGroup g in GroupsOf(c))
        {
            Vector3 expect = v + Vector3.Cross(w, g.Body.worldCenterOfMass - centre);
            T.Near((g.Body.linearVelocity - expect).magnitude, 0f, 1e-3f, "a group keeps the velocity it had as part of the box");
            T.Near((g.Body.angularVelocity - w).magnitude, 0f, 1e-4f, "and its spin");
        }
        // With impactSplash, a fall also sprays sideways along the surface it hit (3.2's splash, kept).
        Breakable d = Fixtures.MakeGridBreakable("splashing box", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(10f, 0.5f), new Vector3(3f, 1.2f, 1f), 1f);
        d.profile.impactSplash = 0.5f;
        Sim.Run(0.5f);
        d.Body.linearVelocity = new Vector3(0f, -3f, 0f);
        d.ApplyImpact(new ImpactInfo { point = d.transform.position + Vector3.down * 0.05f, normal = Vector3.up, damageImpulse = 50f, approachSpeed = 3f, source = ImpactSource.Environment });
        T.Check(GroupsOf(d).Any(g => Mathf.Abs(g.Body.linearVelocity.x) > 0.3f), "a fall sprays the pieces sideways");
    }

    [Test]
    static void N22_Breakable_Of_FindsTheOwner()
    {
        Setup();
        Breakable row = Row("row4", 4, new Vector3(0f, 1.2f, 1f));
        Sim.Run(0.5f);
        T.Check(Breakable.Of(row.GetComponent<Collider>()) == row, "from the whole object's collider");
        row.ApplyImpact(Knock(BondPoint(row, 1), Snap));
        PieceGroup half = GroupsOf(row).Single();
        T.Check(Breakable.Of(half.Pieces[0].PieceCollider) == row, "from a piece on a group body");
        Fragment kept = row.GetComponentsInChildren<Fragment>().First();
        T.Check(Breakable.Of(kept.PieceCollider) == row, "from a piece on the object's own body");
        T.Check(Breakable.Of(Sim.Find("Steel Throwing Wall").GetComponent<Collider>()) == null, "and nothing from a wall");
    }

    [Test]
    static void N27_ACollision_DamagesByItsPeakForce()
    {
        Setup();
        Breakable row = Fixtures.MakeGridBreakable("row4 drop", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(100f, 0.05f), new Vector3(0f, 3f, 1f), 0.5f);
        Sim.Run(0.6f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Collider>();   // fixed: no rigidbody
        Vector3 bottom = row.transform.position + Vector3.down * 0.05f;
        var hit = new Collision
        {
            m_Impulse = Vector3.zero, m_RelativeVelocity = new Vector3(0f, 4.4f, 0f), m_Collider = floor,
            m_Contacts = new[] { new ContactPoint { m_Point = bottom, m_Normal = Vector3.up, m_OtherCollider = floor } },
        };
        float damage = -1f, factor = -1f, mass = row.Body.mass;
        row.Damaged += (b, info) => { damage = info.damageImpulse; factor = info.peakFactor; };
        row.OnPartCollision(hit, row.Body);
        float raw = mass * 4.4f * ImpactPhysics.HardnessFactor(ImpactSurface.HardnessOf(floor), row.profile.hardness);
        T.Near(damage, raw, 1e-4f * raw, "the damage impulse is the blow itself (sounds, haptics and old-style breakables read it)");
        float expected = ImpactPhysics.FractureImpulse(1f, mass, 4.4f);
        T.Near(factor, expected, 1e-4f, $"and the glue takes it at its peak force: × {factor:F3}");
    }

    /// <summary>The peak-force factor one bat sweep gives a fresh 0.5 kg row struck at <paramref name="along"/> (m from its middle).</summary>
    static float BatPeakFactor(float along)
    {
        Setup();
        Breakable row = Fixtures.MakeGridBreakable("row4 peak", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(100f, 0.05f), new Vector3(0f, 1.2f, 1f), 0.5f);
        Sim.Run(0.5f);
        MeleeWeapon bat = Room.Swing.Current;
        Vector3 p = row.transform.position + new Vector3(along, 0f, 0f);
        Vector3 offset = bat.strikePoints[1].position - bat.transform.position;
        bat.transform.position = p + new Vector3(0f, 0f, -0.4f) - offset;
        bat.BeginStrike();
        bat.transform.position = p + new Vector3(0f, 0f, 0.4f) - offset;
        float factor = -1f;
        row.Damaged += (b, info) => factor = info.peakFactor;
        bat.Sweep(1f / 60f, out _);
        bat.EndStrike();
        return factor;
    }

    [Test]
    static void N30_APeakForce_UsesTheWholeItemsMass_WhereverTheBatLands()
    {
        // Calibration (X03-X11) and every fall score the peak force by the whole item's mass; a strike near the end of
        // a light item must not count harder just because the item spins away more easily there.
        float middle = BatPeakFactor(0f), end = BatPeakFactor(0.17f);
        T.Check(middle > 0f && end > 0f, $"both strikes load the glue (× {middle:F3} in the middle, × {end:F3} at the end)");
        T.Near(end, middle, 0.01f * middle, $"the same swing peaks the same wherever it lands (× {middle:F3} vs × {end:F3})");
    }

    [Test]
    static void N28_ABatStrike_DamagesByItsPeakForce()
    {
        Setup();
        Breakable row = Fixtures.MakeGridBreakable("row4 bat", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(100f, 0.05f), new Vector3(0f, 1.2f, 1f), 0.5f);
        Sim.Run(0.5f);
        MeleeWeapon bat = Room.Swing.Current;
        Vector3 p = row.transform.position;
        Vector3 offset = bat.strikePoints[1].position - bat.transform.position;
        bat.transform.position = p + new Vector3(0f, 0f, -0.4f) - offset;
        bat.BeginStrike();
        bat.transform.position = p + new Vector3(0f, 0f, 0.4f) - offset;
        Room.Hits.Clear();
        float damage = -1f, factor = -1f;
        row.Damaged += (b, info) => { damage = info.damageImpulse; factor = info.peakFactor; };
        bat.Sweep(1f / 60f, out _);
        bat.EndStrike();
        MeleeHit hit = Room.Hits.FirstOrDefault(h => h.breakable == row);
        T.Check(hit.breakable == row, "the swing strikes the row");
        float raw = hit.impulse * ImpactPhysics.HardnessFactor(bat.hardness, row.profile.hardness);
        T.Near(damage, raw, 1e-4f * raw, "the damage impulse is the blow itself");
        T.Check(factor > 1.2f, $"and a fast swing on a 0.5 kg row loads the glue at its peak force (× {factor:F2})");
    }

    [Test]
    static void N29_TheMaterialThatTakesABlow_IsTheItemsMassOverItsDensity()
    {
        // A stand-in shape (a solid box for a hollow bottle) has the wrong volume; the glass really there is mass ÷ density.
        Setup();
        BreakGraph g = Graphs.Grid(4, 1, 1, new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1));
        var glue = new GlueParams { strength = 1e4f, falloff = 0.3f, crackShare = 0f, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, glassBondFactor = 0.3f };
        var solid = new BondSolver(g, glue);
        var hollow = new BondSolver(g, glue);
        hollow.SetMaterialVolume(0.1f * solid.MaterialVolume);
        float perSolid = solid.StressPerImpulse(Vector3.zero, 0f), perHollow = hollow.StressPerImpulse(Vector3.zero, 0f);
        T.Near(perHollow, 10f * perSolid, 1e-3f * perHollow, "a tenth of the material takes ten times the stress");

        Breakable row = Fixtures.MakeGridBreakable("row4 mass", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(1e4f, 0.05f), new Vector3(0f, 3f, 1f), 0.5f);
        float expected = 0.5f / MaterialTable.Density(row.Solver.Graph.material);
        T.Near(row.Solver.MaterialVolume, expected, 1e-4f * expected, $"a breakable's solver works on its mass ÷ density ({expected * 1e6f:F0} cm³)");
    }

    [Test]
    static void N24_Bat_StrikesAPieceOnAGroup_AndSplitsThatGroup()
    {
        Setup();
        // Glue that spreads a blow over about 5 cm, as a bat's head does: one bond per strike, struck on it.
        Breakable row = Fixtures.MakeGridBreakable("row4 wide", new Vector3(0.4f, 0.1f, 0.1f), new Vector3Int(4, 1, 1), Fixtures.Glue(100f, 0.05f), new Vector3(0f, 1.2f, 1f), 1f);
        Sim.Run(0.5f);
        row.ApplyImpact(Knock(BondPoint(row, 1), Snap));
        PieceGroup half = GroupsOf(row).Single();
        Fragment target = half.Pieces[0];
        Vector3 p = (half.Pieces[0].transform.position + half.Pieces[1].transform.position) * 0.5f; // the group's own bond

        // Carry the bat's middle strike point straight across the row, through that bond.
        MeleeWeapon bat = Room.Swing.Current;
        Vector3 from = p + new Vector3(0f, 0f, -0.4f), to = p + new Vector3(0f, 0f, 0.4f);
        Vector3 offset = bat.strikePoints[1].position - bat.transform.position;
        bat.transform.position = from - offset;
        bat.BeginStrike();
        bat.transform.position = to - offset;
        Room.Hits.Clear();
        float radius = -1f;
        row.Damaged += (b, info) => radius = info.contactRadius;
        bat.Sweep(1f / 60f, out _);
        bat.EndStrike();

        T.Near(radius, bat.strikeRadius, 1e-6f, "the blow is spread over the bat head's size");
        MeleeHit hit = Room.Hits.FirstOrDefault(h => h.collider == target.PieceCollider);
        T.Check(hit.collider != null, "the swing strikes the piece on the group body");
        T.Check(hit.breakable == row, "and knows which object it belongs to");
        T.Check(hit.broke && GroupsOf(row).Count == 2, $"a full swing splits that group ({GroupsOf(row).Count} groups)");
        T.Check(Sim.Errors.Count == 0, "no exception or error");
    }
}
