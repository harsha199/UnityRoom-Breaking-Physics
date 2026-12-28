using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>Builds Assets/_Project/Data/UiTheme.asset from the menu art in Art/UI: sprite import settings (9-slice borders), fonts, icons.</summary>
    public static class UiThemeBuilder
    {
        public const string ArtFolder = RageRoomSetup.Root + "/Art/UI";
        public const string FontFolder = ArtFolder + "/Fonts";
        public const string Path = RageRoomSetup.Root + "/Data/UiTheme.asset";

        /// <summary>The nine-slice art: file, border in pixels (the same on every side).</summary>
        static readonly (string file, float border)[] Sliced =
        {
            ("ui_panel", 24f), ("ui_card", 20f), ("ui_button", 16f), ("ui_button_primary", 16f),
            ("ui_glow", 40f), ("ui_focus", 24f), ("ui_bar_track", 8f), ("ui_bar_fill", 8f),
        };
        /// <summary>The icon set (Art/UI/icon_&lt;name&gt;.png, made by Tools/ContentGen/ui/make_ui_art.py).</summary>
        public static readonly string[] IconNames =
        {
            "back", "bill", "close", "controls", "credits", "cut", "feel", "game", "gear", "graphics", "hand", "home",
            "lock", "pause", "quit", "reset", "skin", "smash", "speaker", "spray", "throw", "tutorial", "weapons", "world",
        };
        static readonly string[] Plain = { "ui_noise", "ui_tick" };

        /// <summary>Makes (or refreshes) the theme asset; the colours and timings a person edited in it are kept.</summary>
        public static UiTheme Ensure() => Ensure(out _);

        public static UiTheme Ensure(out bool changed)
        {
            changed = false;
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(Path);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<UiTheme>();
                AssetDatabase.CreateAsset(theme, Path);
                changed = true;
            }
            foreach ((string file, float border) in Sliced) ImportSprite(ArtFolder + "/" + file + ".png", border);
            foreach (string file in Plain) ImportSprite(ArtFolder + "/" + file + ".png", 0f);

            changed |= Set(ref theme.panelSprite, Load("ui_panel"));
            changed |= Set(ref theme.cardSprite, Load("ui_card"));
            changed |= Set(ref theme.buttonSprite, Load("ui_button"));
            changed |= Set(ref theme.buttonPrimarySprite, Load("ui_button_primary"));
            changed |= Set(ref theme.glowSprite, Load("ui_glow"));
            changed |= Set(ref theme.focusSprite, Load("ui_focus"));
            changed |= Set(ref theme.barTrackSprite, Load("ui_bar_track"));
            changed |= Set(ref theme.barFillSprite, Load("ui_bar_fill"));
            changed |= Set(ref theme.noiseSprite, Load("ui_noise"));
            changed |= Set(ref theme.tickSprite, Load("ui_tick"));

            var icons = new List<Sprite>();
            foreach (string name in IconNames)
            {
                string path = ArtFolder + "/icon_" + name + ".png";
                ImportSprite(path, 0f);
                Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (s != null) icons.Add(s);
            }
            icons.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (!SameList(theme.icons, icons)) { theme.icons = icons.ToArray(); changed = true; }

            changed |= Set(ref theme.display, AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "/Rajdhani-Bold.ttf"));
            changed |= Set(ref theme.body, AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "/Barlow-Regular.ttf"));

            if (changed) EditorUtility.SetDirty(theme);
            return theme;
        }

        /// <summary>A picture from Art/UI as a plain sprite (the home screen's room still), imported if it is not yet.</summary>
        public static Sprite Picture(string file)
        {
            ImportSprite(ArtFolder + "/" + file + ".png", 0f);
            return Load(file);
        }

        static Sprite Load(string file) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + "/" + file + ".png");

        static bool Set<T>(ref T field, T value) where T : Object
        {
            if (field == value || value == null) return false;
            field = value;
            return true;
        }

        static bool SameList(Sprite[] a, List<Sprite> b)
        {
            if (a == null || a.Length != b.Count) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static void ImportSprite(string path, float border)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return;
            var slice = new Vector4(border, border, border, border);
            if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single
                && importer.spriteBorder == slice && AssetDatabase.LoadAssetAtPath<Sprite>(path) != null) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = slice;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }
}
