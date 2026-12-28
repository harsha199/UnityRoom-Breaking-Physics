using UnityEngine;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds the weapon menu's screen (spec §6.8): a dimmed backdrop, eighteen cards in a six by three grid in group
    /// order (Smash 9, Cut 5, Throw 3, Spray 1), a Credits button and the Credits page. Everything is placed by hand
    /// rather than by layout groups, so the grid is exactly where the numbers say. Text is uGUI's own Text with the
    /// font Unity ships (LegacyRuntime), so there is nothing to import first.
    /// </summary>
    internal static class WeaponMenuBuilder
    {
        // Sizes are in the canvas's 1920 x 1080 reference space. The picker lives in a 1600 x 900 design box at the centre
        // (WeaponPicker.DesignWidth/Height) so it fits 16:9, a notched 19.5:9 phone and a 4:3 tablet. Positions are the
        // element's centre, y up, measured from the screen centre.
        const float BoxLeft = -800f, BoxRight = 800f;
        // 4.3.1: one group per tab, a 3 x 3 grid of big solid cards (SMASH has 9) and a large detail panel to the right.
        // Everything sits inside +/-430 reference pixels up and down, so a 19.5:9 phone shows it whole.
        const float CardWidth = 300f, CardHeight = 190f, CardGap = 20f, RowGap = 20f, Columns = 3;
        const float RowsTop = 296f, TabsY = 382f, TabWidth = 225f, TabHeight = UiTheme.MinTouchTarget, TabsLeft = BoxLeft + 360f;
        const float DetailWidth = 560f, DetailX = 500f, DetailY = -30f, DetailHeight = 690f;
        const float TitleY = TabsY, FooterY = -420f;
        static readonly Color Backdrop = new Color(0.035f, 0.014f, 0.018f, 1f); // opaque: 3% of HDR neon still showed through
        static readonly Color PanelFace = new Color(0.08f, 0.04f, 0.048f, 1f);
        static readonly Color Track = new Color(1f, 1f, 1f, 0.1f);
        static readonly Color PowerColour = new Color(1f, 0.16f, 0.18f, 1f);  // red
        static readonly Color SpeedColour = new Color(1f, 0.74f, 0.68f, 1f);  // pale steel red
        static readonly Color ReachColour = new Color(1f, 0.82f, 0.25f, 1f);  // amber
        static readonly Color Ink = new Color(0.95f, 0.95f, 1f, 1f);
        static readonly Color Dim = new Color(1f, 1f, 1f, 0.7f);
        static readonly string[] GroupTitles = { "SMASH", "CUT", "THROW", "SPRAY" };

        static Font s_font;
        static Font MenuFont => s_font != null ? s_font : (s_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        static UiTheme s_theme;
        static Font Display => s_theme != null && s_theme.display != null ? s_theme.display : MenuFont;
        static Font Body => s_theme != null && s_theme.body != null ? s_theme.body : MenuFont;

        /// <summary>Make the menu in its own canvas. 'credits' may be null (then there is no Credits button).</summary>
        internal static WeaponMenu Build(Arsenal arsenal, Credits credits)
        {
            s_theme = UiThemeBuilder.Ensure();
            var canvasObject = new GameObject("Weapon Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50; // over the touch buttons
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // the whole 1920 x 1080 design always fits: phone, tablet or a narrow window

            var menu = canvasObject.AddComponent<WeaponMenu>();
            menu.arsenal = arsenal;

            // The backdrop doubles as the click-catcher: a click beside the cards is on the menu, not a swing.
            GameObject panel = Rect(canvasObject.transform, "Panel", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Fill(panel, Backdrop, true);
            menu.panel = panel;

            Label(panel.transform, "Title", "ARMORY", 64, TextAnchor.MiddleLeft, new Vector2(BoxLeft + 170f, TitleY), new Vector2(340f, 76f), Ink, Display).verticalOverflow = VerticalWrapMode.Overflow;
            GameObject accent = Rect(panel.transform, "Title Accent", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(BoxLeft + 60f, TitleY - 44f), new Vector2(120f, 4f));
            Fill(accent, PowerColour, false);
            Text hint = Label(panel.transform, "Hint", "Click a weapon to take it  ·  Q / E change tab  ·  Esc to close", 22, TextAnchor.MiddleLeft, new Vector2(BoxLeft + 350f, FooterY), new Vector2(700f, 36f), Dim, Body);

            // Everything the Credits screen replaces lives under one root, which stretches over the panel.
            GameObject root = Rect(panel.transform, "Picker", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var picker = root.AddComponent<WeaponPicker>();
            picker.root = root;
            picker.menu = menu;
            picker.focus = root.AddComponent<UiFocus>();
            menu.picker = picker;

            var tabs = new UiClick[GroupTitles.Length];
            for (int g = 0; g < tabs.Length; g++)
                tabs[g] = Tab(root.transform, GroupTitles[g],
                    new Vector2(TabsLeft + TabWidth * 0.5f + g * (TabWidth + CardGap), TabsY), new Vector2(TabWidth, TabHeight)).GetComponent<UiClick>();
            picker.tabs = tabs;

            var cards = new WeaponCard[arsenal.weapons.Length];
            int[] indexInGroup = new int[4];
            for (int i = 0; i < cards.Length; i++)
            {
                WeaponDef def = arsenal.weapons[i];
                int group = Mathf.Clamp((int)def.group, 0, 3);
                int n = indexInGroup[group]++;
                cards[i] = BuildCard(root.transform, menu, picker, def, n / (int)Columns, n % (int)Columns);
            }
            menu.cards = cards;
            picker.groupHeaders = new Transform[0];

            BuildDetail(root.transform, picker, arsenal);
            for (int i = 0; i < cards.Length; i++)
                if (cards[i].def != null && cards[i].def.id == "balls") cards[i].ballToggle = picker.ballToggle;

            if (credits != null)
            {
                GameObject open = Button(root.transform, "Credits Button", "Credits", new Vector2(30f, -382f), new Vector2(220f, UiTheme.MinTouchTarget));
                open.GetComponent<Image>().color = new Color(0.17f, 0.09f, 0.1f, 1f);
                open.GetComponentInChildren<Text>().fontSize = 24;
                menu.creditsButton = open.GetComponent<UiClick>();
                menu.credits = BuildCredits(panel.transform, credits);
                menu.credits.hideWhileOpen = new[] { root, hint.gameObject };
            }
            return menu;
        }

        /// <summary>The right-hand column: the focused weapon's name, picture, blurb, bars and (for the balls) the baseball/football switch.</summary>
        static void BuildDetail(Transform parent, WeaponPicker picker, Arsenal arsenal)
        {
            GameObject detail = Rect(parent, "Detail", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(DetailX, DetailY), new Vector2(DetailWidth, DetailHeight));
            Image face = Fill(detail, PanelFace, false);
            if (s_theme != null && s_theme.cardSprite != null) { face.sprite = s_theme.cardSprite; face.type = Image.Type.Sliced; }
            picker.detailRoot = detail;
            // The children's coordinates are inside the detail pane (centre origin); 40 px of margin all round.
            const float inner = DetailWidth - 80f;
            picker.detailGroup = Label(detail.transform, "Group", "", 24, TextAnchor.MiddleLeft, new Vector2(0f, 300f), new Vector2(inner, 30f), Dim, Display);
            picker.detailName = Label(detail.transform, "Name", "", 50, TextAnchor.MiddleLeft, new Vector2(0f, 252f), new Vector2(inner, 62f), Ink, Display);
            picker.detailName.verticalOverflow = VerticalWrapMode.Overflow; // a tall display font must not vanish in its box
            picker.detailName.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameObject back = Rect(detail.transform, "Picture Back", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 100f), new Vector2(inner, 220f));
            Image backImage = Fill(back, new Color(0f, 0f, 0f, 0.45f), false);
            if (s_theme != null && s_theme.cardSprite != null) { backImage.sprite = s_theme.cardSprite; backImage.type = Image.Type.Sliced; }
            GameObject picture = Rect(back.transform, "Picture", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(210f, 210f));
            var raw = picture.AddComponent<RawImage>();
            raw.raycastTarget = false;
            picker.detailPicture = raw;
            Text blurb = Label(detail.transform, "Blurb", "", 25, TextAnchor.UpperLeft, new Vector2(0f, -64f), new Vector2(inner, 90f), Ink, Body);
            blurb.verticalOverflow = VerticalWrapMode.Overflow;
            blurb.horizontalOverflow = HorizontalWrapMode.Wrap;
            blurb.lineSpacing = 1.15f;
            picker.detailBlurb = blurb;
            picker.detailPower = DetailBar(detail.transform, "Power", "POWER", -126f, PowerColour);
            picker.detailSpeed = DetailBar(detail.transform, "Speed", "SPEED", -162f, SpeedColour);
            picker.detailReach = DetailBar(detail.transform, "Reach", "REACH", -198f, ReachColour);

            GameObject toggle = Button(detail.transform, "Ball Toggle", "Ball: Baseball", new Vector2(0f, -278f), new Vector2(inner, UiTheme.MinTouchTarget));
            toggle.SetActive(false); // only the Balls card shows it
            Object.DestroyImmediate(toggle.GetComponent<UiClick>());
            var ball = toggle.AddComponent<BallToggle>();
            ball.arsenal = arsenal;
            ball.label = toggle.GetComponentInChildren<Text>(true); // the toggle is hidden by now
            picker.ballToggle = ball;
        }

        static Image DetailBar(Transform detail, string name, string label, float y, Color colour)
        {
            Label(detail, name + " Label", label, 22, TextAnchor.MiddleLeft, new Vector2(-170f, y), new Vector2(140f, 28f), Dim, Display);
            GameObject track = Rect(detail, name + " Track", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(60f, y), new Vector2(360f, 16f));
            Fill(track, Track, false);
            GameObject fill = Rect(track.transform, name + " Bar", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return Fill(fill, colour, false);
        }

        /// <summary>The phone's weapons button, beside the swing button.</summary>
        internal static MenuButton BuildTouchButton(Transform touchCanvas, WeaponMenu menu)
        {
            var button = new GameObject("Weapons Button", typeof(RectTransform), typeof(Image), typeof(MenuButton));
            button.transform.SetParent(touchCanvas, false);
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(60f, -60f);
            rect.sizeDelta = new Vector2(200f, 110f);
            var image = button.GetComponent<Image>();
            image.color = new Color(0.1f, 0.05f, 0.2f, 0.7f);
            Label(button.transform, "Label", "WEAPONS", 30, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(190f, 100f), Ink, Display);
            var menuButton = button.GetComponent<MenuButton>();
            menuButton.menu = menu;
            menuButton.graphic = image;
            return menuButton;
        }

        static WeaponCard BuildCard(Transform parent, WeaponMenu menu, WeaponPicker picker, WeaponDef def, int row, int column)
        {
            Vector2 at = new Vector2(BoxLeft + CardWidth * 0.5f + column * (CardWidth + CardGap),
                RowsTop - row * (CardHeight + RowGap) - CardHeight * 0.5f);
            GameObject card = Rect(parent, "Card " + def.id, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), at, new Vector2(CardWidth, CardHeight));
            Image frame = Fill(card, WeaponCard.CardFace, true);
            if (s_theme != null && s_theme.cardSprite != null) { frame.sprite = s_theme.cardSprite; frame.type = Image.Type.Sliced; }
            var weaponCard = card.AddComponent<WeaponCard>();
            weaponCard.def = def;
            weaponCard.menu = menu;
            weaponCard.picker = picker;
            weaponCard.frame = frame;

            // A thin strip of the group's colour along the top edge.
            GameObject strip = Rect(card.transform, "Group Strip", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(-24f, 3f));
            Fill(strip, WeaponCard.GroupColour((int)def.group), false);

            GameObject picture = Rect(card.transform, "Picture", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 38f), new Vector2(104f, 104f)); // square: the thumbnails are square renders
            var raw = picture.AddComponent<RawImage>();
            raw.raycastTarget = false;
            weaponCard.thumbnail = raw;

            Text name = Label(card.transform, "Name", def.displayName, 28, TextAnchor.MiddleLeft, new Vector2(0f, -22f), new Vector2(CardWidth - 32f, 36f), Ink, Display);
            name.resizeTextForBestFit = true; // a long name shrinks rather than wrapping into the bars
            name.resizeTextMinSize = 18;
            name.resizeTextMaxSize = 28;
            weaponCard.nameLabel = name;
            weaponCard.powerBar = CardBar(card.transform, "Power", "PWR", -50f, PowerColour, out weaponCard.powerValue);
            weaponCard.speedBar = CardBar(card.transform, "Speed", "SPD", -67f, SpeedColour, out weaponCard.speedValue);
            weaponCard.reachBar = CardBar(card.transform, "Reach", "RCH", -84f, ReachColour, out weaponCard.reachValue);

            // The tick (top right) marks the weapon in your hands; the ring (the card's outline, a little bigger) marks focus.
            GameObject tick = Rect(card.transform, "Equipped Tick", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(CardWidth * 0.5f - 18f, CardHeight * 0.5f - 18f), new Vector2(22f, 22f));
            Image tickImage = Fill(tick, Color.white, false);
            if (s_theme != null) tickImage.sprite = s_theme.tickSprite;
            tickImage.enabled = false;
            weaponCard.equippedTick = tickImage;
            GameObject ring = Rect(card.transform, "Focus Ring", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            Image ringImage = Fill(ring, Color.white, false);
            if (s_theme != null && s_theme.focusSprite != null) { ringImage.sprite = s_theme.focusSprite; ringImage.type = Image.Type.Sliced; }
            ringImage.enabled = false;
            weaponCard.focusRing = ringImage;
            return weaponCard;
        }

        /// <summary>A labelled bar at the card's foot: "POWER", a track with a fill the card sets from the weapon (anchorMax.x), and the value 0-10.</summary>
        static Image CardBar(Transform card, string name, string label, float y, Color colour, out Text value)
        {
            Label(card, name + " Label", label, 15, TextAnchor.MiddleLeft, new Vector2(-112f, y), new Vector2(50f, 16f), Dim, Display);
            value = Label(card, name + " Value", "0", 15, TextAnchor.MiddleRight, new Vector2(122f, y), new Vector2(30f, 16f), Ink, Display);
            GameObject track = Rect(card, name + " Track", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(8f, y), new Vector2(170f, 7f));
            Fill(track, Track, false);
            GameObject fill = Rect(track.transform, name + " Bar", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return Fill(fill, colour, false);
        }

        internal static CreditsPanel BuildCredits(Transform parent, Credits credits)
        {
            GameObject page = Rect(parent, "Credits Page", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Fill(page, new Color(0.02f, 0.01f, 0.05f, 0.97f), true);
            var panel = page.AddComponent<CreditsPanel>();
            panel.credits = credits;
            panel.root = page;
            panel.focus = page.AddComponent<UiFocus>();
            Label(page.transform, "Title", "CREDITS", 46, TextAnchor.MiddleCenter, new Vector2(0f, 415f), new Vector2(900f, 60f), Ink, Display);
            Text body = Label(page.transform, "Body", "", 20, TextAnchor.UpperLeft, new Vector2(0f, 10f), new Vector2(1500f, 740f), Ink, Body);
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            panel.body = body;
            panel.pageLabel = Label(page.transform, "Page", "1 / 1", 28, TextAnchor.MiddleCenter, new Vector2(0f, -395f), new Vector2(200f, 50f), Ink, Display);
            float h = UiTheme.MinTouchTarget;
            panel.previousButton = Button(page.transform, "Previous", "<", new Vector2(-180f, -395f), new Vector2(140f, h)).GetComponent<UiClick>();
            panel.nextButton = Button(page.transform, "Next", ">", new Vector2(180f, -395f), new Vector2(140f, h)).GetComponent<UiClick>();
            panel.closeButton = Button(page.transform, "Close", "Back", new Vector2(610f, -395f), new Vector2(DetailWidth, h)).GetComponent<UiClick>();
            return panel;
        }

        // ---- small uGUI helpers ---------------------------------------------------------------

        static GameObject Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return go;
        }

        static Image Fill(GameObject go, Color colour, bool takesClicks)
        {
            var image = go.AddComponent<Image>();
            image.color = colour;
            image.raycastTarget = takesClicks;
            return image;
        }

        static Text Label(Transform parent, string name, string text, int size, TextAnchor anchor, Vector2 position, Vector2 box, Color colour, Font font = null)
        {
            GameObject go = Rect(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, box);
            var label = go.AddComponent<Text>();
            label.font = font != null ? font : MenuFont;
            label.text = text;
            label.fontSize = size;
            label.alignment = anchor;
            label.color = colour;
            label.raycastTarget = false; // a label never blocks a click meant for what is under it
            return label;
        }

        /// <summary>A tab: a solid chip; the picker fills the open tab with its group's colour (WeaponPicker.ShowGroup).</summary>
        static GameObject Tab(Transform parent, string text, Vector2 position, Vector2 size)
        {
            GameObject tab = Rect(parent, "Tab " + text, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
            Fill(tab, new Color(0.17f, 0.09f, 0.1f, 1f), true); // plain and solid, so the open tab's colour is true
            tab.AddComponent<UiClick>();
            Text label = Label(tab.transform, "Label", text, 28, TextAnchor.MiddleCenter, Vector2.zero, size, Ink, Display);
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return tab;
        }

        static GameObject Button(Transform parent, string name, string text, Vector2 position, Vector2 size)
        {
            GameObject button = Rect(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
            Image back = Fill(button, new Color(1f, 0.16f, 0.18f, 0.75f), true);
            if (s_theme != null && s_theme.buttonSprite != null) { back.sprite = s_theme.buttonSprite; back.type = Image.Type.Sliced; back.color = Color.white; }
            button.AddComponent<UiClick>();
            Label(button.transform, "Label", text, 30, TextAnchor.MiddleCenter, Vector2.zero, size, Ink, Display);
            return button;
        }
    }
}
