using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>Builds the game screen's HUD (both rooms use it): the console, damage number, crosshair and streak on the bill's canvas, effects above it.</summary>
    public static class HudBuilder
    {
        const string AtlasPath = "/Art/UI/hud_atlas.png";

        public static Texture2D Atlas()
        {
            string path = RageRoomSetup.Root + AtlasPath;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.mipmapEnabled || !importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp))
            {
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (atlas == null) Debug.LogWarning("Rage Room: " + path + " is missing, so the HUD has no pictures.");
            return atlas;
        }

        public static void Build(GameObject billCanvas, BillHud bill, StreakRunner runner, SwingController swing, Camera view)
        {
            Texture2D atlas = Atlas();
            var console = View<HudConsole>(billCanvas.transform, "Console", atlas);
            console.runner = runner;
            console.label = Words(billCanvas.transform, "Overdrive Label", "OVERDRIVE", 26, new Vector2(0.5f, 1f), new Vector2(0f, -182f), TextAnchor.MiddleCenter);
            Words(billCanvas.transform, "Damage Word", "DAMAGE", 28, new Vector2(0.5f, 1f), new Vector2(0f, -30f), TextAnchor.MiddleCenter);

            var number = View<HudNumber>(billCanvas.transform, "Bill", atlas);
            bill.root = number.gameObject;
            bill.number = number;

            var combat = View<HudCombat>(billCanvas.transform, "Combat", atlas);
            combat.runner = runner;
            combat.swing = swing;
            GameObject touch = GameObject.Find("Touch UI");
            Transform button = touch != null ? touch.transform.Find("Swing Button") : null;
            combat.swingButton = button as RectTransform;
            combat.rank = Words(billCanvas.transform, "Rank", "", 58, new Vector2(0f, 1f), new Vector2(250f, -410f), TextAnchor.MiddleLeft);

            GameObject fxCanvas = UiScreenBuilder.Canvas("HUD Fx", 31);
            fxCanvas.AddComponent<HideUnderMenus>();
            var fx = View<HudFx>(fxCanvas.transform, "Effects", atlas);
            fx.tracker = bill.tracker;
            fx.view = view;
            fx.names = new Text[8];
            for (int i = 0; i < fx.names.Length; i++)
                fx.names[i] = Words(fxCanvas.transform, "Broken Name " + i, "", 30, new Vector2(0.5f, 0.5f), Vector2.zero, TextAnchor.MiddleCenter);

            if (touch != null) // a direct child of the touch canvas, so the left-handed mirror moves it with the others
            {
                var go = new GameObject("Overdrive Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(HudOverdriveButton));
                go.transform.SetParent(touch.transform, false);
                var rect = go.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(-292f, 430f);
                rect.sizeDelta = new Vector2(200f, 200f);
                var over = go.GetComponent<HudOverdriveButton>();
                over.atlas = atlas;
                over.runner = runner;
                over.raycastTarget = false;
            }
        }

        /// <summary>A drawing that covers the whole screen and never takes a touch.</summary>
        static T View<T>(Transform parent, string name, Texture2D atlas) where T : HudMesh
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var view = go.GetComponent<T>();
            view.atlas = atlas;
            view.raycastTarget = false;
            return view;
        }

        static Text Words(Transform parent, string name, string words, int size, Vector2 anchor, Vector2 at, TextAnchor align)
        {
            Text label = UiScreenBuilder.Label(parent, name, words, size, align, Vector2.zero, new Vector2(420f, size + 16f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            var rect = label.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(align == TextAnchor.MiddleLeft ? 0f : 0.5f, 0.5f);
            rect.anchoredPosition = at;
            label.raycastTarget = false;
            return label;
        }
    }
}
