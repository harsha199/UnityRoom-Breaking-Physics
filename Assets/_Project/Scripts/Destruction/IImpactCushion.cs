using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Something soft over part of a <see cref="Breakable"/> (a tyre's rubber round its rim): a blow there reaches the
    /// glue only in part. The push on the body is unchanged.
    /// </summary>
    public interface IImpactCushion
    {
        /// <summary>The share (0..1) of a blow at this world point that reaches what breaks.</summary>
        float DamageShare(Vector3 point);
    }
}
