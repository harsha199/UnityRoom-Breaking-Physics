using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>The README's "try these" list, played for real: aim with the mouse, hold, release, see what happens.</summary>
static class B_Swings
{
    /// <summary>4.0 (spec §6.2): unharmed = not broken and not one glue bond broken (a load under a bond's capacity leaves no mark).</summary>
    static bool Unharmed(Breakable b) => !b.IsBroken && (b.Solver != null ? b.Solver.BrokenBonds == 0 : b.Damage == 0f);

    static List<Fragment> LiveFragments() => Sim.FindAll<Fragment>().Where(f => f.gameObject.activeInHierarchy).ToList();

    [Test]
    static void B01_Bottle_TapKnocksIt_FullSwingShattersIt()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        var body = bottle.GetComponent<Rigidbody>();
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);

        Room.SwingOnce(0f); // a quick tap, no wind-up
        T.Check(Room.WasHit(bottle), "a tap reaches the bottle you are aiming at");
        T.Check(Unharmed(bottle), "a tap does not even damage the bottle");
        T.Check(body.linearVelocity.magnitude > 0.3f && body.angularVelocity.magnitude > 0.5f,
            $"a tap tips the bottle over ({body.linearVelocity.magnitude:F1} m/s, spinning at {body.angularVelocity.magnitude:F1} rad/s)");
        float tap = Room.HitOn(bottle).impulse;

        Room.Build();
        bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        Room.SwingOnce(0.4f); // about half a wind-up
        T.Check(Room.WasHit(bottle) && bottle.IsBroken, "half a wind-up is enough to shatter a wine bottle");
        float half = Room.HitOn(bottle).impulse;

        Room.Build();
        bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        float wholeMass = bottle.Mass;
        Room.SwingOnce(1f); // full wind-up
        T.Check(Room.WasHit(bottle), "a full swing reaches the bottle");
        MeleeHit hit = Room.HitOn(bottle);
        T.Check(hit.broke && bottle.IsBroken && !bottle.GetComponentsInChildren<Collider>().Any(c => c.enabled && c.GetComponent<Fragment>() == null), "a full swing shatters it and the intact bottle is gone");
        T.Check(!hit.blocked, "the bat goes straight through glass");

        // §6.2: the pieces ride on group bodies (plus whatever is left on the bottle's own body).
        List<Fragment> shards = LiveFragments();
        List<Rigidbody> bodies = shards.Select(s => s.Body).Distinct().ToList();
        var debris = Sim.FindAll<DebrisManager>().Single();
        // The smallest chips become dust (hidden, not simulated): at most a sixth of the pieces.
        T.Check(shards.Count >= bottle.fracturedPrefab.Count * 5 / 6 && debris.LiveCount == bodies.Count(b => b.GetComponent<PieceGroup>() != null) && debris.LiveCount >= 4,
            $"all {bottle.fracturedPrefab.Count} pieces are out ({shards.Count}), on {bodies.Count} bodies ({debris.LiveCount} live groups)");
        T.Near(bodies.Sum(b => b.mass), wholeMass, 0.06f, "the pieces together weigh what the bottle did, less the dust (kg)");

        // Physics sanity: shards mostly follow the swing and none leaves faster than a batted ball could.
        float fastest = bodies.Max(b => b.linearVelocity.magnitude);
        T.Check(fastest < Room.Swing.Current.maxStrikeSpeed, $"no shard leaves faster than the bat could be moving (fastest {fastest:F1} m/s)");
        Vector3 momentum = Vector3.zero;
        foreach (Rigidbody b in bodies) momentum += b.linearVelocity * b.mass;
        T.Check(momentum.magnitude > 0.3f * hit.impulse && momentum.magnitude <= 1.2f * hit.impulse,
            $"shards carry the swing's momentum, at most all of it ({momentum.magnitude:F2} Ns of {hit.impulse:F2})");
        List<Rigidbody> groups = bodies.Where(b => b.GetComponent<PieceGroup>() != null).ToList();
        T.Check(groups.All(b => b.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative), "shards use continuous collision detection");
        T.Check(shards.Where(s => s.Group != null).All(s => s.gameObject.layer == LayerMask.NameToLayer("Debris")), "shards have settled onto the debris layer");
        T.Note($"tap {tap:F2} Ns (tipped over), half wind-up {half:F2} Ns (shattered), full swing {hit.impulse:F2} Ns -> {bodies.Count} bodies, fastest {fastest:F1} m/s");
    }

    [Test]
    static void B02_MarbleBust_BatBouncesOff_SledgehammerBreaksIt()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);

        Room.SwingOnce(1f);
        T.Check(Room.WasHit(bust), "the bat reaches the bust (on its plinth, at chest height)");
        MeleeHit bat = Room.HitOn(bust);
        T.Check(!bust.IsBroken && bust.Damage01 < 0.05f && bust.Solver.BrokenBonds <= 1, $"a full bat swing leaves at most a hairline (damage {bust.Damage01:P1}, {bust.Solver.BrokenBonds} bond)");
        T.Check(bat.blocked, "the bat is stopped dead by 22 kg of marble");

        // The sledgehammer gets a fresh bust: after a bat's hairline the cracks run differently, and later blows land on loose chips.
        Room.Build();
        bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        Room.Equip("sledgehammer_01");
        Room.AimAt(Room.TopOf(bust));
        var blows = new List<float>();
        for (int i = 0; i < 6 && !bust.IsBroken; i++)
        {
            Room.SwingOnce(1.4f);
            T.Check(Room.WasHit(bust), $"sledgehammer blow {i + 1} lands on the bust");
            blows.Add(Room.HitOn(bust).impulse);
        }
        T.Check(bust.IsBroken, "the sledgehammer breaks the bust");
        T.Check(blows.Count >= 1 && blows.Count <= 3, $"it takes at most 3 full sledgehammer blows (the fake's box stand-in weighs 12 kg, the real bust 22: a real one may need more) (took {blows.Count}: {string.Join(", ", blows.Select(b => b.ToString("F0")))} Ns, threshold {bust.Threshold:F0}, mass {bust.Mass:F1} kg)");
        float heaviest = LiveFragments().Max(f => f.Body.mass);
        T.Check(heaviest > 0.5f, $"marble breaks into heavy chunks (largest {heaviest:F1} kg)");
        float fastest = LiveFragments().Max(f => f.Body.linearVelocity.magnitude);
        T.Check(fastest < 8f, $"heavy chunks slump apart, they don't fly ({fastest:F1} m/s)");
        T.Note($"bat: {bat.impulse:F1} Ns (threshold {bust.Threshold:F0}) -> bounced. sledgehammer blows: {string.Join(", ", blows.Select(b => b.ToString("F0")))} Ns -> broke on blow {blows.Count}");
    }

    [Test]
    static void B03_Reach_EveryWeaponHitsWhatYouAimAt_FloorToAboveHeadHeight()
    {
        // real objects in the room: name, which one, how far to stand, which side to stand on
        var objects = new (string label, string name, int index, float distance, Vector3 from)[]
        {
            ("bottle on the party table (1 m)", "Wine Bottle", 0, 1.2f, Vector3.back),
            ("wine glass on the top shelf", "Wine Glass", 2, 1.0f, Vector3.right), // 0 and 1 stand in the dishwasher
            ("keyboard lying on the desk", "Keyboard", 0, 0.9f, Vector3.back),
            ("top crate of the stack", "Pine Crate", 4, 1.2f, Vector3.left),
            ("watermelon on the fruit table", "Watermelon", 0, 0.9f, Vector3.forward),
            ("marble bust on its plinth", "Marble Bust", 0, 0.9f, Vector3.back),
            ("mirror on the east wall", "Ornate Mirror", 0, 1.2f, Vector3.left),
        };
        // a 15 cm block hung at set heights in an empty part of the room: height of its centre, standing distance
        var probes = new (string label, float height, float distance)[]
        {
            ("block on the floor", 0.075f, 0.8f),
            ("block at knee height", 0.5f, 1.0f),
            ("block at chest height", 1.3f, 1.2f),
            ("block above head height", 1.95f, 0.9f),
        };
        // the fourteen swung weapons: nine to smash with, five that cut
        string[] weapons = { "baseball_bat", "iron_rod", "crowbar_01", "sledgehammer_01", "ornate_medieval_mace", "ornate_war_hammer", "frying_pan",
            "cross_pein_hammer", "pipe_wrench", "antique_katana_01", "wooden_handle_saber", "machete", "wooden_axe", "chef_knife" };
        var misses = new List<string>();
        int swings = 0;
        for (int w = 0; w < weapons.Length; w++)
        {
            foreach (var target in objects)
            {
                Room.Build();
                if (w != 0) Room.Equip(weapons[w]);
                Breakable b = Room.Get(target.name, target.index);
                Vector3 aim = target.name == "Ornate Mirror" ? Room.CenterOf(b) : Room.TopOf(b) - Vector3.up * 0.02f;
                Room.StandAndAim(aim, target.distance, target.from);
                Room.SwingOnce(1.4f);
                swings++;
                if (!Room.WasHit(b)) misses.Add($"{weapons[w]} -> {target.label} [aim {aim}, hit {string.Join(",", Room.Hits.Select(h => h.collider.name + "@" + h.collider.bounds.center).Distinct().Take(4))}]");
            }
            foreach (var probe in probes)
            {
                Room.Build();
                if (w != 0) Room.Equip(weapons[w]);
                GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = "Probe";
                block.transform.localScale = Vector3.one * 0.15f;
                block.transform.position = new Vector3(-0.6f, probe.height, -1.6f);
                Collider blockCollider = block.GetComponent<Collider>();
                Room.StandAndAim(block.transform.position, probe.distance);
                Room.SwingOnce(1.4f);
                swings++;
                if (!Room.Hits.Any(h => h.collider == blockCollider)) misses.Add($"{weapons[w]} -> {probe.label}");
            }
        }
        T.Check(misses.Count == 0, $"every weapon hits every target it is aimed at; missed: {string.Join("; ", misses)}");
        T.Note($"{swings} swings: {weapons.Length} weapons x {objects.Length + probes.Length} targets from the floor to 1.95 m, all hit");
    }

    /// <summary>A laminated glass pane, built here (3.2's windshield on sawhorses is gone): it hangs in the clear middle of the room.</summary>
    static Breakable Windshield()
    {
        var root = new GameObject("Laminated Pane");
        root.transform.position = new Vector3(0f, 1.0f, 0.4f);
        var size = new Vector3(1.45f, 0.02f, 0.85f);
        root.AddComponent<BoxCollider>().size = size;
        var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visual.name = "Visual";
        UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = size;
        var body = root.AddComponent<Rigidbody>();
        body.mass = 12f;
        body.isKinematic = true;
        var breakable = root.AddComponent<Breakable>();
        breakable.profile = RageRoom.EditorTools.DefaultContent.Profile(RageRoom.EditorTools.DefaultContent.LaminatedGlass);
        breakable.massIfNoRigidbody = 12f;
        breakable.strengthMultiplier = 0.6f; // webbed over in a few real bat swings
        return breakable;
    }

    [Test]
    static void B04_LaminatedPane_SpiderwebsButNeverShatters()
    {
        Room.Build(play: false);
        Breakable windshield = Windshield();
        Room.Play();
        int fullyCracked = 0;
        windshield.Broken += (b, info) => fullyCracked++;
        Room.StandAndAim(Room.TopOf(windshield), 0.9f, Vector3.forward);
        for (int i = 0; i < 6; i++)
        {
            Room.SwingOnce(1f);
            T.Check(Room.WasHit(windshield), $"swing {i + 1} hits the windshield");
            T.Check(!Room.HitOn(windshield).broke, "a hit never reports it as shattered");
        }
        T.Check(!windshield.IsBroken && windshield.gameObject.activeSelf, "the windshield is still in one piece after six full swings");
        T.Check(Sim.FindAll<DebrisManager>().Single().LiveCount == 0, "it sheds no fragments");
        int cracks = windshield.transform.childCount - 1; // minus the visual
        T.Check(cracks >= 3 && cracks <= windshield.profile.maxCracks, $"each damaging hit left a crack mark ({cracks})");
        T.Check(fullyCracked == 1, $"'fully cracked' is announced exactly once ({fullyCracked})");
        T.Note($"{cracks} crack marks after 6 swings, damage {windshield.Damage:F0}/{windshield.Integrity:F0}");
    }

    [Test]
    static void B05_HitDetection_DoesNotDependOnFrameRate()
    {
        var impulses = new List<float>();
        foreach (float fps in new[] { 120f, 60f, 30f, 15f })
        {
            Room.Build();
            Breakable bottle = Room.Get("Wine Bottle", 1);
            Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
            Room.SwingOnce(1f, 1f / fps);
            T.Check(Room.WasHit(bottle) && bottle.IsBroken, $"the bottle is hit and broken at {fps} fps");
            impulses.Add(Room.HitOn(bottle).impulse);
        }
        float spread = (impulses.Max() - impulses.Min()) / impulses.Average();
        T.Check(spread < 0.25f, $"the blow is about as hard at any frame rate (spread {spread:P0})");
        T.Note("impulse at 120/60/30/15 fps: " + string.Join(", ", impulses.Select(i => i.ToString("F2"))) + " Ns");
    }

    [Test]
    static void B06_OrnateMirror_BreaksAndItsPiecesComeLoose()
    {
        Room.Build();
        Breakable mirror = Room.Get("Ornate Mirror");
        T.Check(mirror.GetComponent<Rigidbody>().isKinematic, "the mirror is bolted to the wall");
        Room.StandAndAim(Room.CenterOf(mirror), 1.2f, Vector3.left);
        Room.SwingOnce(1f);
        T.Check(Room.WasHit(mirror) && mirror.IsBroken, "a full swing breaks the mirror");
        List<Fragment> pieces = LiveFragments();
        int loose = pieces.Count(p => !p.Body.isKinematic);
        T.Check(pieces.Count >= mirror.fracturedPrefab.Count * 5 / 6 && loose >= pieces.Count / 2, $"the pieces come loose (no longer bolted): {loose} of {pieces.Count}");
        T.Check(Room.Hits.Any(h => h.blocked && h.breakable == null), "the bat then stops against the wall behind it");
    }

    [Test]
    static void B07_Keyboard_KeysGoFlying()
    {
        Room.Build();
        Breakable keyboard = Room.Get("Keyboard");
        Room.StandAndAim(Room.TopOf(keyboard), 0.9f);
        Room.SwingOnce(1f);
        T.Check(Room.WasHit(keyboard) && keyboard.IsBroken, "one full swing breaks the keyboard");
        List<Fragment> keys = LiveFragments();
        T.Check(keys.Count >= 30, $"it breaks into dozens of key-sized pieces ({keys.Count})");
        int flying = keys.Count(k => k.Body.linearVelocity.magnitude > 2f);
        T.Check(flying >= 10, $"plenty of them fly off ({flying} moving faster than 2 m/s)");
        T.Note($"{keys.Count} pieces, {flying} flying, fastest {keys.Max(k => k.Body.linearVelocity.magnitude):F1} m/s");
    }

    [Test]
    static void B08_DeepDebrisPile_DoesNotHideWhatYouSwingAt()
    {
        Room.Build();
        MeleeWeapon bat = Room.Swing.Current;
        // One metre of a swing, high up in open space.
        Vector3 from = new Vector3(-1f, 2.2f, -2.5f), to = new Vector3(0f, 2.2f, -2.5f);
        bat.Probe(from, to, null, null, out _, out float clear);
        T.Check(clear == float.MaxValue, "the test path is clear to start with");

        // 40 loose shards strewn along the path, made before the target. Unity's NonAlloc queries return hits in no
        // particular order and drop whatever doesn't fit the buffer, so a fixed buffer may never get to the target.
        int debrisLayer = LayerMask.NameToLayer("Debris");
        for (int i = 0; i < 40; i++)
        {
            var shard = new GameObject("loose shard " + i) { layer = debrisLayer };
            shard.transform.position = Vector3.Lerp(from, to, 0.05f + 0.6f * i / 40f);
            shard.AddComponent<BoxCollider>().size = new Vector3(0.01f, 0.05f, 0.05f);
            shard.AddComponent<Rigidbody>().mass = 0.01f;
        }
        var jar = new GameObject("jar in the pile");
        jar.transform.position = Vector3.Lerp(from, to, 0.85f);
        var jarCollider = jar.AddComponent<BoxCollider>();
        jarCollider.size = new Vector3(0.09f, 0.14f, 0.09f);
        var jarBody = jar.AddComponent<Rigidbody>();
        jarBody.mass = 0.4f;

        // The rehearsal that chooses between a sideways swing and an overhead chop...
        bat.Probe(from, to, jarCollider, jarBody, out float jarAt, out float stoppedAt);
        T.Check(jarAt < 1f, $"the swing rehearsal finds the jar behind 40 shards (at {jarAt:F2} of the way)");
        T.Check(stoppedAt == float.MaxValue, "loose shards never count as stopping the swing");

        // ...and the real swing: carry the bat's middle strike point along the same path in one step.
        Vector3 offset = bat.strikePoints[1].position - bat.transform.position;
        bat.transform.position = from - offset;
        bat.BeginStrike();
        bat.transform.position = to - offset;
        Room.Hits.Clear();
        bat.Sweep(1f / 60f, out _);
        bat.EndStrike();
        int shards = Room.Hits.Count(h => h.collider != null && h.collider.name.StartsWith("loose shard"));
        T.Check(Room.Hits.Any(h => h.collider == jarCollider), $"the swing strikes the jar ({shards} shards struck on the way)");
        T.Note($"jar found at {jarAt:F2} of the way through 40 shards; the swing struck {shards} shards and the jar");
    }
}
