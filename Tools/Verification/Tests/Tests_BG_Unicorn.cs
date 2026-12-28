using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

// The winged unicorn: it walks its lane by itself, turns away from what is in its way, and comes apart gear by gear.
static class BG_Unicorn
{
    const float Pace = 0.35f;

    /// <summary>The unicorn on a floor at (0, 0, 100), facing +z, with a lane of 1.4 m ahead and 1.2 m back.</summary>
    static WheeledWalker Unicorn(System.Action more = null)
    {
        Room.Build(play: false);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.5f, 100f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);
        GameObject item = TestRoomBuilder.PlaceItem("wd_unicorn", null, new Vector3(0f, 0f, 100f), Quaternion.identity, 1f, false, out string problem);
        T.Check(item != null && problem == null, problem);
        var walker = item.GetComponent<WheeledWalker>();
        T.Check(walker != null, "it stands on wheels, so it can walk");
        walker.ahead = 1.4f;
        walker.back = 1.2f;
        more?.Invoke();
        Room.Play();
        walker = Sim.FindAll<WheeledWalker>().Single();
        walker.GetComponent<Rigidbody>().useGravity = false; // the stand-in has no floor contact
        return walker;
    }

    static void Go(WheeledWalker w, float seconds, System.Action each = null)
    {
        var body = w.GetComponent<Rigidbody>();
        for (float t = 0f; t < seconds; t += Time.fixedDeltaTime)
        {
            AZ_Objects.Fly(body);
            each?.Invoke();
        }
    }

    static int Wheel(GearTrain t, string name) => System.Array.FindIndex(t.wheels, w => w.part.name.EndsWith("_" + name));
    static int Swing(GearTrain t, string name) => System.Array.FindIndex(t.swings, s => s.part.name.EndsWith("_" + name));

    static void KnockOut(Breakable b, int wheel)
    {
        var train = b.GetComponent<GearTrain>();
        int piece = train.wheels[wheel].piece;
        for (int k = 0; k < 200 && !Sim.FindAll<Fragment>().Any(f => f.PieceIndex == piece && f.Group != null); k++)
        {
            b.ApplyImpact(new ImpactInfo { point = b.transform.TransformPoint(train.wheels[wheel].centre), normal = Vector3.up, damageImpulse = 0.05f * (k + 1), peakFactor = 1f, contactRadius = 0.002f, source = ImpactSource.Tool });
            Sim.Step();
        }
        T.Check(Sim.FindAll<Fragment>().Any(f => f.PieceIndex == piece && f.Group != null), "wheel " + wheel + " came off");
    }

    [Test]
    static void BG01_ItWalksItsLaneUpAndDown_AndItsLegsAndWingsFollowTheGears()
    {
        WheeledWalker w = Unicorn();
        var train = w.GetComponent<GearTrain>();
        T.Check(train.swings.Length == 10 && train.wheels.Count(x => x.onFloor) == 4, "four legs of two boards, two wings, four road wheels");
        T.Near(Mathf.Abs(train.Ratio(Wheel(train, "front_gear"))), 10f / 16f, 1e-4f, "a leg gear");
        T.Near(train.Ratio(Wheel(train, "wing_gear")), 1f, 1e-4f, "the wing gear");
        float far = 0f, near = 0f, aside = 0f, fastest = 0f, leg = 0f, low = 0f, high = 0f;
        int wing = Swing(train, "wing_l"), thigh = Swing(train, "thigh_front_r");
        Go(w, 40f, () =>
        {
            Vector3 p = w.transform.position - new Vector3(0f, 0f, 100f);
            far = Mathf.Max(far, p.z); near = Mathf.Min(near, p.z); aside = Mathf.Max(aside, Mathf.Abs(p.x));
            fastest = Mathf.Max(fastest, w.GetComponent<Rigidbody>().linearVelocity.magnitude);
            leg = Mathf.Max(leg, Mathf.Abs(train.BendOf(thigh)));
            low = Mathf.Min(low, train.BendOf(wing)); high = Mathf.Max(high, train.BendOf(wing));
        });
        T.Check(far > 1.38f && far < 1.75f && near < -1.18f && near > -1.55f, $"it walks from {near:0.00} to {far:0.00} m");
        T.Check(aside < 0.35f, $"and keeps to its lane: {aside:0.00} m aside");
        T.Near(fastest, Pace, 0.02f, "at its pace");
        T.Check(leg > 15f && low < -33f && high > 33f, $"its thigh swings {leg:0} degrees, its wings beat from {low:0} to {high:0}");
        T.Check(w.GetComponent<Breakable>().Damage == 0f, "walking harms nothing");
    }

    [Test]
    static void BG02_ItsWheelsTurnAsFarAsItRolls_AndItsFrontIsItsFront()
    {
        WheeledWalker w = Unicorn();
        var train = w.GetComponent<GearTrain>();
        T.Check(train.wheels[Wheel(train, "road_front_l")].centre.z > train.wheels[Wheel(train, "road_rear_l")].centre.z, "its front wheels are in front");
        Go(w, 3.5f);
        float rolled = w.transform.position.z - 100f;
        T.Check(rolled > 0.6f, "it set off by itself: " + rolled);
        T.Near((float)train.Turned, rolled / train.roadWheelRadius * Mathf.Rad2Deg, 8f, "no slipping");
    }

    [Test]
    static void BG03_SomethingInItsWay_AndItTurnsRoundBeforeItTouches()
    {
        WheeledWalker w = Unicorn(() =>
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.localScale = new Vector3(1f, 2f, 0.1f);
            wall.transform.position = new Vector3(0f, 1f, 101.5f);
        });
        float far = 0f;
        Go(w, 12f, () => far = Mathf.Max(far, w.transform.position.z - 100f + w.nose * Mathf.Max(0f, w.transform.forward.z)));
        T.Check(far > 0.9f && far < 1.45f, $"its nose came to {far:0.00} m, the wall stands at 1.45");
        T.Check(w.transform.position.z < 100.2f, "and it walks the other way");
    }

    [Test]
    static void BG08_ItTurnsRoundOnTheSpot_AndHeldFastItBacksOff()
    {
        // In the room the ladder leans 14 cm outside the circle it turns in: rolling on while it turned, it wedged itself there.
        WheeledWalker w = Unicorn();
        var body = w.GetComponent<Rigidbody>();
        float far = 0f, aside = 0f;
        Vector3 start = body.worldCenterOfMass; // it turns about this point, 4 cm in front of its middle
        Go(w, 12f, () =>
        {
            Vector3 p = body.worldCenterOfMass - start;
            far = Mathf.Max(far, p.z); aside = Mathf.Max(aside, Mathf.Abs(p.x));
        });
        T.Check(w.transform.forward.z < -0.99f, "it has turned round and walks back");
        T.Check(far < 1.47f && aside < 0.1f, $"it turned on the spot: {far - 1.4f:0.00} m past the end of its lane, {aside:0.00} m aside");

        Vector3 at = body.position, way = w.transform.forward;
        Quaternion facing = body.rotation;
        float back = 0f;
        Go(w, 3f, () =>
        {
            back = Mathf.Min(back, Vector3.Dot(body.linearVelocity, way));
            body.position = body.transform.position = at;
            body.rotation = body.transform.rotation = facing;
        });
        T.Check(back < -0.2f, $"held fast, it tries the other way: {back:0.00} m/s");
        Go(w, 2f);
        T.Check(Vector3.Dot(body.linearVelocity, way) > 0.3f, "let go, it walks on");
    }

    [Test]
    static void BG04_PushedItGoesFaster_ThenFallsBackToItsPace_AndSlidesNoFurtherAside()
    {
        WheeledWalker w = Unicorn();
        w.ahead = w.back = 50f;
        var body = w.GetComponent<Rigidbody>();
        var train = w.GetComponent<GearTrain>();
        Go(w, 3f);
        float calm = train.Speed;
        body.linearVelocity = new Vector3(0.8f, 0f, 1.2f);
        Go(w, 0.3f);
        T.Check(train.Speed > calm * 2.5f, $"the gears turn faster: {calm:0} then {train.Speed:0} degrees a second");
        T.Near(body.linearVelocity.x, 0f, 0.05f, "its wheels grip sideways");
        Go(w, 5f);
        T.Near(body.linearVelocity.magnitude, Pace, 0.02f, "and back to its pace");
    }

    [Test]
    static void BG05_WithoutItsMainGear_LegsAndWingsStop_AndTheRestRollsOn()
    {
        WheeledWalker w = Unicorn();
        var b = w.GetComponent<Breakable>();
        var train = w.GetComponent<GearTrain>();
        Go(w, 2f);
        int main = Wheel(train, "main_gear");
        KnockOut(b, main);
        T.Check(!train.Runs(main) && !train.Runs(Wheel(train, "wing_gear")) && !train.Runs(Wheel(train, "neck_3")) && train.Runs(Wheel(train, "idler_2")), "every gear after it stops, the ones before it go on");
        T.Check(Enumerable.Range(0, train.swings.Length).All(i => !train.Swings(i)), "legs and wings with them");
        float bend = train.BendOf(Swing(train, "wing_l"));
        Go(w, 2f);
        T.Check(w.Walking && train.OnItsWheels, "it still rolls along");
        T.Near(train.BendOf(Swing(train, "wing_l")), bend, 1e-4f, "with its wings still");

        KnockOut(b, 0); // the gear on its driving axle
        w.GetComponent<Rigidbody>().linearVelocity = w.transform.forward;
        Go(w, 6f);
        T.Check(!w.Walking, "nothing drives it now");
        T.Check(w.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.01f || !train.OnItsWheels, "it rolls to a stop");

        RoomReset.Run();
        T.Check(train.Runs(0) && train.Swings(0) && train.BendOf(0) == 0f, "Reset room mends it");
        Go(w, 3f);
        T.Check(w.Walking && w.GetComponent<Rigidbody>().linearVelocity.magnitude > 0.3f, "and it walks again");
    }

    [Test]
    static void BG06_ItsWheelsDoNotRubOverTheFloor_NorCatchOnItsPlanks_ButItsSidesDo()
    {
        WheeledWalker w = Unicorn();
        Go(w, 0.2f);
        Collider shell = w.GetComponentsInChildren<Collider>().First(c => c.enabled);
        Collider floor = Sim.FindAll<BoxCollider>().First(c => c.transform.localScale.x == 10f);
        ModifiableContactPair pair = Sim.RaiseContactModify(shell, floor, false, w.transform.position);
        T.Check(pair.GetDynamicFriction(0) == 0f && pair.GetStaticFriction(0) == 0f, "it rolls");
        // The Wooden Room's planks lie 2-4 mm apart, and paper lies on them: it caught on their edges and stood there.
        Vector3 gap = w.transform.position + new Vector3(0f, -0.002f, 0.4f), wall = gap + new Vector3(0f, 0.3f, 0f);
        try
        {
            Sim.ContactNormal = Vector3.back;
            pair = Sim.RaiseContactModify(shell, floor, false, gap, wall);
            T.Check(pair.IsIgnored(0), "the end of a plank does not stop it");
            T.Check(!pair.IsIgnored(1) && pair.GetDynamicFriction(1) > 0.1f, "a wall does");
            Sim.ContactNormal = new Vector3(0f, 0.8f, -0.6f);
            pair = Sim.RaiseContactModify(shell, floor, false, gap);
            T.Check(!pair.IsIgnored(0) && pair.GetNormal(0) == Vector3.up, "its edge carries it, and does not push it back");
        }
        finally { Sim.ContactNormal = Vector3.up; }
        w.enabled = false;
        pair = Sim.RaiseContactModify(shell, floor, false, w.transform.position);
        T.Check(pair.GetDynamicFriction(0) > 0.1f, "without its wheels it rubs like anything else");
    }

    [Test]
    static void BG07_TheMenuMovesTheLogsOutOfItsWay()
    {
        GameObject env = AZ_Objects.WoodenRoom();
        RageRoom.WoodenRoom.WoodenRoomBuilder.GiveObjects();
        RageRoom.WoodenRoom.WoodenRoomBuilder.GiveObjects();
        WoodLog[] logs = env.GetComponentsInChildren<WoodLog>();
        T.Check(logs.Length == 4, "four logs, not doubled: " + logs.Length);
        var walker = env.GetComponentInChildren<WheeledWalker>();
        T.Check(walker != null && Mathf.Abs(walker.ahead - 1f) < 1e-4f && Mathf.Abs(walker.back - 1.1f) < 1e-4f, "the unicorn knows its lane");
        Vector3 way = walker.transform.forward;
        foreach (WoodLog log in logs)
        {
            float half = log.lies ? Mathf.Max(log.radius, log.length * 0.5f) : log.radius;
            for (float s = -1.1f; s <= 1f; s += 0.1f)
            {
                Vector3 d = walker.transform.position + way * s - log.transform.position;
                d.y = 0f;
                T.Check(d.magnitude > half + 0.66f || (log.name == "Old Big Log" && Mathf.Abs(d.z) > log.radius + 1.3f), $"{log.name} leaves it room to turn: {d.magnitude:0.00} m");
            }
        }
        T.Check(Vector3.Dot(way, Vector3.left) > 0.999f, "it walks across the room, its open side to the door: " + way);
    }

    [Test]
    static void BG09_NothingLocksItsTurning_AndItStillKeepsUpright()
    {
        // Unity locks rotation about the inertia's own axes, and this one's lean 36 degrees: locked, it never turned round.
        WheeledWalker w = Unicorn();
        var body = w.GetComponent<Rigidbody>();
        Quaternion inertia = body.inertiaTensorRotation;
        T.Check(Vector3.Angle(inertia * Vector3.up, Vector3.up) > 20f, "its inertia leans");
        Go(w, 2f, () => T.Check(body.constraints == RigidbodyConstraints.None, "walking, it is free to turn: " + body.constraints));
        w.GetComponent<Breakable>().Shoved(); // the player leans on it
        T.Check(body.constraints == RigidbodyConstraints.None, "pushed, too");
        body.angularVelocity = new Vector3(1f, 0f, 1f);
        AZ_Objects.Fly(body);
        T.Check(Mathf.Abs(body.angularVelocity.x) + Mathf.Abs(body.angularVelocity.z) < 1e-4f, "and a push does not tip it: " + body.angularVelocity);
    }
}
