using UnityEngine;
using UnityEngine.EventSystems;

namespace RageRoom
{
    /// <summary>
    /// On-screen swing button for touch screens: press and hold to wind up, let go to swing (or to throw).
    /// While you hold it you can drag the same thumb to keep aiming, as in most mobile first-person games.
    /// </summary>
    [AddComponentMenu("Rage Room/Swing Button (UI)")]
    public class SwingButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public SwingController swing;

        [Tooltip("Optional: the same button winds up and lets go of a throw when you hold a stone, a ball or the bowling ball.")]
        public ThrowController throwing;

        [Tooltip("Optional: while you hold something, the button winds up and throws it.")]
        public Grabber grabbing;

        [Tooltip("Optional: with the extinguisher in your hands, the button sprays.")]
        public Extinguisher spraying;

        [Tooltip("Optional: lets you turn the view by dragging while you hold the button.")]
        public PlayerController player;

        [Tooltip("Hide the button on desktop, where the mouse is used instead. Unity's Device Simulator counts as mobile.")]
        public bool mobileOnly = true;

        void Start()
        {
            if (mobileOnly && !Application.isMobilePlatform) gameObject.SetActive(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (grabbing != null && grabbing.Held != null) grabbing.BeginWindup();
            else if (spraying != null && spraying.IsActive && !spraying.IsEmpty) spraying.BeginSpray();
            else if (throwing != null && throwing.HoldsThrowable) throwing.BeginWindup();
            else if (swing != null) swing.BeginCharge();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (grabbing != null && grabbing.IsWindingUp) grabbing.Release();
            if (spraying != null && spraying.IsSpraying) spraying.EndSpray();
            if (throwing != null && throwing.IsWindingUp) throwing.Release();
            if (swing != null) swing.Release();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            // Without this, the first few millimetres of thumb movement are ignored.
            eventData.useDragThreshold = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (player != null) player.AddLook(eventData.delta);
        }
    }
}
