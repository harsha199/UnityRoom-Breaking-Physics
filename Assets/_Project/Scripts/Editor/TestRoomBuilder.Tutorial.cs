using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>The tutorial's props and hint panel (Part 3a, Task 4.3). It puts its own plate, bottle and watermelon on a low stand by the start point.</summary>
    public static partial class TestRoomBuilder
    {
        static readonly string[] TutorialItems = { "dinner_plate", "wine_bottle_a", "watermelon" };
        static readonly Dictionary<string, GameObject> s_tutorialSources = new Dictionary<string, GameObject>();

        /// <summary>PlaceLayout calls this for every item it puts in the room: the first plate, bottle and melon are what the tutorial copies.</summary>
        static void RememberForTutorial(string id, GameObject instance)
        {
            if (System.Array.IndexOf(TutorialItems, id) >= 0 && !s_tutorialSources.ContainsKey(id)) s_tutorialSources[id] = instance;
        }

        /// <summary>Null (no tutorial) when the room has no plate, bottle or watermelon to copy, as in a project without the free models.</summary>
        static TutorialRunner BuildTutorial(Transform player, Transform cameraTransform, Arsenal arsenal, Material plywood)
        {
            foreach (string id in TutorialItems)
                if (!s_tutorialSources.TryGetValue(id, out GameObject source) || source == null) return null;

            UiScreenBuilder.Theme = UiThemeBuilder.Ensure();
            GameObject canvasObject = UiScreenBuilder.Canvas("Tutorial", 40);
            canvasObject.AddComponent<HideUnderMenus>();
            var runner = canvasObject.AddComponent<TutorialRunner>();
            runner.arsenal = arsenal;
            runner.player = player;
            runner.lookCamera = cameraTransform;
            runner.plateTemplate = Template(s_tutorialSources["dinner_plate"]);
            runner.bottleTemplate = Template(s_tutorialSources["wine_bottle_a"]);
            runner.melonTemplate = Template(s_tutorialSources["watermelon"]);
            GameObject stand = Box("Tutorial Stand", canvasObject.transform, Vector3.zero, new Vector3(1.6f, 0.8f, 0.5f), plywood, 0.6f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, real: RealMaterial.Plywood);
            stand.SetActive(false);
            runner.standTemplate = stand;

            GameObject panel = UiScreenBuilder.Rect(canvasObject.transform, "Hint", Vector2.zero, new Vector2(1100f, 84f));
            PinToTop(panel, 262f); // below the HUD's top plate, however short the screen
            UiScreenBuilder.Fill(panel, new Color(1f, 1f, 1f, 0.92f), false, UiScreenBuilder.Theme != null ? UiScreenBuilder.Theme.panelSprite : null);
            runner.hintRoot = panel;
            runner.hintText = UiScreenBuilder.Label(panel.transform, "Text", "", 30, TextAnchor.MiddleLeft, new Vector2(-70f, 0f), new Vector2(920f, 80f), UiScreenBuilder.Ink, UiScreenBuilder.Body);
            runner.stepText = UiScreenBuilder.Label(panel.transform, "Step", "", 30, TextAnchor.MiddleRight, new Vector2(470f, 0f), new Vector2(120f, 80f), UiScreenBuilder.Dim, UiScreenBuilder.Display);
            runner.skipButton = UiScreenBuilder.Button(canvasObject.transform, "Skip", "Skip (T)", new Vector2(0f, 150f), new Vector2(240f, UiTheme.MinTouchTarget));
            PinToTop(runner.skipButton.gameObject, 390f);
            return runner;
        }

        static void PinToTop(GameObject go, float centreBelowTop)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -centreBelowTop);
        }

        /// <summary>A prefab copy of a room item for the tutorial to copy again and again. It is an asset, so it is never part of the room itself.</summary>
        static GameObject Template(GameObject source)
        {
            RageRoomSetup.EnsureFolder(Generated + "/Tutorial");
            GameObject copy = Object.Instantiate(source);
            copy.name = "Tutorial " + source.name;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(copy, Generated + "/Tutorial/" + copy.name + ".prefab");
            Object.DestroyImmediate(copy);
            return prefab;
        }

        /// <summary>The damage bill: a tracker with the price list, and the HUD that shows it.</summary>
        static void BuildBill()
        {
            UiScreenBuilder.Theme = UiThemeBuilder.Ensure();
            GameObject canvasObject = UiScreenBuilder.Canvas("Damage Bill", 30);
            canvasObject.AddComponent<HideUnderMenus>();
            var tracker = canvasObject.AddComponent<BillTracker>();
            tracker.pricesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(RageRoomSetup.Root + "/Data/Worlds/prices.json");
            if (tracker.pricesJson == null) Debug.LogWarning("Rage Room: Data/Worlds/prices.json is missing, so the damage bill stays at zero.");
            canvasObject.AddComponent<StreakRunner>().tracker = tracker;
            var hud = canvasObject.AddComponent<BillHud>();
            hud.tracker = tracker;
            HudBuilder.Build(canvasObject, hud, canvasObject.GetComponent<StreakRunner>(),
                GameObject.Find("Player").GetComponentInChildren<SwingController>(), Camera.main);
        }
    }
}
