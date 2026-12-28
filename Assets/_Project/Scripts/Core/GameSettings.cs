using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The player's choices that are not about hit feel (those are <see cref="FeelSettings"/>): graphics level, frame
    /// rate, sound, looking, the bill, the tutorial and the skin tone. Every setter clamps, saves at once (a phone can
    /// be killed any time) and raises <see cref="Changed"/> only if the value really changed. What is stored and how it
    /// is read back safely lives in <see cref="SettingsStore"/>.
    /// </summary>
    public static class GameSettings
    {
        public const float MinLookSensitivity = 0.2f, MaxLookSensitivity = 3f;
        public const int SkinTones = 3;
        public const float DefaultAmbienceVolume = 0.7f; // what the room tones were levelled at
        /// <summary>Where the ambience slider (room and calm sounds) stands on a new install.</summary>
        public const float StartAmbienceVolume = 0.3f;

        internal static GraphicsLevel s_level = GraphicsLevel.High;
        internal static bool s_autoLevel = true, s_invertY, s_leftHanded, s_showBill = true, s_tutorialDone, s_thirdPerson;
        internal static int s_frameCap = 60, s_skinTone;
        internal static CalmChoice s_calm = CalmChoice.Rain;
        internal static float s_master = 1f, s_effects = 1f, s_ambience = StartAmbienceVolume, s_interface = 0.8f, s_look = 1f, s_brightness;

        /// <summary>Raised after any setting changed and was saved.</summary>
        public static event Action Changed;

        internal static void RaiseChanged() => Changed?.Invoke();

        public static GraphicsLevel Level { get { SettingsStore.EnsureLoaded(); return s_level; } set => Set(ref s_level, ClampLevel(value)); }

        /// <summary>True until the player picks a level by hand: then the level follows the device and the frame times.</summary>
        public static bool AutoLevel { get { SettingsStore.EnsureLoaded(); return s_autoLevel; } set => Set(ref s_autoLevel, value); }

        /// <summary>30, 60 or 120 (120 only does anything on a screen that can show it). Other numbers snap to the nearest of these.</summary>
        public static int FrameCap { get { SettingsStore.EnsureLoaded(); return s_frameCap; } set => Set(ref s_frameCap, SnapFrameCap(value)); }

        public static float MasterVolume { get { SettingsStore.EnsureLoaded(); return s_master; } set => SetUnit(ref s_master, value); }
        public static float EffectsVolume { get { SettingsStore.EnsureLoaded(); return s_effects; } set => SetUnit(ref s_effects, value); }
        public static float AmbienceVolume { get { SettingsStore.EnsureLoaded(); return s_ambience; } set => SetUnit(ref s_ambience, value); }
        public static float InterfaceVolume { get { SettingsStore.EnsureLoaded(); return s_interface; } set => SetUnit(ref s_interface, value); }

        /// <summary>The calm background sound (<see cref="CalmSound"/>); its volume is the ambience volume.</summary>
        public static CalmChoice Calm { get { SettingsStore.EnsureLoaded(); return s_calm; } set => Set(ref s_calm, ClampCalm(value)); }

        /// <summary>A multiplier on how far the view turns per pixel: 0.2 to 3, 1 is as before.</summary>
        public static float LookSensitivity
        {
            get { SettingsStore.EnsureLoaded(); return s_look; }
            set { if (IsNumber(value)) Set(ref s_look, Mathf.Clamp(value, MinLookSensitivity, MaxLookSensitivity)); }
        }

        public static bool InvertY { get { SettingsStore.EnsureLoaded(); return s_invertY; } set => Set(ref s_invertY, value); }

        /// <summary>You see yourself from behind, over the right shoulder, instead of from your own eyes.</summary>
        public static bool ThirdPerson { get { SettingsStore.EnsureLoaded(); return s_thirdPerson; } set => Set(ref s_thirdPerson, value); }

        public static bool LeftHanded { get { SettingsStore.EnsureLoaded(); return s_leftHanded; } set => Set(ref s_leftHanded, value); }
        public static bool ShowBill { get { SettingsStore.EnsureLoaded(); return s_showBill; } set => Set(ref s_showBill, value); }
        public static bool TutorialDone { get { SettingsStore.EnsureLoaded(); return s_tutorialDone; } set => Set(ref s_tutorialDone, value); }

        public const float MaxBrightness = 1f;

        /// <summary>Extra exposure in stops, -1 to +1, on top of the room's grade. 0 is the grade as made.</summary>
        public static float Brightness
        {
            get { SettingsStore.EnsureLoaded(); return s_brightness; }
            set { if (IsNumber(value)) Set(ref s_brightness, Mathf.Clamp(value, -MaxBrightness, MaxBrightness)); }
        }

        /// <summary>0, 1 or 2.</summary>
        public static int SkinTone { get { SettingsStore.EnsureLoaded(); return s_skinTone; } set => Set(ref s_skinTone, Mathf.Clamp(value, 0, SkinTones - 1)); }

        internal static bool IsNumber(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal static GraphicsLevel ClampLevel(GraphicsLevel level) => level >= GraphicsLevel.Low && level <= GraphicsLevel.Ultra ? level : GraphicsLevel.High;

        internal static CalmChoice ClampCalm(CalmChoice choice) => choice >= CalmChoice.Off && choice <= CalmChoice.AlphaBeat ? choice : CalmChoice.Rain;

        internal static int SnapFrameCap(int value) => value <= 45 ? 30 : value <= 90 ? 60 : 120;

        static void SetUnit(ref float field, float value)
        {
            if (IsNumber(value)) Set(ref field, Mathf.Clamp01(value));
        }

        static void Set<T>(ref T field, T value)
        {
            SettingsStore.EnsureLoaded();
            if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            SettingsStore.Save();
            Changed?.Invoke();
        }
    }
}
