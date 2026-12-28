using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>Sound and particle pools: hard caps so a shelf of glass doesn't ask for hundreds of voices.</summary>
static class F_AudioFx
{
    static SoundSet Clips(float seconds = 1f)
        => new SoundSet { clips = new[] { FakeMedia.Clip("a", seconds), FakeMedia.Clip("b", seconds), FakeMedia.Clip("c", seconds) } };

    [Test]
    static void F01_Sounds_NeverMoreThanTheVoiceLimit_LoudestWin()
    {
        Room.Build();
        ImpactAudio audio = Sim.FindAll<ImpactAudio>().Single();
        SoundSet set = Clips();
        Vector3 nearby = Room.Cam.transform.position + Vector3.forward;

        FakeMedia.Sounds.Clear();
        for (int i = 0; i < 100; i++) ImpactAudio.Play(set, nearby, 0.5f);
        T.Check(FakeMedia.Sounds.Count == 15 && audio.ActiveVoices == 15, $"100 requests in one frame play on 15 voices, 3 of the 18 are kept for big landings ({FakeMedia.Sounds.Count} played)");

        ImpactAudio.Play(set, nearby, 0.2f);
        T.Check(FakeMedia.Sounds.Count == 15, "a quieter sound cannot push out a louder one");
        ImpactAudio.Play(set, nearby, 1f);
        T.Check(FakeMedia.Sounds.Count == 16 && audio.ActiveVoices == 15, "a louder sound takes over the weakest voice");
        ImpactAudio.Play(set, nearby + Vector3.forward * 100f, 1f);
        T.Check(FakeMedia.Sounds.Count == 16, "a sound too far away to hear is not played at all");
        ImpactAudio.Play(new SoundSet(), nearby, 1f);
        ImpactAudio.Play(null, nearby, 1f);
        T.Check(FakeMedia.Sounds.Count == 16, "an empty sound set is silently ignored");

        Sim.Run(1.3f);
        T.Check(audio.ActiveVoices == 0, "voices free up when their clips end");
        T.Check(FakeMedia.Sounds.All(s => s.pitch >= 0.94f && s.pitch <= 1.06f), "pitch varies only slightly");
        T.Check(FakeMedia.Sounds.Take(15).All(s => Mathf.Abs(s.volume - 0.575f) < 0.01f), "volume follows how hard the hit was");

        var picks = Enumerable.Range(0, 300).Select(_ => set.Pick()).ToList();
        T.Check(Enumerable.Range(1, 299).All(i => picks[i] != picks[i - 1]), "the same clip never plays twice in a row");
        T.Check(picks.Distinct().Count() == 3, "all clips get used");
    }

    [Test]
    static void F02_DebrisClinks_AreRateLimited()
    {
        Room.Build();
        ImpactAudio audio = Sim.FindAll<ImpactAudio>().Single();
        SoundSet set = Clips(0.05f); // short clicks, so voices are never the limit here
        Vector3 nearby = Room.Cam.transform.position + Vector3.forward;

        FakeMedia.Sounds.Clear();
        for (int i = 0; i < 200; i++) ImpactAudio.PlayDebris(set, nearby, 1f);
        int burst = FakeMedia.Sounds.Count;
        T.Check(burst >= 5 && burst <= 7, $"200 clinks in one frame: only a short burst gets through ({burst})");

        FakeMedia.Sounds.Clear();
        for (int frame = 0; frame < 60; frame++)
        {
            for (int i = 0; i < 50; i++) ImpactAudio.PlayDebris(set, nearby, 1f);
            Sim.Step();
        }
        T.Check(FakeMedia.Sounds.Count >= 20 && FakeMedia.Sounds.Count <= audio.maxDebrisClinksPerSecond + 2,
            $"3000 clink requests in a second: about {audio.maxDebrisClinksPerSecond} are played ({FakeMedia.Sounds.Count})");
        T.Note($"burst {burst}, then {FakeMedia.Sounds.Count} clinks in one second out of 3000 requested");
    }

    [Test]
    static void F03_BreakingThings_PlaysTheirSoundsAndEffects()
    {
        Room.Build(play: false);
        // an effect prefab somebody left on "looping" (a common mistake)
        var effectObject = new GameObject("GlassBurst");
        ParticleSystem effect = effectObject.AddComponent<ParticleSystem>();
        effectObject.MarkAsset(true, "Assets/_Project/Prefabs/FX/GlassBurst.prefab");
        T.Check(effect.main.loop, "(the effect prefab is set to loop)");
        Room.Play();

        Breakable bottle = Room.Get("Wine Bottle");
        BreakableMaterialProfile glass = bottle.profile;
        glass.breakLayers = new LayeredSound(); // the 3.2 sounds (the recorded layers are S14's)
        glass.landingSounds = new SoundSet();
        glass.breakSounds = Clips();
        glass.debrisSounds = Clips(0.1f);
        glass.breakEffect = effect;

        FakeMedia.Sounds.Clear();
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        Room.SwingOnce(1f);
        T.Check(bottle.IsBroken, "the bottle broke");
        T.Check(FakeMedia.Sounds.Any(s => glass.breakSounds.clips.Contains(s.clip)), "its break sound played");
        // 4.0: the real bottle's dust chips play their own crumbs effect (FX_GlassCrumbs); the profile's break effect plays once
        int burst = FakeMedia.EffectsPlayed.Count(e => e.name.StartsWith("GlassBurst"));
        T.Check(burst == 1, $"its break effect played once ({burst}; all: {string.Join(",", FakeMedia.EffectsPlayed.Select(e => e.name))})");
        PooledFx pooled = Sim.FindAll<PooledFx>().Single(p => p.name.StartsWith("GlassBurst"));
        T.Check(!pooled.Particles.main.loop, "the pooled copy had looping switched off, so it can finish");
        T.Check((pooled.transform.position - Room.Hits.First(h => h.broke).point).magnitude < 0.01f, "the effect appeared at the point of impact");
        Sim.Run(0.7f);
        T.Check(!pooled.gameObject.activeInHierarchy, "when the effect finished it parked itself in the pool");

        // a piece landing makes a clink
        Fragment shard = Sim.FindAll<Fragment>().First(f => f.gameObject.activeInHierarchy);
        Collider floor = Sim.Find("Floor (concrete)").GetComponent<Collider>();
        int before = FakeMedia.Sounds.Count;
        FakePhysics.SendCollisionEnter(shard.PieceCollider, floor, shard.transform.position, Vector3.up, Vector3.down * 3f, Vector3.up * 0.2f);
        T.Check(FakeMedia.Sounds.Count == before + 1 && glass.debrisSounds.clips.Contains(FakeMedia.Sounds.Last().clip), "a shard landing plays a debris clink");
        FakePhysics.SendCollisionEnter(shard.PieceCollider, floor, shard.transform.position, Vector3.up, Vector3.down * 3f, Vector3.up * 0.2f);
        T.Check(FakeMedia.Sounds.Count == before + 1, "but the same shard doesn't clink again within a tenth of a second");
    }

    [Test]
    static void F04_EffectPool_CapsCopies_AndReusesThem()
    {
        Room.Build(play: false);
        var effectObject = new GameObject("Dust");
        ParticleSystem effect = effectObject.AddComponent<ParticleSystem>();
        effectObject.MarkAsset(true, "Assets/_Project/Prefabs/FX/Dust.prefab");
        Room.Play();
        FxPool pool = Sim.FindAll<FxPool>().Single();

        for (int i = 0; i < 10; i++) FxPool.Play(effect, new Vector3(i, 1f, 0f), Quaternion.identity);
        T.Check(FakeMedia.EffectsPlayed.Count == pool.maxPerEffect, $"10 requests at once: only {pool.maxPerEffect} copies play ({FakeMedia.EffectsPlayed.Count})");
        // the room's own effects are pooled from the start (AO06): count this effect's copies
        int Copies() => Sim.FindAll<PooledFx>().Count(fx => fx.Prefab == effect);
        T.Check(Copies() == pool.maxPerEffect, "and only that many copies exist");
        Sim.Run(0.7f);
        T.Check(Sim.FindAll<PooledFx>().All(fx => !fx.gameObject.activeInHierarchy), "all of them return to the pool when finished");

        for (int round = 0; round < 5; round++)
        {
            for (int i = 0; i < 4; i++) FxPool.Play(effect, Vector3.up, Quaternion.identity);
            Sim.Run(0.7f);
        }
        T.Check(Copies() == pool.maxPerEffect, "20 more plays over time create no new copies");
        T.Check(FakeMedia.EffectsPlayed.Count == pool.maxPerEffect + 20, "and every one of those plays happened");
        FxPool.Play(null, Vector3.zero, Quaternion.identity); // a profile with no effect assigned
    }
}
