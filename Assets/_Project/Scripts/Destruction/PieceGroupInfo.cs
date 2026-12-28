using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>One set of pieces still glued together. Pooled and reused by <see cref="BondSolver.CollectGroups"/>.</summary>
    public sealed class PieceGroupInfo
    {
        /// <summary>Same as <see cref="BondSolver.GroupOf"/> for its pieces; valid until the next break.</summary>
        public int id;
        public readonly List<int> pieces;
        public float massFraction;
        /// <summary>m³.</summary>
        public float volume;
        /// <summary>Mass-weighted centre, item space.</summary>
        public Vector3 centroid;
        /// <summary>Holds a wall-mounted piece, so it stays put (kinematic).</summary>
        public bool anchored;
        /// <summary>Smaller than the material's dust size: becomes a particle puff, not a body.</summary>
        public bool dust;

        internal PieceGroupInfo(int capacity) { pieces = new List<int>(capacity); }
    }
}
