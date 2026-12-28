using UnityEngine;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>Builds the pause menu's canvas: the main page, the Reset room confirmation and the settings screen.</summary>
    internal static class PauseMenuBuilder
    {
        const float ButtonWidth = 480f, Step = 112f;
        const float RowX = 180f, RowTop = 290f, RowStep = 106f;
        static readonly Vector2 RowSize = new Vector2(1000f, 96f);

        internal static PauseMenu Build(WeaponMenu weaponMenu)
        {
            UiScreenBuilder.Theme = UiThemeBuilder.Ensure();
            GameObject canvasObject = UiScreenBuilder.Canvas("Pause Menu", 60);
            var pause = canvasObject.AddComponent<PauseMenu>();
            pause.weaponMenu = weaponMenu;

            GameObject panel = UiScreenBuilder.Stretch(canvasObject.transform, "Panel");
            UiScreenBuilder.Fill(panel, UiScreenBuilder.Backdrop, true); // the click-catcher: a click beside the buttons is not a swing
            pause.panel = panel;

            pause.mainRoot = UiScreenBuilder.Stretch(panel.transform, "Main Root");
            pause.focus = pause.mainRoot.AddComponent<UiFocus>();
            pause.mainPage = UiScreenBuilder.Stretch(pause.mainRoot.transform, "Main Page");
            UiScreenBuilder.Label(pause.mainPage.transform, "Title", "PAUSED", 56, TextAnchor.MiddleCenter, new Vector2(0f, 330f), new Vector2(800f, 80f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            Vector2 size = new Vector2(ButtonWidth, UiTheme.MinTouchTarget);
            pause.resume = UiScreenBuilder.Button(pause.mainPage.transform, "Resume", "Resume", new Vector2(0f, 190f), size, primary: true);
            pause.weapons = UiScreenBuilder.Button(pause.mainPage.transform, "Weapons", "Weapons", new Vector2(0f, 190f - Step), size);
            pause.reset = UiScreenBuilder.Button(pause.mainPage.transform, "Reset Room", "Reset room", new Vector2(0f, 190f - 2f * Step), size);
            pause.settings = UiScreenBuilder.Button(pause.mainPage.transform, "Settings", "Settings", new Vector2(0f, 190f - 3f * Step), size);
            pause.home = UiScreenBuilder.Button(pause.mainPage.transform, "Home", "Home", new Vector2(0f, 190f - 4f * Step), size);

            pause.confirmPage = UiScreenBuilder.Stretch(pause.mainRoot.transform, "Confirm Page");
            UiScreenBuilder.Label(pause.confirmPage.transform, "Title", "RESET THE ROOM?", 56, TextAnchor.MiddleCenter, new Vector2(0f, 250f), new Vector2(1000f, 80f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            UiScreenBuilder.Label(pause.confirmPage.transform, "Body", "Everything you broke comes back, and the damage bill starts again.", 28, TextAnchor.MiddleCenter, new Vector2(0f, 130f), new Vector2(1000f, 60f), UiScreenBuilder.Dim, UiScreenBuilder.Body);
            pause.confirmYes = UiScreenBuilder.Button(pause.confirmPage.transform, "Yes", "Yes, reset", new Vector2(-250f, 0f), new Vector2(440f, UiTheme.MinTouchTarget));
            pause.confirmNo = UiScreenBuilder.Button(pause.confirmPage.transform, "No", "No, keep playing", new Vector2(250f, 0f), new Vector2(440f, UiTheme.MinTouchTarget), primary: true);

            pause.settingsScreen = BuildSettings(panel.transform);
            return pause;
        }

        internal static SettingsScreen BuildSettings(Transform parent)
        {
            GameObject root = UiScreenBuilder.Stretch(parent, "Settings");
            var screen = root.AddComponent<SettingsScreen>();
            screen.root = root;
            screen.focus = root.AddComponent<UiFocus>();
            UiScreenBuilder.Label(root.transform, "Title", "SETTINGS", 56, TextAnchor.MiddleLeft, new Vector2(-500f, 390f), new Vector2(600f, 80f), UiScreenBuilder.Ink, UiScreenBuilder.Display);

            string[] tabNames = SettingsBindings.TabNames;
            screen.tabButtons = new UiButton[tabNames.Length];
            screen.tabPages = new GameObject[tabNames.Length];
            for (int t = 0; t < tabNames.Length; t++)
            {
                screen.tabButtons[t] = UiScreenBuilder.Button(root.transform, "Tab " + tabNames[t], tabNames[t], new Vector2(-620f, 280f - t * Step), new Vector2(320f, UiTheme.MinTouchTarget));
                GameObject page = UiScreenBuilder.Stretch(root.transform, "Page " + tabNames[t]);
                screen.tabPages[t] = page;
                RowSpec[] specs = SettingsBindings.For((SettingsTab)t);
                for (int r = 0; r < specs.Length; r++)
                    screen.rows.Add(BuildRow(page.transform, (SettingsTab)t, specs[r], new Vector2(RowX, RowTop - r * RowStep)));
            }
            screen.backButton = UiScreenBuilder.Button(root.transform, "Back", "Back", new Vector2(-620f, -330f), new Vector2(320f, UiTheme.MinTouchTarget));
            root.SetActive(false);
            return screen;
        }

        static SettingsRow BuildRow(Transform page, SettingsTab tab, RowSpec spec, Vector2 at)
        {
            GameObject container = UiScreenBuilder.Rect(page, "Row " + spec.id, at, RowSize);
            var row = container.AddComponent<SettingsRow>();
            row.tab = tab;
            row.rowId = spec.id;
            row.label = UiScreenBuilder.Label(container.transform, "Label", spec.label, 28, TextAnchor.MiddleLeft, new Vector2(-290f, 0f), new Vector2(420f, 96f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            float h = UiTheme.MinTouchTarget;
            if (spec.kind == RowKind.Toggle || spec.kind == RowKind.Action)
            {
                row.plus = UiScreenBuilder.Button(container.transform, "Control", spec.kind == RowKind.Action ? spec.actionText : "", new Vector2(220f, 0f), new Vector2(560f, h));
                if (spec.kind == RowKind.Toggle) row.valueLabel = row.plus.label;
                return row;
            }
            row.minus = UiScreenBuilder.Button(container.transform, "Minus", "-", new Vector2(-12f, 0f), new Vector2(h, h));
            row.plus = UiScreenBuilder.Button(container.transform, "Plus", "+", new Vector2(452f, 0f), new Vector2(h, h));
            if (spec.kind == RowKind.Slider)
            {
                row.valueLabel = UiScreenBuilder.Label(container.transform, "Value", "", 28, TextAnchor.MiddleCenter, new Vector2(220f, 20f), new Vector2(320f, 40f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
                GameObject track = UiScreenBuilder.Rect(container.transform, "Track", new Vector2(220f, -22f), new Vector2(320f, 12f));
                UiScreenBuilder.Fill(track, Color.white, false, UiScreenBuilder.Theme != null ? UiScreenBuilder.Theme.barTrackSprite : null);
                GameObject fill = UiScreenBuilder.Stretch(track.transform, "Fill");
                row.fill = UiScreenBuilder.Fill(fill, Color.white, false, UiScreenBuilder.Theme != null ? UiScreenBuilder.Theme.barFillSprite : null);
            }
            else
            {
                row.valueLabel = UiScreenBuilder.Label(container.transform, "Value", "", 30, TextAnchor.MiddleCenter, new Vector2(220f, 0f), new Vector2(320f, 96f), UiScreenBuilder.Ink, UiScreenBuilder.Display);
            }
            return row;
        }
    }
}
