using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>Settings > Sound > Calm sound, in the order of the menu. The number is saved: add new ones at the end only.</summary>
    public enum CalmChoice { Off, Rain, DeepRumble, WindAndStream, FireAndBirds, OceanWaves, Piano, SoftHum, WarmPad, AlphaBeat }

    /// <summary>
    /// The calm background sounds, one loop for each choice. In a Resources folder, made by Setup Project from
    /// Audio/Calm/calm.json. The loops themselves are only in memory while they play.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Calm Sound Bank", fileName = ResourceName)]
    public sealed class CalmBank : ScriptableObject
    {
        public const string ResourceName = "CalmSounds";

        [Serializable]
        public sealed class Entry
        {
            public CalmChoice choice;
            public AudioClip clip;
            [Tooltip("The volume with the master and ambience sliders at 1.")]
            [Range(0f, 1f)] public float volume = 0.17f;
            [Tooltip("Where the low-pass filter goes (Hz) when you play as hard as you can: lower is deeper.")]
            [Range(100f, 5000f)] public float deepHz = 700f;
        }

        public Entry[] entries = new Entry[0];

        /// <summary>The names in calm.json, in the order of <see cref="CalmChoice"/>.</summary>
        public static readonly string[] Ids = { "", "rain", "rumble", "wind_stream", "fire_birds", "waves", "piano", "hum", "pad", "beat" };

        /// <summary>The names in the menu, in the same order.</summary>
        public static readonly string[] Names = { "Off", "Rain", "Deep rumble", "Wind and stream", "Fire and birds", "Ocean waves", "Piano", "Soft hum", "Warm pad", "Alpha beat" };

        /// <summary>This choice's loop, or null: Off, or there is no recording of it.</summary>
        public Entry Find(CalmChoice choice)
        {
            foreach (Entry e in entries)
                if (e != null && e.choice == choice) return e.clip != null ? e : null;
            return null;
        }
    }
}
