using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Runs once before the first scene loads and fixes settings that trip people up on mobile.
    /// </summary>
    public static class GameBootstrap
    {
        /// <summary>
        /// 60 fps is the sweet spot for smoothness, battery and heat. 120 Hz iPhones can go higher,
        /// but a physics-heavy game will heat the phone and throttle sooner.
        /// </summary>
        public const int MobileTargetFrameRate = 60;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            if (Application.isMobilePlatform)
            {
                // Unity runs iOS and Android at about 30 fps unless you ask for more.
                Application.targetFrameRate = MobileTargetFrameRate;
                // Don't let the screen dim in the middle of a smash.
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }

            // Reuse the Collision object handed to OnCollisionEnter instead of allocating a new one per contact.
            // Debris piles produce hundreds of contacts a second, so this avoids garbage-collector hitches.
            Physics.reuseCollisionCallbacks = true;

            RageRoomLayers.ApplyCollisionRules();

            // The saved graphics level and frame rate; the first run with Auto on picks a level for this device.
            GraphicsApplier.ApplySaved(AutoLevel.DeviceClass());
            AutoWatch.EnsureExists();
            CameraQuality.EnsureExists();

            // Real-world spin cap, bounce and sleep thresholds, and the physics step for the graphics level (§6.12, §6.13).
            WorldPhysicsSettings.Apply();

            // Friction and bounce per pair of materials, set on each contact (§6.13).
            PairFriction.Install();
        }
    }
}
