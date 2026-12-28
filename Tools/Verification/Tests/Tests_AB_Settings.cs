using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Saved settings and graphics levels (Part 3a, Milestone 2).</summary>
static class AB_Settings
{
    const string P = SettingsStore.Prefix;

    static void Fresh()
    {
        Sim.Reset();
        FakeProject.Reset();
        SettingsStore.Load();
    }

    static void ExpectDefaults(string when)
    {
        T.Check(GameSettings.Level == GraphicsLevel.High && GameSettings.AutoLevel, when + ": High, with Auto on");
        T.Check(GameSettings.FrameCap == 60, when + ": 60 fps");
        T.Near(GameSettings.MasterVolume, 1f, 1e-6f, when + ": master 1");
        T.Near(GameSettings.EffectsVolume, 1f, 1e-6f, when + ": effects 1");
        T.Near(GameSettings.AmbienceVolume, 0.3f, 1e-6f, when + ": ambience 0.3");
        T.Near(GameSettings.InterfaceVolume, 0.8f, 1e-6f, when + ": interface 0.8");
        T.Near(GameSettings.LookSensitivity, 1f, 1e-6f, when + ": sensitivity 1");
        T.Check(!GameSettings.InvertY && !GameSettings.LeftHanded && GameSettings.ShowBill && !GameSettings.TutorialDone && GameSettings.SkinTone == 0, when + ": the switches");
    }

    [Test]
    static void AB01_Settings_RoundTrip_ThroughPlayerPrefs()
    {
        Fresh();
        ExpectDefaults("fresh");
        int changes = 0;
        GameSettings.Changed += () => changes++;
        GameSettings.Level = GraphicsLevel.Ultra;
        GameSettings.AutoLevel = false;
        GameSettings.FrameCap = 120;
        GameSettings.MasterVolume = 0.5f;
        GameSettings.EffectsVolume = 0.25f;
        GameSettings.AmbienceVolume = 0.1f;
        GameSettings.InterfaceVolume = 0.9f;
        GameSettings.LookSensitivity = 2.5f;
        GameSettings.InvertY = true;
        GameSettings.LeftHanded = true;
        GameSettings.ShowBill = false;
        GameSettings.TutorialDone = true;
        GameSettings.SkinTone = 2;
        T.Check(changes == 13, "each setter raises Changed once (" + changes + ")");
        GameSettings.LookSensitivity = 2.5f; // the same value again
        T.Check(changes == 13, "setting the same value again raises nothing");
        SettingsStore.Load(); // a new launch: memory is replaced by what was saved
        T.Check(GameSettings.Level == GraphicsLevel.Ultra && !GameSettings.AutoLevel && GameSettings.FrameCap == 120, "level, auto and frame cap survive");
        T.Near(GameSettings.MasterVolume, 0.5f, 1e-6f, "master survives");
        T.Near(GameSettings.EffectsVolume, 0.25f, 1e-6f, "effects survives");
        T.Near(GameSettings.AmbienceVolume, 0.1f, 1e-6f, "ambience survives");
        T.Near(GameSettings.InterfaceVolume, 0.9f, 1e-6f, "interface survives");
        T.Near(GameSettings.LookSensitivity, 2.5f, 1e-6f, "sensitivity survives");
        T.Check(GameSettings.InvertY && GameSettings.LeftHanded && !GameSettings.ShowBill && GameSettings.TutorialDone && GameSettings.SkinTone == 2, "the switches survive");
        SettingsStore.ResetToDefaults();
        ExpectDefaults("after reset");
        SettingsStore.Load();
        ExpectDefaults("after reset and a new launch");
    }

    [Test]
    static void AB02_ACorruptOrMissingSave_GivesDefaults_NeverThrows()
    {
        Fresh();
        PlayerPrefs.SetFloat(P + "MasterVolume", float.NaN);
        PlayerPrefs.SetFloat(P + "EffectsVolume", -5f);
        PlayerPrefs.SetFloat(P + "AmbienceVolume", 99f);
        PlayerPrefs.SetFloat(P + "InterfaceVolume", float.PositiveInfinity);
        PlayerPrefs.SetFloat(P + "LookSensitivity", 0f);
        PlayerPrefs.SetInt(P + "Level", 17);
        PlayerPrefs.SetInt(P + "FrameCap", 45);
        PlayerPrefs.SetInt(P + "SkinTone", 9);
        PlayerPrefs.SetInt(P + "Version", 999);
        try { SettingsStore.Load(); }
        catch (Exception e) { T.Check(false, "loading a corrupt save threw " + e.GetType().Name); }
        T.Near(GameSettings.MasterVolume, 1f, 1e-6f, "NaN master gives the default");
        T.Near(GameSettings.EffectsVolume, 0f, 1e-6f, "a negative volume is clamped to 0");
        T.Near(GameSettings.AmbienceVolume, 1f, 1e-6f, "99 is clamped to 1");
        T.Near(GameSettings.InterfaceVolume, 0.8f, 1e-6f, "infinity gives the default");
        T.Near(GameSettings.LookSensitivity, 0.2f, 1e-6f, "sensitivity 0 is clamped to the minimum 0.2");
        T.Check(GameSettings.Level == GraphicsLevel.High, "level 17 gives the default");
        T.Check(GameSettings.FrameCap == 30, "45 fps snaps to 30");
        T.Check(GameSettings.SkinTone == 2, "skin tone 9 is clamped to 2");
        // setters clamp too
        GameSettings.MasterVolume = float.NaN;
        T.Near(GameSettings.MasterVolume, 1f, 1e-6f, "a NaN setter value is ignored");
        GameSettings.LookSensitivity = 50f;
        T.Near(GameSettings.LookSensitivity, 3f, 1e-6f, "sensitivity is capped at 3");
        GameSettings.FrameCap = 61;
        T.Check(GameSettings.FrameCap == 60, "61 snaps to 60");
        // nothing saved at all
        Fresh();
        ExpectDefaults("a missing save");
    }

    [Test]
    static void AB03_AVersionZeroSave_IsUpgraded_KeepingTheFeelSwitches()
    {
        Sim.Reset();
        FakeProject.Reset();
        FeelSettings.Reload();
        FeelSettings.ShakeScale = 0.3f;
        FeelSettings.HapticsEnabled = false;
        FeelSettings.VisorEffectsEnabled = false;
        // 4.1 left only the feel keys: no settings version and none of the new keys
        T.Check(!PlayerPrefs.HasKey(P + "Version"), "a 4.1 save has no settings version");
        SettingsStore.Load();
        ExpectDefaults("a 4.1 save");
        T.Near(FeelSettings.ShakeScale, 0.3f, 1e-6f, "the shake choice is kept");
        T.Check(!FeelSettings.HapticsEnabled && !FeelSettings.VisorEffectsEnabled, "the haptics and visor choices are kept");
        T.Check(PlayerPrefs.GetInt(P + "Version", 0) == SettingsStore.Version, "the upgrade stamps the version");
        GameSettings.ShowBill = false;
        SettingsStore.Load();
        T.Check(!GameSettings.ShowBill, "a stamped save is not upgraded (and reset) again");
    }

    static float PlayerYaw => Room.Player.transform.eulerAngles.y;

    [Test]
    static void AB04_Volumes_AreClamped_AndTheLookSensitivityReachesThePlayer()
    {
        Fresh();
        GameSettings.MasterVolume = 3f;
        T.Near(GameSettings.MasterVolume, 1f, 1e-6f, "master is capped at 1");
        GameSettings.EffectsVolume = -1f;
        T.Near(GameSettings.EffectsVolume, 0f, 1e-6f, "effects is floored at 0");

        Room.Build();
        float yaw = PlayerYaw;
        FakeInput.MouseDelta(new Vector2(100f, 0f)); Sim.Step();
        float turned = Mathf.DeltaAngle(yaw, PlayerYaw);
        T.Near(turned, 12f, 0.1f, "at sensitivity 1, 100 pixels turn 12 degrees (as in 4.1)");
        GameSettings.LookSensitivity = 2f;
        yaw = PlayerYaw;
        FakeInput.MouseDelta(new Vector2(100f, 0f)); Sim.Step();
        T.Near(Mathf.DeltaAngle(yaw, PlayerYaw), 24f, 0.1f, "at sensitivity 2 the same movement turns twice as far");
        GameSettings.LookSensitivity = 1f;

        float PitchDown() => Mathf.Asin(-Room.Cam.transform.forward.y) * Mathf.Rad2Deg;
        float p0 = PitchDown();
        FakeInput.MouseDelta(new Vector2(0f, -50f)); Sim.Step();
        float normalDelta = PitchDown() - p0;
        T.Check(normalDelta > 5f, "pulling the mouse towards you looks down by default (" + normalDelta + ")");
        GameSettings.InvertY = true;
        p0 = PitchDown();
        FakeInput.MouseDelta(new Vector2(0f, -50f)); Sim.Step();
        T.Near(PitchDown() - p0, -normalDelta, 0.2f, "Invert Y reverses the vertical look");
        // the phone's drag uses the same setting
        GameSettings.InvertY = false;
        GameSettings.LookSensitivity = 3f;
        yaw = PlayerYaw;
        Room.Player.GetComponent<PlayerController>().AddLook(new Vector2(100f, 0f)); Sim.Step();
        float fast = Mathf.DeltaAngle(yaw, PlayerYaw);
        GameSettings.LookSensitivity = 1f;
        yaw = PlayerYaw;
        Room.Player.GetComponent<PlayerController>().AddLook(new Vector2(100f, 0f)); Sim.Step();
        T.Near(fast, 3f * Mathf.DeltaAngle(yaw, PlayerYaw), 0.2f, "the touch drag follows the sensitivity setting too");
    }
}
