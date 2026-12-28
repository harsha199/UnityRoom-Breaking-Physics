using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The phone's button for putting down what you are holding. It is only there while you hold something.</summary>
    [AddComponentMenu("Rage Room/Drop Button (UI)")]
    public class DropButton : MonoBehaviour, IPointerClickHandler
    {
        public Grabber grabber;

        [Tooltip("The picture shown while something is held.")]
        public Graphic graphic;

        [Tooltip("Hide the button on desktop, where E does it.")]
        public bool mobileOnly = true;

        /// <summary>Set by the phone layout: the button is then always there, and says GRAB while your hands are empty.</summary>
        public Text label;
        public PlayerController player;

        void Update()
        {
            if (label != null)
            {
                string word = grabber != null && grabber.Held != null ? "DROP" : "GRAB";
                if (label.text != word) label.text = word;
                return;
            }
            if (graphic != null) graphic.enabled = grabber != null && grabber.Held != null && (!mobileOnly || Application.isMobilePlatform);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (label != null && player != null && grabber != null && grabber.Held == null) player.Interact();
            else if (grabber != null) grabber.Drop();
        }
    }
}
