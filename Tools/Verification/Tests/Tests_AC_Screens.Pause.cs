using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The pause menu, the settings screen, Reset room and the left-handed touch layout (Part 3a, Task 4.2).</summary>
static partial class AC_Screens
{
    static PauseMenu Pause => Sim.FindAll<PauseMenu>().Single();

    static void TimeIsOne(string what)
    {
        T.Check(Time.timeScale == 1f, $"{what}: time is back to exactly 1 (it is {Time.timeScale:R})");
        T.Check(Time.fixedDeltaTime == TimeControl.BaseFixedDeltaTime, $"{what}: the physics step is the base step");
    }

    [Test]
    static void AC09_Pause_FreezesTime_AndResumeRestoresTheSlowestOtherHolder()
    {
        Room.Build();
        Sim.Step();
        PauseMenu pause = Pause;
        T.Check(!pause.IsOpen, "closed to begin with");
        Tap(Keyboard.current.escapeKey);
        T.Check(pause.IsOpen && Time.timeScale == 0f, "Esc opens the pause menu and stops time (" + Time.timeScale + ")");
        T.Check(Cursor.lockState != CursorLockMode.Locked && Cursor.visible, "the cursor is free");
        Tap(Keyboard.current.escapeKey);
        T.Check(!pause.IsOpen, "Esc again resumes");
        TimeIsOne("after resuming");
        T.Check(Cursor.lockState == CursorLockMode.Locked, "the cursor is captured again");

        // a hit-stop in progress: resuming leaves the hit-stop to finish, then time is exactly 1
        TimeControl.HitStop(0.5f);
        Sim.Step(1f / 60f);
        pause.Open();
        Sim.Step();
        pause.Resume();
        T.Check(Time.timeScale == 0f, "resumed into a hit-stop: still held at 0 by the hit-stop");
        Sim.Run(0.7f, 1f / 60f);
        TimeIsOne("the hit-stop is over");

        // the weapon menu, from the pause menu's Weapons button
        pause.Open();
        pause.OpenWeapons();
        T.Check(!pause.IsOpen && Menu.IsOpen, "Weapons closes the pause menu and opens the weapon menu");
        T.Check(Mathf.Abs(Time.timeScale - 0.1f) < 1e-4f, "time is the weapon menu's tenth, not 0 (" + Time.timeScale + ")");
        Menu.Close();
        TimeIsOne("after the weapon menu");

        // Esc closes the weapon menu and does not also open the pause menu
        Menu.Open();
        Sim.Step();
        Tap(Keyboard.current.escapeKey);
        T.Check(!Menu.IsOpen && !pause.IsOpen, "Esc in the weapon menu only closes it");
        Sim.Run(0.1f, 1f / 60f);
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    [Test]
    static void AC10_EveryScreen_IsReachableAndLeavableWithKeyboardAlone()
    {
        Room.Build();
        Sim.Step();
        PauseMenu pause = Pause;
        Tap(Keyboard.current.escapeKey);
        T.Check(pause.IsOpen && pause.focus.IsReachableByKeyboard(), "every pause button can be reached by keys");
        T.Check(pause.FocusedButton == pause.resume, "Resume is focused first (the safe choice)");
        Tap(Keyboard.current.downArrowKey);
        T.Check(pause.FocusedButton == pause.weapons, "Down: Weapons");
        Tap(Keyboard.current.downArrowKey);
        T.Check(pause.FocusedButton == pause.reset, "Down: Reset room");

        // Reset room asks first, and Esc says no
        var bill = new List<string>();
        void OnReset() => bill.Add("reset");
        BillTracker.ResetRequested += OnReset;
        Tap(Keyboard.current.enterKey);
        T.Check(pause.Page == PausePage.ConfirmReset && pause.focus.IsReachableByKeyboard() && bill.Count == 0, "Enter asks for confirmation and resets nothing yet");
        T.Check(pause.FocusedButton == pause.confirmNo, "the focus starts on No");
        Tap(Keyboard.current.escapeKey);
        T.Check(pause.Page == PausePage.Main && bill.Count == 0 && pause.IsOpen, "Esc declines: back to the pause menu, nothing reset");
        Tap(Keyboard.current.enterKey);
        Tap(Keyboard.current.leftArrowKey);
        T.Check(pause.FocusedButton == pause.confirmYes, "Left reaches Yes");
        Tap(Keyboard.current.enterKey);
        T.Check(pause.Page == PausePage.Main && bill.Count == 1, "Yes resets the room (once) and returns");
        BillTracker.ResetRequested -= OnReset;

        T.Check(pause.FocusedButton == pause.resume, "after the reset the focus is back on Resume");
        for (int i = 0; i < 3; i++) Tap(Keyboard.current.downArrowKey);
        T.Check(pause.FocusedButton == pause.settings, "three Downs: Settings");
        Tap(Keyboard.current.enterKey);
        SettingsScreen settings = pause.settingsScreen;
        T.Check(pause.Page == PausePage.Settings && settings.focus.IsReachableByKeyboard(), "Enter opens Settings, all of it reachable");
        foreach (SettingsTab tab in System.Enum.GetValues(typeof(SettingsTab)))
        {
            settings.Show(tab);
            Sim.Step();
            T.Check(settings.ActiveTab == tab && settings.focus.IsReachableByKeyboard(), tab + ": every tab button and row control can be reached by keys");
        }
        settings.Show(SettingsTab.Graphics);
        Sim.Step();
        T.Check(settings.FocusedTab == SettingsTab.Graphics, "focus starts on the Graphics tab button");
        Tap(Keyboard.current.downArrowKey);
        Tap(Keyboard.current.enterKey);
        T.Check(settings.ActiveTab == SettingsTab.Sound, "Down and Enter switch to Sound");
        Tap(Keyboard.current.rightArrowKey);
        T.Check(settings.FocusedRow != null && settings.FocusedRow.tab == SettingsTab.Sound, "Right goes from the tab into one of its rows (" + settings.FocusedRow?.id + ")");
        Tap(Keyboard.current.escapeKey);
        T.Check(pause.Page == PausePage.Main && pause.IsOpen && pause.FocusedButton == pause.settings, "Esc leaves Settings for the pause menu, on the Settings button");
        Tap(Keyboard.current.escapeKey);
        T.Check(!pause.IsOpen, "Esc leaves the pause menu");
        TimeIsOne("after leaving");
    }

    [Test]
    static void AC11_ResetRoom_PutsEveryItemBack_AndTheBillToZero()
    {
        Room.Build();
        Sim.Step();
        List<Breakable> all = Sim.FindAll<Breakable>().Where(b => b.gameObject.activeInHierarchy).ToList();
        var start = all.ToDictionary(b => b, b => b.transform.position);
        T.Check(all.Count > 20, "the room has things to smash (" + all.Count + ")");
        int broken = 0;
        foreach (Breakable b in all.Where(b => b.profile != null).Take(8))
        {
            b.Break(new ImpactInfo { point = Room.CenterOf(b), normal = Vector3.back, damageImpulse = 40f, source = ImpactSource.Script });
            Sim.Step();
            broken++;
        }
        Sim.Run(0.5f);
        T.Check(all.Count(b => b.IsBroken) >= 4, "several things are broken (" + all.Count(b => b.IsBroken) + " of " + broken + " tried)");
        SoftCloth cloth = Sim.FindAll<SoftCloth>().First(c => c.Sim != null && c.cuttable);
        int linksBefore = Enumerable.Range(0, cloth.Sim.LinkCount).Count(l => cloth.Sim.Links[l].alive);
        var cutLinks = new List<int>();
        Bounds cb = cloth.WorldRestBounds();
        ClothCut.Cut(cloth.Sim, new Vector3(cb.min.x - 0.1f, cb.center.y, cb.center.z - 0.2f), new Vector3(cb.max.x + 0.1f, cb.center.y, cb.center.z - 0.2f),
            new Vector3(cb.min.x - 0.1f, cb.center.y, cb.center.z + 0.2f), new Vector3(cb.max.x + 0.1f, cb.center.y, cb.center.z + 0.2f), cutLinks);
        T.Check(cutLinks.Count > 0, "a cloth is cut (" + cutLinks.Count + " links)");
        int resets = 0;
        void OnReset() => resets++;
        BillTracker.ResetRequested += OnReset;
        Room.Player.transform.position += Vector3.zero;

        RoomReset.Run();
        Sim.Run(0.6f);
        BillTracker.ResetRequested -= OnReset;
        T.Check(resets == 1, "the bill is told to clear, once");
        T.Check(all.All(b => !b.IsBroken && b.gameObject.activeSelf), "every item is whole and active again");
        T.Check(all.All(b => (b.transform.position - start[b]).magnitude < 0.01f), "and back within 1 cm of where it started");
        T.Check(Enumerable.Range(0, cloth.Sim.LinkCount).Count(l => cloth.Sim.Links[l].alive) == linksBefore, "the cut cloth is whole again");
        T.Check(DebrisManager.Instance == null || DebrisManager.Instance.LiveCount == 0, "no debris left");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    // ---------------------------------------------------------------- settings rows

    static SettingsScreen OpenSettings()
    {
        Room.Build();
        Sim.Step();
        PauseMenu pause = Pause;
        pause.Open();
        pause.ShowSettings();
        Sim.Step();
        return pause.settingsScreen;
    }

    [Test]
    static void AC12_SettingsLabels_FitAtThreeAspectRatios_WithTheLongestText()
    {
        SettingsScreen screen = OpenSettings();
        foreach (var (w, h, side, vert) in new[] { (1920f, 1080f, 0f, 0f), (2340f, 1080f, 130f, 40f), (1440f, 1080f, 0f, 20f) })
        {
            float scale = Mathf.Sqrt(w / 1920f * (h / 1080f));
            T.Check((w - 2f * side) / scale >= WeaponPicker.DesignWidth && (h - vert) / scale >= WeaponPicker.DesignHeight, $"the {w}x{h} screen holds the design box");
        }
        T.Check(screen.rows.Count == 23, /* 4.2.1: + Brightness; then + Calm sound; then + View */ "every tab's rows are built (" + screen.rows.Count + ")");
        foreach (SettingsRow row in screen.rows)
        {
            var labelBox = ((RectTransform)row.label.transform).sizeDelta;
            T.Check(row.label.fontSize >= 20 && UiLabel.Measure(row.label.text, row.label.font, row.label.fontSize) <= labelBox.x, $"{row.id}: the label '{row.label.text}' fits its box ({labelBox.x})");
            if (row.valueLabel == null) continue;
            var valueBox = ((RectTransform)row.valueLabel.transform).sizeDelta;
            foreach (string value in row.AllValueTexts().SelectMany(v => v.Split('\n')))
                T.Check(UiLabel.Measure(value, row.valueLabel.font, row.valueLabel.fontSize) <= valueBox.x, $"{row.id}: the value '{value}' fits its box ({valueBox.x})");
            T.Check(row.minus == null || Mathf.Min(((RectTransform)row.minus.transform).sizeDelta.x, ((RectTransform)row.minus.transform).sizeDelta.y) >= UiTheme.MinTouchTarget, $"{row.id}: the step buttons are big enough to tap");
        }
        foreach (UiButton tab in screen.tabButtons)
            T.Check(Mathf.Min(((RectTransform)tab.transform).sizeDelta.x, ((RectTransform)tab.transform).sizeDelta.y) >= UiTheme.MinTouchTarget, tab.name + " is big enough to tap");
    }

    [Test]
    static void AC19_EverySettingsRow_WritesTheSettingAtOnce_AndShowsIt()
    {
        SettingsScreen screen = OpenSettings();
        SettingsRow Row(string id) => screen.rows.Single(r => r.id == id);

        screen.Show(SettingsTab.Sound);
        SettingsRow master = Row("master");
        T.Check(master.valueLabel.text == "100%", "Master reads 100% (" + master.valueLabel.text + ")");
        master.Step(-1);
        T.Near(GameSettings.MasterVolume, 0.9f, 1e-4f, "a tap on - steps Master down a tenth");
        T.Check(master.valueLabel.text == "90%", "and the label follows: " + master.valueLabel.text);
        for (int i = 0; i < 20; i++) master.Step(-1);
        T.Check(GameSettings.MasterVolume == 0f && master.valueLabel.text == "0%", "stepping past the end stops at 0");
        master.Step(1);
        T.Near(GameSettings.MasterVolume, 0.1f, 1e-4f, "and + brings it back up");

        screen.Show(SettingsTab.Controls);
        SettingsRow invert = Row("invertY");
        T.Check(!GameSettings.InvertY && invert.valueLabel.text == "Off", "Invert Y starts Off");
        invert.Step(1);
        T.Check(GameSettings.InvertY && invert.valueLabel.text == "On", "a tap turns it On");
        Row("leftHanded").Step(1);
        T.Check(GameSettings.LeftHanded, "Left-handed writes the setting");
        SettingsRow look = Row("look");
        look.Step(1);
        T.Check(GameSettings.LookSensitivity > 1f && look.valueLabel.text.EndsWith("x"), "Look speed steps up and reads like 1.2x (" + look.valueLabel.text + ")");

        screen.Show(SettingsTab.Feel);
        T.Check(Row("haptics").valueLabel.text == "100%", "Vibration starts at 100%: " + Row("haptics").valueLabel.text);
        for (int i = 0; i < 12; i++) Row("haptics").Step(-1);
        T.Check(!FeelSettings.HapticsEnabled && Row("haptics").valueLabel.text == "Off", "Vibration steps down to Off: " + Row("haptics").valueLabel.text);
        Row("shake").Step(-1);
        T.Near(FeelSettings.ShakeScale, 0.9f, 1e-4f, "Screen shake steps down a tenth");
        FeelSettings.ResetToDefaults();

        screen.Show(SettingsTab.Game);
        Row("bill").Step(1);
        T.Check(!GameSettings.ShowBill, "Show damage bill toggles");
        Row("skin").Step(1);
        T.Check(GameSettings.SkinTone == 1, "Skin tone moves to the next");
        Row("skin").Step(-1);
        Row("skin").Step(-1);
        T.Check(GameSettings.SkinTone == 2, "and wraps round");

        // Graphics: Auto shows the picked level, and the level and frame rate rows only work when Auto is off
        screen.Show(SettingsTab.Graphics);
        SettingsRow auto = Row("auto"), level = Row("level"), cap = Row("framecap");
        T.Check(GameSettings.AutoLevel && auto.valueLabel.text == "Auto: " + GameSettings.Level, "the Auto row shows the picked level: " + auto.valueLabel.text);
        T.Check(!level.Interactable && cap.Interactable, "with Auto on, Level is greyed out and Frame rate is free");
        auto.Step(1);
        T.Check(!GameSettings.AutoLevel && level.Interactable && auto.valueLabel.text == "Manual", "turning Auto off frees Level (" + auto.valueLabel.text + ")");
        level.Step(1); // High -> Ultra
        T.Check(GameSettings.Level == GraphicsLevel.Ultra && LevelBudgets.Current == GraphicsLevel.Ultra, "choosing a level applies it at once");
        level.Step(1);
        T.Check(GameSettings.Level == GraphicsLevel.Low && level.valueLabel.text == "Low", "the choice wraps round to Low and reads so");
        cap.Step(1);
        T.Check(GameSettings.FrameCap == 120 && Application.targetFrameRate == 120, "frame rate 60 -> 120 applies at once (" + Application.targetFrameRate + ")");
        screen.Show(SettingsTab.Game);
        Row("defaults").Step(1);
        T.Check(GameSettings.Level == GraphicsLevel.High && GameSettings.AutoLevel && GameSettings.MasterVolume == 1f && !GameSettings.InvertY, "Restore defaults puts the settings back");
    }

    // ---------------------------------------------------------------- left-handed touch

    static float CentreX(string name)
    {
        var r = (RectTransform)Sim.Find(name).transform;
        return (r.anchorMin.x - 0.5f) * 1920f + r.anchoredPosition.x + (0.5f - r.pivot.x) * r.sizeDelta.x;
    }

    static float HalfWidth(string name) => ((RectTransform)Sim.Find(name).transform).sizeDelta.x * 0.5f;

    [Test]
    static void AC18_TheLeftHandedSetting_MirrorsTheTouchControls()
    {
        Room.Build(mobile: true);
        Sim.Step();
        string[] names = { "Swing Button", "Drop Button", "Weapons Button", "Pause Button" };
        T.Check(CentreX("Swing Button") > 0f && CentreX("Weapons Button") > 0f && CentreX("Move Stick") < 0f && CentreX("Pause Button") > 0f, "right-handed: the stick on the left, the buttons on the right");
        float[] before = names.Select(CentreX).ToArray();
        GameSettings.LeftHanded = true;
        Sim.Step();
        T.Check(CentreX("Swing Button") < 0f && CentreX("Drop Button") < 0f && CentreX("Weapons Button") < 0f && CentreX("Move Stick") > 0f && CentreX("Pause Button") < 0f, "left-handed: everything swaps sides");
        for (int i = 0; i < names.Length; i++)
        {
            T.Near(CentreX(names[i]), -before[i], 0.5f, names[i] + " is the exact mirror image");
            T.Check(Mathf.Abs(CentreX(names[i])) + HalfWidth(names[i]) <= 960f, names[i] + " stays on the screen");
        }
        // the walking thumb swaps too: right half walks, left half looks
        Vector3 start = Room.Player.transform.position;
        FakeInput.Touch(1, UnityEngine.InputSystem.TouchPhase.Began, new Vector2(1500f, 300f), Vector2.zero);
        Sim.Step();
        for (int i = 0; i < 60; i++)
        {
            FakeInput.Touch(1, UnityEngine.InputSystem.TouchPhase.Moved, new Vector2(1500f, 600f), Vector2.zero);
            Sim.Step();
        }
        FakeInput.Touch(1, UnityEngine.InputSystem.TouchPhase.Ended, new Vector2(1500f, 600f), Vector2.zero);
        Sim.Step();
        T.Check(Room.Player.transform.position.z - start.z > 1.5f, "left-handed: pushing the right thumb up walks forward (" + (Room.Player.transform.position.z - start.z) + ")");
        GameSettings.LeftHanded = false;
        Sim.Step();
        T.Near(CentreX("Swing Button"), before[0], 0.5f, "switching back restores the layout");
    }
}
