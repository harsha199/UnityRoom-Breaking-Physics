using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>Room 1 with its soft furnishing (4.1): the bedroom, the clothesline, the hung things and the piñata (plan 6.1).</summary>
static class W_SoftRoom
{
    // The things 4.1 added to the room, by display name: the new floor footprints, and what hangs.
    static readonly string[] NewFloorThings = { "Gothic Bed", "Nightstand", "Sofa", "Ottoman", "Clothesline Post" };

    static List<GameObject> AllThings(RoomLayout layout)
    {
        var things = new List<GameObject>();
        foreach (RoomLayout.ZoneSpec zone in layout.zones) foreach (Transform t in W_Room.InZone(zone.name)) things.Add(t.gameObject);
        return things;
    }

    static string NameOf(string item) => SoftBuilder.IsPseudo(item) ? SoftBuilder.PseudoName(item) : ManifestName(item);

    static string ManifestName(string item)
    {
        T.Check(ItemBuilder.TryLoad(RoomLayout.ManifestPath(item), out ModelManifest m, out _), $"the manifest of {item} reads");
        return m.displayName.Length > 0 ? m.displayName : m.id;
    }

    /// <summary>The placed copy of a hung item: the one of that name whose hook (the layout's position) is nearest in the plan.</summary>
    static GameObject HungCopy(RoomLayout layout, List<GameObject> things, RoomLayout.ItemSpec spec)
    {
        string name = NameOf(spec.item);
        GameObject best = things.Where(t => t.name == name)
            .OrderBy(t => new Vector2(t.transform.position.x - spec.position.x, t.transform.position.z - spec.position.z).sqrMagnitude).FirstOrDefault();
        T.Check(best != null, $"{name} hangs in the room");
        return best;
    }

    /// <summary>The distance between two boxes' nearest faces (0 if they touch or overlap).</summary>
    static float Gap(Bounds a, Bounds b)
    {
        float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
        float dy = Mathf.Max(0f, Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y));
        float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
        return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    [Test]
    static void W16_TheNewThings_StandInTheirZone_ClearOfEachOther_AndWhatHangsHangsWhereItCanBeHit()
    {
        Room.Build(play: false);
        RoomLayout layout = W_Room.Layout();
        List<GameObject> things = AllThings(layout);
        var bounds = things.ToDictionary(t => t, W_Room.BoundsOf);

        // Every placed thing is inside its zone's rectangle (W01 checks the zones it knows; this covers the three new ones too).
        foreach (RoomLayout.ZoneSpec zone in layout.zones)
            foreach (Transform t in W_Room.InZone(zone.name))
                T.Check(zone.Contains(t.position.x, t.position.z), $"{t.name} is inside {zone.name} (at {t.position})");

        // New things on the floor keep 0.1 m between their footprints and any other thing standing on the floor.
        var onFloor = things.Where(t => bounds[t].min.y < 0.05f && bounds[t].max.y > 0.1f).ToList();
        foreach (GameObject a in onFloor.Where(t => NewFloorThings.Contains(t.name)))
            foreach (GameObject b in onFloor)
            {
                if (a == b || W_Room.Nested(a.name, b.name)) continue;
                Bounds fa = bounds[a], fb = bounds[b];
                float dx = Mathf.Max(fa.min.x - fb.max.x, fb.min.x - fa.max.x), dz = Mathf.Max(fa.min.z - fb.max.z, fb.min.z - fa.max.z);
                T.Check(Mathf.Max(dx, dz) >= 0.1f, $"{a.name} at {fa.center} keeps 0.1 m from {b.name} at {fb.center} (gap {Mathf.Max(dx, dz):F2} m)");
            }

        // What hangs: its lowest point is between 0.4 m (above the floor) and 2.2 m (a reachable swing).
        var hung = layout.items.Where(i => i.standKind == RoomLayout.StandKind.Hang).ToList();
        T.Check(hung.Count >= 8, $"{hung.Count} things hang in the room");
        foreach (RoomLayout.ItemSpec spec in hung)
        {
            GameObject copy = HungCopy(layout, things, spec);
            float low = bounds[copy].min.y;
            T.Check(low >= 0.4f && low <= 2.2f, $"{copy.name} hangs with its lowest point at {low:F2} m (between 0.4 and 2.2)");
        }

        // The piñata hangs over the tower, clear of it, so swinging at the piñata doesn't start with the coupes.
        float towerTop = things.Where(t => t.name == "Champagne Coupe").Max(t => bounds[t].max.y);
        GameObject pinata = things.First(t => t.name == "Pinata");
        T.Check(bounds[pinata].min.y > towerTop, $"the piñata's lowest point ({bounds[pinata].min.y:F2} m) is above the tower's top ({towerTop:F2} m) at High");
    }

    [Test]
    static void W17_AWideEnoughPath_ReachesTheMiddleOfEveryZone_FromWherePlayerStands()
    {
        Room.Build(play: false);
        RoomLayout layout = W_Room.Layout();
        List<GameObject> things = AllThings(layout);

        // A 0.6 m wide body walks a 10 cm grid: furniture on the floor and hung things below 1.9 m block it, grown by 0.3 m.
        const float cell = 0.1f, radius = 0.3f;
        float halfX = layout.room.size.x * 0.5f, halfZ = layout.room.size.z * 0.5f;
        const float garageEnd = 13.2f, garageHalf = 3.2f; // 4.4: the garage bay, east of the room
        int nx = Mathf.RoundToInt((garageEnd + halfX) / cell), nz = Mathf.RoundToInt(layout.room.size.z / cell);
        var blocked = new bool[nx, nz];
        Vector2 Centre(int ix, int iz) => new Vector2(-halfX + (ix + 0.5f) * cell, -halfZ + (iz + 0.5f) * cell);
        // The garage's walls and the east wall round its opening stand in the way too.
        foreach (GameObject t in things.Concat(new[] { "Plywood Wall East", "Plywood Wall East (south)", "Garage Wall North", "Garage Wall South", "Garage Roll-up Door" }.Select(Sim.Find)))
        {
            Bounds b = t.TryGetComponent(out BoxCollider wall) && t.name.Contains("Wall") || t.name == "Garage Roll-up Door" ? t.GetComponent<BoxCollider>().bounds : W_Room.BoundsOf(t);
            if (b.min.y >= 1.9f || b.max.y <= 0.15f) continue; // above head height, or a mat
            if (layout.items.Any(i => i.standKind == RoomLayout.StandKind.Wall && NameOf(i.item) == t.name)) continue; // on the wall: window, rod
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    Vector2 c = Centre(ix, iz);
                    if (c.x > b.min.x - radius && c.x < b.max.x + radius && c.y > b.min.z - radius && c.y < b.max.z + radius) blocked[ix, iz] = true;
                }
        }
        for (int ix = 0; ix < nx; ix++) for (int iz = 0; iz < nz; iz++)
        {
            Vector2 c = Centre(ix, iz);
            if (c.x < -halfX + radius || c.x > garageEnd - radius || c.y < -halfZ + radius || c.y > halfZ - radius) blocked[ix, iz] = true; // the walls
            if (c.x > halfX + 0.2f + radius && Mathf.Abs(c.y) > garageHalf - radius) blocked[ix, iz] = true; // outside the garage
        }

        int StartCell(float x, int half, float h) => Mathf.Clamp(Mathf.FloorToInt((x + h) / cell), 0, half - 1);
        int sx = StartCell(layout.start.position.x, nx, halfX), sz = StartCell(layout.start.position.z, nz, halfZ);
        T.Check(!blocked[sx, sz], "the player's start is open floor");

        var seen = new bool[nx, nz];
        var queue = new Queue<(int, int)>();
        seen[sx, sz] = true; queue.Enqueue((sx, sz));
        while (queue.Count > 0)
        {
            (int x, int z) = queue.Dequeue();
            foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int ax = x + dx, az = z + dz;
                if (ax < 0 || az < 0 || ax >= nx || az >= nz || seen[ax, az] || blocked[ax, az]) continue;
                seen[ax, az] = true; queue.Enqueue((ax, az));
            }
        }

        // 4.4: every side of the car can be walked up to, not just the one by the wider gap.
        foreach (float side in new[] { -2f, 2f })
            T.Check(seen[StartCell(10.3f, nx, halfX), StartCell(side, nz, halfZ)], $"the player can walk to the car's side at z = {side}");

        // The middle of a zone can be under a table; what counts is the nearest open cell to it within 1.5 m (a bed or a table fills the middle), and that it is reachable.
        foreach (RoomLayout.ZoneSpec zone in layout.zones)
        {
            Vector2 mid = new Vector2((zone.min.x + zone.max.x) * 0.5f, (zone.min.z + zone.max.z) * 0.5f);
            float best = float.MaxValue; bool reach = false;
            for (int ix = 0; ix < nx; ix++) for (int iz = 0; iz < nz; iz++)
            {
                if (blocked[ix, iz]) continue;
                float d = (Centre(ix, iz) - mid).magnitude;
                if (d < best) { best = d; reach = seen[ix, iz]; }
            }
            T.Check(best <= 1.5f, $"{zone.name}: open floor within 1.5 m of its middle (nearest {best:F2} m)");
            T.Check(reach, $"{zone.name}: its nearest open floor to the middle is reachable from the start along a 0.6 m path");
        }
    }

    [Test]
    static void W18_TheWindowPanes_SitBehindTheCurtains_SeenFromTheMiddleOfTheRoom_AndTheCurtainsClearTheBed()
    {
        Room.Build(play: false);
        RoomLayout layout = W_Room.Layout();
        List<GameObject> things = AllThings(layout);
        GameObject[] panes = things.Where(t => t.name == "Window Pane").ToArray();
        GameObject[] curtains = things.Where(t => t.name == "Curtain").ToArray();
        GameObject bed = things.First(t => t.name == "Gothic Bed");
        T.Check(panes.Length == 6 && curtains.Length == 2, $"six panes and two curtains ({panes.Length}, {curtains.Length})");

        Vector3 eye = new Vector3(0f, 1.6f, 0f); // the middle of the room
        Bounds curtain = W_Room.BoundsOf(curtains[0]);
        foreach (GameObject c in curtains) curtain.Encapsulate(W_Room.BoundsOf(c));
        foreach (GameObject pane in panes)
        {
            Bounds p = W_Room.BoundsOf(pane);
            // The pane is further from the eye than the curtain along the wall's normal, and inside the curtains' span across the wall.
            float paneDistance = Mathf.Abs(p.center.z - eye.z), curtainDistance = Mathf.Abs(curtain.center.z - eye.z);
            T.Check(paneDistance > curtainDistance, $"a pane (z {p.center.z:F2}) is behind the curtains (z {curtain.center.z:F2}) seen from the middle of the room");
            T.Check(p.min.x >= curtain.min.x - 0.05f && p.max.x <= curtain.max.x + 0.05f, $"the pane at x {p.center.x:F2} lies within the curtains' width ({curtain.min.x:F2} to {curtain.max.x:F2})");
        }
        Bounds bedBounds = W_Room.BoundsOf(bed);
        foreach (GameObject c in curtains)
            T.Check(Gap(W_Room.BoundsOf(c), bedBounds) >= 0.2f, $"a curtain clears the bed by at least 0.2 m (gap {Gap(W_Room.BoundsOf(c), bedBounds):F2} m)");
    }

    [Test]
    static void W19_WithTheSoftModelsAndAFabricTextureMissing_MenuTwoStillBuilds_AndListsEachMissingItemOnce()
    {
        string[] gone = { "mattress", "window_frame", "window_pane", "curtain_rod", "clothesline_post", "punching_bag", "light_bulb", "pinata",
                          "candy_foil", "candy_lollipop", "candy_toffee", "candy_wrapped", "bedside_lamp" };
        Sim.Reset();
        FakeProject.Reset();
        foreach (string id in gone)
            foreach (string path in FakeProject.Assets.Keys.Where(k => k.StartsWith("Assets/Models/") && k.Contains("/" + id + "/")).ToList())
                FakeProject.Assets.Remove(path);
        foreach (string path in FakeProject.Assets.Keys.Where(k => k.Contains("/Art/Fabric/linen/")).ToList()) FakeProject.Assets.Remove(path);
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
        TestRoomBuilder.CreateTestRoom(); // does not throw

        RoomLayout layout = W_Room.Layout();
        string dialog = FakeProject.Dialogs.First(d => d.Contains("Not found:"));
        string line = dialog.Split('\n').First(l => l.StartsWith("Not found:"));
        string[] listed = line.Substring("Not found:".Length).Split('.')[0].Split(',').Select(s => s.Trim()).ToArray();
        var wanted = layout.items.Select(i => i.item).Where(i => gone.Contains(i) && !i.StartsWith("candy_")).Distinct().OrderBy(s => s).ToArray();
        T.Check(listed.OrderBy(s => s).SequenceEqual(wanted), $"the dialog lists each missing item once (it says: {line})");
        T.Check(listed.Length == listed.Distinct().Count(), "and none twice");

        var names = Sim.FindAll<Transform>().Select(t => t.name).ToList();
        foreach (RoomLayout.ItemSpec spec in layout.items.Where(i => !gone.Contains(i.item) && i.stack != "tower"))
            T.Check(names.Contains(NameOf(spec.item)), $"{NameOf(spec.item)} (4.0 or soft) is still in the room");
        T.Check(FakeProject.SavedScenes.Contains(TestRoomBuilder.ScenePath), "the scene was saved");
    }

    [Test]
    static void W20_AtEveryGraphicsLevel_ClothCandyBodiesAndTriangles_StayInsideTheirBudgets()
    {
        GraphicsLevel keep = LevelBudgets.Current;
        try
        {
            Room.Build(play: false);
            RoomLayout layout = W_Room.Layout();
            var cloths = Sim.FindAll<SoftCloth>();
            T.Check(cloths.Count >= 6, $"the room holds its cloth ({cloths.Count} soft items)");

            // Triangles: every item's model (counted by Blender) plus every cloth's mesh at most two a particle.
            var text = System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, "Tools", "ContentGen", "item_triangles.json"));
            var counts = new Dictionary<string, int>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\"([^\"]+)\"\\s*:\\s*(\\d+)"))
                counts[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            long modelTriangles = 0;
            foreach (RoomLayout.ItemSpec spec in layout.items.Where(i => !SoftBuilder.IsPseudo(i.item)))
                modelTriangles += (long)counts[spec.item] * (spec.stack == "tower" ? 30 : spec.count);
            long clothTriangles = cloths.Sum(c => 2L * c.HighParticles);

            // Bodies that stay awake by themselves: what hangs and swings. Everything resting on the floor falls asleep within a second
            // of Play (PhysX), so it is not a load; the stand-in cannot say which of those sleep, so they are left out.
            int awake = Sim.FindAll<HangingRope>().Count;

            foreach (GraphicsLevel level in new[] { GraphicsLevel.Low, GraphicsLevel.Medium, GraphicsLevel.High, GraphicsLevel.Ultra })
            {
                LevelBudgets.Current = level;
                int granted = Mathf.FloorToInt(LevelBudgets.ClothParticles * ClothWorld.GrantedShare);
                int least = cloths.Sum(c => c.MinParticles);
                T.Check(least <= granted, $"{level}: the cloths' least build ({least} particles) fits the granted {granted}");
                T.Check(LevelBudgets.Candy <= LevelBudgets.AwakeBodies / 2, $"{level}: the candy ({LevelBudgets.Candy}) is at most half the awake-body budget ({LevelBudgets.AwakeBodies})");
                T.Check(awake + LevelBudgets.Candy <= LevelBudgets.AwakeBodies, $"{level}: {awake} bodies awake at the start plus {LevelBudgets.Candy} candy fit {LevelBudgets.AwakeBodies} awake bodies");
                T.Check(modelTriangles + clothTriangles <= 600_000, $"{level}: {modelTriangles + clothTriangles:N0} triangles (models {modelTriangles:N0}, cloth {clothTriangles:N0}), at most 600,000");
            }
            int most = cloths.Sum(c => c.HighParticles);
            LevelBudgets.Current = GraphicsLevel.High;
            T.Check(most <= LevelBudgets.ClothParticles, $"at High every cloth at its full resolution ({most} particles) is within {LevelBudgets.ClothParticles}");
        }
        finally { LevelBudgets.Current = keep; }
    }

    [Test]
    static void W21_TheBuiltRoom_KeepsThePillowsAndDuvetOnTheBed_NotInTheFloor()
    {
        Room.Build(); // Play: the cloths settle
        Sim.Run(3f);
        GameObject mattress = Sim.FindAll<Transform>().Select(t => t.gameObject).FirstOrDefault(g => g.name == "Mattress" || g.name == "mattress");
        T.Check(mattress != null && TestRoomBuilder.TryExtent(mattress, out _), "the mattress is in the room");
        if (mattress == null) return;
        TestRoomBuilder.TryExtent(mattress, out Bounds bed);
        var soft = Sim.FindAll<SoftCloth>().Where(c => c.shape == ClothShapeKind.Pillow || c.name.IndexOf("uvet", System.StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        T.Check(soft.Count >= 3, $"two pillows and the duvet are in the room ({soft.Count})");
        foreach (SoftCloth c in soft)
        {
            // a duvet hangs over the bed's sides, so look only at what is over the mattress: it is above the mattress top, not under it
            int over = 0, above = 0;
            for (int k = 0; k < c.Sim.ParticleCount; k++)
            {
                Vector3 q = c.Sim.Position[k];
                if (q.x < bed.min.x + 0.05f || q.x > bed.max.x - 0.05f || q.z < bed.min.z + 0.05f || q.z > bed.max.z - 0.05f) continue;
                over++;
                if (q.y > bed.max.y - 0.05f) above++;
            }
            T.Check(over > 10, $"{c.name} is over the mattress ({over} particles)");
            T.Check(over == 0 || above >= 0.95f * over, $"{c.name} rests on the bed, not through it ({above} of {over} over the mattress are above its top {bed.max.y:F2} m)");
        }
    }

    [Test]
    static void W22_TheCurtainRings_ComeToTheRod_WithoutRestructuringAPrefabInstance()
    {
        Room.Build(play: false);
        T.Check(Sim.Errors.Count == 0, $"building the room raises no errors ({string.Join("; ", Sim.Errors)})");
        var rings = Sim.FindAll<Transform>().Where(t => t.name == "Rings").ToList();
        T.Check(rings.Count >= 2, $"the curtains have their rings ({rings.Count})");
        foreach (Transform r in rings)
            T.Check(r.parent != null && r.parent.name.StartsWith("Curtain rod", System.StringComparison.OrdinalIgnoreCase), $"the rings hang on a rod, not the curtain ({(r.parent != null ? r.parent.name : "none")})");
    }
}
