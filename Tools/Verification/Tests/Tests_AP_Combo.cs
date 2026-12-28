using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

// The HUD's two new rules, checked on their own: the break streak and the Overdrive meter.
static class AP_Combo
{
    static ComboTracker Breaks(int n)
    {
        var c = new ComboTracker();
        for (int i = 0; i < n; i++) c.Register();
        return c;
    }

    [Test]
    static void AP01_ABreakWithinTheWindowContinuesTheStreak_AndALaterOneStartsAgain()
    {
        var c = Breaks(1);
        c.Tick(1.49f); c.Register();
        T.Check(c.Count == 2, $"count {c.Count} after a second break at 1.49 s");
        c.Tick(1.51f);
        T.Check(c.Count == 0, $"count {c.Count} after 1.51 s of nothing");
        c.Register();
        T.Check(c.Count == 1, $"count {c.Count}: a fresh streak");
    }

    [Test]
    static void AP02_TheMultiplierStepsUpAsTheStreakGrows()
    {
        int[] counts = { 1, 2, 3, 4, 5, 7, 8, 11, 12, 15, 16, 40 };
        float[] want = { 1, 1, 1.5f, 1.5f, 2, 2, 3, 3, 4, 4, 5, 5 };
        for (int i = 0; i < counts.Length; i++)
            T.Check(Breaks(counts[i]).Multiplier == want[i], $"x{Breaks(counts[i]).Multiplier} at {counts[i]}, not x{want[i]}");
    }

    [Test]
    static void AP03_ResetEndsTheStreak()
    {
        var c = Breaks(5);
        c.Reset();
        T.Check(c.Count == 0 && c.Multiplier == 1f && c.Window01 == 0f, "reset left something behind");
    }

    static OverdriveMeter Full()
    {
        var m = new OverdriveMeter();
        for (int i = 0; i < 100; i++) m.AddHit();
        return m;
    }

    [Test]
    static void AP04_HitsAndBreaksFillTheMeter_AndItCannotStartEarly()
    {
        var m = new OverdriveMeter();
        m.AddHit();
        T.Check(System.Math.Abs(m.Charge01 - 0.03f) < 1e-4f, $"a hit gave {m.Charge01}");
        m.AddBreak(6000f, 1f);
        T.Check(System.Math.Abs(m.Charge01 - 0.08f) < 1e-4f, $"a dear break is capped at 5%: {m.Charge01}");
        m.AddBreak(0f, 2f);
        T.Check(System.Math.Abs(m.Charge01 - 0.144f) < 1e-4f, $"the streak multiplies the gain: {m.Charge01}");
        T.Check(!m.TryStart() && !m.Active, "started before it was full");
    }

    [Test]
    static void AP05_AFullMeterRunsForEightSeconds_GainsNothingMeanwhile_AndEndsEmpty()
    {
        var m = Full();
        T.Check(m.Ready && m.Charge01 == 1f && m.TryStart() && m.Active && !m.Ready, "did not start when full");
        m.Tick(4f); m.AddHit(); m.AddBreak(500f, 5f);
        T.Check(System.Math.Abs(m.Charge01 - 0.5f) < 1e-4f, $"half drained, nothing gained: {m.Charge01}");
        m.Tick(3.9f);
        T.Check(m.Active, "ended early");
        m.Tick(0.2f);
        T.Check(!m.Active && m.Charge01 == 0f, "did not end empty");
        m.AddHit();
        T.Check(m.Charge01 > 0f, "does not charge again");
    }

    [Test]
    static void AP06_InTheRoom_BreaksBuildTheStreakAndCharge_OverdriveDoublesHits_AndResetClears()
    {
        Room.Build();
        StreakRunner run = Sim.FindAll<StreakRunner>().Single();
        var blow = new ImpactInfo { point = Vector3.zero, normal = Vector3.up, damageImpulse = 900f, peakFactor = 1f, source = ImpactSource.Tool };
        foreach (Breakable b in Sim.FindAll<Breakable>().Where(x => x.itemId == "wine_glass" && !x.IsBroken).Take(3)) b.Break(blow);
        T.Check(run.Combo.Count == 3 && run.Combo.Multiplier == 1.5f, $"streak {run.Combo.Count} x{run.Combo.Multiplier} after three glasses");
        T.Check(run.Overdrive.Charge01 > 0.09f, $"charge {run.Overdrive.Charge01} after three breaks");
        T.Check(!run.StartOverdrive() && MeleeWeapon.HitScale == 1f, "started early");
        for (int i = 0; i < 100; i++) run.Overdrive.AddHit();
        T.Check(run.StartOverdrive() && MeleeWeapon.HitScale == 2f, "hits are not doubled");
        Sim.Run(8.5f, 1f / 60f);
        T.Check(!run.Overdrive.Active && MeleeWeapon.HitScale == 1f && run.Combo.Count == 0, "did not wind down");
        BillTracker.RequestReset();
        T.Check(run.Combo.Count == 0 && run.Overdrive.Charge01 == 0f, "reset left something behind");
    }

    [Test]
    static void AP07_OneSwingThroughManyShards_CountsAsOneHit()
    {
        Room.Build();
        StreakRunner run = Sim.FindAll<StreakRunner>().Single();
        for (int i = 0; i < 100; i++) run.CountHit();
        T.Check(System.Math.Abs(run.Overdrive.Charge01 - 0.03f) < 1e-4f, $"a burst of touches gave {run.Overdrive.Charge01}");
        Sim.Run(0.3f, 1f / 60f);
        run.CountHit();
        T.Check(System.Math.Abs(run.Overdrive.Charge01 - 0.06f) < 1e-4f, $"the next swing gave {run.Overdrive.Charge01}");
    }

    static int Verts(HudMesh mesh) => mesh.Populate(new UnityEngine.UI.VertexHelper()).currentVertCount;

    [Test]
    static void AP08_TheHud_ShowsStreakNumberAndButton_WithoutLeavingTheScreen()
    {
        Room.Build();
        var run = Sim.FindAll<StreakRunner>().Single();
        var combat = Sim.FindAll<HudCombat>().Single();
        var fx = Sim.FindAll<HudFx>().Single();
        var button = Sim.FindAll<HudOverdriveButton>().Single();
        T.Check(combat.atlas != null && combat.swingButton != null && combat.rank != null, "the HUD is not wired");
        int idle = Verts(combat);
        T.Check(idle == 4 && Verts(fx) == 0 && Verts(button) == 0, $"idle: {idle} crosshair, {Verts(fx)} effect and {Verts(button)} button vertices");
        foreach (Breakable b in Sim.FindAll<Breakable>().Where(x => x.itemId == "wine_glass").Take(3))
            b.Break(new ImpactInfo { point = Room.Cam.transform.position + Room.Cam.transform.forward * 2f, normal = Vector3.up, damageImpulse = 900f, peakFactor = 1f, source = ImpactSource.Tool });
        Sim.Step();
        T.Check(combat.rank.text == "CRACKED" && Verts(combat) > idle + 20, $"streak of three: '{combat.rank.text}', {Verts(combat)} vertices");
        T.Check(Verts(fx) > 0 && Verts(fx) <= 4000, $"money pop-ups: {Verts(fx)} vertices");
        for (int i = 0; i < 100; i++) run.Overdrive.AddHit();
        Sim.Step();
        T.Check(button.Shown && button.raycastTarget && Verts(button) == 8, "the Overdrive button did not appear");
        T.Check(button.Press() && run.Overdrive.Active, "pressing it did nothing");
        Sim.Step();
        T.Check(!button.Shown && !button.raycastTarget, "the button stayed");
        Sim.Run(10f, 1f / 30f);
        T.Check(Verts(combat) == 4 && Verts(fx) == 0, "something was left on screen");
    }

    [Test]
    static void AP09_TheHud_CanBeDrawn_AndTheTutorialSitsBelowIt()
    {
        Room.Build();
        var parts = Sim.FindAll<HudMesh>().ToList();
        T.Check(parts.Count == 5, "HUD drawings: " + parts.Count);
        foreach (HudMesh part in parts)
            T.Check(part.GetComponent<CanvasRenderer>() != null, part.name + " has no CanvasRenderer, so Unity never draws it");
        var hint = Sim.FindAll<TutorialRunner>().Single().hintRoot.GetComponent<RectTransform>();
        // wide screens are shorter than 1080 units, so only a distance from the top edge holds
        T.Check(hint.anchorMin.y == 1f && hint.anchorMax.y == 1f, "the tutorial hint is not pinned to the top edge");
        float top = -(hint.anchoredPosition.y + hint.sizeDelta.y * 0.5f);
        T.Check(top >= 210f, "the tutorial hint starts " + top + " from the top, over the HUD plate (206 tall)");
    }

    [Test]
    static void AP10_TheMoneyPopUp_NamesWhatBroke()
    {
        Room.Build();
        var fx = Sim.FindAll<HudFx>().Single();
        T.Check(fx.names.Length == 8 && fx.names.All(n => n.text == ""), "eight empty name labels to start with");
        Breakable glass = Sim.FindAll<Breakable>().First(x => x.itemId == "wine_glass");
        glass.Break(new ImpactInfo { point = Room.Cam.transform.position + Room.Cam.transform.forward * 2f, normal = Vector3.up, damageImpulse = 900f, peakFactor = 1f, source = ImpactSource.Tool });
        Sim.Step();
        T.Check(fx.names.Count(n => n.text == "WINE GLASS") == 1, "the name is not shown: " + string.Join("|", fx.names.Select(n => n.text)));
        Sim.Run(1.2f, 1f / 30f);
        T.Check(fx.names.All(n => n.text == ""), "the name stayed on screen");
        T.Check(HudFx.NameFor("suv_door_front_r") == "SUV DOOR FRONT" && HudFx.NameFor("painted_wooden_chair_01") == "PAINTED WOODEN CHAIR" && HudFx.NameFor("wine_bottle_a") == "WINE BOTTLE" && HudFx.NameFor("") == "", "ids read as names");
    }
}
