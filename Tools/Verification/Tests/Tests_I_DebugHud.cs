using System;
using System.Linq;
using System.Text.RegularExpressions;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The on-screen debug read-out: frame rate, live debris against its budget, busy sound voices.</summary>
static class I_DebugHud
{
    /// <summary>What the HUD draws this frame (null if it draws nothing).</summary>
    static string Draw(DebugHud hud)
    {
        GUI.s_labels.Clear();
        Messages.SendAll(hud.gameObject, "OnGUI");
        return GUI.s_labels.Count == 0 ? null : string.Join(" | ", GUI.s_labels);
    }

    static void Tap(UnityEngine.InputSystem.Controls.KeyControl key)
    {
        FakeInput.Press(key);
        Sim.Step();
        FakeInput.Release(key);
        Sim.Step();
    }

    [Test]
    static void I02_OnAPhone_UnitysConsoleAndDebugMenuAreOff()
    {
        Sim.Mobile = true;
        UnityEngine.Debug.developerConsoleEnabled = true;
        UnityEngine.Rendering.DebugManager.instance.enableRuntimeUI = true;
        QuietDevBuild.Apply();
        T.Check(!UnityEngine.Debug.developerConsoleEnabled, "no console over the menu");
        T.Check(!UnityEngine.Rendering.DebugManager.instance.enableRuntimeUI, "no second touch set-up");
        Sim.Mobile = false;
    }

    [Test]
    static void I01_DebugHud_ShowsFrameRateDebrisAndVoices_F1TogglesIt()
    {
        Room.Build();
        DebugHud hud = Sim.FindAll<DebugHud>().Single();
        Sim.Run(0.5f);
        DebrisManager debris = DebrisManager.Instance;
        ImpactAudio audio = ImpactAudio.Instance;
        string text = Draw(hud);
        T.Check(text != null && text.StartsWith("60 fps"), $"at a steady 60 fps it reads 60 fps ({text})");
        T.Check(text.Contains($"debris 0/{debris.AwakeBodies} (0 settled)"), $"no debris yet ({text})");
        T.Check(text.Contains($"voices 0/{audio.voices}"), $"no sounds playing ({text})");

        Breakable bottle = Room.Get("Wine Bottle");
        bottle.Break(new ImpactInfo { point = Room.CenterOf(bottle), normal = Vector3.back, damageImpulse = 10f, source = ImpactSource.Script });
        Sim.Run(0.3f);
        text = Draw(hud);
        Match shown = Regex.Match(text, @"debris (\d+)/(\d+)");
        T.Check(shown.Success && int.Parse(shown.Groups[1].Value) == debris.LiveCount && debris.LiveCount > 0,
            $"after a bottle breaks it counts the live pieces ({text}; manager says {debris.LiveCount})");

        Sim.Run(3f, 1f / 30f); // a slow patch
        text = Draw(hud);
        T.Check(text.StartsWith("30 fps"), $"it follows the frame rate down ({text})");

        Tap(Keyboard.current.f1Key);
        T.Check(!hud.visible && Draw(hud) == null, "F1 hides it");
        Tap(Keyboard.current.f1Key);
        T.Check(hud.visible && Draw(hud) != null, "F1 again shows it");
        Draw(hud);
        float box = Screen.width * 0.5f - HudConsole.Width * 0.5f / HudMesh.UnitsPerPixel;
        T.Check(GUI.s_lastRect.xMax <= box, $"the readout reaches x {GUI.s_lastRect.xMax:F0}, the damage box starts at {box:F0}");
        T.Note($"reads \"{Draw(hud)}\"");
    }
}
