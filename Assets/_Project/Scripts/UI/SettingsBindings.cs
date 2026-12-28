using System;
using UnityEngine;

namespace RageRoom
{
    public enum SettingsTab { Graphics, Sound, Controls, Game, Feel }
    public enum RowKind { Toggle, Slider, Choice, Action }

    /// <summary>One row of the settings screen: what it is called, how it reads and writes its setting.</summary>
    public sealed class RowSpec
    {
        public string id, label;
        public RowKind kind;
        public float min, max, step;
        public string[] options;
        /// <summary>Every text the value can show, for the layout checks (null: worked out from the kind).</summary>
        public string[] allValues;
        public Func<float> get;
        public Action<float> set;
        public Func<float, string> format;
        public Func<bool> enabled;
        public Action action;
        /// <summary>What an action row's button says ("Restore", "Replay").</summary>
        public string actionText = "Restore";
    }

    /// <summary>
    /// The settings screen's content as data: every control writes <see cref="GameSettings"/> or <see cref="FeelSettings"/>
    /// at once, and the graphics ones apply the change to the running game. The screen only draws these.
    /// </summary>
    public static class SettingsBindings
    {
        public static readonly string[] TabNames = { "Graphics", "Sound", "Controls", "Game", "Feel" };
        static readonly string[] LevelNames = { "Low", "Medium", "High", "Ultra" };
        static readonly string[] SkinNames = { "Light", "Medium", "Dark" };
        static readonly int[] Caps = { 30, 60, 120 };

        static string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";
        static string Stops(float v) => (v > 0.04f ? "+" : "") + v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        static string Times(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x";

        static RowSpec Toggle(string id, string label, Func<bool> get, Action<bool> set) => new RowSpec
        {
            id = id, label = label, kind = RowKind.Toggle, min = 0f, max = 1f, step = 1f,
            get = () => get() ? 1f : 0f, set = v => set(v > 0.5f), format = v => v > 0.5f ? "On" : "Off",
            allValues = new[] { "On", "Off" },
        };

        static RowSpec Slider(string id, string label, float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> format) => new RowSpec
        {
            id = id, label = label, kind = RowKind.Slider, min = min, max = max, step = step, get = get, set = set, format = format,
        };

        static RowSpec Choice(string id, string label, string[] options, Func<int> get, Action<int> set) => new RowSpec
        {
            id = id, label = label, kind = RowKind.Choice, min = 0f, max = options.Length - 1, step = 1f, options = options,
            get = () => get(), set = v => set(Mathf.Clamp(Mathf.RoundToInt(v), 0, options.Length - 1)), format = v => options[Mathf.Clamp(Mathf.RoundToInt(v), 0, options.Length - 1)],
        };

        /// <summary>The level Auto chooses on this device.</summary>
        public static GraphicsLevel AutoPick() => AutoLevel.Pick(SystemInfo.systemMemorySize, SystemInfo.graphicsMemorySize, SystemInfo.processorCount, AutoLevel.DeviceClass());

        public static void ApplyGraphics() => GraphicsApplier.Apply(GameSettings.Level, GameSettings.FrameCap);

        static RowSpec[] Graphics() => new[]
        {
            new RowSpec
            {
                id = "auto", label = "Quality mode", kind = RowKind.Toggle, min = 0f, max = 1f, step = 1f,
                get = () => GameSettings.AutoLevel ? 1f : 0f,
                set = v =>
                {
                    GameSettings.AutoLevel = v > 0.5f;
                    if (GameSettings.AutoLevel) GameSettings.Level = AutoPick();
                    ApplyGraphics();
                },
                format = v => v > 0.5f ? "Auto: " + LevelNames[(int)GameSettings.Level] : "Manual",
                allValues = new[] { "Auto: Low", "Auto: Medium", "Auto: High", "Auto: Ultra", "Manual" },
            },
            Choice("level", "Quality level", LevelNames, () => (int)GameSettings.Level, i => { GameSettings.Level = (GraphicsLevel)i; ApplyGraphics(); }).WithEnabled(() => !GameSettings.AutoLevel),
            Choice("framecap", "Frame rate", new[] { "30 fps", "60 fps", "120 fps" },
                () => Mathf.Max(0, System.Array.IndexOf(Caps, GameSettings.FrameCap)), i => { GameSettings.FrameCap = Caps[i]; ApplyGraphics(); }),
            Slider("brightness", "Brightness", -GameSettings.MaxBrightness, GameSettings.MaxBrightness, 0.1f,
                () => GameSettings.Brightness, v => GameSettings.Brightness = v, Stops),
        };

        static RowSpec[] Sound() => new[]
        {
            Slider("master", "Master volume", 0f, 1f, 0.1f, () => GameSettings.MasterVolume, v => GameSettings.MasterVolume = v, Percent),
            Slider("effects", "Effects volume", 0f, 1f, 0.1f, () => GameSettings.EffectsVolume, v => GameSettings.EffectsVolume = v, Percent),
            Slider("ambience", "Ambience volume", 0f, 1f, 0.1f, () => GameSettings.AmbienceVolume, v => GameSettings.AmbienceVolume = v, Percent),
            Slider("interface", "Interface volume", 0f, 1f, 0.1f, () => GameSettings.InterfaceVolume, v => GameSettings.InterfaceVolume = v, Percent),
            CalmRow(),
        };

        const string BeatNeedsHeadphones = "Alpha beat\nHeadphones only";

        static RowSpec CalmRow()
        {
            RowSpec row = Choice("calm", "Calm sound", CalmBank.Names, () => (int)GameSettings.Calm, i => GameSettings.Calm = (CalmChoice)i);
            Func<float, string> name = row.format;
            row.format = v => Mathf.RoundToInt(v) == (int)CalmChoice.AlphaBeat && !OutputWatcher.Now.OnEars ? BeatNeedsHeadphones : name(v);
            row.allValues = new string[CalmBank.Names.Length + 1];
            CalmBank.Names.CopyTo(row.allValues, 0);
            row.allValues[CalmBank.Names.Length] = BeatNeedsHeadphones;
            return row;
        }

        static RowSpec[] Controls() => new[]
        {
            Slider("look", "Look speed", 0.2f, 3f, 0.2f, () => GameSettings.LookSensitivity, v => GameSettings.LookSensitivity = v, Times),
            Toggle("invertY", "Invert look Y", () => GameSettings.InvertY, v => GameSettings.InvertY = v),
            Choice("view", "View", new[] { "First person", "Third person" }, () => GameSettings.ThirdPerson ? 1 : 0, i => GameSettings.ThirdPerson = i == 1),
            Toggle("leftHanded", "Left-handed controls", () => GameSettings.LeftHanded, v => GameSettings.LeftHanded = v),
        };

        static RowSpec[] Game() => new[]
        {
            Toggle("bill", "Show damage bill", () => GameSettings.ShowBill, v => GameSettings.ShowBill = v),
            Choice("skin", "Skin tone", SkinNames, () => GameSettings.SkinTone, i => GameSettings.SkinTone = i),
            new RowSpec { id = "replay", label = "Replay tutorial", kind = RowKind.Action, allValues = new string[0], action = ReplayTutorial, actionText = "Replay" },
            new RowSpec { id = "defaults", label = "Restore defaults", kind = RowKind.Action, allValues = new string[0], action = RestoreDefaults },
        };

        static RowSpec[] Feel() => new[]
        {
            Slider("shake", "Screen shake", 0f, 1f, 0.1f, () => FeelSettings.ShakeScale, v => FeelSettings.ShakeScale = v, Percent),
            Slider("flash", "Screen flash", 0f, 1f, 0.1f, () => FeelSettings.FlashScale, v => FeelSettings.FlashScale = v, Percent),
            Slider("haptics", "Vibration", 0f, Haptics.Cap, 0.1f, () => FeelSettings.VibrationLevel, v => FeelSettings.VibrationLevel = v,
                v => v < 0.005f ? "Off" : Percent(v)),
            Toggle("hitstop", "Hit-stop", () => FeelSettings.HitStopEnabled, v => FeelSettings.HitStopEnabled = v),
            Toggle("comic", "Comic sounds", () => FeelSettings.ComicSoundsEnabled, v => FeelSettings.ComicSoundsEnabled = v),
            Toggle("visor", "Visor effects", () => FeelSettings.VisorEffectsEnabled, v => FeelSettings.VisorEffectsEnabled = v),
        };

        public static RowSpec[] For(SettingsTab tab)
        {
            switch (tab)
            {
                case SettingsTab.Graphics: return Graphics();
                case SettingsTab.Sound: return Sound();
                case SettingsTab.Controls: return Controls();
                case SettingsTab.Game: return Game();
                default: return Feel();
            }
        }

        static RowSpec WithEnabled(this RowSpec spec, Func<bool> enabled) { spec.enabled = enabled; return spec; }

        /// <summary>Settings > Replay tutorial: the tutorial is not done any more, and one running in the room starts from the first step.</summary>
        public static void ReplayTutorial()
        {
            GameSettings.TutorialDone = false;
            TutorialRunner.RequestReplay();
        }

        /// <summary>Every setting back to its default (including the feel ones), and the graphics applied.</summary>
        public static void RestoreDefaults()
        {
            SettingsStore.ResetToDefaults();
            FeelSettings.ResetToDefaults();
            GameSettings.Level = AutoPick();
            ApplyGraphics();
        }
    }
}
