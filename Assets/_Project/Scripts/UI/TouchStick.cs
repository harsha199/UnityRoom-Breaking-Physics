using UnityEngine;

namespace RageRoom
{
    /// <summary>The walking stick: a liquid ring that comes to the thumb, with a knob that follows it.</summary>
    [AddComponentMenu("Rage Room/Touch Stick")]
    public sealed class TouchStick : MonoBehaviour
    {
        public PlayerController player;

        /// <summary>Where the knob is from the middle, canvas units.</summary>
        public Vector2 Knob { get; private set; }

        RectTransform _knob;
        Vector2 _rest;
        bool _held;

        void Start()
        {
            float size = ((RectTransform)transform).sizeDelta.x;
            var middle = new Vector2(0.5f, 0.5f);
            LiquidPanel.Add(transform, "Base", LiquidPanel.Kind.Round, middle, Vector2.zero, new Vector2(size, size), 0.3f);
            _knob = (RectTransform)LiquidPanel.Add(transform, "Knob", LiquidPanel.Kind.Round, middle, Knob, new Vector2(size * 0.45f, size * 0.45f), 0.85f).transform;
        }

        void Update()
        {
            if (player == null) return;
            var rect = (RectTransform)transform;
            bool held = player.StickHeld;
            if (held && !_held) _rest = rect.anchoredPosition;
            if (held) rect.position = player.StickOrigin; // an overlay canvas: screen pixels
            else if (_held) rect.anchoredPosition = _rest;
            _held = held;

            Knob = held ? player.StickValue * (rect.sizeDelta.x * 0.5f) : Vector2.zero;
            if (_knob != null) _knob.anchoredPosition = Knob;
        }
    }
}
