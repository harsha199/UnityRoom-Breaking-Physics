using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Saves <see cref="GameSettings"/> in PlayerPrefs under one prefix with a version number. Reading is forgiving: a
    /// missing key, a number that is not a number, or a value out of range gives the default or the nearest allowed
    /// value, and never an exception. A save from 4.1 (which kept only the <see cref="FeelSettings"/> keys, stored
    /// separately and left untouched here) simply has no version, so the new settings start at their defaults.
    /// </summary>
    public static class SettingsStore
    {
        /// <summary>Raise when a later part changes what a stored number means; <see cref="Load"/> then upgrades.</summary>
        public const int Version = 1;

        public const string Prefix = "BreakHere.Settings.";

        static bool s_loaded;

        /// <summary>True from the first <see cref="Load"/> of a save that had no version (a new player, or one coming from 4.1) until <see cref="GraphicsApplier.ApplySaved"/> has used it.</summary>
        public static bool IsFirstRun { get; internal set; }

        internal static void EnsureLoaded()
        {
            if (!s_loaded) Load();
        }

        /// <summary>Read everything from PlayerPrefs, replacing what is in memory.</summary>
        public static void Load()
        {
            s_loaded = true;
            GameSettings.s_level = GameSettings.ClampLevel((GraphicsLevel)PlayerPrefs.GetInt(Prefix + "Level", (int)GraphicsLevel.High));
            GameSettings.s_autoLevel = PlayerPrefs.GetInt(Prefix + "AutoLevel", 1) != 0;
            GameSettings.s_frameCap = GameSettings.SnapFrameCap(PlayerPrefs.GetInt(Prefix + "FrameCap", 60));
            GameSettings.s_master = Unit("MasterVolume", 1f);
            GameSettings.s_effects = Unit("EffectsVolume", 1f);
            GameSettings.s_ambience = Unit("AmbienceVolume", GameSettings.StartAmbienceVolume);
            GameSettings.s_interface = Unit("InterfaceVolume", 0.8f);
            GameSettings.s_calm = GameSettings.ClampCalm((CalmChoice)PlayerPrefs.GetInt(Prefix + "CalmSound", (int)CalmChoice.Rain));
            float look = PlayerPrefs.GetFloat(Prefix + "LookSensitivity", 1f);
            GameSettings.s_look = GameSettings.IsNumber(look) ? Mathf.Clamp(look, GameSettings.MinLookSensitivity, GameSettings.MaxLookSensitivity) : 1f;
            GameSettings.s_invertY = PlayerPrefs.GetInt(Prefix + "InvertY", 0) != 0;
            GameSettings.s_leftHanded = PlayerPrefs.GetInt(Prefix + "LeftHanded", 0) != 0;
            GameSettings.s_thirdPerson = PlayerPrefs.GetInt(Prefix + "ThirdPerson", 0) != 0;
            GameSettings.s_showBill = PlayerPrefs.GetInt(Prefix + "ShowBill", 1) != 0;
            GameSettings.s_tutorialDone = PlayerPrefs.GetInt(Prefix + "TutorialDone", 0) != 0;
            GameSettings.s_skinTone = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "SkinTone", 0), 0, GameSettings.SkinTones - 1);
            float brightness = PlayerPrefs.GetFloat(Prefix + "Brightness", 0f);
            GameSettings.s_brightness = GameSettings.IsNumber(brightness) ? Mathf.Clamp(brightness, -GameSettings.MaxBrightness, GameSettings.MaxBrightness) : 0f;
            if (PlayerPrefs.GetInt(Prefix + "Version", 0) < Version)
            {
                IsFirstRun = true;
                Save(); // first run, or a 4.1 save: stamp it
            }
            else IsFirstRun = false;
        }

        /// <summary>Write everything now.</summary>
        public static void Save()
        {
            s_loaded = true;
            PlayerPrefs.SetInt(Prefix + "Version", Version);
            PlayerPrefs.SetInt(Prefix + "Level", (int)GameSettings.s_level);
            PlayerPrefs.SetInt(Prefix + "AutoLevel", GameSettings.s_autoLevel ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "FrameCap", GameSettings.s_frameCap);
            PlayerPrefs.SetFloat(Prefix + "MasterVolume", GameSettings.s_master);
            PlayerPrefs.SetFloat(Prefix + "EffectsVolume", GameSettings.s_effects);
            PlayerPrefs.SetFloat(Prefix + "AmbienceVolume", GameSettings.s_ambience);
            PlayerPrefs.SetFloat(Prefix + "InterfaceVolume", GameSettings.s_interface);
            PlayerPrefs.SetInt(Prefix + "CalmSound", (int)GameSettings.s_calm);
            PlayerPrefs.SetFloat(Prefix + "LookSensitivity", GameSettings.s_look);
            PlayerPrefs.SetInt(Prefix + "InvertY", GameSettings.s_invertY ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "LeftHanded", GameSettings.s_leftHanded ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "ThirdPerson", GameSettings.s_thirdPerson ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "ShowBill", GameSettings.s_showBill ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "TutorialDone", GameSettings.s_tutorialDone ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "SkinTone", GameSettings.s_skinTone);
            PlayerPrefs.SetFloat(Prefix + "Brightness", GameSettings.s_brightness);
            PlayerPrefs.Save();
        }

        /// <summary>Every game setting back to its default and saved. The hit-feel choices (<see cref="FeelSettings"/>) are not touched.</summary>
        public static void ResetToDefaults()
        {
            GameSettings.s_level = GraphicsLevel.High;
            GameSettings.s_autoLevel = true;
            GameSettings.s_frameCap = 60;
            GameSettings.s_master = 1f; GameSettings.s_effects = 1f; GameSettings.s_ambience = GameSettings.StartAmbienceVolume; GameSettings.s_interface = 0.8f;
            GameSettings.s_calm = CalmChoice.Rain;
            GameSettings.s_look = 1f;
            GameSettings.s_invertY = false; GameSettings.s_leftHanded = false; GameSettings.s_thirdPerson = false; GameSettings.s_showBill = true;
            GameSettings.s_tutorialDone = false; GameSettings.s_skinTone = 0; GameSettings.s_brightness = 0f;
            Save();
            GameSettings.RaiseChanged(); // the touch layout, the hands and the screens follow
        }

        static float Unit(string name, float fallback)
        {
            float v = PlayerPrefs.GetFloat(Prefix + name, fallback);
            return GameSettings.IsNumber(v) ? Mathf.Clamp01(v) : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession() => s_loaded = false;
    }
}
