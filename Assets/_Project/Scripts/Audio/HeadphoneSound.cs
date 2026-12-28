using UnityEngine;

namespace RageRoom
{
    /// <summary>The library that places a sound round your head. <see cref="SteamAudioPlugin"/>, or a stand-in in the tests.</summary>
    public interface IHeadphonePlugin
    {
        /// <summary>Gets it ready for this output, before any sound plays through it. False if it can't: a sound sent to it would be silent.</summary>
        bool Load(int sampleRate, int bufferSize, float volume);
    }

    /// <summary>
    /// Front, back, above and below on headphones. Unity itself only moves a sound left and right; Steam Audio (Valve, Apache
    /// 2.0) filters it the way a head and ears do. Used for the swing, hits, breaks, loops and big landings
    /// (<see cref="ImpactAudio"/>); small clinks keep Unity's panning. Off on a speaker, where it would only colour the sound,
    /// and whenever the library isn't there or fails: then everything sounds as it did without it.
    /// </summary>
    public static class HeadphoneSound
    {
        /// <summary>The name in Project Settings > Audio > Spatializer Plugin.</summary>
        public const string PluginName = "Steam Audio Spatializer";

        /// <summary>The library's "Interpolation" setting: 1 = blend between the measured directions, so a moving sound doesn't step.</summary>
        public const int Interpolation = 7;

        /// <summary>The head filter adds about 2.5 dB to noise, averaged over directions (measured); this takes it off again.</summary>
        public const float Volume = 0.75f;

        internal static IHeadphonePlugin Plugin = new SteamAudioPlugin();

        /// <summary>New sounds go through the head filter.</summary>
        public static bool On { get; private set; }

        static int s_rate, s_buffer; // what the library is ready for; 0 = nothing
        static bool s_warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Restart()
        {
            On = false;
            s_rate = s_buffer = 0;
            s_warned = false;
        }

        /// <summary>Called when no sound is on its way through the library: at the start, or just after Unity stopped them all.</summary>
        internal static void Set(bool wanted, int sampleRate, int bufferSize)
        {
            bool ready = s_rate == sampleRate && s_buffer == bufferSize;
            if (wanted && !ready)
            {
                ready = AudioSettings.GetSpatializerPluginName() == PluginName && Plugin.Load(sampleRate, bufferSize, Volume);
                s_rate = ready ? sampleRate : 0;
                s_buffer = ready ? bufferSize : 0;
                if (!ready && !s_warned)
                {
                    s_warned = true;
                    Debug.LogWarning("[Sound output] Steam Audio is not available, so headphones get plain stereo.");
                }
            }
            On = wanted && ready;
        }
    }
}
