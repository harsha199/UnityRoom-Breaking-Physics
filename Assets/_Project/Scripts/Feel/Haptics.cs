using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>The five kinds of tap the iPhone's Taptic Engine can play (UIImpactFeedbackStyle).</summary>
    public enum HapticStyle { Light = 0, Medium = 1, Heavy = 2, Soft = 3, Rigid = 4 }

    /// <summary>Something that can vibrate. Swap in your own (a haptics plugin, a controller SDK) with Haptics.Backend.</summary>
    public interface IHapticsBackend
    {
        /// <summary>A hit is coming soon: wake the hardware up so the pulse lands without delay.</summary>
        void Prepare();

        /// <summary>Play one vibration.</summary>
        void Play(in HapticPulse pulse);

        /// <summary>The phone is saving power, so nothing should vibrate.</summary>
        bool LowPower { get; }

        /// <summary>Called every frame with real (unscaled) time, for backends that must stop what they started.</summary>
        void Tick(float realDeltaTime);

        /// <summary>Stop everything now (app paused, scene ending).</summary>
        void Stop();
    }

    /// <summary>
    /// Impact vibration, as strong as the hit was hard times the player's Vibration setting, up to the motor's full strength: 20 ms
    /// for a tap, 40 for a solid hit, 70 for a smash, and a second short one when something shatters. On iPhone it
    /// plays the Taptic Engine's taps; in the Editor and on desktop it rumbles a gamepad if one is connected.
    /// </summary>
    public static class Haptics
    {
        /// <summary>The strongest the motor is ever driven.</summary>
        public const float Cap = 1f;

        /// <summary>No two starts closer together than this (seconds).</summary>
        public const float MinInterval = 0.05f;

        static readonly float[] Seconds = { 0.02f, 0.04f, 0.07f }; // by HitTier
        const float EchoGap = 0.04f, EchoSeconds = 0.025f, EchoShare = 0.6f;

        static readonly HapticLimiter s_limiter = new HapticLimiter();
        static IHapticsBackend s_backend;
        static bool s_lowPower;

        /// <summary>Where pulses go. Set null to go back to the platform's default.</summary>
        public static IHapticsBackend Backend
        {
            get
            {
                if (s_backend == null) s_backend = CreateDefault();
                return s_backend;
            }
            set
            {
                if (s_backend != null && s_backend != value) s_backend.Stop();
                s_backend = value;
                s_limiter.Clear();
                ReadPower();
            }
        }

        /// <summary>Call when a swing starts: the hardware is ready by the time it lands.</summary>
        public static void Prepare()
        {
            if (!Application.isPlaying || !FeelSettings.HapticsEnabled) return;
            Backend?.Prepare();
            HapticsDriver.Ensure();
        }

        public static HapticPulse PulseFor(float strength, HitTier tier, bool shattered, float sharpness, float level)
        {
            var pulse = new HapticPulse
            {
                intensity = Mathf.Clamp01(strength) * Mathf.Clamp(level, 0f, Cap),
                sharpness = Mathf.Clamp01(sharpness),
                seconds = Seconds[(int)tier],
            };
            if (shattered)
            {
                pulse.echoDelay = EchoGap;
                pulse.echoSeconds = EchoSeconds;
                pulse.echoIntensity = pulse.intensity * EchoShare;
            }
            return pulse;
        }

        /// <summary>Vibrate for a hit. floor lifts light taps, if a phone test shows they can't be felt.</summary>
        public static void Hit(in HitSignal signal, float floor = 0f)
        {
            HapticPulse pulse = PulseFor(Mathf.Lerp(floor, 1f, signal.strength), signal.tier, signal.shattered, signal.sharpness, FeelSettings.VibrationLevel);
            string late = Send(pulse); // not inside the call below: a release build leaves that out, with all that is in it
            SoundLog.Vibration(pulse.intensity, late);
        }

        /// <summary>One plain 40 ms vibration (the HUD's taps), with the same limits.</summary>
        public static void Impact(float intensity, float sharpness)
            => Send(PulseFor(intensity, HitTier.Solid, false, sharpness, FeelSettings.VibrationLevel));

        /// <summary>Returns why it doesn't start now, or null if it does.</summary>
        static string Send(in HapticPulse pulse)
        {
            if (!Application.isPlaying || !FeelSettings.HapticsEnabled || pulse.intensity < 0.01f) return "off";
            IHapticsBackend backend = Backend;
            if (backend == null) return "no motor";
            HapticsDriver.Ensure();
            if (s_lowPower) return "low power";
            if (!s_limiter.Offer(pulse, Time.unscaledTime, out HapticPulse play)) return "waits for the one before";
            backend.Play(play);
            return null;
        }

        internal static void ReadPower() => s_lowPower = s_backend != null && s_backend.LowPower;

        /// <summary>Which kind of tap suits a hit.</summary>
        public static HapticStyle StyleFor(float intensity, float sharpness)
        {
            if (sharpness >= 0.8f) return HapticStyle.Rigid; // glass, porcelain, steel: a crisp click
            if (intensity >= 0.65f) return HapticStyle.Heavy; // a big blow on wood: a deep thud (a bat stopped dead by porcelain is about 0.69)
            if (sharpness < 0.4f) return HapticStyle.Soft;   // rubber, cushions
            if (intensity < 0.35f) return HapticStyle.Light;
            return HapticStyle.Medium;
        }

        internal static void Tick(float realDeltaTime)
        {
            if (s_backend == null) return;
            s_backend.Tick(realDeltaTime);
            if (s_limiter.Due(Time.unscaledTime, out HapticPulse play) && !s_lowPower) s_backend.Play(play);
        }

        internal static void StopAll()
        {
            s_limiter.Clear();
            s_backend?.Stop();
        }

        static IHapticsBackend CreateDefault()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return new IosHaptics();
#else
            return new GamepadHaptics();
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            s_backend = null;
            s_lowPower = false;
            s_limiter.Clear();
        }
    }

    /// <summary>Gamepad rumble: a short burst, heavier on the low-frequency motor for heavy thuds.</summary>
    public sealed class GamepadHaptics : IHapticsBackend
    {
        float _remaining;
        Gamepad _pad;

        public void Prepare() { }

        public bool LowPower => false;

        public void Play(in HapticPulse pulse)
        {
            Gamepad pad = Gamepad.current;
            if (pad == null) return;
            // crisp things ring the small fast motor, soft ones thud the big slow one
            pad.SetMotorSpeeds(pulse.intensity * (1f - 0.65f * pulse.sharpness), pulse.intensity * (0.35f + 0.65f * pulse.sharpness));
            _pad = pad;
            _remaining = Mathf.Max(_remaining, 0.05f + pulse.seconds + pulse.echoSeconds);
        }

        public void Tick(float realDeltaTime)
        {
            if (_pad == null) return;
            _remaining -= realDeltaTime;
            if (_remaining <= 0f) Stop();
        }

        public void Stop()
        {
            if (_pad != null) _pad.SetMotorSpeeds(0f, 0f);
            _pad = null;
            _remaining = 0f;
        }
    }

#if UNITY_IOS && !UNITY_EDITOR
    /// <summary>The iPhone's Taptic Engine, through Assets/Plugins/iOS/RageRoomHaptics.mm.</summary>
    public sealed class IosHaptics : IHapticsBackend
    {
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RageRoomHaptics_Prepare();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RageRoomHaptics_Impact(int style, float intensity, float sharpness, float seconds, float echoDelay, float echoSeconds, float echoIntensity);

        public void Prepare() => RageRoomHaptics_Prepare();
        public bool LowPower => false; // the plug-in reads it once Core Haptics is in (plan Task 4)
        public void Play(in HapticPulse pulse) => RageRoomHaptics_Impact((int)Haptics.StyleFor(pulse.intensity, pulse.sharpness), pulse.intensity,
            pulse.sharpness, pulse.seconds, pulse.echoDelay, pulse.echoSeconds, pulse.echoIntensity);
        public void Tick(float realDeltaTime) { }
        public void Stop() { }
    }
#endif

    /// <summary>Runs haptics on real time (it keeps going through a hit-stop) and stops them when the app pauses.</summary>
    [AddComponentMenu("")] // created automatically
    [DisallowMultipleComponent]
    public sealed class HapticsDriver : MonoBehaviour
    {
        const float PowerCheck = 5f;
        static HapticsDriver s_instance;
        float _nextCheck;

        internal static void Ensure()
        {
            if (s_instance == null && !AppState.Quitting && Application.isPlaying)
            {
                s_instance = new GameObject("[Haptics]").AddComponent<HapticsDriver>();
                Haptics.ReadPower();
                s_instance._nextCheck = Time.unscaledTime + PowerCheck;
            }
        }

        void Update()
        {
            if (Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + PowerCheck;
                Haptics.ReadPower();
            }
            Haptics.Tick(Time.unscaledDeltaTime);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Haptics.StopAll();
            else Haptics.ReadPower();
        }

        void OnDisable() => Haptics.StopAll();

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }
    }
}
