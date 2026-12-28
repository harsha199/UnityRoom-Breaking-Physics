namespace RageRoom
{
    /// <summary>
    /// What an item, a piece or a surface is really made of (spec §6.13). Its density, bounce, friction and rolling
    /// resistance live in <see cref="MaterialTable"/>. New values go at the end: prefabs store this as a number.
    /// </summary>
    public enum RealMaterial
    {
        Concrete,
        Tile,
        Plywood,
        Pine,
        Oak,
        Glass,
        Porcelain,
        Terracotta,
        Marble,
        Sandstone,
        Steel,
        CastIron,
        Brass,
        Aluminium,
        ABS,
        HDPE,
        Polycarbonate,
        Fruit,
        Cake,
        Watermelon,
        Pumpkin,
        PapierMache,
        BowlingResin,
        Football,
        Baseball,
        Cardboard,
        Paper,
        Leather,
        Electronics,
        // 4.1 (Part 2): soft goods. New values go at the end: prefabs store the number.
        Fabric,
        Foam,
        Sand,
        Candy
    }
}
