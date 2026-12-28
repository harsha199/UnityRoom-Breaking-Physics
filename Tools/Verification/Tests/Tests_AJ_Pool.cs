using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>4.3 water, in the room: a 3 x 2 m wading basin in the middle of the Neon Room that you can walk into,
/// throw things into, and that things fall into when they break above it.</summary>
static class AJ_Pool
{
    static WaterBody Pool() => Sim.FindAll<WaterBody>().Single();

    static void WalkTo(Vector3 target, float seconds)
    {
        Vector3 from = Room.Player.transform.position;
        int frames = Mathf.CeilToInt(seconds * 60f);
        for (int i = 1; i <= frames; i++)
        {
            Room.Player.transform.position = Vector3.Lerp(from, target, i / (float)frames);
            Sim.Step();
        }
    }

    [Test]
    static void AJ06_WalkingIntoThePool_SlowsYouTo60Percent_RipplesEveryStep_AndLeavesWetFootprints()
    {
        Room.Build();
        WaterBody water = Pool();
        var wading = Room.Player.GetComponent<Wading>();
        T.Check(wading != null && wading.water == water, "the player knows the pool");
        T.Check(Mathf.Approximately(Room.Controller.speedMultiplier, 1f), "full speed on the floor");

        Room.Player.transform.position = new Vector3(-1.2f, 0f, 0f);
        Sim.Step();
        float calm = water.Grid.Energy();
        WalkTo(new Vector3(1.2f, 0f, 0f), 1.5f);
        T.Check(Mathf.Abs(Room.Controller.speedMultiplier - 0.6f) < 1e-4f, $"wading speed ×{Room.Controller.speedMultiplier:F2}");
        T.Check(wading.Steps >= 4, $"{wading.Steps} splashing steps over 2.4 m (one every 0.45 m)");
        T.Check(water.Grid.Energy() > calm + 1e-6f, $"each step ripples the water ({calm:E2} -> {water.Grid.Energy():E2})");

        WalkTo(new Vector3(1.2f, 0f, -2.6f), 1.2f);
        T.Check(Mathf.Approximately(Room.Controller.speedMultiplier, 1f), "full speed again out of the water");
        T.Check(wading.WetPrints > 0, $"{wading.WetPrints} wet footprints after stepping out");
        Sim.Run(4.5f);
        T.Check(wading.WetPrints == 0, "they dry in four seconds");
    }

    [Test]
    static void AJ07_AThrownStoneSplashesAndSinks_AWoodenBlockFloats_AndASlowDropOnlyPlops()
    {
        Room.Build();
        WaterBody water = Pool();
        var feedback = water.GetComponent<PoolFeedback>();
        T.Check(feedback != null, "the pool has splash feedback");
        int voices = ImpactAudio.Instance.ActiveVoices;

        Rigidbody stone = Block("stone", 2600f, 0.08f, new Vector3(0.4f, 0.2f, 0.2f));
        stone.linearVelocity = new Vector3(2f, -5f, 0f); // thrown
        water.Track(stone); // what the trigger does when it enters
        T.Check(water.Floating == 1, "the stone is in the water (buoyancy, not a list, decides what sinks)");
        T.Check(feedback.Splashes == 1 && feedback.LastWasBig, $"a big splash ({feedback.LastMomentum:F1} kg·m/s)");
        T.Check(ImpactAudio.Instance.ActiveVoices > voices, "it is heard");
        float before = water.Grid.Energy();
        Sim.Step();
        T.Check(water.Grid.Energy() > 1e-5f && before > 0f, "and it throws a ring of waves");

        Sim.Run(0.2f);
        T.Check(stone.linearVelocity.y < -0.1f, $"stone is too dense to float: it goes down ({stone.linearVelocity.y:F2} m/s)");

        Rigidbody wood = Block("pine block", 600f, 0.1f, new Vector3(-0.6f, 0.1f, 0f));
        wood.linearVelocity = new Vector3(0f, -0.4f, 0f); // set down
        water.Track(wood);
        T.Check(water.Floating == 2, "pine is in the water too");
        T.Check(feedback.Splashes == 2 && !feedback.LastWasBig, $"a slow drop only plops ({feedback.LastMomentum:F2} kg·m/s)");
        Sim.Run(0.1f);
        T.Check(wood.linearVelocity.y > 0f, $"held fully under, it is pushed up ({wood.linearVelocity.y:F2} m/s)");
    }

    static Rigidbody Block(string name, float density, float side, Vector3 position)
    {
        var go = new GameObject(name);
        go.transform.position = position;
        go.AddComponent<BoxCollider>().size = Vector3.one * side;
        var body = go.AddComponent<Rigidbody>();
        body.mass = density * side * side * side;
        body.inertiaTensor = Vector3.one * 1e-4f;
        return body;
    }

    [Test]
    static void AJ08_ThePool_SitsInTheMiddle_ClearOfEverythingOnTheFloor_AndYouCanStepIn()
    {
        Room.Build(play: false);
        WaterBody water = Pool();
        Vector3 c = water.transform.position;
        T.Check(Mathf.Abs(c.x) < 0.01f && Mathf.Abs(c.z) < 0.01f && Mathf.Abs(c.y) < 0.01f, $"centred on the floor at {c}");
        T.Check(water.Size == new Vector2(3f, 2f) && Mathf.Abs(water.StillLevel - 0.18f) < 1e-4f, "3 x 2 m, 18 cm deep");
        T.Check(water.GetComponent<BoxCollider>().isTrigger, "the water is a trigger: things fall in, not onto it");

        var rims = Sim.FindAll<BoxCollider>().Where(b => b.name.StartsWith("Pool Rim")).ToList();
        T.Check(rims.Count == 4, $"{rims.Count} rim walls");
        T.Check(rims.All(r => !r.isTrigger && r.bounds.max.y <= 0.3f - 0.05f), "every rim is lower than the step you can take (0.3 m)");
        var bed = Sim.FindAll<MeshRenderer>().FirstOrDefault(r => r.name == "Pool Tiles");
        T.Check(bed != null && bed.sharedMaterial != null && bed.sharedMaterial.name == "Room_PoolTiles", "tiled bottom");

        var surface = Sim.FindAll<WaterSurface>().Single();
        Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
        T.Check(mesh != null && mesh.vertexCount == 65 * 65, $"a 64 x 64 surface ({mesh?.vertexCount} vertices)");
        T.Check(surface.GetComponent<MeshRenderer>().sharedMaterial.name == "Room43_Water", "with the water material");

        // Nothing standing on the floor is in or on the edge of the basin.
        var pool = new Bounds(c + Vector3.up * 0.5f, new Vector3(3f + 0.6f, 1f, 2f + 0.6f));
        Transform zone = Sim.FindAll<Transform>().First(t => t.name == "Smash Zone" && t.parent == null);
        var inPool = zone.GetComponentsInChildren<Renderer>()
            .Where(r => r.bounds.min.y < 0.6f && pool.Intersects(r.bounds))
            .Select(r => r.name).Distinct().ToList();
        T.Check(inPool.Count == 0, "on the pool: " + string.Join(", ", inPool.Take(8)));
        Vector3 start = Sim.Find("Player").transform.position;
        T.Check(!pool.Contains(new Vector3(start.x, 0.5f, start.z)), "you don't start in it");

        // The surface follows the waves, and redrawing it allocates nothing.
        water.Ripple(c, 0.3f, 0.05f);
        for (int i = 0; i < 10; i++) water.Simulate(1f / 60f);
        for (int i = 0; i < 200; i++) surface.Refresh();
        float lowest = mesh.vertices.Min(v => v.y), highest = mesh.vertices.Max(v => v.y);
        T.Check(highest - lowest > 1e-3f, $"the drawn surface moves ({(highest - lowest) * 1000:F1} mm)");
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++) surface.Refresh();
        T.Check(GC.GetAllocatedBytesForCurrentThread() - bytes == 0, "redrawing the surface allocates nothing");
    }

    [Test]
    static void AJ09_AProjectStamped421_IsOfferedThe43Rebuild_NamingTheLightBakeAndThePool()
    {
        Sim.Reset();
        FakeProject.Reset();
        ContentStandIns.ImportAll();
        WeaponModels.Import();
        HandModel.Import();
        Type firstRun = typeof(RageRoom.EditorTools.TestRoomBuilder).Assembly.GetType("RageRoom.EditorTools.FirstRun");
        UnityEditor.EditorPrefs.SetString("RageRoom.RoomOffered:" + Application.dataPath, "4.2.1");
        T.CallStatic(firstRun, "Queue");
        UnityEditor.EditorApplication.CallbackFunction calls = UnityEditor.EditorApplication.delayCall;
        UnityEditor.EditorApplication.delayCall = null;
        calls?.Invoke();
        string text = FakeProject.Dialogs.FirstOrDefault() ?? "";
        T.Check(text.Contains("Rage Room 4.3") && text.Contains("pool") && text.Contains("light") && text.Contains("few minutes"),
            "it says what 4.3 brings and that the light bake takes a few minutes: " + text);
        T.Check(!text.Contains("home screen"), "and does not repeat what 4.2 brought");
    }

    [Test]
    static void AJ10_PooledOrMovedAwayBodies_FreeTheirPlace_AndAShatterOverThePool_IsNotTwentySplashEffects()
    {
        Room.Build();
        WaterBody water = Pool();
        var feedback = water.GetComponent<PoolFeedback>();
        var pieces = new Rigidbody[24];
        for (int i = 0; i < pieces.Length; i++)
        {
            pieces[i] = Block("chunk " + i, 2500f, 0.08f, new Vector3(-1.2f + 0.1f * i, 0.1f, 0.3f)); // 1.3 kg at 4 m/s: a splash each
            pieces[i].linearVelocity = new Vector3(0f, -4f, 0f);
            water.Track(pieces[i]); // a vase broken over the pool: every piece lands in the same frame
        }
        T.Check(feedback.Splashes == 24, "every piece is a splash you hear");
        T.Check(feedback.Effects <= 3, $"but only {feedback.Effects} spray effects in that instant (at most 3)");

        pieces[0].gameObject.SetActive(false);                    // the debris pool took it back: no trigger exit in Unity
        pieces[1].transform.position = new Vector3(5f, 1f, 3f);    // reused somewhere else in the room
        UnityEngine.Object.Destroy(pieces[2].gameObject);          // gone at the end of the frame, as in Unity
        Sim.Step();
        Sim.Step();
        T.Check(water.Floating == 21, $"the three gone pieces free their places ({water.Floating} left)");
    }

    [Test]
    static void AJ11_ThePoolReadsAsWater_ClearAquaOverTheTiles_AlwaysShimmering_WithLightRipplingOnTheFloor()
    {
        Room.Build(play: false);
        WaterBody water = Pool();

        // Clear, pale aqua: you see the tiles through it, not a black mirror.
        Material m = Sim.FindAll<WaterSurface>().Single().GetComponent<MeshRenderer>().sharedMaterial;
        Color c = m.color;
        T.Check(c.a <= 0.4f, $"the water lets the tiles show (alpha {c.a:F2})");
        T.Check(c.b >= 0.3f && c.g >= 0.3f && c.b > 2f * c.r, $"and tints them aqua ({c.r:F2}, {c.g:F2}, {c.b:F2})");

        // Left alone, it never goes glassy flat: a faint shimmer of a millimetre or two, that never builds up.
        for (int i = 0; i < 300; i++) water.Simulate(1f / 60f);
        float peak = 0f;
        for (float x = 0.1f; x < water.Size.x; x += 0.1f)
            for (float z = 0.1f; z < water.Size.y; z += 0.1f)
                peak = Mathf.Max(peak, Mathf.Abs(water.Grid.Height(x, z)));
        T.Check(peak >= 0.0005f && peak <= 0.006f, $"still water shimmers by 0.5 to 6 mm ({peak * 1000f:F2} mm)");
        float early = water.Grid.Energy();
        for (int i = 0; i < 600; i++) water.Simulate(1f / 60f);
        T.Check(water.Grid.Energy() < 2f * early + 1e-9f, $"and it doesn't build up ({early:E2} then {water.Grid.Energy():E2})");

        // Light from the surface ripples on the pool floor: a caustic pattern over the tiles, under the water.
        var caustics = Sim.FindAll<MeshRenderer>().FirstOrDefault(r => r.name == "Pool Caustics");
        T.Check(caustics != null && caustics.sharedMaterial != null && caustics.sharedMaterial.name == "Room43_Caustics", "caustics on the pool floor");
        Bounds b = caustics.bounds;
        T.Check(b.min.y > 0.01f - 1e-4f && b.max.y < water.StillLevel - 0.05f, $"just above the tiles, under the water ({b.min.y:F3} m)");
        T.Check(b.size.x >= 2.9f && b.size.z >= 1.9f, $"over the whole basin ({b.size.x:F2} x {b.size.z:F2} m)");
        T.Check(caustics.GetComponent<Collider>() == null && caustics.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off, "no collider, no shadow");
    }
}
