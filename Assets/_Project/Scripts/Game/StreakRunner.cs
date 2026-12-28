using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Runs the streak and Overdrive from what happens in the room. The HUD reads Combo and Overdrive and calls
    /// StartOverdrive; nothing here draws. Game time, so freeze frames and slow motion do not eat the streak window.
    /// </summary>
    [AddComponentMenu("Rage Room/Streak Runner")]
    public sealed class StreakRunner : MonoBehaviour
    {
        public BillTracker tracker;

        public ComboTracker Combo { get; } = new ComboTracker();
        public OverdriveMeter Overdrive { get; } = new OverdriveMeter();
        readonly PlayIntensity _intensity = new PlayIntensity();

        void OnEnable()
        {
            if (tracker != null) tracker.Added += OnAdded;
            MeleeWeapon.AnyStruck += OnStruck;
            BillTracker.ResetRequested += ResetAll;
        }

        void OnDisable()
        {
            if (tracker != null) tracker.Added -= OnAdded;
            MeleeWeapon.AnyStruck -= OnStruck;
            BillTracker.ResetRequested -= ResetAll;
            MeleeWeapon.HitScale = 1f;
            PlayIntensity.Now = 0f;
        }

        void OnAdded(Breakable item, float price, Vector3 at)
        {
            Combo.Register();
            _intensity.Broke();
            Overdrive.AddBreak(price, Combo.Multiplier);
        }

        /// <summary>Touches closer together than this are one blow: a swing through a shattering item strikes many shards.</summary>
        const float HitGap = 0.25f;
        float _nextHit;

        void OnStruck(MeleeHit hit) => CountHit();

        public void CountHit()
        {
            if (Time.time < _nextHit) return;
            _nextHit = Time.time + HitGap;
            Overdrive.AddHit();
        }

        public bool StartOverdrive()
        {
            if (!Overdrive.TryStart()) return false;
            Apply();
            return true;
        }

        void Update()
        {
            Combo.Tick(Time.deltaTime);
            Overdrive.Tick(Time.deltaTime);
            PlayIntensity.Now = _intensity.Tick(Time.deltaTime, Combo.Count, Overdrive.Active);
            Apply();
        }

        void Apply()
        {
            Combo.WindowScale = Overdrive.Active ? OverdriveMeter.WindowScale : 1f;
            MeleeWeapon.HitScale = Overdrive.Active ? OverdriveMeter.Strength : 1f;
        }

        public void ResetAll()
        {
            Combo.Reset();
            Overdrive.Reset();
            _intensity.Reset();
            _nextHit = 0f;
            Apply();
        }
    }
}
