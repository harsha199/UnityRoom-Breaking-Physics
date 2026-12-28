using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The plate at the top and the Overdrive bar on it: 20 slanted segments that fill, throb when full and drain while active.</summary>
    [AddComponentMenu("Rage Room/Hud Console")]
    public sealed class HudConsole : HudMesh
    {
        const int Segments = 20;
        /// <summary>The plate, a quarter of the size it first was, so the room gets the screen.</summary>
        public const float Width = 380f, Height = 103f;

        public StreakRunner runner;
        public Text label;

        /// <summary>Segments lit now.</summary>
        public int Lit { get; private set; } = -1;
        int _state = -1;

        /// <summary>The two words on the plate are saved in the scenes, so their size and place are set here, for every room.</summary>
        protected override void Start()
        {
            base.Start();
            foreach (HudMesh view in FindObjectsByType<HudMesh>(FindObjectsSortMode.None))
            {
                view.pink = LiquidPanel.Red;
                view.cyan = new Color(1f, 0.42f, 0.34f, 1f);
                view.SetVerticesDirty();
            }
            // behind this drawing and the words: the frame, and the tube that fills with Overdrive
            var top = new Vector2(0.5f, 1f);
            float notch = TopInset;
            var frame = LiquidPanel.Add(transform.parent, "Damage Frame", LiquidPanel.Kind.Panel, top, new Vector2(0f, -notch - Height * 0.5f), new Vector2(Width, Height), 0.18f);
            var tube = LiquidPanel.Add(transform.parent, "Overdrive Tube", LiquidPanel.Kind.Tube, top, new Vector2(0f, -notch - 74f), new Vector2(264f, 14f), 0f);
            frame.transform.SetSiblingIndex(transform.GetSiblingIndex());
            tube.transform.SetSiblingIndex(transform.GetSiblingIndex());
            _tube = tube;
            Place(label, -91f);
            Transform word = transform.parent != null ? transform.parent.Find("Damage Word") : null;
            if (word != null) Place(word.GetComponent<Text>(), -14f);
        }

        static void Place(Text text, float fromTop)
        {
            if (text == null) return;
            text.fontSize = 17;
            ((RectTransform)text.transform).anchoredPosition = new Vector2(0f, fromTop);
        }

        LiquidPanel _tube;

        void Update()
        {
            if (runner == null) return;
            OverdriveMeter meter = runner.Overdrive;
            if (_tube != null) _tube.SetLevel(meter.Charge01);
            int lit = Mathf.FloorToInt(meter.Charge01 * Segments + 0.001f);
            int state = meter.Active ? 2 : meter.Ready ? 1 : 0;
            if (state != _state && label != null)
                label.text = state == 2 ? "OVERDRIVE ACTIVE" : state == 1 ? "OVERDRIVE READY" : "OVERDRIVE";
            if (lit != Lit || state != _state || state == 1)
            {
                Lit = lit;
                _state = state;
                SetVerticesDirty();
            }
        }

        protected override void Draw()
        {
            // the frame and the tube are LiquidPanels: nothing left to draw but the glow when Overdrive is up
            if (_state == 0) return;
            float top = CanvasSize.y * 0.5f - TopInset;
            float throb = _state == 1 ? 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 8f) : 1f;
            Quad(HudAtlas.Glow, new Vector2(0f, top - 74f), 330f, 46f, Fade(pink, 0.45f * throb));
        }
    }
}
