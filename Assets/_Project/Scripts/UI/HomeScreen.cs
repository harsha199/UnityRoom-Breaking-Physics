using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// The home screen (the MainMenu scene): the title over a slowly panning picture of the Neon Room, Free Smash, Settings, Credits,
    /// Quit (not on a phone), and the world card. Free Smash has focus when it opens, so Enter or the pad's A starts a game.
    /// </summary>
    [AddComponentMenu("Rage Room/Home Screen")]
    public sealed class HomeScreen : MonoBehaviour
    {
        public TextAsset worldsJson;
        public SceneLoader loader;
        public SettingsScreen settingsScreen;
        public CreditsPanel credits;
        [Tooltip("On mainRoot, so keys move focus only while the main page shows.")]
        public UiFocus focus;
        public GameObject mainRoot;
        public Text titleText;
        public UiButton freeSmash, settingsButton, creditsButton, quitButton;
        public WorldCard worldCard;
        [Tooltip("One button for each world after the first, in the catalog's order.")]
        public UiButton[] roomButtons = new UiButton[0];
        [Tooltip("The card's picture for each world, in the catalog's order.")]
        public Sprite[] worldPictures = new Sprite[0];
        public Sprite settingsPicture, creditsPicture, quitPicture;
        [Tooltip("The picture's two layers (far and near) and the dark veil over them.")]
        public Image backLayer, frontLayer, scrim;
        public float backSway = 36f, frontSway = 90f, swayRadiansPerSecond = 0.16f;

        public UiButton FocusedButton { get; private set; }
        public World Selected { get; private set; }

        float _time;

        void Awake()
        {
            World[] worlds = WorldCatalog.Load(worldsJson);
            Selected = worlds.Length > 0 ? worlds[0] : null;
            if (worldCard != null) worldCard.Bind(Selected);
            if (quitButton != null && Application.isMobilePlatform) quitButton.gameObject.SetActive(false); // a phone has no Quit: the home button leaves
            if (freeSmash != null) freeSmash.Clicked += StartFreeSmash;
            for (int i = 0; i < roomButtons.Length && i + 1 < worlds.Length; i++)
            {
                string path = worlds[i + 1].scenePath;
                if (roomButtons[i] == null) continue;
                int index = i + 1;
                roomButtons[i].Clicked += () => { if (loader != null) loader.Load(path); };
                roomButtons[i].Highlighted += () => ShowCard(worlds[index], index);
            }
            if (freeSmash != null && worlds.Length > 0) freeSmash.Highlighted += () => ShowCard(worlds[0], 0);
            Describe(settingsButton, "Settings", "Picture, sound, controls and how hard the hits feel.", settingsPicture);
            Describe(creditsButton, "Credits", "Who made the models, textures, sounds and fonts.", creditsPicture);
            Describe(quitButton, "Quit", "Close the game. Your settings are kept.", quitPicture);
            if (settingsButton != null) settingsButton.Clicked += ShowSettings;
            if (quitButton != null) quitButton.Clicked += Application.Quit;
            if (settingsScreen != null)
            {
                settingsScreen.BackRequested += ShowMain;
                if (settingsScreen.root != null) settingsScreen.root.SetActive(false);
            }
            if (credits != null)
            {
                credits.Bind(null); // the page's own arrows and Back button
                if (creditsButton != null) creditsButton.Clicked += credits.Show;
                credits.Closed += ShowMain;
                if (credits.focus != null) credits.focus.Back += credits.Hide;
            }
        }

        void Start()
        {
            // A game leaves the mouse locked to the crosshair; here it is for clicking buttons.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ShowMain();
        }

        // The card follows the button being looked at; Selected stays what Free Smash starts.
        void ShowCard(World world, int index) => ShowCard(world, index < worldPictures.Length ? worldPictures[index] : null);

        void ShowCard(World about, Sprite picture)
        {
            if (worldCard == null) return;
            worldCard.Bind(about);
            if (worldCard.picture != null && picture != null) worldCard.picture.sprite = picture;
        }

        // The other buttons use the card too, so it never talks about something else than what is highlighted.
        void Describe(UiButton button, string name, string line, Sprite picture)
        {
            if (button == null) return;
            var about = new World { displayName = name, description = line };
            button.Highlighted += () => ShowCard(about, picture);
        }

        public void StartFreeSmash()
        {
            if (Selected != null && loader != null) loader.Load(Selected.scenePath);
        }

        public void ShowSettings()
        {
            if (settingsScreen == null) return;
            if (mainRoot != null) mainRoot.SetActive(false);
            if (settingsScreen.root != null) settingsScreen.root.SetActive(true);
            settingsScreen.Show(SettingsTab.Graphics);
        }

        public void ShowMain()
        {
            if (settingsScreen != null && settingsScreen.root != null) settingsScreen.root.SetActive(false);
            if (mainRoot != null) mainRoot.SetActive(true);
            if (focus == null) return;
            focus.Clear();
            FocusedButton = null;
            int first = Reg(freeSmash);
            foreach (UiButton room in roomButtons) if (room != null) Reg(room);
            Reg(settingsButton);
            Reg(creditsButton);
            if (quitButton != null && quitButton.gameObject.activeSelf) Reg(quitButton);
            focus.Focus(first);
        }

        int Reg(UiButton button)
        {
            return focus.Register(UiRects.InCanvas((RectTransform)button.transform), button.gameObject, on =>
            {
                button.SetFocused(on);
                if (on) FocusedButton = button;
            });
        }

        // The picture drifts to and fro on unscaled time, the near layer further than the far one.
        void Update()
        {
            _time += Time.unscaledDeltaTime;
            float s = Mathf.Sin(_time * swayRadiansPerSecond);
            if (backLayer != null) ((RectTransform)backLayer.transform).anchoredPosition = new Vector2(s * backSway, 0f);
            if (frontLayer != null) ((RectTransform)frontLayer.transform).anchoredPosition = new Vector2(s * frontSway, 0f);
        }
    }
}
