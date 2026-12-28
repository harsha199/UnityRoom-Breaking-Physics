using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>Volume buses (Part 3a, Task 2.3): master, effects, ambience, interface.</summary>
static class AB_Volume
{
    static SoundSet One(string name) => new SoundSet { clips = new[] { FakeMedia.Clip(name, 0.2f) }, volume = 1f, pitchRange = new Vector2(1f, 1f) };

    static float PlayOnce(LayeredSound sound, Vector3 at)
    {
        FakeMedia.Sounds.Clear();
        ImpactAudio.PlayLayered(sound, at, 12f, 0.3f, 0.5f, null);
        Sim.Run(0.3f);
        return FakeMedia.Sounds.Count == 0 ? 0f : FakeMedia.Sounds[0].volume;
    }

    [Test]
    static void AB08_TheEffectsVolume_ScalesEveryImpactVoice_AndZeroSilencesThem()
    {
        Room.Build();
        Vector3 near = Room.Cam.transform.position + Vector3.forward;
        var sound = new LayeredSound { light = One("l"), medium = One("m"), heavy = One("h"), mediumAt = 3f, heavyAt = 12f };
        float full = PlayOnce(sound, near);
        T.Check(full > 0.1f, "a blow is audible at the default volumes (" + full + ")");
        T.Near(VolumeBus.Gain(VolumeKind.Effects), 1f, 1e-6f, "effects gain is 1 at the defaults");
        GameSettings.EffectsVolume = 0.5f;
        T.Near(PlayOnce(sound, near), full * 0.5f, 0.01f, "effects 0.5 halves a one-shot");
        GameSettings.MasterVolume = 0.5f;
        T.Near(VolumeBus.Gain(VolumeKind.Effects), 0.25f, 1e-6f, "master and effects multiply");
        T.Near(PlayOnce(sound, near), full * 0.25f, 0.01f, "master 0.5 and effects 0.5 give a quarter");
        GameSettings.EffectsVolume = 0f;
        T.Check(PlayOnce(sound, near) <= 0.0001f, "effects 0 plays nothing");
        // the ambience and interface buses do not touch the effects
        GameSettings.EffectsVolume = 1f; GameSettings.MasterVolume = 1f;
        GameSettings.AmbienceVolume = 0f; GameSettings.InterfaceVolume = 0f;
        T.Near(PlayOnce(sound, near), full, 0.01f, "ambience and interface do not change effects");

        // a loop follows the bus live, without being restarted
        GameSettings.AmbienceVolume = 0.7f; GameSettings.InterfaceVolume = 0.8f;
        SoundSet loopSet = One("roll");
        loopSet.volume = 1f;
        object owner = new object();
        int handle = ImpactAudio.RequestLoop(owner, loopSet, near, 1f, 1f);
        T.Check(handle >= 0, "a loop was granted");
        for (int i = 0; i < 30; i++) { ImpactAudio.UpdateLoop(handle, near, 1f, 1f); Sim.Step(); }
        AudioSource loop = Sim.FindAll<AudioSource>().Where(s => s.loop && s.isPlaying && s.clip != null && s.clip.name == "roll").Single();
        float loopFull = loop.volume;
        T.Check(loopFull > 0.5f, "the loop is audible (" + loopFull + ")");
        GameSettings.EffectsVolume = 0.5f;
        for (int i = 0; i < 30; i++) { ImpactAudio.UpdateLoop(handle, near, 1f, 1f); Sim.Step(); }
        T.Near(loop.volume, loopFull * 0.5f, 0.02f, "turning effects down halves a loop that is already playing");
    }

    [Test]
    static void AB09_InterfaceSounds_FollowTheirOwnBus()
    {
        Sim.Reset();
        FakeProject.Reset();
        SettingsStore.Load();
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        UiSounds.click = One("click");
        FakeMedia.Sounds.Clear();
        UiSounds.Click();
        T.Check(FakeMedia.Sounds.Count == 1, "a click plays one sound");
        T.Near(FakeMedia.Sounds[0].volume, 0.8f, 1e-4f, "at the defaults the interface bus is 0.8");
        GameSettings.EffectsVolume = 0f; GameSettings.AmbienceVolume = 0f;
        FakeMedia.Sounds.Clear();
        UiSounds.Click();
        T.Near(FakeMedia.Sounds[0].volume, 0.8f, 1e-4f, "the effects and ambience buses do not change a click");
        GameSettings.InterfaceVolume = 0.5f; GameSettings.MasterVolume = 0.5f;
        FakeMedia.Sounds.Clear();
        UiSounds.Click();
        T.Near(FakeMedia.Sounds[0].volume, 0.25f, 1e-4f, "interface 0.5 under master 0.5 is a quarter");
        GameSettings.InterfaceVolume = 0f;
        FakeMedia.Sounds.Clear();
        UiSounds.Click();
        T.Check(FakeMedia.Sounds.Count == 0, "interface 0 plays no click");
        UiSounds.click = null;
    }

    [Test]
    static void AB09B_TheRoomTone_FollowsTheAmbienceBus()
    {
        Room.Build();
        AudioSource tone = Sim.FindAll<AudioSource>().Single(s => s.loop && s.spatialBlend == 0f && s.clip != null && s.clip.name.StartsWith("room_tone"));
        Sim.Step();
        T.Near(tone.volume, 0.25f * GameSettings.StartAmbienceVolume / 0.7f, 0.005f, "a new install starts the tone at 30%");
        GameSettings.AmbienceVolume = 0f;
        Sim.Step();
        T.Near(tone.volume, 0f, 1e-5f, "ambience 0 silences the tone");
        GameSettings.AmbienceVolume = 0.35f; GameSettings.MasterVolume = 0.5f;
        Sim.Step();
        T.Near(tone.volume, 0.25f * 0.35f * 0.5f / 0.7f, 0.005f, "ambience and master scale it live");
    }
}
