using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Dents in an upholstered surface (spec §6.4): a blow presses the foam in by impulse / stiffness, up to the surface's
    /// deepest dent, over a patch that widens with depth, and the foam springs back as d₀·e^(−t/τ) with τ = 0.5/3 s, so
    /// 95% has come back at 0.5 s. At most <see cref="MaxDents"/> are live; a new one replaces the oldest. Pure C#.
    /// </summary>
    public sealed class DentField
    {
        public const int MaxDents = 8;
        /// <summary>The spring-back time constant (s): e^(−3) ≈ 5% left at 0.5 s.</summary>
        public const float Tau = 0.5f / 3f;
        /// <summary>The smallest dent's radius (m) and the widest (at the deepest dent).</summary>
        public const float MinRadius = 0.04f, MaxRadius = 0.12f;
        /// <summary>Depth (m) under which a dent counts as gone.</summary>
        const float Gone = 1e-4f;

        readonly Vector3[] _point = new Vector3[MaxDents];
        readonly Vector3[] _normal = new Vector3[MaxDents];
        readonly float[] _depth = new float[MaxDents];
        readonly float[] _radius = new float[MaxDents];
        readonly float[] _time = new float[MaxDents];
        int _count, _next;

        /// <summary>How many dents were pressed and not yet replaced (some may have sprung back).</summary>
        public int Count => _count;

        /// <summary>Presses a dent: depth min(impulse / stiffness, maxDepth), radius max(0.04, 0.12·√(depth / maxDepth)) m.</summary>
        public void Press(Vector3 localPoint, Vector3 localNormal, float impulse, float stiffness, float maxDepth, float time)
        {
            if (!(impulse > 0f) || !(stiffness > 0f) || !(maxDepth > 0f)) return;
            float depth = Mathf.Min(impulse / stiffness, maxDepth);
            int i = _next;
            _next = (_next + 1) % MaxDents;
            if (_count < MaxDents) _count++;
            _point[i] = localPoint;
            _normal[i] = localNormal.sqrMagnitude > 1e-12f ? localNormal.normalized : Vector3.up;
            _depth[i] = depth;
            _radius[i] = Mathf.Max(MinRadius, MaxRadius * Mathf.Sqrt(depth / maxDepth));
            _time[i] = time;
        }

        /// <summary>The deepest dent at a point now (m): each dent's depth after spring-back, falling to 0 at its edge.</summary>
        public float DepthAt(Vector3 localPoint, float time) => DepthAt(localPoint, Vector3.zero, time);

        /// <summary>Whether any dent is still deeper than a tenth of a millimetre.</summary>
        public bool Active(float time)
        {
            for (int i = 0; i < _count; i++) if (Now(i, time) > Gone) return true;
            return false;
        }

        float Now(int i, float time)
        {
            float age = Mathf.Max(0f, time - _time[i]);
            return _depth[i] * Mathf.Exp(-age / Tau);
        }

        // a non-zero normal only counts dents pressed into the side it faces (the seat, not the underside)
        float DepthAt(Vector3 p, Vector3 n, float time)
        {
            float deepest = 0f;
            for (int i = 0; i < _count; i++)
            {
                float d = Now(i, time);
                if (d <= Gone) continue;
                if (n.sqrMagnitude > 0f && Vector3.Dot(n, _normal[i]) < 0.3f) continue;
                float r2 = (p - _point[i]).sqrMagnitude / (_radius[i] * _radius[i]);
                if (r2 >= 1f) continue;
                float fall = 1f - r2;
                deepest = Mathf.Max(deepest, d * fall * fall);
            }
            return deepest;
        }

        /// <summary>The dented surface: each rest vertex pushed in along its rest normal by the dent there.</summary>
        public void Apply(Vector3[] rest, Vector3[] restNormals, Vector3[] output, float time)
        {
            int n = Mathf.Min(rest.Length, Mathf.Min(restNormals.Length, output.Length));
            for (int i = 0; i < n; i++)
                output[i] = rest[i] - restNormals[i] * DepthAt(rest[i], restNormals[i], time);
        }
    }
}
