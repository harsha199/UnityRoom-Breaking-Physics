using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;

static class ATR_Reset
{
    [Test]
    static void AT01_WholeItemsAreEasedApart_NotFired()
    {
        Room.Build();
        foreach (RealBody real in Sim.FindAll<RealBody>())
            T.Check(real.Body.maxDepenetrationVelocity <= 1.5f, $"{real.name} can be pushed out of an overlap at {real.Body.maxDepenetrationVelocity} m/s");
    }

    [Test]
    static void AT02_AfterResetRoom_EverythingSleepsAsOnAFreshLoad()
    {
        Room.Build();
        RealBody[] asleep = Sim.FindAll<RealBody>().Where(r => r.startAsleep && !r.Body.isKinematic).ToArray();
        T.Check(asleep.Length > 0, "the room has items that start asleep");
        foreach (RealBody r in asleep) r.Body.WakeUp();
        RoomReset.Run();
        string awake = string.Join(", ", asleep.Where(r => !r.Body.IsSleeping()).Select(r => r.name));
        T.Check(awake.Length == 0, "awake after Reset room: " + awake);
    }

    [Test]
    static void AT03_WhatFallsOutOfTheRoom_Stops()
    {
        Room.Build();
        RealBody item = Sim.FindAll<RealBody>().First(r => !r.Body.isKinematic);
        item.transform.position = item.Body.position = new Vector3(60f, -8f, 60f);
        item.Body.WakeUp();
        item.Body.linearVelocity = Vector3.down * 35f;
        Sim.Run(0.2f);
        T.Check(item.Body.IsSleeping() && item.Body.linearVelocity == Vector3.zero, $"{item.name} still falling at y {item.transform.position.y:F0}");
    }

    [Test]
    static void AT04_AnItemThePushOutCannotFree_IsMovedToTheNearestClearSpot()
    {
        Room.Build(play: false);
        for (int side = -1; side <= 1; side += 2)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); // a slot narrower than the item: pushing out of one side drives into the other
            wall.transform.position = new Vector3(side * 0.19f, 0.05f, 200f);
            wall.transform.localScale = new Vector3(0.2f, 0.1f, 0.4f);
        }
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.transform.position = new Vector3(0.001f, 0.1f, 200f);
        box.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);
        Rigidbody body = box.AddComponent<Rigidbody>();
        Physics.SyncTransforms();
        T.Check(Unstuck.Clear(body), "found a clear spot");
        T.Check(Unstuck.Deepest(body) == Vector3.zero, "nothing overlaps it now");
        float moved = (box.transform.position - new Vector3(0.001f, 0.1f, 200f)).magnitude;
        T.Check(moved < 0.25f, $"moved {moved * 100f:F0} cm");
    }

    [Test]
    static void AT05_LeaningOnSomethingThatCannotMove_IsASteadyShove_LowDown()
    {
        Room.Build();
        var player = Room.Player.GetComponent<CharacterController>();
        Breakable table = Sim.FindAll<Breakable>().First(b => b.itemId == "fruit_table");
        Rigidbody body = table.GetComponent<Rigidbody>();
        Vector3 high = Room.TopOf(table) + Vector3.up * 0.3f;
        float given = 0f, spin = 0f;
        for (int i = 0; i < 30; i++)
        {
            body.linearVelocity = Vector3.zero; // something behind it holds it still
            body.angularVelocity = Vector3.zero;
            FakePhysics.SendControllerHit(player, table.GetComponentInChildren<Collider>(), high, Vector3.forward);
            FakePhysics.SendControllerHit(player, table.GetComponentInChildren<Collider>(), high, Vector3.forward); // two contacts in one step
            Sim.SimulateStep();
            given += body.linearVelocity.z * body.mass;
            spin = Mathf.Max(spin, new Vector2(body.angularVelocity.x, body.angularVelocity.z).magnitude); // turning flat on the floor is fine
        }
        float force = given / (30f * Time.fixedDeltaTime);
        T.Check(force < 110f, $"walking into it pushes with {force:F0} N");
        T.Check(spin < 0.05f, $"pushed high up it tips at {spin:F2} rad/s: the shove should be no higher than its middle");
    }

    [Test]
    static void AT06_ClosingAScreen_MakesNoNewTweenRunner()
    {
        Room.Build();
        var button = new GameObject("b", typeof(RectTransform)).AddComponent<UiButton>();
        Sim.Step();
        button.OnPointerDown(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) );
        foreach (UiTweenRunner runner in Sim.FindAll<UiTweenRunner>()) Object.DestroyImmediate(runner.gameObject);
        Object.DestroyImmediate(button.gameObject);
        T.Check(Sim.FindAll<UiTweenRunner>().Count() == 0, "a new runner was made while closing");
    }

    [Test]
    static void AT07_TheClickThatResumes_DoesNotSwing()
    {
        Room.Build();
        PauseMenu menu = Sim.FindAll<PauseMenu>().First();
        Cursor.lockState = CursorLockMode.Locked;
        Sim.Step();
        menu.Open();
        Sim.Step();
        FakeInput.Press(Mouse.current.leftButton);
        menu.Resume();                             // the button's click is handled first
        FakeInput.Release(Mouse.current.leftButton); // and the same frame holds the press and the release
        Sim.Step();
        T.Check(!Room.Swing.IsBusy, "the click swung the weapon");
    }

    [Test]
    static void AT08_WhatOnlyJitters_GoesToSleep_AndWhatReallyMoves_DoesNot()
    {
        Room.Build();
        RealBody[] items = Sim.FindAll<RealBody>().Where(r => !r.Body.isKinematic && r.GetComponent<Joint>() == null).Take(2).ToArray();
        RealBody still = items[0], moving = items[1];
        for (int i = 0; i < 90; i++) // 1.5 s held at these speeds, as contacts hold a jittering glass
        {
            still.Body.linearVelocity = new Vector3(0.012f, 0f, 0f);
            still.Body.angularVelocity = new Vector3(0f, 0.6f, 0f);
            moving.Body.linearVelocity = new Vector3(0.3f, 0f, 0f);
            if (i == 0) { still.Body.WakeUp(); moving.Body.WakeUp(); }
            Sim.Run(Time.fixedDeltaTime);
            if (still.Body.IsSleeping()) break;
        }
        T.Check(still.Body.IsSleeping(), $"{still.name} still awake after jittering for 1.5 s");
        T.Check(!moving.Body.IsSleeping(), $"{moving.name} was put to sleep while moving");
    }

    [Test]
    static void AT09_WhatIsOnlyShoved_CannotBeFlung_AndABlowFreesIt()
    {
        Room.Build();
        Breakable table = Sim.FindAll<Breakable>().First(b => b.itemId == "fruit_table");
        Rigidbody body = table.GetComponent<Rigidbody>();
        table.Shoved();
        body.WakeUp();
        body.linearVelocity = new Vector3(6f, 5f, 0f); // wedged, then spat out
        body.angularVelocity = new Vector3(0f, 0f, 9f);
        Sim.Run(Time.fixedDeltaTime);
        T.Check(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude <= 2.01f, $"flung at {body.linearVelocity}");
        T.Check(body.angularVelocity.magnitude <= 6.01f, $"spun at {body.angularVelocity}");
    }

    [Test]
    static void AT10_AfterReset_ABrokenHungBulbHangsAgain()
    {
        Room.Build();
        Sim.Step();
        HangingRope rope = Sim.FindAll<HangingRope>().First(r => r.GetComponent<Breakable>() != null);
        rope.Release();
        RoomReset.Run();
        Sim.Run(2f);
        T.Check(!rope.IsReleased && rope.Joint.yMotion == ConfigurableJointMotion.Limited, "still off its hook");
    }
}
