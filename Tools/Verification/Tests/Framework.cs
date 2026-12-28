// Tiny test framework + helpers that "play" the kit's real test room inside the stand-in engine.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

[AttributeUsage(AttributeTargets.Method)]
sealed class TestAttribute : Attribute { }

sealed class CheckFailed : Exception { public CheckFailed(string message) : base(message) { } }

static class T
{
    public static readonly List<string> Notes = new List<string>();

    public static void Check(bool condition, string what)
    {
        if (!condition) throw new CheckFailed(what);
    }

    public static void Near(float actual, float expected, float tolerance, string what)
    {
        if (float.IsNaN(actual) || Math.Abs(actual - expected) > tolerance)
            throw new CheckFailed($"{what}: expected {expected:F3} +/- {tolerance:F3}, got {actual:F3}");
    }

    public static void Note(string text) => Notes.Add(text);

    public static object Get(object target, string field)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (f != null) return f.GetValue(target);
        }
        throw new MissingFieldException(target.GetType().Name, field);
    }

    public static object CallStatic(Type type, string method, params object[] args)
    {
        MethodInfo m = type.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (m == null) throw new MissingMethodException(type.Name, method);
        try { return m.Invoke(null, args); }
        catch (TargetInvocationException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
    }
}

/// <summary>Builds the kit's own test room with the kit's own editor tool, presses Play, and drives the player.</summary>
static class Room
{
    public static GameObject Player;
    public static PlayerController Controller;
    public static SwingController Swing;
    public static Arsenal Arsenal;
    public static Camera Cam;
    public static readonly List<MeleeHit> Hits = new List<MeleeHit>();
    public const float EyeHeight = 1.62f;

    /// <summary>PLAYER=1 in the environment gives every room the player's character, so any test can be run with her in it.</summary>
    static readonly bool s_alwaysHer = Environment.GetEnvironmentVariable("PLAYER") == "1";

    public static void Build(bool mobile = false, bool play = true, bool tutorial = false, bool character = false)
    {
        Sim.Reset();
        FakeProject.Reset();
        SettingsStore.Load(); // the game settings are static: a new room starts from what is saved (nothing)
        GameSettings.TutorialDone = !tutorial; // the tutorial puts its own props by the start point: only the tests that are about it ask for it
        Sim.Mobile = mobile;
        ContentStandIns.ImportAll(); // the room's things, as boxes in the right places (the fake has no FBX importer)
        WeaponModels.Import(); // the weapons are built from their real models, as the kit's builder finds them in the project
        HandModel.Import(); // your hands, as a skeleton of the spec's bones
        if (character || s_alwaysHer) PlayerModel.Import();
        RageRoom.EditorTools.TestRoomBuilder.CreateTestRoom();
        if (play) Play();
    }

    /// <summary>Press Play on whatever scene is loaded.</summary>
    public static void Play()
    {
        bool mobile = Sim.Mobile;
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        Player = Sim.Find("Player");
        Controller = Player.GetComponent<PlayerController>();
        Swing = Sim.FindAll<SwingController>().Single();
        Arsenal = Sim.FindAll<Arsenal>().Single();
        Cam = Controller.viewCamera; // your eyes; third person has a second camera
        Hits.Clear();
        foreach (MeleeWeapon weapon in Swing.loadout) weapon.Struck += hit => Hits.Add(hit);
        Sim.Step();          // Start()
        Sim.Run(0.6f);       // past the breakables' settle-in grace period
        if (!mobile) Cursor.lockState = CursorLockMode.Locked; // as if the player had clicked into the game
    }

    public static Breakable Get(string name, int index = 0)
    {
        List<Breakable> all = Sim.FindAll<Breakable>().Where(b => b.name == name).ToList();
        T.Check(all.Count > index, $"scene has a '{name}' #{index}");
        return all[index];
    }

    public static Vector3 Eye => Player.transform.position + Vector3.up * EyeHeight;

    /// <summary>Stand 'distance' metres (horizontally) from the target, on the side given by 'fromDirection', and look at it.</summary>
    public static void StandAndAim(Vector3 target, float distance, Vector3? fromDirection = null)
    {
        Vector3 from = (fromDirection ?? Vector3.back).normalized;
        Player.transform.position = new Vector3(target.x + from.x * distance, 0f, target.z + from.z * distance);
        Sim.Step();
        AimAt(target);
    }

    /// <summary>Turn the view onto a point using mouse movement, as a player would.</summary>
    public static void AimAt(Vector3 target)
    {
        Camera shown = PlayerView.Current != null ? PlayerView.Current.Shown : Cam;
        for (int i = 0; i < (shown == Cam ? 3 : 7); i++) // a couple of corrections, like a real hand
        {
            Vector3 want = (target - shown.transform.position).normalized;
            Vector3 have = shown.transform.forward;
            float yawWant = Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg, yawHave = Mathf.Atan2(have.x, have.z) * Mathf.Rad2Deg;
            float pitchWant = -Mathf.Asin(Mathf.Clamp(want.y, -1f, 1f)) * Mathf.Rad2Deg, pitchHave = -Mathf.Asin(Mathf.Clamp(have.y, -1f, 1f)) * Mathf.Rad2Deg;
            float yaw = Mathf.Repeat(yawWant - yawHave + 180f, 360f) - 180f;
            float pitch = pitchWant - pitchHave;
            FakeInput.MouseDelta(new Vector2(yaw / Controller.mouseSensitivity, -pitch / Controller.mouseSensitivity));
            Sim.Step();
        }
    }

    /// <summary>The swung weapon in the hands for an arsenal id ("baseball_bat", "sledgehammer_01"...).</summary>
    public static MeleeWeapon Hand(string id)
    {
        Arsenal arsenal = Arsenal != null ? Arsenal : Sim.FindAll<Arsenal>().Single(); // also in a room that isn't playing
        int index = Array.FindIndex(arsenal.weapons, w => w != null && w.id == id);
        T.Check(index >= 0, $"the arsenal has '{id}'");
        T.Check(index < arsenal.hands.Length && arsenal.hands[index] != null, $"'{id}' is a swung weapon");
        return arsenal.hands[index];
    }

    /// <summary>
    /// Take a weapon the way a player does: its number key if it has one, otherwise the mouse wheel until it is in hand.
    /// </summary>
    public static void Equip(string id)
    {
        int index = Array.FindIndex(Arsenal.weapons, w => w != null && w.id == id);
        T.Check(index >= 0, $"the arsenal has '{id}'");
        int key = Array.IndexOf(Arsenal.NumberKeyOrder, id);
        Keyboard keyboard = Keyboard.current;
        if (key >= 0)
        {
            var keys = new[] { keyboard.digit1Key, keyboard.digit2Key, keyboard.digit3Key, keyboard.digit4Key, keyboard.digit5Key,
                               keyboard.digit6Key, keyboard.digit7Key, keyboard.digit8Key, keyboard.digit9Key, keyboard.digit0Key };
            FakeInput.Press(keys[key]);
            Sim.Step();
            FakeInput.Release(keys[key]);
            Sim.Step();
        }
        else
        {
            for (int notch = 0; notch < Arsenal.weapons.Length && Arsenal.CurrentIndex != index; notch++)
            {
                FakeInput.MouseScroll(-1f); // wheel towards you: the next weapon
                Sim.Step();
                Sim.Step();
            }
        }
        Sim.Run(0.3f);
        T.Check(Arsenal.CurrentIndex == index, $"'{id}' is in hand (arsenal slot {Arsenal.CurrentIndex})");
        MeleeWeapon hand = index < Arsenal.hands.Length ? Arsenal.hands[index] : null;
        T.Check(Swing.Current == hand, $"the swing controller holds '{id}'");
    }

    /// <summary>Hold the mouse button for 'charge' seconds, release, and let the swing play out.</summary>
    public static void SwingOnce(float charge, float dt = 1f / 60f)
    {
        Hits.Clear();
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(dt);
        if (charge > 0f) Sim.Run(charge, dt);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step(dt);
        Sim.Run(1.6f, dt); // swing + recovery, also for the slow sledgehammer
        T.Check(!Swing.IsBusy, "swing finished and returned to idle");
    }

    public static bool WasHit(Breakable b) => Hits.Any(h => h.breakable == b);
    public static MeleeHit HitOn(Breakable b) => Hits.First(h => h.breakable == b);
    public static Vector3 TopOf(Component c) { Bounds b = c.GetComponentInChildren<Collider>().bounds; return b.center + Vector3.up * b.extents.y; }
    public static Vector3 CenterOf(Component c) => c.GetComponentInChildren<Collider>().bounds.center;
}

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--dump-room") { System.Console.WriteLine(RoomDump.Write(args[1])); return 0; } // look-dev, see RoomDump
        if (args.Length == 2 && args[0] == "--dump-wood") { System.Console.WriteLine(WoodDump.Write(args[1])); return 0; } // look-dev, see WoodDump
        if (args.Length == 2 && args[0] == "--dump-poses") { System.Console.WriteLine(PoseDump.Write(args[1])); return 0; } // look-dev, see PoseDump
        if (args.Length == 2 && args[0] == "--dump-swings") { System.Console.WriteLine(SwingDump.Write(args[1])); return 0; } // sound-dev, see SwingDump
        string filter = args.Length > 0 ? args[0] : null;
        var tests = typeof(Program).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
            .Where(m => filter == null || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                     || (filter.EndsWith(".") && (m.DeclaringType.Name + ".").StartsWith(filter, StringComparison.OrdinalIgnoreCase))) // "Q_Weapons." runs one group
            .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name).ToList();

        int passed = 0, failed = 0;
        foreach (MethodInfo test in tests)
        {
            T.Notes.Clear();
            LevelBudgets.Current = GraphicsLevel.High; // the graphics level is static: a test that changes it must not leak it into the next
            AutoWatch.ResetSession();
            MenuState.Clear();
            string result;
            try
            {
                test.Invoke(null, null);
                // Anything the kit logged as an error, or any engine warning about misuse, fails the test too.
                if (Sim.Errors.Count > 0) throw new CheckFailed("kit logged an error: " + Sim.Errors[0]);
                string misuse = Sim.Warnings.FirstOrDefault(w => w.Contains("not supported"));
                if (misuse != null) throw new CheckFailed("engine misuse warning: " + misuse);
                result = "PASS"; passed++;
            }
            catch (Exception e)
            {
                Exception inner = e is TargetInvocationException tie ? tie.InnerException : e;
                result = "FAIL  " + (inner is CheckFailed ? inner.Message : inner.ToString());
                failed++;
            }
            Console.WriteLine($"{result,-6} {test.DeclaringType.Name}.{test.Name}");
            if (result.Length > 6) Console.WriteLine("       " + result.Substring(6).Replace("\n", "\n       "));
            foreach (string note in T.Notes) Console.WriteLine("         . " + note);
        }
        if (System.IO.Directory.Exists(Application.persistentDataPath)) System.IO.Directory.Delete(Application.persistentDataPath, true); // the sound logs of this run
        Console.WriteLine($"\n{passed} passed, {failed} failed, {tests.Count} total");
        return failed == 0 ? 0 : 1;
    }
}
