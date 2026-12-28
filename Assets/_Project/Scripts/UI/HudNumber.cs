using UnityEngine;

namespace RageRoom
{
    /// <summary>The damage total under the top of the screen, in big digits.</summary>
    [AddComponentMenu("Rage Room/Hud Number")]
    public sealed class HudNumber : HudMesh
    {
        const float FromTop = 45f, DigitHeight = 44f; // not saved in scenes, so every room gets the same

        public int Value { get; private set; }

        public void Set(int value)
        {
            if (value == Value) return;
            Value = value;
            SetVerticesDirty();
        }

        protected override void Draw()
            => Number(Value, new Vector2(0f, CanvasSize.y * 0.5f - TopInset - FromTop), DigitHeight, 0.5f, Color.white, HudAtlas.Dollar);
    }
}
