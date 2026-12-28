using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

/// <summary>Where the sound comes out, headphones, and each room's air (sound plan, phase 4).</summary>
static class S_Output
{
    sealed class Phone : IOutputRoute
    {
        public int Changes { get; set; }
        public string Port { get; set; } = "Speaker";
        public int Channels { get; set; } = 2;
        public int MaxChannels { get; set; } = 2;
        public bool SystemSpatial { get; set; }
        public void PlugIn(string port) { Port = port; Changes++; }
    }

    internal sealed class Head : IHeadphonePlugin
    {
        public bool works = true;
        public readonly List<(int rate, int buffer)> loads = new List<(int, int)>();
        public bool Load(int sampleRate, int bufferSize, float volume) { loads.Add((sampleRate, bufferSize)); return works; }
    }

    static Phone s_phone;
    static Head s_head;

    /// <summary>The built room on a pretend phone whose output the test chooses.</summary>
    static void Build(string port, bool library = true)
    {
        OutputWatcher.Route = s_phone = new Phone { Port = port };
        HeadphoneSound.Plugin = s_head = new Head { works = library };
        AudioSettings.s_spatializer = "";
        Room.Build(play: false);
        AudioSettings.s_spatializer = HeadphoneSound.PluginName; // as in Project Settings > Audio
        Room.Play();
        Sim.Step();
        FakeMedia.Sounds.Clear();
    }

    static Vector3 Near => Room.Cam.transform.position + Vector3.forward * 1.5f;
    static SoundSet Take(string name, float seconds) => new SoundSet { clips = new[] { FakeMedia.Clip(name, seconds) }, volume = 1f, pitchRange = Vector2.one };
    static AudioSource[] Playing() => Sim.FindAll<AudioSource>().Where(s => s.isPlaying).ToArray();
    static AudioSource Source(string clip) => Playing().Single(s => s.clip.name == clip);

    [Test]
    static void S51_TheReport_NamesTheOutput_AndIsLoggedAtTheStartAndAtEveryChange()
    {
        Build("Speaker");
        T.Check(OutputWatcher.Now.kind == OutputKind.Speaker && OutputWatcher.Now.sampleRate == 48000 && OutputWatcher.Now.buffer == 256, OutputWatcher.Line);
        T.Check(OutputWatcher.Line.Contains("Speaker") && OutputWatcher.Line.Contains("2 of 2 ch") && OutputWatcher.Line.Contains("can Stereo"), "the line has what 5.1 depends on: " + OutputWatcher.Line);
        foreach ((string port, int most, bool onEars) in new[] { ("Headphones", 2, true), ("BluetoothA2DPOutput", 2, true), ("USBAudio", 2, true), ("USBAudio", 8, false), ("HDMI", 8, false), ("AirPlay", 2, false), ("CarAudio", 2, false), ("Speaker", 2, false) })
        {
            s_phone.MaxChannels = most;
            s_phone.PlugIn(port);
            Sim.Step();
            T.Check(OutputWatcher.Now.port == port && OutputWatcher.Now.OnEars == onEars && HeadphoneSound.On == onEars, $"{port} with {most} channels: on the ears {onEars}");
        }
        AudioSettings.speakerMode = AudioSpeakerMode.Mode5point1;
        s_phone.PlugIn("Headphones");
        Sim.Step();
        T.Check(!HeadphoneSound.On, "never in 5.1: the head filter is for two ears");

        string line = OutputWatcher.Line;
        T.Check(ReferenceEquals(line, OutputWatcher.Line), "the readout reads a kept text");
        string mm = File.ReadAllText(Path.Combine(FakeProject.KitRoot, "Assets/Plugins/iOS/RageRoomAudioRoute.mm"));
        T.Check(!mm.Contains("portName"), "a device's own name (it can hold a person's name) is never read");
    }

    [Test]
    static void S52_AudioRestarts_WithEveryVoiceBusy_AndNoSoundIsLost()
    {
        Build("Headphones");
        ImpactAudio audio = ImpactAudio.Instance;
        audio.maxDebrisClinksPerSecond = 1000;
        Sim.Step();
        for (int i = 0; i < 9; i++) ImpactAudio.Play(Take("hit" + i, 5f), Near, 1f - i * 0.05f);
        for (int i = 0; i < 6; i++) ImpactAudio.PlayDebris(Take("clink" + i, 5f), Near, 1f, 1.5f);
        for (int i = 0; i < 3; i++) ImpactAudio.PlayLanding(Take("land" + i, 5f), Near, 1f, 0.5f, null, true);
        var owners = Enumerable.Range(0, 6).Select(_ => new object()).ToArray();
        int[] loops = owners.Select((o, i) => ImpactAudio.RequestLoop(o, Take("loop" + i, 2f), Near, 0.5f, 1.2f)).ToArray();
        SoundSet low = Take("low", 1f), edge = Take("edge", 1f);
        ImpactAudio.SwingAir(low, edge, Near, 0.5f, 0.5f, 1f);
        T.Check(audio.ActiveVoices == audio.voices, $"all {audio.voices} voices are busy ({audio.ActiveVoices})");
        AudioSource tone = Sim.FindAll<AmbienceSource>().Single().GetComponent<AudioSource>();
        tone.Play(); // the stand-in doesn't play on awake
        var before = Playing().ToDictionary(s => s, s => (s.clip, s.volume, s.pitch));
        float start = Time.unscaledTime;

        for (int i = 0; i < 10; i++)
        {
            Sim.Run(0.1f);
            ImpactAudio.SwingAir(low, edge, Near, 0.5f, 0.5f, 1f);
            FakeMedia.RestartAudio(deviceChanged: i % 2 == 0);
            T.Check(ImpactAudio.Missing == 0, $"restart {i + 1}: {ImpactAudio.Missing} effects lost");
            ImpactAudio.SwingAir(low, edge, Near, 0.5f, 0.5f, 1f); // the swing goes on in its next frame
            T.Check(tone.isPlaying, "the room tone goes on");
            T.Check(Playing().Length == before.Count, $"{Playing().Length} of {before.Count} sounds play");
        }
        float gone = Time.unscaledTime - start;
        foreach (AudioSource s in Playing().Where(s => !s.loop))
        {
            (AudioClip clip, float volume, float pitch) = before[s];
            T.Check(s.clip == clip && s.volume == volume && s.pitch == pitch, $"{clip.name}: same recording, volume and pitch");
            T.Near(s.time, gone * pitch, 0.02f, $"{clip.name} goes on where it would be");
        }
        T.Check(loops.All(l => l >= 0) && owners.Select((o, i) => ImpactAudio.RequestLoop(o, Take("again", 1f), Near, 0.5f, 1f)).SequenceEqual(loops), "the rolling things still own their loops");
        Sim.Run(5f / 0.5f);
        T.Check(!Playing().Any(s => !s.loop), "and the one-shots end when they should");
        T.Check(s_head.loads.Count == 1, "the head filter was made once: nothing about the output's format changed");
        FakeMedia.RestartAudio(true, 44100);
        T.Check(s_head.loads.Count == 2 && s_head.loads[1] == (44100, 256), "and again for another sample rate, before any sound goes through it");
    }

    [Test]
    static void S53_Headphones_PlaceAllButTheClinks_AndASpeakerSoundsAsBefore()
    {
        Build("Speaker");
        void PlayAll()
        {
            Sim.Run(1f);
            ImpactAudio.Play(Take("hit", 0.5f), Near, 1f);
            ImpactAudio.PlayLanding(Take("big", 0.5f), Near, 1f, 1f, null, true);
            ImpactAudio.PlayLanding(Take("small", 0.5f), Near, 1f, 1f, null, false);
            ImpactAudio.PlayDebris(Take("clink", 0.5f), Near, 1f);
            ImpactAudio.SwingAir(Take("low", 1f), Take("edge", 1f), Near, 0.5f, 0.5f, 1f);
        }
        ImpactAudio.RequestLoop("ball", Take("roll", 1f), Near, 0.5f, 1f);
        PlayAll();
        T.Check(Playing().All(s => !s.spatialize) && s_head.loads.Count == 0, "on the speaker nothing goes through the head filter, and it isn't even loaded");

        s_phone.PlugIn("Headphones");
        Sim.Step();
        T.Check(Source("roll").spatialize, "a loop that is playing changes over at once");
        T.Check(!Source("hit").spatialize && Source("hit").isPlaying, "a one-shot under way is left to finish");
        PlayAll();
        foreach (string n in new[] { "hit", "big", "roll", "low", "edge" })
            T.Check(Source(n).spatialize && Source(n)._spatializer.TryGetValue(HeadphoneSound.Interpolation, out float blend) && blend == 1f, n + " is placed round the head, smoothly");
        T.Check(!Source("small").spatialize && !Source("clink").spatialize, "small pieces keep the cheap left and right");
        T.Check(!Sim.FindAll<AmbienceSource>().Single().GetComponent<AudioSource>().spatialize, "the room tone has no place");

        s_phone.PlugIn("Speaker");
        Sim.Step();
        T.Check(!Source("roll").spatialize, "headphones out: the loop goes back");
        PlayAll();
        T.Check(Playing().All(s => !s.spatialize), "and all sounds are as before");
        T.Check(s_head.loads.Count == 1, "loaded once");
    }

    [Test]
    static void S54_WithoutSteamAudio_HeadphonesGetPlainStereo_NeverSilence()
    {
        Build("Headphones", library: false);
        T.Check(!HeadphoneSound.On, "the library fails: off");
        ImpactAudio.Play(Take("hit", 0.5f), Near, 1f);
        T.Check(!Source("hit").spatialize, "a sound sent to a filter that isn't there would be silent");

        Build("Headphones");
        T.Check(HeadphoneSound.On, "it works again");
        HeadphoneSound.Restart();
        AudioSettings.s_spatializer = "";
        HeadphoneSound.Set(true, 48000, 256);
        T.Check(!HeadphoneSound.On, "not chosen in Project Settings > Audio: off");
        string notices = File.ReadAllText(Path.Combine(FakeProject.KitRoot, "Assets/StreamingAssets/Licences/SteamAudio.txt"));
        T.Check(notices.Contains("Apache License") && notices.Contains("Regents of the University of California") && notices.Contains("Symonics"), "its licence and notices are in the app");
        var credits = UnityEditor.AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        T.Check(credits.entries.Any(e => e.what.StartsWith("Steam Audio") && e.author.Contains("Valve")), "and it is on the Credits page");
        T.Check(File.ReadAllText(Path.Combine(FakeProject.KitRoot, "ProjectSettings/AudioManager.asset")).Contains("m_SpatializerPlugin: " + HeadphoneSound.PluginName + "\n"), "the project does choose it");
    }

    [Test]
    static void S55_EveryRoom_HasItsReverbAndItsTone()
    {
        Room.Build();
        string worlds = File.ReadAllText(Path.Combine(FakeProject.KitRoot, WorldCatalogPath));
        string[] ids = System.Text.RegularExpressions.Regex.Matches(worlds, "\"id\": \"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        T.Check(ids.Length >= 2, string.Join(", ", ids));
        foreach (string id in ids)
        {
            RoomSounds.Air air = RoomSounds.Airs.SingleOrDefault(a => a.world == id);
            T.Check(air != null, id + " has an entry in RoomSounds.Airs");
            T.Check(AudioContent.Recorded(air.tone, SoundChoice.Layer.Light).HasClips, $"{id}: its tone ({air.tone}) is recorded");
            T.Check(air.toneVolume > 0f && air.toneVolume <= 0.25f, "and quiet");
        }

        var room = new GameObject("Wooden Room").transform;
        var inside = new Bounds(new Vector3(0f, 2f, -4f), new Vector3(8.8f, 4.4f, 11.7f));
        RoomSounds.GiveAir(room, "wooden_room", inside);
        RoomSounds.GiveAir(room, "wooden_room", inside); // again: replaced, not doubled
        AudioReverbZone zone = room.GetComponentsInChildren<AudioReverbZone>().Single();
        T.Check(zone.minDistance >= Vector3.Distance(zone.transform.position, inside.max) && zone.maxDistance > zone.minDistance, "full in every corner, and fading beyond the walls");
        T.Check(zone.reverbPreset == AudioReverbPreset.User && zone.decayTime > 0.4f && zone.decayTime < 0.8f && zone.roomHF < -454, "a furnished study: a little longer and darker than the Neon Room's");
        AudioSource tone = room.GetComponentsInChildren<AudioSource>().Single();
        T.Check(tone.loop && tone.playOnAwake && tone.spatialBlend == 0f && tone.clip.name.StartsWith("room_tone_wood") && tone.GetComponent<AmbienceSource>() != null, "its own tone, on the ambience slider");
    }

    const string WorldCatalogPath = "Assets/_Project/Data/Worlds/worlds.json";

    [Test]
    static void S56_Sounds_StayInTheWorld_AsYouTurnAndWalk()
    {
        Build("Headphones");
        T.Check(Sim.FindAll<AudioListener>().Single().GetComponent<Camera>() == Room.Cam, "the ears are on the camera");
        var ball = new GameObject("Ball");
        ball.transform.position = Near;
        Vector3 at = Near;
        ImpactAudio.Play(Take("crack", 3f), at, 1f);
        ImpactAudio.Play(Take("bounce", 3f), at, 1f, ball.transform);
        int roll = ImpactAudio.RequestLoop(ball, Take("roll", 1f), at, 0.5f, 1f);
        Transform you = Room.Cam.transform.root;
        for (int i = 1; i <= 8; i++)
        {
            you.rotation = Quaternion.Euler(0f, i * 45f, 0f);
            you.position += Vector3.right * 0.1f;
            ball.transform.position += Vector3.back * 0.2f;
            ImpactAudio.UpdateLoop(roll, ball.transform.position, 0.5f, 1f);
            Sim.Step();
            T.Near(Vector3.Distance(Source("crack").transform.position, at), 0f, 1e-3f, "a break stays where it broke");
            T.Near(Vector3.Distance(Source("bounce").transform.position, ball.transform.position), 0f, 0.02f, "a bounce goes with the ball");
            T.Near(Vector3.Distance(Source("roll").transform.position, ball.transform.position), 0f, 1e-3f, "and so does its roll");
        }
        string[] flat = Sim.FindAll<AudioSource>().Where(s => s.spatialBlend < 1f).Select(s => s.name).ToArray();
        T.Check(flat.All(n => n == "Room Tone" || n.StartsWith("Calm ") || n.Contains("UI")), "only the room tone, the calm sound and the menus have no place: " + string.Join(", ", flat));

        var update = (Action)Delegate.CreateDelegate(typeof(Action), Sim.FindAll<OutputWatcher>().Single(), "Update");
        update();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) update();
        T.Check(GC.GetAllocatedBytesForCurrentThread() == before, "watching the output makes no garbage");
    }

    /// <summary>
    /// The real library, with our own calls: on Windows the one in the project, elsewhere the folder in STEAM_AUDIO_DIR.
    /// Skipped where there is none.
    /// </summary>
    [Test]
    static void S57_SteamAudio_StartsWithOurCalls_WhereItIsInstalled()
    {
        string folder = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? Path.Combine(FakeProject.KitRoot, "Assets/Plugins/SteamAudio/Binaries/Windows/x86_64") : Environment.GetEnvironmentVariable("STEAM_AUDIO_DIR");
        string File(string name) => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? Path.Combine(folder, name + ".dll") : Path.Combine(folder, "lib" + name + ".so");
        if (string.IsNullOrEmpty(folder) || !System.IO.File.Exists(File("phonon")) || new FileInfo(File("phonon")).Length < 1000000)
        {
            T.Note("skipped: no Steam Audio library here");
            return;
        }
        NativeLibrary.SetDllImportResolver(typeof(SteamAudioPlugin).Assembly, (name, _, _2) => NativeLibrary.Load(File(name)));
        var plugin = new SteamAudioPlugin();
        T.Check(plugin.Load(48000, 256, HeadphoneSound.Volume), "48 kHz, 256 samples");
        T.Check(plugin.Load(44100, 512, HeadphoneSound.Volume) && plugin.Load(48000, 256, HeadphoneSound.Volume), "and again for another output");
        T.Note("Steam Audio started three times");
    }
}
