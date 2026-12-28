using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Finds the kit's sounds: the clips Tools/ContentGen/make_sfx.py writes to Assets/_Project/Audio/Generated, named
    /// Base_01.wav, Base_02.wav... (for example Glass_Break_01..04). Replace a file with your own recording under the
    /// same name and everything that uses it picks it up. Add Base_05.wav and the next Create Test Room Scene puts it in
    /// the room's surfaces and tools; a material preset that already has its clips keeps them, so add it to the preset's
    /// sound set in the Inspector.
    /// </summary>
    internal static class AudioContent
    {
        internal const string Folder = RageRoomSetup.Root + "/Audio/Generated";

        /// <summary>The recordings (Tools/ContentGen/audio/build_sounds.py) and sounds.json, which says what each file is.</summary>
        internal const string RecordedFolder = RageRoomSetup.Root + "/Audio/Recorded";
        internal const string SoundsJsonPath = RecordedFolder + "/sounds.json";

        /// <summary>The soft things' recordings (Part 2), in a Resources folder so SoftSounds finds them in any room.</summary>
        internal const string SoftSoundsPath = RageRoomSetup.Root + "/Resources/" + SoftSounds.ResourceName + ".asset";

        /// <summary>A sound for every family of materials, in a Resources folder so MaterialSounds finds it in any room.</summary>
        internal const string MaterialSoundsPath = RageRoomSetup.Root + "/Resources/" + MaterialSounds.ResourceName + ".asset";

        /// <summary>The blow (N·s) at which a material's hit is at full volume when nothing else says so: scenery and loose things under a weapon.</summary>
        const float MaterialLoudImpulse = 10f;

        /// <summary>The weapons' own sounds and voices.json, which says how each weapon mixes them (Tools/ContentGen/audio/make_weapon_voices.py).</summary>
        internal const string WeaponsFolder = RageRoomSetup.Root + "/Audio/Weapons";
        internal const string VoicesFolder = RageRoomSetup.Root + "/ScriptableObjects/WeaponVoices";

        /// <summary>The calm background loops and calm.json, which says what each is (Tools/ContentGen/audio/make_calm_sounds.py).</summary>
        internal const string CalmFolder = RageRoomSetup.Root + "/Audio/Calm";
        internal const string CalmBankPath = RageRoomSetup.Root + "/Resources/" + CalmBank.ResourceName + ".asset";

#pragma warning disable 0649 // filled by JsonUtility
        [System.Serializable] internal sealed class CalmFile { public int version; public SoundSource[] sources; public CalmEntry[] sounds; }
        [System.Serializable] internal sealed class CalmEntry { public string id, name, file, source, licence; public float volume, deepHz; }
        [System.Serializable] sealed class VoicesFile { public int version; public VoiceEntry[] voices; }
        [System.Serializable] sealed class VoiceEntry { public string id, weapon, chop; public float fullSpeed, brightShare, chopPitch, flightSpeed; }
        [System.Serializable] internal sealed class SoundsFile { public int version; public SoundSource[] sources; public SoundEntry[] sounds; }
        [System.Serializable] internal sealed class SoundSource { public string id, name, author, url, licence; }
        [System.Serializable] internal sealed class SoundEntry { public string id, layer, kind, source, licence, credit; public bool stereo; public string[] files; }
#pragma warning restore 0649

        /// <summary>sounds.json as a list, or null if the recordings aren't in the project (then the kit plays its generated sounds).</summary>
        internal static SoundsFile LoadSounds()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(SoundsJsonPath);
            if (text == null) return null;
            try { return JsonUtility.FromJson<SoundsFile>(text.text); }
            catch (System.ArgumentException) { return null; }
        }

        /// <summary>Which recorded material a preset sounds like: glass, ceramic, wood, metal, stone, electronics, plastic, paper or soft.</summary>
        internal static string FamilyOf(string preset)
        {
            switch (preset)
            {
                case "Glass": case "Tempered_Glass": case "Laminated_Glass": case "LaminatedGlass": return "glass";
                case "Ceramic": case "Porcelain_Heavy": case "PorcelainHeavy": case "Terracotta": return "ceramic";
                case "Wood_Light": case "WoodLight": case "Wood_Heavy": case "WoodHeavy": return "wood";
                case "Metal": case "Sheet_Metal": return "metal";
                case "Stone": return "stone";
                case "Electronics": return "electronics";
                case "Plastic": case "Polycarbonate": return "plastic";
                case "Cardboard":
                case "PapierMache": return "paper";
                case "Food": return "soft";
                default: return null;
            }
        }

        /// <summary>True if the recorded sounds are in the project (their list, and at least the first clip of it).</summary>
        internal static bool RecordedAvailable() => Recorded("glass.hit", SoundChoice.Layer.Light).HasClips;

        /// <summary>
        /// A recorded sound at all three strengths ("glass.hit"), as a layered sound: the medium recording from a quarter
        /// of the loud impulse (N·s) and the heavy one from the loud impulse itself.
        /// </summary>
        internal static LayeredSound Layered(string id, float loudImpulse)
        {
            return new LayeredSound
            {
                light = Recorded(id, SoundChoice.Layer.Light), medium = Recorded(id, SoundChoice.Layer.Medium), heavy = Recorded(id, SoundChoice.Layer.Heavy),
                mediumAt = loudImpulse * 0.25f, heavyAt = loudImpulse, referenceSize = 0.3f,
            };
        }

        /// <summary>Puts a recorded sound's takes into a slot that has none. Returns true if the slot changed.</summary>
        internal static bool FillRecorded(ref SoundSet slot, string id, float volume, Vector2 pitch)
        {
            if (slot != null && slot.HasClips) return false;
            SoundSet set = Recorded(id, SoundChoice.Layer.Light);
            if (!set.HasClips) return false;
            set.volume = volume;
            set.pitchRange = pitch;
            slot = set;
            return true;
        }

        /// <summary>
        /// The takes of a recorded sound ("glass.hit") at a strength, as a sound set. A sound recorded as one 'any' layer
        /// (a loop, a landing) answers every layer. Empty if the recordings aren't there.
        /// </summary>
        internal static SoundSet Recorded(string id, SoundChoice.Layer layer)
        {
            var set = new SoundSet { clips = new AudioClip[0], volume = 1f, pitchRange = new Vector2(0.97f, 1.03f) };
            SoundsFile file = LoadSounds();
            if (file == null || file.sounds == null) return set;
            string want = layer.ToString().ToLowerInvariant();
            SoundEntry found = null;
            foreach (SoundEntry s in file.sounds)
            {
                if (s.id != id) continue;
                if (s.layer == want) { found = s; break; }
                if (s.layer == "any") found = s;
            }
            if (found == null) return set;
            var clips = new List<AudioClip>();
            foreach (string name in found.files)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RecordedFolder}/{name}");
                if (clip != null) clips.Add(clip);
            }
            set.clips = clips.ToArray();
            return set;
        }

        /// <summary>
        /// Import settings for the recordings (spec §6.9 Memory): a one-shot is ADPCM and stays so in memory, a quarter of its
        /// unpacked size and next to nothing to decode; a loop is Vorbis, kept compressed. Returns how many files were changed.
        /// </summary>
        internal static int EnsureRecordedImport()
        {
            SoundsFile file = LoadSounds();
            if (file == null || file.sounds == null) return 0;
            int changed = 0;
            foreach (SoundEntry sound in file.sounds)
            {
                bool loop = sound.kind == "loop";
                foreach (string name in sound.files)
                {
                    if (Import($"{RecordedFolder}/{name}", loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM)) changed++;
                }
            }
            return changed;
        }

        /// <summary>Compressed in memory and loaded with the scene: loading on first play stalls the frame the first thing breaks. True if it changed.</summary>
        static bool Import(string path, AudioCompressionFormat format)
        {
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return false;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            if (settings.compressionFormat == format && settings.loadType == AudioClipLoadType.CompressedInMemory && settings.preloadAudioData) return false;
            settings.preloadAudioData = true;
            settings.compressionFormat = format;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            if (format == AudioCompressionFormat.Vorbis) settings.quality = 0.6f;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            return true;
        }

        /// <summary>
        /// Makes each weapon's <see cref="WeaponVoice"/> from voices.json and the files beside it, and gives it to the weapon
        /// definitions that exist. A sound set that has clips keeps them (yours stay); the numbers follow voices.json. The files
        /// are ADPCM, loops too (its blocks fit them, so they close without a gap). Returns how many files were made or changed.
        /// </summary>
        internal static int EnsureWeaponVoices()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(WeaponsFolder + "/voices.json");
            if (text == null) return 0;
            VoicesFile file = JsonUtility.FromJson<VoicesFile>(text.text);
            int changed = 0;
            foreach (VoiceEntry e in file.voices)
            {
                string path = $"{VoicesFolder}/{e.id}.asset";
                var voice = AssetDatabase.LoadAssetAtPath<WeaponVoice>(path);
                bool dirty = voice == null;
                if (dirty)
                {
                    RageRoomSetup.EnsureFolder(VoicesFolder);
                    voice = ScriptableObject.CreateInstance<WeaponVoice>();
                    AssetDatabase.CreateAsset(voice, path);
                }
                dirty |= FillVoice(voice, e);
                if (dirty) { EditorUtility.SetDirty(voice); changed++; }
            }
            foreach (VoiceEntry e in file.voices)
            {
                var def = AssetDatabase.LoadAssetAtPath<WeaponDef>($"{WeaponBuilder.DefsFolder}/{e.weapon}.asset");
                if (def != null && GiveVoice(def)) { EditorUtility.SetDirty(def); changed++; }
            }
            return changed;
        }

        /// <summary>Points a weapon at its voice, or one for each model where the models have their own (the balls). True if it changed.</summary>
        internal static bool GiveVoice(WeaponDef def)
        {
            WeaponVoice Of(string id) => AssetDatabase.LoadAssetAtPath<WeaponVoice>($"{VoicesFolder}/{id}.asset");
            WeaponVoice own = Of(def.id);
            var each = new WeaponVoice[0];
            if (own == null && def.variants != null && def.variants.Length > 0)
            {
                each = new WeaponVoice[def.variants.Length];
                for (int i = 0; i < each.Length; i++) each[i] = def.variants[i] != null ? Of(def.variants[i].name) : null;
                own = each[0];
            }
            if (own == null) return false;
            bool same = def.voice == own && def.variantVoices != null && def.variantVoices.Length == each.Length;
            for (int i = 0; same && i < each.Length; i++) same = def.variantVoices[i] == each[i];
            if (same) return false;
            def.voice = own;
            def.variantVoices = each;
            return true;
        }

        static bool FillVoice(WeaponVoice v, VoiceEntry e)
        {
            bool changed = false;
            void Number(ref float slot, float value) { if (value > 0f && !Mathf.Approximately(slot, value)) { slot = value; changed = true; } }
            Number(ref v.fullSpeed, e.fullSpeed);
            Number(ref v.brightShare, e.brightShare);
            Number(ref v.flightSpeed, e.flightSpeed);

            void Own(ref SoundSet slot, string what, float volume, float spread, int takes)
            {
                var clips = new List<AudioClip>();
                for (int i = 1; i <= Mathf.Max(1, takes); i++)
                {
                    string path = $"{WeaponsFolder}/{e.id}_{what}{(takes > 0 ? "_" + i : "")}.wav";
                    changed |= Import(path, AudioCompressionFormat.ADPCM);
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null) clips.Add(clip);
                }
                if (clips.Count == 0 || (slot != null && slot.HasClips)) return;
                slot = new SoundSet { clips = clips.ToArray(), volume = volume, pitchRange = new Vector2(1f - spread, 1f + spread) };
                changed = true;
            }
            void Shared(ref SoundSet slot, string id, float volume, Vector2 pitch) => changed |= FillRecorded(ref slot, id, volume, pitch);

            Own(ref v.airBody, "air_body", 1f, 0f, 0);
            Own(ref v.airBright, "air_bright", 1f, 0f, 0);
            Own(ref v.hit.light, "hit_light", 0.9f, 0.02f, 3);
            Own(ref v.hit.medium, "hit_medium", 0.9f, 0.02f, 3);
            Own(ref v.hit.heavy, "hit_heavy", 0.9f, 0.02f, 3);
            Own(ref v.slice, "slice", 0.9f, 0.04f, 3);
            Own(ref v.release, "release", 1f, 0.04f, 0);
            Own(ref v.flight, "flight", 1f, 0f, 0);
            Own(ref v.land, "land", 1f, 0.03f, 3);
            Own(ref v.valveOn, "valve_on", 1f, 0.02f, 0);
            Own(ref v.hiss, "hiss", 1f, 0f, 0);
            Own(ref v.sputter, "sputter", 1f, 0.02f, 0);
            Own(ref v.valveOff, "valve_off", 1f, 0.02f, 0);
            if (!string.IsNullOrEmpty(e.chop)) Shared(ref v.chop, e.chop, 1f, new Vector2(0.96f, 1.04f) * e.chopPitch);
            if (e.id == "bowling_ball")
            {
                Shared(ref v.roll, "bowling.roll", 0.7f, new Vector2(1f, 1f));
                Shared(ref v.rollThump, "bowling.thump", 0.6f, Pitch(1f));
            }
            return changed;
        }

        /// <summary>
        /// A set made from a recording that has more takes since (weapon.chop) gets them all, with its volume and pitch as they
        /// are. A set with any other clip in it is yours, and stays. True if it changed.
        /// </summary>
        internal static bool TopUp(SoundSet set, string id, SoundChoice.Layer layer)
        {
            if (set == null || !set.HasClips) return false;
            AudioClip[] all = Recorded(id, layer).clips;
            if (all.Length <= set.clips.Length) return false;
            foreach (AudioClip clip in set.clips) if (System.Array.IndexOf(all, clip) < 0) return false;
            set.clips = all;
            return true;
        }

        /// <summary>
        /// The soft sound bank, made if missing; each of its sets that has no clips gets its recording. Null if there is no
        /// bank and the recordings aren't in the project.
        /// </summary>
        internal static SoftSoundBank EnsureSoftSounds() => EnsureSoftSounds(out _);

        internal static SoftSoundBank EnsureSoftSounds(out bool changed)
        {
            changed = false;
            var bank = AssetDatabase.LoadAssetAtPath<SoftSoundBank>(SoftSoundsPath);
            if (bank == null)
            {
                if (!Recorded("fabric.rip_short", SoundChoice.Layer.Light).HasClips) return null;
                RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Resources");
                bank = ScriptableObject.CreateInstance<SoftSoundBank>();
                AssetDatabase.CreateAsset(bank, SoftSoundsPath);
                changed = true;
            }
            bool filled = false;
            filled |= FillRecorded(ref bank.ripShort, "fabric.rip_short", 0.9f, Pitch(1f));
            filled |= FillRecorded(ref bank.ripMedium, "fabric.rip_medium", 0.95f, Pitch(1f));
            filled |= FillRecorded(ref bank.ripLong, "fabric.rip_long", 1f, Pitch(1f));
            filled |= FillRecorded(ref bank.thump, "soft.thump", 1f, Pitch(1f));
            filled |= FillRecorded(ref bank.puff, "stuffing.puff", 0.8f, Pitch(1f));
            filled |= FillRecorded(ref bank.swish, "cloth.swish", 0.7f, Pitch(1f));
            filled |= FillRecorded(ref bank.clank, "chain.clank", 0.9f, Pitch(1f));
            filled |= FillRecorded(ref bank.rattle, "candy.rattle", 0.8f, Pitch(1f));
            filled |= FillRecorded(ref bank.crack, "papier.crack", 1f, Pitch(1f));
            filled |= FillRecorded(ref bank.creak, "rope.creak", 0.6f, new Vector2(0.97f, 1.03f));
            filled |= FillRecorded(ref bank.pour, "sand.pour", 0.8f, new Vector2(1f, 1f));
            filled |= Fill(ref bank.swingLow, "Swing_Air_Low", 0.9f, new Vector2(1f, 1f));
            filled |= Fill(ref bank.swingEdge, "Swing_Air_Edge", 0.9f, new Vector2(1f, 1f));
            if (filled) { EditorUtility.SetDirty(bank); changed = true; }
            return bank;
        }

        /// <summary>
        /// The material sound bank, made if missing: an entry for each family, with every empty sound of it filled from the
        /// recordings (yours stay). Null if there is no bank and the recordings aren't in the project.
        /// </summary>
        internal static MaterialSoundBank EnsureMaterialSounds(out bool changed)
        {
            changed = false;
            var bank = AssetDatabase.LoadAssetAtPath<MaterialSoundBank>(MaterialSoundsPath);
            if (bank == null)
            {
                if (!RecordedAvailable()) return null;
                RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Resources");
                bank = ScriptableObject.CreateInstance<MaterialSoundBank>();
                AssetDatabase.CreateAsset(bank, MaterialSoundsPath);
                changed = true;
            }
            bool filled = false;
            var families = new List<FamilySounds>(bank.families);
            foreach (SoundFamily family in System.Enum.GetValues(typeof(SoundFamily)))
            {
                string id = family.ToString().ToLowerInvariant();
                FamilySounds entry = families.Find(f => f != null && f.family == family);
                if (entry == null) { entry = new FamilySounds { family = family }; families.Add(entry); filled = true; }
                filled |= DefaultContent.FillLayers(ref entry.hit, id + ".hit", MaterialLoudImpulse);
                filled |= DefaultContent.FillLayers(ref entry.breaks, id + ".break", MaterialLoudImpulse);
                filled |= FillRecorded(ref entry.landing, id + ".debris", 0.7f, new Vector2(0.9f, 1.1f));
            }
            bank.families = families.ToArray();
            if (filled) { EditorUtility.SetDirty(bank); changed = true; }
            return bank;
        }

        /// <summary>calm.json, or null if the calm sounds aren't in the project.</summary>
        internal static CalmFile LoadCalm()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(CalmFolder + "/calm.json");
            if (text == null) return null;
            try { return JsonUtility.FromJson<CalmFile>(text.text); }
            catch (System.ArgumentException) { return null; }
        }

        /// <summary>
        /// The calm sound bank, made if missing. A choice that has a clip keeps it, with its numbers (yours stay). The loops are
        /// Vorbis, and unlike every other sound they are not loaded with the scene: only the chosen one is, in the background.
        /// Null if there is no bank and the loops aren't in the project.
        /// </summary>
        internal static CalmBank EnsureCalmSounds(out bool changed)
        {
            changed = false;
            var bank = AssetDatabase.LoadAssetAtPath<CalmBank>(CalmBankPath);
            CalmFile file = LoadCalm();
            if (file == null || file.sounds == null) return bank;
            if (bank == null)
            {
                RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Resources");
                bank = ScriptableObject.CreateInstance<CalmBank>();
                AssetDatabase.CreateAsset(bank, CalmBankPath);
                changed = true;
            }
            var entries = new List<CalmBank.Entry>(bank.entries);
            bool filled = false;
            foreach (CalmEntry e in file.sounds)
            {
                int choice = System.Array.IndexOf(CalmBank.Ids, e.id);
                if (choice <= 0) continue;
                string path = $"{CalmFolder}/{e.file}";
                changed |= ImportCalm(path);
                CalmBank.Entry entry = entries.Find(x => x != null && x.choice == (CalmChoice)choice);
                if (entry != null && entry.clip != null) continue;
                if (entry == null) entries.Add(entry = new CalmBank.Entry { choice = (CalmChoice)choice });
                entry.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                entry.volume = e.volume;
                entry.deepHz = e.deepHz;
                filled = true;
            }
            if (filled)
            {
                bank.entries = entries.ToArray();
                EditorUtility.SetDirty(bank);
                changed = true;
            }
            return bank;
        }

        static bool ImportCalm(string path)
        {
            const float Quality = 0.35f;
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return false;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            if (settings.compressionFormat == AudioCompressionFormat.Vorbis && settings.loadType == AudioClipLoadType.CompressedInMemory && !settings.preloadAudioData
                && Mathf.Approximately(settings.quality, Quality) && importer.loadInBackground) return false;
            settings.preloadAudioData = false;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.quality = Quality;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = true;
            importer.SaveAndReimport();
            return true;
        }

        static readonly HashSet<string> s_warned = new HashSet<string>();

        /// <summary>Every clip named {baseName}_01, _02... in order, up to the first number that's missing.</summary>
        internal static AudioClip[] Clips(string baseName)
        {
            var clips = new List<AudioClip>();
            if (string.IsNullOrEmpty(baseName)) return clips.ToArray();
            for (int i = 1; i < 100; i++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Folder}/{baseName}_{i:00}.wav");
                if (clip == null) break;
                clips.Add(clip);
            }
            if (clips.Count == 0 && s_warned.Add(baseName))
                Debug.LogWarning($"Rage Room: no sounds named {baseName}_01.wav... in {Folder}. Copy the kit's Audio folder " +
                                 "into your project, or run Tools/ContentGen/make_sfx.py.");
            return clips.ToArray();
        }

        /// <summary>A sound set of all the {baseName} clips, played at this volume with a random pitch in the range.</summary>
        internal static SoundSet Set(string baseName, float volume, Vector2 pitch)
            => new SoundSet { clips = Clips(baseName), volume = volume, pitchRange = pitch };

        /// <summary>A pitch range centred on a value, +/- 6%: enough variety that repeats don't sound copied.</summary>
        internal static Vector2 Pitch(float centre) => new Vector2(centre * 0.94f, centre * 1.06f);

        /// <summary>Puts the {baseName} clips into a slot that has none. Returns true if the slot changed.</summary>
        internal static bool Fill(ref SoundSet slot, string baseName, float volume, Vector2 pitch)
        {
            if (string.IsNullOrEmpty(baseName) || (slot != null && slot.HasClips)) return false;
            SoundSet set = Set(baseName, volume, pitch);
            if (!set.HasClips) return false;
            slot = set;
            return true;
        }
    }
}
