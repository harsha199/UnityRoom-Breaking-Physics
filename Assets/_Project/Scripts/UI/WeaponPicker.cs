using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// The weapon picker inside the weapon menu: four rows of cards (Smash, Cut, Throw, Spray), and a detail pane that
    /// shows whichever card has focus (by keyboard, pad or mouse hover) with its big picture, one-line blurb and bars.
    /// It opens on the weapon in your hands. The layout is a fixed design box (<see cref="DesignWidth"/> by
    /// <see cref="DesignHeight"/> reference pixels) that fits 16:9, a notched 19.5:9 phone and a 4:3 tablet.
    /// </summary>
    [AddComponentMenu("Rage Room/Weapon Picker (UI)")]
    public sealed class WeaponPicker : MonoBehaviour
    {
        public const float DesignWidth = 1600f, DesignHeight = 900f;

        public WeaponMenu menu;
        [Tooltip("Everything the picker shows: the rows, the cards and the detail pane. The Credits screen replaces it.")]
        public GameObject root;
        public GameObject detailRoot;
        [Tooltip("On the root, so keys move focus only while the picker shows.")]
        public UiFocus focus;
        public Text detailName, detailGroup, detailBlurb;
        public RawImage detailPicture;
        public Image detailPower, detailSpeed, detailReach;
        public BallToggle ballToggle;
        public Transform[] groupHeaders = new Transform[0];
        [Tooltip("SMASH, CUT, THROW, SPRAY: each shows only its group's cards (Q / E or the pad's shoulders change tab).")]
        public UiClick[] tabs = new UiClick[0];

        /// <summary>The group whose cards show (0 SMASH, 1 CUT, 2 THROW, 3 SPRAY).</summary>
        public int Group { get; private set; }

        bool _tabsWired;
        int[] _tabIds = new int[0];

        /// <summary>The card the detail pane is showing.</summary>
        public WeaponCard Focused { get; private set; }

        int[] _ids = new int[0];
        int _ballId = -1;

        static readonly string[] GroupNames = { "SMASH", "CUT", "THROW", "SPRAY" };

        /// <summary>The menu opened: show the tab of the weapon in hand, with focus on that weapon.</summary>
        public void OnOpened()
        {
            if (root != null) root.SetActive(true);
            WireTabs();
            if (menu == null) return;
            int group = 0;
            WeaponCard held = null;
            foreach (WeaponCard card in menu.cards)
                if (card != null && card.def != null && menu.arsenal != null && menu.arsenal.Current == card.def) { held = card; group = (int)card.def.group; }
            ShowGroup(group, held);
        }

        void WireTabs()
        {
            if (_tabsWired) return;
            _tabsWired = true;
            for (int i = 0; i < tabs.Length; i++)
            {
                int g = i;
                if (tabs[i] != null) tabs[i].Clicked += () => ShowGroup(g);
            }
        }

        /// <summary>Show one group's cards (and hide the rest), focus its first card (or 'focusOn').</summary>
        public void ShowGroup(int group, WeaponCard focusOn = null)
        {
            if (menu == null) return;
            Group = Mathf.Clamp(group, 0, 3);
            WeaponCard[] cards = menu.cards;
            WeaponCard first = null;
            foreach (WeaponCard card in cards)
            {
                if (card == null || card.def == null) continue;
                bool shown = (int)card.def.group == Group;
                card.gameObject.SetActive(shown);
                if (shown && first == null) first = card;
            }
            for (int i = 0; i < tabs.Length; i++)
                if (tabs[i] != null)
                {
                    var image = tabs[i].GetComponent<Image>();
                    if (image != null) image.color = i == Group ? WeaponCard.GroupColour(i) : new Color(0.17f, 0.09f, 0.1f, 1f);
                    var label = tabs[i].GetComponentInChildren<Text>();
                    if (label != null) label.color = i == Group ? new Color(0.05f, 0.04f, 0.08f, 1f) : new Color(1f, 1f, 1f, 0.75f);
                }
            if (focusOn == null || (int)focusOn.def.group != Group) focusOn = first;
            if (focus == null) { if (focusOn != null) ShowDetail(focusOn); return; }
            focus.Clear();
            _tabIds = new int[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
                _tabIds[i] = tabs[i] != null ? focus.Register(UiRects.InCanvas((RectTransform)tabs[i].transform), tabs[i].gameObject) : -1;
            _ids = new int[cards.Length];
            int start = -1;
            for (int i = 0; i < cards.Length; i++)
            {
                WeaponCard card = cards[i];
                _ids[i] = -1;
                if (card == null || !card.gameObject.activeSelf) continue;
                _ids[i] = focus.Register(UiRects.InCanvas((RectTransform)card.transform), card.gameObject, on => card.SetFocused(on));
                if (card == focusOn) start = _ids[i];
            }
            _ballId = ballToggle != null ? focus.Register(UiRects.InCanvas((RectTransform)ballToggle.transform), ballToggle.gameObject) : -1;
            if (_ballId >= 0) focus.SetEnabled(_ballId, false);
            if (start >= 0) focus.Focus(start);
            if (focusOn != null) ShowDetail(focusOn);
        }

        void Update()
        {
            if (menu == null || !menu.IsOpen || root == null || !root.activeInHierarchy) return;
            int step = 0;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null) { if (keyboard.eKey.wasPressedThisFrame) step = 1; else if (keyboard.qKey.wasPressedThisFrame) step = -1; }
            Gamepad pad = Gamepad.current;
            if (pad != null) { if (pad.rightShoulder.wasPressedThisFrame) step = 1; else if (pad.leftShoulder.wasPressedThisFrame) step = -1; }
            if (step != 0) ShowGroup((Group + step + 4) % 4);
        }

        /// <summary>The mouse is over a card: show it and move keyboard focus there too.</summary>
        public void Hover(WeaponCard card)
        {
            if (menu == null || focus == null || card == null) return;
            int index = System.Array.IndexOf(menu.cards, card);
            if (index >= 0 && index < _ids.Length && _ids[index] >= 0) focus.Focus(_ids[index]);
            ShowDetail(card);
        }

        /// <summary>Fill the detail pane with this card's weapon.</summary>
        public void ShowDetail(WeaponCard card)
        {
            if (card == null || card.def == null) return;
            Focused = card;
            WeaponDef def = card.def;
            if (detailName != null) detailName.text = def.displayName;
            if (detailGroup != null)
            {
                detailGroup.text = GroupNames[Mathf.Clamp((int)def.group, 0, GroupNames.Length - 1)];
                detailGroup.color = WeaponCard.GroupColour((int)def.group);
            }
            if (detailBlurb != null) detailBlurb.text = def.blurb;
            if (detailPicture != null) detailPicture.texture = def.thumbnail;
            if (detailPower != null) detailPower.color = WeaponCard.PowerColour;
            if (detailSpeed != null) detailSpeed.color = WeaponCard.SpeedColour;
            SetBar(detailPower, def.power01);
            SetBar(detailSpeed, def.speed01);
            SetBar(detailReach, def.reach01);
            bool balls = card.ballToggle != null && ballToggle != null;
            if (ballToggle != null)
            {
                ballToggle.gameObject.SetActive(balls);
                if (balls) ballToggle.Refresh();
            }
            if (_ballId >= 0) focus.SetEnabled(_ballId, balls);
        }

        static void SetBar(Image bar, float value)
        {
            if (bar == null) return;
            var rect = bar.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }
    }
}
