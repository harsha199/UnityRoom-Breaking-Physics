using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Every item folder has its own copy of pictures such as the oak wood. Models are pointed at one copy when they are
    /// imported; Unity only packs pictures that are used, so the other copies stay out of the app. New items are covered too.
    /// </summary>
    public sealed class SharedTextures : AssetPostprocessor
    {
        const string Root = "Assets/Models";
        // Where identical pictures are looked for: the models' own, and those the rooms refer to directly.
        static readonly string[] Folders = { Root, "Assets/_Project/Art", "Assets/_Project/Rooms/Wooden/Textures" };
        static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".tga", ".exr", ".tif" };
        static Dictionary<string, string> map;

        public override uint GetVersion() => 2;

        static Dictionary<string, string> Current
        {
            get
            {
                if (map != null) return map;
                var files = Folders.Where(Directory.Exists)
                    .SelectMany(folder => Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Select(f => f.Replace('\\', '/'));
                return map = SharedTexturePlan.Map(files, f => new FileInfo(f).Length, Hash);
            }
        }

        static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return System.BitConverter.ToString(sha.ComputeHash(stream));
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Concat(deleted).Concat(moved).Any(p => Extensions.Contains(Path.GetExtension(p).ToLowerInvariant())))
                map = null;
        }

        void OnPostprocessModel(GameObject model)
        {
            if (!assetPath.StartsWith(Root + "/")) return;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                foreach (string property in material.GetTexturePropertyNames())
                {
                    Texture texture = material.GetTexture(property);
                    if (texture == null || !Current.TryGetValue(AssetDatabase.GetAssetPath(texture), out string kept)) continue;
                    var shared = AssetDatabase.LoadAssetAtPath<Texture2D>(kept);
                    if (shared == null) continue;
                    context.DependsOnSourceAsset(kept);
                    material.SetTexture(property, shared);
                }
            }
        }

        /// <summary>Gives each kept copy the best settings of its group, then re-imports the models.</summary>
        [MenuItem("Rage Room/Size/Share Identical Pictures")]
        public static void Unify()
        {
            map = null;
            foreach (var group in Current.GroupBy(p => p.Value, p => p.Key))
            {
                var kept = AssetImporter.GetAtPath(group.Key) as TextureImporter;
                if (kept == null) continue;
                TextureImporter[] all = group.Select(AssetImporter.GetAtPath).OfType<TextureImporter>().Append(kept).ToArray();
                TextureImporterPlatformSettings phone = kept.GetPlatformTextureSettings(ItemBuilder.PhonePlatform);
                int largest = SharedTexturePlan.Largest(all.Select(PhoneSize));
                bool normal = all.Any(i => i.textureType == TextureImporterType.NormalMap);
                bool resize = largest > PhoneSize(kept), mark = normal && kept.textureType != TextureImporterType.NormalMap;
                if (!resize && !mark) continue;
                if (resize)
                {
                    phone.overridden = true;
                    phone.maxTextureSize = largest;
                    kept.SetPlatformTextureSettings(phone);
                }
                if (mark) kept.textureType = TextureImporterType.NormalMap;
                kept.SaveAndReimport();
            }
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Root }))
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
            AssetDatabase.SaveAssets();
        }

        static int PhoneSize(TextureImporter importer)
        {
            TextureImporterPlatformSettings phone = importer.GetPlatformTextureSettings(ItemBuilder.PhonePlatform);
            return phone.overridden ? phone.maxTextureSize : importer.maxTextureSize;
        }

        /// <summary>Lists identical pictures that the scenes and Resources folders still pull into the app.</summary>
        public static void Report()
        {
            var roots = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                .Concat(AssetDatabase.GetAllAssetPaths().Where(p => p.Contains("/Resources/") && !p.Contains("/Editor/") && File.Exists(p)))
                .ToArray();
            string[] used = AssetDatabase.GetDependencies(roots, true)
                .Where(p => p.StartsWith("Assets/") && Extensions.Contains(Path.GetExtension(p).ToLowerInvariant())).ToArray();
            long Bytes(string path) => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(AssetDatabase.LoadAssetAtPath<Texture>(path));
            var extra = SharedTexturePlan.Map(used, p => new FileInfo(p).Length, Hash);
            Debug.Log($"[Size report] scenes {roots.Length}, pictures used {used.Length}, {used.Sum(Bytes) / 1000000} MB; " +
                      $"repeated copies {extra.Count}, {extra.Keys.Sum(Bytes) / 1000000} MB");
            foreach (var pair in extra.OrderByDescending(p => Bytes(p.Key)).Take(15))
                Debug.Log($"[Size report] repeat {pair.Key} = {pair.Value}");
        }
    }
}
