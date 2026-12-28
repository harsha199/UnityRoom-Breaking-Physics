namespace RageRoom
{
    /// <summary>The glue solver's numbers for one item, taken from its material profile (spec §6.2).</summary>
    public struct GlueParams
    {
        /// <summary>Bond strength: impulse (N·s) per m² of shared face, times the item's strength multiplier.</summary>
        public float strength;
        /// <summary>Distance (m) over which a hit's load falls to 1/e away from the contact.</summary>
        public float falloff;
        /// <summary>Share of a bond's overload that runs on into its neighbours as a crack.</summary>
        public float crackShare;
        /// <summary>Strength factor for bonds between chunks.</summary>
        public float betweenChunkFactor;
        /// <summary>Loads under this share of a bond's capacity do nothing.</summary>
        public float noEffectFraction;
        /// <summary>Volume (m³) of dust each broken bond releases.</summary>
        public float dustVolume;
        /// <summary>Strength factor for glass bonds inside an item of another material (a TV screen).</summary>
        public float glassBondFactor;
        /// <summary>
        /// How much of a crack's driving force breaking a bond uses up (0..1). 0: a crack runs on with the whole blow
        /// behind it, as in a bottle, a glass or a vase, which snap right through. 1: it runs on only with what is left
        /// over (Griffith), as in a wide, thick, edge-supported plate (a glass floor), where cracks stop short and
        /// grow hit by hit. Per item (Breakable.crackArrest).
        /// </summary>
        public float crackArrest;

        public static GlueParams From(BreakableMaterialProfile p, float strengthMultiplier = 1f, float crackArrest = 0f)
        {
            if (ReferenceEquals(p, null) || p == null)
                return new GlueParams { strength = float.PositiveInfinity, falloff = 0.04f, crackShare = 0f, betweenChunkFactor = 0.6f, noEffectFraction = 0.1f, dustVolume = 0f, glassBondFactor = 0.3f };
            return new GlueParams
            {
                strength = p.bondStrength * strengthMultiplier,
                falloff = p.loadFalloff,
                crackShare = p.crackShare,
                betweenChunkFactor = p.betweenChunkFactor,
                noEffectFraction = p.noEffectFraction,
                dustVolume = p.dustVolume,
                glassBondFactor = p.glassBondFactor,
                crackArrest = UnityEngine.Mathf.Clamp01(crackArrest),
            };
        }
    }
}
