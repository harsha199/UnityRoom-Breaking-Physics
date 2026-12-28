using UnityEngine;

namespace RageRoom
{
    /// <summary>Project-wide physics values (spec §6.13), applied once at startup by <see cref="GameBootstrap"/>.</summary>
    public static class WorldPhysicsSettings
    {
        /// <summary>Unity caps spin far lower by default, so shards and stones would turn unnaturally slowly.</summary>
        public const float MaxAngularSpeed = 100f;

        /// <summary>Contacts slower than this don't bounce; 0.5 m/s keeps small bounces.</summary>
        public const float BounceThreshold = 0.5f;

        /// <summary>Low enough that slow rolls don't stop early.</summary>
        public const float SleepThreshold = 0.001f;

        /// <summary>
        /// The most game time one frame may catch up. Unity's default (1/3 s) asks for 40 physics steps after one long frame
        /// at 120 Hz, which makes the next frame longer still; past this the game slows for a moment instead.
        /// </summary>
        public const float MaxCatchUp = 0.05f;

        public static void Apply()
        {
            Time.maximumDeltaTime = MaxCatchUp;
            Physics.defaultMaxAngularSpeed = MaxAngularSpeed;
            Physics.bounceThreshold = BounceThreshold;
            Physics.sleepThreshold = SleepThreshold;
            TimeControl.SetBaseFixedStep(LevelBudgets.PhysicsStep);
        }
    }
}
