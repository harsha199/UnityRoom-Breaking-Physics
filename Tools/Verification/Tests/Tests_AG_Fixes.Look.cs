using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>4.2.1: a brightness setting, a calmer grade, no haze card.</summary>
static partial class AG_Fixes
{
    [Test]
    static void AG05_Brightness_IsASavedSetting_ThatMovesTheExposure_OnTopOfTheGrade()
    {
        Room.Build();
        T.Near(GameSettings.Brightness, 0f, 1e-6f, "brightness starts at 0");
        GameSettings.Brightness = 3f;
        T.Near(GameSettings.Brightness, 1f, 1e-6f, "at most +1 stop");
        GameSettings.Brightness = -3f;
        T.Near(GameSettings.Brightness, -1f, 1e-6f, "at least -1 stop");
        GameSettings.Brightness = float.NaN;
        T.Near(GameSettings.Brightness, -1f, 1e-6f, "not a number: ignored");

        Volume grade = Sim.FindAll<Volume>().Single(v => v.sharedProfile == AssetDatabase.LoadAssetAtPath<VolumeProfile>(RoomLook.PostProcessingPath));
        T.Check(grade.sharedProfile.TryGet(out ColorAdjustments baseGrade), "the grade has an exposure");
        Volume over = Sim.FindAll<Volume>().Single(v => v != grade);
        T.Check(over.isGlobal && over.priority > grade.priority && over.sharedProfile != grade.sharedProfile, "a second, stronger volume made at run time (the grade's file is never touched)");
        T.Check(over.sharedProfile.TryGet(out ColorAdjustments mine) && mine.postExposure.overrideState, "it sets only the exposure");

        GameSettings.Brightness = 0.5f;
        T.Near(mine.postExposure.value, baseGrade.postExposure.value + 0.5f, 1e-5f, "exposure = the grade's + brightness");
        GameSettings.Brightness = -0.3f;
        T.Near(mine.postExposure.value, baseGrade.postExposure.value - 0.3f, 1e-5f, "and follows every change");

        SettingsStore.Load(); // a new launch
        T.Near(GameSettings.Brightness, -0.3f, 1e-5f, "saved");
        SettingsStore.ResetToDefaults();
        T.Near(GameSettings.Brightness, 0f, 1e-6f, "reset to defaults puts it back to 0");
    }

    [Test]
    static void AG06_TheGrade_IsCalmer_AndAnOld4_2Grade_IsRewritten_ButAnEditedOneIsKept()
    {
        VolumeProfile profile = RoomLook.PostProcessing();
        CheckCalm(profile, "a new grade");

        // The grade a 4.2 project already has: the old values, exactly.
        profile.TryGet(out Bloom bloom); profile.TryGet(out ColorAdjustments colour); profile.TryGet(out ChromaticAberration fringe);
        bloom.intensity.Override(1.4f); colour.postExposure.Override(0.35f); fringe.intensity.Override(0.06f);
        VolumeProfile again = RoomLook.PostProcessing();
        T.Check(again == profile && profile.components.Count == 7, "the same file, still 7 overrides");
        CheckCalm(profile, "an old 4.2 grade");

        colour.postExposure.Override(0.5f); // the owner's own change
        RoomLook.PostProcessing();
        T.Near(colour.postExposure.value, 0.5f, 1e-6f, "a grade someone edited is left alone");
    }

    static void CheckCalm(VolumeProfile profile, string which)
    {
        T.Check(profile.TryGet(out Bloom bloom) && bloom.threshold.value >= 1.2f - 1e-5f && bloom.intensity.value <= 0.7f, which + ": bloom only on real brights, and soft");
        T.Check(profile.TryGet(out ColorAdjustments c) && c.postExposure.value >= 0.8f && c.contrast.value <= 10f && c.saturation.value <= 8f, which + ": brighter, less contrast");
        T.Check(profile.TryGet(out Vignette v) && v.intensity.value <= 0.2f, which + ": a light vignette");
        T.Check(profile.TryGet(out FilmGrain g) && g.intensity.value <= 0.1f, which + ": barely any grain");
        T.Check(profile.TryGet(out ChromaticAberration f) && f.intensity.value == 0f, which + ": no colour fringing (it blurs text and edges)");
    }

    [Test]
    static void AG07_TheRoom_HasNoHazeCard_AndABrighterFill()
    {
        Room.Build(play: false);
        T.Check(!Sim.Find("Work Light (caged LED)").GetComponentsInChildren<MeshRenderer>(true).Any(r => r.name == "Light in the haze"),
            "no flat haze card under the work light (it showed as a see-through rectangle)");
        T.Check(RenderSettings.ambientLight.maxColorComponent >= 0.15f && RenderSettings.ambientLight.maxColorComponent <= 0.35f, // 4.3.1
            "a brighter fill, so the dark corners read");
    }
}
