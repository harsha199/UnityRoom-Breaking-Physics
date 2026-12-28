using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The numbers of a throw (spec §6.7): how fast a stone, ball or bowling ball leaves your hand, which way, and how it
    /// spins. Pure functions, so the tests can check them without a scene.
    /// </summary>
    public static class ThrowPhysics
    {
        /// <summary>What an arm puts into a thrown thing (J): a 0.5 kg bottle leaves at 15.5 m/s, a 4.5 kg extinguisher at 5.2.</summary>
        public const float ThrowEnergy = 60f;
        /// <summary>No hand throws faster than this (m/s): a baseball pitch is about 40 m/s, but nobody throws a rock that fast.</summary>
        public const float SpeedCap = 24f;
        /// <summary>A lob with no wind-up (m/s).</summary>
        public const float MinSpeed = 6f;
        /// <summary>How long you hold for a full-power throw (s).</summary>
        public const float WindupSeconds = 0.7f;
        /// <summary>A throw leaves a little above where you look, so the stone drops onto the crosshair (degrees).</summary>
        public const float LiftDegrees = 3f;
        /// <summary>Look down at least this far (degrees below level) and the bowling ball is rolled, not thrown.</summary>
        public const float RollLookDown = 25f;

        public const float FootballMaxSpeed = 20f;
        public const float RollMinSpeed = 2f, RollMaxSpeed = 8f;
        public const float BowlMinSpeed = 1.5f, BowlMaxSpeed = 4f;
        /// <summary>A thrown thing at rest this close is picked back up (m).</summary>
        public const float PickupRadius = 1.2f;
        /// <summary>How far ahead of you a rolled ball starts (m).</summary>
        public const float RollStartAhead = 0.6f;

        /// <summary>Speed (m/s) for a wind-up of 0..1: 6 up to 'maxSpeed'.</summary>
        public static float LaunchSpeed(float power01, float maxSpeed) => Mathf.Lerp(MinSpeed, maxSpeed, Mathf.Clamp01(power01));

        /// <summary>The fastest each model goes: the football is heavier and awkward, the rest go as far as an arm can.</summary>
        public static float MaxSpeedFor(string modelId) => modelId != null && modelId.Contains("football") ? FootballMaxSpeed : SpeedCap;

        /// <summary>Energy (J) put into a thrown thing for a wind-up of 0..1: a toss (a tenth of it) up to the full 60 J.</summary>
        public static float EnergyFor(float power01) => ThrowEnergy * Mathf.Lerp(0.1f, 1f, Mathf.Clamp01(power01));

        /// <summary>Speed (m/s) that gives a thing of this mass this much kinetic energy, never above 'cap'.</summary>
        public static float SpeedForEnergy(float mass, float energy, float cap)
        {
            if (mass <= 1e-4f) return cap;
            return Mathf.Min(cap, Mathf.Sqrt(2f * energy / mass));
        }

        /// <summary>The velocity of a throw: 'aim' tipped up by <see cref="LiftDegrees"/>, at 'speed'.</summary>
        public static Vector3 LaunchVelocity(Vector3 aim, float speed)
        {
            aim.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, aim);
            if (right.sqrMagnitude < 1e-6f) return aim * speed; // straight up or down
            return Quaternion.AngleAxis(-LiftDegrees, right.normalized) * aim * speed;
        }

        public static bool IsRoll(float lookDownDegrees) => lookDownDegrees >= RollLookDown;

        /// <summary>Rolled along the floor: 2 to 8 m/s.</summary>
        public static float RollSpeed(float power01) => Mathf.Lerp(RollMinSpeed, RollMaxSpeed, Mathf.Clamp01(power01));

        /// <summary>Heaved from the shoulder, when you aren't looking down: 1.5 to 4 m/s (it weighs 6 kg).</summary>
        public static float OverhandBowlSpeed(float power01) => Mathf.Lerp(BowlMinSpeed, BowlMaxSpeed, Mathf.Clamp01(power01));

        /// <summary>Spin (rad/s) of a ball rolling without slipping along a floor: v / r about the horizontal axis across its path.</summary>
        public static Vector3 RollSpin(Vector3 direction, float speed, float radius)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f || radius <= 1e-4f) return Vector3.zero;
            return Vector3.Cross(Vector3.up, direction.normalized) * (speed / radius);
        }

        /// <summary>How many of a weapon the pouch holds: 12 stones, 3 balls, 1 bowling ball.</summary>
        public static int CapacityFor(string id, WeaponKind kind)
        {
            if (kind == WeaponKind.Rolled || kind == WeaponKind.Spray) return 1;
            return id == "stones" ? 12 : 3;
        }

        /// <summary>Most of one weapon lying in the world at once: twice the pouch.</summary>
        public static int WorldCap(string id, WeaponKind kind) => 2 * CapacityFor(id, kind);

        /// <summary>Stones come in several shapes and are picked at random; the balls are picked in the menu.</summary>
        public static bool PicksShapeAtRandom(string id) => id == "stones";
    }
}
