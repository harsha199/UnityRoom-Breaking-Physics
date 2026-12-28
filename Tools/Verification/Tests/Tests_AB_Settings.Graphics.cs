using System;
using System.Collections.Generic;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Graphics levels, Auto and the frame watch (Part 3a, Task 2.2).</summary>
static class AB_Graphics
{
    static UniversalRenderPipelineAsset Urp()
    {
        Sim.Reset();
        FakeProject.Reset();
        SettingsStore.Load();
        var asset = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
        GraphicsSettings.defaultRenderPipeline = asset;
        return asset;
    }

    [Test]
    static void AB05_EachLevel_AppliesItsRow()
    {
        UniversalRenderPipelineAsset urp = Urp();
        var expected = new[]
        {
            (level: GraphicsLevel.Low, scale: 0.7f, shadow: 8f, cascades: 1, msaa: 1, step: 1f / 50f, cap: 30, ao: false),
            (level: GraphicsLevel.Medium, scale: 0.85f, shadow: 12f, cascades: 1, msaa: 1, step: 1f / 60f, cap: 60, ao: false),
            (level: GraphicsLevel.High, scale: 1f, shadow: 18f, cascades: 2, msaa: 4 /* 4.3 */, step: 1f / 90f, cap: 60, ao: true),
            (level: GraphicsLevel.Ultra, scale: 1f, shadow: 25f, cascades: 4, msaa: 4, step: 1f / 120f, cap: 60, ao: true),
        };
        foreach (var e in expected)
        {
            LevelRow row = GraphicsApplier.Rows(e.level);
            T.Near(row.renderScale, e.scale, 1e-6f, e.level + ": row render scale");
            T.Near(row.shadowDistance, e.shadow, 1e-6f, e.level + ": row shadow distance");
            T.Check(row.shadowCascades == e.cascades && row.msaa == e.msaa && row.defaultFrameCap == e.cap && row.ambientOcclusion == e.ao, e.level + ": the rest of the row");
            GraphicsApplier.Apply(e.level, e.cap);
            T.Check(LevelBudgets.Current == e.level, e.level + ": LevelBudgets follows");
            T.Near(urp.renderScale, e.scale, 1e-6f, e.level + ": the URP render scale");
            T.Check(urp.msaaSampleCount == e.msaa, e.level + ": the URP MSAA");
            T.Near(QualitySettings.shadowDistance, e.shadow, 1e-6f, e.level + ": shadow distance");
            T.Check(QualitySettings.shadowCascades == e.cascades, e.level + ": cascades");
            T.Near(Time.fixedDeltaTime, e.step, 1e-6f, e.level + ": the physics step");
            T.Check(Application.targetFrameRate == e.cap, e.level + ": the frame rate " + Application.targetFrameRate);
        }
        GraphicsApplier.Apply(GraphicsLevel.Medium, 120);
        T.Check(Application.targetFrameRate == 120, "a 120 fps choice is applied as it is");
        GraphicsApplier.Apply((GraphicsLevel)42, 77);
        T.Check(LevelBudgets.Current == GraphicsLevel.High && Application.targetFrameRate == 60, "a bad level and frame cap fall back to High and 60");
        GraphicsSettings.defaultRenderPipeline = null;
        try { GraphicsApplier.Apply(GraphicsLevel.Low, 30); }
        catch (Exception ex) { T.Check(false, "applying without URP threw " + ex.GetType().Name); }
        T.Near(QualitySettings.shadowDistance, 8f, 1e-6f, "without a URP asset the rest still applies");
    }

    [Test]
    static void AB06_Auto_PicksTheLevelForSampleDevices()
    {
        var devices = new[]
        {
            (name: "iPhone 8 (2 GB, 2 cores)", mem: 2048, gpu: 0, cores: 2, gen: "iPhone8", want: GraphicsLevel.Low),
            (name: "iPhone 11 (4 GB)", mem: 3864, gpu: 0, cores: 6, gen: "iPhone11", want: GraphicsLevel.Medium),
            (name: "iPhone 13 (4 GB)", mem: 4096, gpu: 0, cores: 6, gen: "iPhone13", want: GraphicsLevel.Medium),
            (name: "iPhone 14 (6 GB)", mem: 5800, gpu: 0, cores: 6, gen: "iPhone14", want: GraphicsLevel.High),
            (name: "iPhone 15 Pro (8 GB)", mem: 7600, gpu: 0, cores: 6, gen: "iPhone15Pro", want: GraphicsLevel.High),
            (name: "iPad Pro (16 GB)", mem: 15000, gpu: 0, cores: 8, gen: "iPadPro11Inch4Gen", want: GraphicsLevel.Ultra),
            (name: "A flagship Android (12 GB)", mem: 11000, gpu: 0, cores: 8, gen: "Android", want: GraphicsLevel.High),
            (name: "A gaming PC (32 GB, 8 GB card)", mem: 32000, gpu: 8192, cores: 12, gen: "", want: GraphicsLevel.Ultra),
            (name: "A dual-core desktop (8 GB)", mem: 8000, gpu: 4096, cores: 2, gen: "", want: GraphicsLevel.High),
            (name: "An old laptop (1 GB card)", mem: 12000, gpu: 1024, cores: 8, gen: "", want: GraphicsLevel.Medium),
        };
        foreach (var d in devices)
            T.Check(AutoLevel.Pick(d.mem, d.gpu, d.cores, d.gen) == d.want, d.name + " should get " + d.want + " but gets " + AutoLevel.Pick(d.mem, d.gpu, d.cores, d.gen));
        T.Check(AutoLevel.Pick(0, 0, 0, null) == GraphicsLevel.Low, "a device that reports nothing gets Low, not a crash");
        T.Check(AutoLevel.Pick(-5, -5, -5, "") == GraphicsLevel.Low, "negative numbers get Low");

        // the first launch applies the pick and saves it; a later launch keeps what was saved
        Sim.Reset();
        FakeProject.Reset();
        GraphicsSettings.defaultRenderPipeline = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
        Sim.Mobile = true; Sim.SystemMemoryMB = 7600; Sim.ProcessorCount = 6; Sim.DeviceModel = "iPhone15Pro";
        SettingsStore.Load();
        GraphicsApplier.ApplySaved(AutoLevel.DeviceClass());
        T.Check(GameSettings.Level == GraphicsLevel.High && LevelBudgets.Current == GraphicsLevel.High, "first launch with Auto on: picked and applied (" + GameSettings.Level + ")");
        Sim.SystemMemoryMB = 2048;
        SettingsStore.Load();
        GraphicsApplier.ApplySaved(AutoLevel.DeviceClass());
        T.Check(GameSettings.Level == GraphicsLevel.High, "the second launch keeps the saved level (" + GameSettings.Level + ")");
    }

    static AutoWatch NewWatch()
    {
        AutoWatch.ResetSession();
        var go = new GameObject("Watch");
        return go.AddComponent<AutoWatch>();
    }

    [Test]
    static void AB07_Auto_StepsDownOnce_AfterTenSecondsOfMissedFrames_NeverUp_AndAManualChoiceTurnsItOff()
    {
        Urp();
        GameSettings.AutoLevel = true;
        GameSettings.Level = GraphicsLevel.High;
        GraphicsApplier.Apply(GraphicsLevel.High, 60);
        AutoWatch watch = NewWatch();
        for (int i = 0; i < 9 * 25; i++) watch.Feed(0.04f, 1f / 60f); // 9 s of 25 fps against a 60 fps target
        T.Check(GameSettings.Level == GraphicsLevel.High, "nine seconds of misses is not enough");
        for (int i = 0; i < 2 * 25; i++) watch.Feed(0.04f, 1f / 60f);
        T.Check(GameSettings.Level == GraphicsLevel.Medium && LevelBudgets.Current == GraphicsLevel.Medium, "after ten seconds it steps down one level (" + GameSettings.Level + ")");
        T.Check(GameSettings.AutoLevel, "Auto stays on after stepping down");
        for (int i = 0; i < 60 * 25; i++) watch.Feed(0.04f, 1f / 60f);
        T.Check(GameSettings.Level == GraphicsLevel.Medium, "it steps down at most once a session");
        for (int i = 0; i < 60 * 60; i++) watch.Feed(1f / 120f, 1f / 60f);
        T.Check(GameSettings.Level == GraphicsLevel.Medium, "good frames never step it back up");

        // single hitches never add up
        GameSettings.Level = GraphicsLevel.High;
        watch = NewWatch();
        for (int s = 0; s < 120; s++)
        {
            for (int i = 0; i < 59; i++) watch.Feed(1f / 60f, 1f / 60f);
            watch.Feed(0.05f, 1f / 60f);
        }
        T.Check(GameSettings.Level == GraphicsLevel.High, "one slow frame a second for two minutes does not step down");
        for (int i = 0; i < 20; i++) watch.Feed(1.5f, 1f / 60f); // a scene-load hitch
        T.Check(GameSettings.Level == GraphicsLevel.High, "load hitches are ignored");

        // a manual choice turns Auto off
        GameSettings.AutoLevel = false;
        watch = NewWatch();
        for (int i = 0; i < 30 * 25; i++) watch.Feed(0.04f, 1f / 60f);
        T.Check(GameSettings.Level == GraphicsLevel.High, "with Auto off the watch changes nothing");

        // Low has nowhere lower to go
        GameSettings.AutoLevel = true;
        GameSettings.Level = GraphicsLevel.Low;
        watch = NewWatch();
        for (int i = 0; i < 30 * 25; i++) watch.Feed(0.04f, 1f / 60f);
        T.Check(GameSettings.Level == GraphicsLevel.Low, "Low stays Low");

        // the live path: frames really slow, a 60 fps cap
        Sim.EnterPlayMode(typeof(Breakable).Assembly); // components only run in play mode (and the game's launch code runs: set the level after it)
        GameSettings.Level = GraphicsLevel.Ultra;
        GraphicsApplier.Apply(GraphicsLevel.Ultra, 60);
        NewWatch();
        for (int i = 0; i < 12 * 20; i++) Sim.Step(0.05f);
        T.Check(GameSettings.Level == GraphicsLevel.High, "frames at 20 fps against a 60 fps cap step Ultra down to High through Update (" + GameSettings.Level + ")");
    }
}
