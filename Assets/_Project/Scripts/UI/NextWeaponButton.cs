using UnityEngine;
using UnityEngine.EventSystems;

namespace RageRoom
{
    /// <summary>The phone's button for the next weapon on the rack (the mouse wheel on a desktop).</summary>
    [AddComponentMenu("Rage Room/Next Weapon Button (UI)")]
    public sealed class NextWeaponButton : MonoBehaviour, IPointerClickHandler
    {
        public PlayerController player;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (player != null && player.arsenal != null) player.arsenal.Cycle(1);
        }
    }
}
