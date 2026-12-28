using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Throwing stones and balls and rolling the bowling ball (spec §6.7).</summary>
static class R_Throw
{
    static ThrowController Thrower => Sim.FindAll<ThrowController>().Single();

    /// <summary>Hold the button for 'seconds', let go, and return what was thrown.</summary>
    static Rigidbody ThrowAfter(float seconds)
    {
        Rigidbody thrown = null;
        ThrowController tc = Thrower;
        System.Action<Rigidbody, WeaponDef> hear = (b, d) => thrown = b;
        tc.Thrown += hear;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        if (seconds > 0f) Sim.Run(seconds);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        tc.Thrown -= hear;
        T.Check(thrown != null, "the throw produced a body");
        return thrown;
    }

    [Test]
    static void R01_LaunchSpeed_RunsFromSixToTheCap_TwentyForTheFootball()
    {
        T.Near(ThrowPhysics.LaunchSpeed(0f, 24f), 6f, 1e-4f, "no wind-up: a lob at 6 m/s");
        T.Near(ThrowPhysics.LaunchSpeed(1f, 24f), 24f, 1e-4f, "full power: 24 m/s for a stone or a baseball");
        T.Near(ThrowPhysics.LaunchSpeed(1f, 20f), 20f, 1e-4f, "full power: 20 m/s for the football");
        T.Near(ThrowPhysics.LaunchSpeed(0.5f, 24f), 15f, 1e-4f, "half power is half way");
        T.Near(ThrowPhysics.LaunchSpeed(2f, 24f), 24f, 1e-4f, "power is clamped");
        T.Near(ThrowPhysics.MaxSpeedFor("football"), 20f, 1e-4f, "the football's top speed");
        T.Near(ThrowPhysics.MaxSpeedFor("baseball_01"), 24f, 1e-4f, "the baseball's top speed");
        T.Near(ThrowPhysics.MaxSpeedFor("stone_b"), 24f, 1e-4f, "a stone's top speed");
        T.Near(ThrowPhysics.RollSpeed(0f), 2f, 1e-4f, "a gentle roll");
        T.Near(ThrowPhysics.RollSpeed(1f), 8f, 1e-4f, "a hard roll");
        T.Near(ThrowPhysics.OverhandBowlSpeed(0f), 1.5f, 1e-4f, "a lobbed bowling ball");
        T.Near(ThrowPhysics.OverhandBowlSpeed(1f), 4f, 1e-4f, "a heaved bowling ball");
        T.Check(ThrowPhysics.IsRoll(25f) && ThrowPhysics.IsRoll(60f) && !ThrowPhysics.IsRoll(24.9f) && !ThrowPhysics.IsRoll(-10f), "looking down 25 degrees or more rolls it");
        Vector3 v = ThrowPhysics.LaunchVelocity(Vector3.forward, 10f);
        T.Near(v.magnitude, 10f, 1e-3f, "the lift changes the direction, not the speed");
        T.Near(Mathf.Atan2(v.y, v.z) * Mathf.Rad2Deg, 3f, 0.01f, "a throw leaves 3 degrees above the aim");
        T.Near(v.x, 0f, 1e-4f, "and stays straight");
    }

    [Test]
    static void R02_ThrowingEnergy_GivesABottleFifteenAndAnExtinguisherFiveMetresPerSecond()
    {
        T.Near(ThrowPhysics.SpeedForEnergy(0.5f, ThrowPhysics.ThrowEnergy, ThrowPhysics.SpeedCap), 15.49f, 0.02f, "a 0.5 kg bottle leaves at 15.5 m/s");
        T.Near(ThrowPhysics.SpeedForEnergy(4.5f, ThrowPhysics.ThrowEnergy, ThrowPhysics.SpeedCap), 5.16f, 0.02f, "the 4.5 kg extinguisher leaves at 5.2 m/s");
        T.Near(ThrowPhysics.SpeedForEnergy(0.01f, ThrowPhysics.ThrowEnergy, ThrowPhysics.SpeedCap), 24f, 1e-4f, "a feather can't beat the cap");
        T.Near(ThrowPhysics.SpeedForEnergy(0f, ThrowPhysics.ThrowEnergy, ThrowPhysics.SpeedCap), 24f, 1e-4f, "and nothing divides by zero");
    }

    [Test]
    static void R03_AStoneAtTheCrosshair_LandsWhereYouLooked()
    {
        Room.Build();
        Room.Equip("stones");
        Room.StandAndAim(new Vector3(0f, Room.EyeHeight, 6f), 8f);
        Vector3 eye = Room.Cam.transform.position;
        Vector3 aim = Room.Cam.transform.forward;
        Vector3 target = eye + aim * 8f;
        Rigidbody stone = ThrowAfter(ThrowPhysics.WindupSeconds);
        T.Check(Mathf.Abs(stone.linearVelocity.magnitude - 24f) < 0.01f, $"full wind-up: 24 m/s ({stone.linearVelocity.magnitude:F2})");

        // The stand-in has no solver: fly it by hand under real gravity until it is 8 m from the eye along the aim.
        Vector3 p = stone.position, v = stone.linearVelocity;
        float dt = 1f / 240f;
        for (int i = 0; i < 2400 && Vector3.Dot(p - eye, aim) < 8f; i++)
        {
            v += Physics.gravity * dt;
            p += v * dt;
        }
        float miss = Vector3.Distance(p, target);
        T.Check(miss < 0.3f, $"a full-power stone lands within 0.3 m of the crosshair 8 m away ({miss:F2} m, {p.y - target.y:+0.00;-0.00} m high)");
        T.Check(Vector3.Dot(stone.linearVelocity.normalized, aim) > 0.99f, "and it flies the way you look");
    }

    [Test]
    static void R04_TheBowlingBall_RollsWhenYouLookDown_AndIsHeavedWhenYouDont()
    {
        Room.Build();
        Room.Equip("bowling_ball");
        Vector3 floorAhead = new Vector3(0f, 0f, 1.2f);
        Room.StandAndAim(floorAhead, 3f); // eyes 1.62 m up, the floor 3 m away: 28 degrees down
        float look = -Mathf.Asin(Room.Cam.transform.forward.y) * Mathf.Rad2Deg;
        T.Check(look >= 25f, $"looking {look:F0} degrees down");
        Vector3 feet = Room.Player.transform.position;
        Vector3 ahead = Room.Cam.transform.forward; ahead.y = 0f; ahead.Normalize();
        float r = Sim.FindAll<ThrowController>().Single().RadiusOf(Room.Arsenal.Current);
        T.Check(r > 0.09f && r < 0.13f, $"the bowling ball is {r * 100f:F1} cm in radius");

        Rigidbody ball = ThrowAfter(ThrowPhysics.WindupSeconds);
        Vector3 along = new Vector3(ball.position.x - feet.x, 0f, ball.position.z - feet.z);
        T.Near(ball.position.y, feet.y + r, 0.01f, "it starts at floor height");
        T.Near(along.magnitude, 0.6f, 0.05f, "0.6 m in front of you");
        T.Check(Vector3.Dot(along.normalized, ahead) > 0.99f, "straight ahead");
        T.Near(ball.linearVelocity.magnitude, 8f, 0.01f, "at full power it rolls at 8 m/s");
        T.Near(ball.linearVelocity.y, 0f, 1e-3f, "along the floor");
        T.Near(ball.angularVelocity.magnitude * r, ball.linearVelocity.magnitude, 0.05f, "rolling without slipping: omega times r equals v");
        T.Near(Vector3.Dot(ball.angularVelocity, ball.linearVelocity), 0f, 0.05f, "spinning about an axis across its motion");
        T.Near(ball.angularVelocity.y, 0f, 1e-3f, "a horizontal axis");
        // Rolling forward on a floor: the top turns forward. The axis is up x direction.
        T.Check(Vector3.Dot(ball.angularVelocity.normalized, Vector3.Cross(Vector3.up, ball.linearVelocity.normalized)) > 0.99f, "the right way round: forward, not backward");

        Room.Build();
        Room.Equip("bowling_ball");
        Room.StandAndAim(new Vector3(0f, 0f, 1.2f), 6f); // the floor 6 m away: 15 degrees down
        look = -Mathf.Asin(Room.Cam.transform.forward.y) * Mathf.Rad2Deg;
        T.Check(look < 25f, $"looking {look:F0} degrees down: not enough to roll");
        Rigidbody heaved = ThrowAfter(ThrowPhysics.WindupSeconds);
        T.Check(heaved.linearVelocity.magnitude <= 4f + 1e-3f, $"heaved overhand at no more than 4 m/s ({heaved.linearVelocity.magnitude:F2})");
        T.Check(heaved.position.y > 1f, $"from the shoulder, not the floor ({heaved.position.y:F2} m)");
        T.Check(heaved.angularVelocity.magnitude < 1f, "and it doesn't spin");
    }

    [Test]
    static void R05_ThePouch_HoldsTwelveStonesThreeBallsOneBowlingBall_RefillsWhenEmpty_AndTakesThingsBack()
    {
        Room.Build();
        ThrowController tc = Thrower;
        WeaponDef stones = Room.Arsenal.weapons[Room.Arsenal.IndexOf("stones")];
        WeaponDef balls = Room.Arsenal.weapons[Room.Arsenal.IndexOf("balls")];
        WeaponDef bowling = Room.Arsenal.weapons[Room.Arsenal.IndexOf("bowling_ball")];
        T.Check(tc.PouchFor(stones).Count == 12 && tc.PouchFor(balls).Count == 3 && tc.PouchFor(bowling).Count == 1, "12 stones, 3 balls, 1 bowling ball");

        var pouch = new Pouch(2);
        T.Check(pouch.TryTake() && pouch.TryTake() && !pouch.TryTake() && pouch.Count == 0, "an empty pouch gives nothing");
        pouch.Tick(2.9f);
        T.Check(pouch.Count == 0, "nothing back after 2.9 s");
        pouch.Tick(0.2f);
        T.Check(pouch.Count == 1, "one back after 3 s");
        pouch.Tick(30f);
        T.Check(pouch.Count == 1, "no refill while it isn't empty: you collect the rest yourself");
        pouch.Return(); pouch.Return();
        T.Check(pouch.Count == 2, "a returned item can't overfill it");

        // Stones, thrown for real: each throw takes one.
        Room.Equip("stones");
        Room.StandAndAim(new Vector3(0f, 1f, 6f), 8f);
        Rigidbody first = ThrowAfter(0f);
        T.Check(tc.PouchFor(stones).Count == 11, "a throw takes a stone");
        // Land it 6 m away, at rest; walk to it.
        first.position = Room.Player.transform.position + Vector3.forward * 6f; first.linearVelocity = Vector3.zero; first.angularVelocity = Vector3.zero;
        Sim.Run(1f);
        T.Check(tc.PouchFor(stones).Count == 11, "it stays where it lies while you are far away");
        Room.Player.transform.position += Vector3.forward * 5f;
        Sim.Run(0.1f);
        T.Check(tc.PouchFor(stones).Count == 12, "walking within 1.2 m picks it back up");
        T.Check(!first.gameObject.activeSelf, "and it leaves the world");
    }

    [Test]
    static void R06_FortyStones_LeaveAtMostTwentyFourInTheWorld_WithoutAnyInstantiateAfterWarmUp()
    {
        Room.Build();
        Sim.Run(2f); // the pooled break sets prewarm two a frame; the neon room has about 90 breakables, so let that finish first (§6.10)
        ThrowablePool pool = Sim.FindAll<ThrowablePool>().Single();
        WeaponDef stones = Room.Arsenal.weapons[Room.Arsenal.IndexOf("stones")];
        pool.Warm(stones);
        int made = FakeUnity.Sim.InstantiateCount;
        var knownObjects = new System.Collections.Generic.HashSet<GameObject>(Sim.FindAll<Transform>().Select(t => t.gameObject));
        int returned = 0;
        pool.Returned += d => returned++;
        Vector3 far = new Vector3(-2.8f, 1f, -0.6f); // open floor in the Middle zone: nothing there to break and make new pieces
        for (int i = 0; i < 40; i++)
        {
            pool.Spawn(stones, far + Vector3.right * (i * 0.07f), Vector3.zero, Vector3.zero);
            Sim.Step();
        }
        int inWorld = Sim.FindAll<Throwable>().Count(t => t.gameObject.activeInHierarchy);
        T.Check(inWorld == 24, $"24 stones in the world, no more ({inWorld})");
        T.Check(returned == 16, $"the oldest 16 went back through the pool ({returned})");
        T.Check(FakeUnity.Sim.InstantiateCount == made, $"nothing was created after warm-up ({FakeUnity.Sim.InstantiateCount - made} new: {string.Join(", ", Sim.FindAll<Transform>().Select(t => t.gameObject).Where(g => !knownObjects.Contains(g)).Select(g => g.name).Distinct().Take(8))})");
        Throwable oldest = Sim.FindAll<Throwable>().Where(t => t.gameObject.activeInHierarchy).OrderBy(t => t.Order).First();
        T.Check(oldest.Order == 17, $"the 17th is now the oldest left ({oldest.Order})");
    }

    [Test]
    static void R07_AFastStone_IsContinuousDynamic_UntilItSlows_AndCannotJumpAThinPane()
    {
        Room.Build();
        ThrowablePool pool = Sim.FindAll<ThrowablePool>().Single();
        WeaponDef stones = Room.Arsenal.weapons[Room.Arsenal.IndexOf("stones")];
        Rigidbody stone = pool.Spawn(stones, new Vector3(-3f, 1.5f, -3f), new Vector3(0f, 0f, 24f), Vector3.zero);
        T.Check(stone.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic, "24 m/s: continuous dynamic");
        stone.linearVelocity = new Vector3(0f, 0f, 1.5f);
        Sim.Run(0.1f);
        T.Check(stone.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative, "below 2 m/s: continuous speculative");
        stone.linearVelocity = new Vector3(0f, 0f, 10f);
        Sim.Run(0.1f);
        T.Check(stone.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic, "and back to dynamic when it speeds up");

        // A 4 mm pane 0.2 m ahead: a physics step at 24 m/s is 0.27 m (90 Hz), so a plain step would end beyond it.
        var pane = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pane.name = "Thin pane";
        pane.transform.position = new Vector3(-3f, 1.5f, -2.8f);
        pane.transform.localScale = new Vector3(1f, 1f, 0.004f);
        Rigidbody fast = pool.Spawn(stones, new Vector3(-3f, 1.5f, -3f), new Vector3(0f, 0f, 24f), Vector3.zero);
        float before = fast.position.z;
        Sim.Run(0.04f); // a few physics steps
        T.Check(fast.position.z < pane.transform.position.z, $"stopped at the pane, not beyond it (z {fast.position.z:F3}, pane {pane.transform.position.z:F3})");
        T.Check(fast.position.z > before, $"after travelling up to it ({fast.position.z - before:F3} m)");
        T.Check(Mathf.Abs(fast.linearVelocity.z - 24f) < 0.01f, "with its speed intact for the physics engine to resolve the hit");
    }

    [Test]
    static void R15_EveryThrowable_KnowsItsRealSize_EvenThoughItIsInactiveInThePool()
    {
        // Unity gives an empty Collider.bounds for a collider on an inactive GameObject; the pool keeps its things inactive, so the
        // size the anti-skipping sweep uses must come from the collider shapes, not from bounds.
        Room.Build();
        ThrowablePool pool = Sim.FindAll<ThrowablePool>().Single();
        foreach (string id in new[] { "stones", "bowling_ball" })
        {
            WeaponDef def = Room.Arsenal.weapons[Room.Arsenal.IndexOf(id)];
            pool.Warm(def);
            var things = Sim.FindAll<Throwable>().Where(t => t.Def == def).ToList();
            T.Check(things.Count > 0, $"{id}: the pool made some");
            foreach (Throwable t in things)
            {
                T.Check(!t.gameObject.activeSelf, $"{id}: they wait inactive");
                T.Check(t.Colliders.All(c => c.bounds.extents == Vector3.zero), $"{id}: inactive, Unity reports empty bounds (as the stand-in does now)");
                float asked = t.Radius;
                t.gameObject.SetActive(true); // look at it awake, once, to learn its real size
                float real = t.Colliders.Min(c => Mathf.Min(c.bounds.extents.x, Mathf.Min(c.bounds.extents.y, c.bounds.extents.z)));
                t.gameObject.SetActive(false);
                T.Near(asked, real, real * 0.05f, $"{id} {t.ModelId}: the radius is its real half-size ({real:F3} m), not the 1 cm floor");
            }
        }
    }

    [Test]
    static void R13_OnAPhone_TheSameButtonThrows_AndStillSwings()
    {
        Room.Build(mobile: true);
        SwingButton button = Sim.FindAll<SwingButton>().Single();
        T.Check(button.throwing != null, "the swing button knows the thrower");
        Room.Equip("stones");
        Room.StandAndAim(new Vector3(0f, 1f, 6f), 8f);
        Rigidbody thrown = null;
        Thrower.Thrown += (b, d) => thrown = b;
        button.OnPointerDown(null);
        Sim.Run(0.7f);
        button.OnPointerUp(null);
        Sim.Step();
        T.Check(thrown != null && thrown.linearVelocity.magnitude > 23f, "holding the button for the wind-up and letting go throws a stone");
        Room.Equip("baseball_bat");
        button.OnPointerDown(null);
        T.Check(Room.Swing.IsCharging, "with the bat in hand the same button winds up a swing");
        button.OnPointerUp(null);
        Sim.Run(1.2f);
        T.Check(!Thrower.IsWindingUp, "and does not wind up a throw");
    }

    // ---------------------------------------------------------------- 8.4: picking things up, and the extinguisher

    static Grabber Hands => Sim.FindAll<Grabber>().Single();

    /// <summary>A loose box of this mass, 'distance' metres in front of the view, on a pedestal-free spot of the room.</summary>
    static Rigidbody LooseBox(string name, float mass, float distance, bool kinematic = false)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.localScale = Vector3.one * 0.2f;
        box.transform.position = Room.Cam.transform.position + Room.Cam.transform.forward * distance;
        var body = box.AddComponent<Rigidbody>();
        body.mass = mass;
        body.isKinematic = kinematic;
        return body;
    }

    static void FaceOpenSpace()
    {
        Room.StandAndAim(new Vector3(-2.2f, 1.2f, 1.5f), 1.8f, Vector3.right); // empty air; items are put under the crosshair
    }

    [Test]
    static void R08_E_PicksUpALooseThing_WithinReach_UpToEightKilos_NotAnchoredNotFar()
    {
        Room.Build();
        FaceOpenSpace();
        Rigidbody light = LooseBox("Light box", 3f, 1.5f);
        FakeInput.Press(Keyboard.current.eKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.eKey);
        T.Check(Hands.Held == light, "E picks up a 3 kg box 1.5 m away");
        Hands.Drop();
        T.Check(Hands.Held == null, "and it can be put down");
        Object.Destroy(light.gameObject);
        Sim.Step();

        Rigidbody heavy = LooseBox("Heavy box", 9f, 1.5f);
        T.Check(!Hands.TryGrab() && Hands.Held == null, "a 9 kg box is too heavy to lift");
        Object.Destroy(heavy.gameObject); Sim.Step();

        Rigidbody fixedThing = LooseBox("Anchored box", 2f, 1.5f, kinematic: true);
        T.Check(!Hands.TryGrab(), "a fixed (kinematic) thing stays put");
        Object.Destroy(fixedThing.gameObject); Sim.Step();

        Rigidbody far = LooseBox("Far box", 2f, 3f);
        T.Check(!Hands.TryGrab(), "3 m away is out of reach");
        Object.Destroy(far.gameObject); Sim.Step();

        Rigidbody edge = LooseBox("Edge box", 8f, 2.0f);
        T.Check(Hands.TryGrab() && Hands.Held == edge, "an 8 kg box at 2 m can be taken");
        Hands.Drop();

        // a phone: a tap on the thing itself
        Room.Build(mobile: true);
        FaceOpenSpace();
        Rigidbody tapped = LooseBox("Tapped box", 2f, 1.5f);
        Vector2 where = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        FakeInput.Touch(5, TouchPhase.Began, where, Vector2.zero);
        Sim.Step();
        FakeInput.Touch(5, TouchPhase.Ended, where, Vector2.zero);
        Sim.Step();
        T.Check(Hands.Held == tapped, "on a phone a quick tap on the thing picks it up the same way");
    }

    [Test]
    static void R09_AHeldBottle_StillCollides_ThroughBreakable_AndBreaksIfSweptHardEnough()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        T.Check(Hands.TryGrab() && Hands.Held == bottle.GetComponent<Rigidbody>(), "the bottle is picked up from the party table");
        Rigidbody body = Hands.Held;
        T.Check(!body.isKinematic && body.GetComponentsInChildren<Collider>().All(c => c.enabled && !c.isTrigger), "held, it is still a real body with working colliders");
        Collider table = Sim.Find("Round Table").GetComponentInChildren<Collider>(); // the party table: a hard, flat thing to swing into
        Collider mine = body.GetComponentInChildren<Collider>();
        Vector3 at = mine.bounds.center;
        float before = bottle.Damage01;
        FakePhysics.SendCollisionEnter(mine, table, at, Vector3.up, new Vector3(0f, 1.2f, 0f), Vector3.up * body.mass * 1.2f);
        T.Note($"bottle threshold {bottle.Threshold:F2} Ns, mass {body.mass:F2} kg, damage after a gentle bump {bottle.Damage01:P0}");
        T.Check(bottle.Damage01 >= before && !bottle.IsBroken, "a gentle bump: held bottles survive");
        FakePhysics.SendCollisionEnter(mine, table, at, Vector3.up, new Vector3(0f, 8f, 0f), Vector3.up * body.mass * 8f);
        T.Check(bottle.IsBroken, "swept hard into something: it breaks");
    }

    [Test]
    static void R10_Releasing_ThrowsAtSixtyJoules_AndEDropsWithoutAddedSpeed()
    {
        Room.Build();
        FaceOpenSpace();
        Rigidbody bottle = LooseBox("Bottle", 0.5f, 1.2f);
        T.Check(Hands.TryGrab(), "grabbed");
        // hold the button the full wind-up, let go
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(ThrowPhysics.WindupSeconds);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(Hands.Held == null, "it left your hands");
        float v = bottle.linearVelocity.magnitude;
        T.Near(v, 15.49f, 0.1f, $"a 0.5 kg bottle leaves at 15.5 m/s ({v:F1})");
        T.Near(0.5f * bottle.mass * v * v, 60f, 1f, "which is 60 J");
        T.Check(Vector3.Dot(bottle.linearVelocity.normalized, Room.Cam.transform.forward) > 0.99f, "the way you look");

        Rigidbody second = LooseBox("Second", 2f, 1.2f);
        second.linearVelocity = Vector3.zero;
        T.Check(Hands.TryGrab(), "picked up again");
        Vector3 before = second.linearVelocity;
        Hands.Drop();
        T.Check(Hands.Held == null && second.linearVelocity == before, "dropping adds no speed");
        T.Check(Hands.TryGrab(), "picked up once more");
        FakeInput.Press(Keyboard.current.eKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.eKey);
        T.Check(Hands.Held == null, "and E puts it down");
    }

    [Test]
    static void R11_TheExtinguisher_SpraysTenSeconds_ThenIsThrownAtFivePointTwoMetresPerSecond()
    {
        Room.Build();
        Room.Equip("korean_fire_extinguisher_01");
        Extinguisher ex = Sim.FindAll<Extinguisher>().Single();
        T.Near(ex.SprayLeft, 10f, 1e-4f, "a full canister: 10 s");
        T.Check(!ex.IsEmpty, "not empty");
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(5f);
        T.Check(ex.IsSpraying && ex.SprayLeft > 4.5f && ex.SprayLeft < 5.5f, $"after 5 s: about half is left ({ex.SprayLeft:F1} s)");
        Sim.Run(5.2f);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(ex.IsEmpty && !ex.IsSpraying, "10 s of spray empties it");

        Rigidbody thrown = null;
        ThrowController tc = Thrower;
        tc.Thrown += (b, d) => thrown = b;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(ThrowPhysics.WindupSeconds);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(thrown != null, "once empty, hold and release throws the extinguisher");
        float expected = Mathf.Sqrt(2f * 60f / Room.Arsenal.Current.mass);
        T.Check(Room.Arsenal.Current.mass > 4.2f && Room.Arsenal.Current.mass < 4.8f, $"the extinguisher weighs {Room.Arsenal.Current.mass:F2} kg");
        T.Near(thrown.linearVelocity.magnitude, expected, 0.05f, $"at 60 J: {expected:F2} m/s ({thrown.linearVelocity.magnitude:F2})");
        T.Near(thrown.linearVelocity.magnitude, 5.2f, 0.4f, "about 5.2 m/s");
    }

    [Test]
    static void R16_ThePowder_NeverPushesALightThingAboveItsTopSpeed_EvenInTheStepThatReachesIt()
    {
        // PhysX applies a push in the next step, so a clamp that reads the speed before it has been added lags a step behind
        // and lets the thing overshoot; the clamp has to judge the speed it is about to have.
        Room.Build();
        Room.Equip("korean_fire_extinguisher_01");
        Extinguisher ex = Sim.FindAll<Extinguisher>().Single();
        var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sheet.transform.localScale = new Vector3(0.2f, 0.2f, 0.01f);
        Rigidbody body = sheet.AddComponent<Rigidbody>();
        body.mass = 0.05f;
        body.useGravity = false;
        Transform view = Room.Cam.transform;
        body.position = view.position + view.forward * 1f;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        float fastest = 0f;
        for (int i = 0; i < 90; i++)
        {
            Sim.Step();
            body.position = view.position + view.forward * 1f; // keep it in the powder's strongest part
            fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
        }
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(fastest > ex.maxPushSpeed * 0.9f, $"the powder did push it up to speed ({fastest:F2} m/s)");
        T.Check(fastest <= ex.maxPushSpeed + 1e-3f, $"and never past the top speed of {ex.maxPushSpeed} m/s ({fastest:F3})");
    }

    [Test]
    static void R12_ThePowderPushesLightThings_OnlyInsideTheCone_AndNeverHurtsGlass()
    {
        Vector3 nozzle = Vector3.zero, forward = Vector3.forward;
        Vector3 near = Extinguisher.PushOn(nozzle, forward, new Vector3(0f, 0f, 1f), 0.05f, 5f, 15f, 6f);
        Vector3 far = Extinguisher.PushOn(nozzle, forward, new Vector3(0f, 0f, 4f), 0.05f, 5f, 15f, 6f);
        T.Check(near.magnitude > far.magnitude * 3f && far.magnitude > 0f, $"a sheet 1 m away is pushed harder than one 4 m away ({near.magnitude:F2} vs {far.magnitude:F2} N)");
        T.Near(near.magnitude, 6f * Mathf.Pow(1f - 1f / 5f, 2f), 1e-3f, "force = push x (1 - d/range)^2 on the axis");
        T.Check(Vector3.Dot(near.normalized, forward) > 0.99f, "away from the nozzle");
        T.Check(Extinguisher.PushOn(nozzle, forward, new Vector3(0f, 0f, 5.1f), 0.05f, 5f, 15f, 6f) == Vector3.zero, "nothing beyond 5 m");
        T.Check(Extinguisher.PushOn(nozzle, forward, new Vector3(2f, 0f, 3f), 0.05f, 5f, 15f, 6f) == Vector3.zero, "nothing outside the cone");
        T.Check(Extinguisher.PushOn(nozzle, forward, new Vector3(0f, 0f, 1f), 1.5f, 5f, 15f, 6f) == Vector3.zero, "nothing over 1 kg");
        T.Check(Extinguisher.PushOn(nozzle, forward, new Vector3(0f, 0f, 1f), 1f, 5f, 15f, 6f) != Vector3.zero, "exactly 1 kg still moves");

        Room.Build();
        Room.Equip("korean_fire_extinguisher_01");
        Extinguisher ex = Sim.FindAll<Extinguisher>().Single();
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 2f);
        Rigidbody paperNear = LooseBox("Paper near", 0.25f, 1f);
        Rigidbody paperFar = LooseBox("Paper far", 0.25f, 4f);
        Rigidbody crate = LooseBox("Two kilos", 2f, 2.5f);
        Vector3 bottleBefore = bottle.GetComponent<Rigidbody>().linearVelocity;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(0.5f);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(paperNear.linearVelocity.magnitude > paperFar.linearVelocity.magnitude && paperFar.linearVelocity.magnitude > 0f,
            $"in the room: the near sheet moves more ({paperNear.linearVelocity.magnitude:F2} vs {paperFar.linearVelocity.magnitude:F2} m/s)");
        T.Check(crate.linearVelocity.sqrMagnitude < 1e-8f, "a 2 kg item is not moved");
        T.Check((bottle.GetComponent<Rigidbody>().linearVelocity - bottleBefore).magnitude > 0f, "a 0.5 kg bottle in the cone is nudged");
        T.Check(bottle.Damage01 == 0f && !bottle.IsBroken, "and glass in the cone takes no damage");
    }

    [Test]
    static void R14_WhatYouThrowSitsInYourHand_AsItsRealModel_UntilThePouchIsEmpty()
    {
        Room.Build();
        HeldView held = Sim.FindAll<HeldView>().Single();
        T.Check(held.Shown == null, "the bat is swung: nothing extra is shown");
        Room.Equip("stones");
        Sim.Step();
        T.Check(held.Shown != null && held.Shown.name.Contains("stone"), $"a stone sits in your hand ({held.Shown?.name})");
        T.Check(held.Shown.GetComponentsInChildren<Renderer>().Length > 0 && held.Shown.GetComponentsInChildren<Collider>().Length == 0, "drawn from its real model, with no collision of its own");
        Room.Equip("balls");
        Sim.Step();
        T.Check(held.Shown != null && held.Shown.name.Contains("baseball"), $"the baseball ({held.Shown?.name})");
        Room.Arsenal.BallIsFootball = true;
        Sim.Step();
        T.Check(held.Shown != null && held.Shown.name.Contains("football"), $"the football when the menu says so ({held.Shown?.name})");
        Room.Equip("bowling_ball");
        Sim.Step();
        T.Check(held.Shown != null && held.Shown.name.Contains("bowling"), $"the bowling ball ({held.Shown?.name})");
        Room.Equip("korean_fire_extinguisher_01");
        Sim.Step();
        T.Check(held.Shown != null && held.Shown.name.Contains("extinguisher"), $"the extinguisher ({held.Shown?.name})");
        Room.Equip("stones");
        WeaponDef stones = Room.Arsenal.Current;
        while (Thrower.PouchFor(stones).TryTake()) { }
        Sim.Step();
        T.Check(held.Shown == null, "with no stones left, your hand is empty");
        Sim.Run(3.2f);
        T.Check(held.Shown != null, "and a stone is back after the pouch refills");
        Room.Equip("baseball_bat");
        Sim.Step();
        T.Check(held.Shown == null, "back to the bat: nothing extra");
    }
}
