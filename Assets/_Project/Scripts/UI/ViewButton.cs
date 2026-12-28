using UnityEngine;
using UnityEngine.EventSystems;

namespace RageRoom
{
    /// <summary>The phone's button that changes between first and third person (V on a desktop). The choice is remembered.</summary>
    [AddComponentMenu("Rage Room/View Button (UI)")]
    public sealed class ViewButton : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData eventData) => PlayerView.Toggle();
    }
}
