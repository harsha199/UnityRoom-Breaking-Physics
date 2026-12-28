using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>The hexagon that appears when the Overdrive bar is full. Tap it (Q on a keyboard) to start Overdrive.</summary>
    [AddComponentMenu("Rage Room/Hud Overdrive Button")]
    public sealed class HudOverdriveButton : HudMesh, IPointerDownHandler
    {
        public StreakRunner runner;

        public bool Shown { get; private set; }

        public void OnPointerDown(PointerEventData eventData) => Press();

        public bool Press() => runner != null && runner.StartOverdrive();

        void Update()
        {
            bool shown = runner != null && runner.Overdrive.Ready;
            Keyboard keyboard = Keyboard.current;
            if (shown && keyboard != null && keyboard.qKey.wasPressedThisFrame && !MenuState.AnyOpen) Press();
            if (shown != Shown) raycastTarget = shown; // hidden, it must not stop a finger looking around
            if (shown || Shown) SetVerticesDirty();
            Shown = shown;
        }

        protected override void Draw()
        {
            if (!Shown) return;
            // drawn round this rect's own centre, which its pivot keeps in the middle
            float beat = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 7f);
            Quad(HudAtlas.Glow, Vector2.zero, 320f * beat, 320f * beat, Fade(pink, 0.45f));
            Quad(HudAtlas.Hex, Vector2.zero, 200f * beat, 200f * beat, pink);
        }
    }
}
