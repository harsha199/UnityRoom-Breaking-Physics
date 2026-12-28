using UnityEngine;

namespace RageRoom
{
    /// <summary>On a HUD canvas: stops drawing it while a menu is open (see <see cref="MenuState"/>). Only the drawing
    /// stops; whatever runs on the canvas (the tutorial, the bill) keeps running.</summary>
    [AddComponentMenu("Rage Room/Hide Under Menus (UI)")]
    [RequireComponent(typeof(Canvas))]
    public sealed class HideUnderMenus : MonoBehaviour
    {
        Canvas _canvas;

        void OnEnable()
        {
            _canvas = GetComponent<Canvas>();
            MenuState.Changed += Apply;
            Apply();
        }

        void OnDisable()
        {
            MenuState.Changed -= Apply;
            if (_canvas != null) _canvas.enabled = true;
        }

        void Apply()
        {
            if (_canvas != null) _canvas.enabled = !MenuState.AnyOpen;
        }
    }
}
