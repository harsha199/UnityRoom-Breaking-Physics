using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What a weapon's model says about how it swings and hits (spec §6.6): the moment of inertia about the grip, the mass
    /// the blow carries at the contact (I ÷ r²), how long the swing takes, and the menu's bars. Pure arithmetic.
    /// </summary>
    public static class WeaponPhysics
    {
        /// <summary>3.2's bat: a full-power swing takes <c>SwingController.fastestSwing</c> (0.18 s) at time scale 1.</summary>
        public const float BatSwingSeconds = 0.18f;

        /// <summary>The baseball bat model's moment of inertia about its grip (kg·m²): the swing time is measured against it.</summary>
        public const float BatGripInertia = 0.339f;

        /// <summary>How far the bat's sweet spot is from its grip (m).</summary>
        public const float BatSweetRadius = 0.626f;

        /// <summary>The bat's speed at its sweet spot in a full swing (m/s), the figure the Bullet checks use (spec §6.13).</summary>
        public const float BatTipSpeed = 17f;

        /// <summary>The swing time grows as (I / I_bat)^0.35, kept within this range of the bat's.</summary>
        public const float MinSwingFactor = 0.6f, MaxSwingFactor = 2.2f, SwingExponent = 0.35f;

        /// <summary>A blow closer to the grip than this counts as at this distance, so the mass stays finite.</summary>
        public const float MinRadius = 0.15f;

        /// <summary>The arm adds this much to a weapon's reach (m).</summary>
        public const float ArmLength = 0.6f;

        /// <summary>A throw's wind-up (spec §6.7: power rises over 0.7 s).</summary>
        public const float ThrowWindUpSeconds = 0.7f;

        /// <summary>Speed a hand gives a thrown stone or ball at full power (spec §6.7), and a bowler's roll.</summary>
        public const float ThrowSpeed = 24f, RollSpeed = 8f;

        /// <summary>Throw energy for a heavy object (spec §6.7): J.</summary>
        public const float HeavyThrowEnergy = 60f;

        /// <summary>The impulse (Ns) of this weapon's own full swing into something solid: mass at the sweet spot, its speed, and the bounce.</summary>
        public static float FullSwingImpulse(float gripInertia, float radius, float restitution)
            => gripInertia <= 0f ? 0f : EffectiveMass(gripInertia, radius) * SweetSpeed(gripInertia, Mathf.Max(radius, MinRadius)) * (1f + restitution);

        /// <summary>The axis a weapon swings about: sideways to its head, so across the thinner of its two horizontal sizes.</summary>
        public static Vector3 SwingAxis(Vector3 modelSize) => modelSize.x <= modelSize.z ? Vector3.right : Vector3.forward;

        /// <summary>Moment of inertia (kg·m²) of a body about the line through <paramref name="grip"/> along <paramref name="swingAxis"/>.</summary>
        public static float GripInertia(MassProperties p, Vector3 grip, Vector3 swingAxis) => p.MomentAbout(grip, swingAxis);

        /// <summary>The mass a blow carries at distance <paramref name="r"/> from the grip: I / r².</summary>
        public static float EffectiveMass(float gripInertia, float r)
        {
            float d = Mathf.Max(r, MinRadius);
            return gripInertia / (d * d);
        }

        /// <summary>How much longer (or shorter) than the bat's swing and wind-up this inertia takes.</summary>
        public static float SwingTimeFactor(float gripInertia)
        {
            float ratio = Mathf.Max(0f, gripInertia) / BatGripInertia;
            return Mathf.Clamp(Mathf.Pow(ratio, SwingExponent), MinSwingFactor, MaxSwingFactor);
        }

        /// <summary>Seconds for a full-power swing.</summary>
        public static float SwingDuration(float gripInertia) => BatSwingSeconds * SwingTimeFactor(gripInertia);

        /// <summary>Speed of the sweet spot in a full swing: the bat's angular speed scaled to this duration, times the radius.</summary>
        static float SweetSpeed(float gripInertia, float r) => BatTipSpeed * (r / BatSweetRadius) * (BatSwingSeconds / SwingDuration(gripInertia));

        /// <summary>
        /// Fills each weapon's three menu bars from its physics, each scaled so the best weapon of all fills its bar:
        /// power is ½·m_eff·v² at the sweet spot (a thrown thing: ½·m·v² at its release speed), speed is 1 / the swing
        /// time (a thrown thing: its wind-up), reach is the sweet-spot distance plus the arm (a thrown thing flies across
        /// the room, so it takes the full bar).
        /// </summary>
        public static void MenuStats(IList<WeaponDef> all)
        {
            int n = all.Count;
            var power = new float[n];
            var speed = new float[n];
            var reach = new float[n];
            float maxPower = 1e-6f, maxSpeed = 1e-6f, maxReach = 1e-6f;
            for (int i = 0; i < n; i++)
            {
                WeaponDef w = all[i];
                if (w.gripInertia > 0f)
                {
                    float r = Mathf.Max((w.sweetSpot - w.grip).magnitude, MinRadius);
                    float v = SweetSpeed(w.gripInertia, r);
                    power[i] = 0.5f * EffectiveMass(w.gripInertia, r) * v * v;
                    speed[i] = 1f / SwingDuration(w.gripInertia);
                    reach[i] = r + ArmLength;
                    maxReach = Mathf.Max(maxReach, reach[i]);
                }
                else
                {
                    float v = w.kind == WeaponKind.Rolled ? RollSpeed
                            : w.kind == WeaponKind.Spray ? Mathf.Sqrt(2f * HeavyThrowEnergy / Mathf.Max(w.mass, 0.01f))
                            : ThrowSpeed;
                    power[i] = 0.5f * w.mass * v * v;
                    speed[i] = 1f / ThrowWindUpSeconds;
                    reach[i] = -1f; // set below
                }
                maxPower = Mathf.Max(maxPower, power[i]);
                maxSpeed = Mathf.Max(maxSpeed, speed[i]);
            }
            // Thrown weapons reach as far as the longest swung one (they are bars on one card, not metres).
            for (int i = 0; i < n; i++) if (reach[i] < 0f) reach[i] = maxReach;
            Spread(all, power, (w, v) => w.power01 = v);
            Spread(all, speed, (w, v) => w.speed01 = v);
            Spread(all, reach, (w, v) => w.reach01 = v);
        }

        /// <summary>The shortest bar a stat shows: every weapon has some of each.</summary>
        public const float MinBar = 0.15f;

        /// <summary>
        /// Scales one stat across the arsenal from MinBar (the least) to 1 (the most), keeping its order. Divided by the
        /// maximum alone, the bars of most weapons looked the same (4.0 play-test): reach ran only 0.53–1.
        /// </summary>
        static void Spread(IList<WeaponDef> all, float[] values, System.Action<WeaponDef, float> set)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float v in values) { lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); }
            for (int i = 0; i < values.Length; i++)
                set(all[i], hi - lo < 1e-9f ? 1f : Mathf.Lerp(MinBar, 1f, (values[i] - lo) / (hi - lo)));
        }
    }
}
