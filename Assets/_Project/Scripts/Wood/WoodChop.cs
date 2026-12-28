using UnityEngine;

namespace RageRoom
{
    /// <summary>One blow of an edge, in the log's space.</summary>
    public struct WoodBlow
    {
        /// <summary>The real edge line of the blade, and the way it moves (unit length).</summary>
        public Vector3 edgeFrom, edgeTo, motion;
        /// <summary>J, already scaled by how sharp the blade is.</summary>
        public float energy;
    }

    public enum WoodGrain { Across, Along, End }

    /// <summary>Where and how deep a blow goes.</summary>
    public struct WoodBite
    {
        public Vector3 point, normal, edge, motion;
        /// <summary>Straight out of the log's side where it lands.</summary>
        public Vector3 outward;
        public float depth, edgeLength;
        public WoodGrain grain;
        /// <summary>0 = the edge lies along the grain, 1 = square across it.</summary>
        public float across;
        /// <summary>How deep under the original bark the edge ends up (m).</summary>
        public float below;
    }

    /// <summary>
    /// The arithmetic of an axe in wood: where the edge line really meets the log, how deep its energy takes it, and the wedge
    /// that comes out. Pure functions, no allocation.
    /// </summary>
    public static class WoodChop
    {
        const int EdgeSamples = 9;

        /// <summary>
        /// Drives the edge line along its motion into the wood. The depth is where the energy is used up: resistance × (depth ×
        /// length of edge in the wood). False if the edge passes the wood by, or only slides along it.
        /// </summary>
        public static bool Bite(WoodField wood, in WoodBlow blow, WoodProfile p, out WoodBite bite)
        {
            bite = default;
            Vector3 edge = blow.edgeTo - blow.edgeFrom;
            float length = edge.magnitude;
            if (length < 1e-4f || blow.energy <= 0f) return false;
            edge /= length;
            const float Back = 0.45f; // the blade may already be deep in when the hit is noticed: start well before
            System.Span<float> gaps = stackalloc float[EdgeSamples];
            float nearest = float.MaxValue;
            for (int i = 0; i < EdgeSamples; i++)
            {
                Vector3 from = Vector3.Lerp(blow.edgeFrom, blow.edgeTo, (i + 0.5f) / EdgeSamples) - blow.motion * Back;
                gaps[i] = float.MaxValue;
                if (!wood.Enter(from, blow.motion, 2f * Back, out float at, out Vector3 normal)) continue;
                gaps[i] = at;
                if (at >= nearest) continue;
                nearest = at;
                bite.point = from + blow.motion * at;
                bite.normal = normal;
            }
            if (nearest == float.MaxValue) return false;
            Vector2 ring = wood.Centre(Mathf.Clamp(Mathf.RoundToInt((bite.point.y - wood.Y(0)) / wood.Bark.Step), 0, wood.Rows - 1));
            var radial = new Vector3(bite.point.x - ring.x, 0f, bite.point.z - ring.y);
            bite.outward = radial.sqrMagnitude > 1e-6f && Vector3.Dot(radial, blow.motion) < 0f ? radial.normalized
                : new Vector3(-blow.motion.x, 0f, -blow.motion.z).normalized;
            // on the steep side of an old notch the blade slides on down into it and still bites
            float square = Mathf.Max(-Vector3.Dot(blow.motion, bite.normal), -0.8f * Vector3.Dot(blow.motion, bite.outward));
            if (square < 0.2f) return false; // sliding along the surface

            bool end = Mathf.Abs(bite.normal.y) > 0.9f && (bite.point.y < wood.Y(0) + 0.002f || bite.point.y > wood.Y(wood.Rows - 1) - 0.002f);
            float off = Mathf.Acos(Mathf.Clamp01(Mathf.Abs(edge.y))) * Mathf.Rad2Deg;
            bite.across = end ? 0f : Mathf.Clamp01((off - 30f) / 30f);
            bite.grain = end ? WoodGrain.End : bite.across > 0.5f ? WoodGrain.Across : WoodGrain.Along;
            float resistance = p.resistance * Mathf.Lerp(p.alongGrain, 1f, bite.across), most = end ? p.deepest.z : Mathf.Lerp(p.deepest.y, p.deepest.x, bite.across);

            float low = 0f, high = most, piece = length / EdgeSamples;
            for (int k = 0; k < 18; k++)
            {
                float middle = 0.5f * (low + high), area = 0f;
                for (int i = 0; i < EdgeSamples; i++)
                    if (gaps[i] < float.MaxValue) area += piece * Mathf.Max(0f, middle - (gaps[i] - nearest));
                if (area * resistance > blow.energy * square) high = middle; else low = middle;
            }
            bite.depth = 0.5f * (low + high);
            bite.edge = edge;
            bite.motion = blow.motion;
            bite.edgeLength = length;
            // the middle of the edge, carried to first contact: the notch is centred on the blade, not on the bump it touched first
            Vector3 centre = Vector3.Lerp(blow.edgeFrom, blow.edgeTo, 0.5f) + blow.motion * (nearest - Back);
            bite.point = centre;
            Vector3 bottom = centre + blow.motion * bite.depth;
            bite.below = wood.Bark.Depth(bottom.x, bottom.y, bottom.z);
            return bite.depth > 0.0005f;
        }

        /// <summary>
        /// The wedge this bite takes out. 'towards' (0 = no preference) is the way along the surface the wood should break: to an
        /// end, or to an earlier notch, where it runs right out; otherwise it splits up to the surface along the grain.
        /// </summary>
        public static WoodNotch Notch(in WoodBite bite, WoodProfile p, Vector3 towards, bool runsOut)
        {
            Vector3 e = bite.edge, v = bite.motion;
            // the grain runs along the log whatever face the blade lands on: on the slope of an old notch 'outward' is still the bark's way
            Vector3 face = bite.grain == WoodGrain.End ? bite.normal : bite.outward;
            Vector3 outward = face - e * Vector3.Dot(face, e);
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : -v;
            Vector3 aside = Vector3.Cross(e, outward).normalized;
            float pick = Vector3.Dot(towards, aside);
            if (Mathf.Abs(pick) < 1e-4f) pick = Vector3.Dot(v, aside); // the chip lifts over the blade: on the side it leans to
            if (pick < 0f) aside = -aside;

            Vector3 bottom = bite.point + v * bite.depth;
            float angle = p.splitAngle * Mathf.Deg2Rad;
            if (bite.grain == WoodGrain.Across) angle = Mathf.Max(angle, Mathf.Atan(bite.below / p.longestChip));
            // an end: the wood splits down along the grain and out of the side; an edge: nearly level, out through it
            Vector3 split = bite.grain == WoodGrain.End ? aside * Mathf.Sin(angle) - outward * Mathf.Cos(angle)
                : aside * Mathf.Cos(runsOut ? 0.14f : angle) + outward * Mathf.Sin(runsOut ? 0.14f : angle);

            var notch = new WoodNotch { bottom = bottom, aside = aside, fibre = p.fibre };
            Vector3 bladeSide = Vector3.Cross(e, v);
            if (Vector3.Dot(bladeSide, split) < 0f) bladeSide = -bladeSide;
            Vector3 splitSide = Vector3.Cross(e, split);
            if (Vector3.Dot(splitSide, -v) < 0f) splitSide = -splitSide;
            // Leaving on the far side of a leaning blade, the wood above the blade can't stay up there on its own: it tears off square.
            if (Vector3.Dot(v, aside) < 0f) bladeSide = aside;
            notch.blade = WoodNotch.Plane(bladeSide, bottom);
            notch.split = WoodNotch.Plane(splitSide, bottom);
            float wall = Mathf.Lerp(p.wallAngle.y, p.wallAngle.x, bite.grain == WoodGrain.End ? 1f : bite.across) * Mathf.Deg2Rad;
            if (bite.grain == WoodGrain.Across) wall = Mathf.Lerp(wall, p.deepWallAngle * Mathf.Deg2Rad, bite.below / p.deepWallAt);
            Vector3 open = bite.grain == WoodGrain.End ? aside : outward;
            Vector3 half = e * (0.5f * bite.edgeLength);
            notch.wallA = WoodNotch.Plane(-e * Mathf.Sin(wall) + open * Mathf.Cos(wall), bottom + half);
            notch.wallB = WoodNotch.Plane(e * Mathf.Sin(wall) + open * Mathf.Cos(wall), bottom - half);
            notch.leaves = (aside * 0.6f - v * 0.5f + outward * 0.35f).normalized;

            // how far along the log that can reach
            float reach = bite.grain == WoodGrain.Across ? Mathf.Max(bite.below, bite.depth) / Mathf.Tan(runsOut ? 0.14f : angle) + 0.5f * bite.edgeLength
                : bite.grain == WoodGrain.End ? 0.35f : 0.5f * bite.edgeLength + bite.depth / Mathf.Tan(wall) + 0.05f;
            notch.from = bottom.y - reach - 0.02f;
            notch.to = bottom.y + reach + 0.02f;
            return notch;
        }
    }
}
