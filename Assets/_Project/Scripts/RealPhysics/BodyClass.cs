namespace RageRoom
{
    /// <summary>How much solver accuracy a body gets (spec §6.13: "accuracy goes where it's needed").</summary>
    public enum BodyClass
    {
        /// <summary>Most items: 8 position and 2 velocity iterations.</summary>
        Default,
        /// <summary>Pieces of stacks that must stand (towers, shelves of plates): 12 and 4.</summary>
        Stacked,
        /// <summary>Shards and small debris: 4 and 1, with speculative continuous collision.</summary>
        SmallDebris
    }
}
