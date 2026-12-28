namespace RageRoom
{
    /// <summary>What one graphics level sets (spec §6.12), as plain data.</summary>
    public struct LevelRow
    {
        public float renderScale;
        public float shadowDistance;
        public int shadowCascades;
        public int msaa;
        public int defaultFrameCap;
        public bool ambientOcclusion;
    }
}
