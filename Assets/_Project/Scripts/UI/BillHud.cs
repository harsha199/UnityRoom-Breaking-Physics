using UnityEngine;

namespace RageRoom
{
    /// <summary>The running damage total at the top. The number counts up on unscaled time; it hides when Show damage bill is off (the total keeps running).</summary>
    [AddComponentMenu("Rage Room/Bill HUD")]
    public sealed class BillHud : MonoBehaviour
    {
        public BillTracker tracker;
        public GameObject root;
        public HudNumber number;
        public float countUpPerSecond = 6f;

        /// <summary>The number on screen (it chases the tracker's total).</summary>
        public float Shown { get; private set; }

        void OnEnable()
        {
            if (tracker != null) tracker.Changed += OnChanged;
        }

        void OnDisable()
        {
            if (tracker != null) tracker.Changed -= OnChanged;
        }

        void OnChanged()
        {
            if (tracker != null && tracker.Total < Shown) { Shown = tracker.Total; Write(); } // cleared: back to zero at once
        }

        void Update()
        {
            bool show = GameSettings.ShowBill;
            if (root != null && root.activeSelf != show) root.SetActive(show);
            if (tracker == null) return;
            float total = tracker.Total;
            if (Shown != total)
            {
                float step = (total - Shown) * Mathf.Min(1f, Time.unscaledDeltaTime * countUpPerSecond);
                Shown = Mathf.Abs(total - Shown) < 0.5f ? total : Shown + step;
            }
            Write();
        }

        void Write()
        {
            if (number != null) number.Set(Mathf.RoundToInt(Shown));
        }
    }
}
