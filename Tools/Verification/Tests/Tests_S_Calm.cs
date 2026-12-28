using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>The calm background sound (sound plan, phase 5).</summary>
static class S_Calm
{
    const float Frame = 1f / 60f;

    sealed class Phone : IOutputRoute
    {
        public int Changes { get; set; }
        public string Port { get; set; } = "Speaker";
        public int Channels => 2;
        public int MaxChannels => 2;
        public bool SystemSpatial => false;
        public void PlugIn(string port) { Port = port; Changes++; }
    }

    static Phone s_phone;

    static void Build(CalmChoice choice = CalmChoice.Rain, string port = "Speaker")
    {
        OutputWatcher.Route = s_phone = new Phone { Port = port };
        Room.Build(play: false);
        GameSettings.Calm = choice;
        Room.Play();
        Room.Swing.enabled = false;
        Tone.Play(); // the stand-in doesn't play on awake
    }

    static AudioSource Tone => Sim.FindAll<AmbienceSource>().Single().GetComponent<AudioSource>();
    static float ToneFull => Tone.GetComponent<AmbienceSource>().baseVolume * VolumeBus.Gain(VolumeKind.Ambience);
    static AudioSource[] Decks() => Sim.FindAll<AudioSource>().Where(s => s.transform.parent != null && s.transform.parent.name == "[Calm Sound]").ToArray();
    static AudioSource[] Calm() => Decks().Where(s => s.isPlaying).ToArray();
    static AudioSource Playing(CalmChoice choice) => Calm().Single(s => s.clip == CalmSound.Bank.Find(choice).clip);
    static float Hz(AudioSource s) => s.GetComponent<AudioLowPassFilter>().cutoffFrequency;

    /// <summary>Runs with the play held at a level each frame (the room's own runner is off).</summary>
    static void Hold(float seconds, Func<int, float> level, Action each = null)
    {
        foreach (StreakRunner r in Sim.FindAll<StreakRunner>()) r.enabled = false;
        for (int i = 0; i < Mathf.RoundToInt(seconds / Frame); i++)
        {
            PlayIntensity.Now = level(i);
            Sim.Step(Frame);
            each?.Invoke();
        }
    }

    [Test]
    static void S58_ACalmSound_TakesThePlaceOfTheRoomsTone_InOneSlowBlend()
    {
        Build();
        Sim.Run(8f, Frame);
        AudioSource rain = Playing(CalmChoice.Rain);
        T.Check(Calm().Length == 1 && rain.loop && rain.spatialBlend == 0f && rain.bypassReverbZones && !rain.spatialize && rain.pitch == 1f, "one loop, everywhere at once, not in the room's echo");
        T.Near(rain.volume, CalmSound.Bank.Find(CalmChoice.Rain).volume * GameSettings.StartAmbienceVolume, 1e-4f, "at its own level times the Ambience slider");
        T.Check(Tone.volume < 1e-4f, "the room's own tone is gone");

        GameSettings.Calm = CalmChoice.Piano;
        float changed = -1f, done = -1f, biggestStep = 0f, most = 0f, lastPiano = 0f, lastRain = rain.volume;
        for (float t = 0f; t < 10f; t += Frame)
        {
            Sim.Step(Frame);
            AudioSource piano = Calm().FirstOrDefault(s => s.clip == CalmSound.Bank.Find(CalmChoice.Piano).clip);
            float p = piano != null ? piano.volume : 0f, r = Calm().Contains(rain) && rain.clip == CalmSound.Bank.Find(CalmChoice.Rain).clip ? rain.volume : 0f;
            biggestStep = Mathf.Max(biggestStep, Mathf.Max(Mathf.Abs(p - lastPiano), Mathf.Abs(r - lastRain)));
            most = Mathf.Max(most, Mathf.Sqrt(p * p + r * r));
            if (changed < 0f && p > 0f) changed = t;
            if (done < 0f && r == 0f) done = t;
            lastPiano = p; lastRain = r;
        }
        T.Check(done - changed >= 4f && done - changed <= 8f, $"rain to piano takes {done - changed:F1} s");
        T.Check(most <= 0.17f * 0.7f * 1.001f, "together never louder than one of them");
        T.Check(biggestStep < 0.17f * 0.7f * 0.01f, "no step of more than 1% in a frame");
        T.Check(Calm().Length == 1, "and then only the piano plays");

        GameSettings.Calm = CalmChoice.Off;
        Sim.Run(8f, Frame);
        T.Check(Calm().Length == 0, "Off: nothing plays");
        T.Near(Tone.volume, 0f, 1e-4f, "and the room's tone is silent too");
        GameSettings.AmbienceVolume = 0f;
        GameSettings.Calm = CalmChoice.Rain;
        Sim.Run(8f, Frame);
        T.Check(Playing(CalmChoice.Rain).volume == 0f, "the Ambience slider at 0 silences it");
    }

    [Test]
    static void S59_HardPlay_MakesItDeeperAndSofter_NeverLouderOrFaster()
    {
        Build();
        Sim.Run(8f, Frame);
        foreach (CalmChoice choice in Enum.GetValues(typeof(CalmChoice)).Cast<CalmChoice>().Where(c => c != CalmChoice.Off && c != CalmChoice.AlphaBeat))
        {
            GameSettings.Calm = choice;
            Hold(16f, _ => 0f);
            AudioSource s = Playing(choice);
            float restVolume = s.volume, restHz = Hz(s), volume = restVolume, hz = restHz;
            T.Check(restHz > 15000f, $"{choice}: open at rest ({restHz:F0} Hz)");
            Hold(10f, _ => 1f, () =>
            {
                T.Check(s.volume <= volume + 1e-6f && Hz(s) <= hz + 0.01f && s.pitch == 1f, $"{choice}: only ever softer and deeper on the way");
                volume = s.volume; hz = Hz(s);
            });
            T.Near(Hz(s), CalmSound.Bank.Find(choice).deepHz, 15f, $"{choice}: deep");
            T.Near(s.volume / restVolume, CalmSound.Softest, 0.01f, $"{choice}: and 4 dB softer");
            Hold(10f, _ => 0f, () => T.Check(s.volume <= restVolume + 1e-6f && s.pitch == 1f, $"{choice}: never above the level at rest"));
            T.Check(Hz(s) > 15000f && Mathf.Abs(s.volume - restVolume) < 0.001f, $"{choice}: opens up again");
        }
    }

    [Test]
    static void S60_EveryChangeFades4To8Seconds_EvenWhenThePlayJumpsEveryFrame()
    {
        Build();
        Sim.Run(8f, Frame);
        float Reach(float from, float to)
        {
            Hold(12f, _ => from);
            float at = -1f, t = 0f;
            Hold(12f, _ => to, () => { t += Frame; if (at < 0f && Mathf.Abs(CalmSound.Depth - to) < 0.03f * Mathf.Abs(to - from)) at = t; });
            return at;
        }
        foreach ((float from, float to) in new[] { (0f, 1f), (1f, 0f), (0.2f, 0.6f) })
        {
            float took = Reach(from, to);
            T.Check(took >= 4f && took <= 8f, $"{from} to {to}: 97% after {took:F1} s");
        }
        Hold(12f, _ => 0f);
        float last = CalmSound.Depth, fastest = 0f;
        var random = new System.Random(5);
        void Watch() { fastest = Mathf.Max(fastest, Mathf.Abs(CalmSound.Depth - last)); last = CalmSound.Depth; }
        Hold(20f, _ => (float)random.NextDouble() < 0.5f ? 0f : 1f, Watch);
        T.Check(fastest / Frame < 0.4f, $"jumping every frame, it still moves at most {fastest / Frame:F2} of the way per second");
        float worst = 0f;
        Hold(20f, i => i / 120 % 2, () => { worst = Mathf.Max(worst, Mathf.Abs(CalmSound.Depth - last) / Frame); last = CalmSound.Depth; });
        T.Check(worst < 0.4f, $"nor when it turns round every 2 s ({worst:F2} per second)");
    }

    [Test]
    static void S61_TheStreakTheBreaksAndOverdrive_SetTheLevel_AndResetAndPauseClearIt()
    {
        var play = new PlayIntensity();
        T.Check(play.Tick(Frame, 0, false) == 0f, "nothing done: 0");
        T.Near(play.Tick(Frame, 6, false), 0.5f, 1e-4f, "a streak of 6 is half");
        T.Check(play.Tick(Frame, 40, false) == 1f && play.Tick(Frame, 0, true) == 1f, "a long streak and Overdrive are full, never more");
        for (int i = 0; i < 600; i++) { if (i % 30 == 0) play.Broke(); play.Tick(Frame, 0, false); }
        T.Near(play.BreaksPerSecond, 2f, 0.3f, "two things a second are counted as that");
        for (int i = 0; i < 600; i++) play.Tick(Frame, 0, false);
        T.Check(play.Tick(Frame, 0, false) < 0.05f, "and forgotten in 10 s");

        Build();
        StreakRunner runner = Sim.FindAll<StreakRunner>().Single();
        T.Check(PlayIntensity.Now == 0f, "at rest in the room");
        for (int i = 0; i < 6; i++) runner.Combo.Register();
        Sim.Step();
        T.Check(PlayIntensity.Now > 0.4f, "a streak counts at once: " + PlayIntensity.Now);
        Sim.Run(1f, Frame);
        float before = CalmSound.Depth;
        T.Check(before > 0.02f, "and the sound goes deeper");
        Time.timeScale = 0f; // the pause menu
        float past = Time.unscaledTime;
        for (int i = 0; i < 600; i++) Sim.Step(Frame);
        T.Check(CalmSound.Depth < 0.02f, $"paused, it opens up ({CalmSound.Depth:F3} after {Time.unscaledTime - past:F0} s)");
        Time.timeScale = 1f;
        runner.ResetAll();
        Sim.Step();
        T.Check(PlayIntensity.Now == 0f, "Reset Room clears it");
        runner.Combo.Register();
        Sim.Step();
        runner.enabled = false;
        T.Check(PlayIntensity.Now == 0f, "and so does leaving the room");
    }

    [Test]
    static void S62_ItGoesOnThroughAChangeOfRoom()
    {
        Build(CalmChoice.OceanWaves);
        Sim.Run(8f, Frame);
        AudioSource waves = Playing(CalmChoice.OceanWaves);
        float volume = waves.volume;
        int starts = FakeMedia.Sounds.Count(p => p.clip == waves.clip);
        Sim.LeaveScene();
        T.Check(Sim.FindAll<StreakRunner>().Count() == 0, "the room is gone");
        T.Check(waves != null && waves.isPlaying && waves.volume == volume, "the same loop still plays at the same level");
        Sim.Run(2f, Frame);
        T.Check(waves.isPlaying && FakeMedia.Sounds.Count(p => p.clip == waves.clip) == starts, "it was never started again");
        T.Check(Sim.FindAll<CalmSound>().Count() == 1, "one player");
    }

    [Test]
    static void S63_AlphaBeat_PlaysOnlyOnHeadphones_AndTheMenuSaysSo()
    {
        Build(CalmChoice.AlphaBeat, "Headphones");
        Sim.Run(8f, Frame);
        T.Check(Playing(CalmChoice.AlphaBeat).volume > 0f, "with headphones it plays");
        RowSpec row = SettingsBindings.For(SettingsTab.Sound).Single(r => r.id == "calm");
        T.Check(row.format(row.get()) == "Alpha beat", "and the menu names it");

        s_phone.PlugIn("Speaker");
        Sim.Run(8f, Frame);
        T.Check(Calm().Length == 0, "headphones out: it stops");
        T.Near(Tone.volume, ToneFull, 1e-4f, "and the room's tone is back");
        T.Check(row.format(row.get()) == "Alpha beat\nHeadphones only", "the menu says why: " + row.format(row.get()));
        T.Check(GameSettings.Calm == CalmChoice.AlphaBeat, "the choice is kept");

        s_phone.PlugIn("BluetoothA2DPOutput");
        Sim.Run(8f, Frame);
        T.Check(Playing(CalmChoice.AlphaBeat).volume > 0f, "headphones in: it plays again");
        s_phone.PlugIn("Speaker"); // this time Unity stops every sound at the change
        FakeMedia.RestartAudio(true);
        Sim.Step(Frame);
        T.Check(Calm().Length == 0, "a restart of the audio on the speaker doesn't bring it back");
    }

    [Test]
    static void S64_WhenUnityRestartsItsAudio_ItFadesInAgain()
    {
        Build();
        Sim.Run(8f, Frame);
        float full = Playing(CalmChoice.Rain).volume;
        FakeMedia.RestartAudio(false);
        T.Check(Playing(CalmChoice.Rain).volume == 0f, "it plays again, from silence");
        Sim.Run(2f, Frame);
        float part = Playing(CalmChoice.Rain).volume;
        T.Check(part > 0f && part < full, "on its way up");
        Sim.Run(4f, Frame);
        T.Near(Playing(CalmChoice.Rain).volume, full, 1e-4f, "and back at its level");
        T.Check(Calm().Length == 1, "once");
    }

    [Test]
    static void S65_SteppingThroughTheList_LoadsOnlyWhatIsChosen_AndMakesNoGarbage()
    {
        Build();
        Sim.Run(8f, Frame);
        AudioClip Of(CalmChoice c) => CalmSound.Bank.Find(c).clip;
        for (CalmChoice c = CalmChoice.DeepRumble; c <= CalmChoice.WarmPad; c++) { GameSettings.Calm = c; Sim.Run(0.1f, Frame); }
        Sim.Run(1f, Frame);
        T.Check(Of(CalmChoice.Piano).loadState == AudioDataLoadState.Unloaded && Of(CalmChoice.OceanWaves).loadState == AudioDataLoadState.Unloaded, "a sound stepped past is never loaded");
        T.Check(Calm().All(s => s.clip.loadState == AudioDataLoadState.Loaded), "nothing starts before it is in memory");
        for (int i = 0; i < 8; i++) // a player who can't choose
        {
            GameSettings.Calm = CalmChoice.Rain + i % 5;
            Sim.Run(0.9f, Frame);
            T.Check(Calm().Length <= 3, "never more than three voices");
            float power = Calm().Sum(s => s.volume * s.volume);
            T.Check(Mathf.Sqrt(power) <= 0.17f * 0.7f * 1.001f, "and together never louder than one");
        }
        Sim.Run(14f, Frame);
        T.Check(Calm().Length == 1 && Calm()[0].clip == Of(GameSettings.Calm), "the last choice wins");
        T.Check(CalmSound.Bank.entries.Count(e => e.clip.loadState != AudioDataLoadState.Unloaded) == 1, "and only that one is in memory");

        CalmSound player = Sim.FindAll<CalmSound>().Single();
        var update = (Action)Delegate.CreateDelegate(typeof(Action), player, typeof(CalmSound).GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
        update();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) { PlayIntensity.Now = i % 2; update(); }
        T.Check(GC.GetAllocatedBytesForCurrentThread() - before == 0, "a frame makes no garbage");

        Of(CalmChoice.SoftHum).m_BrokenForTest();
        GameSettings.Calm = CalmChoice.SoftHum;
        Sim.Run(8f, Frame);
        T.Check(Calm().Length == 0 && Mathf.Abs(Tone.volume - ToneFull) < 1e-4f, "a file that can't be read is as Off: the room's tone, no error");
    }

    static void m_BrokenForTest(this AudioClip clip) => typeof(AudioClip).GetField("m_Broken", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(clip, true);

    [Test]
    static void S66_Setup_FillsTheBank_WithSmallFilesThatAreCredited()
    {
        Room.Build(play: false);
        AudioContent.CalmFile file = AudioContent.LoadCalm();
        CalmBank bank = AudioContent.EnsureCalmSounds(out bool changed);
        T.Check(!changed, "Create Test Room had already run it, and a second run changes nothing");
        T.Check(Resources.Load<CalmBank>(CalmBank.ResourceName) == bank, "the game finds it in any room");
        int count = Enum.GetValues(typeof(CalmChoice)).Length;
        T.Check(CalmBank.Ids.Length == count && CalmBank.Names.Length == count && file.sounds.Length == count - 1, "a name and a file for every choice");
        double memory = 0, most = 0;
        var credits = AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        for (int i = 1; i < count; i++)
        {
            CalmBank.Entry entry = bank.Find((CalmChoice)i);
            AudioContent.CalmEntry listed = file.sounds.Single(s => s.id == CalmBank.Ids[i]);
            T.Check(entry != null && entry.clip != null && listed.name == CalmBank.Names[i], $"{(CalmChoice)i} has its loop");
            T.Check(entry.volume == listed.volume && entry.deepHz == listed.deepHz && entry.deepHz >= 150f, $"{listed.id}: its numbers");
            var importer = (AudioImporter)AssetImporter.GetAtPath($"{AudioContent.CalmFolder}/{listed.file}");
            AudioImporterSampleSettings s = importer.defaultSampleSettings;
            T.Check(s.compressionFormat == AudioCompressionFormat.Vorbis && s.loadType == AudioClipLoadType.CompressedInMemory && !s.preloadAudioData && importer.loadInBackground, $"{listed.id}: compressed, and only loaded when chosen");
            T.Check(entry.clip.length >= 15f, $"{listed.id}: {entry.clip.length:F0} s");
            double size = entry.clip.length * 14000.0; // bytes a second: the average measured with ffmpeg at this quality is 11 000
            memory += size; most = Math.Max(most, size);
            T.Check(listed.licence == "CC0-1.0" || listed.licence == "CC-BY-4.0", $"{listed.id}: {listed.licence}");
            AudioContent.SoundSource source = file.sources.Single(x => x.id == listed.source);
            T.Check(source.licence == listed.licence && source.url.Length > 0 && source.author.Length > 0, $"{listed.id}: from {source.url}");
            T.Check(credits.entries.Any(c => c.what == source.name && c.author == source.author && c.source == source.url && c.licence == source.licence), $"{listed.id}: in the Credits");
        }
        T.Check(bank.Find(CalmChoice.Piano).clip.length >= 60f, "the piano is long enough not to be tiresome");
        T.Note($"about {memory / 1e6:F1} MB in the app, {most / 1e6:F1} MB in memory");
        T.Check(memory <= 8e6 && most <= 2e6, "small");

        bank.entries[0].volume = 0.05f;
        AudioContent.EnsureCalmSounds(out changed);
        T.Check(!changed && bank.entries[0].volume == 0.05f, "a number you change stays");

        // a project without the bank: the rooms keep their own tone
        FakeProject.Assets.Remove(AudioContent.CalmBankPath);
        Room.Play();
        T.Check(Sim.FindAll<CalmSound>().Count() == 0 && CalmSound.RoomGain == 1f, "no bank: no calm sound, and no error");
    }

    static readonly string[] HealthWords =
    {
        "sleep", "stress", "focus", "heal", "therap", "anxi", "relax", "medit", "cure", "treat", "mind", "brain", "wellness", "health", "medic", "pain", "mood", "depress", "adhd", "concentrat", "boost", "sooth",
    };

    [Test]
    static void S67_TheMenu_HasTheRow_SavesIt_AndPromisesNothing()
    {
        Build();
        RowSpec row = SettingsBindings.For(SettingsTab.Sound).Single(r => r.id == "calm");
        T.Check(row.label == "Calm sound" && row.options.SequenceEqual(CalmBank.Names), "the row and its choices");
        AudioContent.CalmFile file = AudioContent.LoadCalm();
        foreach (string text in row.allValues.Append(row.label).Concat(file.sources.Select(s => s.name)))
            foreach (string word in HealthWords)
                T.Check(text.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0, $"'{text}' makes no claim ({word})");

        SettingsStore.ResetToDefaults();
        T.Check(GameSettings.Calm == CalmChoice.Rain, "Rain is the default");
        GameSettings.Calm = CalmChoice.WarmPad;
        SettingsStore.Load();
        T.Check(GameSettings.Calm == CalmChoice.WarmPad, "saved and read back");
        PlayerPrefs.SetInt(SettingsStore.Prefix + "CalmSound", 99);
        SettingsStore.Load();
        T.Check(GameSettings.Calm == CalmChoice.Rain, "a number from nowhere gives the default");
        GameSettings.Calm = (CalmChoice)(-3);
        T.Check(GameSettings.Calm == CalmChoice.Rain, "also when set");
    }

    [Test]
    static void S68_ARoomBuiltBeforeThis_GetsTheRow_WhereANewOneHasIt()
    {
        OutputWatcher.Route = new DeskRoute();
        Room.Build(play: false);
        SettingsScreen screen = Sim.FindAll<SettingsScreen>().Single();
        SettingsRow made = screen.rows.Single(r => r.rowId == "calm");
        Vector2 place = ((RectTransform)made.transform).anchoredPosition;
        int count = screen.rows.Count;
        screen.rows.Remove(made);
        UnityEngine.Object.DestroyImmediate(made.gameObject);
        Room.Play();
        PauseMenu pause = Sim.FindAll<PauseMenu>().Single();
        pause.Open();
        pause.ShowSettings();
        Sim.Step();
        T.Check(screen.rows.Count == count, "every row is there again");
        SettingsRow row = screen.rows.Single(r => r.id == "calm");
        T.Check(row.tab == SettingsTab.Sound && row.transform.parent == screen.tabPages[(int)SettingsTab.Sound].transform, "on the Sound page");
        T.Check((((RectTransform)row.transform).anchoredPosition - place).magnitude < 0.01f, "in the same place as in a new room");
        screen.Show(SettingsTab.Sound);
        T.Check(row.label.text == "Calm sound" && row.ValueText == "Rain", "it reads Calm sound: " + row.ValueText);
        row.Step(1);
        T.Check(GameSettings.Calm == CalmChoice.DeepRumble && row.ValueText == "Deep rumble", "and works, once per tap");
        SettingsRow cap = screen.rows.Single(r => r.id == "framecap");
        T.Check(cap.label.text == "Frame rate" && cap.ValueText.EndsWith("fps"), "the row it was copied from is as it was");

        GameSettings.Calm = CalmChoice.AlphaBeat;
        DeskRoute.Headphones = false;
        screen.Show(SettingsTab.Sound);
        T.Check(row.ValueText.Contains("Headphones only"), "no headphones: it says so");
        DeskRoute.Headphones = true;
        Sim.Step();
        T.Check(row.ValueText == "Alpha beat", "headphones in while the screen is open: the row follows");
        DeskRoute.Headphones = false;
    }
}
