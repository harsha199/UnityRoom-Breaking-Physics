using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Every weapon has its own sound: its air, its knock, its edge, its flight, its spray (sound plan, phase 2).</summary>
static class S_Voices
{
    static List<string> Heard() => FakeMedia.Sounds.Select(s => s.clip.name).ToList();
    static int Count(string part) => FakeMedia.Sounds.Count(s => s.clip.name.Contains(part));
    static float Volume(string part) => FakeMedia.Sounds.Where(s => s.clip.name.Contains(part)).Select(s => s.volume).DefaultIfEmpty(0f).Max();
    static AudioSource[] Loops(string clip) => Sim.FindAll<AudioSource>().Where(s => s.isPlaying && s.loop && s.clip != null && s.clip.name == clip).ToArray();
    static string Played => string.Join(", ", Heard());
    static IEnumerable<WeaponDef> Swung => Room.Arsenal.weapons.Where((w, i) => i < Room.Arsenal.hands.Length && Room.Arsenal.hands[i] != null);

    [Test]
    static void S31_All18Weapons_HaveTheirOwnVoice_AndNoTwoShareASound()
    {
        Room.Build(play: false);
        WeaponDef[] all = Sim.FindAll<Arsenal>().Single().weapons;
        T.Check(all.Length == 18, $"18 weapons ({all.Length})");
        var owner = new Dictionary<AudioClip, string>();
        void Own(string who, SoundSet set, int takes, string what)
        {
            T.Check(set != null && set.HasClips && set.clips.Length == takes && set.clips.All(c => c != null), $"{who}: {takes} of {what}");
            foreach (AudioClip clip in set.clips)
            {
                T.Check(!owner.TryGetValue(clip, out string other), $"{who} and {other} share {clip.name}");
                owner[clip] = who;
                var settings = ((AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip))).defaultSampleSettings;
                T.Check(settings.compressionFormat == AudioCompressionFormat.ADPCM && settings.loadType == AudioClipLoadType.CompressedInMemory && settings.preloadAudioData, $"{clip.name}: ADPCM, compressed in memory, loaded with the scene");
            }
        }
        foreach (WeaponDef def in all)
        {
            WeaponVoice v = def.voice;
            T.Check(v != null, $"{def.id} has a voice");
            if (def.kind == WeaponKind.Blunt || def.kind == WeaponKind.Blade)
            {
                Own(def.id, v.airBody, 1, "air"); Own(def.id, v.airBright, 1, "bright air");
                Own(def.id, v.hit.light, 3, "light hits"); Own(def.id, v.hit.medium, 3, "medium hits"); Own(def.id, v.hit.heavy, 3, "heavy hits");
                T.Check(v.fullSpeed > 10f && v.fullSpeed < 45f, $"{def.id}: full speed {v.fullSpeed}");
                if (def.kind == WeaponKind.Blade) { Own(def.id, v.slice, 3, "slices"); T.Check(v.Chops, $"{def.id} bites into wood"); }
                else T.Check(!v.Chops && !v.Slices, $"{def.id} is blunt");
                continue;
            }
            WeaponVoice[] voices = def.id == "balls" ? def.variantVoices : new[] { v };
            T.Check(voices.Length == (def.id == "balls" ? 2 : 1), "the baseball and the football each have one");
            foreach (WeaponVoice x in voices)
            {
                Own(x.name, x.release, 1, "release"); Own(x.name, x.flight, 1, "flight"); Own(x.name, x.land, 3, "landings");
                T.Check(x.flightSpeed > 3f, $"{x.name}: thrown at {x.flightSpeed} m/s");
            }
            if (def.kind == WeaponKind.Spray) { Own(def.id, v.valveOn, 1, "valve"); Own(def.id, v.hiss, 1, "hiss"); Own(def.id, v.sputter, 1, "sputter"); Own(def.id, v.valveOff, 1, "valve off"); }
            if (def.kind == WeaponKind.Rolled) T.Check(v.roll.HasClips && v.rollThump.HasClips, "the bowling ball rolls and thumps");
        }
        WeaponDef balls = all.Single(w => w.id == "balls");
        for (int i = 0; i < 2; i++) T.Check(balls.VoiceFor(i).release.clips[0].name == balls.variants[i].name + "_release", $"{balls.variants[i].name} has its own voice");
        T.Check(AudioContent.EnsureWeaponVoices() == 0, "a second Setup changes nothing");
        string[] files = Directory.GetFiles(Path.Combine(FakeProject.KitRoot, AudioContent.WeaponsFolder), "*.wav").Select(Path.GetFileNameWithoutExtension).ToArray();
        string[] unused = files.Except(owner.Keys.Select(c => c.name)).ToArray();
        T.Check(unused.Length == 0, "no file is left over: " + string.Join(", ", unused));
        T.Note($"{files.Length} files, {owner.Keys.Sum(c => c.length) * 44100 * 36 / 64 / 1e6:F1} MB in the app");
    }

    [Test]
    static void S32_AFullSwingIsLouderAndHigherThanATap_InTheWeaponsOwnAir_AndABladeIsAsLoudFlatAsEdgeFirst()
    {
        Room.Build();
        foreach (string id in Swung.Select(w => w.id).ToArray())
        {
            Room.Equip(id);
            Room.StandAndAim(S_Swing.EmptyAir, 1.5f);
            FakeMedia.Sounds.Clear();
            var full = S_Swing.Loudest(S_Swing.Swing(1.6f));
            string[] air = Heard().Where(n => n.Contains("_air_")).Distinct().OrderBy(n => n).ToArray();
            T.Check(air.SequenceEqual(new[] { id + "_air_body", id + "_air_bright" }) && Heard().Count == 2, $"{id}: only its own air ({Played})");
            Sim.Run(0.5f);
            var tap = S_Swing.Loudest(S_Swing.Swing(0f));
            Sim.Run(0.5f);
            T.Check(full.heard > tap.heard && full.pitch > tap.pitch, $"{id}: full {full.heard:F2} at {full.pitch:F2}, tap {tap.heard:F2} at {tap.pitch:F2}");
            WeaponVoice v = Room.Swing.Current.voice;
            foreach (float ofFull in new[] { 0.3f, 0.7f, 1.1f })
            {
                double Power(float led) { float mix = v.Brightness(ofFull, led) * Mathf.PI * 0.5f; return Math.Pow(v.airBody.volume * Mathf.Cos(mix), 2) + Math.Pow(v.airBright.volume * Mathf.Sin(mix), 2); }
                T.Check(Math.Abs(Power(WeaponVoice.Led(1f)) / Power(WeaponVoice.Led(0f)) - 1.0) < 0.05, $"{id}: as loud with its edge as with its flat");
            }
        }
    }

    [Test]
    static void S33_TheWeaponIsHeard_OnAHit_AndUnderABreak_InThatFrame_Once()
    {
        Room.Build();
        foreach (string id in new[] { "frying_pan", "iron_rod", "sledgehammer_01" })
        {
            Room.Equip(id);
            Breakable bust = Room.Get("Marble Bust");
            float hit = Blow(bust, id, out bool broke);
            if (!broke) T.Check(hit > 0.1f, $"{id} is heard on marble ({hit:F2})");
        }
        Room.Build();
        Room.Equip("frying_pan");
        Breakable bottle = Room.Get("Wine Bottle");
        float under = Blow(bottle, "frying_pan", out bool smashed);
        T.Check(smashed && under > 0.05f, $"the pan is heard as the bottle breaks ({under:F2})");
        T.Check(FakeMedia.Sounds.Any(s => s.clip.name.StartsWith("glass_break")), $"and the bottle over it ({Played})");
        MeleeWeapon pan = Room.Hand("frying_pan");
        Sim.Run(0.5f);
        FakeMedia.Sounds.Clear();
        Breakable plate = Room.Get("Dinner Plate");
        pan.PlayHitSounds(plate, plate.GetComponentInChildren<Collider>(), Room.Cam.transform.position + Vector3.forward, Vector3.up, pan.loudImpulse * 3f, 0f);
        T.Check(under < Volume("frying_pan_hit_heavy") * 0.8f, $"softer than its plain hit ({Volume("frying_pan_hit"):F2})");

        // a swing's first blow on 'target'; how loud the weapon's own knock was in the frame of the blow
        float Blow(Breakable target, string id, out bool broke)
        {
            Room.StandAndAim(Room.TopOf(target), 0.9f);
            Room.Hits.Clear();
            FakeMedia.Sounds.Clear();
            FakeInput.Press(Mouse.current.leftButton);
            Sim.Run(1f);
            FakeInput.Release(Mouse.current.leftButton);
            for (int i = 0; i < 120 && Room.Hits.Count == 0; i++) Sim.Step();
            T.Check(Room.Hits.Count > 0, $"{id} lands");
            T.Check(Count("_hit_") >= 1 && Count(id + "_hit_") == 1, $"{id}: one knock in the frame it lands ({Played})");
            broke = Room.Hits.Any(h => h.broke);
            float volume = Volume(id + "_hit_");
            Sim.Run(0.6f);
            return volume;
        }
    }

    [Test]
    static void S34_AnAxeBitesWood_AndWoodThatBreaksHasASoundOfItsOwn()
    {
        WoodLog log = AR_WoodLog.Furnish()[0];
        WoodProfile p = log.profile;
        T.Check(p.chop.clips.Length == 6, $"the log has all six takes of the axe ({p.chop.clips.Length})");
        var chops = AudioContent.Recorded("weapon.chop", SoundChoice.Layer.Medium).clips.Select(c => c.name).ToHashSet();
        var gives = new[] { SoundChoice.Layer.Light, SoundChoice.Layer.Medium, SoundChoice.Layer.Heavy }.Select(l => AudioContent.Recorded("wood.break", l).clips.Select(c => c.name).ToHashSet()).ToArray();
        T.Check(!gives.Any(g => g.Overlaps(chops)), "a break is never a chop's recording");
        T.Check(p.crack.clips.All(c => gives[0].Contains(c.name)) && p.shatter.clips.All(c => gives[1].Contains(c.name)) && p.breakInTwo.clips.All(c => gives[2].Contains(c.name)), "a crack, a piece coming off and breaking through each have their own");
        T.Check(p.breakInTwo.clips.Min(c => c.length) > 3f * p.chop.clips.Max(c => c.length), "breaking through goes on: the fibres tear and the pieces drop");
        T.Check(p.breakInTwo.clips.Max(c => c.length) < 3f, "but not over 3 s");

        // an axe swung until the log has given way: every blow that lands is one bite, louder alone than under a break
        Room.Equip("wooden_axe");
        WoodPiece piece = log.pieces[0];
        float alone = 0f, under = 0f;
        int breaks = 0, bites = 0;
        for (int k = 0; k < 40 && (breaks == 0 || bites == 0); k++)
        {
            Room.StandAndAim(piece.transform.position + Vector3.up * (0.16f - 0.02f * (k % 3)), 0.95f);
            Room.Hits.Clear();
            FakeMedia.Sounds.Clear();
            Room.SwingOnce(1.2f);
            if (!Room.Hits.Any(h => h.chopped)) { Sim.Run(0.5f); continue; }
            int bite = FakeMedia.Sounds.Count(s => chops.Contains(s.clip.name));
            T.Check(bite == 1, $"one bite a blow ({Played})");
            float loud = FakeMedia.Sounds.Where(s => chops.Contains(s.clip.name)).Max(s => s.volume);
            if (FakeMedia.Sounds.Any(s => gives.Any(g => g.Contains(s.clip.name)))) { breaks++; under = Mathf.Max(under, loud); }
            else { bites++; alone = Mathf.Max(alone, loud); }
            Sim.Run(1f);
        }
        T.Check(breaks > 0 && bites > 0, $"some blows stick and some open the wood ({bites}, {breaks})");
        T.Check(under < alone, $"the wood leads when it gives way (the axe {alone:F2} alone, {under:F2} under it)");

        Room.Equip("chef_knife");
        T.Check(Room.Swing.Current.voice.chop.clips.All(c => c.name.StartsWith("weapon_nick")), "a small blade bites with lighter recordings");
    }

    [Test]
    static void S35_AThrow_IsReleased_FliesAndStopsAtTheFirstTouch_AndLands_AndAHandfulTakesTwoLoops()
    {
        Room.Build();
        var throws = Sim.FindAll<ThrowController>().Single();
        T.Check(throws.GetComponent<ThrownVoice>() != null, "the throwing hand has its voice, in a room built before it existed too");
        Rigidbody thrown = null;
        throws.Thrown += (b, d) => thrown = b;
        void Throw(float hold) { throws.BeginWindup(); Sim.Run(hold); throws.Release(); }

        foreach (string id in new[] { "stones", "balls", "bowling_ball" })
        {
            Room.Equip(id);
            Room.StandAndAim(new Vector3(0f, 2.2f, 4.5f), 5f);
            FakeMedia.Sounds.Clear();
            Throw(0.8f);
            string name = id == "balls" ? "baseball_01" : id;
            T.Check(thrown != null && Count(name + "_release") == 1, $"{id}: the release ({Played})");
            Sim.Run(0.1f);
            AudioSource[] air = Loops(name + "_flight");
            T.Check(air.Length == 1 && air[0].volume > 0.1f, $"{id} is heard in the air");
            T.Check(Vector3.Distance(air[0].transform.position, thrown.position) < 0.5f, $"{id}: the sound flies with it");
            FakeMedia.Sounds.Clear();
            Collider wall = Sim.Find("Steel Throwing Wall").GetComponent<Collider>();
            float speed = thrown.linearVelocity.magnitude;
            FakePhysics.SendCollisionEnter(thrown.GetComponentInChildren<Collider>(), wall, thrown.position, Vector3.back, Vector3.back * speed, Vector3.back * speed * thrown.mass);
            T.Check(Count(name + "_land") == 1, $"{id} lands in that frame ({Played})");
            Sim.Run(0.1f);
            T.Check(Loops(name + "_flight").Length == 0, $"{id}: the flight has stopped");
            thrown.gameObject.SetActive(false);
            Sim.Run(0.5f);
        }

        Room.Equip("stones");
        Room.StandAndAim(new Vector3(0f, 2.2f, 4.5f), 5f);
        int most = 0;
        for (int i = 0; i < 10; i++)
        {
            Throw(0.02f);
            Sim.Step();
            most = Mathf.Max(most, Loops("stones_flight").Count(s => s.volume > 0f));
        }
        var flights = (Array)typeof(ThrownVoice).GetField("_flights", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(throws.GetComponent<ThrownVoice>());
        T.Check(flights.Length == 2 && most >= 1 && most <= 4, $"a handful of stones: two in the air heard, the older ones fading out ({most})");
        T.Check(Sim.FindAll<ImpactAudio>().Single().voices + 2 <= 32, "never more than 32 voices");
    }

    [Test]
    static void S36_TheExtinguisher_Hisses_NeverLouderAsItEmpties_AndStopsWhenLetGo_Emptied_OrPutAway()
    {
        Room.Build();
        var spray = Sim.FindAll<Extinguisher>().Single();
        Room.Equip("korean_fire_extinguisher_01");
        AudioSource Hiss() => Loops("korean_fire_extinguisher_01_hiss").SingleOrDefault();
        FakeMedia.Sounds.Clear();
        spray.BeginSpray();
        Sim.Run(0.3f);
        T.Check(Count("valve_on") == 1 && Hiss() != null, $"the valve opens and it hisses ({Played})");
        spray.EndSpray();
        Sim.Run(0.1f);
        T.Check(Hiss() == null && Count("valve_off") == 1 && Count("sputter") == 0, "let go: the hiss stops, the valve closes");

        spray.BeginSpray();
        Sim.Run(0.2f);
        Room.Arsenal.Equip("baseball_bat");
        Sim.Run(0.2f);
        T.Check(Hiss() == null, "put away: silent");
        Room.Equip("korean_fire_extinguisher_01");

        spray.Recharge();
        spray.BeginSpray();
        Sim.Run(0.2f);
        float last = 1f, first = Hiss().volume;
        while (spray.IsSpraying)
        {
            Sim.Step();
            if (Hiss() == null || !spray.IsSpraying) break;
            T.Check(Hiss().volume <= last + 1e-4f, $"never louder ({last:F3} -> {Hiss().volume:F3} with {spray.SprayLeft:F1} s left)");
            last = Hiss().volume;
        }
        T.Check(spray.IsEmpty && last < 0.5f * first, $"it fades from {first:F2} to {last:F2}");
        Sim.Run(0.1f);
        T.Check(Hiss() == null && Count("sputter") == 1, "empty: a last sputter");
    }

    [Test]
    static void S37_FlightAndSpray_AllocateNothing_AndNoSoundChangesABreak()
    {
        Room.Build();
        var throws = Sim.FindAll<ThrowController>().Single();
        Room.Equip("stones");
        Room.StandAndAim(new Vector3(0f, 2.2f, 4.5f), 5f);
        throws.BeginWindup(); Sim.Run(0.5f); throws.Release();
        Sim.Step();
        T.Check(Loops("stones_flight").Length == 1, "(a stone is in the air)");
        long Bytes(MonoBehaviour on)
        {
            var update = (Action)Delegate.CreateDelegate(typeof(Action), on, "Update");
            update();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) update();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        long flight = Bytes(throws.GetComponent<ThrownVoice>());
        Sim.Run(3f);
        Room.Equip("korean_fire_extinguisher_01");
        var spray = Sim.FindAll<Extinguisher>().Single();
        spray.BeginSpray();
        Sim.Run(0.2f);
        long hiss = Bytes(spray.GetComponent<SprayVoice>());
        T.Check(flight == 0 && hiss == 0, $"1,000 frames allocate nothing (flight {flight}, spray {hiss} bytes)");

        string Break(bool voices)
        {
            Room.Build();
            UnityEngine.Random.InitState(5);
            Room.Equip("frying_pan");
            if (!voices) Room.Swing.Current.voice = null;
            Breakable bottle = Room.Get("Wine Bottle");
            Room.StandAndAim(Room.TopOf(bottle), 0.9f);
            Room.Hits.Clear();
            Room.SwingOnce(1f);
            return string.Join("; ", Room.Hits.Select(h => $"{h.breakable} {h.broke} {h.impulse:F3} {h.strength:F3}"));
        }
        string with = Break(true), without = Break(false);
        T.Check(with == without && with.Length > 0, $"the same blow with its sound ({with}) and without ({without})");
    }
}
