using UnityEngine;

namespace RageRoom
{
    /// <summary>What the sound comes out of.</summary>
    public enum OutputKind { Unknown, Speaker, Headphones, Bluetooth, Usb, AirPlay, Hdmi, Car, Other }

    /// <summary>What the device says about its sound output. iPhone facts come from Assets/Plugins/iOS/RageRoomAudioRoute.mm.</summary>
    public interface IOutputRoute
    {
        /// <summary>Goes up each time the output changes.</summary>
        int Changes { get; }
        /// <summary>The system's word for the kind of output ("Headphones"), never the device's name: that can hold a person's name. Empty = not known.</summary>
        string Port { get; }
        /// <summary>Channels in use, and the most the output takes. 0 = not known.</summary>
        int Channels { get; }
        int MaxChannels { get; }
        /// <summary>The system adds its own spatial effect (AirPods' "Spatialize Stereo").</summary>
        bool SystemSpatial { get; }
    }

    /// <summary>One look at the output: the facts that decide on headphone sound now, and on 5.1 later.</summary>
    public struct OutputReport
    {
        public OutputKind kind;
        public string port;
        public int channels, maxChannels, sampleRate, buffer;
        public bool systemSpatial;
        public AudioSpeakerMode mode, capability;

        /// <summary>Worn on the ears, as far as the system can tell. A Bluetooth or USB speaker looks the same as earphones.</summary>
        public bool OnEars => mode == AudioSpeakerMode.Stereo
            && (kind == OutputKind.Headphones || kind == OutputKind.Bluetooth || (kind == OutputKind.Usb && maxChannels <= 2));

        public override string ToString() => $"{(string.IsNullOrEmpty(port) ? kind.ToString() : port)}, {channels} of {maxChannels} ch, Unity {mode} (can {capability}), {sampleRate} Hz, buffer {buffer}"
            + (systemSpatial ? ", system spatial ON" : "");

        public static OutputKind KindOf(string port)
        {
            switch (port)
            {
                case "Speaker": case "Receiver": return OutputKind.Speaker;
                case "Headphones": return OutputKind.Headphones;
                case "BluetoothA2DPOutput": case "BluetoothLE": case "BluetoothHFP": return OutputKind.Bluetooth;
                case "USBAudio": return OutputKind.Usb;
                case "AirPlay": return OutputKind.AirPlay;
                case "HDMI": case "DisplayPort": return OutputKind.Hdmi;
                case "CarAudio": return OutputKind.Car;
                case null: case "": return OutputKind.Unknown;
                default: return OutputKind.Other;
            }
        }
    }

    /// <summary>
    /// Watches where the sound comes out: at the start, when the output changes (earphones in or out) and when Unity restarts
    /// its audio. Each time it writes one line to the log, switches headphone sound (<see cref="HeadphoneSound"/>) and tells
    /// everything that plays to go on (<see cref="Changed"/>): a restart stops all sounds. The same line is on the
    /// development build's readout, so a phone can be checked without a cable.
    /// </summary>
    [AddComponentMenu("")] // created automatically
    [DisallowMultipleComponent]
    public sealed class OutputWatcher : MonoBehaviour
    {
        /// <summary>The output changed, or Unity restarted its audio: whatever should be playing and is not starts again.</summary>
        public static event System.Action Changed;

        public static OutputReport Now { get; private set; }

        /// <summary>The report in one line, kept: reading it makes no garbage.</summary>
        public static string Line { get; private set; } = "";

        internal static IOutputRoute Route = DefaultRoute();

        static OutputWatcher s_instance;
        int _seen;

        static IOutputRoute DefaultRoute()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return new IosRoute();
#else
            return new DeskRoute();
#endif
        }

        // Listeners must not outlive a Play session when the editor keeps static values.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Restart()
        {
            Changed = null;
            s_instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void EnsureExists()
        {
            if (s_instance != null || !Application.isPlaying) return;
            var go = new GameObject("[Sound Output]");
            DontDestroyOnLoad(go);
            go.AddComponent<OutputWatcher>();
        }

        void Awake() => s_instance = this;

        void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnUnityRestarted;
            Look("start");
        }

        void OnDisable() => AudioSettings.OnAudioConfigurationChanged -= OnUnityRestarted;

        void Update()
        {
            if (Route.Changes != _seen) Look("output changed");
        }

        void OnUnityRestarted(bool deviceChanged) => Look(deviceChanged ? "audio restarted, new device" : "audio restarted");

        void Look(string why)
        {
            _seen = Route.Changes;
            AudioSettings.GetDSPBufferSize(out int buffer, out _);
            string port = Route.Port;
            Now = new OutputReport
            {
                port = port, kind = OutputReport.KindOf(port), channels = Route.Channels, maxChannels = Route.MaxChannels, systemSpatial = Route.SystemSpatial,
                sampleRate = AudioSettings.outputSampleRate, buffer = buffer, mode = AudioSettings.speakerMode, capability = AudioSettings.driverCapabilities,
            };
            HeadphoneSound.Set(Now.OnEars, Now.sampleRate, buffer);
            int stopped = ImpactAudio.Missing;
            Changed?.Invoke();
            Line = "sound: " + Now + (HeadphoneSound.On ? ", headphone sound ON" : ", headphone sound off");
            SoundLog.Output(Now, Line, why, stopped, ImpactAudio.Missing);
            Debug.Log($"[Sound output] {why}. {Line}. Effects that had stopped: {stopped}, still silent: {ImpactAudio.Missing}");
        }
    }

    /// <summary>A computer doesn't say what is plugged in, so headphones are pretended: Rage Room > Sound > Headphones In Play Mode.</summary>
    public sealed class DeskRoute : IOutputRoute
    {
        static bool s_headphones;
        static int s_changes;

        public static bool Headphones
        {
            get => s_headphones;
            set { if (s_headphones != value) { s_headphones = value; s_changes++; } }
        }

        public int Changes => s_changes;
        public string Port => s_headphones ? "Headphones" : "";
        public int Channels => 0;
        public int MaxChannels => 0;
        public bool SystemSpatial => false;
    }

#if UNITY_IOS && !UNITY_EDITOR
    /// <summary>The iPhone's audio session, through Assets/Plugins/iOS/RageRoomAudioRoute.mm.</summary>
    public sealed class IosRoute : IOutputRoute
    {
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RageRoomAudio_Changes();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RageRoomAudio_Channels();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RageRoomAudio_MaxChannels();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RageRoomAudio_SystemSpatial();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RageRoomAudio_Port(byte[] text, int size);

        readonly byte[] _text = new byte[64];

        public int Changes => RageRoomAudio_Changes();
        public string Port => System.Text.Encoding.UTF8.GetString(_text, 0, RageRoomAudio_Port(_text, _text.Length));
        public int Channels => RageRoomAudio_Channels();
        public int MaxChannels => RageRoomAudio_MaxChannels();
        public bool SystemSpatial => RageRoomAudio_SystemSpatial() != 0;
    }
#endif
}
