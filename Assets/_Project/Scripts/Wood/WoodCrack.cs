using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A crack one blow opened and the next can finish: either a wedge at an edge, about to shatter, or a split across an end
    /// face, about to run the length of the piece. All in the log's space.
    /// </summary>
    public struct WoodCrack
    {
        public bool open;
        /// <summary>It splits the piece along the grain (else it is a wedge at an edge).</summary>
        public bool splits;
        /// <summary>Where the blow landed.</summary>
        public Vector3 at;
        /// <summary>The blow that opened it, and the way the wood will leave: the next one drives the same wedge out.</summary>
        public WoodBlow blow;
        public Vector3 towards;
        /// <summary>That way is open: the split runs right out there instead of rising to the surface.</summary>
        public bool runsOut;
        /// <summary>The wood that will come away, and how far it already stands proud (m).</summary>
        public WoodNotch notch;
        public float lift;
        /// <summary>The upright plane the crack runs in: x·normal.x + z·normal.y = offset.</summary>
        public Vector2 normal;
        public float offset;
        /// <summary>Which part of that plane is open: towards 'side', at least 'reach' that way, between two heights.</summary>
        public Vector2 side;
        public float reach, from, to, width;

        /// <summary>How far a point is from the crack, over the surface (m).</summary>
        public float Distance(Vector3 p)
        {
            if (!splits) return (p - at).magnitude;
            float across = p.x * normal.x + p.z * normal.y - offset, beyond = Mathf.Max(0f, Mathf.Max(from - p.y, p.y - to));
            return Mathf.Sqrt(across * across + beyond * beyond);
        }
    }
}
