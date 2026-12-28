using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

/// <summary>The sound log and its checker (sound plan, phase 6).</summary>
static class S_Log
{
    static SoundEntry[] Log => SoundLog.Unsaved().ToArray();
    static SoundEntry[] Of(SoundEvent kind) => Log.Where(e => e.kind == kind).ToArray();

    static readonly string[] Swung =
    {
        "baseball_bat", "iron_rod", "sledgehammer_01", "frying_pan", "crowbar_01", "ornate_medieval_mace", "ornate_war_hammer", "cross_pein_hammer", "pipe_wrench",
        "antique_katana_01", "chef_knife", "wooden_axe", "wooden_handle_saber", "machete",
    };

    /// <summary>As strong as everything that plays, together: the stand-in makes no real sound.</summary>
    static float Output() => 0.3f * Mathf.Sqrt(Sim.FindAll<AudioSource>().Where(s => s.isPlaying).Sum(s => s.volume * s.volume));

    static void Build()
    {
        SoundLog.Folder = Path.Combine(Application.persistentDataPath, "log" + Guid.NewGuid().ToString("N"));
        OutputWatcher.Route = new DeskRoute();
        DeskRoute.Headphones = false;
        HeadphoneSound.Plugin = new S_Output.Head();
        Room.Build(play: false);
        AudioSettings.s_spatializer = HeadphoneSound.PluginName;
        Room.Play();
        AudioListener.s_output = null;
        s_next = new GameObject("Next").AddComponent<Next>();
    }

    /// <summary>Does something in the middle of a frame, as Unity reports collisions.</summary>
    sealed class Next : MonoBehaviour
    {
        public Action what;
        void FixedUpdate() { Action now = what; what = null; now?.Invoke(); }
    }

    static Next s_next;

    static void During(Action what)
    {
        s_next.what = what;
        for (int i = 0; i < 10 && s_next.what != null; i++) Sim.Step();
        T.Check(s_next.what == null, "it happened");
    }

    static void LetFall()
    {
        foreach (PieceGroup g in S_Materials.Promised()) { During(() => S_Materials.Falls(g, S_Materials.Concrete, 2.5f)); }
    }

    /// <summary>What a tester does: every weapon on several things, throws, headphones in and out, a quiet moment, hard play.</summary>
    static void Play(int things)
    {
        AudioListener.s_output = Output;
        Sim.Run(8f); // the calm sound comes in, nothing else sounds
        Breakable[] all = Sim.FindAll<Breakable>().Where(b => b.graph != null && Room.CenterOf(b).y > 0.4f && Room.CenterOf(b).y < 1.8f).OrderBy(b => b.name).ThenBy(b => b.itemId).ToArray();
        for (int i = 0; i < Swung.Length; i++)
        {
            Room.Equip(Swung[i]);
            for (int n = 0; n < things; n++)
            {
                Breakable target = all[(i * things + n) * 7 % all.Length];
                if (target == null || !target.gameObject.activeInHierarchy) continue;
                Room.StandAndAim(Room.CenterOf(target), 0.9f);
                Room.SwingOnce(n % 2 == 0 ? 1f : 0.2f);
                LetFall();
            }
            if (i == 6) DeskRoute.Headphones = true;
            if (i == 9) DeskRoute.Headphones = false;
        }
        var throws = Sim.FindAll<ThrowController>().Single();
        Rigidbody thrown = null;
        throws.Thrown += (b, d) => thrown = b;
        Collider wall = Sim.Find("Steel Throwing Wall").GetComponent<Collider>();
        foreach (string id in new[] { "stones", "balls", "bowling_ball" })
        {
            Room.Equip(id);
            Room.StandAndAim(new Vector3(0f, 2.2f, 4.5f), 5f);
            throws.BeginWindup(); Sim.Run(0.8f); throws.Release();
            Sim.Run(0.1f);
            float speed = thrown.linearVelocity.magnitude;
            During(() => FakePhysics.SendCollisionEnter(thrown.GetComponentInChildren<Collider>(), wall, thrown.position, Vector3.back, Vector3.back * speed, Vector3.back * speed * thrown.mass));
            Sim.Run(0.5f);
        }
        Sim.Run(8f);
    }

    [Test]
    static void S69_AWholeSession_IsWrittenDown_AndTheCheckPassesIt()
    {
        Build();
        Play(3);
        T.Check(SoundLog.Path == "", "nothing is written while you play");
        Sim.ExitPlayMode();
        string output = SoundLog.Report;
        T.Note(output);
        T.Check(File.Exists(SoundLog.Path) && File.ReadAllText(Path.ChangeExtension(SoundLog.Path, ".txt")) == output, "stopping writes the log, and the report next to it");
        T.Check(SoundLog.Verdict.Contains(" 0 failed"), SoundLog.Verdict);
    }

    [Test]
    static void S70_BlowsOnWood_AndOnSoftThings_SoundInTheirFrameToo()
    {
        OutputWatcher.Route = new DeskRoute();
        WoodLog[] logs = AR_WoodLog.Furnish().ToArray();
        for (int i = 0; i < Swung.Length; i++)
        {
            Room.Equip(Swung[i]);
            WoodLog log = logs[i % logs.Length];
            Room.StandAndAim(log.pieces[0].transform.position + Vector3.up * 0.16f, 0.95f);
            Room.SwingOnce(i % 2 == 0 ? 1.2f : 0.3f);
        }
        SoundCheck.Result wood = SoundCheck.Run(SoundLog.Unsaved());
        T.Note(wood.ToString());
        T.Check(Of(SoundEvent.Hit).Any(h => h.material == "Pine" || h.material == "Oak"), "the log is wood in the log");
        T.Check(wood["3a"].outcome == SoundCheck.Outcome.Passed && wood["3b"].outcome == SoundCheck.Outcome.Passed, "wood: " + wood);

        Room.Build();
        SoftSurface[] soft = Sim.FindAll<SoftSurface>().Where(s => s.GetComponentInChildren<Collider>() != null).OrderBy(s => s.name).ToArray();
        T.Check(soft.Length > 3, $"(soft things: {soft.Length})");
        for (int i = 0; i < Swung.Length; i++)
        {
            Room.Equip(Swung[i]);
            SoftSurface thing = soft[i % soft.Length];
            Room.StandAndAim(Room.CenterOf(thing), 1f);
            Room.SwingOnce(i % 2 == 0 ? 1f : 0.2f);
        }
        SoundCheck.Result after = SoundCheck.Run(SoundLog.Unsaved());
        T.Note(after.ToString());
        T.Check(after["3a"].outcome == SoundCheck.Outcome.Passed && after["3b"].outcome == SoundCheck.Outcome.Passed, "soft: " + after);
    }

    static SoundCheck.Line Line(List<SoundEntry> log, string name) => SoundCheck.Run(log)[name];

    /// <summary>A checker that can't fail is worth nothing: each fault, put into a log that passes, is found.</summary>
    [Test]
    static void S71_EveryFault_PutIntoAGoodLog_IsFound()
    {
        Build();
        Play(2);
        List<SoundEntry> good = SoundLog.Unsaved();
        SoundCheck.Result passed = SoundCheck.Run(good);
        T.Check(passed.lines.Count == 13 && passed.lines.All(l => l.outcome == SoundCheck.Outcome.Passed), "all 13 pass before: " + passed);

        void Fault(string check, string what, Func<List<SoundEntry>, List<SoundEntry>> spoil)
        {
            SoundCheck.Line line = Line(spoil(new List<SoundEntry>(good)), check);
            T.Check(line.outcome == SoundCheck.Outcome.Failed, $"{what}: {line.outcome}, {line.name}. {line.detail}");
        }
        List<SoundEntry> First(List<SoundEntry> log, Func<SoundEntry, bool> which, Func<SoundEntry, SoundEntry> change)
        {
            int i = log.FindIndex(e => which(e));
            T.Check(i >= 0, "(there is one to spoil)");
            log[i] = change(log[i]);
            return log;
        }
        SoundEntry hit = good.First(e => e.kind == SoundEvent.Hit && e.loudness > 0.5f && good.Any(s => s.kind == SoundEvent.Shake && s.frame == e.frame));

        Fault("1a", "a whoosh 50 ms late", l => First(l, e => e.kind == SoundEvent.Swing, e => { e.b = 50f; return e; }));
        Fault("1b", "a whoosh that goes on after the blow", l => First(l, e => e.kind == SoundEvent.Swing && e.note != null, e => { e.note = "0.8>0.7>0.6"; return e; }));
        Fault("3a", "a silent hit", l => { l.RemoveAll(e => (e.kind == SoundEvent.Sound || e.kind == SoundEvent.Loop) && Mathf.Abs(e.frame - hit.frame) < 10); return l; });
        Fault("3a", "a hit heard two frames late", l => l.Select(e => { if ((e.kind == SoundEvent.Sound || e.kind == SoundEvent.Loop) && e.frame <= hit.frame && e.frame > hit.frame - 10) { e.frame = hit.frame + 2; e.time = hit.time + 2f / 60f; } return e; }).OrderBy(e => e.kind == SoundEvent.Swing ? 0f : e.time).ToList());
        Fault("3b", "no shake", l => { l.RemoveAll(e => e.kind == SoundEvent.Shake && e.frame == hit.frame); return l; });
        Fault("3b", "a vibration a frame late", l => First(l, e => e.kind == SoundEvent.Vibration && e.frame == hit.frame, e => { e.frame++; return e; }));
        Fault("3c", "a big piece not heard", l => First(l, e => e.kind == SoundEvent.Landed, e => { e.a = 0f; return e; }));
        Fault("3d", "27 voices", l => First(l, e => e.kind == SoundEvent.Sound, e => { e.busy = 27; return e; }));
        Fault("4a", "a sound 40 m away", l => First(l, e => e.kind == SoundEvent.Sound, e => { e.distance = 40f; return e; }));
        Fault("4b", "a flat hit on headphones", l => First(l, e => e.kind == SoundEvent.Sound && e.c > 0f, e => { e.c = 0f; return e; }));
        Fault("4c", "a sound lost at a new output", l => First(l, e => e.kind == SoundEvent.Output && e.name != "start", e => { e.b = 1f; return e; }));
        Fault("5a", "louder with hard play", l => l.Select(e => { if (e.kind == SoundEvent.Calm) e.loudness *= 1f + e.a; return e; }).ToList());
        Fault("5b", "a calm sound that jumps", l => { int n = l.FindLastIndex(e => e.kind == SoundEvent.Calm); SoundEntry e = l[n]; e.loudness = 0f; l[n] = e; return l; });
        Fault("5c", "two calm sounds", l => First(l, e => e.kind == SoundEvent.Calm && e.id == 1 && e.voice == 1, e => { e.voice = 2; return e; }));
        Fault("5d", "a loud background", l => First(l, e => e.kind == SoundEvent.Level && e.name == "calm", e => { e.loudness = -5f; return e; }));

        SoundCheck.Result empty = SoundCheck.Run(new List<SoundEntry>());
        T.Check(empty.lines.Count == 13 && empty.lines.All(l => l.outcome == SoundCheck.Outcome.NotTried), "nothing played is 'not tried', never 'passed'");
        T.Check(empty.Line == "sound check: 0 passed, 0 failed, 13 not tried", empty.Line);
    }

    [Test]
    static void S72_ALine_SaysWhatSounded_OfWhat_Where_AndWhatWasLeftOut()
    {
        Build();
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 0.9f);
        FakeMedia.Sounds.Clear();
        int from = Log.Length;
        Room.SwingOnce(1f);
        SoundEntry[] swing = Log.Skip(from).ToArray();
        SoundEntry[] sounds = swing.Where(e => e.kind == SoundEvent.Sound).ToArray();
        T.Check(sounds.Length > 1 && sounds.Select(s => s.name).SequenceEqual(FakeMedia.Sounds.Select(s => s.clip.name).Where(n => !n.Contains("_air_"))), "every one-shot once, in order: " + string.Join(", ", sounds.Select(s => s.name)));
        SoundEntry hit = swing.First(e => e.kind == SoundEvent.Hit);
        T.Check(hit.weapon == "baseball_bat" && hit.name == bottle.itemId && hit.material == "Glass" && hit.loudness > 0f, $"the hit: {hit.weapon} on {hit.name} of {hit.material}, {hit.loudness:F2}");
        SoundEntry crack = sounds.First(s => s.name.StartsWith("glass_"));
        T.Check(crack.weapon == "baseball_bat" && crack.material == "Glass" && crack.frame == hit.frame && Vector3.Distance(crack.position, hit.position) < 0.3f, "its sound: the weapon, the material, the frame and the place");
        SoundEntry air = swing.Single(e => e.kind == SoundEvent.Swing);
        T.Check(air.weapon == "baseball_bat" && air.a > 5f && air.loudness > 0.1f, $"the swing: {air.a:F1} m/s, loudness {air.loudness:F2}");

        PieceGroup piece = S_Materials.Promised().First();
        During(() => S_Materials.Falls(piece, S_Materials.Concrete, 2.5f));
        SoundEntry landed = Of(SoundEvent.Landed).Last(), clink = Of(SoundEvent.Sound).Last(s => s.frame == landed.frame && s.note != null && s.note.StartsWith("big piece"));
        T.Check(landed.a == 1f && landed.id == Of(SoundEvent.Break).Last().id && clink.material == "Glass" && clink.floor == "Concrete", $"a big piece of break {landed.id} lands: {clink.material} on {clink.floor}");

        Sim.Run(3f);
        var set = new SoundSet { clips = new[] { FakeMedia.Clip("knock", 3f) } };
        Vector3 near = S_Materials.Near;
        string Dropped(Action play)
        {
            int before = Of(SoundEvent.Dropped).Length;
            play();
            SoundEntry[] now = Of(SoundEvent.Dropped);
            return now.Length == before ? "nothing" : now.Last().note;
        }
        T.Check(Dropped(() => ImpactAudio.Play(set, near, 1f)) == "nothing", "a sound that plays is not left out");
        T.Check(Dropped(() => ImpactAudio.Play(set, near + Vector3.up * 50f, 1f)) == "too far", "too far");
        T.Check(Dropped(() => ImpactAudio.Play(set, near, 0.001f)) == "too soft", "too soft");
        T.Check(Dropped(() => { for (int i = 0; i < 40; i++) ImpactAudio.PlayDebris(set, near, 0.5f); }) == "too many clinks", "too many clinks");
        T.Check(Dropped(() => { for (int i = 0; i < 40; i++) ImpactAudio.Play(set, near, 1f); ImpactAudio.Play(set, near, 0.05f); }) == "louder ones have the voices", "louder ones have the voices");
        GameSettings.EffectsVolume = 0f;
        T.Check(Dropped(() => ImpactAudio.Play(set, near, 1f)) == "slider at 0", "the slider is at 0");
        GameSettings.EffectsVolume = 1f;
    }

    [Test]
    static void S73_ItIsWrittenOnPause_AtARoomChange_AndOnQuit_NeverInBetween_AndNothingIsLost()
    {
        Build();
        Room.StandAndAim(S_Swing.EmptyAir, 1.5f);
        Room.SwingOnce(0.5f);
        SoundEntry[] before = Log;
        T.Check(before.Length > 5 && SoundLog.Path == "", "in memory only");
        SoundLogKeeper keeper = Sim.FindAll<SoundLogKeeper>().Single();
        void Tell(string message, params object[] with) => typeof(SoundLogKeeper).GetMethod(message, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(keeper, with);
        Tell("OnApplicationPause", true);
        string file = SoundLog.Path;
        T.Check(File.Exists(file) && Path.GetDirectoryName(file) == SoundLog.Folder && Log.Length == 0, "pausing the app writes it");
        T.Check(SoundLog.Verdict.StartsWith("sound check: ") && Sim.Logs.Any(l => l.Contains("[Sound check]")), "and checks it");
        Tell("OnApplicationPause", false);
        List<SoundEntry> read = SoundLog.Read(file, out long lost);
        T.Check(lost == 0 && read.Count == before.Length, $"{read.Count} of {before.Length} lines");
        for (int i = 0; i < read.Count; i++)
            T.Check(read[i].kind == before[i].kind && read[i].frame == before[i].frame && read[i].name == (before[i].name ?? "") && Mathf.Abs(read[i].time - before[i].time) < 1e-3f
                && Mathf.Abs(read[i].loudness - before[i].loudness) < 1e-3f && Mathf.Abs(read[i].a - before[i].a) < 1e-3f && read[i].id == before[i].id, $"line {i} reads back as it was");
        FieldInfo style = typeof(DebugHud).GetField("_text", BindingFlags.NonPublic | BindingFlags.Instance);
        Sim.Run(0.5f);
        T.Check(((string)style.GetValue(Sim.FindAll<DebugHud>().Single())).Contains(SoundLog.Verdict), "the phone's readout shows the result: no cable needed");

        string held = File.ReadAllText(file);
        Room.SwingOnce(0.5f);
        T.Check(File.ReadAllText(file) == held, "playing on writes nothing");
        UnityEngine.SceneManagement.SceneManager.LoadScene("Assets/WoodenRoom.unity");
        T.Check(SoundLog.Read(file, out _).Count > read.Count && Of(SoundEvent.Room).Single().name == "WoodenRoom", "a new room writes the old one down, and is named");
        SoundLog.Holding("last");
        ImpactAudio.Play(new SoundSet { clips = new[] { FakeMedia.Clip("last, one", 1f) } }, S_Materials.Near, 1f);
        Sim.ExitPlayMode();
        read = SoundLog.Read(file, out _);
        T.Check(read.Any(e => e.name == "last; one") && SoundLog.Report.Contains("WoodenRoom"), "stopping writes the rest to the same file");
        T.Check(Directory.GetFiles(SoundLog.Folder).Length == 2, "one log and one report a session");
        SoundLogMenu.CheckNow(); // stopped: the newest file of the editor's own folder, if there is one

        // a full memory: the oldest go, and the report says so
        Build();
        for (int i = 0; i < SoundLog.Capacity + 100; i++) SoundLog.Shake(1f);
        T.Check(SoundLog.Lost > 0 && Log.Length == SoundLog.Capacity, $"never more than its fixed memory ({Log.Length})");
        SoundLog.SaveAndCheck();
        T.Check(SoundLog.Report.Contains("lines were lost"), "and it is said");
        Build2();
        SoundLog.Folder = file; // a file where the folder should be
        SoundLog.Shake(1f);
        SoundLog.Save();
        T.Check(Sim.Warnings.Any(w => w.Contains("[Sound log] not written")) && Log.Length > 0, "a disk that can't be written is a warning, and the lines are kept");
        SoundLog.Folder = null;
    }

    static void Build2()
    {
        Room.Build(play: false);
        Room.Play();
    }

    [Test]
    static void S74_ItOnlyLooks_NoGarbage_AndNoneOfItInTheReleasedGame()
    {
        string[] Session(bool on)
        {
            OutputWatcher.Route = new DeskRoute();
            Room.Build(play: false);
            Sim.DebugBuild = on;
            UnityEngine.Random.InitState(7);
            Room.Play();
            T.Check(SoundLog.On == on && Sim.FindAll<SoundLogKeeper>().Any() == on, on ? "a development build keeps the log" : "a release build has none");
            FakeMedia.Sounds.Clear();
            Breakable[] some = { Room.Get("Wine Bottle"), Room.Get("Marble Bust") };
            foreach (Breakable b in some)
            {
                Room.StandAndAim(Room.CenterOf(b), 0.9f);
                Room.SwingOnce(1f);
                LetFall2();
            }
            return FakeMedia.Sounds.Select(s => $"{s.clip.name} {s.time:F4} {s.volume:F4} {s.pitch:F4} {s.position}").Concat(Room.Hits.Select(h => $"{h.impulse:F5} {h.strength:F5} {h.point}")).ToArray();
        }
        string[] with = Session(true), without = Session(false);
        T.Check(with.Length > 5 && with.SequenceEqual(without), $"the same sounds and hits to the last digit, with and without it ({with.Length} and {without.Length}): {string.Join(" | ", with.Except(without).Take(3))}");

        Build();
        var set = new SoundSet { clips = new[] { FakeMedia.Clip("knock", 0.05f) } };
        ImpactAudio audio = ImpactAudio.Instance;
        SoundLogKeeper keeper = Sim.FindAll<SoundLogKeeper>().Single();
        var late = (Action)Delegate.CreateDelegate(typeof(Action), keeper, "LateUpdate");
        Breakable bottle = Room.Get("Wine Bottle");
        void Everything()
        {
            Vector3 at = S_Materials.Near;
            SoundLog.About(bottle, null, at);
            SoundLog.Dropped(set, at, 1f, 1f, "too soft", false);
            SoundLog.Hit(new MeleeHit { breakable = bottle, point = at, strength = 1f }, false);
            SoundLog.Landed(1, true, at);
            SoundLog.Vibration(1f, null);
            SoundLog.Shake(1f);
            SoundLog.Air(at, false);
            SoundLog.CalmNow();
            late();
        }
        Everything();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Everything();
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        T.Check(bytes == 0, $"{bytes} bytes of garbage in 200 rounds");

        foreach (MethodInfo m in typeof(SoundLog).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            string[] only = m.GetCustomAttributes<System.Diagnostics.ConditionalAttribute>().Select(c => c.ConditionString).OrderBy(c => c).ToArray();
            bool hook = new[] { "Holding", "About", "AboutPiece", "Sound", "Dropped", "Loop", "Menu", "Air", "AirEnds", "Hit", "Broke", "Landed", "NeverFell", "Vibration", "Shake", "Output" }.Contains(m.Name);
            if (hook) T.Check(only.SequenceEqual(new[] { "DEVELOPMENT_BUILD", "UNITY_EDITOR" }), $"{m.Name}: its calls are left out of the released game");
        }
        // What stands inside such a call is left out with it: it must not do anything.
        string scripts = Path.Combine(FakeProject.KitRoot, "Assets/_Project/Scripts");
        foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("SoundLog.cs")))
            foreach (System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"SoundLog\.(?!Save|Check|Path|Folder|Verdict|Report|Read)\w+\((.*)\);"))
                T.Check(!System.Text.RegularExpressions.Regex.IsMatch(call.Groups[1].Value, @"\w\(|=[^=]|\+\+|--"), $"{Path.GetFileName(file)}: {call.Value} calls something that a release build would leave out");
    }

    static void LetFall2()
    {
        foreach (PieceGroup g in S_Materials.Promised()) { S_Materials.Falls(g, S_Materials.Concrete, 2.5f); Sim.Step(); }
    }
}
