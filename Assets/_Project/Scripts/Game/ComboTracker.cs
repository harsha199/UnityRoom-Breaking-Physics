namespace RageRoom
{
    /// <summary>
    /// The break streak: breaks and cuts that follow each other within the window. The HUD shows it and Overdrive charges
    /// faster with it; the damage bill stays the true price. Plain rules, no allocation: the owner calls Tick with game time.
    /// </summary>
    public sealed class ComboTracker
    {
        public const float WindowSeconds = 1.5f;
        static readonly int[] Steps = { 3, 5, 8, 12, 16 };
        static readonly float[] Factors = { 1.5f, 2f, 3f, 4f, 5f };

        float _left, _length = WindowSeconds;

        /// <summary>Longer windows during Overdrive.</summary>
        public float WindowScale { get; set; } = 1f;
        public int Count { get; private set; }
        /// <summary>1 just after a break, 0 when the streak is over.</summary>
        public float Window01 => Count > 0 ? _left / _length : 0f;

        public float Multiplier
        {
            get
            {
                float m = 1f;
                for (int i = 0; i < Steps.Length && Count >= Steps[i]; i++) m = Factors[i];
                return m;
            }
        }

        public void Register()
        {
            Count++;
            _length = WindowSeconds * WindowScale;
            _left = _length;
        }

        public void Tick(float deltaTime)
        {
            if (Count == 0) return;
            _left -= deltaTime;
            if (_left <= 0f) Reset();
        }

        public void Reset()
        {
            Count = 0;
            _left = 0f;
        }
    }
}
