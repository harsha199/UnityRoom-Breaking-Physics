namespace RageRoom
{
    /// <summary>How a weapon is used (spec §6.6).</summary>
    public enum WeaponKind
    {
        /// <summary>Swung, and breaks things by the blow: bat, hammer, pan.</summary>
        Blunt,
        /// <summary>Swung, and cuts with its edge as well (spec §6.3): katana, axe, knife.</summary>
        Blade,
        /// <summary>Thrown by hand: stones and balls.</summary>
        Thrown,
        /// <summary>Rolled along the floor, or thrown: the bowling ball.</summary>
        Rolled,
        /// <summary>Sprays, then is thrown: the fire extinguisher.</summary>
        Spray,
    }

    /// <summary>The menu's four groups (spec §6.8): Smash 9, Cut 5, Throw 3, Spray 1.</summary>
    public enum WeaponGroup
    {
        Smash,
        Cut,
        Throw,
        Spray,
    }
}
