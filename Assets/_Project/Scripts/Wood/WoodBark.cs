using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A whole log's bark before anyone touched it: the distance from the middle of the tree at each angle and height. Every
    /// piece of the log keeps pointing at it, so any point can say how deep under the bark it is. The log stands along local Y,
    /// its middle at the origin. Made once, never changed.
    /// </summary>
    public sealed class WoodBark
    {
        public readonly int Angles, Rows;
        /// <summary>Which of the material's looks its wood has (WoodLog.look). Chips carry it with them.</summary>
        public readonly int Look;
        public readonly float Radius, Length, Bottom, Step;
        internal readonly float[] Cos, Sin;
        readonly float[] _r;

        /// <param name="flatBelly">A log that lies down: its underside (towards local +X) is flattened a little, so it rests and doesn't roll off.</param>
        public WoodBark(float radius, float length, int angles, int rows, int seed, bool flatBelly, int look = 0)
        {
            Angles = angles;
            Rows = rows;
            Look = Mathf.Clamp(look, 0, WoodVertex.Looks - 1);
            Radius = radius;
            Length = length;
            Bottom = -0.5f * length;
            Step = length / (rows - 1);
            Cos = new float[angles];
            Sin = new float[angles];
            for (int a = 0; a < angles; a++)
            {
                float angle = 2f * Mathf.PI * a / angles;
                Cos[a] = Mathf.Cos(angle);
                Sin[a] = Mathf.Sin(angle);
            }
            _r = new float[angles * rows];
            for (int j = 0; j < rows; j++)
            {
                float y = Bottom + j * Step, taper = 1f - 0.03f * (y / length);
                for (int a = 0; a < angles; a++)
                {
                    float r = radius * taper * (1f + 0.045f * WoodNoise.At(Cos[a] * 1.3f + seed, Sin[a] * 1.3f, y * 2f)
                                                   + 0.018f * WoodNoise.At(Cos[a] * 7f, Sin[a] * 7f + seed, y * 5f));
                    if (flatBelly && Cos[a] > 0.5f) r = Mathf.Min(r, 0.955f * radius / Cos[a]);
                    _r[j * angles + a] = r;
                }
            }
        }

        public float At(int row, int angle) => _r[row * Angles + angle];

        /// <summary>How deep under the original bark this point of the wood is (m, 0 on the bark).</summary>
        public float Depth(float x, float y, float z)
        {
            float turn = Mathf.Atan2(z, x) * Angles / (2f * Mathf.PI);
            if (turn < 0f) turn += Angles;
            int a = (int)turn;
            float fa = turn - a;
            if (a >= Angles) a -= Angles;
            int b = a + 1 == Angles ? 0 : a + 1;
            float up = Mathf.Clamp((y - Bottom) / Step, 0f, Rows - 1.0001f);
            int j = (int)up;
            float fj = up - j;
            float low = _r[j * Angles + a] * (1f - fa) + _r[j * Angles + b] * fa;
            float high = _r[(j + 1) * Angles + a] * (1f - fa) + _r[(j + 1) * Angles + b] * fa;
            return Mathf.Max(0f, low * (1f - fj) + high * fj - Mathf.Sqrt(x * x + z * z));
        }
    }

    /// <summary>Smooth random numbers in space, about -1 to 1: the same everywhere, every time.</summary>
    internal static class WoodNoise
    {
        public static float At(float x, float y, float z)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y), iz = Mathf.FloorToInt(z);
            float fx = Fade(x - ix), fy = Fade(y - iy), fz = Fade(z - iz);
            float a = Mix(Mix(Hash(ix, iy, iz), Hash(ix + 1, iy, iz), fx), Mix(Hash(ix, iy + 1, iz), Hash(ix + 1, iy + 1, iz), fx), fy);
            float b = Mix(Mix(Hash(ix, iy, iz + 1), Hash(ix + 1, iy, iz + 1), fx), Mix(Hash(ix, iy + 1, iz + 1), Hash(ix + 1, iy + 1, iz + 1), fx), fy);
            return Mix(a, b, fz);
        }

        static float Fade(float t) => t * t * (3f - 2f * t);
        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u;
                h = (h ^ h >> 13) * 1274126177u;
                return ((h ^ h >> 16) & 0xffff) / 32767.5f - 1f;
            }
        }
    }
}
