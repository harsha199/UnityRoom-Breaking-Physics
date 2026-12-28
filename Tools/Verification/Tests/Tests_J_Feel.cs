using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// v3 hit feel: hit-stop, camera impulse, impact flash, haptics and slow motion. Timing is checked in real
/// (unscaled) time, because that is what the player feels; budgets, pooling, restoring state and the
/// accessibility switches are checked too.
/// </summary>
static class J_Feel
{
    sealed class Frame
    {
        public float realDelta, gameDelta, timeScale, fov;
        public Quaternion hand, shake;
        public bool swinging;
    }

    static Transform ShakeNode => Sim.Find("Camera Shake").transform;
    static Transform Hand => Room.Swing.transform;

    /// <summary>Room.SwingOnce, but writing down every frame (as the player would see it, after LateUpdate).</summary>
    static List<Frame> SwingAndWatch(float charge, float dt = 1f / 60f)
    {
        var frames = new List<Frame>();
        void Step()
        {
            Sim.Step(dt);
            frames.Add(new Frame
            {
                realDelta = Time.unscaledDeltaTime, gameDelta = Time.deltaTime, timeScale = Time.timeScale,
                fov = Room.Cam.fieldOfView, hand = Hand.localRotation, shake = ShakeNode.localRotation, swinging = Room.Swing.IsBusy,
            });
        }
        Room.Hits.Clear();
        FakeInput.Press(Mouse.current.leftButton);
        Step();
        for (int i = 0; i < Mathf.RoundToInt(charge / dt); i++) Step();
        FakeInput.Release(Mouse.current.leftButton);
        Step();
        for (float t = 0f; t < 1.6f || (Room.Swing.IsBusy && t < 5f); t += dt) Step();
        T.Check(!Room.Swing.IsBusy, "swing finished and returned to idle");
        return frames;
    }

    /// <summary>Real time spent with game time stopped.</summary>
    static float Frozen(List<Frame> frames) => frames.Where(f => f.gameDelta == 0f).Sum(f => f.realDelta);

    /// <summary>How many separate freezes there were.</summary>
    static int Freezes(List<Frame> frames)
    {
        int count = 0;
        for (int i = 0; i < frames.Count; i++)
            if (frames[i].gameDelta == 0f && (i == 0 || frames[i - 1].gameDelta > 0f)) count++;
        return count;
    }

    static MeleeHit Hit(float impulse, float resistance, bool broke = false, bool blocked = false, Breakable breakable = null)
        => new MeleeHit { impulse = impulse, resistance = resistance, broke = broke, blocked = blocked, breakable = breakable,
            point = new Vector3(0f, 1f, 0.6f), normal = Vector3.back };

    static ImpactFeel Director => Sim.FindAll<ImpactFeel>().Single();

    sealed class RecordingHaptics : IHapticsBackend
    {
        public readonly List<HapticPulse> Pulses = new List<HapticPulse>();
        public int Prepared;
        public void Prepare() => Prepared++;
        public void Play(in HapticPulse pulse) => Pulses.Add(pulse);
        public bool LowPower => false;
        public void Tick(float realDeltaTime) { }
        public void Stop() { }
    }

    // ------------------------------------------------------------------------------------------------ time

    [Test]
    static void J01_HitStop_FreezesGameTime_ForItsLengthInRealTime_ThenRestores()
    {
        Room.Build();
        float baseStep = Time.fixedDeltaTime;
        TimeControl.HitStop(0.05f);
        var frames = new List<(float real, float game)>();
        for (int i = 0; i < 12; i++) { Sim.Step(); frames.Add((Time.unscaledDeltaTime, Time.deltaTime)); }
        int frozen = frames.Count(f => f.game == 0f);
        T.Check(frames[0].game == 0f, "game time stops on the very next frame");
        T.Check(frozen == 3, $"0.05 s at 60 fps is 3 frozen frames (got {frozen})");
        T.Check(frames.Skip(frozen).All(f => f.game > 0f), "then game time runs again");
        T.Check(Time.timeScale == 1f && Time.fixedDeltaTime == baseStep, "time scale and physics step are back to normal");
        T.Check(frames.All(f => f.real > 0f), "real time never stops (audio, camera shake and flashes use it)");
    }

    [Test]
    static void J02_TimeControl_CombinesPauseHitStopAndSlowMotion()
    {
        Room.Build();
        float baseStep = Time.fixedDeltaTime;
        TimeControl.SlowMotion(0.25f, 0.5f, 0.2f);
        Sim.Step();
        T.Near(Time.timeScale, 0.25f, 1e-4f, "slow motion runs the game at a quarter speed");
        T.Near(Time.fixedDeltaTime, baseStep * 0.25f, 1e-6f, "the physics step shrinks with it, so debris stays smooth (50 steps per real second)");

        TimeControl.HitStop(0.05f);
        Sim.Step();
        T.Check(Time.timeScale == 0f, "a hit-stop inside slow motion freezes completely");
        Sim.Run(0.08f);
        T.Near(Time.timeScale, 0.25f, 1e-4f, "after the hit-stop, slow motion carries on");

        TimeControl.Paused = true;
        Sim.Run(1f);
        T.Check(Time.timeScale == 0f, "pause wins over everything");
        TimeControl.Paused = false;
        Sim.Step();
        T.Check(Time.timeScale == 1f && Time.fixedDeltaTime == baseStep, "un-paused after slow motion ended: back to normal speed and step");
    }

    [Test]
    static void J03_TimeControl_PutsTimeBack_IfItIsRemovedMidEffect()
    {
        Room.Build();
        float baseStep = Time.fixedDeltaTime;
        TimeControl.SlowMotion(0.3f, 5f, 0.1f);
        TimeControl.HitStop(1f);
        Sim.Step();
        T.Check(Time.timeScale == 0f, "frozen");
        UnityEngine.Object.Destroy(TimeControl.Instance);
        Sim.Step();
        T.Check(Time.timeScale == 1f && Time.fixedDeltaTime == baseStep, "removing it (scene change, quitting) never leaves the game frozen or in slow motion");
    }

    [Test]
    static void J04_SlowMotion_KeepsTheChairsJointsExactlyAsStrong()
    {
        E_Assembly.BuildWithChair(); // §6.10: the room has no hand-jointed chair any more, so the test brings one
        Joint[] joints = Sim.FindAll<Joint>().Where(j => j.GetComponent<AssemblyPart>() != null).ToArray(); // the hung things in the room hang on joints too
        T.Check(joints.Length == 5, "the chair has 5 joints");
        float baseStep = Time.fixedDeltaTime;
        float limit = joints[0].breakForce * baseStep; // impulse the joint can pass on in one step
        TimeControl.SlowMotion(0.25f, 0.3f, 0.2f);
        Sim.Step();
        T.Check(Time.fixedDeltaTime < baseStep * 0.5f, "slow motion has shrunk the physics step");
        float slow = joints[0].breakForce * Time.fixedDeltaTime;
        T.Near(slow, limit, limit * 1e-4f, "with a 4x smaller physics step, the joint's force limit is raised 4x: the same blow snaps it");
        Sim.Run(1f);
        T.Near(joints[0].breakForce * Time.fixedDeltaTime, limit, limit * 1e-4f, "and it is put back afterwards");
        T.Note($"joint limit {limit:F1} Ns per step, in slow motion {slow:F1} Ns");
    }

    // ------------------------------------------------------------------------------------------------ hit weight

    [Test]
    static void J05_HitWeight_GrowsWithForceAndResistance_AndSetsTheHitStop()
    {
        FeelProfile p = ScriptableObject.CreateInstance<FeelProfile>();
        float tap = ImpactFeel.Weight(Hit(1.1f, 0.12f), p);
        float glass = ImpactFeel.Weight(Hit(4.3f, 0.04f, broke: true), p);
        float wall = ImpactFeel.Weight(Hit(15.4f, 1f, blocked: true), p); // the calibrated bat: about 15 Ns on porcelain
        float sledge = ImpactFeel.Weight(Hit(55f, 0.7f, broke: true), p);
        T.Check(tap < glass && glass < wall && wall <= sledge, $"heavier and harder hits weigh more (tap {tap:F2}, glass {glass:F2}, bat on bust {wall:F2}, sledgehammer {sledge:F2})");
        T.Check(sledge <= 1f && tap >= 0f, "weight stays within 0..1");

        float stopTap = ImpactFeel.HitStopFor(tap, false, p);
        float stopGlass = ImpactFeel.HitStopFor(glass, true, p);
        float stopWall = ImpactFeel.HitStopFor(wall, false, p);
        float stopSledge = ImpactFeel.HitStopFor(sledge, true, p);
        T.Check(stopTap == 0f, "a tap doesn't freeze the game");
        T.Check(stopGlass >= 0.02f && stopGlass <= 0.06f, $"glass gives a short crunch ({stopGlass * 1000f:F0} ms)");
        T.Check(stopWall >= 0.06f && stopWall <= 0.11f, $"a blow stopped dead gives a long jolt ({stopWall * 1000f:F0} ms)");
        T.Check(stopSledge >= stopWall && stopSledge <= p.maxHitStop + p.breakCrunch + 1e-4f, $"the heaviest hit gives the longest, but capped ({stopSledge * 1000f:F0} ms)");
        T.Note($"hit-stops: tap 0, glass {stopGlass * 1000f:F0} ms, bat on bust {stopWall * 1000f:F0} ms, sledgehammer {stopSledge * 1000f:F0} ms");
    }

    [Test]
    static void J06_RealSwings_GlassCrunches_BustJolts_TapDoesNot()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        List<Frame> glass = SwingAndWatch(1f);
        T.Check(bottle.IsBroken, "full swing shatters the bottle");
        float glassStop = Frozen(glass);
        T.Note($"glass hit: impulse {Room.HitOn(bottle).impulse:F1} Ns, resistance {Room.HitOn(bottle).resistance:F2}, blocked {Room.HitOn(bottle).blocked}, weight {ImpactFeel.Weight(Room.HitOn(bottle), Sim.FindAll<ImpactFeel>().Single().profile):F2}");
        T.Check(glassStop >= 0.015f && glassStop <= 0.07f, $"glass: a short crunch ({glassStop * 1000f:F0} ms)");

        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        List<Frame> wall = SwingAndWatch(1f);
        T.Check(Room.WasHit(bust) && Room.HitOn(bust).blocked, "the bat is stopped dead by the bust");
        float wallStop = Frozen(wall);
        T.Note($"glass {glassStop * 1000f:F0} ms, bust {wallStop * 1000f:F0} ms (bat impulse {Room.HitOn(bust).impulse:F1} Ns, weight {ImpactFeel.Weight(Room.HitOn(bust), Sim.FindAll<ImpactFeel>().Single().profile):F2})");
        T.Check(wallStop >= 0.06f && wallStop <= 0.125f, $"bust: a long jolt ({wallStop * 1000f:F0} ms)");
        T.Check(wallStop > glassStop + 0.01f, $"stopping dead feels heavier than going through glass (bust {wallStop * 1000f:F0} ms, glass {glassStop * 1000f:F0} ms)");

        Room.Build();
        bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        List<Frame> tap = SwingAndWatch(0f);
        T.Check(Room.WasHit(bottle) && !bottle.IsBroken, "the tap knocks the bottle");
        T.Check(Frozen(tap) == 0f, "a tap doesn't freeze anything");
        T.Note($"glass {glassStop * 1000f:F0} ms, bust {wallStop * 1000f:F0} ms, tap 0 ms");
    }

    [Test]
    static void J07_HitStop_HoldsTheWeaponWhereItStruck_ThenTheSwingCarriesOn()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        List<Frame> frames = SwingAndWatch(1f);
        List<Frame> frozen = frames.Where(f => f.gameDelta == 0f).ToList();
        T.Check(frozen.Count >= 2, $"frozen for a few frames ({frozen.Count})");
        float moved = frozen.Max(f => Quaternion.Angle(f.hand, frozen[0].hand));
        T.Check(moved < 0.01f, $"the weapon doesn't move while frozen ({moved:F3} degrees)");
        T.Check(Freezes(frames) == 1, "one freeze per hit");
    }

    [Test]
    static void J08_OneHitStopPerSwing_UnlessALaterHitIsMuchHarder()
    {
        Room.Build();
        ImpactFeel feel = Director;
        feel.BeginSwing();
        int stops = 0;
        for (int i = 0; i < 3; i++)
        {
            feel.Feel(Hit(30f, 0.8f));
            Sim.Step();
            if (Time.deltaTime == 0f || TimeControl.InHitStop) stops++;
            Sim.Run(0.2f);
        }
        T.Check(stops == 1, $"three similar hits in one swing freeze once, not three times (got {stops})");

        feel.BeginSwing();
        feel.Feel(Hit(5f, 0.4f, broke: true));
        Sim.Run(0.2f);
        feel.Feel(Hit(60f, 1f, blocked: true));
        Sim.Step();
        T.Check(TimeControl.InHitStop, "a much harder hit later in the same swing still gets its own freeze");

        Sim.Run(0.5f);
        feel.BeginSwing();
        feel.Feel(Hit(1f, 0.1f));
        feel.Feel(Hit(40f, 1f, blocked: true)); // same frame: the strongest decides
        Sim.Step(); // a frame's hits are weighed after gameplay (LateUpdate); the freeze starts on the next frame
        float frozenFor = 0f;
        for (int i = 0; i < 60; i++) { Sim.Step(); if (Time.deltaTime == 0f) frozenFor += Time.unscaledDeltaTime; }
        T.Check(frozenFor >= 0.06f, $"when several things are hit in the same frame, the hardest hit sets the freeze ({frozenFor * 1000f:F0} ms)");
    }

    // ------------------------------------------------------------------------------------------------ camera

    [Test]
    static void J09_CameraShake_StaysWithinLimits_AndSettlesBackExactly()
    {
        Room.Build();
        CameraImpulse shake = CameraImpulse.Main;
        T.Check(shake != null && shake.transform == ShakeNode, "the camera has a shake rig between its pivot and the camera");
        float baseFov = Room.Cam.fieldOfView;
        shake.AddTrauma(1f);
        shake.Kick(new Vector3(-3f, 2f, 3f), -3f);
        float maxAngle = 0f, maxFov = 0f, maxOffset = 0f;
        for (int i = 0; i < 60; i++)
        {
            Sim.Step();
            maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(Quaternion.identity, ShakeNode.localRotation));
            maxFov = Mathf.Max(maxFov, Mathf.Abs(Room.Cam.fieldOfView - baseFov));
            maxOffset = Mathf.Max(maxOffset, ShakeNode.localPosition.magnitude);
        }
        T.Check(maxAngle > 1f, $"a full-strength hit visibly shakes the view ({maxAngle:F1} degrees)");
        T.Check(maxAngle < 9f, $"but never wildly ({maxAngle:F1} degrees)");
        T.Check(maxFov > 1f && maxFov < 5f, $"the field of view punches in a little ({maxFov:F1} degrees)");
        T.Check(maxOffset <= shake.maxShakeOffset + 1e-4f, $"position shake stays tiny, so the camera can't clip into walls ({maxOffset * 1000f:F1} mm)");
        Sim.Run(2f);
        T.Check(Quaternion.Angle(Quaternion.identity, ShakeNode.localRotation) < 0.01f && ShakeNode.localPosition.magnitude < 1e-4f,
            "it settles back to exactly where it was");
        T.Near(Room.Cam.fieldOfView, baseFov, 0.01f, "and the field of view is back to normal");
        T.Note($"peak shake {maxAngle:F1} degrees, FOV punch {maxFov:F1} degrees, offset {maxOffset * 1000f:F1} mm");
    }

    [Test]
    static void J10_CameraShake_KeepsMovingDuringTheFreeze()
    {
        Room.Build();
        TimeControl.HitStop(0.3f);
        CameraImpulse.Main.AddTrauma(1f);
        var angles = new List<float>();
        for (int i = 0; i < 8; i++)
        {
            Sim.Step();
            T.Check(Time.deltaTime == 0f, "game time is frozen");
            angles.Add(Quaternion.Angle(Quaternion.identity, ShakeNode.localRotation));
        }
        T.Check(angles.Max() > 0.3f && angles.Distinct().Count() > 4, "the camera shakes through the freeze (it runs on real time): that is the fighting-game jolt");
    }

    /// <summary>Records what gameplay code sees during Update.</summary>
    [DefaultExecutionOrder(0)]
    sealed class GameplayProbe : MonoBehaviour
    {
        public Transform node;
        public float worst;
        void Update() { worst = Mathf.Max(worst, Quaternion.Angle(Quaternion.identity, node.localRotation) + node.localPosition.magnitude * 100f); }
    }

    [Test]
    static void J11_CameraShake_IsOnlyForTheEyes_SwingsAimAndHitWithoutIt()
    {
        Room.Build();
        var probe = new GameObject("Probe").AddComponent<GameplayProbe>();
        probe.node = ShakeNode;
        CameraImpulse.Main.AddTrauma(1f);
        float seen = 0f;
        for (int i = 0; i < 30; i++) { Sim.Step(); seen = Mathf.Max(seen, Quaternion.Angle(Quaternion.identity, ShakeNode.localRotation)); }
        T.Check(seen > 0.5f, "the shake is on screen");
        T.Check(probe.worst < 1e-3f, $"but during Update (aiming, swing sweeps) the rig is at rest, so the shake can't push the weapon into things ({probe.worst:F4})");
    }

    // ------------------------------------------------------------------------------------------------ flash

    [Test]
    static void J12_ImpactFlash_IsPooledCapped_AndFadesInRealTime()
    {
        Room.Build();
        for (int i = 0; i < 10; i++) ImpactFlash.Spawn(new Vector3(0f, 1f, 1f), Vector3.back, 1f, Color.white);
        Sim.Step();
        ImpactFlash flash = ImpactFlash.Instance;
        T.Check(flash.ActiveLights >= 1 && flash.ActiveLights <= flash.maxLights, $"at most {flash.maxLights} flash lights at once ({flash.ActiveLights})");
        int lightsMade = Sim.FindAll<Light>().Count(l => l.name.StartsWith("Impact Flash"));
        T.Check(lightsMade <= flash.maxLights, "no more lights are created than the cap");
        Light lit = Sim.FindAll<Light>().First(l => l.name.StartsWith("Impact Flash") && l.enabled);
        T.Check(lit.shadows == LightShadows.None, "flash lights cast no shadows (cheap on phones)");

        TimeControl.HitStop(1f);
        Sim.Run(0.3f);
        T.Check(Time.deltaTime == 0f && flash.ActiveLights == 0, "flashes fade in real time, even while the game is frozen");

        for (int i = 0; i < 5; i++) { ImpactFlash.Spawn(new Vector3(0f, 1f, 1f), Vector3.back, 0.5f, Color.white); Sim.Step(); }
        T.Check(Sim.FindAll<Light>().Count(l => l.name.StartsWith("Impact Flash")) == lightsMade, "later flashes reuse the same lights");
    }

    // ------------------------------------------------------------------------------------------------ haptics

    [Test]
    static void J13_Haptics_FeelsLikeTheMaterial_AndNeverBuzzesNonStop()
    {
        T.Check(Haptics.StyleFor(0.4f, 0.9f) == HapticStyle.Rigid, "glass and porcelain: a sharp, rigid tap");
        T.Check(Haptics.StyleFor(0.85f, 0.6f) == HapticStyle.Heavy, "a heavy blow on wood: a heavy thud");
        T.Check(Haptics.StyleFor(0.5f, 0.6f) == HapticStyle.Medium, "a medium hit on wood or plastic: medium");
        T.Check(Haptics.StyleFor(0.5f, 0.3f) == HapticStyle.Soft, "rubber mats: soft");
        T.Check(Haptics.StyleFor(0.2f, 0.6f) == HapticStyle.Light, "a light knock: light");

        Room.Build();
        var rec = new RecordingHaptics();
        Haptics.Backend = rec;
        Haptics.Impact(0.5f, 0.6f);
        Haptics.Impact(0.5f, 0.6f);
        T.Check(rec.Pulses.Count == 1, "two pulses in the same instant feel like one: the second is dropped");
        Haptics.Impact(0.95f, 0.6f);
        T.Check(rec.Pulses.Count == 1, "a stronger one waits its turn");
        Sim.Run(0.08f);
        T.Check(rec.Pulses.Count == 2, "and plays once 50 ms have passed");
        Sim.Run(0.1f);
        Haptics.Impact(0.5f, 0.6f);
        T.Check(rec.Pulses.Count == 3, "a moment later, pulses come through again");

        FeelSettings.HapticsEnabled = false;
        Sim.Run(0.1f);
        Haptics.Impact(1f, 1f);
        T.Check(rec.Pulses.Count == 3, "the vibration setting turns it off");
        FeelSettings.HapticsEnabled = true;
    }

    [Test]
    static void J14_Gamepad_Rumbles_ThenStops()
    {
        Room.Build();
        Gamepad pad = FakeInput.ConnectGamepad();
        Haptics.Backend = null; // the default: a gamepad in the Editor and on desktop
        Haptics.Impact(0.8f, 0.5f);
        Sim.Step();
        T.Check(pad.LowMotor > 0.2f || pad.HighMotor > 0.2f, $"a hit rumbles the pad ({pad.LowMotor:F2}/{pad.HighMotor:F2})");
        Sim.Run(0.4f);
        T.Check(pad.LowMotor == 0f && pad.HighMotor == 0f, "and the rumble stops by itself");
        TimeControl.HitStop(2f);
        Haptics.Impact(0.8f, 0.5f);
        Sim.Run(0.4f);
        T.Check(pad.LowMotor == 0f && pad.HighMotor == 0f, "even while the game is frozen (it runs on real time)");
    }

    // ------------------------------------------------------------------------------------------------ slow motion

    [Test]
    static void J15_SlowMotion_OnlyForBigBreaks_AndNotTooOften()
    {
        Room.Build();
        ImpactFeel feel = Director;
        Breakable bust = Room.Get("Marble Bust");
        Breakable bottle = Room.Get("Wine Bottle");

        feel.BeginSwing();
        feel.Feel(Hit(4.4f, 0.03f, broke: true, breakable: bottle));
        Sim.Run(0.3f);
        T.Check(!TimeControl.InSlowMotion, "breaking a bottle doesn't slow time");

        feel.BeginSwing();
        feel.Feel(Hit(70f, 0.7f, broke: true, breakable: bust));
        bool slowed = false;
        for (int i = 0; i < 40; i++) { Sim.Step(); slowed |= Time.timeScale > 0f && Time.timeScale < 0.5f; }
        T.Check(slowed, "breaking 35 kg of porcelain: a moment of slow motion, like a knockout replay");
        Sim.Run(2f);
        T.Check(Time.timeScale == 1f, "then full speed again");

        feel.BeginSwing();
        feel.Feel(Hit(70f, 0.7f, broke: true, breakable: bust));
        bool again = false;
        for (int i = 0; i < 40; i++) { Sim.Step(); again |= Time.timeScale > 0f && Time.timeScale < 0.5f; }
        T.Check(!again, "not again right away: it stays special");

        Sim.Run(10f);
        feel.BeginSwing();
        feel.Feel(Hit(70f, 0.7f, broke: true, breakable: bust));
        bool later = false;
        for (int i = 0; i < 40; i++) { Sim.Step(); later |= Time.timeScale > 0f && Time.timeScale < 0.5f; }
        T.Check(later, "after a while it can happen again");
    }

    [Test]
    static void J16_Sledgehammer_BreaksTheBust_WithFreezeThenSlowMotion()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        Room.Equip("sledgehammer_01");
        Room.AimAt(Room.TopOf(bust));
        List<Frame> last = null;
        for (int i = 0; i < 6 && !bust.IsBroken; i++) last = SwingAndWatch(1.4f);
        T.Check(bust.IsBroken, "the sledgehammer breaks the bust");
        int firstSlow = last.FindIndex(f => f.timeScale > 0f && f.timeScale < 0.5f);
        int firstFrozen = last.FindIndex(f => f.gameDelta == 0f);
        T.Check(firstFrozen >= 0 && firstSlow > firstFrozen, "the breaking blow freezes first, then plays out in slow motion");
        T.Check(last.Last().timeScale == 1f && !Room.Swing.IsBusy, "and everything is back to normal by the time you can swing again");
    }

    // ------------------------------------------------------------------------------------------------ swing

    [Test]
    static void J17_WithoutTheSwingLoops_ASwingWhooshesOnce_LouderWhenWoundUp()
    {
        Room.Build();
        SoftSounds.Bank.swingLow = new SoundSet(); // the live whoosh (S25-S28) needs its loops; a project without them has this
        MeleeWeapon bat = Room.Swing.Current;
        bat.voice = null; // nor a voice of its own
        bat.whoosh = new LayeredSound(); // the 3.2 whoosh (the recorded one is S20's)
        bat.swingSounds.clips = new[] { FakeMedia.Clip("whoosh", 0.3f) };
        Room.StandAndAim(new Vector3(-0.6f, 1.4f, -1.6f), 1.5f); // empty air
        FakeMedia.Sounds.Clear();
        Room.SwingOnce(0f);
        var quick = FakeMedia.Sounds.Where(s => s.clip.name == "whoosh").ToList();
        FakeMedia.Sounds.Clear();
        Room.SwingOnce(1f);
        var full = FakeMedia.Sounds.Where(s => s.clip.name == "whoosh").ToList();
        T.Check(quick.Count == 1 && full.Count == 1, "every swing whooshes once");
        T.Check(full[0].volume > quick[0].volume * 1.3f, $"a wound-up swing whooshes louder ({quick[0].volume:F2} -> {full[0].volume:F2})");
    }

    [Test]
    static void J18_BlockedHit_KnocksTheWeaponBack()
    {
        Quaternion AfterBlock(float rebound)
        {
            Room.Build();
            Room.Swing.reboundDegrees = rebound;
            Breakable bust = Room.Get("Marble Bust");
            Room.StandAndAim(Room.TopOf(bust), 0.9f);
            List<Frame> frames = SwingAndWatch(1f);
            int lastFrozen = frames.FindLastIndex(f => f.gameDelta == 0f);
            T.Check(lastFrozen > 0, "the blocked hit froze");
            return frames[Math.Min(frames.Count - 1, lastFrozen + 5)].hand; // 5 frames into the recovery
        }
        Quaternion plain = AfterBlock(0f);
        Quaternion bounced = AfterBlock(16f);
        float apart = Quaternion.Angle(plain, bounced);
        T.Check(apart > 5f, $"a blow that is stopped dead bounces the weapon back ({apart:F1} degrees off the plain recovery)");
    }

    // ------------------------------------------------------------------------------------------------ settings and wiring

    [Test]
    static void J19_AccessibilitySettings_TurnEachEffectOff_AndAreRemembered()
    {
        Room.Build();
        FeelSettings.ShakeScale = 0f;
        FeelSettings.FlashScale = 0f;
        FeelSettings.HitStopEnabled = false;
        FeelSettings.SlowMotionEnabled = false;
        var rec = new RecordingHaptics();
        Haptics.Backend = rec;
        FeelSettings.HapticsEnabled = false;

        ImpactFeel feel = Director;
        feel.BeginSwing();
        feel.Feel(Hit(70f, 1f, broke: true, breakable: Room.Get("Marble Bust")));
        float worstAngle = 0f;
        for (int i = 0; i < 30; i++)
        {
            Sim.Step();
            T.Check(Time.timeScale == 1f, "no freeze and no slow motion when they are switched off");
            worstAngle = Mathf.Max(worstAngle, Quaternion.Angle(Quaternion.identity, ShakeNode.localRotation));
            T.Check(ImpactFlash.Instance == null || ImpactFlash.Instance.ActiveLights == 0, "no flashes for players sensitive to them");
        }
        T.Check(worstAngle < 1e-3f, "no camera shake for players who get motion sick");
        T.Check(rec.Pulses.Count == 0, "no vibration");

        FeelSettings.Reload();
        T.Check(FeelSettings.ShakeScale == 0f && FeelSettings.FlashScale == 0f && !FeelSettings.HapticsEnabled && !FeelSettings.HitStopEnabled && !FeelSettings.SlowMotionEnabled,
            "the choices are saved (PlayerPrefs) and come back next time");
        FeelSettings.ResetToDefaults();
        T.Check(FeelSettings.ShakeScale == 1f && FeelSettings.FlashScale == 1f && FeelSettings.HapticsEnabled && FeelSettings.HitStopEnabled && FeelSettings.SlowMotionEnabled,
            "and can be reset");
    }

    [Test]
    static void J20_HitStop_LastsTheSame_AtAnyFrameRate()
    {
        var measured = new List<string>();
        foreach (float fps in new[] { 30f, 60f, 120f, 144f })
        {
            Room.Build();
            float dt = 1f / fps;
            TimeControl.HitStop(0.08f);
            float frozen = 0f;
            for (int i = 0; i < 100; i++)
            {
                Sim.Step(dt);
                if (Time.deltaTime == 0f) frozen += Time.unscaledDeltaTime;
            }
            T.Check(Mathf.Abs(frozen - 0.08f) <= dt + 1e-4f, $"{fps} fps: frozen {frozen * 1000f:F0} ms for an 80 ms hit-stop (within one frame)");
            measured.Add($"{fps} fps {frozen * 1000f:F0} ms");
        }
        T.Note(string.Join(", ", measured));
    }

    [Test]
    static void J21_TheTestRoom_HasTheFeelRigWiredUp()
    {
        Room.Build();
        T.Check(Director.profile != null, "the impact feel has its tuning profile (a FeelProfile asset you can tweak)");
        Transform shake = ShakeNode;
        T.Check(shake.parent == Room.Controller.cameraPivot && Room.Cam.transform.parent == shake, "Camera Pivot > Camera Shake > Main Camera");
        T.Check(shake.GetComponent<CameraImpulse>() != null, "the shake rig has a Camera Impulse");
        foreach (MeleeWeapon weapon in Room.Swing.loadout)
            T.Check(weapon.trail != null && !weapon.trail.emitting, $"{weapon.name} has a swing trail that is off until you swing");
    }

    [Test]
    static void J22_SwingTrail_ShowsOnlyWhileSwinging()
    {
        Room.Build();
        TrailRenderer trail = Room.Swing.Current.trail;
        Room.StandAndAim(new Vector3(-0.6f, 1.4f, -1.6f), 1.5f); // empty air
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Run(0.4f);
        T.Check(!trail.emitting, "no trail while winding up");
        FakeInput.Release(Mouse.current.leftButton);
        bool streaked = false;
        for (int i = 0; i < 30; i++) { Sim.Step(); streaked |= trail.emitting; }
        T.Check(streaked, "the trail streaks out during the swing");
        Sim.Run(1.2f);
        T.Check(!trail.emitting && !Room.Swing.IsBusy, "and stops when the swing is over");
    }

    static Light LitFlash() => Sim.FindAll<Light>().Where(l => l.name.StartsWith("Impact Flash") && l.enabled).OrderByDescending(l => l.intensity).FirstOrDefault();

    [Test]
    static void J23_Flash_TakesTheColourOfWhatWasHit_SparksForMetalOnMetal()
    {
        Room.Build();
        ImpactFeel feel = Director;
        Collider steelWall = Sim.Find("Steel Throwing Wall").GetComponent<Collider>();
        MeleeWeapon bat = Room.Hand("baseball_bat"), crowbar = Room.Hand("crowbar_01");

        Color FlashFor(MeleeHit hit)
        {
            Sim.Run(0.5f);       // earlier flashes gone
            feel.BeginSwing();
            feel.Feel(hit);
            Sim.Step();
            Light light = LitFlash();
            T.Check(light != null, "a hard hit flashes");
            return light.color;
        }
        bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;

        MeleeHit wallHit = Hit(30f, 1f, blocked: true);
        wallHit.collider = steelWall;
        wallHit.weapon = crowbar;
        T.Check(Same(FlashFor(wallHit), feel.Profile.sparkColor), "a steel crowbar on the steel wall throws orange sparks");

        wallHit.weapon = bat;
        T.Check(Same(FlashFor(wallHit), feel.Profile.neutralFlashColor), "a wooden bat on the same wall doesn't spark");

        Breakable bottle = Room.Get("Wine Bottle");
        bottle.profile.impactFlashColor = new Color(0.3f, 0.6f, 1f, 1f);
        T.Check(Same(FlashFor(Hit(4.4f, 0.03f, broke: true, breakable: bottle)), new Color(0.3f, 0.6f, 1f)), "breaking glass flashes in the glass's own colour");
    }

    [Test]
    static void J24_Haptics_FromRealSwings_ThudForABlockedBlow_CrispForGlass()
    {
        Room.Build();
        var rec = new RecordingHaptics();
        Haptics.Backend = rec;
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        SwingAndWatch(1f);
        T.Check(rec.Prepared >= 1, "the vibration hardware is woken up when the swing starts, so the pulse lands on time");
        T.Check(rec.Pulses.Count >= 1 && rec.Pulses[0].sharpness < 0.8f && rec.Pulses[0].intensity > 0.3f, "a wooden bat stopped dead by porcelain: a dull, strong pulse");

        Room.Build();
        rec = new RecordingHaptics();
        Haptics.Backend = rec;
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        SwingAndWatch(1f);
        T.Check(bottle.IsBroken, "the bottle shatters");
        T.Check(rec.Pulses.Count >= 1 && rec.Pulses[0].sharpness >= 0.85f && rec.Pulses[0].echoSeconds > 0f, "shattering glass: crisp, with a second short pulse");
        T.Note($"glass pulse at {rec.Pulses[0].intensity:F2}");
    }

    [Test]
    static void J25_WindUp_NarrowsTheView_AndLetsGoWhenYouSwing()
    {
        Room.Build();
        Room.StandAndAim(new Vector3(-0.6f, 1.4f, -1.6f), 1.5f); // empty air
        float baseFov = Room.Cam.fieldOfView;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Run(0.8f);
        float squeeze = baseFov - Room.Cam.fieldOfView;
        T.Check(squeeze > 1.5f && squeeze < 4f, $"winding up fully narrows the view a little, building tension ({squeeze:F1} degrees)");
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Run(0.12f);
        T.Near(Room.Cam.fieldOfView, baseFov, 0.3f, "the moment you swing, it lets go");
        Sim.Run(1.5f);
        T.Near(Room.Cam.fieldOfView, baseFov, 0.01f, "and is exactly back to normal afterwards");
    }

    [Test]
    static void J26_DebugHud_ShowsHowTheLastHitWasFelt()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        SwingAndWatch(1f);
        string line = ImpactFeel.LastHitSummary;
        T.Check(line.Contains("stopped dead") && line.Contains("freeze") && line.Contains("Ns"), $"the readout explains the last hit ({line})");
        T.Note(line);
    }

    /// <summary>Records where gameplay and physics see an object (FixedUpdate and Update run after the director's).</summary>
    [DefaultExecutionOrder(0)]
    sealed class PoseProbe : MonoBehaviour
    {
        public Transform target;
        public Vector3 rest;
        public float worst;
        public int fixedSteps;
        void FixedUpdate() { fixedSteps++; worst = Mathf.Max(worst, (target.position - rest).magnitude); }
        void Update() { worst = Mathf.Max(worst, (target.position - rest).magnitude); }
    }

    [Test]
    static void J28_HitStop_MakesWhatWasHitTremble_ButOnlyForTheEyes()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Vector3 rest = bust.transform.position;
        var probe = new GameObject("Probe").AddComponent<PoseProbe>();
        probe.target = bust.transform;
        probe.rest = rest;
        Room.StandAndAim(Room.TopOf(bust), 0.9f);

        Room.Hits.Clear();
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Run(1f);
        FakeInput.Release(Mouse.current.leftButton);
        var seen = new List<float>();
        for (int i = 0; i < 90; i++)
        {
            Sim.Step();
            if (Time.deltaTime == 0f) seen.Add((bust.transform.position - rest).magnitude); // what the frozen frame shows
        }
        T.Check(Room.WasHit(bust) && Room.HitOn(bust).blocked, "the bat is stopped dead by the bust");
        ImpactFeel feel = Director;
        T.Check(seen.Count >= 3 && seen.Max() > 0.002f, $"through the freeze the bust visibly trembles ({seen.Max() * 1000f:F1} mm)");
        T.Check(seen.Max() <= feel.hitTremble + 1e-5f, "but only a few millimetres");
        T.Check(probe.worst < 1e-6f && probe.fixedSteps > 0, $"physics and gameplay never see it moved ({probe.worst * 1000f:F4} mm over {probe.fixedSteps} physics steps)");
        T.Check((bust.transform.position - rest).magnitude < 1e-6f, "and it is exactly where it was afterwards");
    }

    [Test]
    static void J27_ASecondImpactFeel_IsSwitchedOff_SoHitsAreNotFeltTwice()
    {
        Room.Build();
        var extra = new GameObject("Extra Feel").AddComponent<ImpactFeel>();
        Sim.Step();
        T.Check(!extra.enabled, "the extra director switches itself off");
        T.Check(Sim.Warnings.Any(w => w.Contains("more than one Impact Feel")), "and says why in the Console");
        T.Check(Sim.Find("[Rage Room Systems]").GetComponent<ImpactFeel>().enabled, "the scene's own one keeps working");
    }
}
