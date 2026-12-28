using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    public enum PausePage { Main, ConfirmReset, Settings }

    /// <summary>
    /// The pause menu (Part 3a): Esc, the pad's Start or the phone's pause button. Resume, Weapons, Reset room (asks first),
    /// Settings and Home. While it is open time is held at 0 through <see cref="TimeControl.HoldScale"/>, so a hit-stop or
    /// slow motion in progress carries on when you resume (the slowest of everything wins), and time comes back exactly.
    /// </summary>
    [AddComponentMenu("Rage Room/Pause Menu")]
    public sealed class PauseMenu : MonoBehaviour
    {
        public WeaponMenu weaponMenu;
        public GameObject panel, mainRoot, mainPage, confirmPage;
        [Tooltip("On mainRoot, so keys move focus only while the main or confirm page shows.")]
        public UiFocus focus;
        public UiButton resume, weapons, reset, settings, home, confirmYes, confirmNo;
        public SettingsScreen settingsScreen;
        [Tooltip("Home loads this scene through the loader.")]
        public SceneLoader sceneLoader;
        public string homeScene = "";

        public bool IsOpen { get; private set; }
        public PausePage Page { get; private set; }
        public UiButton FocusedButton { get; private set; }

        /// <summary>Home was chosen (the scene loader, if there is one, loads the main menu after this).</summary>
        public event Action HomeRequested;

        bool _recapture;
        int _resetId;
        int _openFrame = -1, _backFrame = -1;

        void Awake()
        {
            AnyOpen = false; // a fresh menu means a fresh scene
            if (panel != null) panel.SetActive(false);
            if (resume != null) resume.Clicked += Resume;
            if (weapons != null) weapons.Clicked += OpenWeapons;
            if (reset != null) reset.Clicked += () => ShowPage(PausePage.ConfirmReset);
            if (settings != null) settings.Clicked += ShowSettings;
            if (home != null) home.Clicked += GoHome;
            if (confirmYes != null) confirmYes.Clicked += ConfirmReset;
            if (confirmNo != null) confirmNo.Clicked += () => ShowPage(PausePage.Main);
            if (focus != null) focus.Back += OnBack;
            if (settingsScreen != null) settingsScreen.BackRequested += () => ShowPage(PausePage.Main);
        }

        void Update()
        {
            if (IsOpen) return;
            Keyboard keyboard = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool pressed = (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            if (pressed && _closedFrame != Time.frameCount && !(weaponMenu != null && (weaponMenu.IsOpen || weaponMenu.ClosedFrame == Time.frameCount))) Open();
        }

        /// <summary>The pause menu is up (the keys and the buttons of the game behind it do nothing meanwhile).</summary>
        public static bool AnyOpen { get; private set; }

        /// <summary>True on the frame a menu closed, and the one after: the click that closed it is not for the game.</summary>
        public static bool ClosedThisFrame => Time.frameCount >= s_closedFrame && Time.frameCount - s_closedFrame <= 1;
        static int s_closedFrame = -10;

        int _closedFrame = -1;

        public void Open()
        {
            if (IsOpen || (weaponMenu != null && weaponMenu.IsOpen)) return;
            IsOpen = true;
            AnyOpen = true;
            MenuState.Push(this);
            _openFrame = Time.frameCount;
            if (panel != null) panel.SetActive(true);
            ShowPage(PausePage.Main);
            TimeControl.HoldScale(this, 0f);
            if (!Application.isMobilePlatform)
            {
                _recapture = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        /// <summary>Close the menu and give time back (to the speed of whatever else is still slowing it, else exactly 1).</summary>
        public void Resume()
        {
            if (!IsOpen) return;
            IsOpen = false;
            AnyOpen = false;
            MenuState.Pop(this);
            _closedFrame = s_closedFrame = Time.frameCount;
            if (panel != null) panel.SetActive(false);
            TimeControl.ReleaseScale(this);
            if (!Application.isMobilePlatform && _recapture)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            _recapture = false;
        }

        public void OpenWeapons()
        {
            if (weaponMenu == null) return;
            Resume();
            weaponMenu.Open();
        }

        public void ShowSettings()
        {
            if (settingsScreen == null) return;
            Page = PausePage.Settings;
            if (mainRoot != null) mainRoot.SetActive(false);
            if (settingsScreen.root != null) settingsScreen.root.SetActive(true);
            settingsScreen.Show(SettingsTab.Graphics);
        }

        void GoHome()
        {
            Resume(); // the next scene starts at full speed
            HomeRequested?.Invoke();
            if (sceneLoader != null && !string.IsNullOrEmpty(homeScene)) sceneLoader.Load(homeScene);
        }

        void ConfirmReset()
        {
            RoomReset.Run();
            ShowPage(PausePage.Main);
        }

        public void ShowPage(PausePage page)
        {
            bool fromSettings = Page == PausePage.Settings;
            Page = page;
            if (settingsScreen != null && settingsScreen.root != null) settingsScreen.root.SetActive(false);
            if (mainRoot != null) mainRoot.SetActive(true);
            if (mainPage != null) mainPage.SetActive(page == PausePage.Main);
            if (confirmPage != null) confirmPage.SetActive(page == PausePage.ConfirmReset);
            if (focus == null) return;
            focus.Clear();
            FocusedButton = null;
            if (page == PausePage.ConfirmReset)
            {
                Reg(confirmYes);
                focus.Focus(Reg(confirmNo)); // the safe answer first
                return;
            }
            int first = Reg(resume);
            Reg(weapons);
            _resetId = Reg(reset);
            int settingsId = Reg(settings);
            Reg(home);
            focus.Focus(fromSettings ? settingsId : first);
        }

        int Reg(UiButton button)
        {
            return focus.Register(UiRects.InCanvas((RectTransform)button.transform), button.gameObject, on =>
            {
                button.SetFocused(on);
                if (on) FocusedButton = button;
            });
        }

        // Esc / B: decline the reset, or leave the menu. Once a frame, and never on the frame it opened (the Esc that opened it).
        void OnBack()
        {
            if (!IsOpen || _backFrame == Time.frameCount || _openFrame == Time.frameCount) return;
            _backFrame = Time.frameCount;
            if (Page == PausePage.ConfirmReset) { ShowPage(PausePage.Main); focus.Focus(_resetId); }
            else Resume();
        }

        void OnDisable()
        {
            if (IsOpen) Resume(); // never leave time stopped
        }

        void OnDestroy()
        {
            AnyOpen = false;
            MenuState.Pop(this);
        }
    }
}
