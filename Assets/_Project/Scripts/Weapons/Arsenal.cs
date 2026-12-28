using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Every weapon you can take (spec §6.6) and the one in your hands. A swung weapon is shown by the
    /// <see cref="SwingController"/>; a thrown, rolled or sprayed one holds the hands empty for the controller that
    /// uses it (throwing, the extinguisher). The number keys, the mouse wheel and the rack all come through here.
    /// </summary>
    [AddComponentMenu("Rage Room/Arsenal")]
    [DisallowMultipleComponent]
    public class Arsenal : MonoBehaviour
    {
        /// <summary>Keys 1-9 then 0 take these weapons, by id; the rest are reached with the wheel, the rack or the menu.</summary>
        public static readonly string[] NumberKeyOrder =
        {
            "baseball_bat", "iron_rod", "antique_katana_01", "chef_knife", "stones", "balls", "sledgehammer_01", "wooden_axe", "frying_pan", "bowling_ball",
        };

        [Tooltip("Every weapon, in the order the wheel and the rack go through them.")]
        public WeaponDef[] weapons = new WeaponDef[0];

        [Tooltip("The hands that swing each weapon, by the same index as 'weapons' (empty for a thrown or sprayed one).")]
        public MeleeWeapon[] hands = new MeleeWeapon[0];

        public SwingController swing;

        [Tooltip("Which ball the Balls weapon holds: the football (true) or the baseball (false). Set from the menu.")]
        [SerializeField] bool ballIsFootball;

        /// <summary>Raised when a weapon is taken.</summary>
        public event Action<WeaponDef> Equipped;

        /// <summary>The weapon in your hands (an index into <see cref="weapons"/>); the first at the start.</summary>
        public int CurrentIndex { get; private set; }

        public WeaponDef Current => CurrentIndex >= 0 && CurrentIndex < weapons.Length ? weapons[CurrentIndex] : null;

        /// <summary>The Balls weapon throws the football instead of the baseball.</summary>
        public bool BallIsFootball
        {
            get => ballIsFootball;
            set => ballIsFootball = value;
        }

        /// <summary>Each hand sounds like the weapon it holds. Done here, from the data, so rooms already built have it too.</summary>
        void Awake()
        {
            for (int i = 0; i < hands.Length && i < weapons.Length; i++)
                if (hands[i] != null && weapons[i] != null) hands[i].voice = weapons[i].voice;
            if (Current != null) SoundLog.Holding(Current.id);
        }

        /// <summary>The weapon with this id, or -1.</summary>
        public int IndexOf(string id)
        {
            for (int i = 0; i < weapons.Length; i++)
                if (weapons[i] != null && weapons[i].id == id) return i;
            return -1;
        }

        /// <summary>Take a weapon. False if there is no such weapon, or you are in the middle of a swing.</summary>
        public bool Equip(int index)
        {
            if (index < 0 || index >= weapons.Length || weapons[index] == null) return false;
            if (swing != null && swing.IsBusy) return false;
            if (index == CurrentIndex) return true;
            if (swing != null)
            {
                MeleeWeapon hand = index < hands.Length ? hands[index] : null;
                if (hand != null) swing.Equip(swing.IndexOf(hand));
                else swing.Holster();
            }
            CurrentIndex = index;
            SoundLog.Holding(weapons[index].id);
            Equipped?.Invoke(weapons[index]);
            return true;
        }

        /// <summary>Take a weapon by its id ("baseball_bat", "stones"...).</summary>
        public bool Equip(string id) => Equip(IndexOf(id));

        /// <summary>The next weapon (+1) or the one before (-1), round the ring.</summary>
        public bool Cycle(int direction)
        {
            int count = weapons.Length;
            if (count == 0 || direction == 0) return false;
            int step = direction > 0 ? 1 : count - 1;
            return Equip((CurrentIndex + step) % count);
        }
    }
}
