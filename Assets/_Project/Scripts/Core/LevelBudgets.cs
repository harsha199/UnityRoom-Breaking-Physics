namespace RageRoom
{
    /// <summary>
    /// What each graphics level allows (spec §6.12). Everything that spawns bodies, particles or pooled sets reads its
    /// limit here, so raising a budget is one deliberate change per level, checked on a device build.
    /// </summary>
    public static class LevelBudgets
    {
        /// <summary>The level in use. Part 1 always runs at High; Part 3's settings screen changes it.</summary>
        public static GraphicsLevel Current { get; internal set; } = GraphicsLevel.High;

        /// <summary>Rigidbodies that may be awake at once.</summary>
        public static int AwakeBodies => Pick(120, 180, 250, 400);

        /// <summary>New bodies a single frame may create; the rest of that frame's breaks become dust.</summary>
        public static int NewBodiesPerFrame => Pick(40, 60, 80, 120);

        /// <summary>Particles for stuffing, dust, juice and powder.</summary>
        public static int Particles => Pick(300, 600, 1000, 2000);

        /// <summary>Cloth particles for every soft item together (§6.12); ClothWorld grants 80% and keeps 20% for cuts.</summary>
        public static int ClothParticles => Pick(1500, 3000, 5000, 8000);

        /// <summary>Cloth substeps per 1/50 s tick.</summary>
        public static int ClothSubsteps => Pick(2, 3, 3, 4);

        /// <summary>Stuffing tufts: half of <see cref="Particles"/> (dust, juice and powder keep the other half).</summary>
        public static int Stuffing => Pick(150, 300, 500, 1000);

        /// <summary>Candy pieces that may be loose at once (the piñata).</summary>
        public static int Candy => Pick(20, 40, 60, 100);

        /// <summary>Loose parts of a broken thing that roll or flutter by themselves (gears, wheels, pages); past this they fall like any shard.</summary>
        public static int MovingParts => Pick(12, 16, 24, 40);

        /// <summary>Sheets of paper in the room's one pool; the oldest is thrown again.</summary>
        public static int PaperSheets => Pick(30, 45, 60, 100);

        /// <summary>Tiers of the champagne tower: 3 tiers is 14 coupes, 4 is 30, 5 is 55.</summary>
        public static int ChampagneTiers => Pick(3, 4, 4, 5);

        /// <summary>The physics step, seconds.</summary>
        public static float PhysicsStep => Pick(1f / 50f, 1f / 60f, 1f / 90f, 1f / 120f);

        /// <summary>Share of the full effect count to play.</summary>
        public static float EffectsDensity => Pick(0.5f, 0.75f, 1f, 1f);

        /// <summary>Whether visor drops and shards bend the view (Low uses plain sprites).</summary>
        public static bool VisorRefraction => Current != GraphicsLevel.Low;

        /// <summary>
        /// Broken sets kept ready per fractured prefab, so nothing is instantiated after loading. Not in §6.12's table:
        /// the builder's addition for the debris pools.
        /// </summary>
        public static int PooledSetsPerPrefab => Pick(8, 12, 16, 24);

        static T Pick<T>(T low, T medium, T high, T ultra)
        {
            switch (Current)
            {
                case GraphicsLevel.Low: return low;
                case GraphicsLevel.Medium: return medium;
                case GraphicsLevel.Ultra: return ultra;
                default: return high;
            }
        }
    }
}
