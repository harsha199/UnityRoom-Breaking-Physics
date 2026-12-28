using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What you see and hear when something lands in the pool: a big splash (spray and a loud slap) for a hard
    /// entry, a small plop for something set down or dropped gently. Loudness follows the momentum it came in with.
    /// </summary>
    [RequireComponent(typeof(WaterBody))]
    public sealed class PoolFeedback : MonoBehaviour
    {
        [Tooltip("Momentum (kg·m/s) from which an entry is a splash rather than a plop. A 1 kg stone thrown at 2 m/s.")]
        [Min(0f)] public float bigSplash = 1.5f;
        public SoundSet splashSounds;
        public SoundSet plopSounds;
        public ParticleSystem splashEffect;

        public int Splashes { get; private set; }
        public bool LastWasBig { get; private set; }
        public float LastMomentum { get; private set; }
        public int Effects { get; private set; }

        /// <summary>Spray effects at once (a vase shattering over the pool lands all its pieces in one frame), and how
        /// fast that allowance comes back per second. Every entry is still heard; the audio voices limit those.</summary>
        public const int EffectBurst = 3;
        public const float EffectsPerSecond = 6f;

        WaterBody _water;
        float _effectAllowance = EffectBurst, _allowanceTime;

        void OnEnable()
        {
            _water = GetComponent<WaterBody>();
            _water.Splashed += OnSplash;
        }

        void OnDisable()
        {
            if (_water != null) _water.Splashed -= OnSplash;
        }

        void OnSplash(Vector3 at, float momentum)
        {
            Splashes++;
            LastMomentum = momentum;
            LastWasBig = momentum >= bigSplash;
            float loudness = Mathf.Clamp01(0.25f + momentum / (4f * Mathf.Max(0.01f, bigSplash)));
            SoundSet sounds = LastWasBig ? splashSounds : plopSounds;
            if (sounds != null) ImpactAudio.Play(sounds, at, loudness);
            if (!LastWasBig || splashEffect == null) return;
            float now = Time.time;
            _effectAllowance = Mathf.Min(EffectBurst, _effectAllowance + (now - _allowanceTime) * EffectsPerSecond);
            _allowanceTime = now;
            if (_effectAllowance < 1f) return;
            _effectAllowance -= 1f;
            Effects++;
            FxPool.Play(splashEffect, at, Quaternion.LookRotation(Vector3.up));
        }
    }
}
