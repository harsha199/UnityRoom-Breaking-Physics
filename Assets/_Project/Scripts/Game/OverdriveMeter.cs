using System;

namespace RageRoom
{
    /// <summary>The Overdrive meter: hits and breaks fill it, the player starts it when full, and it drains while active.</summary>
    public sealed class OverdriveMeter
    {
        public const float Seconds = 8f, HitGain = 0.03f, BreakGain = 0.032f, BreakGainMax = 0.05f, PricePerFull = 6000f;
        /// <summary>While active, a hit counts as this many times its strength, and the streak window is this much longer.</summary>
        public const float Strength = 2f, WindowScale = 1.6f;

        public float Charge01 { get; private set; }
        public bool Active { get; private set; }
        public bool Ready => !Active && Charge01 >= 1f;

        public void AddHit() => Add(HitGain);

        public void AddBreak(float price, float multiplier) => Add(Math.Min(BreakGain + price / PricePerFull, BreakGainMax) * multiplier);

        void Add(float share)
        {
            if (Active) return;
            Charge01 = Math.Min(1f, Charge01 + share);
            if (Charge01 > 0.9999f) Charge01 = 1f; // thirty-odd float steps must still add up to full
        }

        public bool TryStart()
        {
            if (!Ready) return false;
            Active = true;
            return true;
        }

        public void Tick(float deltaTime)
        {
            if (!Active) return;
            Charge01 -= deltaTime / Seconds;
            if (Charge01 <= 0f) Reset();
        }

        public void Reset()
        {
            Charge01 = 0f;
            Active = false;
        }
    }
}
