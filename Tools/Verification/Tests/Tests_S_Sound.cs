using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>Recorded, physics-driven sound (spec §6.9).</summary>
static class S_Sound
{
    static void NewProject()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
    }

    static readonly string[] Kinds = { "hit", "break" };
    static readonly SoundChoice.Layer[] Layers = { SoundChoice.Layer.Light, SoundChoice.Layer.Medium, SoundChoice.Layer.Heavy };

    [Test]
    static void S01_EveryMaterialPreset_HasLightMediumAndHeavy_HitAndBreakRecordings_ThreeTakesOrMore()
    {
        NewProject();
        var missing = new List<string>();
        foreach (string preset in DefaultContent.PresetNames)
        {
            string family = AudioContent.FamilyOf(preset);
            T.Check(family != null, $"{preset} belongs to a sound family");
            foreach (string kind in Kinds)
            {
                var seen = new List<HashSet<AudioClip>>();
                foreach (SoundChoice.Layer layer in Layers)
                {
                    SoundSet set = AudioContent.Recorded($"{family}.{kind}", layer);
                    if (set == null || !set.HasClips || set.clips.Length < 3 || set.clips.Any(c => c == null)) { missing.Add($"{preset} ({family}.{kind}, {layer}): {(set == null ? 0 : set.clips.Length)} takes"); continue; }
                    T.Check(set.clips.All(c => AssetDatabase.GetAssetPath(c).StartsWith(AudioContent.RecordedFolder + "/")), $"{family}.{kind} {layer}: the clips are the recorded ones");
                    seen.Add(new HashSet<AudioClip>(set.clips));
                }
                T.Check(seen.Count < 2 || seen.Zip(seen.Skip(1), (a, b) => !a.SetEquals(b)).All(x => x), $"{family}.{kind}: each layer has its own takes");
            }
        }
        T.Check(missing.Count == 0, "every preset has all six sets of 3+ takes; missing: " + string.Join("; ", missing));
    }

    [Test]
    static void S02_OneShotsAreADPCM_LoopsAreVorbis_AllCompressedInMemory_AndAllOfItFitsThirtyMegabytes()
    {
        NewProject();
        AudioContent.SoundsFile sounds = AudioContent.LoadSounds();
        T.Check(sounds != null && sounds.sounds.Length > 0, "sounds.json is there");
        double bytes = 0;
        foreach (AudioContent.SoundEntry sound in sounds.sounds)
        {
            bool loop = sound.kind == "loop";
            T.Check(loop || sound.kind == "oneshot", $"{sound.id}: kind is oneshot or loop (it is '{sound.kind}')");
            foreach (string file in sound.files)
            {
                string path = $"{AudioContent.RecordedFolder}/{file}";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                T.Check(importer != null, $"{file} is imported");
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (loop) T.Check(settings.compressionFormat == AudioCompressionFormat.Vorbis, $"{file}: a loop is Vorbis (it is {settings.compressionFormat})");
                else T.Check(settings.compressionFormat == AudioCompressionFormat.ADPCM && settings.loadType == AudioClipLoadType.CompressedInMemory,
                    $"{file}: a one-shot is ADPCM and stays so in memory ({settings.compressionFormat}, {settings.loadType})");
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                T.Check(clip != null, $"{file} loads as a clip");
                bytes += clip.length * 44100.0 * 2.0 / (loop ? 10.0 : 3.5) * (sound.stereo ? 2.0 : 1.0);
            }
        }
        T.Note($"estimated memory {bytes / 1048576.0:F1} MB");
        T.Check(bytes <= 30.0 * 1048576.0, $"the recordings need at most 30 MB in memory (estimated {bytes / 1048576.0:F1} MB)");
    }

    [Test]
    static void S03_EveryRecording_HasASourceAndALicence_AndEveryOneThatNeedsCreditIsInCredits()
    {
        NewProject();
        AudioContent.SoundsFile sounds = AudioContent.LoadSounds();
        var credits = AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        T.Check(sounds != null && credits != null, "sounds.json and Credits.asset exist");
        string page = CreditsPanel.Compose(credits);
        var known = sounds.sources.ToDictionary(s => s.id);
        foreach (AudioContent.SoundEntry sound in sounds.sounds)
        {
            T.Check(!string.IsNullOrWhiteSpace(sound.source) && !string.IsNullOrWhiteSpace(sound.licence) && !string.IsNullOrWhiteSpace(sound.credit), $"{sound.id}/{sound.layer}: source, licence and credit given");
            string[] used = sound.source.Split(',').Select(s => s.Trim()).ToArray();
            foreach (string id in used) T.Check(known.ContainsKey(id), $"{sound.id}: source '{id}' is a listed source");
            bool needsCredit = used.Any(id => known[id].licence.StartsWith("CC-BY"));
            T.Check(!needsCredit || sound.licence.StartsWith("CC-BY"), $"{sound.id}: a sound made with a CC BY recording carries CC BY itself");
        }
        foreach (AudioContent.SoundSource source in sounds.sources)
        {
            T.Check(credits.entries.Any(e => e.what == source.name && e.licence == source.licence && !string.IsNullOrWhiteSpace(e.author) && e.source == source.url), $"Credits lists {source.name}");
            if (source.licence.StartsWith("CC-BY")) T.Check(page.Contains(source.name), $"the Credits page names {source.name}");
        }
        T.Check(sounds.sources.Any(s => s.licence.StartsWith("CC-BY")) == page.Contains(Credits.MetaCreditLine), "the Meta line is printed (the Oculus pack is the one CC BY source)");
        var files = sounds.sounds.SelectMany(s => s.files).ToList();
        T.Check(files.Count == files.Distinct().Count(), "no file is listed twice");
        foreach (string wav in Directory.GetFiles(Path.Combine(FakeProject.KitRoot, "Assets", "_Project", "Audio", "Recorded"), "*.wav").Select(Path.GetFileName))
            T.Check(files.Contains(wav), $"{wav} is described in sounds.json");
    }

    // ---------------------------------------------------------------- 9.2: choosing sounds by physics

    [Test]
    static void S04_TheLayerBands_OverlapByFifteenPercent_AndEitherLayerPlaysInsideAnOverlap()
    {
        const float medium = 4f, heavy = 20f;
        T.Check(SoundChoice.PickLayer(1f, medium, heavy, 0.5f) == SoundChoice.Layer.Light, "a light blow is light");
        T.Check(SoundChoice.PickLayer(10f, medium, heavy, 0.5f) == SoundChoice.Layer.Medium, "a middling one is medium");
        T.Check(SoundChoice.PickLayer(60f, medium, heavy, 0.5f) == SoundChoice.Layer.Heavy, "a hard one is heavy");
        T.Check(SoundChoice.PickLayer(medium * 0.84f, medium, heavy, 0.0f) == SoundChoice.Layer.Light, "just under the band, light whatever the draw");
        T.Check(SoundChoice.PickLayer(medium * 1.16f, medium, heavy, 0.99f) == SoundChoice.Layer.Medium, "just over the band, medium whatever the draw");
        T.Check(SoundChoice.PickLayer(heavy * 0.84f, medium, heavy, 0.0f) == SoundChoice.Layer.Medium && SoundChoice.PickLayer(heavy * 1.16f, medium, heavy, 0.99f) == SoundChoice.Layer.Heavy, "and the same round the heavy threshold");
        // inside the overlap at the threshold itself, the draw decides: both layers can play
        T.Check(SoundChoice.PickLayer(medium, medium, heavy, 0.1f) == SoundChoice.Layer.Medium, "at the threshold a low draw gives the upper layer");
        T.Check(SoundChoice.PickLayer(medium, medium, heavy, 0.9f) == SoundChoice.Layer.Light, "and a high draw the lower");
        T.Check(SoundChoice.PickLayer(heavy, medium, heavy, 0.1f) == SoundChoice.Layer.Heavy && SoundChoice.PickLayer(heavy, medium, heavy, 0.9f) == SoundChoice.Layer.Medium, "the same at the heavy threshold");
        // across the band the chance of the upper layer rises with the blow
        int upperAtLow = 0, upperAtHigh = 0;
        for (int i = 0; i < 100; i++)
        {
            float draw = (i + 0.5f) / 100f;
            if (SoundChoice.PickLayer(medium * 0.9f, medium, heavy, draw) == SoundChoice.Layer.Medium) upperAtLow++;
            if (SoundChoice.PickLayer(medium * 1.1f, medium, heavy, draw) == SoundChoice.Layer.Medium) upperAtHigh++;
        }
        T.Check(upperAtLow < 50 && upperAtHigh > 50 && upperAtLow > 10 && upperAtHigh < 90, $"the harder blow takes the upper layer more often ({upperAtLow}% then {upperAtHigh}%)");

        // a layered sound picks its set, and falls back when a layer is empty
        AudioClip Clip(string n) => FakeMedia.Clip(n, 1f);
        var sound = new LayeredSound
        {
            light = new SoundSet { clips = new[] { Clip("l") } }, medium = new SoundSet(), heavy = new SoundSet { clips = new[] { Clip("h") } },
            mediumAt = medium, heavyAt = heavy,
        };
        T.Check(sound.Pick(1f, 0.5f).clips[0].name == "l", "light blow: the light set");
        T.Check(sound.Pick(10f, 0.5f).clips[0].name == "l", "medium blow with no medium takes: the nearest layer that has some (light)");
        T.Check(sound.Pick(60f, 0.5f).clips[0].name == "h", "heavy blow: the heavy set");
        T.Check(new LayeredSound().Pick(5f, 0.5f) == null, "nothing recorded: nothing to play");
    }

    [Test]
    static void S05_Volume_IsOneAtTheLoudImpulse_AndZeroAtAHundredthOfIt()
    {
        T.Check(Mathf.Abs(SoundChoice.Volume(8f, 8f) - 1f) < 1e-5f, "1 at J_loud");
        T.Check(Mathf.Abs(SoundChoice.Volume(0.08f, 8f)) < 1e-5f, "0 at J_loud/100");
        T.Check(Mathf.Abs(SoundChoice.Volume(0.8f, 8f) - 0.5f) < 1e-5f, "0.5 at J_loud/10");
        T.Check(SoundChoice.Volume(80f, 8f) == 1f && SoundChoice.Volume(0.001f, 8f) == 0f && SoundChoice.Volume(0f, 8f) == 0f, "clamped to 0..1");
    }

    [Test]
    static void S06_SmallPiecesRingHigher_WithinTwentyNinePercent_AndHeavyThingsThud()
    {
        float shard = SoundChoice.SizePitch(0.05f, 0.30f, 0.5f), bottle = SoundChoice.SizePitch(0.30f, 0.30f, 0.5f);
        T.Check(shard > bottle, $"a 5 cm shard ({shard:F2}) is pitched higher than a 30 cm bottle ({bottle:F2})");
        T.Check(Mathf.Abs(bottle - 1f) < 1e-5f, "the reference size plays at its own pitch (with a middle draw)");
        for (int i = 0; i <= 10; i++)
            foreach (float size in new[] { 0.001f, 0.02f, 0.05f, 0.3f, 1f, 3f, 20f })
            {
                float p = SoundChoice.SizePitch(size, 0.3f, i / 10f);
                T.Check(p >= 0.71f - 1e-5f && p <= 1.29f + 1e-5f, $"size {size} m, draw {i / 10f:F1}: pitch {p:F3} is within ±29%");
            }
        T.Check(!SoundChoice.HeavyThud(4.99f) && SoundChoice.HeavyThud(5f) && SoundChoice.HeavyThud(9f), "a thud from 5 kg up");
    }

    [Test]
    static void S07_SteelOnRubber_SoundsMostlyAsSteel()
    {
        SoundChoice.SurfaceMix(0.95f, 0.3f, out float steel, out float rubber);
        T.Check(steel == 1f && rubber < 0.4f, $"steel 1, rubber {rubber:F2}");
        SoundChoice.SurfaceMix(0.3f, 0.95f, out float mat, out float floor);
        T.Check(floor == 1f && mat < 0.4f, "and the other way round: the hard side is the loud one");
        SoundChoice.SurfaceMix(0.8f, 0.8f, out float a, out float b);
        T.Check(a == 1f && b == 1f, "equals are equal");
        SoundChoice.SurfaceMix(0f, 0f, out float c, out float d);
        T.Check(c == 1f && d == 1f, "two nothings don't divide by zero");
    }

    [Test]
    static void S08_RollingSlidingAndNeither_ClassifyCorrectly()
    {
        T.Check(SoundChoice.Classify(0.01f, 1.5f) == SoundChoice.ContactMotion.Rolling, "no slip, turning: rolling");
        T.Check(SoundChoice.Classify(0.5f, 1.5f) == SoundChoice.ContactMotion.Sliding, "slipping fast: sliding");
        T.Check(SoundChoice.Classify(0.5f, 0f) == SoundChoice.ContactMotion.Sliding, "slipping fast without turning: sliding");
        T.Check(SoundChoice.Classify(0.01f, 0.01f) == SoundChoice.ContactMotion.None, "at rest: neither");
        T.Check(SoundChoice.Classify(0.1f, 1f) == SoundChoice.ContactMotion.None, "in between: neither");
    }

    [Test]
    static void S09_DistanceDullsTheSound_AndAddsTheRoom_AndNeverTheOtherWay()
    {
        T.Check(Mathf.Abs(SoundChoice.LowPassCutoff(1f) - 22000f) < 1f && Mathf.Abs(SoundChoice.LowPassCutoff(0.2f) - 22000f) < 1f, "22 kHz at 1 m and nearer");
        T.Check(Mathf.Abs(SoundChoice.LowPassCutoff(15f) - 5000f) < 1f && Mathf.Abs(SoundChoice.LowPassCutoff(40f) - 5000f) < 1f, "5 kHz at 15 m and further");
        T.Check(Mathf.Abs(SoundChoice.ReverbMix(1f) - 0.1f) < 1e-4f && Mathf.Abs(SoundChoice.ReverbMix(15f) - 0.8f) < 1e-4f, "reverb 0.1 at 1 m, 0.8 at 15 m");
        float lastCut = float.MaxValue, lastMix = -1f;
        for (float d = 0f; d <= 30f; d += 0.25f)
        {
            float cut = SoundChoice.LowPassCutoff(d), mix = SoundChoice.ReverbMix(d);
            T.Check(cut <= lastCut + 1e-3f, $"the cutoff never rises with distance (at {d} m)");
            T.Check(mix >= lastMix - 1e-6f, $"the reverb mix only ever rises (at {d} m)");
            lastCut = cut;
            lastMix = mix;
        }
    }

    [Test]
    static void S10_AQuietSoundFarAway_IsNotPlayed()
    {
        T.Check(!SoundChoice.Audible(0.05f, 10f), "0.05 loud at 10 m is under 0.01");
        T.Check(SoundChoice.Audible(0.05f, 4f), "at 4 m it is just heard");
        T.Check(SoundChoice.Audible(1f, 50f), "a full-volume crash carries 50 m");
        T.Check(SoundChoice.Audible(0.011f, 0.2f) && !SoundChoice.Audible(0.009f, 0.2f), "nearer than a metre counts as a metre");
    }

    // ---------------------------------------------------------------- 9.3: voices, loops and the room

    static SoundSet Takes(string name, float seconds) => new SoundSet { clips = new[] { FakeMedia.Clip(name, seconds) } };

    internal static IEnumerable<AudioSource> Pooled(ImpactAudio audio) => Sim.FindAll<AudioSource>().Where(s => s.transform.parent == audio.transform);

    /// <summary>A round body that reports a rolling contact, as the physics engine would each step.</summary>
    static RealBody MakeRoller(string name, float radius, SoundSet loop, SoundSet thump)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = new Vector3(0f, radius, 1f);
        go.AddComponent<SphereCollider>().radius = radius;
        Rigidbody rigidbody = go.AddComponent<Rigidbody>();
        rigidbody.mass = 1f;
        rigidbody.useGravity = false;
        var body = go.AddComponent<RealBody>();
        body.material = RealMaterial.Glass;
        body.rolls = true;
        body.rollRadius = radius;
        body.rollLoop = loop;
        body.rollThump = thump;
        go.SetActive(true);
        return body;
    }

    /// <summary>One frame of a body rolling along +x at 'speed' m/s without slipping: report the contact, then step.</summary>
    static void RollFrame(RealBody body, float speed, bool touching = true)
    {
        body.Body.linearVelocity = new Vector3(speed, 0f, 0f);
        body.Body.angularVelocity = new Vector3(0f, 0f, -speed / body.rollRadius);
        if (touching) RealWorldPhysics.Instance.ReportRollingContact(body, Vector3.up, 9.81f, RealMaterial.Concrete);
        Sim.Step(Sim.FixedDeltaTime);
    }

    [Test]
    static void S11_ThirtyOneShots_PlayOnAtMostFifteenVoices_ThreeAreKeptForBigLandings_TheLoudestAtTheListenerWin_LoopsHaveTheirOwnSix()
    {
        Room.Build();
        ImpactAudio audio = Sim.FindAll<ImpactAudio>().Single();
        T.Check(audio.oneShotVoices == 18 && audio.loopVoices == 6 && audio.voices == 26, $"18 one-shot + 6 loop + 2 swing = 26 voices ({audio.oneShotVoices}+{audio.loopVoices}, {audio.voices} in all)");
        T.Check(Pooled(audio).Count() == 26, "26 audio sources under the player");
        T.Check(Pooled(audio).All(s => s.GetComponent<AudioLowPassFilter>() != null), "each voice has its distance low-pass filter");

        SoundSet set = Takes("hit", 3f);
        Vector3 near = Room.Cam.transform.position + Vector3.forward;
        FakeMedia.Sounds.Clear();
        for (int i = 0; i < 30; i++) ImpactAudio.Play(set, near, 0.2f + 0.02f * i); // 0.20 up to 0.78
        T.Check(audio.ActiveVoices == 15, $"30 sounds at once: {audio.ActiveVoices} voices busy, not more than 15");
        float[] playing = Pooled(audio).Where(s => s.isPlaying).Select(s => s.volume).OrderBy(v => v).ToArray();
        float expectedQuietest = Mathf.Lerp(0.15f, 1f, 0.2f + 0.02f * 15); // the 15 loudest are #15..#29
        T.Check(playing.Length == 15 && playing[0] > expectedQuietest - 1e-3f, $"the 15 loudest are the ones playing (quietest {playing[0]:F3} vs {expectedQuietest:F3})");

        // 'loudest' means loudest at the listener: far away counts for less
        Sim.Run(3.2f);
        T.Check(audio.ActiveVoices == 0, "all clear");
        for (int i = 0; i < 15; i++) ImpactAudio.Play(set, near, 0.5f);
        int played = FakeMedia.Sounds.Count;
        ImpactAudio.Play(set, Room.Cam.transform.position + Vector3.forward * 12f, 0.9f);
        T.Check(FakeMedia.Sounds.Count == played, "a loud crash 12 m away does not push out sounds at the listener");
        ImpactAudio.Play(set, Room.Cam.transform.position + Vector3.forward * 1.5f, 0.9f);
        T.Check(FakeMedia.Sounds.Count == played + 1, "the same crash 1.5 m away does");

        // loops have voices of their own
        var owners = Enumerable.Range(0, 7).Select(_ => new object()).ToArray();
        Vector3 at = Room.Cam.transform.position + Vector3.forward * 2f;
        int[] handles = owners.Take(6).Select(o => ImpactAudio.RequestLoop(o, Takes("roll", 2f), at, 0.5f, 1f)).ToArray();
        T.Check(handles.All(h => h >= 0) && handles.Distinct().Count() == 6, "six loops get six voices");
        T.Check(ImpactAudio.RequestLoop(owners[6], Takes("roll", 2f), at, 0.2f, 1f) < 0, "a seventh, quieter loop is turned away");
        int stolen = ImpactAudio.RequestLoop(owners[6], Takes("roll", 2f), at, 0.9f, 1f);
        T.Check(stolen >= 0, "a seventh, louder loop takes over the quietest");
        T.Check(audio.ActiveVoices == 21, $"loops never took one-shot voices: {audio.ActiveVoices} busy, the swing's 2 and the big landings' 3 still free");
    }

    [Test]
    static void S12_ARollingBottle_GetsALoop_ThatFollowsItsSpeed_FadesInAndOutOver150ms()
    {
        Room.Build();
        ImpactAudio audio = Sim.FindAll<ImpactAudio>().Single();
        RealBody bottle = MakeRoller("Bottle", 0.04f, Takes("roll", 3f), null);
        Sim.Step();

        AudioSource Loop() => Pooled(audio).FirstOrDefault(s => s.loop && s.isPlaying);
        T.Check(Loop() == null, "nothing rolling, no loop");

        RollFrame(bottle, 1f);
        AudioSource loop = Loop();
        T.Check(loop != null && loop.clip.name == "roll", "a rolling bottle starts its loop");
        T.Check(loop.volume < 0.15f, $"it starts silent and fades in ({loop.volume:F2})");
        for (int i = 0; i < 5; i++) RollFrame(bottle, 1f);
        float halfway = loop.volume;
        for (int i = 0; i < 10; i++) RollFrame(bottle, 1f);
        float full = loop.volume, pitchSlow = loop.pitch;
        T.Check(halfway > 0.2f * full && halfway < 0.8f * full, $"about 70 ms in it is part way ({halfway:F2} of {full:F2})");
        T.Check(full > 0.4f && full < 0.6f, $"a metre a second is half volume ({full:F2})");
        T.Near(loop.transform.position.y, 0.04f, 0.2f, "the loop sits with the bottle");

        for (int i = 0; i < 16; i++) RollFrame(bottle, 2.5f);
        T.Check(loop.volume > full + 0.2f && loop.pitch > pitchSlow + 0.05f, $"faster is louder ({loop.volume:F2}) and higher ({loop.pitch:F2} vs {pitchSlow:F2})");

        // it stops rolling: out over 150 ms
        for (int i = 0; i < 6; i++) RollFrame(bottle, 0f, touching: false);
        T.Check(loop.isPlaying && loop.volume > 0.05f && loop.volume < full * 2f, "after about 70 ms it is part way down");
        for (int i = 0; i < 10; i++) RollFrame(bottle, 0f, touching: false);
        T.Check(!loop.isPlaying && audio.ActiveVoices == 0, "after 150 ms the loop is over and its voice is free");
    }

    [Test]
    static void S13_ASecondSoundFromTheSameObjectWithin60ms_IsDropped()
    {
        Room.Build();
        var thing = new GameObject("Bottle");
        var other = new GameObject("Plate");
        T.Check(ImpactAudio.TryClaim(thing), "the first sound is allowed");
        Sim.Step(Sim.FixedDeltaTime);
        T.Check(!ImpactAudio.TryClaim(thing), "11 ms later, the same object is turned away");
        T.Check(ImpactAudio.TryClaim(other), "another object is not");
        Sim.Run(0.07f);
        T.Check(ImpactAudio.TryClaim(thing), "70 ms later it is allowed again");
        T.Check(ImpactAudio.TryClaim(null), "no source: never limited");
        T.Check(ImpactAudio.TryClaim(null), "(still never limited)");

        // PlayLayered goes through the same gate
        Vector3 near = Room.Cam.transform.position + Vector3.forward;
        var sound = new LayeredSound { light = Takes("l", 0.5f), medium = Takes("m", 0.5f), heavy = Takes("h", 0.5f), mediumAt = 3f, heavyAt = 12f };
        Sim.Run(0.1f);
        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, near, 5f, 0.3f, 0.5f, thing);
        ImpactAudio.PlayLayered(sound, near, 5f, 0.3f, 0.5f, thing);
        T.Check(FakeMedia.Sounds.Count == 1, $"two blows on one object in one frame make one sound ({FakeMedia.Sounds.Count})");
        ImpactAudio.PlayLayered(sound, near, 5f, 0.3f, 0.5f, other);
        T.Check(FakeMedia.Sounds.Count == 2, "a blow on another object sounds");
    }

    [Test]
    static void S13B_PlayLayered_PicksTheLayerAndTheVolume_ByTheBlow_AndThePitchBySize()
    {
        Room.Build();
        Vector3 near = Room.Cam.transform.position + Vector3.forward;
        var sound = new LayeredSound { light = Takes("l", 0.2f), medium = Takes("m", 0.2f), heavy = Takes("h", 0.2f), mediumAt = 3f, heavyAt = 12f };
        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, near, 0.5f, 0.3f, 0.5f, null);
        Sim.Run(0.3f);
        ImpactAudio.PlayLayered(sound, near, 100f, 0.3f, 0.5f, null);
        Sim.Run(0.3f);
        T.Check(FakeMedia.Sounds.Count == 2 && FakeMedia.Sounds[0].clip.name == "l" && FakeMedia.Sounds[1].clip.name == "h", "a tap plays the light recording and a blow the heavy one");
        T.Check(FakeMedia.Sounds[1].volume > FakeMedia.Sounds[0].volume, "and louder");

        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, near, 12f, 0.05f, 0.5f, null);
        Sim.Run(0.3f);
        ImpactAudio.PlayLayered(sound, near, 12f, 0.6f, 0.5f, null);
        Sim.Run(0.3f);
        T.Check(FakeMedia.Sounds[0].pitch > FakeMedia.Sounds[1].pitch + 0.1f, $"a 5 cm shard rings higher ({FakeMedia.Sounds[0].pitch:F2}) than a 60 cm piece ({FakeMedia.Sounds[1].pitch:F2})");

        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, near, 0.02f, 0.3f, 0.5f, null);
        ImpactAudio.PlayLayered(null, near, 5f, 0.3f, 0.5f, null);
        ImpactAudio.PlayLayered(new LayeredSound(), near, 5f, 0.3f, 0.5f, null);
        T.Check(FakeMedia.Sounds.Count == 0, "a blow too gentle to hear, and a sound with no recordings, play nothing");
    }

    [Test]
    static void S17_ABowlingBallRollingTwoMetres_ThumpsOncePerTurn()
    {
        Room.Build();
        const float radius = 0.108f;
        RealBody ball = MakeRoller("Bowling Ball", radius, Takes("rumble", 2f), Takes("thump", 0.3f));
        RealBody bottle = MakeRoller("Bottle", 0.04f, Takes("roll", 2f), null);
        Sim.Step();
        FakeMedia.Sounds.Clear();
        int frames = Mathf.RoundToInt(1f / Sim.FixedDeltaTime); // one second at 2 m/s: two metres
        for (int i = 0; i < frames; i++)
        {
            RollFrame(bottle, 2f);
            RollFrame(ball, 2f);
        }
        int thumps = FakeMedia.Sounds.Count(s => s.clip.name == "thump");
        float turns = 2f / (2f * Mathf.PI * radius);
        T.Check(thumps >= 2 && thumps <= 3, $"2 m at r {radius} is {turns:F2} turns: {thumps} thumps");
        T.Check(FakeMedia.Sounds.Count(s => s.clip.name == "rumble") >= 1 && FakeMedia.Sounds.Count(s => s.clip.name == "roll") >= 1, "both still have their rolling loops");
        T.Note($"{thumps} thumps in {turns:F2} turns");
    }

    [Test]
    static void S18_TheRoom_HasAReverbZone_AndALoopingRoomTone()
    {
        Room.Build();
        AudioReverbZone zone = Sim.FindAll<AudioReverbZone>().Single();
        Vector3 farCorner = new Vector3(3.9f, 3f, 3.9f);
        float reach = Vector3.Distance(zone.transform.position, new Vector3(-3.9f, 0f, -3.9f));
        reach = Mathf.Max(reach, Vector3.Distance(zone.transform.position, farCorner));
        T.Check(zone.minDistance >= reach, $"the zone's full-strength radius ({zone.minDistance:F1} m) reaches the farthest corner ({reach:F1} m)");
        T.Check(zone.maxDistance > zone.minDistance && zone.reverbPreset == AudioReverbPreset.Room, "it fades out beyond the room, and is the 'Room' preset");

        AudioSource tone = Sim.FindAll<AudioSource>().Single(s => s.loop && s.spatialBlend == 0f && !s.name.StartsWith("Calm "));
        T.Check(tone.playOnAwake && tone.clip != null && tone.volume > 0f && tone.volume < 0.5f, "a quiet 2D looping source starts with the game");
        T.Check(tone.clip.name.StartsWith("room_tone"), $"it plays the recorded room tone ({tone.clip.name})");
    }

    // ---------------------------------------------------------------- 9.4: wiring sounds to breaks, falls, weapons

    static LayeredSound ThreeLayers(string light, string medium, string heavy, float mediumAt = 3f, float heavyAt = 12f)
        => new LayeredSound { light = Takes(light, 0.4f), medium = Takes(medium, 0.4f), heavy = Takes(heavy, 0.4f), mediumAt = mediumAt, heavyAt = heavyAt };

    static IEnumerable<string> Heard() => FakeMedia.Sounds.Select(x => x.clip.name);

    [Test]
    static void S14_ABreak_HasThreeLayers_CrackBodyAndDebris_AndDebrisIsCapped()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        BreakableMaterialProfile glass = bottle.profile;
        glass.breakLayers= ThreeLayers("crack", "body_medium", "body_big");
        glass.breakSounds = new SoundSet();
        glass.hitSounds = new SoundSet();
        glass.debrisSounds = new SoundSet();
        glass.landingSounds = Takes("landing", 0.05f);
        Vector3 at = Room.Cam.transform.position + Vector3.forward * 1.5f;

        void Play(BreakKind kind)
        {
            Sim.Run(0.3f);
            FakeMedia.Sounds.Clear();
            glass.PlayBreak(kind, at, 8f);
        }
        Play(BreakKind.Chip);
        T.Check(Heard().SequenceEqual(new[] { "crack" }), $"a chip is only the crack ({string.Join(",", Heard())})");
        Play(BreakKind.Split);
        T.Check(Heard().OrderBy(n => n).SequenceEqual(new[] { "body_medium", "crack" }), $"a split is the crack and a medium body ({string.Join(",", Heard())})");
        Play(BreakKind.Shatter);
        T.Check(Heard().OrderBy(n => n).SequenceEqual(new[] { "body_big", "crack" }), $"a shatter is the crack and the big body ({string.Join(",", Heard())})");
        Play(BreakKind.Crack);
        T.Check(!Heard().Any(), "a crack in the glue that breaks nothing off makes no break sound of its own");

        // a real smash: the swing breaks the bottle and the sounds come out of the layers
        Sim.Run(0.3f);
        FakeMedia.Sounds.Clear();
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        Room.SwingOnce(1f);
        T.Check(bottle.IsBroken, "the bottle broke");
        T.Check(Heard().Contains("crack") && (Heard().Contains("body_big") || Heard().Contains("body_medium")), $"its break played the crack and a body ({string.Join(",", Heard().Distinct())})");

        // debris landings are capped at 8 a second for each piece group
        Fragment shard = Sim.FindAll<Fragment>().First(f => f.gameObject.activeInHierarchy && f.Group != null);
        Collider floor = Sim.Find("Floor (concrete)").GetComponent<Collider>();
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        for (int i = 0; i < 100; i++) // 100 touchdowns in a second and a quarter
        {
            FakePhysics.SendCollisionEnter(shard.PieceCollider, floor, shard.transform.position, Vector3.up, Vector3.down * 3f, Vector3.up * 0.4f);
            Sim.Step(0.0125f);
        }
        int landings = FakeMedia.Sounds.Count(x => x.clip.name == "landing");
        T.Check(landings >= 5 && landings <= 10, $"100 touchdowns in 1.25 s make {landings} landings, no more than 8 a second");
        T.Check(FakeMedia.Sounds.Where(x => x.clip.name == "landing").All(x => x.pitch > 0.6f && x.pitch < 1.5f), "each pitched by its size");
    }

    [Test]
    static void S15_WithoutTheRecordings_SetupUsesTheSynthesizedSounds_WarnsOnce_AndFillsInTheRecordingsLater()
    {
        Sim.Reset();
        FakeProject.Reset();
        var recorded = FakeProject.Assets.Where(a => a.Key.StartsWith(AudioContent.RecordedFolder + "/")).ToList();
        T.Check(recorded.Count > 300, $"the kit ships its recordings ({recorded.Count} files)");
        foreach (var entry in recorded) FakeProject.Assets.Remove(entry.Key);

        RageRoomSetup.SetupProject(false);
        BreakableMaterialProfile glass = DefaultContent.Profile(DefaultContent.Glass);
        T.Check(glass.breakSounds.HasClips && glass.hitSounds.HasClips && glass.debrisSounds.HasClips, "every preset still has the 3.2 synthesized sounds");
        T.Check(!glass.hitLayers.HasClips && !glass.breakLayers.HasClips, "and no recorded layers yet");
        int warnings = Sim.Warnings.Count(w => w.Contains("recorded sounds"));
        T.Check(warnings == 1, $"one warning says the recorded sounds are missing ({warnings})");
        RageRoomSetup.SetupProject(false);
        T.Check(Sim.Warnings.Count(w => w.Contains("recorded sounds")) == 2, "(each Setup says so once)");

        foreach (var entry in recorded) FakeProject.Assets[entry.Key] = entry.Value;
        RageRoomSetup.SetupProject(false);
        foreach (string preset in new[] { "Glass", "Ceramic", "Porcelain_Heavy", "Wood_Light", "Wood_Heavy", "Electronics", "Terracotta", "Laminated_Glass",
                                         "Metal", "Stone", "Food", "Plastic", "Cardboard", "Polycarbonate", "PapierMache" })
        {
            BreakableMaterialProfile p = DefaultContent.Profile(preset);
            T.Check(p.hitLayers.light.HasClips && p.hitLayers.medium.HasClips && p.hitLayers.heavy.HasClips, $"{preset}: recorded hit layers");
            T.Check(p.breakLayers.light.HasClips && p.breakLayers.medium.HasClips && p.breakLayers.heavy.HasClips, $"{preset}: recorded break layers");
            T.Check(p.landingSounds.HasClips, $"{preset}: recorded landings");
            T.Check(p.hitLayers.thud.HasClips, $"{preset}: a thud for the heavy ones");
        }
        T.Check(DefaultContent.Profile(DefaultContent.Glass).hitLayers.heavyAt == DefaultContent.Profile(DefaultContent.Glass).loudImpulse, "the heavy layer starts at the preset's loud impulse");
        int count = Sim.Warnings.Count(w => w.Contains("recorded sounds"));
        RageRoomSetup.SetupProject(false);
        T.Check(Sim.Warnings.Count(w => w.Contains("recorded sounds")) == count, "with the recordings in, no more warnings");

        // what you chose stays: a preset whose layers you emptied on purpose... is refilled only until it is marked done
        BreakableMaterialProfile glass2 = DefaultContent.Profile(DefaultContent.Glass);
        var mine = FakeMedia.Clip("mine", 1f);
        glass2.hitLayers.light = new SoundSet { clips = new[] { mine } };
        RageRoomSetup.SetupProject(false);
        T.Check(glass2.hitLayers.light.clips.Single() == mine, "your own clip in a slot stays");
    }

    [Test]
    static void S16_TheFryingPan_RingsEveryTime_AndBoingsOnlyOnSolidHitsToRoundThings()
    {
        Room.Build();
        MeleeWeapon pan = Room.Hand("frying_pan");
        pan.voice = null; // the shared sounds, as a weapon without its own plays them
        pan.ownHit = new LayeredSound();
        pan.impactSounds = Takes("ring", 0.3f);
        pan.boingSounds = Takes("boing", 0.3f);
        pan.loudImpulse = 20f;
        Breakable plate = Room.Get("Dinner Plate");
        Breakable melon = Room.Get("Wine Bottle"); // stands in for a round thing
        melon.round = true;
        T.Check(!plate.round, "a plate is not round-tagged");
        Vector3 at = Room.Cam.transform.position + Vector3.forward * 1.5f;

        int Count(string name) => FakeMedia.Sounds.Count(x => x.clip.name == name);
        void Hit(Breakable target, float impulse)
        {
            Sim.Run(0.3f);
            FakeMedia.Sounds.Clear();
            pan.PlayHitSounds(target, target.GetComponentInChildren<Collider>(), at, Vector3.up, impulse, 0f);
        }
        Hit(melon, 10f);
        T.Check(Count("ring") == 1 && Count("boing") == 1, "a solid hit (half of loud) to a round thing: ring and boing");
        Hit(melon, 5f);
        T.Check(Count("ring") == 1 && Count("boing") == 0, "a soft one (a quarter) rings only");
        Hit(plate, 15f);
        T.Check(Count("ring") == 1 && Count("boing") == 0, "a hard hit to a plate rings, never boings");
        FeelSettings.ComicSoundsEnabled = false;
        Hit(melon, 15f);
        T.Check(Count("ring") == 1 && Count("boing") == 0, "with comic sounds off: only the ring");
        FeelSettings.ComicSoundsEnabled = true;
        Hit(melon, 15f);
        T.Check(Count("boing") == 1, "and back on");
        T.Check(FeelSettings.ComicSoundsEnabled, "(the setting is on by default)");
        FeelSettings.ResetToDefaults();
    }

    [Test]
    static void S19_BothSidesOfAContactSound_AndHeavyThingsThud_AndInaudibleOnesAreSkipped()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        BreakableMaterialProfile glass = bottle.profile;
        glass.hitLayers= ThreeLayers("glass_hit", "glass_hit", "glass_hit");
        glass.hitSounds = new SoundSet();
        glass.breakLayers = new LayeredSound();
        ImpactSurface floor = Sim.Find("Floor (concrete)").GetComponent<ImpactSurface>();
        floor.hitLayers= ThreeLayers("floor_hit", "floor_hit", "floor_hit");

        float Level(float volume) => (volume - 0.15f) / 0.85f; // PlayInternal maps loudness to 0.15..1
        float DropOn(float surfaceHardness, float height)
        {
            floor.hardness = surfaceHardness;
            Sim.Run(0.5f);
            FakeMedia.Sounds.Clear();
            FakePhysics.Drop(bottle.Body, floor.GetComponent<Collider>(), height);
            T.Check(!bottle.IsBroken, "(a short drop doesn't break it)");
            T.Check(Heard().Contains("glass_hit") && Heard().Contains("floor_hit"), $"both sides sound ({string.Join(",", Heard())})");
            float g = Level(FakeMedia.Sounds.First(x => x.clip.name == "glass_hit").volume), f = Level(FakeMedia.Sounds.First(x => x.clip.name == "floor_hit").volume);
            return g / f;
        }
        SoundChoice.SurfaceMix(glass.hardness, 1f, out float gGlass, out float gConcrete);
        float onConcrete = DropOn(1f, 0.3f);
        T.Check(Mathf.Abs(onConcrete - gGlass / gConcrete) < 0.1f, $"on concrete the sides follow SurfaceMix: glass/floor {onConcrete:F2} vs {gGlass / gConcrete:F2}");
        Sim.Run(0.6f);
        bottle.transform.position += Vector3.up * 0.4f;
        SoundChoice.SurfaceMix(glass.hardness, 0.6f, out float gGlass2, out float gSoft);
        float onSoft = DropOn(0.6f, 0.3f);
        T.Check(onSoft > 1.2f && Mathf.Abs(onSoft - gGlass2 / gSoft) < 0.1f, $"on a softer surface (like the rubber mats) the glass is louder than the surface: {onSoft:F2}x vs {gGlass2 / gSoft:F2}");

        // heavy things thud
        Vector3 near = Room.Cam.transform.position + Vector3.forward;
        var sound= ThreeLayers("l", "m", "h");
        sound.thud = Takes("thud", 0.5f);
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, near, 8f, 0.4f, 9f, null);
        T.Check(Heard().Contains("thud"), "a 9 kg television landing adds the thud");
        Sim.Run(0.3f);
        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, near, 8f, 0.2f, 0.5f, null);
        T.Check(!Heard().Contains("thud") && Heard().Contains("m"), "a 0.5 kg bottle does not");

        // too quiet to hear from here
        Sim.Run(0.3f);
        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, Room.Cam.transform.position + Vector3.forward * 20f, 0.24f, 0.2f, 0.5f, null); // volume 0.15, 20 m
        T.Check(FakeMedia.Sounds.Count == 0, "a faint sound 20 m away is not played at all");
        ImpactAudio.PlayLayered(sound, Room.Cam.transform.position + Vector3.forward * 1f, 0.24f, 0.2f, 0.5f, null);
        T.Check(FakeMedia.Sounds.Count == 1, "the same sound beside you is");
    }

    [Test]
    static void S20_Weapons_Whoosh_ByTheSwing_TheirOwnMaterial_Slice_Scrape_AndTheChopThunk()
    {
        Room.Build();
        MeleeWeapon bat = Room.Hand("baseball_bat");
        bat.voice = null; // the shared sounds, as a weapon without its own plays them (S31 on: the weapons' own)
        SoundSet loops = SoftSounds.Bank.swingLow;
        SoftSounds.Bank.swingLow = new SoundSet(); // the recordings are what a project without the swing loops plays (S25-S28 test the loops)
        bat.swingSounds = new SoundSet();
        bat.whoosh= ThreeLayers("w_light", "w_medium", "w_heavy", mediumAt: 0.6f, heavyAt: 0.85f);
        Room.Equip("baseball_bat");
        FakeMedia.Sounds.Clear();
        Room.StandAndAim(new Vector3(0f, 1.5f, 6f), 2f); // swing at nothing
        Room.SwingOnce(0f);
        string slow = Heard().FirstOrDefault(n => n.StartsWith("w_"));
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        Room.SwingOnce(1.5f);
        string fast = Heard().FirstOrDefault(n => n.StartsWith("w_"));
        T.Check(slow == "w_light" && fast == "w_heavy", $"a lazy swing whooshes light ({slow}), a full one heavy ({fast})");
        SoftSounds.Bank.swingLow = loops;

        // the weapon's own material, by how hard
        bat.impactSounds = new SoundSet();
        bat.ownHit= ThreeLayers("own_light", "own_medium", "own_heavy", mediumAt: 3f, heavyAt: 12f);
        bat.loudImpulse = 20f;
        Vector3 at = Room.Cam.transform.position + Vector3.forward * 1.5f;
        Breakable plate = Room.Get("Dinner Plate");
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        bat.PlayHitSounds(plate, plate.GetComponentInChildren<Collider>(), at, Vector3.up, 20f, 0f);
        T.Check(Heard().Contains("own_heavy"), $"a hard hit rings its heavy layer ({string.Join(",", Heard())})");

        // a glancing hit that drags along something hard scrapes; a square one doesn't
        bat.scrapeSounds = Takes("scrape", 0.3f);
        Collider wall = Sim.Find("Steel Throwing Wall").GetComponent<Collider>();
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        bat.PlayHitSounds(null, wall, at, Vector3.back, 2f, 4f);
        T.Check(Heard().Contains("scrape"), "a glancing drag along the steel wall scrapes");
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        bat.PlayHitSounds(null, wall, at, Vector3.back, 15f, 0.2f);
        T.Check(!Heard().Contains("scrape"), "a square hit does not");

        // the chop thunk
        bat.chopSounds = Takes("chop", 0.3f);
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        bat.PlayChopThunk(at, 10f);
        T.Check(Heard().Contains("chop"), "a chop that sticks thunks");

        // a blade drawn through fruit
        X_Calibration.Begin();
        Breakable apple = X_Calibration.SpawnBreakable("food_apple_01");
        apple.profile.cutSounds = Takes("slice", 0.3f);
        Bounds b = apple.GetComponentsInChildren<Collider>().Select(x => x.bounds).Aggregate((p, x) => { p.Encapsulate(x); return p; });
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        var req = new CutRequest { point = b.center, planeNormal = Vector3.right, bladeVelocity = Vector3.forward * 20f, effectiveMass = 0.5f, swingId = 1 };
        T.Check(apple.Cut(req, out CutResult r) && r.cut, "(the apple is cut)");
        T.Check(Heard().Contains("slice"), "the cut slices");
    }

    // ---- soft sounds (Part 2, Task 3.3) --------------------------------------------------------------------------

    internal static readonly (string id, int takes, string kind)[] SoftSets =
    {
        ("fabric.rip_short", 3, "oneshot"), ("fabric.rip_medium", 3, "oneshot"), ("fabric.rip_long", 3, "oneshot"),
        ("soft.thump", 3, "oneshot"), ("stuffing.puff", 3, "oneshot"), ("cloth.swish", 3, "oneshot"),
        ("rope.creak", 2, "loop"), ("chain.clank", 3, "oneshot"), ("candy.rattle", 3, "oneshot"),
        ("sand.pour", 1, "loop"), ("papier.crack", 3, "oneshot"),
    };

    /// <summary>A bank of one stand-in clip per set, named after the set.</summary>
    internal static SoftSoundBank FakeSoftBank()
    {
        var bank = ScriptableObject.CreateInstance<SoftSoundBank>();
        bank.ripShort = Takes("rip_short", 0.2f); bank.ripMedium = Takes("rip_medium", 0.5f); bank.ripLong = Takes("rip_long", 1.0f);
        bank.thump = Takes("thump", 0.3f); bank.puff = Takes("puff", 0.4f); bank.swish = Takes("swish", 0.4f);
        bank.creak = Takes("creak", 3f); bank.clank = Takes("clank", 0.3f); bank.rattle = Takes("rattle", 0.5f);
        bank.pour = Takes("pour", 3f); bank.crack = Takes("crack", 0.4f);
        return bank;
    }

    internal static List<FakeMedia.Played> PlayedNamed(string prefix) => FakeMedia.Sounds.Where(p => p.clip != null && p.clip.name.StartsWith(prefix)).ToList();

    [Test]
    static void S21_EverySoftSoundSet_IsRecorded_WithItsTakes_AndTheBankHasThemAll_AndAllAudioFitsThirtyMegabytes()
    {
        NewProject();
        AudioContent.SoundsFile sounds = AudioContent.LoadSounds();
        T.Check(sounds != null, "sounds.json is there");
        if (sounds == null) return;
        foreach (var (id, takes, kind) in SoftSets)
        {
            AudioContent.SoundEntry e = sounds.sounds.FirstOrDefault(x => x.id == id);
            T.Check(e != null, $"{id} is in sounds.json");
            if (e == null) continue;
            T.Check(e.files.Length == takes, $"{id}: {takes} takes (has {e.files.Length})");
            T.Check(e.kind == kind, $"{id}: a {kind} (is {e.kind})");
            T.Check(e.licence == "CC0-1.0" || e.licence == "CC-BY-4.0", $"{id}: has a licence ({e.licence})");
        }
        SoftSoundBank bank = AudioContent.EnsureSoftSounds();
        T.Check(bank != null && AssetDatabase.GetAssetPath(bank) == AudioContent.SoftSoundsPath, $"setup saves the bank at {AudioContent.SoftSoundsPath}");
        if (bank != null)
            foreach (var (name, set) in new[] { ("ripShort", bank.ripShort), ("ripMedium", bank.ripMedium), ("ripLong", bank.ripLong), ("thump", bank.thump),
                         ("puff", bank.puff), ("swish", bank.swish), ("creak", bank.creak), ("clank", bank.clank), ("rattle", bank.rattle), ("pour", bank.pour), ("crack", bank.crack),
                         ("swingLow", bank.swingLow), ("swingEdge", bank.swingEdge) })
                T.Check(set != null && set.HasClips, $"the bank's {name} has its recordings");
        T.Check(bank != null && Resources.Load<SoftSoundBank>(SoftSounds.ResourceName) == bank, "Resources.Load finds the bank");
        T.Check(AudioContent.SoftSoundsPath.Contains("/Resources/") && AudioContent.SoftSoundsPath.EndsWith("/" + SoftSounds.ResourceName + ".asset"),
            "the bank sits where Resources.Load finds it in any room");
        double bytes = 0;
        foreach (AudioContent.SoundEntry sound in sounds.sounds)
            foreach (string file in sound.files)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioContent.RecordedFolder}/{file}");
                if (clip != null) bytes += clip.length * 44100.0 * 2.0 / (sound.kind == "loop" ? 10.0 : 3.5) * (sound.stereo ? 2.0 : 1.0);
            }
        foreach (string path in Directory.GetFiles(Path.Combine(FakeProject.KitRoot, "Assets", "_Project", "Audio"), "*.wav", SearchOption.AllDirectories))
        {
            string asset = Path.GetRelativePath(FakeProject.KitRoot, path).Replace('\\', '/');
            if (asset.StartsWith(AudioContent.RecordedFolder + "/")) continue;
            if (asset.StartsWith(AudioContent.CalmFolder + "/")) continue; // one at a time in memory: S66
            var importer = (AudioImporter)AssetImporter.GetAtPath(asset);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(asset);
            bytes += clip.length * 44100.0 * 2.0 / (importer.defaultSampleSettings.loadType == AudioClipLoadType.DecompressOnLoad ? 1.0 : 3.5); // unpacked = its full size
        }
        T.Note($"all sounds: estimated {bytes / 1048576.0:F1} MB in memory");
        T.Check(bytes <= 30.0 * 1048576.0, $"all audio fits 30 MB ({bytes / 1048576.0:F1} MB)");
    }

    [Test]
    static void S22_Rip_PicksShortMediumOrLong_ByTheTearLength_AndLongerIsLouder()
    {
        Sim.Reset();
        Z_Soft.Play();
        SoftSounds.Bank = FakeSoftBank();
        var cases = new (float length, string clip)[] { (0.05f, "rip_short"), (0.149f, "rip_short"), (0.15f, "rip_medium"), (0.49f, "rip_medium"), (0.5f, "rip_long"), (1.2f, "rip_long") };
        var volumes = new List<float>();
        foreach (var (length, clip) in cases)
        {
            int before = FakeMedia.Sounds.Count;
            SoftSounds.Rip(new Vector3(0f, 1.5f, 0f), length);
            Sim.Step();
            List<FakeMedia.Played> got = FakeMedia.Sounds.Skip(before).Where(p => p.clip.name.StartsWith("rip_")).ToList();
            T.Check(got.Count == 1 && got[0].clip.name == clip, $"a {length:F3} m tear plays {clip} (played {string.Join(", ", got.Select(g => g.clip.name))})");
            if (got.Count == 1) volumes.Add(got[0].volume);
        }
        T.Check(volumes.Count == cases.Length && volumes.Zip(volumes.Skip(1), (a, b) => b >= a).All(x => x) && volumes[volumes.Count - 1] > volumes[0] + 0.2f,
            $"longer tears are louder ({string.Join(", ", volumes.Select(v => v.ToString("F2")))})");
        int n = FakeMedia.Sounds.Count;
        SoftSounds.Rip(Vector3.zero, 0f);
        Sim.Step();
        T.Check(FakeMedia.Sounds.Count == n, "a tear of no length is silent");
    }

    [Test]
    static void S23_PourLoop_FollowsTheFlow_SilentAtZero_AndIsReleasedWhenTheFlowStops()
    {
        Sim.Reset();
        Z_Soft.Play();
        SoftSounds.Bank = FakeSoftBank();
        ImpactAudio audio = ImpactAudio.Instance;
        var bag = new object();
        AudioSource Loop() => Pooled(audio).FirstOrDefault(s => s.loop && s.isPlaying && s.clip != null && s.clip.name == "pour");
        T.Check(SoftSounds.PourLoop(bag, Vector3.zero, 0f) == -1 && Loop() == null, "no flow, no sound");
        int handle = -1;
        for (int i = 0; i < 20; i++) { handle = SoftSounds.PourLoop(bag, Vector3.zero, 0.2f); Sim.Step(); }
        AudioSource loop = Loop();
        T.Check(handle >= 0 && loop != null, "a trickle starts the pour loop");
        float trickle = loop != null ? loop.volume : 0f;
        for (int i = 0; i < 20; i++) { SoftSounds.PourLoop(bag, Vector3.zero, 1.5f); Sim.Step(); }
        float gush = loop != null ? loop.volume : 0f;
        T.Check(trickle > 0.02f && gush > trickle * 1.5f, $"more sand is louder (trickle {trickle:F2}, gush {gush:F2})");
        T.Check(SoftSounds.PourLoop(bag, Vector3.zero, 1.5f) == handle, "the same owner keeps its loop");
        SoftSounds.PourLoop(bag, Vector3.zero, 0f);
        for (int i = 0; i < 20; i++) Sim.Step();
        T.Check(Loop() == null && audio.ActiveVoices == 0, "when the flow stops the loop is released");
    }

    [Test]
    static void S24_AKatanaTear_PlaysOneRipSizedByTheTear_AndABatThroughTheCurtain_Swishes()
    {
        Sim.Reset();
        SoftCloth curtain = Z_Soft.NewCurtain("curtain", new Vector3(0f, 2.2f, 0f));
        MeleeWeapon katana = Z_Soft.Tool("katana", blade: true);
        Z_Soft.Play();
        SoftSounds.Bank = FakeSoftBank();
        Sim.Run(2f);
        var lengths = new List<float>();
        System.Action<Vector3, float> onRip = (p, l) => lengths.Add(l);
        ClothThreads.Ripped += onRip;
        int before = FakeMedia.Sounds.Count;
        try
        {
            Z_Soft.SwingAcross(katana, 1.5f, 15f);
            Sim.Run(0.3f);
        }
        finally { ClothThreads.Ripped -= onRip; }
        List<FakeMedia.Played> rips = FakeMedia.Sounds.Skip(before).Where(p => p.clip.name.StartsWith("rip_")).ToList();
        float total = lengths.Sum();
        string want = total < 0.15f ? "rip_short" : total < 0.5f ? "rip_medium" : "rip_long";
        T.Note($"{lengths.Count} tear events, {total:F2} m in all; played {string.Join(", ", rips.Select(r => r.clip.name))}");
        T.Check(rips.Count == 1, $"one swing, one rip sound (played {rips.Count})");
        T.Check(rips.Count == 1 && rips[0].clip.name == want, $"sized by the whole tear ({total:F2} m: {want})");

        Sim.Reset();
        Z_Soft.NewCurtain("curtain", new Vector3(0f, 2.2f, 0f));
        MeleeWeapon bat = Z_Soft.Tool("bat", blade: false, radius: 0.035f);
        Z_Soft.Play();
        SoftSounds.Bank = FakeSoftBank();
        Sim.Run(2f);
        T.Check(PlayedNamed("swish").Count == 0, "a still curtain makes no swish");
        Z_Soft.SwingAcross(bat, 1.5f, 15f, edgeOn: false);
        Sim.Run(0.3f);
        List<FakeMedia.Played> swishes = PlayedNamed("swish");
        T.Check(swishes.Count >= 1 && swishes.Count <= 2, $"the bat through the curtain swishes it, at most once per half second ({swishes.Count})");
        T.Check(PlayedNamed("rip_").Count == 0, "and rips nothing");
    }
}
