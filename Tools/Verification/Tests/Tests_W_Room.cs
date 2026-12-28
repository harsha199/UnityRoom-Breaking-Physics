using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The Neon Room: built from its layout file, with real models and real surfaces (spec §6.10).</summary>
static class W_Room
{
    internal static RoomLayout Layout()
    {
        T.Check(RoomLayout.TryLoad(out RoomLayout layout, out string error), "the layout file reads: " + error);
        return layout;
    }

    internal static List<Transform> InZone(string zone)
    {
        GameObject group = Sim.Find(zone);
        T.Check(group != null, $"the room has a '{zone}' group");
        return group.transform.Cast<Transform>().ToList();
    }

    internal static Bounds BoundsOf(GameObject go)
    {
        bool any = TestRoomBuilder.TryExtent(go, out Bounds bounds); // cloth has no mesh before Play: its resting extent stands in
        T.Check(any, $"{go.name} has something to see");
        return bounds;
    }

    // What each zone holds, by display name and count (spec §6.10's table, the dishwasher's door and contents included).
    static readonly Dictionary<string, string[]> Expected = new Dictionary<string, string[]>
    {
        ["Kitchen"] = new[] { "Kitchen Counter", "Dishwasher", "Electric Stove", "Kitchen Shelves", "Kettle", "Enamel Pot", "Microwave",
            "Brass Pan", "Hook Rail", "Dishwasher Door", "Dinner Plate x9", "Side Plate x4", "Bowl x3", "Pint Glass x4", "Coffee Mug x5", "Wine Glass x4" },
        ["Dining"] = new[] { "Dining Table", "Dining Chair", "Painted Chair", "Ceiling Lamp", "Antique Vase", "Tumbler x2", "Apple", "Pomegranate", "Pear", "Banana" },
        ["Bedroom"] = new[] { "Gothic Bed", "Mattress", "Pillow x2", "Duvet", "Nightstand", "Alarm Clock", "Bedside Lamp", "Window Frame",
            "Curtain Rod", "Curtain x2", "Window Pane x6" },
        ["Party table"] = new[] { "Round Table", "Wine Bottle x3", "Champagne Coupe x30", "Pinata" },
        ["Office"] = new[] { "Ornate Mirror", "Office Desk", "Monitor", "Laptop", "Keyboard", "Mouse", "Desk Phone", "Stapler", "Pencil Cup", "Blue Pen", "Red Pen",
            "Fountain Pen", "Pencil", "Eraser", "Desk Lamp", "Printer Stand", "Laser Printer", "Water Cooler", "Cooler Bottle (19 L)",
            "Wet Floor Sign", "Wall Clock" },
        ["Gallery"] = new[] { "Plinth x3", "Marble Bust", "Cat Statue", "Horse Statue", "Terracotta Vase", "Clay Vase" },
        ["Living"] = new[] { "Pine Crate x2", "CRT TV", "Old TV", "Low Table", "Boombox", "Radio", "Saucer", "Teacup", "Sugar Bowl", "Tall Vase",
            "Round Vase", "Aquarium Stand", "Aquarium", "Sofa", "Sofa Cushions", "Ottoman" },
        ["Middle"] = new[] { "Glass Floor", "Glass Floor Frame", "Clothesline Post x2", "Clothesline", "Punching Bag", "Wine Bottle x2", "Light Bulb x2", "Lantern", "Chandelier" },
        ["Garage"] = new[] { "SUV Frame", "SUV Front Door", "SUV Front Door (right)", "SUV Rear Door", "SUV Rear Door (right)", "SUV Front Window", "SUV Front Window (right)",
            "SUV Rear Window", "SUV Rear Window (right)", "SUV Rear Glass", "SUV Hood",
            "SUV Roof", "SUV Windscreen", "SUV Tailgate", "SUV Headlight", "SUV Headlight (right)", "SUV Tail Light", "SUV Tail Light (right)",
            "SUV Grille", "SUV Bumper x2", "SUV Mirror", "SUV Mirror (right)",
            "SUV Fender", "SUV Fender (right)", "SUV Rear Fender", "SUV Rear Fender (right)", "SUV Side Panel", "SUV Side Panel (right)", "SUV Side Step", "SUV Side Step (right)",
            "SUV Wheel x2", "SUV Wheel (right) x2" },
        ["Rack area"] = new[] { "Fruit Table", "Watermelon x2", "Pumpkin", "Carrot Cake", "Chocolate Cake", "Pine Crate x3", "Cardboard Box",
            "Plastic Bottle x3", "Trash Can", "Rusty Trash Can" },
    };

    [Test]
    static void W01_EachZone_HoldsItsThings_InsideItsRectangle()
    {
        Room.Build(play: false);
        RoomLayout layout = Layout();
        foreach (RoomLayout.ZoneSpec zone in layout.zones)
        {
            T.Check(Expected.ContainsKey(zone.name), $"the zone '{zone.name}' is one of the spec's nine (4.4: the garage)");
            List<Transform> things = InZone(zone.name);
            var want = new Dictionary<string, int>();
            foreach (string entry in Expected[zone.name])
            {
                int x = entry.LastIndexOf(" x", System.StringComparison.Ordinal);
                bool counted = x > 0 && int.TryParse(entry.Substring(x + 2), out _);
                want[counted ? entry.Substring(0, x) : entry] = counted ? int.Parse(entry.Substring(x + 2)) : 1;
            }
            foreach (KeyValuePair<string, int> pair in want)
                T.Check(things.Count(t => t.name == pair.Key) == pair.Value,
                    $"{zone.name}: {pair.Value} x {pair.Key} (found {things.Count(t => t.name == pair.Key)})");
            T.Check(things.Count == want.Values.Sum(), $"{zone.name}: nothing else ({things.Count} things, expected {want.Values.Sum()}: {string.Join(", ", things.Select(t => t.name).Except(want.Keys).Distinct())})");
            foreach (Transform thing in things)
                T.Check(zone.Contains(thing.position.x, thing.position.z), $"{thing.name} stands inside the {zone.name} rectangle (at {thing.position})");
        }
        // The weapon rack on the south wall, in the rack area.
        GameObject rack = Sim.Find("Weapon Rack (pegboard)");
        T.Check(rack != null && rack.transform.position.z < -4.8f && Mathf.Abs(rack.transform.position.x) < 3f, "the weapon rack hangs on the south wall in the rack area");
        T.Check(Sim.FindAll<WeaponPickup>().Count == 18, "a pickup for each of the 18 weapons");
        Vector3 start = Sim.Find("Player").transform.position;
        T.Check(Mathf.Abs(start.x) < 0.01f && Mathf.Abs(start.z - -3.5f) < 0.01f, $"the player starts at (0, 0, -3.5) as the layout says (at {start})");
    }

    [Test]
    static void W02_NoStandInBoxes_TheirNamesAreGone_AndTheFiveThatSurvivedAreRealModels()
    {
        Room.Build(play: false);
        foreach (Breakable b in Sim.FindAll<Breakable>())
        {
            T.Check(b.GetComponent<BoxCollider>() == null || b.GetComponent<RealBody>() != null, $"{b.name} is a real item, not a box stand-in");
            T.Check(!b.transform.Cast<Transform>().Any(c => c.name == "Visual"), $"{b.name} has no stand-in cube");
            if (b.fracturedPrefab != null)
                foreach (Fragment f in b.fracturedPrefab.Fragments)
                    T.Check(!f.name.StartsWith("Piece "), $"{b.name}: no grid-fracture pieces ('{f.name}')");
        }
        var names = new HashSet<string>(Sim.FindAll<Breakable>().Select(b => b.name));
        foreach (string gone in new[] { "Beer Bottle", "Mason Jar", "Office Printer", "Old Monitor", "Porcelain Toilet", "Terracotta Pot", "Car Windshield (laminated)", "Wall Mirror" })
            T.Check(!names.Contains(gone), $"the stand-in '{gone}' is gone");
        foreach (string kept in new[] { "Wine Bottle", "Keyboard", "Coffee Mug", "Dinner Plate", "Pine Crate" })
        {
            Breakable b = Room.Get(kept);
            T.Check(b.GetComponent<RealBody>() != null && b.GetComponent<BoxCollider>() == null, $"'{kept}' is a real model now");
        }
        T.Check(Sim.FindAll<Assembly>().Count == 0, "no jointed chair stand-in (the room's chairs are glued graphs)");
    }

    /// <summary>Is 'thing' standing inside the box of 'washer' (a Dishwasher): its middle between the walls, above the floor of the tub.</summary>
    static bool InsideTub(GameObject washer, GameObject thing, Dictionary<GameObject, Bounds> bounds)
    {
        if (washer.name != "Dishwasher" || thing.name == "Dishwasher Door") return false;
        Bounds w = bounds[washer], t = bounds[thing];
        return Mathf.Abs(t.center.x - w.center.x) < w.extents.x - 0.03f && Mathf.Abs(t.center.z - w.center.z) < w.extents.z - 0.03f && t.min.y > w.min.y + 0.1f;
    }

    [Test]
    static void W03_NothingOverlaps_EverythingStandsOnTheFloorOnWhatTheLayoutNames_OrIsFixed()
    {
        Room.Build(play: false);
        RoomLayout layout = Layout();
        var things = new List<GameObject>();
        foreach (RoomLayout.ZoneSpec zone in layout.zones) foreach (Transform t in InZone(zone.name)) things.Add(t.gameObject);
        T.Check(things.Count >= 90, $"the room is full ({things.Count} things)");

        var bounds = things.ToDictionary(t => t, BoundsOf);
        var washing = new HashSet<GameObject>(things.Where(t => things.Any(w => InsideTub(w, t, bounds))));
        const float tolerance = 0.005f;
        for (int i = 0; i < things.Count; i++)
            for (int j = i + 1; j < things.Count; j++)
            {
                if (things[i].name == "Kitchen Shelves" || things[j].name == "Kitchen Shelves") continue; // what stands in its bays is inside its box
                if (InsideTub(things[i], things[j], bounds) || InsideTub(things[j], things[i], bounds)) continue; // the washing stands in the dishwasher's box
                if (washing.Contains(things[i]) && washing.Contains(things[j])) continue; // and a turned plate's box is wider than the plate: they settle in the editor
                if (things[i].name == "Dishwasher Door" || things[j].name == "Dishwasher Door") continue; // the door closes the tub's front, over the body's own boxes
                if (Nested(things[i].name, things[j].name)) continue; // bed linen lies on the bed, a pane sits in its frame, a curtain hangs from its rod
                if (things[i].name.StartsWith("SUV ") && things[j].name.StartsWith("SUV ")) continue; // the car's parts are bolted on its frame; AM01 checks them
                if (things[i].name == "Champagne Coupe" && things[j].name == "Champagne Coupe") continue; // a tower's coupes nest rim to bowl; W08 checks them
                Bounds a = bounds[things[i]], b = bounds[things[j]];
                bool overlap = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x) > tolerance
                            && Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y) > tolerance
                            && Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z) > tolerance;
                T.Check(!overlap, $"{things[i].name} at {a.center} and {things[j].name} at {b.center} overlap");
            }

        // Each one's underside rests on the floor (or the mat), on another thing's top, on a shelf, or it is fixed in place.
        var fixedNames = new HashSet<string>(layout.items.Where(it => it.standKind == RoomLayout.StandKind.Fixed || it.standKind == RoomLayout.StandKind.Wall || it.standKind == RoomLayout.StandKind.Hang)
            .Select(it => ManifestName(it.item)));
        var levels = new List<float> { 0f, 0.02f };
        levels.AddRange(things.Select(t => bounds[t].max.y));
        GameObject shelves = things.First(t => t.name == "Kitchen Shelves");
        levels.AddRange(layout.ShelfTops("kitchen_shelves").Select(top => shelves.transform.position.y + top));
        GameObject bed = things.First(t => t.name == "Gothic Bed");
        levels.AddRange(layout.ShelfTops("GothicBed_01").Select(top => bed.transform.position.y + top)); // the mattress lies on the slats
        GameObject washer = things.First(t => t.name == "Dishwasher");
        levels.AddRange(layout.ShelfTops("dishwasher").Select(top => washer.transform.position.y + top)); // its two racks
        foreach (GameObject thing in things)
        {
            if (fixedNames.Contains(thing.name)) continue;
            float bottom = bounds[thing].min.y;
            T.Check(levels.Any(level => Mathf.Abs(bottom - level) <= 0.004f), $"{thing.name} rests on something (its underside is at {bottom:F3})");
        }
    }

    static readonly string[][] NestedGroups =
    {
        new[] { "Gothic Bed", "Mattress", "Pillow", "Duvet" },
        new[] { "Window Frame", "Window Pane", "Curtain Rod", "Curtain" },
        new[] { "Clothesline Post", "Clothesline" },
        new[] { "Sofa", "Sofa Cushions" },
    };

    /// <summary>Two things that are meant to touch: one is made to lie on, hang from or sit inside the other.</summary>
    internal static bool Nested(string a, string b)
    {
        foreach (string[] group in NestedGroups) if (group.Contains(a) && group.Contains(b)) return true;
        return false;
    }

    static string ManifestName(string id)
    {
        if (SoftBuilder.IsPseudo(id)) return SoftBuilder.PseudoName(id);
        string path = RoomLayout.ManifestPath(id);
        T.Check(path != null && ItemBuilder.TryLoad(path, out ModelManifest m, out _), $"the manifest of {id} reads");
        ItemBuilder.TryLoad(path, out ModelManifest manifest, out _);
        return manifest.displayName;
    }

    [Test]
    static void W04_TheRoomsSurfaces_AreMadeOfWhatTheyLookLike()
    {
        Room.Build(play: false);
        ImpactSurface Surface(string name)
        {
            GameObject go = Sim.Find(name);
            T.Check(go != null, $"'{name}' is in the room");
            var surface = go.GetComponent<ImpactSurface>();
            T.Check(surface != null, $"'{name}' is an impact surface");
            return surface;
        }
        T.Check(Surface("Floor (concrete)").material == RealMaterial.Concrete, "the floor is concrete");
        GameObject floor = Sim.Find("Floor (concrete)");
        T.Check(Surface("Floor (concrete)").hitLayers.heavy.HasClips, "what lands on the floor is heard (recorded stone)");
        ImpactSurface wall = Surface("Steel Throwing Wall");
        T.Check(wall.material == RealMaterial.Steel, "the throwing wall is steel");
        GameObject party = Sim.FindAll<Breakable>().First(b => b.name == "Round Table").gameObject;
        T.Check(wall.transform.position.z > party.transform.position.z + 0.7f
                && Mathf.Abs(wall.transform.position.x - party.transform.position.x) < 2.5f, "the steel wall stands behind the party table");
        T.Check(Surface("Plywood Wall South").material == RealMaterial.Plywood && Surface("Ceiling").material == RealMaterial.Plywood, "the walls are plywood");
        ImpactSurface mat = Surface("Gym Mat (rubber)");
        T.Check(mat.hardness < floor.GetComponent<ImpactSurface>().hardness, "the gym mat is softer than the floor");
        GameObject rack = Sim.Find("Weapon Rack (pegboard)");
        T.Check(Mathf.Abs(mat.transform.position.x - rack.transform.position.x) < 1f && mat.transform.position.z > rack.transform.position.z
                && mat.transform.position.z < rack.transform.position.z + 2f, "the gym mat lies in front of the weapon rack");
        T.Check(mat.GetComponent<Collider>().sharedMaterial.name == DefaultContent.RubberMat, "the mat has the rubber physics material");
        foreach (ImpactSurface s in Sim.FindAll<ImpactSurface>().Where(s => s.transform.parent != null && s.transform.parent.name == "Environment"))
            T.Check(s.hitLayers.heavy.HasClips || s.name.StartsWith("Rack:") || s.name.StartsWith("Weapon Rack"), $"{s.name} sounds like what it is");
    }

    [Test]
    static void W05_WithThreeItemsMissing_TheRoomStillBuilds_AndTheDialogNamesExactlyThose()
    {
        string[] gone = { "dishwasher", "marble_bust_01", "pumpkin" };
        Sim.Reset();
        FakeProject.Reset();
        foreach (string id in gone)
            foreach (string path in FakeProject.Assets.Keys.Where(k => k.StartsWith("Assets/Models/") && k.Contains("/" + id + "/")).ToList())
                FakeProject.Assets.Remove(path);
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
        TestRoomBuilder.CreateTestRoom();

        string dialog = FakeProject.Dialogs.First(d => d.Contains("Not found:"));
        string line = dialog.Split('\n').First(l => l.StartsWith("Not found:"));
        string[] listed = line.Substring("Not found:".Length).Split('.')[0].Split(',').Select(s => s.Trim()).OrderBy(s => s).ToArray();
        T.Check(listed.SequenceEqual(gone.OrderBy(s => s)), $"the dialog lists exactly the missing items (it says: {line})");
        var names = Sim.FindAll<Breakable>().Select(b => b.name).ToList();
        T.Check(!names.Contains("Marble Bust") && !names.Contains("Pumpkin"), "the missing items are not in the room");
        T.Check(names.Contains("Wine Bottle") && names.Contains("Watermelon") && names.Contains("Keyboard"), "everything else is");
        T.Check(FakeProject.SavedScenes.Contains(TestRoomBuilder.ScenePath), "the scene was saved");
    }

    [Test]
    static void W05B_TheLayoutFile_IsCheckedWhenRead()
    {
        const string Head = "{\"version\":1,\"room\":{\"size\":{\"x\":14,\"y\":3,\"z\":10}},\"start\":{\"position\":{\"x\":0,\"y\":0,\"z\":-3.5},\"yaw\":0},"
            + "\"zones\":[{\"name\":\"Z\",\"min\":{\"x\":-1,\"z\":-1},\"max\":{\"x\":1,\"z\":1}}],\"shelves\":[{\"item\":\"s\",\"tops\":[0.5]}],\"items\":[";
        string Item(string body) => Head + "{\"item\":\"a\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0}," + body + "}]}";
        void Rejects(string json, string why, string fragment)
        {
            bool ok = RoomLayout.TryRead(json, out RoomLayout layout, out string error);
            T.Check(!ok && layout == null && error.Contains(fragment), $"{why}: rejected with '{fragment}' (got: {error})");
        }
        T.Check(RoomLayout.TryRead(Item("\"yaw\":0,\"stand\":\"floor\""), out RoomLayout good, out string problem), "a good layout reads: " + problem);
        T.Check(good.items[0].standKind == RoomLayout.StandKind.Floor && good.items[0].count == 1 && good.items[0].stack == "none", "its defaults are one copy, no stack");

        Rejects("not json", "garbage", "JSON");
        Rejects(Item("\"stand\":\"floor\"").Replace("\"version\":1", "\"version\":9"), "a newer version", "version");
        Rejects(Item("\"stand\":\"floor\"").Replace("\"zone\":\"Z\"", "\"zone\":\"Nowhere\""), "an unlisted zone", "Nowhere");
        Rejects(Item("\"stand\":\"floor\"").Replace("\"x\":0,\"y\":0,\"z\":0", "\"x\":5,\"y\":0,\"z\":0"), "outside its zone", "outside its zone");
        Rejects(Item("\"stand\":\"sideways\""), "an unknown stand", "stand");
        T.Check(RoomLayout.TryRead(Item("\"stand\":\"wall\""), out RoomLayout wall, out problem) && wall.items[0].standKind == RoomLayout.StandKind.Wall, "a wall item reads: " + problem);
        Rejects(Item("\"stand\":\"hang\""), "a hung item with no drop", "drop");
        Rejects(Item("\"stand\":\"hang\",\"drop\":4"), "a drop longer than the hook is high", "under the floor");
        Rejects(Item("\"stand\":\"hang\",\"drop\":0.5,\"count\":2,\"stack\":\"row\"").Replace("\"x\":0,\"y\":0,\"z\":0", "\"x\":0,\"y\":2,\"z\":0"), "two hung items in one entry", "one copy");
        Rejects(Item("\"stand\":\"floor\",\"count\":3"), "copies with no stack", "stack");
        Rejects(Item("\"stand\":\"floor\",\"count\":0"), "a count of 0", "count");
        Rejects(Item("\"stand\":\"floor\",\"stack\":\"heap\""), "an unknown stack", "heap");
        Rejects(Item("\"stand\":\"on:table\""), "a host not placed before it", "isn't placed before it");
        Rejects(Item("\"stand\":\"on:a#1\"").Replace("\"item\":\"a\"", "\"item\":\"b\""), "a host that isn't there", "isn't placed");
        Rejects(Head + "{\"item\":\"s\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"stand\":\"floor\"},"
            + "{\"item\":\"a\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"stand\":\"on:s#4\"}]}", "a shelf the host doesn't have", "shelf 4");
        T.Check(RoomLayout.TryRead(Head + "{\"item\":\"s\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"stand\":\"floor\"},"
            + "{\"item\":\"a\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"stand\":\"on:s#0\",\"count\":2,\"stack\":\"row\"}]}", out RoomLayout shelf, out problem),
            "a row on a shelf reads: " + problem);
        T.Check(shelf.items[1].shelf == 0 && shelf.items[1].host == "s", "the shelf and host are read from 'on:s#0'");
        // A tower (11.3) stands on the top of an item, once; its size is the graphics level's.
        string Tower(string stand, int count) => Head + "{\"item\":\"s\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"stand\":\"floor\"},"
            + "{\"item\":\"a\",\"zone\":\"Z\",\"position\":{\"x\":0,\"y\":0,\"z\":0},\"stand\":\"" + stand + "\",\"count\":" + count + ",\"stack\":\"tower\"}]}";
        T.Check(RoomLayout.TryRead(Tower("on:s", 1), out RoomLayout tower, out problem) && tower.items[1].stack == "tower", "a tower on an item reads: " + problem);
        Rejects(Tower("on:s", 3), "a tower with a count", "tower");
        Rejects(Tower("floor", 1), "a tower on the floor", "tower");
        Rejects(Tower("on:s#0", 1), "a tower on a shelf", "tower");
    }

    // ------------------------------------------------------------------------------------------------ 11.2: HERE, photo textures, lights

    [Test]
    static void W06_NoRageThePlayerCanSee_AndHereIsPaintedWhereRageWas()
    {
        Room.Build(play: false);
        bool Rage(string text) => text != null && System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![A-Za-z])rage(?![a-z])", System.Text.RegularExpressions.RegexOptions.IgnoreCase); // the word, not "average" or "garage"
        foreach (Transform t in Sim.FindAll<Transform>())
            if (!t.name.StartsWith("[Rage Room")) T.Check(!Rage(t.name), $"object '{t.name}' says rage");
        foreach (string path in FakeProject.Assets.Keys.Where(p => p.StartsWith("Assets/_Project/Generated/Room/") || p.StartsWith("Assets/_Project/Art/Room/")))
            T.Check(!Rage(System.IO.Path.GetFileName(path)) || System.IO.Path.GetFileName(path).StartsWith("RageRoom_"), $"asset '{path}' says rage"); // RageRoom_ is the kit's internal prefix, never shown
        foreach (string name in RoomLook.MaterialNames) T.Check(!Rage(name), $"material '{name}' says rage");

        // the words on the walls are HERE, SMASH, BREAK and the target
        GameObject here = Sim.Find("Spray paint: HERE");
        T.Check(here != null && here.GetComponent<MeshRenderer>().sharedMaterial.name == RoomLook.PaintHere, "a HERE decal is painted");
        T.Check(Sim.Find("Spray paint: RAGE") == null, "and the RAGE one is gone");
        T.Check(Sim.Find("Spray paint: SMASH") != null && Sim.Find("Spray paint: BREAK") != null && Sim.Find("Spray paint: target") != null, "SMASH, BREAK and the target stay");
        // where RAGE was: a side wall (the west one), at eye height, facing into the room
        T.Check(here.transform.position.x < -6.9f && here.transform.position.y > 1.2f && here.transform.position.y < 2f && Vector3.Dot(here.transform.forward, Vector3.right) < -0.99f,
            $"HERE is on the west wall at eye height, facing the room ({here.transform.position})");
        T.Check(FakeProject.Assets.ContainsKey("Assets/_Project/Art/Room/Room_Graffiti_Here.png") && !FakeProject.Assets.ContainsKey("Assets/_Project/Art/Room/Room_Graffiti_Rage.png"),
            "the HERE texture ships and the RAGE one doesn't");

        // the runtime scripts hold no player-visible string that says rage (the Tools menu and inspector tooltips are the tool's own)
        foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(FakeProject.KitRoot, "Assets", "_Project", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
        {
            if (file.Contains(System.IO.Path.DirectorySeparatorChar + "Editor" + System.IO.Path.DirectorySeparatorChar)) continue;
            foreach (string line in System.IO.File.ReadAllLines(file))
            {
                if (!Rage(line)) continue;
                string t = line.Trim();
                bool internalName = t.StartsWith("namespace") || t.StartsWith("using ") || t.StartsWith("//") || t.StartsWith("///") || t.StartsWith("#")
                    || t.Contains("[AddComponentMenu") || t.Contains("[CreateAssetMenu") || t.Contains("[Tooltip") || t.Contains("[Header") || t.Contains("Tools > Rage Room") || t.Contains("RageRoom");
                T.Check(internalName, $"{System.IO.Path.GetFileName(file)}: '{t}' shows the player the word rage");
            }
        }
    }

    [Test]
    static void W07_FloorWallsAndShelving_WearPhotoTextures_AtRealSize_AndTheLightingFitsTheBiggerRoom()
    {
        Room.Build(play: false);
        void Photo(string material, string albedo, string normal, float metres)
        {
            Material m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"{RoomLook.Folder}/{material}.mat");
            T.Check(m != null, $"{material} exists");
            T.Check(m.GetTexture("_BaseMap") != null && m.GetTexture("_BaseMap").name == albedo, $"{material}: the photo {albedo}");
            T.Check(m.GetTexture("_BumpMap") != null && m.GetTexture("_BumpMap").name == normal, $"{material}: its normal map {normal}");
            T.Near(m.GetTextureScale("_BaseMap").x, 1f / metres, 0.001f, $"{material}: one repeat is {metres} m, so it is at real size");
        }
        Photo(RoomLook.FloorPatches, "FloorAtlas_Albedo", "FloorAtlas_Normal", 1f); // the floor atlas (AO01)
        Photo(RoomLook.Plywood, "Room43_Wall_Albedo", "Room43_Wall_Normal", 1.6f);
        Photo(RoomLook.StainedWood, "Room43_Shelf_Albedo", "Room43_Shelf_Normal", 0.74f); // the weapon rack's pegboard
        var floor = Sim.Find("Floor (concrete)").GetComponentsInChildren<MeshRenderer>(true).First(r => r.gameObject.name != "Floor (concrete)");
        T.Check(floor.sharedMaterial == UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"{RoomLook.Folder}/{RoomLook.FloorPatches}.mat"), "the floor wears the floor patches");

        // lit by few enough lights, and reflected from a probe that covers the whole 14 x 10 m floor
        int limit = FakeProject.MobilePipeline.maxAdditionalLightsCount;
        RageRoom.EditorTools.RoomBake.SetLamps(LightmapBakeType.Realtime); // 4.3: the case that counts is the live fallback (baked lights cost nothing live)
        List<Light> lights = Sim.FindAll<Light>().Where(l => l.type != LightType.Rectangle).ToList(); // area lights exist only in the bake
        int worst = 0;
        foreach (string name in new[] { "Floor (concrete)", "Steel Throwing Wall", "Plywood Wall South", "Plywood Wall East", "Plywood Wall West", "Ceiling" })
            foreach (MeshRenderer tile in Sim.Find(name).GetComponentsInChildren<MeshRenderer>(true).Where(r => r.gameObject.name != name))
            {
                int n = lights.Count(l => Near(tile.bounds, l.transform.position) < l.range);
                worst = System.Math.Max(worst, n);
            }
        T.Check(worst <= limit, $"no tile is within reach of more than {limit} lights (worst {worst})");
        ReflectionProbe probe = Sim.FindAll<ReflectionProbe>().Single(p => p.name == "Reflections (wet floor, glass, steel)");
        Bounds box = new Bounds(probe.transform.position + probe.center, probe.size);
        T.Check(box.min.x <= -7f && box.max.x >= 7f && box.min.z <= -5f && box.max.z >= 5f, $"the reflection probe covers the 14 x 10 m floor ({box.min} to {box.max})");
    }

    static float Near(Bounds b, Vector3 p)
    {
        var closest = new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), Mathf.Clamp(p.y, b.min.y, b.max.y), Mathf.Clamp(p.z, b.min.z, b.max.z));
        return (closest - p).magnitude;
    }
}

/// <summary>Stacks that stand: the champagne tower, the shelves of plates (spec §6.13, Task 11.3).</summary>
static class W_Stacks
{
    [System.Serializable] class PoseFile { public int tiers; public PoseEntry[] pieces; }
    [System.Serializable] class PoseEntry { public int tier; public Vector3 position; public Quaternion rotation; }

    static List<Breakable> Coupes() => Sim.FindAll<Breakable>().Where(b => b.name == "Champagne Coupe").ToList();

    static float TopOfTable()
    {
        GameObject table = Room.Get("Round Table").gameObject;
        return table.GetComponentsInChildren<Renderer>(true).Max(r => r.bounds.max.y);
    }

    static PoseFile Poses(int tiers)
    {
        var text = AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/_Project/Data/Rooms/ChampagneTower_{tiers}.json");
        T.Check(text != null, $"Bullet's settled poses for {tiers} tiers ship with the kit");
        return JsonUtility.FromJson<PoseFile>(text.text);
    }

    [Test]
    static void W08_TheChampagneTower_Has30Coupes_InTiersOf16_9_4_1_AtBulletsPoses_AllAsleep()
    {
        Room.Build(play: false);
        List<Breakable> coupes = Coupes();
        T.Check(LevelBudgets.ChampagneTiers == 4, "High builds 4 tiers");
        T.Check(coupes.Count == 30, $"30 coupes ({coupes.Count})");
        Transform table = Room.Get("Round Table").transform;
        float top = TopOfTable();
        PoseFile file = Poses(4);
        T.Check(file.pieces.Length == 30 && Enumerable.Range(0, 4).Select(t => file.pieces.Count(p => p.tier == t)).SequenceEqual(new[] { 16, 9, 4, 1 }),
            "Bullet settled tiers of 16, 9, 4 and 1");

        // Each coupe is where Bullet left one: its pose is relative to the middle of the table top.
        var taken = new HashSet<Breakable>();
        foreach (PoseEntry pose in file.pieces)
        {
            Vector3 want = new Vector3(table.position.x + pose.position.x, top + pose.position.y, table.position.z + pose.position.z);
            Breakable at = coupes.Where(c => !taken.Contains(c)).OrderBy(c => (c.transform.position - want).magnitude).First();
            T.Check((at.transform.position - want).magnitude <= 0.001f, $"tier {pose.tier}: a coupe within 1 mm of {want} (nearest is {(at.transform.position - want).magnitude * 1000f:F2} mm off)");
            T.Check(Quaternion.Angle(at.transform.rotation, pose.rotation) <= 0.1f, $"tier {pose.tier}: and turned as Bullet had it");
            taken.Add(at);
        }

        // None inside another: a tier's coupes are a rim apart, and a tier stands on the one below it.
        for (int i = 0; i < coupes.Count; i++)
            for (int j = i + 1; j < coupes.Count; j++)
            {
                Vector3 d = coupes[j].transform.position - coupes[i].transform.position;
                float across = new Vector2(d.x, d.z).magnitude;
                T.Check(across >= 0.108f || Mathf.Abs(d.y) >= 0.125f, $"coupes {i} and {j} overlap ({across * 100f:F1} cm across, {d.y * 100f:F1} cm up)");
            }

        // The room settled them in the editor: stepped by hand, in Script mode, and the mode put back.
        T.Check(Physics.SimulatedSeconds >= 2f && Physics.SimulateCalls >= 240, $"the stacks were settled for 2 s at 1/120 s ({Physics.SimulatedSeconds:F2} s in {Physics.SimulateCalls} steps)");
        T.Check(Physics.simulationMode == SimulationMode.FixedUpdate, "and the physics mode is back to normal");

        Room.Play();
        foreach (Breakable c in Coupes())
            T.Check(c.GetComponent<Rigidbody>().IsSleeping(), $"a coupe at {c.transform.position} starts asleep");
    }

    [Test]
    static void W09_PlatesAndCoupes_AreStacked_12And4Iterations_AndStartAsleep()
    {
        Room.Build(play: false);
        string[] stacked = { "Champagne Coupe", "Dinner Plate", "Side Plate", "Bowl", "Pint Glass", "Coffee Mug", "Wine Glass" };
        Room.Play();
        foreach (string name in stacked)
        {
            List<Breakable> items = Sim.FindAll<Breakable>().Where(b => b.name == name && b.transform.parent.name != "Dining").ToList();
            T.Check(items.Count > 0, $"the room has {name}s");
            foreach (Breakable item in items)
            {
                var real = item.GetComponent<RealBody>();
                var body = item.GetComponent<Rigidbody>();
                T.Check(real != null && real.bodyClass == BodyClass.Stacked && real.startAsleep, $"{name} at {item.transform.position}: Stacked, and set to start asleep");
                T.Check(body.solverIterations == 12 && body.solverVelocityIterations == 4, $"{name}: 12 position and 4 velocity iterations");
                T.Check(body.IsSleeping(), $"{name} at {item.transform.position} is asleep at Play");
            }
        }
        // What isn't stacked keeps the ordinary accuracy and isn't put to sleep by the builder.
        var bottle = Room.Get("Wine Bottle").GetComponent<RealBody>();
        T.Check(bottle.bodyClass == BodyClass.Default && !bottle.startAsleep && Room.Get("Wine Bottle").GetComponent<Rigidbody>().solverIterations == 8,
            "a wine bottle on the table is an ordinary body");
    }

    [Test]
    static void W10_AFullSwingIntoTheBottomTier_ToppleOrBreakCoupes_AndThirtyBreakingAtOnce_IsKeptWithinTheBodyBudget()
    {
        Room.Build();
        List<Breakable> coupes = Coupes();
        var start = coupes.ToDictionary(c => c, c => c.transform.position);
        float top = TopOfTable();
        Breakable low = coupes.Where(c => c.transform.position.y < top + 0.05f).OrderByDescending(c => c.transform.position.x).First();

        Room.Equip("baseball_bat");
        Room.StandAndAim(Room.CenterOf(low), 1.0f, Vector3.right);
        Room.SwingOnce(1f);
        T.Check(Room.Hits.Any(h => h.breakable != null && h.breakable.name == "Champagne Coupe"), "the swing reached the tower's bottom tier");
        int disturbed = coupes.Count(c => !c.isActiveAndEnabled || c.Solver == null || c.Solver.Damage01 > 0f || (c.transform.position - start[c]).magnitude > 0.02f);
        T.Check(disturbed >= 1, $"it broke or moved at least one coupe ({disturbed})");

        // Thirty at once: break every coupe in one frame. The new bodies stay within the level's cap; the rest of the pieces are dust.
        Room.Build();
        coupes = Coupes();
        DebrisManager debris = Sim.FindAll<DebrisManager>().Single();
        Sim.Run(2f); // the sets are prewarmed two a frame
        int before = Sim.FindAll<Rigidbody>().Count;
        foreach (Breakable c in coupes)
            c.Break(new ImpactInfo { point = Room.CenterOf(c), normal = Vector3.up, damageImpulse = 80f, source = ImpactSource.Environment });
        int made = Sim.FindAll<Rigidbody>().Count - before;
        T.Check(debris.NewBodiesThisFrame > 0 && debris.NewBodiesThisFrame <= LevelBudgets.NewBodiesPerFrame,
            $"30 coupes broke in one frame, with {debris.NewBodiesThisFrame} new bodies (cap {LevelBudgets.NewBodiesPerFrame})");
        T.Check(made <= LevelBudgets.NewBodiesPerFrame, $"and no more than {LevelBudgets.NewBodiesPerFrame} bodies appeared ({made})");
        Sim.Run(1f);
        T.Check(Sim.Errors.Count == 0, "nothing threw");
    }
}


/// <summary>Things that do something when they are hit or left alone: the dishwasher door, the printer, the cooler, the screens (spec §6.2, §6.10).</summary>
static class W_Items
{
    static void PressE()
    {
        FakeInput.Press(Keyboard.current.eKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.eKey);
        Sim.Run(0.2f);
    }

    [Test]
    static void W11_TheDishwasherDoor_IsLatched_UntilE_OrABlowOf15NewtonSeconds_AndItsRacksHoldTheWashing()
    {
        Room.Build();
        DishwasherDoor door = Sim.FindAll<DishwasherDoor>().Single();
        Breakable washer = Room.Get("Dishwasher");
        var own = door.GetComponent<Rigidbody>();
        T.Check(own.isKinematic && !door.IsOpen && door.Joint == null, "the door starts latched: kinematic, with no hinge");
        T.Check(door.body == washer.GetComponent<Rigidbody>(), "and it will hang from the dishwasher's own body");
        T.Check(!door.Strike(5f) && !door.IsOpen && own.isKinematic, "a 5 N·s tap leaves it shut");
        T.Check(!door.Strike(14.9f) && !door.IsOpen, "so does 14.9 N·s");

        // E, looking at it from the front: the door is on the dishwasher's +Z side.
        Room.StandAndAim(Room.CenterOf(door), 1.0f, door.transform.forward);
        PressE();
        T.Check(door.IsOpen && !own.isKinematic, "E opens the door it looks at");
        HingeJoint hinge = door.Joint;
        T.Check(hinge != null && hinge.connectedBody == washer.GetComponent<Rigidbody>(), "on a hinge to the dishwasher");
        T.Check(hinge.useLimits && hinge.limits.min == 0f && hinge.limits.max == 95f, $"which swings 0 to 95 degrees ({hinge.limits.min} to {hinge.limits.max})");
        T.Check(hinge.axis == Vector3.right && hinge.anchor == Vector3.zero, "about the door's bottom edge, along its own width");
        T.Check(!hinge.enableCollision, "and the door doesn't fight the body it hangs from");
        Sim.Run(0.5f);
        T.Check(Sim.Errors.Count == 0 && Sim.Warnings.Count(w => w.Contains("Joint")) == 0, "nothing complained");

        // 20 N·s opens it too.
        Room.Build();
        door = Sim.FindAll<DishwasherDoor>().Single();
        T.Check(door.Strike(20f) && door.IsOpen && !door.GetComponent<Rigidbody>().isKinematic, "a blow of 20 N·s opens it");
        T.Check(!door.Strike(20f), "and opening it twice does nothing");

        // A real swing of the sledgehammer opens it, and a bat's tap at the same spot doesn't have to.
        Room.Build();
        door = Sim.FindAll<DishwasherDoor>().Single();
        Room.Equip("sledgehammer_01");
        Room.StandAndAim(Room.CenterOf(door), 1.2f, door.transform.forward);
        Room.SwingOnce(1f);
        T.Check(Room.Hits.Any(h => h.collider != null && h.collider.GetComponentInParent<DishwasherDoor>() == door), "the sledgehammer reached the door");
        T.Check(door.IsOpen, "and a full swing opens it");

        // The washing: plates and glasses on the two racks, inside the tub, at rest and asleep.
        Room.Build();
        washer = Room.Get("Dishwasher");
        Bounds tub = washer.GetComponentInChildren<Collider>().bounds;
        var inside = Sim.FindAll<Breakable>().Where(b => b != washer && Mathf.Abs(b.transform.position.x - washer.transform.position.x) < 0.3f
            && Mathf.Abs(b.transform.position.z - washer.transform.position.z) < 0.3f && b.transform.position.y > washer.transform.position.y + 0.1f
            && b.transform.position.y < washer.transform.position.y + 0.8f).ToList();
        T.Check(inside.Count == 9, $"nine things in the tub ({inside.Count}): " + string.Join(", ", inside.Select(b => b.name)));
        T.Check(inside.Count(b => b.name == "Dinner Plate") == 3 && inside.Count(b => b.name == "Wine Glass") == 2
            && inside.Count(b => b.name == "Pint Glass") == 2 && inside.Count(b => b.name == "Coffee Mug") == 2, "three plates, two wine glasses, two pints and two mugs");
        float lower = washer.transform.position.y + 0.2265f, upper = washer.transform.position.y + 0.5065f;
        float Bottom(Breakable b) => b.GetComponentsInChildren<Renderer>().Min(r => r.bounds.min.y);
        foreach (Breakable b in inside)
        {
            float bottom = Bottom(b);
            bool onLower = bottom > lower - 0.02f && bottom < lower + 0.08f, onUpper = bottom > upper - 0.02f && bottom < upper + 0.08f; // a plate may sit on the plate below
            T.Check(onLower || onUpper, $"{b.name} stands on a rack, or on a plate on one (its bottom is {bottom - washer.transform.position.y:F3} m up)");
            var real = b.GetComponent<RealBody>();
            T.Check(real.bodyClass == BodyClass.Stacked && real.startAsleep, $"{b.name} in the tub is a stacked, sleeping body");
        }
        T.Check(inside.Any(b => Mathf.Abs(Bottom(b) - lower) < 0.02f) && inside.Any(b => Mathf.Abs(Bottom(b) - upper) < 0.02f), "something stands right on each rack");
        Room.Play();
        foreach (Breakable b in inside) T.Check(b.GetComponent<Rigidbody>().IsSleeping(), $"{b.name} in the tub is asleep at Play");
    }

    [Test]
    static void W12_AHardHitOnThePrinter_ThrowsTwoToFiveSheets_EachFallingLikePaper_AndNeverMoreThanSix()
    {
        Room.Build();
        Breakable machine = Room.Get("Laser Printer");
        Printer printer = machine.GetComponent<Printer>();
        T.Check(printer != null && printer.SheetCount == 6, $"the printer keeps a pool of 6 sheets ({printer?.SheetCount})");
        T.Check(printer.InFlight == 0, "none are out yet");
        float loud = machine.profile.loudImpulse;

        machine.ApplyImpact(new ImpactInfo { point = Room.CenterOf(machine), normal = Vector3.up, damageImpulse = 0.25f * loud, source = ImpactSource.Tool });
        T.Check(printer.InFlight == 0, "a blow under 30% of the loud impulse throws no paper (it doesn't even mark the printer)");

        machine.ApplyImpact(new ImpactInfo { point = Room.CenterOf(machine), normal = Vector3.up, damageImpulse = 0.5f * loud, source = ImpactSource.Tool });
        int thrown = printer.InFlight;
        T.Check(thrown >= 2 && thrown <= 5, $"a hard blow throws 2 to 5 sheets ({thrown})");
        var sheets = printer.ActiveSheets.ToList();
        float t0 = Time.time;
        float top = sheets.Max(b => b.position.y);
        T.Check(sheets.All(b => b.GetComponent<RealBody>().flutters && Mathf.Approximately(b.GetComponent<RealBody>().plateChord, 0.21f)), "they are paper: fluttering plates 21 cm across");
        T.Check(sheets.All(b => b.linearVelocity.y > 0.5f && b.linearVelocity.y < 1.6f), $"they leave the tray going up at about 1 m/s ({string.Join(", ", sheets.Select(b => b.linearVelocity.y.ToString("F2")))})");
        T.Check(sheets.All(b => Vector3.Dot(b.linearVelocity, machine.transform.forward) > 0.3f), "and out towards the front");
        var start = sheets.Select(b => b.position).ToList();
        var v0 = sheets.Select(b => b.linearVelocity.y).ToList();

        Sim.Run(0.9f);
        float elapsed = Time.time - t0;
        for (int i = 0; i < sheets.Count; i++)
        {
            float freeFall = start[i].y + v0[i] * elapsed - 0.5f * 9.81f * elapsed * elapsed;
            T.Check(sheets[i].position.y > freeFall + 0.05f, $"sheet {i} falls more slowly than a stone would ({sheets[i].position.y:F2} m, free fall {freeFall:F2} m)");
            T.Check(sheets[i].linearVelocity.y > -9.81f * elapsed + v0[i] + 0.3f, $"sheet {i}: and its fall speed is held back by the air ({sheets[i].linearVelocity.y:F2} m/s)");
        }

        // Hit it many times: the pool is six, and the oldest sheets are reused.
        for (int i = 0; i < 6; i++)
            machine.ApplyImpact(new ImpactInfo { point = Room.CenterOf(machine), normal = Vector3.up, damageImpulse = 0.4f * loud, source = ImpactSource.Tool });
        T.Check(printer.InFlight <= 6, $"never more than 6 sheets out ({printer.InFlight})");
        T.Check(printer.SheetCount == 6, "and the pool is still the same six sheets");
        T.Check(Sim.Errors.Count == 0, "nothing threw");
    }

    [Test]
    static void W13_ACrackedCoolerBottle_LeaksFivePercentOfAKilogramPerSecondPerCrack_DownToTheEmptyBottle_AndWetsTheFloor()
    {
        WetPatches.Clear();
        Room.Build();
        Breakable bottle = Room.Get("Cooler Bottle (19 L)");
        LeakingBottle leak = bottle.GetComponent<LeakingBottle>();
        Rigidbody body = bottle.GetComponent<Rigidbody>();
        T.Check(leak != null, "the cooler bottle can leak");
        float full = body.mass;
        T.Check(full > 15f, $"it starts full ({full:F1} kg)");
        T.Check(leak.Cracks == 0 && leak.Leaked == 0f && leak.Puddle == null, "a whole bottle leaks nothing");
        Sim.Run(5f);
        T.Check(Mathf.Approximately(body.mass, full), "and stays full");

        float hard = bottle.profile.loudImpulse;
        bottle.ApplyImpact(new ImpactInfo { point = Room.CenterOf(bottle), normal = Vector3.forward, damageImpulse = 0.5f * hard, source = ImpactSource.Tool });
        T.Check(leak.Cracks == 1 && Mathf.Approximately(leak.LeakRate, 0.05f), $"one crack leaks 0.05 kg/s ({leak.LeakRate})");
        Sim.Run(10f);
        T.Check(Mathf.Abs(full - body.mass - 0.5f) < 0.03f, $"in 10 s it lost half a kilogram ({full - body.mass:F3} kg)");
        T.Check(Mathf.Abs(leak.Leaked - (full - body.mass)) < 2e-3f, $"and what it lost is what it leaked ({leak.Leaked:F4} vs {full - body.mass:F4})");

        bottle.ApplyImpact(new ImpactInfo { point = Room.CenterOf(bottle), normal = Vector3.forward, damageImpulse = 0.5f * hard, source = ImpactSource.Tool });
        T.Check(leak.Cracks == 2 && Mathf.Approximately(leak.LeakRate, 0.10f), $"a second crack doubles it ({leak.LeakRate})");
        float before = body.mass;
        Sim.Run(10f);
        T.Check(Mathf.Abs(before - body.mass - 1.0f) < 0.05f, $"1 kg in 10 s now ({before - body.mass:F3} kg)");

        // The puddle: centred where it first leaked, 2 mm deep, wet to walk and slide through.
        Puddle puddle = leak.Puddle;
        T.Check(puddle != null, "it feeds a puddle");
        float litres = leak.Leaked;
        float expect = Mathf.Sqrt(litres * 0.001f / (Mathf.PI * Puddle.Depth));
        T.Check(Mathf.Abs(puddle.Radius - expect) < 0.01f, $"whose radius follows from 2 mm of {litres:F2} kg ({puddle.Radius:F3} m, wanted {expect:F3})");
        Vector3 centre = puddle.transform.position;
        T.Check(Mathf.Abs(centre.y) < 0.02f, $"it lies on the floor ({centre.y:F3})");
        T.Check(Mathf.Approximately(WetPatches.FrictionScale(centre), 0.35f), "friction in it is 0.35x");
        T.Check(Mathf.Approximately(WetPatches.FrictionScale(centre + new Vector3(puddle.Radius + 0.2f, 0f, 0f)), 1f), "and normal outside it");
        Vector3 fixedAt = centre;
        Sim.Run(5f);
        T.Check(puddle.Radius > expect && puddle.transform.position == fixedAt, "it keeps growing about the same centre");
        T.Check(WetPatches.Count == 1, "as one patch");

        // Down to the empty bottle, and no further: the rest of the 20 kg was water.
        for (int i = 0; i < 30; i++)
            bottle.ApplyImpact(new ImpactInfo { point = Room.CenterOf(bottle), normal = Vector3.forward, damageImpulse = 0.5f * hard, source = ImpactSource.Tool });
        Sim.Run(40f);
        T.Check(Mathf.Approximately(body.mass, 0.7f), $"the empty bottle weighs 0.7 kg ({body.mass:F3})");
        float radius = puddle.Radius;
        Sim.Run(5f);
        T.Check(puddle.Radius == radius && leak.IsLeaking == false, "and then the leaking stops");
        T.Check(radius <= Puddle.MaxRadius + 1e-4f, $"the puddle stays within {Puddle.MaxRadius} m ({radius:F2})");
        T.Check(body.inertiaTensor.x < 0.3f * 20f, "its inertia went down with its mass");
        T.Check(Sim.Errors.Count == 0, "nothing threw");
    }

    [Test]
    static void W14_AScreen_GlowsAndHisses_UntilItsGlassBreaks_ThenFlickersSparksAndGoesDark()
    {
        Room.Build();
        Breakable monitor = Room.Get("Monitor");
        ScreenGlow screen = monitor.GetComponent<ScreenGlow>();
        T.Check(screen != null, "a monitor has a screen glow");
        T.Check(screen.Current == ScreenGlow.State.Lit && screen.IsHissing, "its screen is lit and hissing");
        Sim.Run(2f);
        T.Check(screen.Current == ScreenGlow.State.Lit && screen.IsHissing, "and stays so");
        T.Check(screen.LoopHandle < 0, "out of earshot it holds no loop voice (there are only six)");
        Room.StandAndAim(Room.CenterOf(monitor), 1.5f, monitor.transform.forward);
        Sim.Run(0.6f);
        T.Check(screen.LoopHandle >= 0, $"close by, its hiss plays on a loop voice ({screen.LoopHandle})");

        // A knock that doesn't break the glass changes nothing.
        monitor.ApplyImpact(new ImpactInfo { point = Room.CenterOf(monitor), normal = Vector3.back, damageImpulse = 1f, source = ImpactSource.Tool });
        Sim.Run(0.2f);
        T.Check(screen.Current == ScreenGlow.State.Lit, "a light knock leaves the screen alone");

        // Smash it: the glass comes off. It flickers for 0.6 s, sparks and hisses out.
        int sparks = screen.SparkBursts;
        monitor.Break(new ImpactInfo { point = Room.CenterOf(monitor), normal = Vector3.back, damageImpulse = 400f, source = ImpactSource.Tool });
        T.Check(screen.Current == ScreenGlow.State.Flickering, "when the glass breaks the screen flickers");
        T.Check(screen.SparkBursts == sparks + 1, "with a burst of sparks");
        bool sawOn = false, sawOff = false;
        float start = Time.time;
        while (Time.time - start < 0.55f)
        {
            Sim.Step();
            if (screen.IsGlowing) sawOn = true; else sawOff = true;
        }
        T.Check(sawOn && sawOff, "and it really flickers: both on and off within the half second");
        T.Check(screen.Current == ScreenGlow.State.Flickering, "still flickering at 0.55 s");
        Sim.Run(0.2f);
        T.Check(screen.Current == ScreenGlow.State.Dark && !screen.IsGlowing && !screen.IsHissing && screen.LoopHandle < 0, "then it is dark, and silent");
        Sim.Run(3f);
        T.Check(screen.Current == ScreenGlow.State.Dark && screen.SparkBursts == sparks + 1, "and stays that way");

        // The decision itself: a separation counts only when a Glass piece is no longer with the casing.
        var graph = ScriptableObject.CreateInstance<BreakGraph>();
        graph.pieces = new[]
        {
            new BreakGraph.Piece { name = "case0", volume = 4e-4f }, new BreakGraph.Piece { name = "case1", volume = 1e-4f },
            new BreakGraph.Piece { name = "glass0", volume = 1e-4f, hasMaterial = true, material = RealMaterial.Glass },
        };
        graph.bonds = new[]
        {
            new BreakGraph.Bond { a = 0, b = 1, area = 1e-3f }, new BreakGraph.Bond { a = 0, b = 2, area = 1e-3f },
        };
        var solver = new BondSolver(graph, new GlueParams { strength = 1e4f, falloff = 0.05f, crackShare = 0.5f, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, dustVolume = 0f, glassBondFactor = 0.3f });
        T.Check(!ScreenGlow.GlassCameOff(solver), "with every piece still glued, the glass hasn't come off");
        solver.BreakAll();
        T.Check(ScreenGlow.GlassCameOff(solver), "once the pieces are apart it has");
        T.Check(Sim.Errors.Count == 0, "nothing threw");
    }
}

/// <summary>What the whole room costs, as far as it can be counted offline (spec §6.12's High budgets). Frame time and draw calls go on the play-test checklist.</summary>
static class W_Budget
{
    const int MaxBreakables = 200, MaxTriangles = 600_000;
    // 4.3 spec §5.4: textures + lightmaps under 350 MB for one room. The bake is one 2048 lightmap and its 2048 shadowmask
    // (RoomLook.Lighting: Shadowmask, max size 2048, non-directional): 2 x 2048 x 2048 x 3.56 bits x 4/3 = 5.0 MB. (4.3 M5: was 340.)
    const double MaxTextureMegabytes = 345.0;

    static string Kit(string assetPath) => System.IO.Path.Combine(FakeProject.KitRoot, assetPath.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>Width and height of a PNG or JPEG, read from its header. (0, 0) if it is neither.</summary>
    static (int w, int h) ImageSize(string path)
    {
        byte[] b = System.IO.File.ReadAllBytes(path);
        if (b.Length > 24 && b[0] == 0x89 && b[1] == 'P')
            return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
        if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
        {
            int i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) { i++; continue; }
                int marker = b[i + 1];
                if (marker == 0xFF) { i++; continue; }
                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                    return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                i += 2 + ((b[i + 2] << 8) | b[i + 3]);
            }
        }
        return (0, 0);
    }

    [Test]
    static void W15_TheWholeRoom_StaysInsideTheHighBudgets_ThatCanBeCountedOffline()
    {
        Room.Build(play: false);
        T.Check(RoomLayout.TryLoad(out RoomLayout layout, out string error), "the layout reads: " + error);

        // 1. Intact breakables.
        int breakables = Sim.FindAll<Breakable>().Count;
        T.Check(breakables <= MaxBreakables, $"{breakables} intact breakables, at most {MaxBreakables}");

        // 2. Triangles of every intact item's whole model, counted by Blender (count_tris.py) for each item.
        string triFile = Kit("Tools/ContentGen/item_triangles.json");
        T.Check(System.IO.File.Exists(triFile), "the per-item triangle counts ship with the kit (Tools/ContentGen/item_triangles.json)");
        var text = System.IO.File.ReadAllText(triFile);
        var counts = new Dictionary<string, int>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\"([^\"]+)\"\\s*:\\s*(\\d+)"))
            counts[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
        long triangles = 0;
        foreach (RoomLayout.ItemSpec spec in layout.items)
        {
            if (SoftBuilder.IsPseudo(spec.item)) continue; // cloth has no model: its mesh is counted with the cloth budget (W20)
            T.Check(counts.TryGetValue(spec.item, out int tris), $"{spec.item} has a triangle count");
            int copies = spec.stack == "tower" ? 30 : spec.count;
            triangles += (long)tris * copies;
        }
        T.Check(triangles <= MaxTriangles, $"{triangles:N0} triangles across every intact item, at most {MaxTriangles:N0}");
        T.Check(triangles > 20_000, $"and the count is real ({triangles:N0})");

        // 3. Repeats share one mesh and one material per surface: the SRP Batcher batches them, and no instance owns a copy.
        var displayName = new Dictionary<string, string>();
        foreach (string item in layout.items.Select(i => i.item).Where(i => !SoftBuilder.IsPseudo(i)).Distinct())
        {
            ItemBuilder.TryLoad(RoomLayout.ManifestPath(item), out ModelManifest manifest, out _);
            displayName[item] = manifest.displayName.Length > 0 ? manifest.displayName : manifest.id;
        }
        // Names that belong to one item only (the three wine bottles are three models with one name).
        var single = new HashSet<string>(displayName.GroupBy(p => p.Value).Where(g => g.Count() == 1).Select(g => g.Key));
        var repeated = Sim.FindAll<Breakable>().Where(x => single.Contains(x.name)).GroupBy(x => x.name).Where(g => g.Count() > 1).ToList();
        T.Check(repeated.Count >= 6, $"the room repeats at least six single-model things ({repeated.Count})");
        foreach (var group in repeated)
        {
            Renderer[] a = group.First().GetComponentsInChildren<Renderer>(true);
            foreach (Breakable other in group.Skip(1))
            {
                Renderer[] b = other.GetComponentsInChildren<Renderer>(true);
                T.Check(a.Length == b.Length, $"{group.Key}: every copy has {a.Length} renderers");
                for (int i = 0; i < a.Length && i < b.Length; i++)
                {
                    T.Check(a[i].sharedMaterials.SequenceEqual(b[i].sharedMaterials), $"{group.Key}: copies share their materials");
                    MeshFilter fa = a[i].GetComponent<MeshFilter>(), fb = b[i].GetComponent<MeshFilter>();
                    T.Check((fa == null) == (fb == null) && (fa == null || fa.sharedMesh == fb.sharedMesh), $"{group.Key}: and their mesh");
                }
            }
        }
        string scripts = Kit("Assets/_Project/Scripts");
        var copying = new System.Text.RegularExpressions.Regex(@"(?:\b[rR]enderer\w*|GetComponent\w*<\w*Renderer>\(\))\.(?:material|materials)\b(?!\s*==)");
        foreach (string file in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
            foreach (string line in System.IO.File.ReadLines(file))
                T.Check(!copying.IsMatch(line.Split(new[] { "//" }, 2, System.StringSplitOptions.None)[0]), $"{System.IO.Path.GetFileName(file)}: no per-instance material copy ({line.Trim()})");

        // 4. Texture memory on an iPhone: ASTC 6x6 is 3.56 bits a pixel, a third more with mipmaps, each at its largest allowed size.
        var seen = new HashSet<string>();
        double bytes = 0;
        void Add(string path, int cap)
        {
            if (!seen.Add(path)) return;
            (int w, int h) = ImageSize(path);
            if (w == 0) return;
            float shrink = Mathf.Min(1f, cap / (float)Mathf.Max(w, h));
            bytes += Mathf.Max(4, Mathf.RoundToInt(w * shrink)) * (double)Mathf.Max(4, Mathf.RoundToInt(h * shrink)) * 3.56 / 8.0 * 4.0 / 3.0;
        }
        foreach (string item in layout.items.Select(i => i.item).Where(i => !SoftBuilder.IsPseudo(i)).Distinct())
        {
            string manifest = RoomLayout.ManifestPath(item);
            T.Check(manifest != null, $"{item} has a manifest");
            string folder = Kit(manifest.Substring(0, manifest.LastIndexOf('/')) + "/textures");
            if (!System.IO.Directory.Exists(folder)) continue;
            ItemBuilder.TryLoad(manifest, out ModelManifest m, out _);
            int cap = m != null && m.phoneTextureMax > 0 ? m.phoneTextureMax : 2048;
            foreach (string file in System.IO.Directory.GetFiles(folder))
                if (!System.IO.Path.GetFileName(file).StartsWith("rough_linen_")) Add(file, cap); // 4.3: the rebuilt lamp uses fabric_linen_*; the 4.1 JPGs stay on disk, unused, so a build leaves them out
        }
        string[] replaced = { "Room_Rubber_", "Room_Concrete_", "Room_Wall_", "Room_Shelf_", "Room_Steel_", "Room43_Concrete_" }; // 4.3 and the floor atlas (AO02) replaced these; nothing uses them, so a build leaves them out
        foreach (string file in System.IO.Directory.GetFiles(Kit("Assets/_Project/Art/Room")).Where(f => f.EndsWith(".png") || f.EndsWith(".jpg")))
            if (!replaced.Any(r => System.IO.Path.GetFileName(file).StartsWith(r))) Add(file, 2048); // 4.3: + the JPG photo sets
        double megabytes = bytes / (1024.0 * 1024.0);
        T.Check(seen.Count > 20, $"{seen.Count} textures counted");
        T.Check(megabytes <= MaxTextureMegabytes, $"{megabytes:F0} MB of iPhone texture memory, at most {MaxTextureMegabytes:F0} MB");
    }
}
