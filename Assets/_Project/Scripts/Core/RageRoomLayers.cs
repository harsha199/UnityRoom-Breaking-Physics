using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Layer names the kit uses. "Tools > Rage Room > 1. Setup Project" creates them.
    /// Everything still works without them, just with fewer optimisations.
    /// </summary>
    public static class RageRoomLayers
    {
        public const string PlayerLayerName = "Player";
        public const string DebrisLayerName = "Debris";
        public const string FreshDebrisLayerName = "DebrisFresh";

        static bool s_cached;
        static int s_player = -1;
        static int s_debris = -1;
        static int s_freshDebris = -1;

        /// <summary>Layer index, or -1 if this project doesn't have the layer.</summary>
        public static int Player { get { Cache(); return s_player; } }

        /// <summary>Layer index, or -1 if this project doesn't have the layer.</summary>
        public static int Debris { get { Cache(); return s_debris; } }

        /// <summary>Layer index, or -1 if this project doesn't have the layer.</summary>
        public static int FreshDebris { get { Cache(); return s_freshDebris; } }

        /// <summary>Bit mask containing only the Player layer (0 if the layer is missing).</summary>
        public static int PlayerMask => Player >= 0 ? 1 << Player : 0;

        /// <summary>Bit mask of both layers broken pieces live on (0 if they are missing).</summary>
        public static int DebrisMask => (Debris >= 0 ? 1 << Debris : 0) | (FreshDebris >= 0 ? 1 << FreshDebris : 0);

        /// <summary>
        /// Collision rules the destruction system relies on:
        /// brand-new fragments ignore each other for a moment, so pieces that spawn touching don't shove
        /// each other apart; and the player capsule walks through debris instead of climbing over shards.
        /// </summary>
        public static void ApplyCollisionRules()
        {
            if (FreshDebris >= 0) Physics.IgnoreLayerCollision(FreshDebris, FreshDebris, true);
            if (Player >= 0)
            {
                if (Debris >= 0) Physics.IgnoreLayerCollision(Player, Debris, true);
                if (FreshDebris >= 0) Physics.IgnoreLayerCollision(Player, FreshDebris, true);
            }
        }

        static void Cache()
        {
            if (s_cached) return;
            s_cached = true;
            s_player = LayerMask.NameToLayer(PlayerLayerName);
            s_debris = LayerMask.NameToLayer(DebrisLayerName);
            s_freshDebris = LayerMask.NameToLayer(FreshDebrisLayerName);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession() => s_cached = false;
    }
}
