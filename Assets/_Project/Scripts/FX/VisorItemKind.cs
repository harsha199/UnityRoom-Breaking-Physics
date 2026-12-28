namespace RageRoom
{
    /// <summary>What can stick to the safety visor (spec §6.14). New values go at the end.</summary>
    public enum VisorItemKind
    {
        GlassShard,
        Scratch,
        Chip,
        DustSmudge,
        Splinter,
        Juice,
        Seed,
        Powder,
        WaterDrop,
        Spark,
        Candy,
        Stuffing,
    }

    /// <summary>Which mask and normal map an item uses: a few shapes serve every kind.</summary>
    public enum VisorShape
    {
        Drop,
        Shard,
        Star,
        Smudge,
        Spark,
    }
}
