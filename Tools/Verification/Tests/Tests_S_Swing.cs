using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The sound of a swing follows the weapon, frame by frame (sound plan, phase 1).</summary>
static class S_Swing
{
    /// <summary>One frame of a swing: when it ended (s since the button was released) and what was seen and heard then.</summary>
    internal struct Moment
    {
        public float time, speed, heard, pitch, bright;
        public bool striking, frozen;
        public Vector3 tip, sound;
    }

    internal static readonly Vector3 EmptyAir = new Vector3(-0.6f, 1.4f, -1.6f);

    internal static AudioSource Voice(int i) => Sim.Find("Swing " + i).GetComponent<AudioSource>();

    static Vector3 Tip(MeleeWeapon weapon)
    {
        Vector3 hand = weapon.grip != null ? weapon.grip.position : weapon.transform.position;
        return weapon.strikePoints.Where(p => p != null).Select(p => p.position).OrderByDescending(p => (p - hand).sqrMagnitude).First();
    }

    /// <summary>
    /// How loud the two loops are at the ear. A weapon's own two are equally loud to it (make_weapon_voices.py checks that).
    /// Of the shared ones, the low band (330 Hz) sounds about 6 dB weaker than its level and the bright one (2.6 kHz) about
    /// 1 dB stronger (A-weighting). Past its minimum distance a voice fades as 1 / distance.
    /// </summary>
    static float Heard()
    {
        float Ear(AudioSource s) => !s.isPlaying ? 0f
            : s.volume * Mathf.Min(1f, s.minDistance / Vector3.Distance(s.transform.position, Room.Cam.transform.position));
        bool own = Room.Swing.Current != null && Room.Swing.Current.voice != null;
        float low = Ear(Voice(0)) * (own ? 1f : 0.5f), bright = Ear(Voice(1)) * (own ? 1f : 1.12f);
        return Mathf.Sqrt(low * low + bright * bright);
    }

    /// <summary>Wind up for 'charge' seconds, let go, and write down every frame until the weapon rests again.</summary>
    internal static List<Moment> Swing(float charge, float dt = 1f / 60f)
    {
        Room.Hits.Clear();
        MeleeWeapon weapon = Room.Swing.Current;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(dt);
        if (charge > 0f) Sim.Run(charge, dt);
        FakeInput.Release(Mouse.current.leftButton);
        var moments = new List<Moment>();
        Vector3 last = Tip(weapon);
        float time = 0f;
        do
        {
            Sim.Step(dt);
            time += dt;
            Vector3 tip = Tip(weapon);
            moments.Add(new Moment
            {
                time = time, speed = (tip - last).magnitude / dt, heard = Heard(), pitch = Voice(0).pitch,
                bright = Voice(1).volume / Mathf.Max(1e-4f, Voice(0).volume),
                striking = weapon.IsStriking, frozen = Time.deltaTime <= 0f, tip = tip, sound = Voice(0).transform.position,
            });
            last = tip;
        } while (Room.Swing.IsBusy && time < 5f);
        T.Check(!Room.Swing.IsBusy, "the swing ended");
        return moments;
    }

    static Moment Fastest(List<Moment> swing) => swing.Where(m => m.striking).OrderByDescending(m => m.speed).First();
    internal static Moment Loudest(List<Moment> swing) => swing.OrderByDescending(m => m.heard).First();

    /// <summary>Milliseconds from the true top speed (this swing measured at 480 frames a second) to the loudest frame at 'dt'.</summary>
    static float Late(float charge, float dt)
    {
        float top = Fastest(Swing(charge, 1f / 480f)).time;
        Sim.Run(0.5f);
        List<Moment> swing = Swing(charge, dt);
        Sim.Run(0.5f);
        Moment loudest = Loudest(swing);
        T.Check(loudest.heard > 0.02f, $"the swing is heard ({loudest.heard:F2})");
        Moment fastest = Fastest(swing);
        T.Check(loudest.speed > fastest.speed * 0.97f, $"the loudest frame is one the weapon is fastest in ({loudest.speed:F1} of {fastest.speed:F1} m/s; {string.Join(" ", swing.Where(m => m.striking).Select(m => $"{m.speed:F1}/{m.heard:F3}"))})");
        return (loudest.time - top) * 1000f;
    }

    [Test]
    static void S25_TheWhoosh_IsLoudest_Within30ms_OfTheTipsTopSpeed_ForAnyWeaponWindUpAndFrameRate()
    {
        Room.Build();
        float worst = 0f, worstSlow = 0f;
        int weapons = 0;
        foreach (string id in Room.Arsenal.weapons.Where((w, i) => i < Room.Arsenal.hands.Length && Room.Arsenal.hands[i] != null).Select(w => w.id).ToArray())
        {
            Room.Equip(id);
            weapons++;
            foreach (bool overhead in new[] { false, true })
            {
                Room.StandAndAim(overhead ? new Vector3(-0.6f, 0.9f, -1.6f) : EmptyAir, overhead ? 0.4f : 1.5f);
                foreach (float charge in new[] { 0f, 1.6f })
                {
                    float late = Late(charge, 1f / 60f);
                    T.Check(Mathf.Abs(late) <= 30f, $"{id}, {(overhead ? "overhead" : "sideways")}, wound up {charge:F1} s: loudest {late:F0} ms from top speed");
                    worst = Mathf.Max(worst, Mathf.Abs(late));
                }
            }
            Room.StandAndAim(EmptyAir, 1.5f);
            worstSlow = Mathf.Max(worstSlow, Mathf.Abs(Late(1.6f, 1f / 30f))); // Late checks it is the fastest frame shown
        }
        T.Check(weapons == 14, $"all 14 swung weapons ({weapons})");
        T.Note($"loudest point at most {worst:F0} ms from top speed at 60 fps ({weapons} weapons, sideways and overhead, tap and full), {worstSlow:F0} ms at 30 fps; before the phone's own output delay");
    }

    [Test]
    static void S26_ItStays_WhenTheSwingsSpeed_Arc_OrCurve_IsChanged()
    {
        Room.Build();
        SwingController swing = Room.Swing;
        MeleeWeapon bat = swing.Current;
        Room.StandAndAim(EmptyAir, 1.5f);
        float worst = 0f;
        void Check(string what)
        {
            float late = Late(1f, 1f / 60f);
            T.Check(Mathf.Abs(late) <= 30f, $"{what}: loudest {late:F0} ms from top speed");
            worst = Mathf.Max(worst, Mathf.Abs(late));
        }
        float normal = swing.fastestSwing;
        swing.fastestSwing = 0.1f; Check("a swing nearly twice as fast");
        swing.fastestSwing = 0.6f; Check("a swing three times as slow");
        swing.fastestSwing = normal;
        Vector3 end = bat.followThroughPose;
        bat.followThroughPose = new Vector3(-18f, -30f, 0f); Check("a shorter arc");
        bat.followThroughPose = new Vector3(40f, -150f, 30f); Check("a longer, tilted arc");
        bat.followThroughPose = end;
        swing.swingCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.6f, 0.15f), new Keyframe(1f, 1f)); Check("a swing that is fastest late");
        T.Note($"loudest point at most {worst:F0} ms from top speed after changing the swing");
    }

    [Test]
    static void S27_ABlockedHit_CutsTheWhooshInThatFrame_TheFreezeIsSilent_AndSlowMotionIsSofterAndLower()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        Room.StandAndAim(Room.TopOf(bust), 0.9f);
        List<Moment> swing = Swing(1f);
        T.Check(Room.WasHit(bust) && Room.HitOn(bust).blocked, "(the bust stops the bat)");
        int stop = swing.FindIndex(m => !m.striking);
        T.Check(stop > 0 && swing[stop - 1].heard > 0.15f, $"the bat is in full voice the frame before ({swing[stop - 1].heard:F2})");
        T.Check(swing[stop].heard < swing[stop - 1].heard * 0.35f, $"the frame it is stopped, the whoosh is gone ({swing[stop - 1].heard:F2} -> {swing[stop].heard:F2})");
        T.Check(swing.Any(m => m.frozen) && swing.Where(m => m.frozen).All(m => m.heard == 0f), "no whoosh during the hit freeze");

        Sim.Run(1f);
        Room.StandAndAim(EmptyAir, 1.5f);
        Moment normal = Loudest(Swing(1f));
        Sim.Run(0.5f);
        var owner = new object();
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Run(1f);
        TimeControl.HoldScale(owner, 0.3f);
        Sim.Step();
        FakeInput.Release(Mouse.current.leftButton);
        float loud = 0f, pitch = 0f;
        for (int i = 0; i < 120 && Room.Swing.IsBusy; i++) { Sim.Step(); if (Heard() > loud) { loud = Heard(); pitch = Voice(0).pitch; } }
        TimeControl.ReleaseScale(owner);
        T.Check(loud > 0.01f && loud < normal.heard * 0.6f && pitch < normal.pitch * 0.9f, $"in slow motion the same swing is softer ({normal.heard:F2} -> {loud:F2}) and lower ({normal.pitch:F2} -> {pitch:F2})");
    }

    [Test]
    static void S28_TheWhoosh_SitsAtTheTip_RisesWithSpeed_IsBrighterEdgeFirst_AndIsSilentBetweenSwings()
    {
        Room.Build();
        ImpactAudio audio = Sim.FindAll<ImpactAudio>().Single();
        Room.StandAndAim(EmptyAir, 1.5f);
        Sim.Run(0.2f);
        T.Check(Heard() == 0f && audio.ActiveVoices == 0, "at rest: silent, no voice in use");
        Room.Player.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * Room.Player.transform.rotation;
        Sim.Step();
        T.Check(Heard() == 0f, "turning round with the weapon at rest makes no whoosh");
        Room.StandAndAim(EmptyAir, 1.5f);

        List<Moment> full = Swing(1f);
        T.Check(full.Where(m => m.striking).All(m => Vector3.Distance(m.tip, m.sound) < 1e-3f), "the sound is at the tip in every frame of the swing");
        T.Check(audio.ActiveVoices == 0, "the swing's two voices are free again afterwards");
        Moment top = Loudest(full), start = full.First(m => m.striking);
        T.Check(top.pitch > start.pitch + 0.05f, $"faster is higher ({start.pitch:F2} -> {top.pitch:F2})");
        Sim.Run(0.5f);
        Moment tap = Loudest(Swing(0f));
        T.Check(top.heard > tap.heard * 1.3f, $"a wound-up swing is louder than a tap ({tap.heard:F2} -> {top.heard:F2})");

        for (float v = 0f; v < 60f; v += 0.5f)
            T.Check(SwingVoice.Loudness(v + 0.5f) > SwingVoice.Loudness(v) && SwingVoice.Pitch(v + 0.5f) > SwingVoice.Pitch(v), $"louder and higher at every step ({v} m/s)");
        T.Check(SwingVoice.Brightness(15f, 1f) > SwingVoice.Brightness(15f, 0f) + 0.2f, "a blade led by its edge is brighter than its flat");

        Room.Equip("antique_katana_01");
        Room.StandAndAim(EmptyAir, 1.5f);
        Blade blade = Room.Swing.Current.GetComponent<Blade>();
        Vector3 edge = blade.edgeDirection;
        float edgeFirst = Loudest(Swing(1f)).bright;
        Sim.Run(0.5f);
        blade.edgeDirection = Vector3.Cross(edge, blade.edgeTo - blade.edgeFrom).normalized; // the same swing with the flat
        float flatFirst = Loudest(Swing(1f)).bright;
        T.Check(edgeFirst > flatFirst * 1.2f, $"the katana sings with its edge ({edgeFirst:F2}) more than with its flat ({flatFirst:F2})");

        // no whoosh recording on top: only the loops play
        FakeMedia.Sounds.Clear();
        Sim.Run(0.5f);
        Swing(1f);
        T.Check(!FakeMedia.Sounds.Any(s => s.clip.name.ToLowerInvariant().Contains("whoosh")), "the old one-shot whoosh doesn't play as well");
        T.Check(FakeMedia.Sounds.Count(s => s.clip.name.StartsWith("antique_katana_01_air_")) == 2, "a swing starts its two loops once");
    }

    [Test]
    static void S29_AMovingThingsSound_GoesWithIt_AndStaysPutOnceItIsGone()
    {
        Room.Build();
        var set = new SoundSet { clips = new[] { FakeMedia.Clip("knock", 2f) } };
        var sound = new LayeredSound { medium = set };
        Vector3 near = Room.Cam.transform.position + Vector3.forward;
        var thing = new GameObject("Bottle");
        thing.transform.position = near;
        AudioSource Playing() => Sim.FindAll<AudioSource>().Single(s => s.isPlaying && s.clip == set.clips[0]);

        ImpactAudio.PlayLayered(sound, near + Vector3.up * 0.1f, 5f, 0.3f, 0.5f, thing);
        thing.transform.position += Vector3.right * 2f;
        thing.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
        Sim.Step();
        T.Near(Vector3.Distance(Playing().transform.position, thing.transform.position - Vector3.up * 0.1f), 0f, 1e-3f, "the knock moved and turned with the bottle");
        Vector3 last = Playing().transform.position;
        thing.SetActive(false); // broken, or back in its pool
        Sim.Step();
        thing.transform.position += Vector3.right * 5f;
        thing.SetActive(true);
        Sim.Step();
        T.Near(Vector3.Distance(Playing().transform.position, last), 0f, 1e-4f, "once the bottle is gone its sound rings out where it was");

        Sim.Run(2.5f);
        ImpactAudio.PlayDebris(set, near, 0.8f, 1f, thing.transform);
        UnityEngine.Object.DestroyImmediate(thing);
        Sim.Step();
        T.Near(Vector3.Distance(Playing().transform.position, near), 0f, 1e-4f, "a destroyed thing's sound stays too");
        Sim.Run(2.5f);
        ImpactAudio.Play(set, near, 0.8f);
        Sim.Step();
        T.Near(Vector3.Distance(Playing().transform.position, near), 0f, 1e-4f, "a voice used again doesn't chase its last owner");
    }

    [Test]
    static void S30_TheSwingSound_AllocatesNothing_AndTheProjectAsksForTheShortestAudioBuffer()
    {
        Room.Build();
        Room.StandAndAim(EmptyAir, 1.5f);
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Run(0.5f);
        T.Check(Voice(0).isPlaying, "(winding up: the loops run)");
        var voice = Sim.FindAll<SwingVoice>().Single();
        var update = (Action)Delegate.CreateDelegate(typeof(Action), voice, "Update");
        update();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) update();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        FakeInput.Release(Mouse.current.leftButton);
        T.Check(bytes == 0, $"1000 frames of swing sound allocate nothing ({bytes} bytes)");

        string audio = File.ReadAllText(Path.Combine(FakeProject.KitRoot, "ProjectSettings/AudioManager.asset"));
        T.Check(audio.Contains("m_RequestedDSPBufferSize: 256") && audio.Contains("m_DSPBufferSize: 256"), "Project Settings > Audio > DSP Buffer Size is Best latency (256 samples, about 5 ms)");
        T.Check(audio.Contains("m_RealVoiceCount: 32") && Sim.FindAll<ImpactAudio>().Single().voices + 2 <= 32, "the effects leave voices for the room tone and the music");
    }
}
