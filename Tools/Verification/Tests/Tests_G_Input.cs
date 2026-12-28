using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>Controls: keyboard and mouse on desktop, thumbs on a phone, and bumping into things.</summary>
static class G_Input
{
    /// <summary>4.0 (spec §6.2): unharmed = not broken and not one glue bond broken (a load under a bond's capacity leaves no mark).</summary>
    static bool Unharmed(Breakable b) => !b.IsBroken && (b.Solver != null ? b.Solver.BrokenBonds == 0 : b.Damage == 0f);

    static float Yaw => Room.Player.transform.eulerAngles.y;
    static float Turned(float from) => Mathf.Repeat(Yaw - from + 180f, 360f) - 180f;

    [Test]
    static void G01_Desktop_WalkLookSwitchWeapons()
    {
        Room.Build();
        T.Check(!Sim.FindAll<SwingButton>().Single().gameObject.activeSelf, "the touch button hides itself on desktop");

        Vector3 start = Room.Player.transform.position;
        FakeInput.Press(Keyboard.current.wKey);
        Sim.Run(0.8f); // a full second would now end up wading in the pool
        FakeInput.Release(Keyboard.current.wKey);
        Sim.Step();
        T.Near(Room.Player.transform.position.z - start.z, 2.2f, 0.1f, "holding W for 0.8 s walks 2.2 m forward (2.75 m/s)");
        T.Near(Room.Player.transform.position.y, 0f, 0.001f, "and you stay on the floor");
        FakeInput.Press(Keyboard.current.dKey);
        Sim.Run(0.5f);
        FakeInput.Release(Keyboard.current.dKey);
        Sim.Step();
        T.Near(Room.Player.transform.position.x - start.x, 1.375f, 0.1f, "D strafes right");

        float yaw = Yaw;
        FakeInput.MouseDelta(new Vector2(100f, 0f));
        Sim.Step();
        T.Near(Turned(yaw), 12f, 0.1f, "100 pixels of mouse movement turns 12 degrees");
        FakeInput.MouseDelta(new Vector2(0f, -5000f));
        Sim.Step();
        T.Near(Mathf.Asin(-Room.Cam.transform.forward.y) * Mathf.Rad2Deg, 80f, 0.5f, "looking down stops at 80 degrees");

        // Esc frees the mouse; the click that captures it again must not also start a swing.
        FakeInput.Press(Keyboard.current.escapeKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.escapeKey);
        T.Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "Esc releases the mouse");
        yaw = Yaw;
        FakeInput.MouseDelta(new Vector2(300f, 0f));
        Sim.Step();
        T.Near(Turned(yaw), 0f, 0.01f, "with the mouse released, moving it doesn't turn the view");
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        T.Check(!Room.Swing.IsBusy, "clicking to capture the mouse doesn't start a swing");
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(Cursor.lockState == CursorLockMode.Locked && !Room.Swing.IsBusy, "the click captured the mouse, and still no swing");

        Sim.FindAll<PauseMenu>().Single().Resume(); // Esc opened the pause menu; keys do nothing under it (AF04)
        Sim.Step();
        for (int i = Arsenal.NumberKeyOrder.Length - 1; i >= 0; i--) Room.Equip(Arsenal.NumberKeyOrder[i]);
        T.Check(Room.Swing.loadout.Count(w => w.gameObject.activeSelf) == 1 && Room.Swing.Current == Room.Hand("baseball_bat"), "exactly one weapon is in your hands, the bat after the last key");
        Room.Equip("bowling_ball");
        T.Check(Room.Swing.loadout.Count(w => w.gameObject.activeSelf) == 0, "and a thrown weapon puts the swung one away");
    }

    [Test]
    static void G02_Desktop_GrabAWeaponFromTheRack()
    {
        Room.Build();
        int sledge = Array.FindIndex(Room.Arsenal.weapons, w => w.id == "sledgehammer_01");
        WeaponPickup sledgeHook = Sim.FindAll<WeaponPickup>().Single(p => p.weaponIndex == sledge);
        Room.StandAndAim(sledgeHook.transform.position, 1.5f, Vector3.forward); // the rack is on the south wall now
        FakeInput.Press(Keyboard.current.eKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.eKey);
        Sim.Run(0.2f);
        T.Check(Room.Arsenal.CurrentIndex == sledge && Room.Swing.Current == Room.Hand("sledgehammer_01"), "looking at the sledgehammer on the rack and pressing E takes it");

        Room.StandAndAim(sledgeHook.transform.position, 3.5f, Vector3.forward);
        WeaponPickup batHook = Sim.FindAll<WeaponPickup>().Single(p => p.weaponIndex == 0);
        Room.AimAt(batHook.transform.position);
        FakeInput.Press(Keyboard.current.eKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.eKey);
        Sim.Run(0.2f);
        T.Check(Room.Arsenal.CurrentIndex == sledge, "from across the room the rack is out of reach");
    }

    [Test]
    static void G03_Phone_ThumbsWalkLookAndSwing()
    {
        Room.Build(mobile: true);
        SwingButton button = Sim.FindAll<SwingButton>().Single();
        T.Check(button.gameObject.activeSelf, "the swing button is shown on a phone");
        T.Check(Cursor.lockState == CursorLockMode.None, "and the cursor is never captured");

        // left thumb: a stick that starts where the thumb lands
        Vector3 start = Room.Player.transform.position;
        FakeInput.Touch(1, TouchPhase.Began, new Vector2(300f, 300f), Vector2.zero);
        Sim.Step();
        for (int i = 0; i < 60; i++)
        {
            FakeInput.Touch(1, TouchPhase.Moved, new Vector2(300f, 600f), Vector2.zero);
            Sim.Step();
        }
        FakeInput.Touch(1, TouchPhase.Ended, new Vector2(300f, 600f), Vector2.zero);
        Sim.Step();
        T.Near(Room.Player.transform.position.z - start.z, 2.75f, 0.15f, "pushing the left thumb fully up for a second walks 2.75 m forward");

        // right thumb: drag to look
        float yaw = Yaw;
        FakeInput.Touch(2, TouchPhase.Began, new Vector2(1500f, 500f), Vector2.zero);
        Sim.Step();
        FakeInput.Touch(2, TouchPhase.Moved, new Vector2(1600f, 500f), new Vector2(100f, 0f));
        Sim.Step();
        T.Near(Turned(yaw), 18f, 0.1f, "dragging the right thumb 100 pixels turns 18 degrees");
        FakeInput.Touch(2, TouchPhase.Ended, new Vector2(1600f, 500f), Vector2.zero);
        Sim.Step();

        // a touch that starts on a button is the button's, not a look gesture
        EventSystem.s_uiAreas.Add(new Rect(1590f, 90f, 240f, 240f));
        yaw = Yaw;
        FakeInput.Touch(3, TouchPhase.Began, new Vector2(1700f, 200f), Vector2.zero);
        Sim.Step();
        FakeInput.Touch(3, TouchPhase.Moved, new Vector2(1800f, 200f), new Vector2(100f, 0f));
        Sim.Step();
        T.Near(Turned(yaw), 0f, 0.01f, "a thumb that lands on the swing button doesn't turn the view by itself");
        FakeInput.Touch(3, TouchPhase.Ended, new Vector2(1800f, 200f), Vector2.zero);
        Sim.Step();

        // the swing button: hold to wind up, drag to keep aiming, let go to swing
        var pointer = new PointerEventData(EventSystem.current);
        button.OnInitializePotentialDrag(pointer);
        T.Check(!pointer.useDragThreshold, "dragging on the button responds from the first pixel");
        button.OnPointerDown(pointer);
        Sim.Run(1f);
        T.Near(Room.Swing.Charge01, 1f, 0.001f, "holding the button winds up fully");
        yaw = Yaw;
        pointer.delta = new Vector2(50f, 0f);
        button.OnDrag(pointer);
        Sim.Step();
        T.Near(Turned(yaw), 9f, 0.1f, "dragging while holding the button keeps turning the view");
        button.OnPointerUp(pointer);
        Sim.Step();
        T.Check(Room.Swing.IsBusy && Room.Swing.Current.IsStriking, "letting go swings");
        Sim.Run(1.5f);
        T.Check(!Room.Swing.IsBusy, "and the weapon comes back to rest");
    }

    [Test]
    static void G04_Phone_TapTheRackToTakeAWeapon()
    {
        Room.Build(mobile: true);
        int wrench = Array.FindIndex(Room.Arsenal.weapons, w => w.id == "pipe_wrench");
        WeaponPickup pipeHook = Sim.FindAll<WeaponPickup>().Single(p => p.weaponIndex == wrench);
        // face the rack (no mouse on a phone: turn with the right thumb)
        Room.Player.transform.position = new Vector3(pipeHook.transform.position.x, 0f, pipeHook.transform.position.z + 1.5f); // north of the south-wall rack, looking south
        Sim.Step();
        FakeInput.Touch(2, TouchPhase.Began, new Vector2(1500f, 500f), Vector2.zero);
        Sim.Step();
        FakeInput.Touch(2, TouchPhase.Moved, new Vector2(2500f, 500f), new Vector2(1000f, 0f)); // 180 degrees to the right
        Sim.Step();
        FakeInput.Touch(2, TouchPhase.Ended, new Vector2(2500f, 500f), Vector2.zero);
        Sim.Step();
        T.Near(Mathf.Repeat(Room.Player.transform.eulerAngles.y, 360f), 180f, 0.5f, "now facing the rack");

        // a quick tap at the middle of the right half... is not on the rack; tap where the hook is on screen: straight ahead
        Vector2 centre = new Vector2(Screen.width * 0.5f + 1f, Screen.height * 0.5f - 60f);
        FakeInput.Touch(5, TouchPhase.Began, centre, Vector2.zero);
        Sim.Step();
        FakeInput.Touch(5, TouchPhase.Ended, centre, Vector2.zero);
        Sim.Step();
        Sim.Run(0.2f);
        T.Check(Room.Arsenal.CurrentIndex == wrench && Room.Swing.Current == Room.Hand("pipe_wrench"), "a quick tap on the pipe wrench on the rack takes it");
    }

    [Test]
    static void G05_WalkingIntoThings_ShovesThemLikeAPersonWould()
    {
        Room.Build();
        var player = Room.Player.GetComponent<CharacterController>();
        Breakable bottle = Room.Get("Wine Bottle");
        var bottleBody = bottle.GetComponent<Rigidbody>();
        FakePhysics.SendControllerHit(player, bottle.GetComponentInChildren<Collider>(), Room.CenterOf(bottle), Vector3.forward);
        Sim.SimulateStep(); // PhysX applies the shove in the next simulation step
        T.Near(bottleBody.linearVelocity.z, Room.Controller.walkSpeed, 0.01f, "a light bottle is pushed along at walking speed");
        FakePhysics.SendControllerHit(player, bottle.GetComponentInChildren<Collider>(), Room.CenterOf(bottle), Vector3.forward);
        Sim.SimulateStep();
        T.Near(bottleBody.linearVelocity.z, Room.Controller.walkSpeed, 0.01f, "never faster, however long you lean on it");
        T.Check(Unharmed(bottle), "and pushing doesn't damage it");

        Breakable toilet = Room.Get("Marble Bust"); // the heaviest thing a person could try to shove
        var toiletBody = toilet.GetComponent<Rigidbody>();
        FakePhysics.SendControllerHit(player, toilet.GetComponentInChildren<Collider>(), Room.CenterOf(toilet), Vector3.forward);
        Sim.SimulateStep();
        T.Near(toiletBody.linearVelocity.z, Room.Controller.pushForce * Time.deltaTime / toiletBody.mass, 0.01f, "a heavy marble bust barely budges (limited to a person's shove)");

        // furniture is leaned on for as long as you walk into it: it must creep, never gather enough speed to smash on a wall
        Breakable table = Sim.FindAll<Breakable>().First(b => b.itemId == "fruit_table");
        var tableBody = table.GetComponent<Rigidbody>();
        for (int i = 0; i < 60; i++)
        {
            FakePhysics.SendControllerHit(player, table.GetComponentInChildren<Collider>(), Room.CenterOf(table), Vector3.forward);
            Sim.SimulateStep();
        }
        T.Check(tableBody.linearVelocity.z < 0.3f, $"a {tableBody.mass:F0} kg table only creeps when you keep walking into it ({tableBody.linearVelocity.z:F2} m/s)");

        Breakable crate = Room.Get("Pine Crate");
        FakePhysics.SendControllerHit(player, crate.GetComponentInChildren<Collider>(), Room.TopOf(crate), Vector3.down);
        T.Near(crate.GetComponent<Rigidbody>().linearVelocity.magnitude, 0f, 1e-4f, "standing on something doesn't push it");

        Breakable mirror = Room.Get("Ornate Mirror");
        FakePhysics.SendControllerHit(player, mirror.GetComponentInChildren<Collider>(), Room.CenterOf(mirror), Vector3.left);
        T.Check(!mirror.IsBroken, "walking into the bolted mirror does nothing");
    }

    [Test]
    static void G06_SwingsAre25PercentQuicker_AndHitNoHarder()
    {
        Room.Build();
        T.Near(SwingController.SwingSpeed, 1.25f, 1e-4f, "every swing and recovery plays 25% faster");
        MeleeWeapon bat = Room.Swing.Current;
        float old = Mathf.Lerp(Room.Swing.slowestSwing, Room.Swing.fastestSwing, 1f) * bat.SwingTimeScale;
        Room.Swing.BeginCharge();
        Sim.Run(Room.Swing.fullChargeTime * bat.SwingTimeScale + 0.1f);
        Room.Swing.Release();
        float time = 0f;
        while (Room.Swing.IsBusy && time < 2f) { Sim.Step(); time += Time.deltaTime; }
        float whole = old + Room.Swing.recoverTime * bat.SwingTimeScale;
        T.Check(time < whole / 1.25f + 3f * Time.deltaTime, $"a full swing and recovery takes {time:F3} s, down from {whole:F3} s");
    }
}
