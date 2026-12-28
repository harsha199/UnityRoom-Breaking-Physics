using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A weapon hanging on the wall rack. Tap it (touch), or look at it and press E (desktop), to switch to it.
    /// Needs a collider. 'weaponIndex' is the weapon's place in the <see cref="Arsenal"/> (0-17 in the test room).
    /// </summary>
    [AddComponentMenu("Rage Room/Weapon Pickup")]
    public class WeaponPickup : MonoBehaviour
    {
        [Min(0)] public int weaponIndex;
    }
}
