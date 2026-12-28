using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>Tools > Rage Room > 1. Setup Project. Safe to run as often as you like.</summary>
    public static class RageRoomSetup
    {
        public const string Root = "Assets/_Project";
        /// <summary>Who made what (shown under Credits in the weapon menu), generated from <see cref="CreditsDataPath"/>.</summary>
        public const string CreditsPath = Root + "/Data/Credits.asset";
        public const string CreditsDataPath = Root + "/Data/credits.json";
        /// <summary>This kit's version (CHANGELOG.md). A new one is offered once to each project: see FirstRun.</summary>
        public const string KitVersion = "4.3";

        [MenuItem("Tools/Rage Room/1. Setup Project (layers, physics, material presets)", false, 1)]
        static void SetupProjectMenu() => SetupProject(true);

        /// <summary>The same without the closing dialog, for -executeMethod in batch mode.</summary>
        public static void SetupProjectBatch() => SetupProject(false);

        /// <summary>Creates the layers, collision rules, collider pre-baking and material presets the kit uses.</summary>
        public static void SetupProject(bool showDialog)
        {
            var report = new System.Text.StringBuilder();

            string[] layers = { RageRoomLayers.PlayerLayerName, RageRoomLayers.DebrisLayerName, RageRoomLayers.FreshDebrisLayerName };
            foreach (string layer in layers)
            {
                if (EnsureLayer(layer, out bool created) && created) report.AppendLine("- Added layer: " + layer);
            }

            // The same rules are re-applied at runtime by GameBootstrap, so builds always match.
            int player = LayerMask.NameToLayer(RageRoomLayers.PlayerLayerName);
            int debris = LayerMask.NameToLayer(RageRoomLayers.DebrisLayerName);
            int fresh = LayerMask.NameToLayer(RageRoomLayers.FreshDebrisLayerName);
            if (fresh >= 0) Physics.IgnoreLayerCollision(fresh, fresh, true);
            if (player >= 0 && debris >= 0) Physics.IgnoreLayerCollision(player, debris, true);
            if (player >= 0 && fresh >= 0) Physics.IgnoreLayerCollision(player, fresh, true);

            if (PhysicsProjectSettings.EnsureTemporalGaussSeidel())
                report.AppendLine("- Set the physics solver to Temporal Gauss-Seidel, so stacks stay steady");

            if (!PlayerSettings.bakeCollisionMeshes)
            {
                // Cook mesh colliders when building, never in the middle of a smash.
                PlayerSettings.bakeCollisionMeshes = true;
                report.AppendLine("- Turned on Prebake Collision Meshes");
            }

            // Before any prefab is built, so they all pick up the shared pictures.
            SharedTextures.Unify();

            int presets = DefaultContent.EnsureMaterialPresets();
            if (presets > 0) report.AppendLine($"- Created {presets} material presets in {DefaultContent.ProfilesFolder}");
            int effects = FxContent.EnsureEffects();
            if (effects > 0) report.AppendLine($"- Built {effects} particle effects in {FxContent.Folder}");
            int filled = DefaultContent.FillPresetContent();
            if (filled > 0) report.AppendLine($"- Gave {filled} material presets their sounds, effects and flash colour");
            int recordedFilled = DefaultContent.FillRecordedContent();
            if (recordedFilled > 0) report.AppendLine($"- Gave {recordedFilled} material presets their recorded sounds");
            int recorded = AudioContent.EnsureRecordedImport();
            if (recorded > 0) report.AppendLine($"- Set the import settings of {recorded} recorded sounds (one-shots ADPCM, loops Vorbis, compressed in memory)");
            AudioContent.EnsureSoftSounds(out bool softSounds);
            if (softSounds) report.AppendLine("- Filled the soft things' sounds: " + AudioContent.SoftSoundsPath);
            AudioContent.EnsureMaterialSounds(out bool materialSounds);
            if (materialSounds) report.AppendLine("- Filled the sounds of every material: " + AudioContent.MaterialSoundsPath);
            AudioContent.EnsureCalmSounds(out bool calmSounds);
            if (calmSounds) report.AppendLine("- Filled the calm background sounds: " + AudioContent.CalmBankPath);
            int voices = AudioContent.EnsureWeaponVoices();
            if (voices > 0) report.AppendLine($"- Gave the weapons their own sounds ({voices} files changed)");
            if (WoodContent.TopUpSounds()) report.AppendLine("- Gave the logs all the takes of a real axe in wood");
            if (EnsureCredits(out bool creditsChanged) != null && creditsChanged) report.AppendLine("- Wrote the Credits list: " + CreditsPath);
            DefaultContent.EnsureFeelProfile(out bool feelCreated);
            if (feelCreated) report.AppendLine("- Created the hit-feel profile: " + DefaultContent.FeelProfilePath);
            UiThemeBuilder.Ensure(out bool themeChanged);
            if (themeChanged) report.AppendLine("- Built the menu look: " + UiThemeBuilder.Path);
            RoomLook.EnsurePipeline(report); // HDR, reflection probe box projection, per-pixel lights
            AssetDatabase.SaveAssets();

            if (showDialog)
            {
                string changes = report.Length > 0 ? report.ToString() : "Everything was already set up.\n";
                EditorUtility.DisplayDialog("Rage Room",
                    "Project setup done.\n\n" + changes + "\nNext: Tools > Rage Room > 2. Create Test Room Scene.", "OK");
            }
        }

        /// <summary>Makes sure a named layer exists. Returns false if there was no free slot.</summary>
        // credits.json as written by the content pipeline: Poly Haven's own authors and licences, and the kit's modelled items.
#pragma warning disable 0649 // filled by JsonUtility
        [System.Serializable] sealed class CreditsFile { public PolyHavenCredit[] polyhaven; public ModelledCredit[] modelled; public FontCredit[] fonts, software; }
        [System.Serializable] sealed class PolyHavenCredit { public string id, type, name, licence, url, note; public string[] authors; }
        [System.Serializable] sealed class ModelledCredit { public string id, licence, note; }
        [System.Serializable] sealed class FontCredit { public string id, name, author, licence, url; }
#pragma warning restore 0649

        /// <summary>"dinner_plate_rim" as the Credits page names it: "Dinner Plate Rim".</summary>
        internal static string Pretty(string id)
        {
            var words = id.Split('_');
            for (int i = 0; i < words.Length; i++)
                if (words[i].Length > 0) words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        /// <summary>
        /// Makes Credits.asset from credits.json (the file is the truth: the asset is rewritten whenever they differ, so a
        /// model added to the file shows up on the next Setup). Null, with a warning, if credits.json is missing or broken.
        /// </summary>
        internal static Credits EnsureCredits(out bool changed)
        {
            changed = false;
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>(CreditsDataPath);
            CreditsFile file = null;
            if (data != null)
            {
                try { file = JsonUtility.FromJson<CreditsFile>(data.text); }
                catch (System.ArgumentException) { file = null; }
            }
            if (file == null)
            {
                Debug.LogWarning($"Rage Room: {CreditsDataPath} is missing or not valid JSON, so there is no Credits list. Copy it back from the kit.");
                return AssetDatabase.LoadAssetAtPath<Credits>(CreditsPath);
            }

            var entries = new List<Credits.Entry>();
            foreach (PolyHavenCredit c in file.polyhaven ?? new PolyHavenCredit[0])
                entries.Add(new Credits.Entry
                {
                    what = c.name,
                    author = c.authors != null && c.authors.Length > 0 ? string.Join(", ", c.authors) : "Poly Haven",
                    source = c.url,
                    licence = c.licence,
                });
            foreach (ModelledCredit c in file.modelled ?? new ModelledCredit[0])
                entries.Add(new Credits.Entry
                {
                    what = Pretty(c.id),
                    author = "Made for this kit",
                    source = string.IsNullOrEmpty(c.note) ? "Modelled in Blender for this kit" : c.note,
                    licence = c.licence,
                });

            foreach (FontCredit c in (file.fonts ?? new FontCredit[0]).Concat(file.software ?? new FontCredit[0]))
                entries.Add(new Credits.Entry { what = c.name, author = c.author, source = c.url, licence = c.licence });

            // The sound packs: each source sounds.json names is credited under its own name.
            AudioContent.SoundsFile sounds = AudioContent.LoadSounds();
            if (sounds != null && sounds.sources != null)
                foreach (AudioContent.SoundSource s in sounds.sources)
                    entries.Add(new Credits.Entry { what = s.name, author = s.author, source = s.url, licence = s.licence });

            AudioContent.CalmFile calm = AudioContent.LoadCalm();
            if (calm != null && calm.sources != null)
                foreach (AudioContent.SoundSource s in calm.sources)
                    entries.Add(new Credits.Entry { what = s.name, author = s.author, source = s.url, licence = s.licence });

            var credits = AssetDatabase.LoadAssetAtPath<Credits>(CreditsPath);
            if (credits == null)
            {
                credits = ScriptableObject.CreateInstance<Credits>();
                AssetDatabase.CreateAsset(credits, CreditsPath);
                changed = true;
            }
            if (!SameEntries(credits.entries, entries))
            {
                credits.entries = entries.ToArray();
                EditorUtility.SetDirty(credits);
                changed = true;
            }
            return credits;
        }

        static bool SameEntries(Credits.Entry[] a, List<Credits.Entry> b)
        {
            if (a == null || a.Length != b.Count) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].what != b[i].what || a[i].author != b[i].author || a[i].source != b[i].source || a[i].licence != b[i].licence) return false;
            return true;
        }

        internal static bool EnsureLayer(string name, out bool created)
        {
            created = false;
            if (LayerMask.NameToLayer(name) >= 0) return true;

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return false;
            var tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            if (layers == null) return false;

            // Slots 0-7 are reserved by Unity; user layers start at 8.
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(slot.stringValue)) continue;
                slot.stringValue = name;
                tagManager.ApplyModifiedProperties();
                created = true;
                return true;
            }
            Debug.LogError($"Rage Room: no free layer slot for '{name}'. Free one in Project Settings > Tags and Layers, then run Setup again.");
            return false;
        }

        /// <summary>Creates a folder (and its parents) under Assets if it doesn't exist.</summary>
        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
