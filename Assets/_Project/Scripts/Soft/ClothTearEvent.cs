using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What a cut or tear did (spec §6.4): where, how long across the cloth, whether a blade did it, and how many links
    /// went. <see cref="links"/> = 0 reports a scrap too small to keep, removed so the scene can show it as threads.
    /// </summary>
    public struct ClothTearEvent
    {
        public Vector3 point;
        public float length;
        public bool byBlade;
        public int links;
    }
}
