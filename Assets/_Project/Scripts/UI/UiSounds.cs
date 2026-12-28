using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The sounds the menus make. Each is a <see cref="SoundSet"/> the builder fills with the recorded UI sounds, and
    /// silence when none is set. They play 2D on one hidden source, so a click is heard whatever the game is doing.
    /// </summary>
    public static class UiSounds
    {
        /// <summary>The click when a button is pressed.</summary>
        public static SoundSet click;

        /// <summary>How many clicks have been requested (tests and the volume meter read it).</summary>
        public static int ClickCount { get; private set; }

        static AudioSource s_source;

        public static void Click()
        {
            ClickCount++;
            Play(click);
        }

        static void Play(SoundSet set)
        {
            if (set == null || !set.HasClips || !Application.isPlaying || AppState.Quitting) return;
            AudioClip clip = set.Pick();
            if (clip == null) return;
            if (s_source == null)
            {
                var go = new GameObject("[Ui Sounds]");
                s_source = go.AddComponent<AudioSource>();
                s_source.playOnAwake = false;
                s_source.spatialBlend = 0f;
            }
            s_source.clip = clip;
            float gain = VolumeBus.Gain(VolumeKind.Interface);
            if (gain <= 0.0001f) return;
            s_source.volume = Mathf.Clamp01(set.volume) * gain;
            s_source.pitch = Random.Range(set.pitchRange.x, set.pitchRange.y);
            s_source.Play();
            SoundLog.Menu(s_source);
        }
    }
}
