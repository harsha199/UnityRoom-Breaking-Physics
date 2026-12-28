using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RageRoom
{
    /// <summary>A tap or click target that raises an event: the small buttons of the menus (uGUI's Button needs a sprite state and a navigation set-up the kit does not use).</summary>
    [AddComponentMenu("Rage Room/UI Click")]
    public class UiClick : MonoBehaviour, IPointerClickHandler
    {
        public event Action Clicked;

        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke();
    }
}
