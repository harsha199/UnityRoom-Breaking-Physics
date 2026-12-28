using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Tracks whether the app is shutting down, so the auto-created managers (debris, audio, FX)
    /// don't spawn new objects while Unity is tearing the scene down.
    /// </summary>
    internal static class AppState
    {
        internal static bool Quitting { get; private set; }

        // Runs at the start of every Play session, including when "Enter Play Mode Options"
        // has domain reload turned off (static values would otherwise survive between sessions).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            Quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        static void OnQuitting() => Quitting = true;
    }
}
