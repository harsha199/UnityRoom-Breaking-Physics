using UnityEngine;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>Small helpers the menu builders share: themed rectangles, labels and buttons (centre anchors, centre origin, y up).</summary>
    internal static class UiScreenBuilder
    {
        internal static UiTheme Theme;
        static Font s_builtin;

        static Font Builtin => s_builtin != null ? s_builtin : (s_builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        internal static Font Display => Theme != null && Theme.display != null ? Theme.display : Builtin;
        internal static Font Body => Theme != null && Theme.body != null ? Theme.body : Builtin;

        internal static readonly Color Ink = new Color(0.95f, 0.95f, 1f, 1f);
        internal static readonly Color Dim = new Color(1f, 1f, 1f, 0.7f);
        internal static readonly Color Backdrop = new Color(0.035f, 0.008f, 0.012f, 0.9f);

        internal static GameObject Canvas(string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return go;
        }

        internal static GameObject Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return go;
        }

        /// <summary>A rectangle that stretches over its parent.</summary>
        internal static GameObject Stretch(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            return go;
        }

        internal static Image Fill(GameObject go, Color colour, bool takesClicks, Sprite sliced = null)
        {
            var image = go.AddComponent<Image>();
            image.color = colour;
            image.raycastTarget = takesClicks;
            if (sliced != null) { image.sprite = sliced; image.type = Image.Type.Sliced; }
            return image;
        }

        internal static Text Label(Transform parent, string name, string text, int size, TextAnchor anchor, Vector2 position, Vector2 box, Color colour, Font font = null)
        {
            GameObject go = Rect(parent, name, position, box);
            var label = go.AddComponent<Text>();
            label.font = font != null ? font : Body;
            label.text = text;
            label.fontSize = size;
            label.alignment = anchor;
            label.color = colour;
            label.raycastTarget = false; // a label never blocks a click meant for what is under it
            return label;
        }

        /// <summary>A themed button: a sliced background and a centred label, with the UiButton behaviour (hover, focus, press, click sound).</summary>
        internal static UiButton Button(Transform parent, string name, string text, Vector2 position, Vector2 size, bool primary = false, int fontSize = 30)
        {
            GameObject go = Rect(parent, name, position, size);
            Sprite sprite = Theme != null ? (primary ? Theme.buttonPrimarySprite : Theme.buttonSprite) : null;
            Image background = Fill(go, Color.white, true, sprite);
            Text label = Label(go.transform, "Label", text, fontSize, TextAnchor.MiddleCenter, Vector2.zero, size - new Vector2(16f, 0f), Ink, Display);
            var button = go.AddComponent<UiButton>();
            button.theme = Theme;
            button.background = background;
            button.label = label;
            return button;
        }
    }
}
