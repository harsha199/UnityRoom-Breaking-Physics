namespace RageRoom
{
    /// <summary>
    /// How a hand takes hold of a thing (spec §6.1). The kind names the family; each weapon's own measured finger curls are
    /// its <see cref="GripPose"/>.
    /// </summary>
    public enum GripKind
    {
        None,
        PowerWrap,
        Bat,
        Hammer,
        SwordTwo,
        KnifePinch,
        Pan,
        BallHold,
        BallCradle,
        Extinguisher,
        Pickup,
    }

    /// <summary>Reads the names the grip data uses ("power_wrap", "sword_two").</summary>
    public static class GripKinds
    {
        /// <summary>The kind named by a grip file; <see cref="GripKind.None"/> for a name it does not know.</summary>
        public static GripKind Parse(string name)
        {
            switch (name)
            {
                case "power_wrap": return GripKind.PowerWrap;
                case "bat": return GripKind.Bat;
                case "hammer": return GripKind.Hammer;
                case "sword_two": return GripKind.SwordTwo;
                case "knife_pinch": return GripKind.KnifePinch;
                case "pan": return GripKind.Pan;
                case "ball_hold": return GripKind.BallHold;
                case "ball_cradle": return GripKind.BallCradle;
                case "extinguisher": return GripKind.Extinguisher;
                case "pickup": return GripKind.Pickup;
                default: return GripKind.None;
            }
        }
    }
}
