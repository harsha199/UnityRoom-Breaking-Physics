using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The one place the UI's look lives: colours, sizes, timings, fonts and sprites. Screens read it and never carry
    /// their own numbers, so changing the look means changing this asset (built by Tools > Rage Room).
    /// </summary>
    [CreateAssetMenu(fileName = "UiTheme", menuName = "Break Here/UI Theme")]
    public sealed class UiTheme : ScriptableObject
    {
        /// <summary>The smallest touch target, in reference pixels (the canvas is 1920 x 1080 reference): about 44 pt on the smallest phone (an iPhone SE-class 1334 x 750 screen), more elsewhere.</summary>
        public const float MinTouchTarget = 132f;

        [Header("Colours")]
        public Color panel = new Color(0.04f, 0.04f, 0.07f, 0.88f);
        public Color edge = new Color(1f, 1f, 1f, 0.35f);
        public Color accent = new Color(1f, 0.07f, 0.09f, 1f);   // the HUD's red
        public Color accent2 = new Color(1f, 0.42f, 0.34f, 1f);   // lighter red
        public Color text = new Color(0.96f, 0.96f, 1f, 1f);
        public Color textDim = new Color(0.96f, 0.96f, 1f, 0.62f);
        public Color danger = new Color(1f, 0.28f, 0.2f, 1f);

        [Header("Sizes (reference pixels)")]
        public float corner = 18f;
        public float edgeWidth = 2f;
        public float pad = 24f;
        public float buttonHeight = 132f;

        [Header("Timings (seconds, real time)")]
        public float showSeconds = 0.22f;
        public float hideSeconds = 0.16f;
        public float pressSeconds = 0.08f;

        [Header("Fonts and sprites")]
        public Font display;
        public Font body;
        public Sprite panelSprite;
        public Sprite glowSprite;
        public Sprite noiseSprite;
        public Sprite cardSprite;
        public Sprite buttonSprite;
        public Sprite buttonPrimarySprite;
        public Sprite focusSprite;
        public Sprite barTrackSprite;
        public Sprite barFillSprite;
        public Sprite tickSprite;
        [Tooltip("The icon set; each sprite is named icon_<name>.")]
        public Sprite[] icons = new Sprite[0];

        /// <summary>An icon by its short name ("gear", "home"...), or null if there is none.</summary>
        public Sprite Icon(string name)
        {
            if (icons == null || string.IsNullOrEmpty(name)) return null;
            string full = "icon_" + name;
            for (int i = 0; i < icons.Length; i++)
                if (icons[i] != null && icons[i].name == full) return icons[i];
            return null;
        }

        /// <summary>An in-memory theme with the defaults above and no art, for tests and as a safe fallback.</summary>
        public static UiTheme Default() => CreateInstance<UiTheme>();
    }
}
