using UnityEngine;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>Builds the loading screen and its scene loader on their own canvas (above every other screen).</summary>
    internal static class LoadingScreenBuilder
    {
        internal static SceneLoader Build()
        {
            UiScreenBuilder.Theme = UiThemeBuilder.Ensure();
            GameObject canvas = UiScreenBuilder.Canvas("Loading Screen", 100);
            var loader = canvas.AddComponent<SceneLoader>();
            var screen = canvas.AddComponent<LoadingScreen>();
            GameObject root = UiScreenBuilder.Stretch(canvas.transform, "Root");
            UiScreenBuilder.Fill(root, new Color(0.02f, 0.01f, 0.05f, 1f), true); // covers everything, and takes the clicks meant for what is under it
            UiScreenBuilder.Label(root.transform, "Title", "LOADING", 56, TextAnchor.MiddleCenter, new Vector2(0f, 60f), new Vector2(800f, 80f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            GameObject track = UiScreenBuilder.Rect(root.transform, "Track", new Vector2(0f, -30f), new Vector2(800f, 12f));
            UiScreenBuilder.Fill(track, Color.white, false, UiScreenBuilder.Theme != null ? UiScreenBuilder.Theme.barTrackSprite : null);
            GameObject fill = UiScreenBuilder.Stretch(track.transform, "Fill");
            UiScreenBuilder.Fill(fill, Color.white, false, UiScreenBuilder.Theme != null ? UiScreenBuilder.Theme.barFillSprite : null);
            screen.fill = (RectTransform)fill.transform;
            screen.tip = UiScreenBuilder.Label(root.transform, "Tip", "", 26, TextAnchor.MiddleCenter, new Vector2(0f, -110f), new Vector2(1100f, 60f), UiScreenBuilder.Dim, UiScreenBuilder.Body);
            screen.root = root;
            loader.loadingScreen = screen;
            return loader;
        }
    }
}
