using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>The menu screens (Part 3a, 4.2): art and theme first (Task 3.1), then the screens.</summary>
static partial class AC_Screens
{
    internal static readonly string[] IconNames =
    {
        "back", "bill", "close", "controls", "credits", "cut", "feel", "game", "gear", "graphics", "hand", "home",
        "lock", "pause", "quit", "reset", "skin", "smash", "speaker", "spray", "throw", "tutorial", "weapons", "world",
    };

    static float Lin(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
    static float Lum(Color c) => 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
    static Color Over(Color top, Color under) => new Color(top.r * top.a + under.r * (1f - top.a), top.g * top.a + under.g * (1f - top.a), top.b * top.a + under.b * (1f - top.a), 1f);
    internal static float Contrast(Color a, Color b)
    {
        float la = Lum(a), lb = Lum(b);
        return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
    }

    [Test]
    static void AC01_Setup_BuildsTheUiTheme_WithEverySprite_EveryIcon_AndBothFonts()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
        var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiThemeBuilder.Path);
        T.Check(theme != null, "Setup makes " + UiThemeBuilder.Path);
        if (theme == null) return;
        T.Check(theme.display != null && theme.body != null, "both fonts are set");
        T.Check(theme.panelSprite != null && theme.cardSprite != null && theme.buttonSprite != null && theme.buttonPrimarySprite != null, "the panel, card and button sprites are set");
        T.Check(theme.glowSprite != null && theme.noiseSprite != null && theme.focusSprite != null, "glow, noise and focus sprites are set");
        T.Check(theme.barTrackSprite != null && theme.barFillSprite != null && theme.tickSprite != null, "bar and tick sprites are set");
        T.Check(theme.panelSprite == null || theme.panelSprite.border.x >= 12f, "the panel slices at its corners (" + (theme.panelSprite != null ? theme.panelSprite.border.ToString() : "-") + ")");
        T.Check(theme.buttonSprite == null || (theme.buttonSprite.border.x >= 8f && theme.buttonSprite.border.y >= 8f), "the button slices at its corners");
        T.Check(theme.icons != null && theme.icons.Length == IconNames.Length, "all " + IconNames.Length + " icons are listed (" + (theme.icons?.Length ?? 0) + ")");
        foreach (string name in IconNames)
            T.Check(theme.Icon(name) != null, "icon " + name);
        T.Check(theme.Icon("no_such_icon") == null, "an unknown icon is null, not an error");
        // Run Setup again: same asset, nothing duplicated.
        RageRoomSetup.SetupProject(false);
        T.Check(AssetDatabase.LoadAssetAtPath<UiTheme>(UiThemeBuilder.Path) == theme, "a second Setup keeps the same theme asset");
    }

    [Test]
    static void AC02_TheThemesText_ReadsOnItsPanel_AtAtLeast4_5To1_OverAnyBackdrop()
    {
        UiTheme theme = UiTheme.Default();
        foreach (Color backdrop in new[] { Color.black, new Color(0.5f, 0.5f, 0.5f, 1f), Color.white })
        {
            Color panel = Over(theme.panel, backdrop);
            Color dim = Over(theme.textDim, panel);
            T.Check(Contrast(Over(theme.text, panel), panel) >= 4.5f, "text on the panel over " + backdrop + ": " + Contrast(Over(theme.text, panel), panel));
            T.Check(Contrast(dim, panel) >= 4.5f, "dim text on the panel over " + backdrop + ": " + Contrast(dim, panel));
        }
    }

    [Test]
    static void AC03_Credits_ListTheFonts_WithTheirOwnerAndLicence()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
        var credits = AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        T.Check(credits != null, "Setup makes the Credits list");
        if (credits == null) return;
        foreach (string font in new[] { "Rajdhani", "Barlow" })
        {
            Credits.Entry e = credits.entries.FirstOrDefault(x => x.what != null && x.what.Contains(font));
            T.Check(e.what != null, font + " is credited");
            T.Check(e.licence != null && e.licence.Contains("Open Font License"), font + " names the Open Font License: " + e.licence);
            T.Check(!string.IsNullOrEmpty(e.author) && !string.IsNullOrEmpty(e.source), font + " names its author and source");
        }
    }

    // ---------------------------------------------------------------- Task 4.1: the weapon picker

    static WeaponMenu Menu => Sim.FindAll<WeaponMenu>().Single();

    static void Tap(UnityEngine.InputSystem.Controls.KeyControl key)
    {
        FakeInput.Press(key);
        Sim.Step();
        FakeInput.Release(key);
        Sim.Step();
    }

    /// <summary>Where a UI element sits in the menu panel's own space (centre origin, y up): the sum of its anchored positions.</summary>
    internal static Rect PanelRect(Transform t)
    {
        var r = (RectTransform)t;
        Vector2 at = r.anchoredPosition;
        for (Transform p = t.parent; p != null && p.GetComponent<WeaponMenu>() == null && p.name != "Panel"; p = p.parent)
            at += ((RectTransform)p).anchoredPosition;
        return new Rect(at - r.sizeDelta * 0.5f, r.sizeDelta);
    }

    [Test]
    static void AC04_EveryWeapon_IsOnACard_WithAThumbnail_AndABlurb()
    {
        Room.Build();
        WeaponMenu menu = Menu;
        T.Check(menu.picker != null, "the menu has a picker");
        T.Check(menu.cards.Length == 18, "eighteen cards (" + menu.cards.Length + ")");
        menu.Open();
        foreach (WeaponCard card in menu.cards)
        {
            string id = card.def.id;
            T.Check(card.thumbnail != null && card.thumbnail.texture != null, id + ": a thumbnail");
            T.Check(!string.IsNullOrEmpty(card.def.blurb), id + ": a blurb");
            T.Check(card.def.blurb != null && card.def.blurb.Length >= 20 && card.def.blurb.Length <= 110 && card.def.blurb.EndsWith("."), id + ": a one-line blurb (" + card.def.blurb?.Length + " chars): " + card.def.blurb);
            T.Check(card.def.blurb == null || !card.def.blurb.ToLowerInvariant().Contains("rage"), id + ": no 'rage' in player text");
            T.Check(card.nameLabel != null && card.nameLabel.text == card.def.displayName, id + ": its name");
        }
        T.Check(menu.cards.Select(c => c.def.blurb).Distinct().Count() == 18, "every blurb is its own");
        menu.Close();
    }

    [Test]
    static void AC05_Keyboard_MovesFocus_AndEnterEquips_AndTheEquippedCardIsMarked()
    {
        Room.Build();
        Room.Equip("baseball_bat");
        WeaponMenu menu = Menu;
        menu.Open();
        Sim.Step();
        WeaponPicker picker = menu.picker;
        T.Check(picker.Focused != null && picker.Focused.def.id == "baseball_bat", "opens on the weapon in hand (" + picker.Focused?.def.id + ")");
        T.Check(picker.detailName.text == "Baseball Bat", "the detail pane names it (" + picker.detailName.text + ")");
        Tap(Keyboard.current.rightArrowKey);
        T.Check(picker.Focused.def.id == "iron_rod", "Right moves to the next card (" + picker.Focused.def.id + ")");
        T.Check(picker.detailName.text == "Iron Rod" && picker.detailBlurb.text == picker.Focused.def.blurb, "the detail pane follows focus");
        T.Check(picker.focus.RingVisible && picker.Focused.focusRing.enabled, "the focus ring shows on the card");
        // 4.2.1: groups are tabs; Down stays in SMASH, E moves to the CUT tab
        Tap(Keyboard.current.downArrowKey);
        T.Check(picker.Focused.def.group == WeaponGroup.Smash && picker.Focused.def.id != "iron_rod", "Down reaches the next row of SMASH (" + picker.Focused.def.id + ")");
        Tap(Keyboard.current.eKey);
        T.Check(picker.Focused.def.group == WeaponGroup.Cut, "E reaches the CUT tab (" + picker.Focused.def.id + ")");
        string wanted = picker.Focused.def.id;
        Tap(Keyboard.current.enterKey);
        T.Check(Room.Arsenal.Current.id == wanted && !menu.IsOpen, "Enter equips " + wanted + " and closes");
        menu.Open();
        Sim.Step();
        WeaponCard[] ticked = menu.cards.Where(c => c.equippedTick.enabled).ToArray();
        T.Check(ticked.Length == 1 && ticked[0].def.id == wanted, "exactly the equipped card carries the tick");
        T.Check(picker.Focused.def.id == wanted, "it reopens on the equipped card");
        menu.Close();
    }

    [Test]
    static void AC06_OpeningAndClosingDuringASwing_ReturnsTimeToExactlyOne_AndKeepsTheWeapon()
    {
        Room.Build();
        Room.Equip("baseball_bat");
        Room.StandAndAim(new Vector3(0f, 1f, 4f), 3f);
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(1f / 60f);
        Sim.Run(0.3f, 1f / 60f);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step(1f / 60f);
        T.Check(Room.Swing.IsBusy, "swinging");
        WeaponMenu menu = Menu;
        menu.Open();
        Sim.Step();
        Tap(Keyboard.current.rightArrowKey);
        Tap(Keyboard.current.enterKey);
        T.Check(menu.IsOpen && Room.Arsenal.Current.id == "baseball_bat", "mid-swing Enter changes nothing and the menu stays open");
        for (int i = 0; i < 6; i++)
        {
            menu.Close();
            menu.Open();
            Sim.Step();
        }
        menu.Close();
        T.Check(Time.timeScale == 1f && Time.fixedDeltaTime == TimeControl.BaseFixedDeltaTime, "time is exactly 1 and the physics step is the base step (" + Time.timeScale.ToString("R") + ")");
        T.Check(Room.Arsenal.Current.id == "baseball_bat", "the weapon in hand is kept");
        Sim.Run(2f, 1f / 60f);
        T.Check(!Room.Swing.IsBusy && Sim.Errors.Count == 0, "the swing finished and nothing was logged");
    }

    [Test]
    static void AC07_CreditsAreTheirOwnScreen_NeverOverlappingThePicker()
    {
        Room.Build();
        WeaponMenu menu = Menu;
        menu.Open();
        Sim.Step();
        menu.credits.Show();
        Sim.Step();
        T.Check(!menu.picker.root.activeInHierarchy && menu.cards.All(c => !c.gameObject.activeInHierarchy), "with Credits open the picker is hidden, not covered");
        T.Check(menu.credits.root.activeInHierarchy, "the Credits screen shows");
        T.Check(!menu.picker.focus.gameObject.activeInHierarchy, "keys no longer move the picker's focus");
        Tap(Keyboard.current.escapeKey);
        T.Check(menu.IsOpen && !menu.credits.root.activeSelf && menu.picker.root.activeInHierarchy, "Esc goes back from Credits to the picker");
        Tap(Keyboard.current.escapeKey);
        T.Check(!menu.IsOpen && Time.timeScale == 1f, "Esc again closes the menu and time is back");
    }

    /// <summary>The smallest interactive thing, in reference pixels (see UiTheme.MinTouchTarget).</summary>
    static IEnumerable<(string name, Rect rect)> Targets(WeaponMenu menu)
    {
        foreach (WeaponCard c in menu.cards) yield return ("card " + c.def.id, PanelRect(c.transform));
        foreach (UiClick tab in menu.picker.tabs) yield return (tab.name, PanelRect(tab.transform));
        yield return ("ball toggle", PanelRect(menu.picker.ballToggle.transform));
        yield return ("credits button", PanelRect(menu.creditsButton.transform));
        foreach (UiClick b in new[] { menu.credits.previousButton, menu.credits.nextButton, menu.credits.closeButton })
            yield return ("credits " + b.name, PanelRect(b.transform));
    }

    [Test]
    static void AC08_Layout_NoOverlap_TargetsBigEnough_TextFits_At16x9_19x9_4x3()
    {
        Room.Build();
        WeaponMenu menu = Menu;
        UiTheme theme = AssetDatabase.LoadAssetAtPath<UiTheme>(UiThemeBuilder.Path);
        // (width, height, side inset, top+bottom inset) in device pixels: a 16:9 tablet-ish screen, a notched 19.5:9 phone, a 4:3 iPad
        foreach (var (w, h, side, vert) in new[] { (1920f, 1080f, 0f, 0f), (2340f, 1080f, 130f, 40f), (1440f, 1080f, 0f, 20f) })
        {
            float scale = Mathf.Sqrt(w / 1920f * (h / 1080f)); // CanvasScaler, ScaleWithScreenSize, match 0.5
            float availW = (w - 2f * side) / scale, availH = (h - vert) / scale;
            T.Check(availW >= WeaponPicker.DesignWidth && availH >= WeaponPicker.DesignHeight,
                $"the {w}x{h} screen leaves {availW:F0}x{availH:F0} reference pixels, the design box is {WeaponPicker.DesignWidth}x{WeaponPicker.DesignHeight}");
        }
        var box = new Rect(-WeaponPicker.DesignWidth * 0.5f, -WeaponPicker.DesignHeight * 0.5f, WeaponPicker.DesignWidth, WeaponPicker.DesignHeight);
        menu.Open();
        // 4.2.1: one group shows at a time (tabs), so each tab's layout is checked on its own
        for (int g = 0; g < 4; g++)
        {
            menu.picker.ShowGroup(g);
            var shown = new List<(string name, Rect rect)>();
            foreach (WeaponCard c in menu.cards) if (c.gameObject.activeSelf) shown.Add(("card " + c.def.id, PanelRect(c.transform)));
            foreach (UiClick tab in menu.picker.tabs) shown.Add((tab.name, PanelRect(tab.transform)));
            shown.Add(("detail pane", PanelRect(menu.picker.detailRoot.transform)));
            shown.Add(("credits button", PanelRect(menu.creditsButton.transform)));
            shown.Add(("title", PanelRect(menu.panel.transform.Find("Title"))));
            shown.Add(("hint", PanelRect(menu.panel.transform.Find("Hint"))));
            foreach (var (name, r) in shown)
                T.Check(r.xMin >= box.xMin - 0.5f && r.xMax <= box.xMax + 0.5f && r.yMin >= box.yMin - 0.5f && r.yMax <= box.yMax + 0.5f, name + " stays inside the design box: " + r);
            for (int i = 0; i < shown.Count; i++)
                for (int j = i + 1; j < shown.Count; j++)
                    T.Check(!shown[i].rect.Overlaps(shown[j].rect), $"{shown[i].name} and {shown[j].name} do not overlap");
        }
        foreach (var (name, r) in Targets(menu))
            T.Check(Mathf.Min(r.width, r.height) >= UiTheme.MinTouchTarget, $"{name} is at least {UiTheme.MinTouchTarget} reference pixels on its short side ({Mathf.Min(r.width, r.height):F0})");
        foreach (WeaponCard c in menu.cards)
        {
            var label = (RectTransform)c.nameLabel.transform;
            // two lines of at least 14 px fit the name's box
            int fit = UiLabel.Fit(c.def.displayName, new Rect(0f, 0f, label.sizeDelta.x * 2f, label.sizeDelta.y), c.nameLabel.font, 20, 14);
            T.Check(fit >= 14 && UiLabel.Measure(c.def.displayName, c.nameLabel.font, c.nameLabel.fontSize) <= label.sizeDelta.x * 2f,
                $"{c.def.displayName} fits its card in two lines at size {c.nameLabel.fontSize}");
        }
        menu.Close();
    }
}
