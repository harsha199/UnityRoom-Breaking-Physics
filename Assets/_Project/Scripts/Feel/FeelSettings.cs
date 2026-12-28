using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Player-facing comfort settings for the hit feel, saved on the device (PlayerPrefs). Wire these to toggles in
    /// your settings menu: screen shake and flashes can cause motion sickness or discomfort for some players, and
    /// App Store reviewers look for a way to turn vibration off.
    /// </summary>
    public static class FeelSettings
    {
        const string Prefix = "RageRoom.Feel.";

        /// <summary>
        /// The version of what is stored. 4.0 changed what the choices mean (the new hit-stop and slow motion, comic sounds, the visor),
        /// so choices saved by 3.2 (which stored no version) go back to the defaults once. Raise it again when a later part does the same.
        /// </summary>
        public const int SettingsVersion = 4;
        static readonly string[] StoredKeys = { "ShakeScale", "FlashScale", "Haptics", "Vibration", "HitStop", "SlowMotion", "ComicSounds", "VisorEffects" };

        static bool s_loaded;
        static float s_shake = 1f, s_flash = 1f, s_vibration = 1f;
        static bool s_hitStop = true, s_slowMotion = true, s_comic = true, s_visor = true;

        /// <summary>0 = no camera shake, kick or zoom; 1 = full.</summary>
        public static float ShakeScale { get { Load(); return s_shake; } set { Load(); s_shake = Mathf.Clamp01(value); Save("ShakeScale", s_shake); } }

        /// <summary>0 = no impact flashes; 1 = full.</summary>
        public static float FlashScale { get { Load(); return s_flash; } set { Load(); s_flash = Mathf.Clamp01(value); Save("FlashScale", s_flash); } }

        /// <summary>How strong vibration is, 0 (off) to 1, the phone's full strength.</summary>
        public static float VibrationLevel
        {
            get { Load(); return s_vibration; }
            set { Load(); s_vibration = Mathf.Round(Mathf.Clamp(value, 0f, Haptics.Cap) * 100f) / 100f; Save("Vibration", s_vibration); }
        }

        public static bool HapticsEnabled { get => VibrationLevel > 0f; set => VibrationLevel = value ? Haptics.Cap : 0f; }

        /// <summary>The freeze frame on heavy hits.</summary>
        public static bool HitStopEnabled { get { Load(); return s_hitStop; } set { Load(); s_hitStop = value; Save("HitStop", value); } }

        /// <summary>The cartoon layers (the frying pan's boing, the dragon's sounds). Off: only the real sounds play.</summary>
        public static bool ComicSoundsEnabled { get { Load(); return s_comic; } set { Load(); s_comic = value; Save("ComicSounds", value); } }

        /// <summary>Shards, chips, juice and powder that land on the safety visor (spec §6.14). Off: nothing sticks.</summary>
        public static bool VisorEffectsEnabled { get { Load(); return s_visor; } set { Load(); s_visor = value; Save("VisorEffects", value); } }

        public static bool SlowMotionEnabled { get { Load(); return s_slowMotion; } set { Load(); s_slowMotion = value; Save("SlowMotion", value); } }

        /// <summary>Read the saved choices again.</summary>
        public static void Reload()
        {
            s_loaded = false;
            Load();
        }

        public static void ResetToDefaults()
        {
            ShakeScale = 1f;
            FlashScale = 1f;
            HapticsEnabled = true;
            HitStopEnabled = true;
            SlowMotionEnabled = true;
            ComicSoundsEnabled = true;
            VisorEffectsEnabled = true;
        }

        static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            if (PlayerPrefs.GetInt(Prefix + "Version", 0) < SettingsVersion)
            {
                foreach (string key in StoredKeys) PlayerPrefs.DeleteKey(Prefix + key);
                PlayerPrefs.SetInt(Prefix + "Version", SettingsVersion);
                PlayerPrefs.Save();
            }
            s_shake = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "ShakeScale", 1f));
            s_flash = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "FlashScale", 1f));
            // the old on/off choice carries over until the slider has been used
            s_vibration = PlayerPrefs.HasKey(Prefix + "Vibration") ? Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Vibration", Haptics.Cap), 0f, Haptics.Cap)
                : PlayerPrefs.GetInt(Prefix + "Haptics", 1) != 0 ? Haptics.Cap : 0f;
            s_hitStop = PlayerPrefs.GetInt(Prefix + "HitStop", 1) != 0;
            s_slowMotion = PlayerPrefs.GetInt(Prefix + "SlowMotion", 1) != 0;
            s_comic = PlayerPrefs.GetInt(Prefix + "ComicSounds", 1) != 0;
            s_visor = PlayerPrefs.GetInt(Prefix + "VisorEffects", 1) != 0;
        }

        // Settings change rarely, so write them straight away: a phone can kill the app without a clean quit.
        static void Save(string key, float value) { PlayerPrefs.SetFloat(Prefix + key, value); PlayerPrefs.Save(); }
        static void Save(string key, bool value) { PlayerPrefs.SetInt(Prefix + key, value ? 1 : 0); PlayerPrefs.Save(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession() => s_loaded = false;
    }
}
