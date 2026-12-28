using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// One weapon in the menu: its picture, its name and three bars (spec §6.8). The bars are not typed in: Power, Speed
    /// and Reach are read from the <see cref="WeaponDef"/>, which worked them out from the model's own mass, balance and
    /// size (<see cref="WeaponPhysics.MenuStats"/>), so a heavier model shows a longer bar.
    /// </summary>
    [AddComponentMenu("Rage Room/Weapon Card (UI)")]
    public class WeaponCard : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler
    {
        public WeaponDef def;
        public WeaponMenu menu;
        public WeaponPicker picker;
        [Tooltip("The bright tick shown on the weapon in your hands.")]
        public Image equippedTick;
        [Tooltip("The ring shown while the card has keyboard, pad or mouse focus.")]
        public Image focusRing;
        public Text nameLabel;
        public RawImage thumbnail;
        public Image frame;
        public Image powerBar, speedBar, reachBar;
        [Tooltip("The bars' values, 0-10.")]
        public Text powerValue, speedValue, reachValue;

        [Tooltip("Only the Balls card has one: baseball or football.")]
        public BallToggle ballToggle;

        /// <summary>What the bars show, 0-1 (the weapon's own numbers).</summary>
        public float PowerShown { get; private set; }
        public float SpeedShown { get; private set; }
        public float ReachShown { get; private set; }

        /// <summary>The neon colour of a group (0 SMASH, 1 CUT, 2 THROW, 3 SPRAY).</summary>
        public static Color GroupColour(int group) => GroupColours[Mathf.Clamp(group, 0, GroupColours.Length - 1)];

        /// <summary>A card's face: near black, so pictures and text stand out.</summary>
        public static readonly Color CardFace = new Color(0.085f, 0.08f, 0.115f, 1f);

        /// <summary>The stat bars, set as the menu is shown so a room built before a colour change still gets it.</summary>
        public static readonly Color PowerColour = new Color(1f, 0.16f, 0.18f, 1f), SpeedColour = new Color(1f, 0.74f, 0.68f, 1f);

        static readonly Color[] GroupColours =
        {
            new Color(1f, 0.16f, 0.18f), // smash: red
            new Color(1f, 0.74f, 0.68f), // cut: pale steel red
            new Color(1f, 0.46f, 0.16f), // throw: orange
            new Color(1f, 0.8f, 0.2f),   // spray: amber
        };

        void Awake() => Refresh();

        /// <summary>Show the weapon's name, picture and bars again (the weapon's numbers may have changed).</summary>
        public void Refresh()
        {
            if (def == null) return;
            Transform strip = transform.Find("Group Strip");
            if (strip != null) strip.GetComponent<Image>().color = GroupColour((int)def.group);
            if (nameLabel != null) nameLabel.text = def.displayName;
            if (thumbnail != null) thumbnail.texture = def.thumbnail;
            PowerShown = Mathf.Clamp01(def.power01);
            SpeedShown = Mathf.Clamp01(def.speed01);
            ReachShown = Mathf.Clamp01(def.reach01);
            if (powerBar != null) powerBar.color = PowerColour;
            if (speedBar != null) speedBar.color = SpeedColour;
            SetBar(powerBar, PowerShown);
            SetBar(speedBar, SpeedShown);
            SetBar(reachBar, ReachShown);
            SetValue(powerValue, PowerShown);
            SetValue(speedValue, SpeedShown);
            SetValue(reachValue, ReachShown);
            if (ballToggle != null) ballToggle.Refresh();
            ShowAsCurrent(false);
        }

        /// <summary>Light the frame of the weapon in your hands.</summary>
        public void ShowAsCurrent(bool current)
        {
            if (frame == null || def == null) return;
            // A solid dark face; the weapon in your hands glows faintly in its group's colour.
            frame.color = current ? Color.Lerp(CardFace, GroupColour((int)def.group), 0.28f) : CardFace;
            if (equippedTick != null) equippedTick.enabled = current;
        }

        /// <summary>Show or hide the focus ring (called by the picker's focus).</summary>
        public void SetFocused(bool focused)
        {
            if (focusRing != null) focusRing.enabled = focused;
            if (focused && picker != null) picker.ShowDetail(this);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (picker != null) picker.Hover(this);
        }

        static void SetBar(Image bar, float value)
        {
            if (bar == null) return;
            var rect = bar.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(value, 1f); // a bar is its track's width times the value
        }

        static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" };

        static void SetValue(Text label, float value)
        {
            if (label != null) label.text = Digits[Mathf.Clamp(Mathf.RoundToInt(value * 10f), 0, 10)];
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (menu != null) menu.Choose(this);
        }
    }
}
