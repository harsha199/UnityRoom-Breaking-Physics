// Performance on phones: no first-hit hitches, no work the screen never shows.
using System;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

static class AO_Perf
{
    [Test]
    static void AO01_EverySound_IsLoadedWithItsScene_NotOnItsFirstPlay()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../Assets/_Project"));
        string[] lazy = Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("AudioImporter:") && File.ReadAllText(f).Contains("preloadAudioData: 0"))
            // The calm loops fade in slowly, one at a time: loaded in the background when chosen, so eight of nine cost no memory.
            .Where(f => !(Path.GetFileName(Path.GetDirectoryName(f)) == "Calm" && File.ReadAllText(f).Contains("loadInBackground: 1"))).ToArray();
        T.Check(lazy.Length == 0, $"{lazy.Length} sounds load on their first play (a hitch at the first smash), e.g. {lazy.FirstOrDefault()}");
    }

    static UniversalAdditionalCameraData ViewData() => Room.Cam.GetUniversalAdditionalCameraData();

    static void UseUrp()
    {
        if (GraphicsSettings.currentRenderPipeline == null)
            GraphicsSettings.defaultRenderPipeline = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
    }

    [Test]
    static void AO02_TheCameraSmoothsEdgesOnce_MsaaOrSmaa_NeverBoth()
    {
        Room.Build();
        UseUrp();
        ViewData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        GraphicsApplier.Apply(GraphicsLevel.High, 60);
        Sim.Run(0.1f);
        T.Check(ViewData().antialiasing == AntialiasingMode.None, "with MSAA 4x the SMAA passes are off (" + ViewData().antialiasing + ")");
        GraphicsApplier.Apply(GraphicsLevel.Medium, 60);
        Sim.Run(0.1f);
        T.Check(ViewData().antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing, "without MSAA the camera's own SMAA is back (" + ViewData().antialiasing + ")");
    }

    [Test]
    static void AO03_TheScreenIsCopied_OnlyWhileSomethingOnTheVisorBendsIt()
    {
        Room.Build();
        UseUrp();
        Sim.Run(0.1f);
        T.Check(!ViewData().requiresColorTexture, "a clean visor needs no copy of the screen");
        Visor visor = Visor.Main;
        visor.Strike(VisorHits.RuleFor(RealMaterial.Glass, out _), new Vector2(Screen.width * 0.2f, Screen.height * 0.2f));
        Sim.Step();
        T.Check(visor.ActiveCount > 0, "something is on the visor");
        T.Check(ViewData().requiresColorTexture == visor.Refracting, "the copy is made while it bends the view");
        Sim.Run(8f);
        T.Check(visor.ActiveCount == 0 && !ViewData().requiresColorTexture, "and stops once the visor is clean");
    }

    static Fragment Cube(string name, float size)
    {
        var go = new GameObject(name);
        go.AddComponent<BoxCollider>().size = Vector3.one * size;
        Fragment f = go.AddComponent<Fragment>();
        f.Init();
        return f;
    }

    static float LandingSize(PieceGroup g)
        => (float)typeof(PieceGroup).GetMethod("LandingSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(g, null);

    [Test]
    static void AO04_APooledBody_SoundsTheSizeOfWhatItCarriesNow()
    {
        Sim.Reset();
        var go = new GameObject("Group");
        go.AddComponent<Rigidbody>();
        PieceGroup g = go.AddComponent<PieceGroup>();
        g.Init();
        g.AddPiece(Cube("big", 0.4f));
        T.Near(LandingSize(g), 0.4f, 0.01f, "the first pieces' size");
        g.Release();
        go.SetActive(true);
        g.AddPiece(Cube("small", 0.03f));
        T.Near(LandingSize(g), 0.03f, 0.005f, "the next pieces' size, not the last ones'");
    }

    [Test]
    static void AO05_AHitch_NeverAsksForASpiralOfPhysicsSteps()
    {
        Sim.Reset();
        LevelBudgets.Current = GraphicsLevel.Ultra;
        WorldPhysicsSettings.Apply();
        float steps = Time.maximumDeltaTime / Time.fixedDeltaTime;
        LevelBudgets.Current = GraphicsLevel.High;
        T.Check(steps <= 6.5f, $"at most about 6 physics steps after a long frame at 120 Hz (got {steps:F0})");
    }

    [Test]
    static void AO06_EffectsAreMadeWithTheLevel_NotAtTheFirstSmash()
    {
        Room.Build();
        FxPool pool = FxPool.Instance;
        BreakableMaterialProfile[] profiles = Sim.FindAll<Breakable>().Select(b => b.profile).Where(p => p != null).Distinct().ToArray();
        ParticleSystem[] effects = profiles.SelectMany(p => new[] { p.hitEffect, p.breakEffect, p.smallDebrisEffect, p.cutEffect })
            .Where(e => e != null).Distinct().ToArray();
        T.Check(effects.Length > 0, "the room has effects");
        int before = Sim.FindAll<ParticleSystem>().Count;
        foreach (ParticleSystem effect in effects)
            for (int i = 0; i < FxPool.Prewarmed; i++) FxPool.Play(effect, Vector3.up, Quaternion.identity);
        int made = Sim.FindAll<ParticleSystem>().Count - before;
        T.Check(made == 0, $"playing every effect instantiates nothing ({made} made)");
    }

    [Test]
    static void AO07_ReleaseBuildsOnPhones_DrawNoDebugReadout()
    {
        Sim.Reset();
        Sim.Mobile = true;
        Sim.DebugBuild = false;
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        var go = new GameObject("Hud");
        DebugHud hud = go.AddComponent<DebugHud>();
        Sim.Step();
        T.Check(!hud.enabled, "the readout (and its per-frame IMGUI garbage) is off in a release build");
    }

    [Test]
    static void AO08_HitFlashLights_ExistBeforeTheFirstHit()
    {
        Sim.Reset();
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        ImpactFlash flash = new GameObject("Flash").AddComponent<ImpactFlash>();
        Sim.Step();
        int lights = flash.GetComponentsInChildren<Light>(true).Length;
        T.Check(lights == flash.maxLights, $"the pooled lights are made at start ({lights} of {flash.maxLights})");
    }
}
