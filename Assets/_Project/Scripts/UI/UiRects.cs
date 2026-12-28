using UnityEngine;

namespace RageRoom
{
    /// <summary>Where a UI element sits, for keyboard focus and for layout checks.</summary>
    public static class UiRects
    {
        /// <summary>
        /// The element's rectangle in its canvas's own space (origin at the canvas centre, y up), for elements whose
        /// ancestors are centred or stretched: the sum of the anchored positions up to the canvas.
        /// </summary>
        public static Rect InCanvas(RectTransform rect)
        {
            Vector2 at = rect.anchoredPosition;
            for (Transform p = rect.parent; p != null && p.GetComponent<Canvas>() == null; p = p.parent)
                if (p is RectTransform parent) at += parent.anchoredPosition;
            return new Rect(at - rect.sizeDelta * 0.5f, rect.sizeDelta);
        }
    }
}
