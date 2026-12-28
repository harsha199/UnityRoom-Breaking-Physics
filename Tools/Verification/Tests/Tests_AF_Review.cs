using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The fixes from the final review of 4.2 (each was written failing first).</summary>
static class AF_Review
{
    static void Tap(UnityEngine.InputSystem.Controls.KeyControl key)
    {
        FakeInput.Press(key);
        Sim.Step();
        FakeInput.Release(key);
        Sim.Step();
    }

    [Test]
    static void AF01_TheFocusRing_NeverReadsTouch_WhenTheSceneNeverTurnedTouchOn()
    {
        Room.Build();
        while (UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.enabled) UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Disable(); // the home screen has no player to turn it on
        T.Check(!UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.enabled, "touch support is off");
        Sim.FindAll<PauseMenu>().Single().Open(); // a screen with a live focus ring
        Sim.Step();
        Sim.Step();
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AF03_TabInThePauseMenu_DoesNotOpenTheWeaponMenuOnTopOfIt()
    {
        Room.Build();
        Sim.Step();
        PauseMenu pause = Sim.FindAll<PauseMenu>().Single();
        WeaponMenu menu = Sim.FindAll<WeaponMenu>().Single();
        pause.Open();
        Sim.Step();
        Tap(Keyboard.current.tabKey);
        T.Check(pause.IsOpen && !menu.IsOpen, "the pause menu stays alone");
        pause.Resume();
        Tap(Keyboard.current.tabKey);
        T.Check(menu.IsOpen, "and Tab still opens the weapon menu afterwards");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AF04_PausingMidWindUp_ThrowsNothingOnRelease_AndKeysDoNothingWhilePaused()
    {
        Room.Build();
        Room.StandAndAim(new Vector3(-2.2f, 1.2f, 1.5f), 1.8f, Vector3.right);
        Room.Arsenal.Equip("stones");
        Sim.Step();
        ThrowController tc = Sim.FindAll<ThrowController>().Single();
        int thrown = 0;
        tc.Thrown += (b, d) => thrown++;
        PauseMenu pause = Sim.FindAll<PauseMenu>().Single();
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        T.Check(tc.IsWindingUp, "winding up");
        pause.Open();
        Sim.Step();
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(thrown == 0 && !tc.IsWindingUp, "the release at the pause menu throws nothing and ends the wind-up");
        pause.Resume();
        Sim.Step();
        T.Check(thrown == 0, "and nothing flies on resume");
        pause.Open();
        Sim.Step();
        Tap(Keyboard.current.digit1Key);
        T.Check(Room.Arsenal.Current.id == "stones", "number keys do not change weapon while paused");
        pause.Resume();
        Sim.Step();
    }

    [Test]
    static void AF05_RestoreDefaults_TellsEveryListener()
    {
        Room.Build();
        int changed = 0;
        System.Action count = () => changed++;
        GameSettings.Changed += count;
        GameSettings.LeftHanded = true;
        int before = changed;
        SettingsStore.ResetToDefaults();
        GameSettings.Changed -= count;
        T.Check(changed > before && !GameSettings.LeftHanded, "Restore defaults raises Changed so the touch layout and the hands follow");
    }

    [Test]
    static void AF06_AutoQuality_JudgesFramesAgainstWhatTheScreenCanShow()
    {
        T.Near(AutoWatch.TargetSeconds(120, 60f), 1f / 60f, 1e-6f, "a 120 fps cap on a 60 Hz screen is judged at 60");
        T.Near(AutoWatch.TargetSeconds(30, 60f), 1f / 30f, 1e-6f, "a 30 fps cap is judged at 30");
        T.Near(AutoWatch.TargetSeconds(60, 0f), 1f / 60f, 1e-6f, "an unknown refresh rate is judged by the cap alone");
    }

    [Test]
    static void AF08_TouchTargets_AreAtLeast44Points_OnTheSmallestPhone()
    {
        // the canvas scales a 1920 x 1080 reference by min(width/1920, height/1080) blended 0.5: on an iPhone SE-class 1334 x 750 screen (2x)
        float scale = Mathf.Pow(1334f / 1920f, 0.5f) * Mathf.Pow(750f / 1080f, 0.5f);
        float points = UiTheme.MinTouchTarget * scale / 2f;
        T.Check(points >= 44f, "the least button is " + points.ToString("0.0") + " pt tall on a 1334 x 750 phone");
    }

    [Test]
    static void AF09_ACardsNameBox_HoldsItsLineOfText()
    {
        Room.Build();
        var cards = Sim.FindAll<WeaponCard>();
        T.Check(cards.Count == 18, "all the cards");
        foreach (WeaponCard card in cards)
        {
            UnityEngine.UI.Text name = card.nameLabel;
            float need = name.fontSize * 1.25f; // 4.3.1: one line that shrinks to fit (best fit), never wraps
            T.Check(((RectTransform)name.transform).sizeDelta.y >= need, card.def.displayName + ": the name box is " + ((RectTransform)name.transform).sizeDelta.y + " tall for font " + name.fontSize);
        }
    }

    [Test]
    static void AF11_WhileYouHoldSomething_TheWeaponAndThePictureInYourHandAreAway()
    {
        Room.Build();
        Room.StandAndAim(new Vector3(-2.2f, 1.2f, 1.5f), 1.8f, Vector3.right);
        Room.Arsenal.Equip("stones");
        Sim.Step();
        HeldView view = Sim.FindAll<HeldView>().Single();
        T.Check(view.Shown != null && view.Shown.activeInHierarchy, "a stone is in your hand");
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.transform.localScale = Vector3.one * 0.2f;
        go.transform.position = Room.Cam.transform.position + Room.Cam.transform.forward * 1.2f;
        go.AddComponent<Rigidbody>().mass = 1f;
        Sim.Step();
        var grabber = Sim.FindAll<Grabber>().Single();
        T.Check(grabber.TryGrab(new Ray(Room.Cam.transform.position, Room.Cam.transform.forward)), "picked up");
        Sim.Run(0.2f, 1f / 60f);
        T.Check(view.Shown == null || !view.Shown.activeInHierarchy, "the stone is not left floating beside the hands");
        Room.Arsenal.Equip("baseball_bat");
        Sim.Step();
        MeleeWeapon bat = Room.Arsenal.hands[Room.Arsenal.IndexOf("baseball_bat")];
        T.Check(bat.GetComponentsInChildren<Renderer>().All(r => !r.enabled || !r.gameObject.activeInHierarchy), "the bat is not drawn while you hold something else");
        grabber.Drop();
        Sim.Run(0.6f, 1f / 60f);
        T.Check(view.Shown == null, "after letting go the bat is back in the hands (nothing thrown to show)");
        T.Check(bat.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.gameObject.activeInHierarchy), "and drawn again");
    }
}
