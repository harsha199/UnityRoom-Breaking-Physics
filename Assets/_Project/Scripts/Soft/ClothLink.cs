namespace RageRoom
{
    /// <summary>What a link holds the cloth to (spec §6.4): its length, the diagonals against shear, and two-apart links against bending.</summary>
    public enum LinkKind
    {
        Stretch,
        Shear,
        Bend,
        Peg,
    }

    /// <summary>One XPBD distance link between two particles. A bend link skips over <see cref="mid"/> (−1 otherwise).</summary>
    public struct ClothLink
    {
        public int a, b, mid;
        public float rest, compliance;
        public LinkKind kind;
        public bool cuttable, alive;
    }
}
