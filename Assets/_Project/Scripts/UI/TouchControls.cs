using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// The phone's layout: a floating stick bottom left, and round buttons in an arc about the hit button bottom right.
    /// Built as the room starts, on top of what the scene has, so every room gets it. TouchLayout then mirrors it.
    /// </summary>
    public static class TouchControls
    {
        /// <summary>Show the phone's controls on a desktop too (for pictures and tests).</summary>
        public static bool ForceShow;

        public static void Build(Transform canvas)
        {
            if (!Application.isMobilePlatform && !ForceShow) return;
            PlayerController player = Object.FindFirstObjectByType<PlayerController>();
            if (player == null) return;

            Transform weapons = canvas.Find("Weapons Button");
            Text styled = weapons != null ? weapons.GetComponentInChildren<Text>(true) : null;
            Font font = styled != null ? styled.font : null;

            var stick = New(canvas, "Move Stick", new Vector2(0f, 0f), new Vector2(260f, 240f), 260f);
            var pad = stick.gameObject.AddComponent<TouchStick>();
            pad.player = player;

            Place(canvas.Find("Swing Button"), new Vector2(-220f, 220f), 240f, "HIT", font);
            Transform drop = canvas.Find("Drop Button");
            Place(drop, new Vector2(-435f, 150f), 140f, "GRAB", font);
            if (drop != null)
            {
                var button = drop.GetComponent<DropButton>();
                button.player = player;
                button.label = drop.Find("Word").GetComponent<Text>();
            }
            Place(weapons, new Vector2(-215f, 455f), 140f, "WEAPONS", font);

            var next = New(canvas, "Next Button", new Vector2(1f, 0f), new Vector2(-420f, 345f), 140f);
            next.gameObject.AddComponent<Image>().color = Color.clear;
            next.gameObject.AddComponent<NextWeaponButton>().player = player;
            Place(next, new Vector2(-420f, 345f), 140f, "NEXT", font);

            if (PlayerView.Current != null) // the room has a character to look at
            {
                var view = New(canvas, "View Button", new Vector2(1f, 0f), new Vector2(-620f, 150f), 120f);
                view.gameObject.AddComponent<Image>().color = Color.clear;
                view.gameObject.AddComponent<ViewButton>();
                Place(view, new Vector2(-620f, 150f), 120f, "VIEW", font);
            }

            Transform over = canvas.Find("Overdrive Button");
            if (over != null) ((RectTransform)over).anchoredPosition = new Vector2(-610f, 330f);
        }

        static RectTransform New(Transform parent, string name, Vector2 anchor, Vector2 at, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = new Vector2(size, size);
            return rect;
        }

        /// <summary>A round button at 'at' from the bottom right: a see-through face, a rim and one word.</summary>
        static void Place(Transform button, Vector2 at, float size, string word, Font font)
        {
            if (button == null) return;
            var rect = (RectTransform)button;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = new Vector2(size, size);
            var image = button.GetComponent<Image>();
            if (image != null) image.color = Color.clear; // still takes the touch

            for (int i = button.childCount - 1; i >= 0; i--) button.GetChild(i).gameObject.SetActive(false);
            LiquidPanel.Add(button, "Face", LiquidPanel.Kind.Round, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), word == "HIT" ? 0.55f : 0.4f);

            var label = New(button, "Word", new Vector2(0.5f, 0.5f), Vector2.zero, size).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = word;
            label.fontSize = word == "HIT" ? 52 : 26;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(1f, 1f, 1f, 0.9f);
            label.raycastTarget = false;
        }
    }
}
