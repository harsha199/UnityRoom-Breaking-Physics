using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>
/// The debris manager: pooling, the hard budget, freezing settled pieces, and the physics of the pieces.
/// 4.0 (spec §6.2): pieces ride on pooled group bodies, so budgets, layers, freezing and lifetimes apply per group.
/// </summary>
static class D_Debris
{
    static DebrisManager Debris => Sim.FindAll<DebrisManager>().Single();
    static List<Fragment> Active() => Sim.FindAll<Fragment>().Where(f => f.gameObject.activeInHierarchy).ToList();
    /// <summary>Pieces on group bodies (not the ones still riding on their object's own body).</summary>
    static List<Fragment> OnGroups() => Active().Where(f => f.Group != null).ToList();
    static List<PieceGroup> LiveGroups() => Sim.FindAll<PieceGroup>().Where(g => g.state == PieceGroup.State.Live).ToList();

    static ImpactInfo Poke(Breakable b)
        => new ImpactInfo { point = Room.CenterOf(b), normal = Vector3.back, damageImpulse = 10f, source = ImpactSource.Script };

    [Test]
    static void D01_Budget_IsNeverExceeded_AndEverythingIsRecycled()
    {
        Room.Build();
        DebrisManager debris = Debris;
        debris.awakeBodiesOverride = 60;
        List<Breakable> all = Sim.FindAll<Breakable>().Where(b => b.profile.breakMode == BreakMode.Shatter).ToList();

        int peak = 0, pieces = 0;
        foreach (Breakable b in all)
        {
            pieces += b.fracturedPrefab.Count;
            b.Break(Poke(b));
            peak = Math.Max(peak, debris.LiveCount);
            T.Check(debris.LiveCount <= 60, $"live group bodies never exceed the budget (saw {debris.LiveCount} after breaking {b.name})");
            T.Check(LiveGroups().Count == debris.LiveCount, "the manager's count matches the group bodies that are really being simulated");
            Sim.Step();
        }
        T.Check(pieces > 300 && peak == 60, $"{pieces} pieces were produced and the budget of 60 was reached (peak {peak})");

        Sim.Run(1f); // let evicted groups finish shrinking away
        T.Check(OnGroups().Select(f => f.Group).Distinct().Count() == debris.LiveCount && debris.LiveCount <= 60, "evicted groups are gone; only live ones remain");
        T.Check(OnGroups().All(f => f.Group.transform.localScale.x > 0.001f), "nothing is left half-shrunk");

        debris.ClearAll();
        T.Check(debris.LiveCount == 0 && Active().Count(f => f.Group != null) == 0, "ClearAll removes every group");
        T.Check(Sim.FindAll<FragmentSet>().All(s => !s.gameObject.activeSelf), "every fragment set is back in the pool");

        // Round two: reset the room and smash it again. The pool is reused; nothing new is created.
        foreach (Breakable b in all) b.ResetToStart();
        Sim.Run(0.7f);
        T.Check(all.All(b => !b.IsBroken && b.gameObject.activeSelf), "ResetToStart brings every object back");
        int setsBefore = Sim.FindAll<FragmentSet>().Count, objectsBefore = Sim.FindAll<Fragment>().Count, groupsBefore = debris.GroupsCreated;
        foreach (Breakable b in all) { b.Break(Poke(b)); Sim.Step(); }
        Sim.Run(1f);
        T.Check(Sim.FindAll<FragmentSet>().Count == setsBefore && Sim.FindAll<Fragment>().Count == objectsBefore && debris.GroupsCreated == groupsBefore,
            $"smashing the room a second time creates no new objects ({setsBefore} pooled sets reused)");
        T.Check(debris.LiveCount <= 60, "and the budget still holds");
        T.Note($"{all.Count} objects, {pieces} pieces, budget 60: peak {peak}; second round reused all {setsBefore} pooled sets");
    }

    [Test]
    static void D02_OneObjectWithMoreGroupsThanTheWholeBudget_StillRespectsIt()
    {
        Room.Build();
        DebrisManager debris = Debris;
        debris.awakeBodiesOverride = 30;
        Breakable bottle = Room.Get("Wine Bottle"); // 54 pieces: 53 come off, one stays on the bottle's own body
        bottle.Break(Poke(bottle));
        T.Check(debris.LiveCount == 30, $"only 30 of the 53 groups stay live ({debris.LiveCount})");
        Sim.Run(0.6f);
        T.Check(LiveGroups().Count == 30 && OnGroups().Count == 30, "the rest shrink away at once");
    }

    [Test]
    static void D03_FreshGroups_IgnoreEachOtherBriefly_ThenBecomeNormalDebris()
    {
        Room.Build();
        Breakable jar = Room.Get("Tumbler");
        jar.Break(Poke(jar));
        int fresh = LayerMask.NameToLayer("DebrisFresh"), normal = LayerMask.NameToLayer("Debris");
        List<Fragment> pieces = OnGroups();
        T.Check(pieces.Count > 0 && pieces.All(f => f.gameObject.layer == fresh && f.Group.gameObject.layer == fresh),
            "new groups start on the fresh-debris layer (they ignore each other)");
        Sim.Run(0.1f);
        T.Check(pieces.All(f => f.gameObject.layer == fresh), "still fresh after 0.1 s");
        Sim.Run(0.15f);
        T.Check(pieces.All(f => f.gameObject.layer == normal && f.Group.gameObject.layer == normal), "after 0.15 s they are ordinary debris and collide with everything");
    }

    [Test]
    static void D04_SettledGroups_FreezeOnSolidGround_AndThawWhenDisturbed()
    {
        Room.Build();
        DebrisManager debris = Debris;
        Breakable bottle = Room.Get("Cardboard Box"); // stands on the concrete floor: solid ground (the wine bottles stand on a table that can move)
        Bounds before = bottle.GetComponentInChildren<Collider>().bounds;
        float boardTop = before.min.y;
        Vector3 spot = new Vector3(before.center.x, boardTop + 0.03f, before.center.z);
        bottle.Break(Poke(bottle));
        List<Fragment> shards = OnGroups();
        foreach (Fragment s in shards) s.Body.Sleep(); // pretend physics has let them come to rest where they are

        Sim.Run(1.5f);
        T.Check(debris.FrozenCount == 0, "nothing is frozen before it has been still for 2 seconds");
        Sim.Run(1.2f);
        List<Fragment> frozen = shards.Where(s => s.IsFrozen).ToList();
        T.Check(frozen.Count > 0 && frozen.Count < shards.Count, $"only some groups freeze ({frozen.Count} of {shards.Count})");
        T.Check(frozen.All(s => s.PieceCollider.bounds.min.y < boardTop + 0.06f), "the frozen ones are those lying directly on the shelf board");
        T.Check(shards.Where(s => !s.IsFrozen).All(s => s.PieceCollider.bounds.min.y > boardTop + 0.03f), "groups resting on other pieces stay simulated, so nothing can end up floating");
        T.Check(frozen.All(s => s.Body.isKinematic) && debris.FrozenCount == frozen.Select(s => s.Group).Distinct().Count(), "frozen groups have their physics switched off");

        // A wall touching a frozen group changes nothing; a moving object bumping into it brings it back to life.
        Fragment piece = frozen[0];
        Collider wall = Sim.Find("Steel Throwing Wall").GetComponent<Collider>();
        FakePhysics.SendCollisionEnter(piece.PieceCollider, wall, piece.transform.position, Vector3.up, Vector3.zero, Vector3.zero);
        T.Check(piece.IsFrozen, "contact with something that can't move leaves it frozen");
        Collider mover = Room.Get("Wine Bottle", 1).GetComponentInChildren<Collider>();
        FakePhysics.SendCollisionEnter(piece.PieceCollider, mover, piece.transform.position, Vector3.up, Vector3.down * 2f, Vector3.up * 0.5f);
        T.Check(!piece.IsFrozen && !piece.Body.isKinematic, "a moving object bumping into it thaws it");

        // Whatever a broken or cleaned-up object was holding up is woken as well.
        debris.WakeAround(new Bounds(spot, Vector3.one * 0.5f));
        T.Check(shards.All(s => !s.IsFrozen), "WakeAround thaws every group in the area");

        // And a weapon thaws what it hits.
        foreach (Fragment s in shards) s.Body.Sleep();
        Sim.Run(2.7f);
        T.Check(debris.FrozenCount > 0, "left alone, they freeze again");
        Room.StandAndAim(spot, 1.1f, Vector3.right);
        Room.SwingOnce(1f);
        List<Fragment> struck = Room.Hits.Select(h => h.collider.GetComponent<Fragment>()).Where(f => f != null && f.Group != null).ToList();
        T.Check(struck.Count > 0 && struck.All(f => !f.IsFrozen), $"every group the bat touched is live again ({struck.Count} struck; hit {string.Join(",", Room.Hits.Select(h => h.collider.name + "@" + h.collider.bounds.center).Distinct().Take(5))}; spot {spot})");
        T.Note($"{frozen.Count} of {shards.Count} groups froze (those on the floor); thawed by a moving object, by WakeAround and by the bat");
    }

    [Test]
    static void D05_Lifetime_GroupsWithALifetimeCleanThemselvesUp()
    {
        Room.Build();
        Breakable jar = Room.Get("Tumbler");
        jar.profile.maxLifetime = 1f;
        jar.Break(Poke(jar));
        int groups = Debris.LiveCount;
        Sim.Run(0.5f);
        T.Check(groups >= 4 && groups <= jar.fracturedPrefab.Count - 1 && Debris.LiveCount == groups, $"the pieces that are not dust, bar the one left on the tumbler's own body, are live groups for the first half second ({groups} of {jar.fracturedPrefab.Count})");
        Sim.Run(1.5f);
        T.Check(Debris.LiveCount == 0 && OnGroups().Count == 0, "after their lifetime they have shrunk away");
    }

    [Test]
    static void D06_Momentum_IsConserved_WhenAnObjectBreaks()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        var body = bottle.GetComponent<Rigidbody>();
        float wholeMass = bottle.Mass;
        body.linearVelocity = new Vector3(1f, -2f, 0.5f); // it was flying through the air
        var blow = new Vector3(3f, 0f, 1f);                // and is struck with this impulse (Ns)
        Vector3 struckAt = Room.CenterOf(bottle) + Vector3.right * 0.04f;
        Vector3 local = bottle.transform.InverseTransformPoint(struckAt);
        bottle.Break(new ImpactInfo { point = struckAt, normal = Vector3.right, impulse = blow, damageImpulse = 5f });

        Sim.SimulateStep(); // PhysX applies the blow in the next simulation step
        List<Rigidbody> bodies = Active().Select(f => f.Body).Distinct().ToList();
        float mass = bodies.Sum(b => b.mass);
        Vector3 momentum = Vector3.zero;
        foreach (Rigidbody b in bodies) momentum += b.linearVelocity * b.mass;
        // Spec §6.2: each group gets J × its share; the shares add up to at most 1.
        var groups = new List<PieceGroupInfo>();
        bottle.Solver.CollectGroups(groups);
        float share = groups.Where(g => !g.dust).Sum(g => bottle.Solver.GroupShare(g.id, local, 0f)); // the dust is not simulated: it takes no share
        Vector3 expected = new Vector3(1f, -2f, 0.5f) * mass + blow * share;
        T.Check(share > 0.05f && share <= 1f + 1e-4f, $"the groups' shares of the blow add up to at most 1 ({share:F3})");
        T.Near(mass, wholeMass, 0.06f, "the pieces together weigh what the bottle did, less the dust (kg)");
        T.Near((momentum - expected).magnitude, 0f, 0.002f, "total momentum = the bottle's momentum + the groups' share of the blow");
        List<Fragment> shards = OnGroups();
        float nearest = shards.OrderBy(s => (s.transform.position - struckAt).magnitude).First().Body.linearVelocity.x;
        float furthest = shards.OrderByDescending(s => (s.transform.position - struckAt).magnitude).First().Body.linearVelocity.x;
        T.Check(nearest > furthest + 1f, $"pieces near the blow are thrown harder than pieces far from it ({nearest:F1} vs {furthest:F1} m/s)");
        T.Note($"momentum error {(momentum - expected).magnitude:E1} Ns; share {share:F2}; nearest piece {nearest:F1} m/s, furthest {furthest:F1} m/s");
    }

    [Test]
    static void D07_WakeAround_ReachesEveryPieceInADeepHeap()
    {
        Room.Build();
        // 150 loose pieces asleep in a heap: more than a fixed-size physics query would hold.
        var heap = new List<Rigidbody>();
        Vector3 corner = new Vector3(-2.5f, 0.03f, -2.5f);
        for (int i = 0; i < 150; i++)
        {
            var piece = new GameObject("heap piece " + i);
            piece.transform.position = corner + new Vector3(i % 6, i / 36, (i / 6) % 6) * 0.06f;
            piece.AddComponent<BoxCollider>().size = Vector3.one * 0.05f;
            var body = piece.AddComponent<Rigidbody>();
            body.mass = 0.05f;
            body.Sleep();
            heap.Add(body);
        }
        T.Check(heap.All(b => b.IsSleeping()), "the heap starts asleep");

        // What happens when whatever the heap rested on breaks.
        Debris.WakeAround(new Bounds(corner + Vector3.one * 0.15f, Vector3.one * 0.4f));
        int awake = heap.Count(b => !b.IsSleeping());
        T.Check(awake == heap.Count, $"every piece in the heap wakes up ({awake} of {heap.Count})");
    }
}
