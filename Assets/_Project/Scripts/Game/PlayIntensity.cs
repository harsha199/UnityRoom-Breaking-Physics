using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// How hard you are playing now, 0 to 1: the most of the streak, the things broken per second, and Overdrive. Only the
    /// calm sound listens to it. It may jump: <see cref="CalmSound"/> follows slowly.
    /// </summary>
    public sealed class PlayIntensity
    {
        /// <summary>A streak of this many counts as full.</summary>
        internal const float FullStreak = 12f;
        /// <summary>So does this many things broken per second,</summary>
        internal const float FullBreaks = 2.5f;
        /// <summary>counted over about this many seconds.</summary>
        internal const float Memory = 3f;

        /// <summary>The level in the room you are in; 0 where there is none.</summary>
        public static float Now { get; internal set; }

        /// <summary>Things broken per second lately.</summary>
        public float BreaksPerSecond { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Restart() => Now = 0f;

        public void Broke() => BreaksPerSecond += 1f / Memory;

        public void Reset() => BreaksPerSecond = 0f;

        public float Tick(float deltaTime, int streak, bool overdrive)
        {
            BreaksPerSecond *= Mathf.Exp(-deltaTime / Memory);
            return overdrive ? 1f : Mathf.Clamp01(Mathf.Max(streak / FullStreak, BreaksPerSecond / FullBreaks));
        }
    }
}
