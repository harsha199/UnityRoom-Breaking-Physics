using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

// How hard a hit was, and what the player feels and hears for it (RR-22).
static class AQ_HitFeedback
{
    static bool Is(float a, float b, float within = 1e-3f) => System.Math.Abs(a - b) <= within;

    [Test]
    static void AQ01_TiersFollowTheLimits()
    {
        T.Check(HitStrength.TierOf(0.29f, false) == HitTier.Tap, "0.29 is a tap");
        T.Check(HitStrength.TierOf(0.30f, false) == HitTier.Solid && HitStrength.TierOf(0.70f, false) == HitTier.Solid, "0.3 to 0.7 is solid");
        T.Check(HitStrength.TierOf(0.71f, false) == HitTier.Smash, "0.71 is a smash");
        T.Check(HitStrength.TierOf(0.05f, true) == HitTier.Smash, "a break is always a smash");
        T.Check(Is(HitStrength.WithBreak(0.2f, true), 0.76f) && Is(HitStrength.WithBreak(0.2f, false), 0.2f), "breaks start at 0.7");
    }

    [Test]
    static void AQ02_ExpectedImpulse_IsSetForEveryWeapon()
    {
        T.Check(Is(HitStrength.Expected(18.5f), 24.9f, 0.1f), $"bat: {HitStrength.Expected(18.5f)}");
        T.Check(Is(HitStrength.Expected(61f), 61f), "the sledgehammer is its own measure");
        Room.Build();
        var swung = Sim.FindAll<MeleeWeapon>().Where(w => w.gripInertia > 0f).ToArray();
        T.Check(swung.Length > 10 && swung.All(w => w.expectedImpulse > 0f), "a weapon has no expected impulse: " + string.Join(", ", swung.Where(w => w.expectedImpulse <= 0f).Select(w => w.name)));
        float most = swung.Max(w => w.expectedImpulse);
        T.Check(Is(most, 61f, 61f * 0.03f), $"the hardest hitter expects {most}");
    }

    [Test]
    static void AQ05_OverdriveDoublesOnce_AndNeverPastOne()
    {
        Room.Build();
        MeleeWeapon w = Sim.FindAll<MeleeWeapon>().First(x => x.expectedImpulse > 0f);
        float plain = w.StrengthOf(w.expectedImpulse * 0.3f);
        MeleeWeapon.HitScale = 2f;
        float boosted = w.StrengthOf(w.expectedImpulse * 0.3f), full = w.StrengthOf(w.expectedImpulse);
        MeleeWeapon.HitScale = 1f;
        T.Check(Is(plain, 0.3f) && Is(boosted, 0.6f) && full == 1f, $"{plain} became {boosted}, full {full}");
    }

    // A real swing at a real object: the strongest strength it landed, and the biggest impulse.
    static (float strength, float impulse) Swung(string weapon, string target, float charge, float distance)
    {
        Room.Build();
        Room.Equip(weapon);
        Breakable b = Room.Get(target);
        Room.StandAndAim(Room.CenterOf(b), distance);
        Room.SwingOnce(charge);
        T.Check(Room.Hits.Any(h => h.breakable == b), $"{weapon} never reached the {target} from {distance} m");
        return (Room.Hits.Where(h => h.breakable == b).Max(h => h.strength), Room.Hits.Where(h => h.breakable == b).Max(h => h.impulse));
    }

    [Test]
    static void AQ03_AHarderSwing_FeelsStronger()
    {
        float light = Swung("sledgehammer_01", "Trash Can", 0f, 1.1f).strength;
        float half = Swung("sledgehammer_01", "Trash Can", 0.55f, 1.1f).strength;
        float full = Swung("sledgehammer_01", "Trash Can", 2.5f, 1.1f).strength;
        T.Note($"sledgehammer on the trash can: light {light:F2}, half {half:F2}, full {full:F2}");
        T.Check(light < half && half < full, $"light {light}, half {half}, full {full}");
        T.Check(HitStrength.TierOf(light, false) == HitTier.Tap && HitStrength.TierOf(full, false) == HitTier.Smash, "a quick tap is a tap, a full swing a smash");
    }

    [Test]
    static void AQ04_AHeavierWeapon_FeelsStronger()
    {
        float knife = Swung("chef_knife", "Microwave", 2.5f, 1.1f).strength;
        float bat = Swung("baseball_bat", "Microwave", 2.5f, 1.3f).strength;
        float sledge = Swung("sledgehammer_01", "Microwave", 2.5f, 1.4f).strength;
        T.Note($"full swing at the microwave: knife {knife:F2}, bat {bat:F2}, sledgehammer {sledge:F2}");
        T.Check(knife < bat && bat < sledge, $"knife {knife}, bat {bat}, sledgehammer {sledge}");
    }

    static readonly System.Collections.Generic.List<(int frame, HitSignal signal)> Signals = new System.Collections.Generic.List<(int, HitSignal)>();
    static readonly System.Collections.Generic.List<int> Touches = new System.Collections.Generic.List<int>();

    static void Listen()
    {
        Signals.Clear();
        Touches.Clear();
        ImpactFeel.Felt += s => Signals.Add((Time.frameCount, s));
        MeleeWeapon.AnyStruck += h => Touches.Add(Time.frameCount);
    }

    [Test]
    static void AQ10_ManyTouches_AreOneSignalAFrame_AndAShatterSaysSo()
    {
        Room.Build();
        Room.Equip("sledgehammer_01");
        Breakable bottle = Room.Get("Wine Bottle");
        Listen();
        Room.StandAndAim(Room.CenterOf(bottle), 1.1f);
        Room.SwingOnce(2.5f);
        int busiest = Touches.GroupBy(f => f).Select(g => g.Count()).DefaultIfEmpty(0).Max();
        T.Note($"{Touches.Count} touches, at most {busiest} in a frame, {Signals.Count} signals");
        T.Check(bottle.IsBroken, "the bottle did not break");
        T.Check(Signals.Count >= 1 && Signals.Count <= 3 && Signals.Select(x => x.frame).Distinct().Count() == Signals.Count, $"{Signals.Count} signals");
        HitSignal s = Signals[0].signal;
        T.Check(s.broke && s.shattered && !s.thrown && s.tier == HitTier.Smash && s.strength >= 0.7f && s.sharpness >= 0.85f,
            $"broke {s.broke} shattered {s.shattered} tier {s.tier} strength {s.strength} sharpness {s.sharpness}");
    }

    static Rigidbody Stone(Vector3 at)
    {
        var go = new GameObject("test stone");
        go.transform.position = at;
        go.AddComponent<SphereCollider>().radius = 0.05f;
        Rigidbody body = go.AddComponent<Rigidbody>();
        body.mass = 0.3f;
        return body;
    }

    static Collider Wall()
    {
        var go = new GameObject("test wall");
        go.transform.position = new Vector3(30f, 1f, 0f);
        return go.AddComponent<BoxCollider>();
    }

    static void Land(Rigidbody stone, Collider on, float speed)
        => FakePhysics.SendCollisionEnter(stone.GetComponent<Collider>(), on, stone.position, Vector3.back, Vector3.forward * speed, Vector3.back * (stone.mass * speed));

    [Test]
    static void AQ12_AThrownThing_IsFeltOnceUnlessItBreaksSomething()
    {
        Room.Build();
        Listen();
        Rigidbody stone = Stone(new Vector3(30f, 1f, -1f));
        Collider wall = Wall();
        ThrownHit.Arm(stone, 24f);
        Land(stone, wall, 20f);
        Sim.Step();
        T.Check(Signals.Count == 1 && Signals[0].signal.thrown && Signals[0].signal.weapon == null && !Signals[0].signal.broke, $"{Signals.Count} signals on landing");
        Land(stone, wall, 8f);
        Sim.Step();
        T.Check(Signals.Count == 1, "its next bounce was felt too");
        Breakable bottle = Room.Get("Wine Bottle");
        Land(stone, bottle.GetComponentInChildren<Collider>(), 15f);
        bottle.Break(new ImpactInfo { point = bottle.transform.position, normal = Vector3.up, damageImpulse = 900f, peakFactor = 1f, source = ImpactSource.Environment });
        Sim.Step();
        T.Check(Signals.Count == 2 && Signals[1].signal.broke && Signals[1].signal.tier == HitTier.Smash, $"a later break: {Signals.Count} signals");
        Sim.Run(5.2f, 1f / 60f);
        Land(stone, wall, 20f);
        Sim.Step();
        T.Check(Signals.Count == 2, "still felt after five seconds");
    }

    [Test]
    static void AQ13_ThingsFallingByThemselves_StaySilent()
    {
        Room.Build();
        Listen();
        Breakable bottle = Room.Get("Wine Bottle");
        bottle.Break(new ImpactInfo { point = bottle.transform.position, normal = Vector3.up, damageImpulse = 900f, peakFactor = 1f, source = ImpactSource.Environment });
        Sim.Run(0.5f, 1f / 60f);
        T.Check(Signals.Count == 0, $"{Signals.Count} signals with nobody hitting anything");
    }

    [Test]
    static void AQ11_ABladeThroughABox_IsABreakButNotAShatter()
    {
        Room.Build();
        Room.Equip("antique_katana_01");
        Breakable box = Room.Get("Cardboard Box");
        Listen();
        Room.StandAndAim(Room.CenterOf(box), 1.0f);
        Room.SwingOnce(2.5f);
        T.Check(Signals.Any(x => x.signal.broke && !x.signal.shattered && x.signal.tier == HitTier.Smash),
            "signals: " + string.Join(" | ", Signals.Select(x => $"broke {x.signal.broke} shattered {x.signal.shattered} {x.signal.tier}")));
    }

    [Test]
    static void AQ14_FeelingHits_MakesNoGarbage()
    {
        Room.Build();
        ImpactFeel feel = Sim.FindAll<ImpactFeel>().Single();
        var frame = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), feel,
            typeof(ImpactFeel).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
        // Light touches: no flash, punch or break, so only the signal path runs.
        var hit = new MeleeHit { point = Vector3.zero, normal = Vector3.up, impulse = 0.4f, strength = 0.1f };
        int felt = 0;
        ImpactFeel.Felt += s => felt++;
        void Frames(int n) { for (int f = 0; f < n; f++) { for (int i = 0; i < 5; i++) feel.Feel(hit); frame(); } }
        Frames(20);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        Frames(200);
        long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
        T.Check(felt == 220, $"{felt} signals");
        T.Check(bytes == 0, $"{bytes} bytes over 200 frames");
    }

    sealed class Motor : IHapticsBackend
    {
        public readonly System.Collections.Generic.List<HapticPulse> Played = new System.Collections.Generic.List<HapticPulse>();
        public bool LowPower { get; set; }
        public void Prepare() { }
        public void Play(in HapticPulse pulse) => Played.Add(pulse);
        public void Tick(float realDeltaTime) { }
        public void Stop() { }
    }

    static HapticPulse P(float intensity) => new HapticPulse { intensity = intensity, seconds = 0.04f };

    [Test]
    static void AQ20_PulseFor_ScalesWithStrength_AndNeverPassesFull()
    {
        HapticPulse full = Haptics.PulseFor(1f, HitTier.Smash, false, 0.5f, 0.9f), half = Haptics.PulseFor(0.5f, HitTier.Solid, false, 0.5f, 0.9f);
        T.Check(Is(full.intensity, 0.9f) && Is(half.intensity, 0.45f) && Is(Haptics.PulseFor(1f, HitTier.Smash, false, 0f, 0.4f).intensity, 0.4f), "intensity");
        T.Check(Is(Haptics.PulseFor(0.1f, HitTier.Tap, false, 0f, 0.9f).seconds, 0.02f) && Is(half.seconds, 0.04f) && Is(full.seconds, 0.07f) && full.echoSeconds == 0f, "lengths");
        HapticPulse shatter = Haptics.PulseFor(1f, HitTier.Smash, true, 1f, 0.9f);
        T.Check(Is(shatter.echoDelay, 0.04f) && Is(shatter.echoSeconds, 0.025f) && Is(shatter.echoIntensity, 0.54f), "second pulse");
        T.Check(Haptics.PulseFor(7f, HitTier.Smash, true, 9f, 5f).intensity <= 1f, "over the limit");
    }

    [Test]
    static void AQ21_OneBuzzPer50ms()
    {
        var limit = new HapticLimiter();
        T.Check(limit.Offer(P(0.3f), 0f, out HapticPulse p) && Is(p.intensity, 0.3f), "the first plays at once");
        T.Check(!limit.Offer(P(0.9f), 0.017f, out _) && !limit.Offer(P(0.6f), 0.030f, out _) && !limit.Due(0.04f, out _), "something played inside 50 ms");
        T.Check(limit.Due(0.05f, out p) && Is(p.intensity, 0.9f) && !limit.Due(0.2f, out _), "the strongest plays once at 50 ms");
        limit.Clear();
        HapticPulse shatter = Haptics.PulseFor(0.5f, HitTier.Smash, true, 1f, 0.9f);
        limit.Offer(shatter, 1f, out _);                                      // its second pulse starts at 1.11
        T.Check(!limit.Offer(P(0.9f), 1.12f, out _) && !limit.Due(1.15f, out _), "10 ms after the second pulse began");
        T.Check(limit.Due(1.16f, out p) && Is(p.intensity, 0.9f), "it plays 50 ms after it");
    }

    [Test]
    static void AQ22_LowPowerMode_SilencesVibration()
    {
        Room.Build();
        var motor = new Motor { LowPower = true };
        Haptics.Backend = motor;
        Haptics.Impact(1f, 1f);
        Sim.Run(0.2f);
        T.Check(motor.Played.Count == 0, "vibrated while saving power");
        motor.LowPower = false;
        Sim.Run(5.1f, 1f / 30f);
        Haptics.Impact(1f, 1f);
        T.Check(motor.Played.Count == 1, "did not come back");
    }

    [Test]
    static void AQ23_PausingDropsWhatWasWaiting()
    {
        Room.Build();
        var motor = new Motor();
        Haptics.Backend = motor;
        Haptics.Impact(0.3f, 0f);
        Haptics.Impact(1f, 0f);
        HapticsDriver driver = Sim.FindAll<HapticsDriver>().Single();
        typeof(HapticsDriver).GetMethod("OnApplicationPause", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(driver, new object[] { true });
        Sim.Run(0.3f);
        T.Check(motor.Played.Count == 1, $"{motor.Played.Count} pulses after the app was paused");
    }

    [Test]
    static void AQ24_TheOldOnOffChoiceIsKept()
    {
        foreach (var (old, level) in new[] { (0, 0f), (1, 1f), (-1, 1f) })
        {
            PlayerPrefs.DeleteKey("RageRoom.Feel.Haptics");
            FeelSettings.Reload();
            _ = FeelSettings.VibrationLevel; // writes the version
            PlayerPrefs.DeleteKey("RageRoom.Feel.Vibration");
            if (old >= 0) PlayerPrefs.SetInt("RageRoom.Feel.Haptics", old);
            FeelSettings.Reload();
            T.Check(Is(FeelSettings.VibrationLevel, level), $"old choice {old} became {FeelSettings.VibrationLevel}");
        }
        T.Check(FeelSettings.SettingsVersion == 4, "the settings version must not change");
    }
}
