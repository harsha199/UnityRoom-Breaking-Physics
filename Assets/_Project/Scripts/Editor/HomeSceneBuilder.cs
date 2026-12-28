using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds the MainMenu scene: the home screen over a slowly panning picture of the Neon Room, with Settings, Credits and the
    /// loading screen. "Tools > Rage Room > 2. Create Test Room Scene" builds it too, and puts it first in Build Settings.
    /// </summary>
    public static class HomeSceneBuilder
    {
        public const string ScenePath = RageRoomSetup.Root + "/Scenes/MainMenu.unity";
        public const string WorldsPath = RageRoomSetup.Root + "/Data/Worlds/worlds.json";

        const float MenuX = -480f, ButtonWidth = 520f, Step = 144f;
        const float CardX = 430f;

        /// <summary>Make the scene, save it and list it first in Build Settings. The new scene is left open.</summary>
        public static void Build()
        {
            RageRoomSetup.SetupProject(false);
            RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Scenes");
            UiTheme theme = UiThemeBuilder.Ensure();
            UiScreenBuilder.Theme = theme;
            Credits credits = RageRoomSetup.EnsureCredits(out _);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0; // the screens are all UI
            cameraObject.AddComponent<AudioListener>();

            GameObject canvasObject = UiScreenBuilder.Canvas("Home", 10);
            var home = canvasObject.AddComponent<HomeScreen>();
            home.worldsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(WorldsPath);
            if (home.worldsJson == null) Debug.LogWarning("Rage Room: " + WorldsPath + " is missing, so the home screen has no world to start.");

            // The picture: two layers wider than any screen, panned against each other, under a dark veil.
            home.backLayer = Picture(canvasObject.transform, "Room Far", "room_still");
            home.frontLayer = Picture(canvasObject.transform, "Room Near", "room_still_front");
            GameObject veil = UiScreenBuilder.Stretch(canvasObject.transform, "Scrim");
            home.scrim = UiScreenBuilder.Fill(veil, new Color(0.01f, 0.005f, 0.03f, 0.5f), false);

            home.mainRoot = UiScreenBuilder.Stretch(canvasObject.transform, "Main Root");
            home.focus = home.mainRoot.AddComponent<UiFocus>();
            Transform main = home.mainRoot.transform;
            World[] worlds = home.worldsJson != null ? WorldCatalog.Parse(home.worldsJson.text) : new World[0];
            int rooms = Mathf.Max(0, worlds.Length - 1); // Free Smash is the first world; each other one gets its own button
            float top = rooms == 0 ? 140f : 200f;
            home.titleText = UiScreenBuilder.Label(main, "Title", "BREAK HERE", 104, TextAnchor.MiddleLeft, new Vector2(MenuX + 150f, top + 150f), new Vector2(820f, 150f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            Vector2 size = new Vector2(ButtonWidth, UiTheme.MinTouchTarget);
            float y = top;
            UiButton Next(string name, string label, bool primary = false)
            {
                UiButton button = UiScreenBuilder.Button(main, name, label, new Vector2(MenuX + 20f, y), size, primary: primary);
                y -= Step;
                return button;
            }
            home.freeSmash = Next("Free Smash", "Free Smash", true);
            home.roomButtons = new UiButton[rooms];
            for (int i = 0; i < rooms; i++) home.roomButtons[i] = Next(worlds[i + 1].displayName, worlds[i + 1].displayName);
            home.settingsButton = Next("Settings", "Settings");
            home.creditsButton = Next("Credits", "Credits");
            home.quitButton = Next("Quit", "Quit");
            home.worldCard = BuildWorldCard(main, theme);
            home.settingsPicture = UiThemeBuilder.Picture("card_settings");
            home.creditsPicture = UiThemeBuilder.Picture("card_credits");
            home.quitPicture = UiThemeBuilder.Picture("card_quit");
            home.worldPictures = new Sprite[worlds.Length];
            for (int i = 0; i < worlds.Length; i++)
                home.worldPictures[i] = UiThemeBuilder.Picture(System.IO.Path.GetFileNameWithoutExtension(worlds[i].thumbnailPath));

            home.settingsScreen = PauseMenuBuilder.BuildSettings(canvasObject.transform);
            home.credits = WeaponMenuBuilder.BuildCredits(canvasObject.transform, credits);
            home.credits.hideWhileOpen = new[] { home.mainRoot };
            home.credits.root.SetActive(false);
            home.loader = LoadingScreenBuilder.Build();

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            for (int i = 1; i < worlds.Length; i++) AddToBuildSettings(worlds[i].scenePath); // or a phone build cannot load them
            AssetDatabase.SaveAssets();
        }

        static Image Picture(Transform parent, string name, string file)
        {
            GameObject go = UiScreenBuilder.Rect(parent, name, Vector2.zero, new Vector2(2800f, 1120f));
            Image image = go.AddComponent<Image>();
            image.sprite = UiThemeBuilder.Picture(file);
            image.raycastTarget = false;
            return image;
        }

        static WorldCard BuildWorldCard(Transform parent, UiTheme theme)
        {
            GameObject card = UiScreenBuilder.Rect(parent, "World Card", new Vector2(CardX, 40f), new Vector2(560f, 560f));
            UiScreenBuilder.Fill(card, Color.white, false, theme != null ? theme.cardSprite : null);
            var worldCard = card.AddComponent<WorldCard>();
            GameObject frame = UiScreenBuilder.Rect(card.transform, "Picture", new Vector2(0f, 110f), new Vector2(520f, 290f));
            worldCard.picture = frame.AddComponent<Image>();
            worldCard.picture.sprite = UiThemeBuilder.Picture("room_still");
            worldCard.picture.raycastTarget = false;
            worldCard.nameText = UiScreenBuilder.Label(card.transform, "Name", "", 40, TextAnchor.MiddleLeft, new Vector2(0f, -80f), new Vector2(520f, 60f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            worldCard.descriptionText = UiScreenBuilder.Label(card.transform, "Description", "", 26, TextAnchor.UpperLeft, new Vector2(0f, -170f), new Vector2(520f, 120f), UiScreenBuilder.Dim, UiScreenBuilder.Body);
            return worldCard;
        }

        /// <summary>
        /// Lists a scene in Build Settings once, keeping the others where they are. The main menu is always first (it is what a
        /// device build opens); any other scene goes on the end.
        /// </summary>
        internal static void AddToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            var entry = new EditorBuildSettingsScene(path, true);
            if (path == ScenePath) scenes.Insert(0, entry);
            else scenes.Add(entry);
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
