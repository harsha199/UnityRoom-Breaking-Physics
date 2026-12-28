using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>
    /// The weapon menu (spec §6.8): all eighteen weapons on cards, opened with Tab or the phone's weapons button. While
    /// it is open the game does not stop, it slows to a tenth, so a swing in flight finishes, a held bottle stays in your
    /// hand and a falling shelf keeps falling, just slowly. Time comes back through <see cref="TimeControl"/>, which
    /// takes the slowest of everything that is slowing it, so closing the menu during a hit-stop or slow motion leaves
    /// that effect running and nothing else.
    /// </summary>
    [AddComponentMenu("Rage Room/Weapon Menu")]
    public class WeaponMenu : MonoBehaviour
    {
        /// <summary>How fast time runs while the menu is open.</summary>
        public const float OpenTimeScale = 0.1f;

        public Arsenal arsenal;

        [Tooltip("The eighteen cards, in the arsenal's order (the builder places them in a six by three grid).")]
        public WeaponCard[] cards = new WeaponCard[0];

        [Tooltip("Everything the menu shows; off while closed.")]
        public GameObject panel;

        public CreditsPanel credits;

        [Tooltip("The cards and the detail pane (Part 3a).")]
        public WeaponPicker picker;

        [Tooltip("Opens the Credits page.")]
        public UiClick creditsButton;

        [Tooltip("Part 3 turns the menu off where choosing a weapon would spoil a challenge (the Challenge Hall).")]
        public bool available = true;

        public bool IsOpen { get; private set; }

        /// <summary>The frame the menu last closed in (the pause menu ignores the Esc that closed it).</summary>
        public int ClosedFrame { get; private set; } = -1;

        bool _recapture; // the mouse was captured when the menu opened, so close captures it again

        void Awake()
        {
            if (panel != null) panel.SetActive(false);
            if (credits != null)
            {
                credits.Bind(creditsButton);
                if (credits.focus != null) credits.focus.Back += OnBack;
            }
            if (picker != null)
            {
                picker.menu = this;
                if (picker.focus != null) picker.focus.Back += OnBack;
            }
        }

        int _backFrame = -1;

        // Esc, or the pad's B: back from Credits to the picker, then out of the menu. Once a frame, so the key that closed
        // Credits cannot also close the menu.
        void OnBack()
        {
            if (!IsOpen || _backFrame == Time.frameCount) return;
            _backFrame = Time.frameCount;
            if (credits != null && credits.root != null && credits.root.activeSelf) credits.Hide();
            else End(false); // Esc frees the mouse (the player's own handler); the menu goes and leaves it free
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.tabKey.wasPressedThisFrame)
            {
                if (PauseMenu.AnyOpen) return; // Tab belongs to the pause menu's focus while it is up
                if (IsOpen) Close();
                else Open();
            }
            else if (IsOpen && keyboard.escapeKey.wasPressedThisFrame && picker == null)
            {
                End(false); // no picker (an older scene): Esc closes it as it always did
            }
        }

        /// <summary>Show the menu and slow time to a tenth. Does nothing while <see cref="available"/> is off.</summary>
        public void Open()
        {
            if (IsOpen || !available) return;
            IsOpen = true;
            MenuState.Push(this);
            if (panel != null) panel.SetActive(true);
            Transform line = panel != null ? panel.transform.Find("Title Accent") : null;
            if (line != null) line.GetComponent<Image>().color = WeaponCard.PowerColour;
            foreach (WeaponCard card in cards)
            {
                if (card == null) continue;
                card.Refresh();
                card.ShowAsCurrent(arsenal != null && card.def != null && arsenal.Current == card.def);
            }
            if (picker != null) picker.OnOpened();
            if (!Application.isMobilePlatform)
            {
                _recapture = Cursor.lockState == CursorLockMode.Locked;
                Cursor.lockState = CursorLockMode.None; // the cards are clicked with a free mouse
                Cursor.visible = true;
            }
            TimeControl.HoldScale(this, OpenTimeScale);
        }

        /// <summary>Hide the menu and give time back (to the speed of whatever else is still slowing it, else exactly 1).</summary>
        public void Close() => End(true);

        void End(bool recapture)
        {
            if (!IsOpen) return;
            IsOpen = false;
            MenuState.Pop(this);
            ClosedFrame = Time.frameCount;
            if (credits != null) credits.Hide();
            if (panel != null) panel.SetActive(false);
            TimeControl.ReleaseScale(this);
            if (!Application.isMobilePlatform && recapture && _recapture)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            _recapture = false;
        }

        /// <summary>Take the card's weapon and close. False (and the menu stays) if the weapon can't be taken now, e.g. in the middle of a swing.</summary>
        public bool Choose(WeaponCard card)
        {
            if (card == null || card.def == null || arsenal == null) return false;
            if (!arsenal.Equip(card.def.id)) return false;
            Close();
            return true;
        }

        void OnDisable()
        {
            if (IsOpen) End(true); // never leave time slowed
        }
    }
}
