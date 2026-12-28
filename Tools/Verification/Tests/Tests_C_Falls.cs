using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>Falls, throws and bumps: damage that comes from the physics engine's collisions, not from a weapon.</summary>
static class C_Falls
{
    /// <summary>4.0 (spec §6.2): unharmed = not broken and not one glue bond broken (a load under a bond's capacity leaves no mark).</summary>
    static bool Unharmed(Breakable b) => !b.IsBroken && (b.Solver != null ? b.Solver.BrokenBonds == 0 : b.Damage == 0f);

    /// <summary>
    /// Survived: still one piece (spec §6.13's criterion, as X03 uses it). A hairline crack inside may be there: a
    /// real bottle dropped onto steel can crack without coming apart.
    /// </summary>
    static bool Whole(Breakable b) => !b.IsBroken && (b.Solver != null ? b.Solver.GroupCount == 1 : b.Damage < b.Integrity);

    static Collider Floor => Sim.Find("Floor (concrete)").GetComponent<Collider>();
    static Collider Mat => Sim.Find("Gym Mat (rubber)").GetComponent<Collider>();
    static Collider ShellOf(Breakable b) => b.GetComponentInChildren<Collider>();
    static Collider Steel => Sim.Find("Steel Throwing Wall").GetComponent<Collider>();
    static List<Fragment> LiveFragments() => Sim.FindAll<Fragment>().Where(f => f.gameObject.activeInHierarchy).ToList();

    [Test]
    static void C01_Drop_RubberMatSavesIt_HardSurfaceBreaksIt()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        var body = bottle.GetComponent<Rigidbody>();

        FakePhysics.Drop(body, Mat, 1f);
        T.Check(Unharmed(bottle), "dropped 1 m onto the rubber gym mat: unharmed");
        FakePhysics.Drop(body, Mat, 2f);
        T.Check(Unharmed(bottle), "even 2 m onto the rubber gym mat: unharmed");
        FakePhysics.Drop(body, Floor, 0.3f);
        T.Check(Whole(bottle), "0.3 m onto the concrete floor: still in one piece (spec §6.13, as X03)");
        FakePhysics.Drop(body, Floor, 1f);
        T.Check(bottle.IsBroken, "1 m onto the concrete floor: it shatters");

        // The shards spray out sideways along the surface, they don't just sit in a heap.
        List<Fragment> shards = LiveFragments();
        float sideways = shards.Average(s => new Vector2(s.Body.linearVelocity.x, s.Body.linearVelocity.z).magnitude);
        T.Check(sideways > 0.6f && sideways < 4f, $"shards spray sideways at a believable speed (average {sideways:F1} m/s)");
        T.Note($"bottle: survives 2 m onto the mat, shatters from 1 m onto concrete; shards spray at about {sideways:F1} m/s");
    }

    [Test]
    static void C02_Drop_LandingOnACornerStillBreaksIt()
    {
        // When something lands on a corner the solver reports only part of the landing momentum for the first
        // touch. The kit also looks at closing speed, so the way it lands doesn't decide whether it breaks.
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        var body = bottle.GetComponent<Rigidbody>();
        float solverOnly = body.mass * Mathf.Sqrt(2f * 9.81f * 1f) * 0.45f;
        T.Check(solverOnly < bottle.Threshold, $"(the solver's first-touch impulse alone, {solverOnly:F2} Ns, is below the damage threshold {bottle.Threshold:F2})");
        FakePhysics.Drop(body, Steel, 1f, solverShare: 0.45f);
        T.Check(bottle.IsBroken, "a 1 m drop onto a hard surface breaks it even when it lands on a corner");
    }

    [Test]
    static void C03_Throw_MugShattersOnSteelWall_SurvivesAGentleToss()
    {
        Room.Build();
        Breakable mug = Room.Get("Coffee Mug");
        Collider mugCollider = ShellOf(mug);
        var body = mug.GetComponent<Rigidbody>();
        Vector3 contact = Room.CenterOf(mug) + Vector3.forward * 0.045f;

        // a gentle toss: 2 m/s (the real mug cracks between 2.5 and 3 m/s on steel, i.e. a drop from about 40 cm)
        FakePhysics.SendCollisionEnter(mugCollider, Steel, contact, Vector3.back, Vector3.forward * 2f, Vector3.back * (body.mass * 2f));
        T.Check(Whole(mug), "a 2 m/s toss against the steel wall: the mug survives in one piece");

        // thrown hard at the rubber floor
        FakePhysics.SendCollisionEnter(mugCollider, Mat, Room.CenterOf(mug) + Vector3.down * 0.05f, Vector3.up, Vector3.down * 12f, Vector3.up * (body.mass * 12f));
        T.Check(!mug.IsBroken, "thrown at 12 m/s onto the gym mat: it bounces");

        // thrown hard at the steel wall
        FakePhysics.SendCollisionEnter(mugCollider, Steel, contact, Vector3.back, Vector3.forward * 12f, Vector3.back * (body.mass * 12f * 1.1f));
        T.Check(mug.IsBroken, "thrown at 12 m/s against the steel wall: it shatters");
        List<Fragment> pieces = LiveFragments();
        float alongWall = pieces.Average(p => new Vector2(p.Body.linearVelocity.x, p.Body.linearVelocity.y).magnitude);
        T.Check(alongWall > 1.5f, $"the pieces spray out along the wall (average {alongWall:F1} m/s)");
        T.Note($"mug: survives a 2 m/s toss and a 12 m/s throw at the mat; shatters at 12 m/s on steel, pieces spray at {alongWall:F1} m/s");
    }

    [Test]
    static void C04_BumpingIntoThings_DoesNotBreakThem()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle", 1);
        Collider bottleCollider = ShellOf(bottle);
        var body = bottle.GetComponent<Rigidbody>();
        var player = Room.Player.GetComponent<CharacterController>();

        // the player walks into it
        FakePhysics.SendCollisionEnter(bottleCollider, player, Room.CenterOf(bottle), Vector3.forward, Vector3.back * 2.2f, Vector3.forward * (body.mass * 2.2f));
        T.Check(Unharmed(bottle), "walking into a bottle doesn't damage it");
        // it falls against the player from a shelf
        FakePhysics.SendCollisionEnter(bottleCollider, player, Room.CenterOf(bottle), Vector3.up, Vector3.down * 5f, Vector3.up * (body.mass * 5f));
        T.Check(Unharmed(bottle), "a bottle landing on you doesn't shatter (people are soft)");

        Sim.Run(1.5f);
        // heavy furniture: walking or backing into it at any walking speed leaves it whole, however much it weighs
        foreach (string id in new[] { "GothicBed_01", "ClassicNightstand_01" })
        {
            Breakable item = Sim.FindAll<Breakable>().First(b => b.itemId == id);
            var mass = item.GetComponent<Rigidbody>().mass;
            FakePhysics.SendCollisionEnter(ShellOf(item), player, Room.CenterOf(item), Vector3.forward, Vector3.back * 2.2f, Vector3.forward * (mass * 2.2f));
            T.Check(Unharmed(item) && !item.IsBroken, $"walking into the {id} ({mass:F0} kg) doesn't damage it");
        }
    }

    [Test]
    static void C07_WhatYouShove_SurvivesBumpingIntoThings_ButNotAHardBlow()
    {
        Room.Build();
        Sim.Run(1.5f); // past the spawn grace, or nothing would count at all
        var player = Room.Player.GetComponent<CharacterController>();
        var items = Sim.FindAll<Breakable>();
        Breakable stand = items.First(b => b.itemId == "ClassicNightstand_01"), other = items.First(b => b.itemId == "fruit_table");
        float m = stand.GetComponent<Rigidbody>().mass;
        System.Action<Breakable, Collider, float> bump = (b, into, speed) => FakePhysics.SendCollisionEnter(ShellOf(b), into, Room.TopOf(b), Vector3.down, Vector3.up * speed, Vector3.down * (m * speed));

        FakePhysics.SendControllerHit(player, ShellOf(stand), Room.CenterOf(stand), Vector3.forward);
        bump(stand, ShellOf(other), 2.0f);
        T.Check(Unharmed(stand), "the nightstand you are pushing bumps the table: no damage");
        bump(other, Steel, 2.0f); // the table it pushed now meets the wall
        T.Check(Unharmed(other), "nor does what it pushed, hitting the wall");
        bump(stand, Steel, 14f);
        T.Check(!Unharmed(stand), "a hard blow still counts, shoved or not");
    }

    [Test]
    static void C05_SomethingHeavyLandingOnIt_CrushesIt()
    {
        Room.Build();
        Breakable bottle = Room.Get("Tumbler");
        Collider bust = ShellOf(Room.Get("Marble Bust"));
        // The tumbler is pinned against the floor, so it can't get out of the way: the solver reports a large impulse
        // even though "tumbler mass x closing speed" is small. The kit takes the larger of the two.
        FakePhysics.SendCollisionEnter(ShellOf(bottle), bust, Room.TopOf(bottle), Vector3.down, Vector3.up * 3f, Vector3.down * 25f);
        T.Check(bottle.IsBroken, "a 22 kg marble bust coming down on a tumbler crushes it");
    }

    [Test]
    static void C06_SettlingIn_IsIgnoredForAMoment()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        var body = bottle.GetComponent<Rigidbody>();
        bottle.gameObject.SetActive(false);
        bottle.gameObject.SetActive(true); // as if it had just been spawned
        FakePhysics.Drop(body, Steel, 1f);
        T.Check(!bottle.IsBroken, "a knock in the first half second after appearing is ignored (objects settling onto shelves)");
        Sim.Run(0.6f);
        FakePhysics.Drop(body, Steel, 1f);
        T.Check(bottle.IsBroken, "after that, the same knock breaks it");
    }
}
