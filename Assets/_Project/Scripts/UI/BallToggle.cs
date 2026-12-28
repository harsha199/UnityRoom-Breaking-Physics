using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The Balls card's baseball / football switch. Tapping it changes the ball and leaves the menu open.</summary>
    [AddComponentMenu("Rage Room/Ball Toggle (UI)")]
    public class BallToggle : MonoBehaviour, IPointerClickHandler
    {
        public Arsenal arsenal;
        public Text label;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (arsenal == null) return;
            arsenal.BallIsFootball = !arsenal.BallIsFootball;
            Refresh();
        }

        public void Refresh()
        {
            if (label != null && arsenal != null) label.text = "Ball: " + (arsenal.BallIsFootball ? "Football" : "Baseball");
        }
    }
}
