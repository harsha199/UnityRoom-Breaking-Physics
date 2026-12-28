using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// What sits around the aim: the crosshair (a white cross on a hit, pink on a break), the streak's closing ring and
    /// multiplier, the streak count with its rank, and the wind-up ring round the swing button.
    /// </summary>
    [AddComponentMenu("Rage Room/Hud Combat")]
    public sealed class HudCombat : HudMesh
    {
        const float MarkSeconds = 0.22f, PunchSeconds = 0.18f;
        static readonly int[] RankAt = { 2, 5, 8, 12, 16 };
        static readonly string[] Ranks = { "CRACKED", "WRECKED", "BRUTAL", "SAVAGE", "TOTAL LOSS" };

        public StreakRunner runner;
        public SwingController swing;
        public RectTransform swingButton;
        public Text rank;

        float _markUntil = float.NegativeInfinity, _punchUntil = float.NegativeInfinity;
        bool _markBroke;
        bool _drawn = true; // the mesh last built holds more than the dot, so it has to be built again
        int _count, _rank = -1;

        protected override void OnEnable()
        {
            base.OnEnable();
            ImpactFeel.Felt += OnFelt;
        }

        protected override void OnDisable()
        {
            ImpactFeel.Felt -= OnFelt;
            base.OnDisable();
        }

        void OnFelt(HitSignal hit)
        {
            _markUntil = Time.unscaledTime + MarkSeconds;
            _markBroke = hit.broke;
        }

        void Update()
        {
            int count = runner != null ? runner.Combo.Count : 0;
            if (count > _count) _punchUntil = Time.unscaledTime + PunchSeconds;
            _count = count;
            int rankNow = -1;
            for (int i = 0; i < RankAt.Length && count >= RankAt[i]; i++) rankNow = i;
            if (rankNow != _rank && rank != null)
            {
                _rank = rankNow;
                rank.text = rankNow < 0 ? "" : Ranks[rankNow];
                if (rankNow > 0) Haptics.Impact(0.35f, 0.8f);
            }
            bool busy = count > 0 || Time.unscaledTime < _markUntil || (swing != null && swing.IsCharging);
            // Until a mesh without them has been built: a hit felt after this ran can be drawn the same frame.
            if (busy || _drawn) SetVerticesDirty();
        }

        protected override void Draw()
        {
            float now = Time.unscaledTime;
            Vector2 size = CanvasSize;

            // the crosshair
            Quad(HudAtlas.Disc, Vector2.zero, 11f, 11f, new Color(1f, 1f, 1f, 0.85f));
            float mark = Mathf.Clamp01((_markUntil - now) / MarkSeconds);
            _drawn = mark > 0f || _count > 0 || (swing != null && swing.IsCharging);
            if (mark > 0f)
            {
                Color c = Fade(_markBroke ? pink : Color.white, mark);
                float out_ = 24f + (1f - mark) * (_markBroke ? 30f : 14f);
                for (int k = 0; k < 4; k++)
                {
                    float a = 45f + 90f * k;
                    var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                    Quad(HudAtlas.Slash, dir * out_, _markBroke ? 46f : 34f, 9f, c, a);
                }
            }

            // wind-up, round the swing button wherever the layout put it
            if (swing != null && swing.IsCharging && swingButton != null)
            {
                Vector2 anchor = new Vector2((swingButton.anchorMin.x - 0.5f) * size.x, (swingButton.anchorMin.y - 0.5f) * size.y);
                Vector2 pivot = swingButton.pivot, extent = swingButton.sizeDelta;
                Vector2 centre = anchor + swingButton.anchoredPosition + new Vector2((0.5f - pivot.x) * extent.x, (0.5f - pivot.y) * extent.y);
                Ring(centre, 138f, 10f, swing.Charge01, pink);
            }

            if (_count < 1 || runner == null) return;
            ComboTracker combo = runner.Combo;
            Ring(Vector2.zero, 70f, 6f, combo.Window01, Fade(cyan, 0.9f));
            float multiplier = combo.Multiplier;
            if (multiplier > 1f)
            {
                var at = new Vector2(96f, 46f);
                float width = Number((int)multiplier, at, 56f, 0f, cyan, HudAtlas.Times);
                if (multiplier % 1f > 0.1f) // x1.5
                {
                    Quad(HudAtlas.Dot, at + new Vector2(width + 6f, 0f), 18f, 56f, cyan);
                    Number(5, at + new Vector2(width + 12f, 0f), 56f, 0f, cyan);
                }
            }
            if (_count < 2) return;
            float punch = Mathf.Clamp01((_punchUntil - now) / PunchSeconds);
            var corner = new Vector2(-size.x * 0.5f + LeftInset + 40f, size.y * 0.5f - TopInset - 290f);
            Quad(HudAtlas.Glow, corner + new Vector2(90f, 0f), 340f, 220f, Fade(pink, 0.18f + 0.3f * punch));
            Number(_count, corner, 180f * (1f + 0.25f * punch), 0f, Color.Lerp(Color.white, pink, punch));
        }
    }
}
