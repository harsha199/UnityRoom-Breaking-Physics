using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The phone's weapons button: opens the weapon menu (a keyboard has Tab).</summary>
    [AddComponentMenu("Rage Room/Menu Button (UI)")]
    public class MenuButton : MonoBehaviour, IPointerClickHandler
    {
        public WeaponMenu menu;

        [Tooltip("The picture shown while the button can be used.")]
        public Graphic graphic;

        [Tooltip("Hide the button on desktop, where Tab does it.")]
        public bool mobileOnly = true;

        void Update()
        {
            if (graphic != null) graphic.enabled = menu != null && menu.available && (!mobileOnly || Application.isMobilePlatform);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (menu == null) return;
            if (menu.IsOpen) menu.Close();
            else menu.Open();
        }
    }
}
