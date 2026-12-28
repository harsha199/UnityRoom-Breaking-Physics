// Stand-in for the UnityEditor APIs the kit's editor tools use, backed by an in-memory "project":
// assets by path, prefabs as detached object trees, layers in a fake TagManager. Not shipped with the kit.
#pragma warning disable CS1591, CS0649
using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FakeUnity
{
    /// <summary>The fake project on disk. Test scaffolding.</summary>
    public static class FakeProject
    {
        public static readonly Dictionary<string, Object> Assets = new Dictionary<string, Object>();
        public static readonly HashSet<string> Folders = new HashSet<string>();
        public static readonly Dictionary<string, UnityEditor.AssetImporter> Importers = new Dictionary<string, UnityEditor.AssetImporter>();
        public static readonly List<string> Dialogs = new List<string>();
        public static readonly List<string> SavedScenes = new List<string>();
        public static int BakesStarted;
        /// <summary>The running bake ends: as a success (lightmaps made, bakeCompleted raised) or a failure or cancel.
        /// Then the editor updates once, as Unity's would.</summary>
        public static void FinishBake(bool success)
        {
            UnityEditor.Lightmapping.Finish(success);
            UnityEditor.EditorApplication.update?.Invoke();
        }
        /// <summary>Materials whose keywords and blend states were set up the way URP's material Inspector does it.</summary>
        public static readonly List<Material> KeywordSetups = new List<Material>();
        /// <summary>Objects stored inside another asset's file (AssetDatabase.AddObjectToAsset), by that file's path.</summary>
        public static readonly Dictionary<string, List<Object>> SubAssets = new Dictionary<string, List<Object>>();
        /// <summary>Reflection probes baked to a file (Lightmapping.BakeReflectionProbe), with the path.</summary>
        public static readonly List<(ReflectionProbe probe, string path)> ProbeBakes = new List<(ReflectionProbe, string)>();
        /// <summary>Meshes given lightmap UVs (Unwrapping.GenerateSecondaryUVSet).</summary>
        public static readonly List<Mesh> Unwrapped = new List<Mesh>();
        /// <summary>The URP template's pipeline assets, one per quality level (as in a new Unity 6 URP project).</summary>
        public static UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset MobilePipeline, PcPipeline;
        /// <summary>The button a two-button dialog gets: true = the first (OK) button, false = Cancel.</summary>
        public static bool DialogAnswer = true;
        /// <summary>Objects whose changes on a prefab instance were recorded as overrides (so they're saved with the scene).</summary>
        public static readonly List<Object> RecordedModifications = new List<Object>();
        /// <summary>Whether a progress bar is on screen (EditorUtility.DisplayProgressBar until ClearProgressBar).</summary>
        public static bool ProgressBarOpen;
        /// <summary>EditorPrefs: per machine in Unity; cleared with the project here, so tests don't leak into each other.</summary>
        public static readonly Dictionary<string, string> Prefs = new Dictionary<string, string>();
        /// <summary>The editor is compiling scripts / importing assets (EditorApplication.isCompiling / isUpdating).</summary>
        public static bool Compiling, Updating;

        static Object LoadResource(string path, Type type)
        {
            foreach (KeyValuePair<string, Object> kv in Assets)
            {
                int at = kv.Key.IndexOf("/Resources/" + path + ".", StringComparison.Ordinal);
                if (at < 0 || kv.Value == null || !type.IsInstanceOfType(kv.Value)) continue;
                if (kv.Key.IndexOf('/', at + "/Resources/".Length + path.Length) >= 0) continue;
                return kv.Value;
            }
            return null;
        }

        public static void Reset()
        {
            UnityEngine.Resources.Loader = LoadResource;
            Assets.Clear(); Folders.Clear(); Importers.Clear(); Dialogs.Clear(); SavedScenes.Clear(); KeywordSetups.Clear(); BakesStarted = 0; UnityEditor.Lightmapping.ResetStatics(); UnityEditor.EditorApplication.update = null;
            SubAssets.Clear(); ProbeBakes.Clear(); Unwrapped.Clear();
            DialogAnswer = true; RecordedModifications.Clear(); ProgressBarOpen = false; Prefs.Clear(); Compiling = Updating = false;
            UnityEditor.EditorApplication.delayCall = null;
            Folders.Add("Assets");
            UnityEditor.Lightmapping.s_settings = null;

            // A URP project, as Unity 6's URP template makes it: a Mobile and a PC quality level, each with its own asset.
            Folders.Add("Assets/Settings");
            MobilePipeline = PipelineAsset("Assets/Settings/Mobile_RPAsset.asset");
            PcPipeline = PipelineAsset("Assets/Settings/PC_RPAsset.asset");
            UnityEngine.QualitySettings.s_levels.Clear();
            UnityEngine.QualitySettings.s_levels.Add(("Mobile", MobilePipeline));
            UnityEngine.QualitySettings.s_levels.Add(("PC", PcPipeline));
            UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = PcPipeline;
            UnityEditor.EditorBuildSettings.scenes = new UnityEditor.EditorBuildSettingsScene[0];
            UnityEditor.PlayerSettings.bakeCollisionMeshes = false;
            UnityEditor.Selection.objects = new Object[0];
            ImportKitFiles();
            ImportModelData();
        }

        // ---- The kit's model data (Assets/Models/**/*.json: manifests and glue graphs), imported as text assets ----

        static List<(string path, string text)> s_modelData;

        /// <summary>
        /// Every .json under the kit's Assets/Models (each item's manifest and break graph) as a TextAsset, as Unity imports
        /// them. The files are read from disk once per test run; each reset gets fresh TextAsset objects.
        /// </summary>
        static void ImportModelData()
        {
            if (s_modelData == null)
            {
                s_modelData = new List<(string, string)>();
                string root = KitRoot;
                string models = root != null ? System.IO.Path.Combine(root, "Assets", "Models") : null;
                if (models != null && System.IO.Directory.Exists(models))
                    foreach (string file in System.IO.Directory.GetFiles(models, "*.json", System.IO.SearchOption.AllDirectories))
                        s_modelData.Add((System.IO.Path.GetRelativePath(root, file).Replace('\\', '/'), System.IO.File.ReadAllText(file)));
                string data = root != null ? System.IO.Path.Combine(root, "Assets", "_Project", "Data") : null; // credits.json, sounds.json, Rooms/*.layout.json
                if (data != null && System.IO.Directory.Exists(data))
                    foreach (string file in System.IO.Directory.GetFiles(data, "*.json", System.IO.SearchOption.AllDirectories))
                        s_modelData.Add((System.IO.Path.GetRelativePath(root, file).Replace('\\', '/'), System.IO.File.ReadAllText(file)));
                string recorded = root != null ? System.IO.Path.Combine(root, "Assets", "_Project", "Audio") : null; // Recorded/sounds.json, Weapons/voices.json
                if (recorded != null && System.IO.Directory.Exists(recorded))
                    foreach (string file in System.IO.Directory.GetFiles(recorded, "*.json", System.IO.SearchOption.AllDirectories))
                        s_modelData.Add((System.IO.Path.GetRelativePath(root, file).Replace('\\', '/'), System.IO.File.ReadAllText(file)));
                s_modelData.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            }
            foreach ((string path, string text) in s_modelData) ImportText(path, text);
        }

        /// <summary>Put a text file (.json, .txt) into the project, as Unity imports it: a TextAsset.</summary>
        public static TextAsset ImportText(string path, string text)
        {
            for (int slash = path.IndexOf('/'); slash > 0; slash = path.IndexOf('/', slash + 1))
                Folders.Add(path.Substring(0, slash));
            var asset = new TextAsset(text) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            asset._assetPath = path;
            Assets[path] = asset;
            return asset;
        }

        // ---- The kit's own files (generated sounds and textures), imported as Unity would on opening the project ----

        sealed class KitFile { public string path; public bool audio, font; public float seconds; public int width, height; }
        static List<KitFile> s_kitFiles;

        /// <summary>The kit folder (the one holding Assets/_Project), found by walking up from the test binaries.</summary>
        public static string KitRoot
        {
            get
            {
                for (var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                    if (System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Assets", "_Project"))) return dir.FullName;
                return null;
            }
        }

        // Only Assets/_Project: run inside your project, the tests must not pick up your own models and textures.
        /// <summary>The pixel size from a PNG's or JPEG's header, as Unity reads it on import.</summary>
        static (int, int) ImageSize(string file)
        {
            byte[] b = System.IO.File.ReadAllBytes(file);
            if (b.Length > 24 && b[0] == 0x89 && b[1] == 0x50)
                return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
            for (int i = 2; i + 9 < b.Length;)
            {
                if (b[i] != 0xFF) { i++; continue; }
                int marker = b[i + 1];
                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                    return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                i += 2 + ((b[i + 2] << 8) | b[i + 3]);
            }
            return (0, 0);
        }

        static void ImportKitFiles()
        {
            if (s_kitFiles == null)
            {
                s_kitFiles = new List<KitFile>();
                string root = KitRoot;
                if (root != null)
                    foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "Assets", "_Project"), "*.*", System.IO.SearchOption.AllDirectories))
                    {
                        string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                        if (ext != ".wav" && ext != ".ogg" && ext != ".png" && ext != ".jpg" && ext != ".ttf") continue;
                        string path = System.IO.Path.GetRelativePath(root, file).Replace('\\', '/');
                        (int w, int h) size = ext == ".png" || ext == ".jpg" ? ImageSize(file) : (0, 0);
                        s_kitFiles.Add(new KitFile { path = path, audio = ext == ".wav" || ext == ".ogg", font = ext == ".ttf", seconds = ext == ".wav" ? WavSeconds(file) : ext == ".ogg" ? OggSeconds(file) : 0f, width = size.w, height = size.h });
                    }
                s_kitFiles.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            }
            foreach (KitFile file in s_kitFiles)
            {
                for (int slash = file.path.IndexOf('/'); slash > 0; slash = file.path.IndexOf('/', slash + 1))
                    Folders.Add(file.path.Substring(0, slash));
                string name = System.IO.Path.GetFileNameWithoutExtension(file.path);
                Object asset = file.audio ? FakeMedia.Clip(name, file.seconds) : file.font ? new Font { name = name } : new Texture2D(file.width, file.height) { name = name };
                asset._assetPath = file.path;
                Assets[file.path] = asset;
                if (file.font) continue; // a font has no importer settings the kit touches
                Importers[file.path] = file.audio
                    ? new UnityEditor.AudioImporter { m_Path = file.path }
                    : new UnityEditor.TextureImporter { m_Path = file.path };
            }
        }

        static UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset PipelineAsset(string path)
        {
            var asset = ScriptableObject.CreateInstance<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>();
            asset.name = System.IO.Path.GetFileNameWithoutExtension(path);
            asset._assetPath = path;
            Assets[path] = asset;
            return asset;
        }

        /// <summary>
        /// Length of a PCM WAV file in seconds, from its fmt and data chunks. A checkout made without Git LFS (as the
        /// GitHub check does, to save LFS bandwidth) has a small pointer file in place of each sound, holding only the
        /// real file's size: that is read as the format Tools/ContentGen/make_sfx.py writes (16-bit mono, 44.1 kHz,
        /// a 44-byte header), which gives the kit's own sounds their exact length.
        /// </summary>
        static float WavSeconds(string file)
        {
            long? pointerSize = LfsPointerSize(file);
            if (pointerSize.HasValue) return Math.Max(0f, (pointerSize.Value - 44) / (44100f * 2f));
            using var reader = new System.IO.BinaryReader(System.IO.File.OpenRead(file));
            if (new string(reader.ReadChars(4)) != "RIFF") throw new InvalidOperationException("Not a WAV file: " + file);
            reader.ReadInt32();
            if (new string(reader.ReadChars(4)) != "WAVE") throw new InvalidOperationException("Not a WAV file: " + file);
            int byteRate = 0;
            while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
            {
                string id = new string(reader.ReadChars(4));
                int size = reader.ReadInt32();
                long next = reader.BaseStream.Position + size + (size & 1);
                if (id == "fmt ") { reader.ReadInt16(); reader.ReadInt16(); reader.ReadInt32(); byteRate = reader.ReadInt32(); }
                else if (id == "data") return byteRate > 0 ? (float)size / byteRate : 0f;
                reader.BaseStream.Position = next;
            }
            throw new InvalidOperationException("WAV file without data: " + file);
        }

        /// <summary>The real file's size if this is a Git LFS pointer file (about 130 bytes of text), otherwise null.</summary>
        static long? LfsPointerSize(string file)
        {
            return LfsPointer(file);
        }

        /// <summary>Length of an Ogg Vorbis file: the sample count its last page carries, by the rate in its first. A pointer file doesn't say: a minute.</summary>
        static float OggSeconds(string file)
        {
            if (LfsPointer(file).HasValue) return 60f;
            byte[] b = System.IO.File.ReadAllBytes(file);
            int rate = BitConverter.ToInt32(b, 28 + 12);
            for (int i = b.Length - 14; i >= 0; i--)
                if (b[i] == 'O' && b[i + 1] == 'g' && b[i + 2] == 'g' && b[i + 3] == 'S') return BitConverter.ToInt64(b, i + 6) / (float)rate;
            throw new InvalidOperationException("Not an Ogg file: " + file);
        }

        static long? LfsPointer(string file)
        {
            if (new System.IO.FileInfo(file).Length > 1024) return null;
            string text = System.IO.File.ReadAllText(file);
            if (!text.StartsWith("version https://git-lfs.github.com/spec/", StringComparison.Ordinal)) return null;
            foreach (string line in text.Split('\n'))
                if (line.StartsWith("size ", StringComparison.Ordinal) && long.TryParse(line.Substring(5).Trim(), out long size)) return size;
            return null;
        }

        /// <summary>Put a model (an object tree built in edit mode) into the project, as if an FBX had been imported.</summary>
        public static GameObject ImportModel(string path, GameObject root, bool readable = false)
        {
            root.MarkAsset(true, path);
            Assets[path] = root;
            Importers[path] = new UnityEditor.ModelImporter { m_Path = path, isReadable = readable };
            return root;
        }

        /// <summary>Put a texture into the project, as if its file had been copied in and imported with Unity's defaults.</summary>
        public static Texture2D ImportTexture(string path)
        {
            var texture = new Texture2D { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            texture._assetPath = path;
            Assets[path] = texture;
            Importers[path] = new UnityEditor.TextureImporter { m_Path = path };
            return texture;
        }

        /// <summary>How often a texture was re-imported: a change to its import settings only takes effect then.</summary>
        public static int Reimports(string path)
            => Importers.TryGetValue(path, out UnityEditor.AssetImporter importer) && importer is UnityEditor.TextureImporter texture ? texture.m_Reimports : 0;
    }
}

namespace UnityEditor
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class MenuItem : Attribute
    {
        public MenuItem(string itemName) : this(itemName, false) { }
        public MenuItem(string itemName, bool isValidateFunction) : this(itemName, isValidateFunction, 1000) { }
        public MenuItem(string itemName, bool isValidateFunction, int priority) { menuItem = itemName; validate = isValidateFunction; this.priority = priority; }
        public string menuItem; public bool validate; public int priority;
    }

    public sealed class Selection
    {
        public static Object[] objects { get; set; } = new Object[0];
        public static GameObject[] gameObjects => objects.OfType<GameObject>().ToArray();
        public static GameObject activeGameObject { get => objects.OfType<GameObject>().FirstOrDefault(); set => objects = value != null ? new Object[] { value } : new Object[0]; }
        public static Object activeObject { get => objects.FirstOrDefault(); set => objects = value != null ? new[] { value } : new Object[0]; }
    }

    public partial class EditorGUIUtility { public static void PingObject(Object obj) { } }

    public enum ImportAssetOptions { Default = 0, ForceUpdate = 1 }

    public sealed partial class AssetDatabase
    {
        public static void Refresh() { }
        // Used only by the picture-sharing step, which needs Unity's real importer: nothing offline calls these.
        public static string[] GetAllAssetPaths() => new string[0];
        public static string[] GetDependencies(string[] pathNames, bool recursive) => pathNames;
        public static string[] FindAssets(string filter, string[] searchInFolders) => new string[0];
        public static string GUIDToAssetPath(string guid) => guid;
        public static void ImportAsset(string path, ImportAssetOptions options) { }
        public static bool IsValidFolder(string path) => FakeProject.Folders.Contains(path);

        public static string CreateFolder(string parentFolder, string newFolderName)
        {
            if (!FakeProject.Folders.Contains(parentFolder)) throw new InvalidOperationException("Parent folder does not exist: " + parentFolder);
            FakeProject.Folders.Add(parentFolder + "/" + newFolderName);
            return Guid.NewGuid().ToString("N");
        }

        static void RequireFolder(string path)
        {
            string folder = path.Substring(0, path.LastIndexOf('/'));
            if (!FakeProject.Folders.Contains(folder)) throw new InvalidOperationException("Folder does not exist: " + folder + " (creating " + path + ")");
        }

        public static void CreateAsset(Object asset, string path)
        {
            RequireFolder(path);
            if (FakeProject.Assets.ContainsKey(path)) throw new InvalidOperationException("An asset already exists at " + path);
            asset._assetPath = path;
            FakeProject.Assets[path] = asset;
        }

        internal static void StorePrefab(GameObject root, string path)
        {
            RequireFolder(path);
            root.MarkAsset(true, path);
            FakeProject.Assets[path] = root;
        }

        public static void SaveAssets() { }

        public static bool DeleteAsset(string path) => FakeProject.Assets.Remove(path);
        public static void ImportAsset(string path) { }

        /// <summary>Stores an object inside an existing asset's file (how a Volume Profile keeps its overrides).</summary>
        public static void AddObjectToAsset(Object objectToAdd, Object assetObject)
        {
            if (objectToAdd == null || assetObject == null) throw new ArgumentNullException();
            string path = GetAssetPath(assetObject);
            if (string.IsNullOrEmpty(path)) throw new UnityException("Add asset to object failed: the target is not an asset (" + assetObject.name + ")");
            if (!string.IsNullOrEmpty(objectToAdd._assetPath)) throw new UnityException("Add asset to object failed: " + objectToAdd.name + " is already an asset");
            objectToAdd._assetPath = path;
            if (!FakeProject.SubAssets.TryGetValue(path, out List<Object> list)) FakeProject.SubAssets[path] = list = new List<Object>();
            list.Add(objectToAdd);
        }

        public static T LoadAssetAtPath<T>(string assetPath) where T : Object
        {
            if (!FakeProject.Assets.TryGetValue(assetPath, out Object asset) || asset == null) return null;
            if (asset is T typed) return typed;
            if (typeof(T) == typeof(Sprite) && FakeProject.SubAssets.TryGetValue(assetPath, out List<Object> subs))
                foreach (Object sub in subs) if (sub is T sprite) return sprite;
            if (asset is GameObject go && typeof(Component).IsAssignableFrom(typeof(T))) return go.GetComponent<T>();
            return null;
        }

        public static Object[] LoadAllAssetsAtPath(string assetPath)
            => assetPath == "ProjectSettings/TagManager.asset" ? new[] { Sim.TagManager }
             : assetPath == "ProjectSettings/DynamicsManager.asset" ? new[] { Sim.DynamicsManager }
             : FakeProject.Assets.TryGetValue(assetPath, out Object asset)
                ? new[] { asset }.Concat(FakeProject.SubAssets.TryGetValue(assetPath, out List<Object> subs) ? subs : new List<Object>()).ToArray()
                : new Object[0];

        public static string GetAssetPath(Object assetObject) => assetObject != null ? assetObject._assetPath ?? "" : "";

        public static string GenerateUniqueAssetPath(string path)
        {
            if (!FakeProject.Assets.ContainsKey(path)) return path;
            int dot = path.LastIndexOf('.');
            for (int i = 1; ; i++)
            {
                string candidate = path.Substring(0, dot) + " " + i + path.Substring(dot);
                if (!FakeProject.Assets.ContainsKey(candidate)) return candidate;
            }
        }

        public static T GetBuiltinExtraResource<T>(string path) where T : Object
            => typeof(T) == typeof(Sprite) ? (T)(Object)new Sprite { name = path } : null;
    }

    /// <summary>Only so that kit code with an import hook compiles; the fake project never calls it.</summary>
    public class AssetPostprocessor
    {
        public string assetPath { get; set; }
        public AssetImportContext context { get; set; }
        public virtual uint GetVersion() => 0;
    }
    public class AssetImportContext { public void DependsOnSourceAsset(string path) { } }

    public partial class AssetImporter : Object
    {
        internal string m_Path;
        public string assetPath => m_Path;
        public static AssetImporter GetAtPath(string path) => FakeProject.Importers.TryGetValue(path, out AssetImporter importer) ? importer : null;
        public void SaveAndReimport()
        {
            if (this is AudioImporter audio && FakeProject.Assets.TryGetValue(m_Path, out Object sound) && sound is AudioClip clip)
            {
                clip.m_Preload = audio.defaultSampleSettings.preloadAudioData;
                clip.m_Background = audio.loadInBackground;
            }
            if (this is TextureImporter texture)
            {
                texture.m_Reimports++;
                // A texture imported as a Sprite gains a Sprite (the texture stays the main asset), as in Unity.
                if (texture.textureType == TextureImporterType.Sprite && texture.spriteImportMode != SpriteImportMode.None
                    && FakeProject.Assets.TryGetValue(m_Path, out Object main) && main is Texture2D tex)
                {
                    var sprite = new Sprite { name = tex.name, texture = tex, border = texture.spriteBorder, pixelsPerUnit = texture.spritePixelsPerUnit };
                    sprite._assetPath = m_Path;
                    FakeProject.SubAssets[m_Path] = new List<Object> { sprite };
                }
            }
            // Re-importing replaces the asset object: anyone holding the old reference must load it again.
            if (FakeProject.Assets.TryGetValue(m_Path, out Object asset) && asset is GameObject go && this is ModelImporter model)
                foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh != null) filter.sharedMesh.isReadable = model.isReadable;
        }
    }
    public partial class ModelImporter : AssetImporter { public bool isReadable { get; set; } public bool generateSecondaryUV { get; set; } }
    public struct AudioImporterSampleSettings
    {
        public UnityEngine.AudioClipLoadType loadType;
        public UnityEngine.AudioCompressionFormat compressionFormat;
        public float quality;
        public bool preloadAudioData;
    }
    public sealed partial class AudioImporter : AssetImporter
    {
        public bool loadInBackground { get; set; }
        // Unity's defaults for a freshly imported clip: PCM, decompressed on load.
        public AudioImporterSampleSettings defaultSampleSettings { get; set; } = new AudioImporterSampleSettings { loadType = UnityEngine.AudioClipLoadType.DecompressOnLoad, compressionFormat = UnityEngine.AudioCompressionFormat.PCM, quality = 1f, preloadAudioData = true };
    }
    public enum SpriteImportMode { None = 0, Single = 1, Multiple = 2, Polygon = 3 }
    public enum TextureImporterType { Default = 0, NormalMap = 1, GUI = 2, Cookie = 4, Lightmap = 6, Cursor = 7, Sprite = 8, SingleChannel = 10, Shadowmask = 11, DirectionalLightmap = 12 }
    /// <summary>Import settings of a texture, with Unity's defaults for a PNG.</summary>
    public sealed partial class TextureImporter : AssetImporter
    {
        public int maxTextureSize { get; set; } = 2048;
        public TextureImporterType textureType { get; set; }
        public bool alphaIsTransparency { get; set; }
        public TextureWrapMode wrapMode { get; set; } = TextureWrapMode.Repeat;
        public bool mipmapEnabled { get; set; } = true;
        public bool mipMapsPreserveCoverage { get; set; }
        public float alphaTestReferenceValue { get; set; } = 0.5f;
        public bool sRGBTexture { get; set; } = true;
        public int anisoLevel { get; set; } = 1;
        public SpriteImportMode spriteImportMode { get; set; }
        public Vector4 spriteBorder { get; set; }
        public float spritePixelsPerUnit { get; set; } = 100f;
        internal int m_Reimports;
        readonly Dictionary<string, TextureImporterPlatformSettings> m_Platforms = new Dictionary<string, TextureImporterPlatformSettings>();

        /// <summary>A platform's settings: a copy, not overridden (and the default 2048 maximum) until set.</summary>
        public TextureImporterPlatformSettings GetPlatformTextureSettings(string platform)
        {
            if (m_Platforms.TryGetValue(platform, out TextureImporterPlatformSettings set)) return set.Copy();
            return new TextureImporterPlatformSettings { name = platform };
        }

        public void SetPlatformTextureSettings(TextureImporterPlatformSettings platformSettings)
        {
            if (platformSettings == null || string.IsNullOrEmpty(platformSettings.name)) throw new ArgumentException("The platform settings need a platform name.");
            m_Platforms[platformSettings.name] = platformSettings.Copy();
        }
    }

    /// <summary>One platform's texture import settings (Unity's names: "iPhone", "Android", "Standalone").</summary>
    public sealed class TextureImporterPlatformSettings
    {
        public string name { get; set; } = "DefaultTexturePlatform";
        public bool overridden { get; set; }
        public int maxTextureSize { get; set; } = 2048;
        internal TextureImporterPlatformSettings Copy() => new TextureImporterPlatformSettings { name = name, overridden = overridden, maxTextureSize = maxTextureSize };
    }

    public enum PrefabUnpackMode { OutermostRoot = 0, Completely = 1 }
    public enum InteractionMode { AutomatedAction = 0, UserAction = 1 }

    public sealed partial class PrefabUtility
    {
        public static Object InstantiatePrefab(Object assetComponentOrGameObject)
        {
            if (!(assetComponentOrGameObject is GameObject asset) || !asset._isAsset || asset.transform.parent != null) return null;
            GameObject instance = Object.Instantiate(asset);
            instance.name = asset.name;
            instance._prefabInstance = true;
            return instance;
        }

        public static bool IsOutermostPrefabInstanceRoot(GameObject gameObject) => gameObject != null && gameObject._prefabInstance;

        public static bool IsPartOfPrefabInstance(Object componentOrGameObject)
        {
            GameObject go = componentOrGameObject as GameObject ?? (componentOrGameObject as Component)?.gameObject;
            for (Transform t = go != null ? go.transform : null; t != null; t = t.parent)
                if (t.gameObject._prefabInstance) return true;
            return false;
        }

        public static void UnpackPrefabInstance(GameObject instanceRoot, PrefabUnpackMode unpackMode, InteractionMode action)
        {
            if (!instanceRoot._prefabInstance) throw new ArgumentException("UnpackPrefabInstance must be called with a prefab instance root.");
            instanceRoot._prefabInstance = false;
        }

        /// <summary>Marks changes made by a script to part of a prefab instance as overrides, so the scene keeps them.</summary>
        public static void RecordPrefabInstancePropertyModifications(Object targetObject)
        {
            if (targetObject == null) throw new ArgumentNullException(nameof(targetObject));
            FakeProject.RecordedModifications.Add(targetObject);
        }

        public static GameObject SaveAsPrefabAsset(GameObject instanceRoot, string assetPath)
        {
            if (instanceRoot == null) throw new ArgumentNullException(nameof(instanceRoot));
            if (!assetPath.EndsWith(".prefab")) throw new ArgumentException("Path must end with .prefab: " + assetPath);
            GameObject prefab = Object.Instantiate(instanceRoot);
            prefab.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            prefab.transform.SetParentRaw(null);
            FakeProject.Assets.Remove(assetPath);
            AssetDatabase.StorePrefab(prefab, assetPath);
            return prefab;
        }
    }

    public partial class EditorUtility
    {
        public static void RevealInFinder(string path) { }
        public static bool DisplayDialog(string title, string message, string ok) { FakeProject.Dialogs.Add(message); return true; }
        public static bool DisplayDialog(string title, string message, string ok, string cancel) { FakeProject.Dialogs.Add(message); return FakeProject.DialogAnswer; }
        public static void DisplayProgressBar(string title, string info, float progress) => FakeProject.ProgressBarOpen = true;
        public static void ClearProgressBar() => FakeProject.ProgressBarOpen = false;
        public static void SetDirty(Object target) { }
    }

    public partial class SerializedObject
    {
        readonly Object _target;
        public SerializedObject(Object obj) { _target = obj; }
        public SerializedProperty FindProperty(string propertyPath)
        {
            if (ReferenceEquals(_target, Sim.TagManager))
                return propertyPath == "layers" ? new SerializedProperty { m_Layers = true, m_Index = -1 } : null;
            // Any other object: its serialized fields ([SerializeField] or public), found by name as Unity does.
            for (Type type = _target.GetType(); type != null; type = type.BaseType)
            {
                System.Reflection.FieldInfo field = type.GetField(propertyPath,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
                if (field != null && (field.IsPublic || field.GetCustomAttributes(typeof(SerializeField), false).Length > 0))
                    return new SerializedProperty { m_Target = _target, m_Field = field, m_Owner = this };
            }
            return null;
        }
        internal readonly List<Action> m_Pending = new List<Action>();
        /// <summary>Writes the changed values back to the object, as Unity does.</summary>
        public bool ApplyModifiedProperties()
        {
            bool changed = m_Pending.Count > 0;
            foreach (Action write in m_Pending) write();
            m_Pending.Clear();
            return changed;
        }
    }

    public partial class SerializedProperty
    {
        internal bool m_Layers; internal int m_Index;
        internal Object m_Target; internal System.Reflection.FieldInfo m_Field; internal SerializedObject m_Owner;
        object m_Edited; bool m_HasEdit;
        object Read() => m_HasEdit ? m_Edited : m_Field.GetValue(m_Target);
        void Write(object value)
        {
            m_Edited = value; m_HasEdit = true;
            Object target = m_Target; System.Reflection.FieldInfo field = m_Field;
            m_Owner.m_Pending.Add(() => field.SetValue(target, value)); // nothing changes until ApplyModifiedProperties
        }
        public bool boolValue { get => (bool)Read(); set => Write(value); }
        public int intValue
        {
            get => Convert.ToInt32(Read());
            set => Write(m_Field != null && m_Field.FieldType.IsEnum ? Enum.ToObject(m_Field.FieldType, value) : value);
        }
        public float floatValue { get => (float)Read(); set => Write(value); }
        public int arraySize { get => m_Layers && m_Index < 0 ? 32 : 0; set { } }
        public string stringValue
        {
            get => m_Layers && m_Index >= 0 ? Sim.Layers[m_Index] ?? "" : "";
            set { if (m_Layers && m_Index >= 0) Sim.Layers[m_Index] = value; }
        }
        public SerializedProperty GetArrayElementAtIndex(int index) => new SerializedProperty { m_Layers = m_Layers, m_Index = index };
    }

    public sealed partial class PlayerSettings : Object { public static bool bakeCollisionMeshes { get; set; } }

    public partial class EditorBuildSettingsScene
    {
        public EditorBuildSettingsScene(string path, bool enabled) { this.path = path; this.enabled = enabled; }
        public string path { get; set; }
        public bool enabled { get; set; }
    }
    public partial class EditorBuildSettings : Object { public static EditorBuildSettingsScene[] scenes { get; set; } = new EditorBuildSettingsScene[0]; }
}

namespace UnityEditor.SceneManagement
{
    using UnityEngine.SceneManagement;

    public enum NewSceneSetup { EmptyScene = 0, DefaultGameObjects = 1 }
    public enum NewSceneMode { Single = 0, Additive = 1 }
    public enum OpenSceneMode { Single = 0, Additive = 1, AdditiveWithoutLoading = 2 }

    public sealed partial class EditorSceneManager
    {
        public static bool SaveCurrentModifiedScenesIfUserWantsTo() => true;
        public static Scene NewScene(NewSceneSetup setup, NewSceneMode mode) { Sim.NewScene(); UnityEditor.Lightmapping.s_settings = null; return new Scene(); }
        /// <summary>The fake project keeps no scene files: opening one leaves what the test built.</summary>
        public static Scene OpenScene(string scenePath, OpenSceneMode mode) => new Scene();
        public static bool MarkSceneDirty(Scene scene) => true;
        public static bool SaveScene(Scene scene, string dstScenePath) { FakeProject.SavedScenes.Add(dstScenePath); return true; }
    }
}

namespace UnityEditor
{
    /// <summary>Unity runs a class's static constructor when the editor loads (and after every script reload).</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class InitializeOnLoadAttribute : Attribute { }
    public class InitializeOnLoadMethodAttribute : Attribute { }

    public sealed class Menu { public static void SetChecked(string menuPath, bool isChecked) { } }

    public sealed partial class EditorApplication
    {
        public delegate void CallbackFunction();
        /// <summary>Called once, on the editor's next update (after the current import or reload has finished).</summary>
        public static CallbackFunction delayCall;
        public static double timeSinceStartup => Sim.UnscaledNow;
        public static bool isCompiling => FakeProject.Compiling;
        public static bool isUpdating => FakeProject.Updating;
        public static bool isPlayingOrWillChangePlaymode => Sim.PlayMode;
        /// <summary>Called on every editor update.</summary>
        public static CallbackFunction update;
    }

    public sealed partial class EditorPrefs
    {
        public static string GetString(string key, string defaultValue) => FakeProject.Prefs.TryGetValue(key, out string value) ? value : defaultValue;
        public static string GetString(string key) => GetString(key, "");
        public static void SetString(string key, string value) => FakeProject.Prefs[key] = value;
        public static bool GetBool(string key, bool defaultValue) => FakeProject.Prefs.TryGetValue(key, out string value) ? value == "True" : defaultValue;
        public static void SetBool(string key, bool value) => FakeProject.Prefs[key] = value.ToString();
    }

    public abstract partial class ShaderGUI { }

    /// <summary>
    /// URP's material Inspector base (assembly Unity.RenderPipelines.Universal.Editor). The real SetMaterialKeywords turns
    /// _Surface/_Blend into blend states, a render queue and keywords; this stand-in records the call and does the gist.
    /// </summary>
    public abstract partial class BaseShaderGUI : ShaderGUI
    {
        public static void SetMaterialKeywords(Material material, Action<Material> shadingModelFunc = null, Action<Material> shaderFunc = null)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            FakeProject.KeywordSetups.Add(material);
            bool transparent = material.GetFloat("_Surface") == 1f;
            SetKeyword(material, "_SURFACE_TYPE_TRANSPARENT", transparent);
            if (transparent)
            {
                material.renderQueue = 3000;
                float blend = material.GetFloat("_Blend");   // 0 Alpha, 1 Premultiply, 2 Additive, 3 Multiply
                bool preserveSpecular = material.HasProperty("_BlendModePreserveSpecular") && material.GetFloat("_BlendModePreserveSpecular") > 0f
                                        && blend != 1f && blend != 3f;
                SetKeyword(material, "_ALPHAPREMULTIPLY_ON", preserveSpecular);
                SetKeyword(material, "_ALPHAMODULATE_ON", blend == 3f);
                material.SetFloat("_ZWrite", 0f);
            }
            else
            {
                material.renderQueue = material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") >= 0.5f ? 2450 : 2000;
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 1f);
            }
            if (material.HasProperty("_EmissionColor")) MaterialEditor.FixupEmissiveFlag(material);
            SetKeyword(material, "_EMISSION", (material.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive) != 0);
            if (material.HasProperty("_BumpMap")) SetKeyword(material, "_NORMALMAP", material.GetTexture("_BumpMap") != null);
            shadingModelFunc?.Invoke(material);
            shaderFunc?.Invoke(material);
        }

        internal static void SetKeyword(Material material, string keyword, bool on)
        {
            if (on) material.EnableKeyword(keyword); else material.DisableKeyword(keyword);
        }
    }

    public partial class MaterialEditor
    {
        public static void FixupEmissiveFlag(Material mat)
        {
            if (mat == null) throw new ArgumentNullException("mat");
            mat.globalIlluminationFlags = FixupEmissiveFlag(mat.GetColor("_EmissionColor"), mat.globalIlluminationFlags);
        }

        public static MaterialGlobalIlluminationFlags FixupEmissiveFlag(Color col, MaterialGlobalIlluminationFlags flags)
        {
            if ((flags & MaterialGlobalIlluminationFlags.BakedEmissive) != 0 && col.maxColorComponent == 0.0f)
                flags |= MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            else if (flags != MaterialGlobalIlluminationFlags.EmissiveIsBlack)
                flags &= MaterialGlobalIlluminationFlags.AnyEmissive;
            return flags;
        }
    }

    public enum StaticEditorFlags
    {
        ContributeGI = 1, OccluderStatic = 2, OccludeeStatic = 16, BatchingStatic = 4, ReflectionProbeStatic = 64,
    }

    public sealed partial class GameObjectUtility
    {
        public static StaticEditorFlags GetStaticEditorFlags(GameObject go) => (StaticEditorFlags)go._staticEditorFlags;
        public static void SetStaticEditorFlags(GameObject go, StaticEditorFlags flags) => go._staticEditorFlags = (int)flags;
    }

    /// <summary>Shader compilation state. The stand-in compiles nothing; it remembers the async switch so tests can see it restored.</summary>
    public static class ShaderUtil
    {
        public static bool allowAsyncCompilation { get; set; } = true;
        public static bool anythingCompiling => false;
    }

    /// <summary>Baking. The stand-in bakes nothing; it keeps the scene's settings asset and records probe bakes.</summary>
    public static partial class Lightmapping
    {
        internal static LightingSettings s_settings;

        public static bool TryGetLightingSettings(out LightingSettings settings) { settings = s_settings; return settings != null; }

        public static LightingSettings lightingSettings
        {
            get => s_settings ?? throw new Exception("Lightmapping.lightingSettings is null. Please assign it to an existing asset or a new instance. ");
            set => s_settings = value;
        }

        /// <summary>Raised when a bake started with BakeAsync or Bake finishes (not when it is cancelled or fails).</summary>
        public static event Action bakeCompleted;
        public static bool isRunning { get; internal set; }
        /// <summary>Stand-in: starts a bake that runs until a test calls FakeProject.FinishBake. False when one is running.</summary>
        public static bool Bake() => true;
        public static bool BakeAsync()
        {
            if (isRunning) return false;
            isRunning = true;
            FakeProject.BakesStarted++;
            return true;
        }
        public static void Cancel() => isRunning = false;
        internal static void Finish(bool success)
        {
            isRunning = false;
            if (!success) return;
            UnityEngine.LightmapSettings.lightmaps = new[] { new UnityEngine.LightmapData() };
            bakeCompleted?.Invoke();
        }
        internal static void ResetStatics() { isRunning = false; bakeCompleted = null; UnityEngine.LightmapSettings.lightmaps = new UnityEngine.LightmapData[0]; }

        /// <summary>Renders a probe's cubemap and saves it (HDR: .exr), as the probe's Bake button does. Static objects only,
        /// unless the probe renders dynamic objects.</summary>
        public static bool BakeReflectionProbe(ReflectionProbe probe, string path)
        {
            if (probe == null) throw new ArgumentNullException(nameof(probe));
            string folder = path.Substring(0, path.LastIndexOf('/'));
            if (!FakeProject.Folders.Contains(folder)) return false;
            FakeProject.ProbeBakes.Add((probe, path));
            if (!(FakeProject.Assets.TryGetValue(path, out Object existing) && existing is Cubemap cubemap))
            {
                cubemap = new Cubemap { name = System.IO.Path.GetFileNameWithoutExtension(path) };
                cubemap._assetPath = path;
                FakeProject.Assets[path] = cubemap;
                FakeProject.Importers[path] = new TextureImporter { m_Path = path };
            }
            if (probe.mode == UnityEngine.Rendering.ReflectionProbeMode.Custom) probe.customBakedTexture = cubemap;
            return true;
        }
    }

    public static class Unwrapping
    {
        /// <summary>Lightmap UVs (UV2): every triangle gets its own space in 0..1 without overlaps.</summary>
        public static bool GenerateSecondaryUVSet(Mesh src)
        {
            if (src == null) throw new ArgumentNullException(nameof(src));
            Vector3[] vertices = src.vertices;
            var uv2 = new Vector2[vertices.Length];
            for (int i = 0; i < uv2.Length; i++) uv2[i] = new Vector2((i + 0.5f) / uv2.Length, 0.5f);
            src.uv2 = uv2;
            FakeProject.Unwrapped.Add(src);
            return true;
        }
    }
}

namespace UnityEditor.Rendering.Universal.ShaderGUI
{
    public static class ParticleGUI
    {
        public static void SetMaterialKeywords(Material material) { if (material == null) throw new ArgumentNullException(nameof(material)); }
    }

    public static class SimpleLitGUI
    {
        public static void SetMaterialKeywords(Material material) { if (material == null) throw new ArgumentNullException(nameof(material)); }
    }

    /// <summary>URP Lit's own keywords, as in URP 17.3's LitGUI.SetMaterialKeywords.</summary>
    public static class LitGUI
    {
        public static void SetMaterialKeywords(Material material)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            UnityEditor.BaseShaderGUI.SetKeyword(material, "_METALLICSPECGLOSSMAP", material.GetTexture("_MetallicGlossMap") != null);
            if (material.HasProperty("_SpecularHighlights"))
                UnityEditor.BaseShaderGUI.SetKeyword(material, "_SPECULARHIGHLIGHTS_OFF", material.GetFloat("_SpecularHighlights") == 0f);
            if (material.HasProperty("_EnvironmentReflections"))
                UnityEditor.BaseShaderGUI.SetKeyword(material, "_ENVIRONMENTREFLECTIONS_OFF", material.GetFloat("_EnvironmentReflections") == 0f);
            if (material.HasProperty("_OcclusionMap"))
                UnityEditor.BaseShaderGUI.SetKeyword(material, "_OCCLUSIONMAP", material.GetTexture("_OcclusionMap") != null);
            if (material.HasProperty("_SmoothnessTextureChannel"))
                UnityEditor.BaseShaderGUI.SetKeyword(material, "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A",
                    material.GetFloat("_SmoothnessTextureChannel") == 1f && material.GetFloat("_Surface") == 0f);
        }
    }
}
