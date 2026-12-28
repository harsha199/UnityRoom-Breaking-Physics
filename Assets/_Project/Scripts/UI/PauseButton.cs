using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The red MENU button, top right, on every device (a keyboard also has Esc, a pad Start).</summary>
    [AddComponentMenu("Rage Room/Pause Button (UI)")]
    public sealed class PauseButton : MonoBehaviour, IPointerClickHandler
    {
        public PauseMenu pause;

        [Tooltip("The picture that takes the touch; its sprite is the two bars.")]
        public Graphic graphic;

        GameObject _look;

        void Start()
        {
            var size = ((RectTransform)transform).sizeDelta;
            var look = new GameObject("Look", typeof(RectTransform));
            look.transform.SetParent(transform, false);
            _look = look;
            var rect = (RectTransform)look.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            LiquidPanel.Add(rect, "Face", LiquidPanel.Kind.Round, new Vector2(0.5f, 0.5f), Vector2.zero, size * 1.2f, 0.85f);

            // a child draws over its parent, so the bars and the word sit above the face
            var own = graphic as Image;
            if (own != null)
            {
                var bars = Child(rect, "Bars", new Vector2(0f, size.y * 0.14f), size * 0.5f).AddComponent<Image>();
                bars.sprite = own.sprite;
                bars.raycastTarget = false;
                own.color = Color.clear; // still takes the touch
            }
            Text styled = pause != null ? pause.GetComponentInChildren<Text>(true) : null;
            var word = Child(rect, "Word", new Vector2(0f, -size.y * 0.24f), new Vector2(size.x * 1.2f, 36f)).AddComponent<Text>();
            word.font = styled != null ? styled.font : null;
            word.text = "MENU";
            word.fontSize = 28;
            word.alignment = TextAnchor.MiddleCenter;
            word.color = Color.white;
            word.raycastTarget = false;
        }

        static GameObject Child(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
            return go;
        }

        void Update()
        {
            bool show = pause != null && !pause.IsOpen;
            if (graphic != null) graphic.enabled = show;
            if (_look != null) _look.SetActive(show);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (pause != null) pause.Open();
        }
    }
}
