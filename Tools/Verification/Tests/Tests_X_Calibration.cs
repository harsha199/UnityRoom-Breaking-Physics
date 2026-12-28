using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

/// <summary>
/// Calibration against a second physics engine (spec §6.13). The game's own numbers (every material value and pair, and
/// each calibration item's mass, balance, inertia and collision hulls as ItemBuilder makes them from the real meshes) are
/// exported for Tools/PhysicsCheck, which runs the §6.13 cases in Bullet and writes out/results.json.
/// </summary>
static class X_Calibration
{
    const string WriteVariable = "RAGEROOM_WRITE_EXPORTS";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static string CheckFolder => Path.Combine(FakeProject.KitRoot, "Tools", "PhysicsCheck");

    static JsonElement Calibration()
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(CheckFolder, "calibration.json"))).RootElement;

    static string N(float f) => float.IsFinite(f) ? f.ToString("G7", Inv) : throw new ArgumentException("not a finite number");
    static string V(Vector3 v) => $"[{N(v.x)}, {N(v.y)}, {N(v.z)}]";
    static string Q(Quaternion q) => $"[{N(q.x)}, {N(q.y)}, {N(q.z)}, {N(q.w)}]";
    static string S(string s) => JsonSerializer.Serialize(s);

    static string MaterialsJson()
    {
        var sb = new StringBuilder();
        sb.Append("{\n  \"comment\": \"Written by test X01 from MaterialTable: the game's values, used by run_checks.py.\",\n  \"materials\": [\n");
        IReadOnlyList<RealMaterial> all = MaterialTable.All;
        for (int i = 0; i < all.Count; i++)
            sb.Append($"    {{\"name\": {S(all[i].ToString())}, \"density\": {N(MaterialTable.Density(all[i]))}, " +
                      $"\"bounceOnConcrete\": {N(MaterialTable.BounceOnConcrete(all[i]))}}}{(i + 1 < all.Count ? "," : "")}\n");
        sb.Append("  ],\n  \"pairs\": [\n");
        var rows = new List<string>();
        foreach (RealMaterial a in all)
            foreach (RealMaterial b in all)
            {
                ContactPair p = MaterialTable.Pair(a, b);
                rows.Add($"    {{\"a\": {S(a.ToString())}, \"b\": {S(b.ToString())}, \"staticFriction\": {N(p.staticFriction)}, " +
                         $"\"dynamicFriction\": {N(p.dynamicFriction)}, \"bounce\": {N(p.bounce)}, \"rollingResistance\": {N(p.rollingResistance)}}}");
            }
        sb.Append(string.Join(",\n", rows)).Append("\n  ]\n}\n");
        return sb.ToString();
    }

    static string ItemsJson(List<string> ids, out List<string> problems)
    {
        problems = new List<string>();
        var rows = new List<string>();
        foreach (string id in ids)
        {
            string manifestPath = RealMeshes.ManifestPath(id);
            if (!RealMeshes.Import(id)) { problems.Add($"{id}: no manifest or no data/meshes/{id}.obj (run export_meshes.py)"); continue; }
            if (!ItemBuilder.TryLoad(manifestPath, out ModelManifest m, out string error)) { problems.Add($"{id}: {error}"); continue; }
            GameObject prefab = ItemBuilder.EnsureItem(m, out _, out string problem);
            if (prefab == null || problem != null) { problems.Add($"{id}: {problem ?? "not built"}"); continue; }

            var body = prefab.GetComponent<Rigidbody>();
            var hulls = prefab.GetComponentsInChildren<MeshCollider>(true).Select(c => c.gameObject.name).ToList();
            SphereCollider sphere = prefab.GetComponentInChildren<SphereCollider>(true);
            if (body == null || (hulls.Count == 0 && sphere == null)) { problems.Add($"{id}: no rigidbody or no collider"); continue; }
            var row = new StringBuilder();
            row.Append($"    {{\"id\": {S(id)}, \"realMaterial\": {S(m.realMaterial)}, \"kind\": {S(m.kind)}, \"mass\": {N(body.mass)}, ");
            row.Append($"\"massRange\": [{N(m.massRange[0])}, {N(m.massRange[1])}], ");
            row.Append($"\"centerOfMass\": {V(body.centerOfMass)}, \"inertiaTensor\": {V(body.inertiaTensor)}, ");
            row.Append($"\"inertiaTensorRotation\": {Q(body.inertiaTensorRotation)}, ");
            row.Append($"\"boundsMin\": {V(m.boundsMin)}, \"boundsMax\": {V(m.boundsMax)}, ");
            if (sphere != null)
                row.Append($"\"shape\": \"sphere\", \"radius\": {N(sphere.radius)}, \"centre\": {V(sphere.center)}, \"mesh\": {S("meshes/" + id + ".obj")}, \"hulls\": [], ");
            else
                row.Append($"\"shape\": \"hull\", \"mesh\": {S("meshes/" + id + ".obj")}, \"hulls\": [{string.Join(", ", hulls.Select(S))}], ");
            row.Append($"\"rolls\": {(m.rolls ? "true" : "false")}, \"rollRadius\": {N(m.rollRadius)}, \"dragCd\": {N(m.dragCd)}, \"dragArea\": {N(m.dragArea)}");
            if (m.weapon != null) row.Append($", \"grip\": {V(m.weapon.grip)}, \"sweetSpot\": {V(m.weapon.sweetSpot)}");
            row.Append('}');
            rows.Add(row.ToString());
        }
        return "{\n  \"comment\": \"Written by test X01: each calibration item as the game builds it (Unity axes).\",\n  \"items\": [\n"
               + string.Join(",\n", rows) + "\n  ]\n}\n";
    }

    /// <summary>Writes the file when RAGEROOM_WRITE_EXPORTS=1; otherwise checks it says exactly what it would write.</summary>
    static void ExportOrCompare(string relative, string content)
    {
        string path = Path.Combine(CheckFolder, relative);
        if (Environment.GetEnvironmentVariable(WriteVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            T.Note($"wrote {relative}");
        }
        T.Check(File.Exists(path) && File.ReadAllText(path) == content,
            $"Tools/PhysicsCheck/{relative} holds the game's current numbers (if not: {WriteVariable}=1 dotnet run ... -- X01, then run_checks.py)");
    }

    [Test]
    static void X01_TheGamesOwnNumbers_AreWhatBulletUses()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);

        List<string> ids = Calibration().GetProperty("items").EnumerateArray().Select(e => e.GetString()).ToList();
        string items = ItemsJson(ids, out List<string> problems);
        foreach (string p in problems) T.Check(false, p);
        T.Check(problems.Count == 0, $"all {ids.Count} calibration items build from their real meshes");

        // The kit measures what the pipeline measured: the same mesh, the same density, the same range.
        foreach (JsonElement item in JsonDocument.Parse(items).RootElement.GetProperty("items").EnumerateArray())
        {
            string id = item.GetProperty("id").GetString();
            ItemBuilder.TryLoad(RealMeshes.ManifestPath(id), out ModelManifest m, out _);
            float mass = item.GetProperty("mass").GetSingle();
            T.Check(Math.Abs(mass - m.massKg) <= 0.05f * m.massKg, $"{id}: the kit's {mass:F3} kg is within 5% of the pipeline's {m.massKg:F3} kg");
            float[] inertia = item.GetProperty("inertiaTensor").EnumerateArray().Select(e => e.GetSingle()).ToArray();
            T.Check(inertia.All(i => i > 0f), $"{id}: a real inertia tensor");
        }

        ExportOrCompare(Path.Combine("data", "materials.json"), MaterialsJson());
        ExportOrCompare(Path.Combine("data", "items.json"), items);
    }

    [Test]
    static void X02_BulletsResults_CoverEveryCase_WithFiniteNumbers()
    {
        List<string> cases = Calibration().GetProperty("cases").EnumerateArray().Select(e => e.GetString()).ToList();
        string path = Path.Combine(CheckFolder, "out", "results.json");
        T.Check(File.Exists(path), "out/results.json exists (run_checks.py writes it)");
        if (!File.Exists(path)) return;

        JsonElement root;
        try { root = JsonDocument.Parse(File.ReadAllText(path)).RootElement; }
        catch (JsonException e) { T.Check(false, $"results.json is valid JSON with no NaN or infinity ({e.Message})"); return; }
        T.Check(root.GetProperty("engine").GetString() is "bullet" or "mujoco", "it names the engine");
        JsonElement results = root.GetProperty("cases");
        string[] fields = { "target", "peakImpulse", "contactPointLocal", "impactSpeed", "distance", "maxDisplacement", "fell" };
        foreach (string id in cases)
        {
            T.Check(results.TryGetProperty(id, out JsonElement c), $"case {id} has a result");
            if (c.ValueKind != JsonValueKind.Object) continue;
            foreach (string f in fields) T.Check(c.TryGetProperty(f, out _), $"{id}: {f}");
            T.Check(AllFinite(c), $"{id}: every number is finite");
            if (!c.TryGetProperty("target", out JsonElement target) || c.GetProperty("peakImpulse").GetDouble() <= 0) continue;

            // The point is where the item was struck, in the item's own frame at that moment: it lies on the item.
            ItemBuilder.TryLoad(RealMeshes.ManifestPath(target.GetString()), out ModelManifest m, out _);
            Vector3 point = ToVector(c.GetProperty("contactPointLocal"));
            const float slack = 0.02f;
            bool inside = m != null
                && point.x >= m.boundsMin.x - slack && point.x <= m.boundsMax.x + slack
                && point.y >= m.boundsMin.y - slack && point.y <= m.boundsMax.y + slack
                && point.z >= m.boundsMin.z - slack && point.z <= m.boundsMax.z + slack;
            T.Check(inside, $"{id}: the contact point {point} lies on {target.GetString()}");
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // X03–X13: the §6.13 breaking cases. Each feeds Bullet's peak impulse and contact point into the real glue graph of
    // the real item, built by ItemBuilder from its real meshes, the way Breakable.OnPartCollision scores a hit:
    // damage = FractureImpulse(max(peak impulse, reduced mass × closing speed)) × HardnessFactor(striker, target).
    // ---------------------------------------------------------------------------------------------------------------

    static JsonElement s_results;
    static readonly Dictionary<string, GameObject> s_prefabs = new Dictionary<string, GameObject>();

    internal static JsonElement Result(string caseId)
    {
        if (s_results.ValueKind != JsonValueKind.Object)
            s_results = JsonDocument.Parse(File.ReadAllText(Path.Combine(CheckFolder, "out", "results.json"))).RootElement.GetProperty("cases");
        return s_results.GetProperty(caseId);
    }

    internal static float F(JsonElement c, string field) => c.GetProperty(field).GetSingle();

    /// <summary>A clean project in play mode: each case test starts here.</summary>
    internal static void Begin()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
        s_prefabs.Clear();
        Sim.NewScene();
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
    }

    /// <summary>A fresh instance of a calibration item, as the game spawns it (Awake has made its glue solver).</summary>
    internal static GameObject Spawn(string id)
    {
        if (!s_prefabs.TryGetValue(id, out GameObject prefab) || prefab == null)
        {
            T.Check(RealMeshes.Import(id), $"{id}: real meshes exported");
            ItemBuilder.TryLoad(RealMeshes.ManifestPath(id), out ModelManifest m, out _);
            prefab = ItemBuilder.EnsureItem(m, out _, out string problem);
            T.Check(prefab != null && problem == null, $"{id} builds ({problem})");
            s_prefabs[id] = prefab;
        }
        return UnityEngine.Object.Instantiate(prefab);
    }

    internal static Breakable SpawnBreakable(string id)
    {
        Breakable b = Spawn(id).GetComponent<Breakable>();
        T.Check(b != null && b.Solver != null, $"{id} has a glue graph");
        return b;
    }

    internal static float Mass(GameObject item) => item.GetComponent<Rigidbody>().mass;
    static float HardnessOf(GameObject item) => ImpactSurface.HardnessOf(item.GetComponentInChildren<Collider>());

    /// <summary>One collision, scored the way Breakable.OnPartCollision scores it.</summary>
    static HitOutcome Collide(Breakable target, JsonElement c, float strikerHardness, float otherMass)
    {
        float reduced = ImpactPhysics.ReducedMass(Mass(target.gameObject), otherMass), v = F(c, "impactSpeed");
        float impulse = ImpactPhysics.FractureImpulse(Mathf.Max(F(c, "peakImpulse"), reduced * v), reduced, v);
        float damage = impulse * ImpactPhysics.HardnessFactor(strikerHardness, target.profile.hardness);
        HitOutcome o = target.Solver.ApplyHit(ToVector(c.GetProperty("contactPointLocal")), damage, 0f);
        s_kit = KitLine(target, damage, o);
        T.Note($"{target.name}: {s_kit}");
        return o;
    }

    /// <summary>A full bat swing (17 m/s at the bat's effective mass), scored the way MeleeWeapon scores a strike.</summary>
    static HitOutcome BatSwing(Breakable target, JsonElement c)
    {
        MeleeWeapon bat = Spawn("baseball_bat").GetComponentInChildren<MeleeWeapon>(true);
        float hardness = bat != null ? bat.hardness : 0.75f;
        float radius = bat != null ? bat.strikeRadius : 0.035f;
        float reduced = ImpactPhysics.ReducedMass(Mass(target.gameObject), F(c, "batEffectiveMass")), v = F(c, "impactSpeed");
        float impulse = ImpactPhysics.FractureImpulse(Mathf.Max(F(c, "peakImpulse"), reduced * v), reduced, v);
        float damage = impulse * ImpactPhysics.HardnessFactor(hardness, target.profile.hardness);
        HitOutcome o = target.Solver.ApplyHit(ToVector(c.GetProperty("contactPointLocal")), damage, radius);
        s_kit = KitLine(target, damage, o);
        T.Note($"{target.name}: bat {s_kit}");
        return o;
    }

    /// <summary>What the kit made of the last scored hit: its damage impulse and the break it caused.</summary>
    static string s_kit;

    static string KitLine(Breakable target, float damage, HitOutcome o)
        => $"{damage.ToString("F2", Inv)} N·s → {(o.kind == BreakKind.None ? "holds" : o.kind.ToString())}, {o.bondsBroken}/{target.Solver.Graph.bonds.Length} bonds, {o.groupsAfter} part{(o.groupsAfter == 1 ? "" : "s")}";

    static float Concrete => MaterialTable.Hardness(RealMaterial.Concrete);
    static float Tile => MaterialTable.Hardness(RealMaterial.Tile);
    const float Floor = float.PositiveInfinity;

    [Test]
    static void X03_AWineBottle_Survives30cm_AndBreaksFrom1m()
    {
        Begin();
        HitOutcome low = Collide(SpawnBreakable("wine_bottle_a"), Result("drop_bottle_0.3m"), Concrete, Floor);
        Judge(low.groupsAfter == 1, "drop_bottle_0.3m", "dropped 30 cm onto concrete, it stays in one piece", s_kit);
        HitOutcome high = Collide(SpawnBreakable("wine_bottle_a"), Result("drop_bottle_1m"), Concrete, Floor);
        Judge(high.groupsAfter > 1, "drop_bottle_1m", "dropped 1 m onto concrete, it breaks", s_kit);
    }

    [Test]
    static void X04_ATumblerKnockedOffATable_Breaks()
    {
        Begin();
        HitOutcome o = Collide(SpawnBreakable("tumbler"), Result("tumbler_off_table"), Concrete, Floor);
        Judge(o.groupsAfter > 1, "tumbler_off_table", "a tumbler off a 75 cm table onto concrete breaks", s_kit);
    }

    [Test]
    static void X05_APlateDroppedFlatOntoTile_Breaks()
    {
        Begin();
        HitOutcome o = Collide(SpawnBreakable("dinner_plate"), Result("plate_flat_1m_tile"), Tile, Floor);
        Judge(o.groupsAfter > 1, "plate_flat_1m_tile", "a dinner plate dropped flat from 1 m onto tile breaks", s_kit);
    }

    [Test]
    static void X06_AKnuckleTap_DoesNothingToGlassOrCeramic()
    {
        Begin();
        // 0.05 kg of knuckle at 2 m/s, as hard as the item itself (no softening), at the middle of every piece.
        float tap = ImpactPhysics.FractureImpulse(0.05f * 2f, 0.05f, 2f);
        foreach (string id in new[] { "wine_bottle_a", "tumbler", "dinner_plate", "wine_glass", "coupe", "window_pane",
                                      "ceramic_vase_01", "antique_ceramic_vase_01" })
        {
            Breakable b = SpawnBreakable(id);
            BondSolver solver = b.Solver;
            int bonds = solver.Graph.bonds.Length;
            bool untouched = true;
            for (int i = 0; i < solver.PieceCount && untouched; i++)
            {
                solver.Reset();
                solver.ApplyHit(solver.PieceCentroid(i), tap, 0f);
                for (int k = 0; k < bonds; k++) untouched &= solver.Health(k) >= 1f;
            }
            Judge(untouched, "", $"{id}: a knuckle tap anywhere leaves every bond at full health",
                  $"{tap.ToString("F2", Inv)} N·s at each of {solver.PieceCount} pieces → {(untouched ? "no bond weakened" : "a bond weakened")}");
        }
    }

    [Test]
    static void X07_AFullBatSwing_ShattersAVase()
    {
        Begin();
        foreach (string id in new[] { "swing_vase_terracotta", "swing_vase_porcelain" })
        {
            JsonElement c = Result(id);
            HitOutcome o = BatSwing(SpawnBreakable(c.GetProperty("target").GetString()), c);
            Judge(o.kind == BreakKind.Shatter, id, $"one full bat swing shatters the {c.GetProperty("target").GetString()}", s_kit);
        }
    }

    [Test]
    static void X08_AStone_BreaksAPaneAt15_AndCracksItAtMostAt5()
    {
        Begin();
        GameObject stone = Spawn("stone_b");
        float hard = HardnessOf(stone);
        JsonElement fast = Result("stone_pane_15"), slow = Result("stone_pane_5");
        HitOutcome a = Collide(SpawnBreakable("window_pane"), fast, hard, F(fast, "throwerMass"));
        Judge(a.groupsAfter > 1, "stone_pane_15", "a 0.4 kg stone at 15 m/s breaks the pane", s_kit);
        HitOutcome b = Collide(SpawnBreakable("window_pane"), slow, hard, F(slow, "throwerMass"));
        Judge(b.groupsAfter == 1, "stone_pane_5", "at 5 m/s it cracks the pane at most", s_kit);
    }

    [Test]
    static void X09_AFootball_DoesntBreakThePane_ButKnocksAWineGlassOver()
    {
        Begin();
        float soft = HardnessOf(Spawn("football"));
        JsonElement c = Result("football_pane_15");
        HitOutcome o = Collide(SpawnBreakable("window_pane"), c, soft, F(c, "throwerMass"));
        Judge(o.groupsAfter == 1, "football_pane_15", "a football at 15 m/s doesn't break the pane", s_kit);
        bool fell = Result("football_wine_glass_15").GetProperty("fell").GetBoolean();
        Judge(fell, "football_wine_glass_15", "it knocks a wine glass over", fell ? "knocked over (Bullet)" : "still standing (Bullet)");
    }

    [Test]
    static void X10_AWatermelon_CracksFrom1m_AndSplitsFrom2m()
    {
        Begin();
        HitOutcome low = Collide(SpawnBreakable("watermelon"), Result("watermelon_1m"), Concrete, Floor);
        Judge(low.kind == BreakKind.Crack, "watermelon_1m", "a watermelon dropped 1 m onto concrete cracks", s_kit);
        HitOutcome high = Collide(SpawnBreakable("watermelon"), Result("watermelon_2m"), Concrete, Floor);
        Judge(high.kind == BreakKind.Split, "watermelon_2m", "dropped 2 m, it splits open", s_kit);
    }

    [Test]
    static void X11_ABatCracksAWatermelonOpen_AKatanaCutsItInHalf()
    {
        Begin();
        // The bat lands on the melon's side, as it did on the vase: same swing, same effective mass and speed.
        JsonElement swing = Result("swing_vase_terracotta");
        Breakable melon = SpawnBreakable("watermelon");
        ItemBuilder.TryLoad(RealMeshes.ManifestPath("watermelon"), out ModelManifest m, out _);
        Vector3 side = new Vector3(0f, (m.boundsMin.y + m.boundsMax.y) * 0.5f, m.boundsMin.z);
        float reduced = ImpactPhysics.ReducedMass(Mass(melon.gameObject), F(swing, "batEffectiveMass")), v = F(swing, "impactSpeed");
        float damage = ImpactPhysics.FractureImpulse(Mathf.Max(reduced * v, F(swing, "peakImpulse")), reduced, v)
                       * ImpactPhysics.HardnessFactor(0.75f, melon.profile.hardness);
        HitOutcome o = melon.Solver.ApplyHit(side, damage, 0.035f);
        float share = (float)melon.Solver.BrokenBonds / melon.Solver.Graph.bonds.Length;
        Judge(o.kind == BreakKind.Split || (o.kind == BreakKind.Crack && share >= 0.3f), "swing_vase_terracotta",
              "one full bat swing cracks a watermelon open (the vase swing's bat)", KitLine(melon, damage, o));

        Breakable whole = SpawnBreakable("watermelon");
        Vector3 middle = (m.boundsMin + m.boundsMax) * 0.5f;
        var req = new CutRequest { point = whole.transform.TransformPoint(middle), planeNormal = Vector3.right,
                                   bladeVelocity = Vector3.down * 25f, effectiveMass = 0.5f, swingId = 1 };
        bool cut = whole.Cut(req, out CutResult res) && res.cut;
        Judge(cut, "", "a katana edge (0.5 kg at 25 m/s) cuts a watermelon in half",
              cut ? $"cut, {res.energyLeft.ToString("F0", Inv)} J left" : "not cut");
    }

    [Test]
    static void X12_RollsAndBounces_LookReal_InBullet()
    {
        float kept = F(Result("roll_bowling_oak_7"), "speedKept");
        float ball = F(Result("bounce_football_1m"), "reboundHeight"), baseball = F(Result("bounce_baseball_1m"), "reboundHeight");
        JsonElement bottle = Result("roll_bottle_concrete");
        // No §6.13 line judges the bottle: it is measured for the rolling sound (Milestone 9).
        Measured("roll_bottle_concrete", "a wine bottle rolled at 2 m/s across concrete",
                 $"stops after {F(bottle, "distance").ToString("F2", Inv)} m (Bullet)");
        Judge(kept >= 0.96f, "roll_bowling_oak_7", "a bowling ball keeps ≥ 96% of its speed over 10 m of oak", $"keeps {(kept * 100f).ToString("F1", Inv)}% (Bullet)");
        Judge(ball >= 0.75f * 0.75f && ball <= 0.85f * 0.85f, "bounce_football_1m", "a football dropped 1 m comes back 0.56–0.72 m (e 0.75–0.85)",
              $"comes back {ball.ToString("F2", Inv)} m (Bullet)");
        Judge(baseball >= 0.5f * 0.5f && baseball <= 0.55f * 0.55f, "bounce_baseball_1m", "a baseball dropped 1 m comes back 0.25–0.30 m (e 0.5–0.55)",
              $"comes back {baseball.ToString("F2", Inv)} m (Bullet)");
    }

    [Test]
    static void X13_EveryTowerStands_AndOneBatHitBringsItDown()
    {
        foreach (string id in new[] { "tower_3", "tower_4", "tower_5" })
        {
            JsonElement c = Result(id);
            float moved = F(c, "maxDisplacement"), down = F(c, "fallenFraction");
            Judge(moved < 0.01f && down >= 0.9f, id, $"{id.Replace("tower_", "")} tiers: stand 60 s with nothing moving 1 cm, and one bat hit brings ≥ 90% down",
                  $"moved {(moved * 1000f).ToString("F1", Inv)} mm; {(down * 100f).ToString("F0", Inv)}% down (Bullet)");
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // X24-X25: Part 2's hanging bag and the piñata's candy (plan 6.2). The stand-in has no rigid-body solver, so the kit's side is
    // what the kit decides (the blow's impulse, the pendulum's period, the materials' friction and bounce), worked through the
    // same physics; Bullet's side is a real solver running the same set-up.

    [Test]
    static void X24_ThePunchingBag_SwingsAsFarAndAsLongAsInBullet()
    {
        JsonElement bullet = Result("punching_bag_swing");
        Room.Build();
        var hookPoint = new Vector3(-1.5f, 2.6f, -1.2f);
        const float drop = 0.6f; // the layout's drop for the room's bag
        T.Check(ItemBuilder.TryLoad("Assets/Models/Modelled/punching_bag/punching_bag.model.json", out ModelManifest m, out string error), $"its manifest reads ({error})");
        GameObject prefab = SoftBuilder.EnsureHanging(m, out _, out string problem);
        T.Check(prefab != null && problem == null, $"SoftBuilder hangs the bag ({problem})");
        GameObject item = UnityEngine.Object.Instantiate(prefab);
        HangingRope rope = item.GetComponent<HangingRope>();
        rope.length = drop;
        item.transform.position = hookPoint + Vector3.down * drop - rope.loadHangPoint;
        Sim.Run(0.5f);
        Rigidbody bag = rope.load;
        Vector3 centre = bag.worldCenterOfMass;
        float d = (centre - hookPoint).magnitude;
        // Part 1's calibrated bat blow (the one Bullet's case gives it): the bat's effective mass at its sweet spot, at its tip speed,
        // on the bag's front at the height of its centre, with the Oak-on-Leather restitution and the bag's own effective mass.
        float batMass = WeaponPhysics.EffectiveMass(WeaponPhysics.BatGripInertia, WeaponPhysics.BatSweetRadius);
        ContactPair oakOnLeather = MaterialTable.Pair(RealMaterial.Oak, RealMaterial.Leather);
        Vector3 front = centre - Vector3.forward * 0.175f;
        T.Check(ImpactPhysics.ComputeStrike(batMass, Vector3.forward * WeaponPhysics.BatTipSpeed, bag, front, Vector3.back, oakOnLeather.bounce,
                    oakOnLeather.dynamicFriction, out _, out float impulse), "the bat's blow reaches the bag");
        T.Check(impulse > 0f, $"and carries {impulse:F1} N·s");

        // A struck pendulum: the blow gives its angular impulse J·d about the hook, ½ I ω² lifts it m g d (1 − cos θ); its period
        // is the kit's own, longer by the usual finite-amplitude terms.
        float g = Physics.gravity.magnitude, mass = bag.mass;
        float period0 = rope.PendulumPeriod();
        float inertia = Mathf.Pow(period0 / (2f * Mathf.PI), 2f) * mass * g * d;
        float cosTheta = Mathf.Clamp(1f - impulse * impulse * d / (2f * inertia * mass * g), -1f, 1f);
        float peak = Mathf.Acos(cosTheta) * Mathf.Rad2Deg, rad = peak * Mathf.Deg2Rad;
        float period = period0 * (1f + rad * rad / 16f + 11f * rad * rad * rad * rad / 3072f);
        float bulletPeak = F(bullet, "peakAngle"), bulletPeriod = F(bullet, "period");
        Judge(bulletPeak > 5f && Mathf.Abs(peak - bulletPeak) <= 0.10f * bulletPeak, "punching_bag_swing",
              "the full bat swing sends the bag out as far as Bullet's within 10%",
              $"kit {peak.ToString("F1", Inv)}°, Bullet {bulletPeak.ToString("F1", Inv)}°");
        Judge(bulletPeriod > 0f && Mathf.Abs(period - bulletPeriod) <= 0.05f * bulletPeriod, "punching_bag_swing",
              "and out and back past rest in Bullet's time within 5%",
              $"kit {period.ToString("F2", Inv)} s, Bullet {bulletPeriod.ToString("F2", Inv)} s");
    }

    /// <summary>What the kit's own numbers make of one candy let out above a table: ballistic fall, bounce with the pair's restitution, the pair's sliding friction.</summary>
    static (float radius, float stoppedAt) KitCandy(Vector3 p, Vector3 v, float tableRadius, float tableTop, ContactPair onTable, ContactPair onFloor, float restSpeed)
    {
        float g = Physics.gravity.magnitude, dt = 1f / 240f, t = 0f;
        for (; t < 30f; t += dt)
        {
            bool overTable = p.x * p.x + p.z * p.z < tableRadius * tableRadius;
            float surface = overTable && p.y >= tableTop - 0.05f ? tableTop : 0f;
            ContactPair pair = surface > 0f ? onTable : onFloor;
            if (p.y <= surface + 1e-4f && v.y <= 0f)
            {
                p.y = surface;
                float vh = new Vector2(v.x, v.z).magnitude;
                if (-v.y > 0.5f)
                {
                    // a bounce: the pair's restitution up, and the friction impulse over the contact trims the sliding speed
                    float trim = Mathf.Min(vh, pair.dynamicFriction * (1f + pair.bounce) * -v.y);
                    float keep = vh > 1e-5f ? (vh - trim) / vh : 0f;
                    v = new Vector3(v.x * keep, -v.y * pair.bounce, v.z * keep);
                }
                else
                {
                    v.y = 0f;
                    float slow = pair.dynamicFriction * g * dt; // sliding to a stop
                    float nv = Mathf.Max(0f, vh - slow);
                    float keep = vh > 1e-5f ? nv / vh : 0f;
                    v = new Vector3(v.x * keep, 0f, v.z * keep);
                    if (nv < restSpeed) return (new Vector2(p.x, p.z).magnitude, t);
                }
            }
            else v.y -= g * dt;
            p += v * dt;
        }
        return (new Vector2(p.x, p.z).magnitude, t);
    }

    [Test]
    static void X25_TheCandySpill_SpreadsAndSettlesAsInBullet()
    {
        Room.Build();
        CandyPool pool = CandyPool.Existing;
        T.Check(pool != null && pool.Capacity == LevelBudgets.Candy, $"the room has its candy pool ({(pool != null ? pool.Capacity : 0)} sweets)");
        var centre = new Vector3(0f, 2f, 0f);
        int out0 = pool.Release(centre, Vector3.zero, new Bounds(centre, Vector3.one * 0.3f)); // what the piñata does, with the piñata still
        T.Check(out0 == pool.Capacity, $"all {pool.Capacity} sweets come out ({out0})");
        List<CandyPiece> pieces = Sim.FindAll<CandyPiece>().Where(c => c.IsOut).ToList();
        string[] kindIds = SoftBuilder.CandyIds;
        int perKind = pieces.Count / kindIds.Length;
        var kinds = new StringBuilder();
        foreach (string id in kindIds)
        {
            ItemBuilder.TryLoad(RealMeshes.ManifestPath(id) ?? $"Assets/Models/Modelled/{id}/{id}.model.json", out ModelManifest cm, out _);
            Vector3 size = cm.boundsMax - cm.boundsMin;
            if (kinds.Length > 0) kinds.Append(",\n");
            kinds.Append($"    {S(id)}: {{\"massKg\": {N(cm.massKg)}, \"size\": {V(size)}}}");
        }
        var rows = new List<string>();
        for (int i = 0; i < pieces.Count; i++)
        {
            Rigidbody b = pieces[i].Body;
            rows.Add($"    {{\"kind\": {S(kindIds[Math.Min(i / perKind, kindIds.Length - 1)])}, \"position\": {V(b.position)}, \"rotation\": {Q(b.rotation)}, " +
                     $"\"velocity\": {V(b.linearVelocity)}, \"angularVelocity\": {V(b.angularVelocity)}}}");
        }
        ItemBuilder.TryLoad("Assets/Models/PolyHaven/round_wooden_table_01/round_wooden_table_01.model.json", out ModelManifest table, out _);
        float tableRadius = (table.boundsMax.x - table.boundsMin.x) * 0.5f, tableTop = table.boundsMax.y;
        ContactPair onTable = MaterialTable.Pair(RealMaterial.Candy, RealMaterial.Oak), onFloor = MaterialTable.Pair(RealMaterial.Candy, RealMaterial.Concrete);
        string export = "{\n  \"comment\": \"Written by test X25: the sweets as the kit's CandyPool lets them out of a piñata 2 m up, over the party table; read by run_checks.py (candy_spill).\",\n"
                        + $"  \"table\": {{\"radius\": {N(tableRadius)}, \"top\": {N(tableTop)}}},\n  \"release\": {V(centre)},\n  \"stillSpeed\": {N(pool.stillSpeed)},\n"
                        + "  \"kinds\": {\n" + kinds + "\n  },\n  \"candies\": [\n" + string.Join(",\n", rows) + "\n  ]\n}\n";
        ExportOrCompare(Path.Combine("data", "candy_release.json"), export);

        var radii = new List<float>();
        float last = 0f;
        foreach (CandyPiece c in pieces)
        {
            (float r, float stopped) = KitCandy(c.Body.position, c.Body.linearVelocity, tableRadius, tableTop, onTable, onFloor, pool.stillSpeed);
            radii.Add(r);
            last = Mathf.Max(last, stopped);
        }
        radii.Sort();
        float spread = radii[Mathf.Min(radii.Count - 1, Mathf.CeilToInt(0.9f * radii.Count) - 1)];

        JsonElement bullet = Result("candy_spill");
        float bulletSpread = F(bullet, "spreadRadius90"), bulletSettle = F(bullet, "settleTime");
        // The stand-in cannot tumble a sweet, and tumbling is most of how far a hard sweet travels (Bullet: 3.8 m if they were balls, which
        // never stop). So the kit's two numbers bracket the spill: sliding without tumbling is the least (what KitCandy works out), and the
        // most is the whole fall's energy spent skidding along the floor.
        var most = new List<float>();
        float g = Physics.gravity.magnitude;
        foreach (CandyPiece c in pieces)
        {
            Vector3 p0 = c.Body.position, v0 = c.Body.linearVelocity;
            float fall = (v0.y + Mathf.Sqrt(v0.y * v0.y + 2f * g * p0.y)) / g;
            float lateral = new Vector2(p0.x + v0.x * fall, p0.z + v0.z * fall).magnitude;
            float landing2 = v0.sqrMagnitude + 2f * g * p0.y;
            most.Add(lateral + landing2 / (2f * onFloor.dynamicFriction * g));
        }
        most.Sort();
        float upper = most[Mathf.Min(most.Count - 1, Mathf.CeilToInt(0.9f * most.Count) - 1)];
        Judge(bulletSpread >= spread && bulletSpread <= upper, "candy_spill",
              "the spill lies at least as wide as the kit's sliding sweets and no wider than a whole fall skidded away (90th percentile)",
              $"kit {spread.ToString("F2", Inv)} m to {upper.ToString("F2", Inv)} m, Bullet {bulletSpread.ToString("F2", Inv)} m, {(F(bullet, "onTableShare") * 100f).ToString("F0", Inv)}% left on the table");
        Judge(bulletSettle > 0.5f && Mathf.Abs(last - bulletSettle) <= 1f, "candy_spill",
              "and is all still within 1 s of Bullet's",
              $"kit {last.ToString("F1", Inv)} s, Bullet {bulletSettle.ToString("F1", Inv)} s");
    }

    internal static Vector3 ToVector(JsonElement e)
    {
        float[] f = e.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        return new Vector3(f[0], f[1], f[2]);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The report (Docs/PHYSICS_CHECKS.md). Each check above records what the kit made of its case in out/kit.json; X23
    // adds the tuned glue values and checks report.py has written the report from the current results.
    // ---------------------------------------------------------------------------------------------------------------

    static string KitPath => Path.Combine(CheckFolder, "out", "kit.json");
    static string ReportPath => Path.Combine(FakeProject.KitRoot, "Docs", "PHYSICS_CHECKS.md");
    static readonly JsonSerializerOptions Pretty = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static JsonObject LoadKit()
    {
        try { if (File.Exists(KitPath)) return (JsonObject)JsonNode.Parse(File.ReadAllText(KitPath)); }
        catch (JsonException) { }
        return new JsonObject();
    }

    static void SaveKit(JsonObject kit)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KitPath));
        File.WriteAllText(KitPath, kit.ToJsonString(Pretty).Replace("\r\n", "\n") + "\n");
    }

    /// <summary>
    /// Records one row of the report: a check's expectation, the Bullet case it reads (or "" for a kit-only check), what
    /// the kit made of it, and the verdict (null: measured, with no §6.13 line to judge it by). A rerun replaces its row.
    /// </summary>
    static void Record(string caseId, string expected, string kit, bool? pass, string test)
    {
        JsonObject root = LoadKit();
        List<JsonObject> rows = (root["rows"] as JsonArray)?.Select(r => (JsonObject)r.DeepClone()).ToList() ?? new List<JsonObject>();
        string id = test.Split('_')[0];
        var row = new JsonObject { ["test"] = id, ["case"] = caseId, ["expected"] = expected, ["kit"] = kit, ["pass"] = pass };
        int at = rows.FindIndex(r => (string)r["test"] == id && (string)r["expected"] == expected);
        if (at >= 0) rows[at] = row; else rows.Add(row);
        rows = rows.OrderBy(r => (string)r["test"], StringComparer.Ordinal).ToList(); // stable: a test's rows keep their order
        var array = new JsonArray();
        foreach (JsonObject r in rows) array.Add(r);
        root["rows"] = array;
        SaveKit(root);
    }

    /// <summary>Records the verdict, then checks it.</summary>
    static void Judge(bool pass, string caseId, string expected, string kit, [CallerMemberName] string test = "")
    {
        Record(caseId, expected, kit, pass, test);
        T.Check(pass, $"{expected} ({kit})");
    }

    static void Measured(string caseId, string what, string kit, [CallerMemberName] string test = "") => Record(caseId, what, kit, null, test);

    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n")))).ToLowerInvariant().Substring(0, 16);

    [Test]
    static void X23_TheReport_ListsEveryCase_WithItsVerdict_FromTheCurrentResults()
    {
        Begin();
        JsonObject kit = LoadKit();
        var presets = new JsonArray();
        foreach (string name in DefaultContent.PresetNames)
        {
            BreakableMaterialProfile p = DefaultContent.Profile(name);
            presets.Add(new JsonObject
            {
                ["name"] = name, ["bondStrength"] = Round(p.bondStrength), ["loadFalloff"] = Round(p.loadFalloff),
                ["crackShare"] = Round(p.crackShare), ["noEffectFraction"] = Round(p.noEffectFraction),
                ["betweenChunkFactor"] = Round(p.betweenChunkFactor), ["damageThreshold"] = Round(p.damageThreshold),
                ["hardness"] = Round(p.hardness), ["cutResistance"] = float.IsFinite(p.cutResistance) ? Round(p.cutResistance) : null,
            });
        }
        kit["presets"] = presets;
        kit["glueVersion"] = DefaultContent.GlueVersion;
        SaveKit(kit);

        T.Check(File.Exists(ReportPath), "Docs/PHYSICS_CHECKS.md exists (report.py writes it)");
        string doc = File.ReadAllText(ReportPath);
        string results = Path.Combine(CheckFolder, "out", "results.json");
        T.Check(doc.Contains(Sha(results)) && doc.Contains(Sha(KitPath)),
            "the report was written from the current results.json and kit.json (rerun report.py)");

        JsonArray rows = (JsonArray)kit["rows"];
        foreach (string id in Calibration().GetProperty("cases").EnumerateArray().Select(e => e.GetString()))
        {
            T.Check(doc.Contains($"`{id}`"), $"the report lists {id}");
            T.Check(rows.Any(r => (string)r["case"] == id), $"a check reads {id}");
        }
        foreach (JsonNode r in rows)
            T.Check((bool?)r["pass"] != false, $"{r["test"]}: {r["expected"]} passes ({r["kit"]})");
        T.Check(!doc.Contains("FAIL"), "nothing in the report fails");
    }

    static JsonNode Round(float f) => JsonValue.Create(double.Parse(f.ToString("G6", Inv), Inv));

    static bool AllFinite(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => double.IsFinite(e.GetDouble()),
        JsonValueKind.Object => e.EnumerateObject().All(p => AllFinite(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().All(AllFinite),
        _ => true,
    };

    // ---------------------------------------------------------------------------------------------------------------
    // X14–X22: the reaction matrix (spec §6.5). Each material's representative item is struck three ways through the
    // game's own paths (MeleeWeapon.Sweep for a weapon, OnCollisionEnter for a thrown object), with the same tools for
    // every row: no item has rules of its own. Until Milestone 8 measures each weapon's effective mass from its model
    // (I_grip / r²), the tools are stand-ins: the bat as Bullet swung it, the others at spec §6.6's masses.
    // ---------------------------------------------------------------------------------------------------------------

    internal sealed class Tool { public string name; public float strikeMass, speed, hardness, radius, restitution, gripInertia; public bool blade; }

    internal static Tool Bat
    {
        get
        {
            JsonElement swing = Result("swing_vase_terracotta");
            ItemBuilder.TryLoad(RealMeshes.ManifestPath("baseball_bat"), out ModelManifest m, out _);
            return new Tool { name = "bat", strikeMass = F(swing, "batEffectiveMass"), speed = F(swing, "impactSpeed"),
                              hardness = MaterialTable.Hardness(m.Real), radius = 0.035f, restitution = 0.3f };
        }
    }

    internal static readonly Tool Katana = new Tool { name = "katana", strikeMass = 0.5f, speed = 20f, hardness = 1f, radius = 0.01f, restitution = 0.1f, blade = true };
    static readonly Tool Axe = new Tool { name = "axe", strikeMass = 1.2f, speed = 15f, hardness = 1f, radius = 0.01f, restitution = 0.1f, blade = true };
    internal static readonly Tool Sledgehammer = new Tool { name = "sledgehammer", strikeMass = 3.5f, speed = 11f, hardness = 1f, radius = 0.05f, restitution = 0.1f };

    internal static MeleeWeapon Make(Tool t)
    {
        var go = new GameObject(t.name);
        var w = go.AddComponent<MeleeWeapon>();
        w.strikeMass = t.strikeMass;
        if (t.gripInertia > 0f) { w.gripInertia = t.gripInertia; w.grip = go.transform; } // grip at the weapon's origin: strike point 1 is 0.4 m out
        w.hardness = t.hardness;
        w.restitution = t.restitution;
        w.strikeRadius = t.radius;
        w.strikePoints = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            var point = new GameObject(t.name + " point " + i);
            point.transform.SetParent(go.transform, false);
            point.transform.localPosition = new Vector3(0f, 0.2f + 0.2f * i, 0f);
            w.strikePoints[i] = point.transform;
        }
        w.impactSounds = new SoundSet { clips = new[] { FakeMedia.Clip(t.name + " thunk", 0.3f) } };
        if (t.blade)
        {
            Blade b = go.AddComponent<Blade>();
            b.edgeFrom = new Vector3(0f, 0.15f, 0f);
            b.edgeTo = new Vector3(0f, 0.85f, 0f);
            b.edgeDirection = Vector3.forward;
        }
        return w;
    }

    static int s_slot;

    /// <summary>Forget the prefabs Spawn made: the project was reset under them.</summary>
    internal static void ForgetPrefabs() => s_prefabs.Clear();

    /// <summary>The room's hit feel (flashes, sparks), as the game has it.</summary>
    static void Feel()
    {
        var feel = new GameObject("Feel").AddComponent<ImpactFeel>();
        feel.profile = DefaultContent.EnsureFeelProfile();
    }

    /// <summary>A fresh item on its own spot in the room, ready to be hit at once.</summary>
    internal static Breakable Place(string id, bool needsGlue = true)
    {
        GameObject go = Spawn(id);
        go.transform.position = new Vector3(4f * ++s_slot, 0f, 0f);
        Breakable b = go.GetComponent<Breakable>();
        T.Check(b != null && (!needsGlue || b.Solver != null), $"{id} has {(needsGlue ? "a glue graph" : "a Breakable")}");
        b.spawnGracePeriod = 0f;
        return b;
    }

    static Bounds BoundsOf(Component c)
    {
        Collider[] all = c.GetComponentsInChildren<Collider>();
        Bounds b = all[0].bounds;
        foreach (Collider x in all) b.Encapsulate(x.bounds);
        return b;
    }

    /// <summary>
    /// One swing: strike point 1 runs half a metre either side of <paramref name="at"/> along <paramref name="dir"/>
    /// at the tool's speed, edge first. Returns what it did to the target (a default hit if it missed).
    /// </summary>
    /// <summary>
    /// Swings tool <paramref name="t"/> along <paramref name="dir"/> through <paramref name="at"/>, its blade (or shaft)
    /// along <paramref name="blade"/> (default: upright, or forward for a swing straight up or down).
    /// </summary>
    internal static MeleeHit Swing(Tool t, Breakable target, Vector3 at, Vector3 dir, Vector3 blade = default)
    {
        MeleeWeapon w = Make(t);
        var hits = new List<MeleeHit>();
        w.Struck += h => hits.Add(h);
        dir = dir.normalized;
        if (blade == Vector3.zero) blade = Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up;
        w.transform.rotation = Quaternion.LookRotation(dir, blade);
        Vector3 offset = w.strikePoints[1].position - w.transform.position;
        w.transform.position = at - 0.5f * dir - offset;
        w.BeginStrike();
        w.transform.position = at + 0.5f * dir - offset;
        w.Sweep(1f / t.speed, out _);
        w.EndStrike();
        Sim.Run(1f / 60f); // one frame: the hit feel plays its sparks and flashes
        Sim.SimulateStep(); // the hit-stop freezes time, so the blow lands in the first step after it; take that step now
        MeleeHit hit = hits.FirstOrDefault(h => h.breakable == target);
        T.Check(hit.breakable == target, $"the {t.name} reaches {target.name}");
        UnityEngine.Object.Destroy(w.gameObject);
        return hit;
    }

    /// <summary>A thrown object arrives at <paramref name="at"/> travelling along <paramref name="dir"/>, as Unity reports it.</summary>
    internal static void Throw(Breakable target, string projectile, float speed, Vector3 at, Vector3 dir, float mass = 0f)
    {
        GameObject p = Spawn(projectile);
        p.transform.position = at - dir.normalized * 0.5f;
        Rigidbody body = p.GetComponent<Rigidbody>();
        if (mass > 0f) body.mass = mass;
        Collider hit = target.GetComponentsInChildren<Collider>().OrderBy(c => (c.ClosestPoint(at) - at).sqrMagnitude).First();
        float j = ImpactPhysics.ReducedMass(body.mass, target.Body != null ? target.Body.mass : float.PositiveInfinity) * speed;
        FakePhysics.SendCollisionEnter(hit, p.GetComponentInChildren<Collider>(), at, dir.normalized, -dir.normalized * speed, dir.normalized * j);
    }

    /// <summary>The point on the item's surface facing a swing or throw that arrives along <paramref name="dir"/>, at <paramref name="through"/>.</summary>
    internal static Vector3 Facing(Breakable b, Vector3 through, Vector3 dir)
    {
        // Where the line through the point, arriving along dir, first enters a collider's box (colliders are boxes here);
        // if it misses them all, the closest point to where it comes from.
        dir = dir.normalized;
        Vector3 start = through - dir * 2f;
        float best = float.PositiveInfinity;
        foreach (Collider c in b.GetComponentsInChildren<Collider>())
            if (Enters(c.bounds, start, dir, out float t) && t < best) best = t;
        if (!float.IsPositiveInfinity(best)) return start + dir * best;
        Collider near = b.GetComponentsInChildren<Collider>().OrderBy(x => (x.ClosestPoint(start) - start).sqrMagnitude).First();
        return near.ClosestPoint(start);
    }

    /// <summary>Slab test: the distance along the ray at which it enters the box.</summary>
    static bool Enters(Bounds box, Vector3 origin, Vector3 dir, out float enter)
    {
        float near = 0f, far = float.PositiveInfinity;
        for (int k = 0; k < 3; k++)
        {
            float o = origin[k], d = dir[k], lo = box.min[k], hi = box.max[k];
            if (Mathf.Abs(d) < 1e-9f) { if (o < lo || o > hi) { enter = 0f; return false; } continue; }
            float t1 = (lo - o) / d, t2 = (hi - o) / d;
            near = Mathf.Max(near, Mathf.Min(t1, t2));
            far = Mathf.Min(far, Mathf.Max(t1, t2));
        }
        enter = near;
        return near <= far;
    }

    internal static Vector3 Middle(Breakable b) => BoundsOf(b).center;

    /// <summary>What a hit did: the break kinds raised, how many parts, and which bonds broke.</summary>
    sealed class Watch
    {
        public readonly List<BreakKind> kinds = new List<BreakKind>();
        public int damaged;
        readonly Breakable b;
        public Watch(Breakable b)
        {
            this.b = b;
            b.Separated += (_, e) => kinds.Add(e.kind);
            b.Damaged += (_, __) => damaged++;
        }
        public BreakKind Worst => kinds.Count == 0 ? (b.Solver != null && b.Solver.BrokenBonds > 0 ? BreakKind.Crack : BreakKind.None) : kinds.Max();
        public int Parts => b.Solver != null ? b.Solver.GroupCount : 1;
        public IEnumerable<int> Broken => b.Solver == null ? Enumerable.Empty<int>() : Enumerable.Range(0, b.Solver.Graph.bonds.Length).Where(b.Solver.IsBroken);
        public override string ToString() => $"{Worst}, {Parts} parts, {Broken.Count()} bonds";
    }

    static bool Sparked() => FakeMedia.EffectsPlayed.Any(e => e != null && e.name.StartsWith(FxContent.Sparks));

    static void Blunt(string row, Breakable b, Func<Watch, MeleeHit, bool> ok, string want, Vector3 dir = default, Vector3 bat = default)
    {
        if (dir == Vector3.zero) dir = Vector3.forward;
        var w = new Watch(b);
        MeleeHit h = Swing(Bat, b, Facing(b, Middle(b), dir), dir, bat);
        T.Check(ok(w, h), $"{row} × Blunt: {want} ({w})");
    }

    static void Thrown(string row, Breakable b, Func<Watch, bool> ok, string want, string projectile = "stone_b", float speed = 15f, float mass = 0.4f, Vector3 dir = default)
    {
        if (dir == Vector3.zero) dir = Vector3.forward;
        var w = new Watch(b);
        Throw(b, projectile, speed, Facing(b, Middle(b), dir), dir, mass);
        T.Check(ok(w), $"{row} × Thrown: {want} ({w})");
    }

    [Test]
    static void X14_Glass_WineGlass()
    {
        Begin();
        Feel();
        Blunt("X14 Glass", Place("wine_glass"), (w, h) => w.Worst == BreakKind.Shatter, "the bat shatters it");
        Breakable g = Place("wine_glass");
        var cut = new Watch(g);
        Swing(Katana, g, Facing(g, Middle(g), Vector3.forward), Vector3.forward);
        T.Check(cut.Worst >= BreakKind.Crack, $"X14 Glass × Blade: the edge cracks or shatters it along the line ({cut})");
        Thrown("X14 Glass", Place("wine_glass"), w => w.Parts > 1, "a 0.4 kg stone at 15 m/s breaks it");
    }

    [Test]
    static void X15_Ceramic_DinnerPlate()
    {
        Begin();
        Feel();
        Blunt("X15 Ceramic", Place("dinner_plate"), (w, h) => w.Worst >= BreakKind.Split, "the bat splits or shatters it");
        Breakable p = Place("dinner_plate");
        var cut = new Watch(p);
        MeleeHit edge = Swing(Katana, p, Facing(p, Middle(p), Vector3.forward), Vector3.forward);
        // Spec §6.5: "as glass, but tougher": the edge cracks or shatters it along the line; no blade cuts it.
        T.Check(cut.Worst >= BreakKind.Crack && !edge.cut, $"X15 Ceramic × Blade: the edge cracks or shatters it, never cuts it ({cut}, cut {edge.cut})");
        Thrown("X15 Ceramic", Place("dinner_plate"), w => w.Parts > 1, "a 0.4 kg stone at 15 m/s breaks it");
    }

    [Test]
    static void X16_Stone_MarbleBust()
    {
        Begin();
        Feel();
        Blunt("X16 Stone", Place("marble_bust_01"), (w, h) => w.Worst <= BreakKind.Chip, "the bat chips it at most");
        Breakable bust = Place("marble_bust_01");
        var heavy = new Watch(bust);
        int blows = 0;
        while (blows < 4 && heavy.Worst < BreakKind.Split)
        {
            blows++;
            Swing(Sledgehammer, bust, Facing(bust, Middle(bust), Vector3.forward), Vector3.forward);
        }
        T.Check(heavy.Worst >= BreakKind.Split && blows >= 2 && blows <= 3, $"X16 Stone × Blunt: the sledgehammer breaks it in 2–3 blows ({blows} blows, {heavy})");

        Breakable s = Place("marble_bust_01");
        var cut = new Watch(s);
        FakeMedia.EffectsPlayed.Clear();
        MeleeHit edge = Swing(Katana, s, Facing(s, Middle(s), Vector3.forward), Vector3.forward);
        T.Check(!edge.cut && !edge.chopped, $"X16 Stone × Blade: the edge doesn't cut or bite in (cut {edge.cut}, chopped {edge.chopped})");
        T.Check(cut.Worst <= BreakKind.Chip, $"X16 Stone × Blade: it chips at most ({cut})");
        T.Check(Sparked(), $"X16 Stone × Blade: the blade glances off with sparks ({string.Join(", ", FakeMedia.EffectsPlayed.Select(e => e.name))})");
        Thrown("X16 Stone", Place("marble_bust_01"), w => w.Worst <= BreakKind.Chip, "a stone chips it at most");
    }

    [Test]
    static void X17_Wood_Chair()
    {
        Begin();
        Feel();
        Breakable chair = Place("dining_chair_02");
        var bat = new Watch(chair);
        for (int i = 0; i < 6 && !bat.Broken.Any(); i++) Swing(Bat, chair, Facing(chair, Middle(chair), Vector3.forward), Vector3.forward);
        BreakGraph graph = chair.Solver.Graph;
        int[] first = bat.Broken.ToArray();
        T.Check(first.Length > 0 && first.All(i => graph.bonds[i].betweenChunks),
            $"X17 Wood × Blunt: the bat snaps a joint (between chunks) before any wood inside a part ({first.Count(i => graph.bonds[i].betweenChunks)} joint, {first.Count(i => !graph.bonds[i].betweenChunks)} inside, of {first.Length})");

        Breakable c2 = Place("dining_chair_02");
        int leg = Enumerable.Range(0, c2.Solver.PieceCount).OrderBy(i => c2.Solver.PieceCentroid(i).y).First();
        Vector3 legAt = c2.transform.TransformPoint(c2.Solver.PieceCentroid(leg));
        MeleeHit axe = Swing(Axe, c2, Facing(c2, legAt, Vector3.right), Vector3.right, Vector3.forward); // a level chop across the leg
        T.Check(axe.cut, $"X17 Wood × Blade: the axe cuts through a leg (cut {axe.cut}, chopped {axe.chopped})");
        Breakable c3 = Place("dining_chair_02");
        MeleeHit seat = Swing(Katana, c3, Facing(c3, Middle(c3), Vector3.forward), Vector3.forward);
        T.Check(seat.chopped && !seat.cut, $"X17 Wood × Blade: the katana into the seat chops and sticks (cut {seat.cut}, chopped {seat.chopped})");

        Breakable c4 = Place("dining_chair_02");
        T.Check(0.5f * 0.4f * 15f * 15f < 100f, "a 0.4 kg stone at 15 m/s carries under 100 J");
        Thrown("X17 Wood", c4, w => !w.Broken.Any(), "a stone (45 J) knocks it without breaking it");
    }

    [Test]
    static void X18_Metal_TrashCan()
    {
        Begin();
        Feel();
        Breakable can = Place("metal_trash_can");
        BreakGraph graph = can.Solver.Graph;
        Blunt("X18 Metal", can, (w, h) => w.Broken.All(i => graph.bonds[i].betweenChunks), "only parts between chunks (lid, handle) come off");
        Breakable s = Place("metal_trash_can");
        var cut = new Watch(s);
        FakeMedia.EffectsPlayed.Clear();
        MeleeHit edge = Swing(Katana, s, Facing(s, Middle(s), Vector3.forward), Vector3.forward);
        T.Check(!edge.cut && !edge.chopped && Sparked(), $"X18 Metal × Blade: the edge glances off with sparks (cut {edge.cut}, chopped {edge.chopped}, sparks {Sparked()})");
        Breakable t = Place("metal_trash_can");
        FakeMedia.Sounds.Clear();
        Thrown("X18 Metal", t, w => !w.Broken.Any() && FakeMedia.Sounds.Count > 0, "a stone clangs off it (a hit sound, nothing breaks)");
    }

    static bool IsScreen(BreakGraph g, int piece) => g.pieces[piece].hasMaterial && g.pieces[piece].material == RealMaterial.Glass;

    [Test]
    static void X19_Electronics_Monitor()
    {
        Begin();
        Feel();
        Breakable m = Place("monitor");
        BreakGraph g = m.Solver.Graph;
        bool casing(int bond) => !IsScreen(g, g.bonds[bond].a) && !IsScreen(g, g.bonds[bond].b);
        Vector3 front = Vector3.back; // the screen faces +z (in front of the casing): a swing along -z lands on it
        // Level swings: an upright bat or blade aimed at the screen's middle reaches the stand's foot first (it sticks out further).
        Blunt("X19 Electronics", m, (w, h) => w.Broken.Any(i => !casing(i)) && !w.Broken.Any(casing), "the screen breaks before any casing bond", front, Vector3.right);
        Breakable s = Place("monitor");
        var cut = new Watch(s);
        FakeMedia.EffectsPlayed.Clear();
        MeleeHit edge = Swing(Katana, s, Facing(s, Middle(s), front), front, Vector3.right);
        T.Check(cut.Broken.Any(i => !casing(i)) && !edge.cut, $"X19 Electronics × Blade: the screen breaks and the casing isn't cut ({cut}, cut {edge.cut})");
        Breakable t = Place("monitor");
        Thrown("X19 Electronics", t, w => w.Broken.Any(i => !casing(i)), "a stone cracks the screen", dir: front);
    }

    [Test]
    static void X20_Food_AppleAndWatermelon()
    {
        Begin();
        Feel();
        foreach (string id in new[] { "food_apple_01", "watermelon" })
        {
            // Spec §6.5: food "bursts into chunks; a watermelon cracks open" (as X11).
            if (id == "watermelon") Blunt("X20 Food " + id, Place(id), (w, h) => w.Parts >= 2, "the bat cracks it open");
            else Blunt("X20 Food " + id, Place(id), (w, h) => w.Parts >= 3, "the bat bursts it into chunks");
            Breakable f = Place(id);
            var cut = new Watch(f);
            MeleeHit edge = Swing(Katana, f, Facing(f, Middle(f), Vector3.forward), Vector3.forward);
            T.Check(edge.cut && cut.Parts == 2, $"X20 Food {id} × Blade: a clean slice into two ({cut}, cut {edge.cut})");
            // An 8 m/s bowling ball loads a 5 kg melon about as hard as X10's 2 m drop (which splits it), so the melon bursts
            // open rather than flattening; an apple is flattened.
            if (id == "watermelon") Thrown("X20 Food " + id, Place(id), w => w.Worst >= BreakKind.Split, "a bowling ball bursts it open", "bowling_ball", 8f, 0f);
            else Thrown("X20 Food " + id, Place(id), w => w.Worst == BreakKind.Shatter, "a bowling ball flattens it", "bowling_ball", 8f, 0f);
        }
    }

    [Test]
    static void X21_Water_CoolerBottle()
    {
        Begin();
        Feel();
        // Polycarbonate is crack-only (it never comes apart); each crack leaks (Task 11.4).
        Breakable a = Place("cooler_bottle", needsGlue: false);
        LeakingBottle leak = a.GetComponent<LeakingBottle>();
        T.Check(leak != null && leak.Cracks == 0 && !leak.IsLeaking, "X21 the bottle can leak, and starts whole");
        Swing(Bat, a, Facing(a, Middle(a), Vector3.forward), Vector3.forward);
        T.Check(a.Damage > 0f && !a.IsBroken, $"X21 Water × Blunt: the bat cracks it (damage {a.Damage:F1})");
        T.Check(leak.Cracks >= 1 && leak.IsLeaking, $"X21 Water × Blunt: and the crack leaks ({leak.Cracks} cracks)");
        Breakable b = Place("cooler_bottle", needsGlue: false);
        Swing(Katana, b, Facing(b, Middle(b), Vector3.forward), Vector3.forward);
        T.Check(b.Damage > 0f && !b.IsBroken, $"X21 Water × Blade: the edge slits it (damage {b.Damage:F1})");
        Breakable c = Place("cooler_bottle", needsGlue: false);
        Throw(c, "stone_b", 15f, Facing(c, Middle(c), Vector3.forward), Vector3.forward, 0.4f);
        T.Check(c.Damage > 0f && !c.IsBroken, $"X21 Water × Thrown: a stone at 15 m/s cracks it (damage {c.Damage:F1})");
    }

    [Test]
    static void X22_PlasticAndCardboard_JugAndBox()
    {
        Begin();
        Feel();
        foreach (string id in new[] { "plastic_bottle_gallon", "cardboard_box_01" })
        {
            Breakable a = Place(id);
            Blunt("X22 " + id, a, (w, h) => !w.Broken.Any() && a.Body.linearVelocity.magnitude > 0.5f, "the bat knocks it flying without breaking it");
            Breakable b = Place(id);
            var cut = new Watch(b);
            MeleeHit edge = Swing(Katana, b, Facing(b, Middle(b), Vector3.forward), Vector3.forward);
            T.Check(edge.cut && cut.Parts == 2, $"X22 {id} × Blade: a clean cut ({cut}, cut {edge.cut})");
            Thrown("X22 " + id, Place(id), w => !w.Broken.Any(), "a stone knocks it over without breaking it");
        }
    }
}
