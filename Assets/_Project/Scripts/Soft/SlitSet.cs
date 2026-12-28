using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The slits blades have cut in an upholstered surface (spec §6.4), as straight segments in its local space. A cut
    /// within 3 cm of a slit and within 20° of its direction joins it (the slit grows with each cut); any other starts a
    /// new one. Pure C#.
    /// </summary>
    public sealed class SlitSet
    {
        public const float JoinDistance = 0.03f;
        public const float JoinDegrees = 20f;

        readonly List<Vector3> _from = new List<Vector3>(8);
        readonly List<Vector3> _to = new List<Vector3>(8);

        public int Count => _from.Count;

        /// <summary>The length of every slit together (m).</summary>
        public float TotalLength
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < _from.Count; i++) sum += (_to[i] - _from[i]).magnitude;
                return sum;
            }
        }

        public float LengthOf(int slit) => (_to[slit] - _from[slit]).magnitude;
        public Vector3 FromOf(int slit) => _from[slit];
        public Vector3 ToOf(int slit) => _to[slit];

        /// <summary>Adds a cut; returns the slit it joined or started (−1 for a cut of no length).</summary>
        public int AddCut(Vector3 localFrom, Vector3 localTo)
        {
            Vector3 d = localTo - localFrom;
            float len = d.magnitude;
            if (len < 1e-5f) return -1;
            Vector3 dir = d / len;
            float cos = Mathf.Cos(JoinDegrees * Mathf.Deg2Rad);
            for (int i = 0; i < _from.Count; i++)
            {
                Vector3 s = _to[i] - _from[i];
                float sl = s.magnitude;
                if (sl < 1e-5f) continue;
                Vector3 sd = s / sl;
                if (Mathf.Abs(Vector3.Dot(sd, dir)) < cos) continue;
                if (SegmentDistance(_from[i], _to[i], localFrom, localTo) > JoinDistance) continue;
                // join: the slit runs from the furthest of the four ends back to the furthest forward, along its own line
                float a = 0f, b = sl;
                float pa = Vector3.Dot(localFrom - _from[i], sd), pb = Vector3.Dot(localTo - _from[i], sd);
                a = Mathf.Min(a, Mathf.Min(pa, pb));
                b = Mathf.Max(b, Mathf.Max(pa, pb));
                Vector3 origin = _from[i];
                _from[i] = origin + sd * a;
                _to[i] = origin + sd * b;
                return i;
            }
            _from.Add(localFrom);
            _to.Add(localTo);
            return _from.Count - 1;
        }

        /// <summary>Every slit as two points (from, to), appended to 'into'.</summary>
        public void Segments(List<Vector3> into)
        {
            for (int i = 0; i < _from.Count; i++) { into.Add(_from[i]); into.Add(_to[i]); }
        }

        public void Clear() { _from.Clear(); _to.Clear(); }

        /// <summary>The closest distance between segments p0p1 and q0q1.</summary>
        internal static float SegmentDistance(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1)
        {
            Vector3 u = p1 - p0, v = q1 - q0, w = p0 - q0;
            float a = Vector3.Dot(u, u), b = Vector3.Dot(u, v), c = Vector3.Dot(v, v), d = Vector3.Dot(u, w), e = Vector3.Dot(v, w);
            float den = a * c - b * b;
            float s, t;
            if (a < 1e-12f && c < 1e-12f) return w.magnitude;
            if (a < 1e-12f) { s = 0f; t = Mathf.Clamp01(e / c); }
            else if (c < 1e-12f) { t = 0f; s = Mathf.Clamp01(-d / a); }
            else
            {
                s = den > 1e-12f ? Mathf.Clamp01((b * e - c * d) / den) : 0f;
                t = (b * s + e) / c;
                if (t < 0f) { t = 0f; s = Mathf.Clamp01(-d / a); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - d) / a); }
            }
            return (w + u * s - v * t).magnitude;
        }
    }
}
