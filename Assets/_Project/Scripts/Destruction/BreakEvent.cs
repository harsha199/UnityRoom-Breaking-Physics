using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>What came off an object in one hit (raised by <see cref="Breakable.Separated"/>).</summary>
    public struct BreakEvent
    {
        /// <summary>World-space hit point.</summary>
        public Vector3 point;
        /// <summary>The hit's impulse (N·s); zero for collisions, which the physics engine has already applied.</summary>
        public Vector3 impulse;
        public BreakKind kind;
        /// <summary>Parts that came off this hit (bodies and dust).</summary>
        public int newGroups;
        /// <summary>Their volume together, m³.</summary>
        public float separatedVolume;
        public BreakableMaterialProfile profile;
        public ImpactSource source;
        /// <summary>The bodies made for them (dust has none). Valid only during the callback.</summary>
        public List<PieceGroup> newGroupBodies;
    }
}
