using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The pool's surface as a height field: a damped wave equation on an nx x nz grid of nodes `cell` metres apart,
    /// stepped at a fixed 1/60 s whatever the frame rate. Edges reflect (a wave meets the basin wall and comes back).
    /// Coordinates are metres from the grid's first node, x along nx and y (the world's z) along nz.
    /// Pure C#: no Unity objects, no allocation after construction.
    /// </summary>
    public sealed class WaveGrid
    {
        /// <summary>Metres a second. Real 20 cm-deep water runs at 1.4 m/s; 0.8 reads the same and keeps 128 cells over 3 m stable.</summary>
        public const float WaveSpeed = 0.8f;
        /// <summary>Per second: how fast ripples die (about two thirds of their energy gone each second).</summary>
        public const float Damping = 1.1f;
        /// <summary>Per step: extra damping of the finest ripples (the grid's own noise), by how much a node outruns its neighbours.</summary>
        public const float Viscosity = 0.18f;
        public const float Step = 1f / 60f;
        const int MaxStepsPerAdvance = 4; // a long frame drops time rather than run away
        const float MaxHeight = 0.08f;    // metres: nothing a 20 cm pool can hold more of

        public readonly int Nx, Nz;
        public readonly float Cell;
        readonly float[] _h, _v;
        float _carry;

        public WaveGrid(int nx, int nz, float cell)
        {
            Nx = Mathf.Max(3, nx); Nz = Mathf.Max(3, nz); Cell = Mathf.Max(1e-3f, cell);
            _h = new float[Nx * Nz];
            _v = new float[Nx * Nz];
        }

        public float SizeX => (Nx - 1) * Cell;
        public float SizeZ => (Nz - 1) * Cell;

        /// <summary>Pushes the surface down (impulse in m/s at the centre) over a smooth disc of `radius` metres.</summary>
        public void Disturb(Vector2 local, float radius, float impulse)
        {
            radius = Mathf.Max(radius, Cell);
            int x0 = Mathf.Max(0, Mathf.FloorToInt((local.x - radius) / Cell)), x1 = Mathf.Min(Nx - 1, Mathf.CeilToInt((local.x + radius) / Cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((local.y - radius) / Cell)), z1 = Mathf.Min(Nz - 1, Mathf.CeilToInt((local.y + radius) / Cell));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x * Cell - local.x, dz = z * Cell - local.y;
                    float r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r >= radius) continue;
                    _v[z * Nx + x] -= impulse * 0.5f * (1f + Mathf.Cos(Mathf.PI * r / radius));
                }
        }

        /// <summary>Moves the water on by dt seconds, in fixed steps.</summary>
        public void Advance(float dt)
        {
            _carry += Mathf.Max(0f, dt);
            int steps = 0;
            while (_carry >= Step && steps < MaxStepsPerAdvance) { StepOnce(); _carry -= Step; steps++; }
            if (steps == MaxStepsPerAdvance) _carry = 0f;
        }

        void StepOnce()
        {
            float k = WaveSpeed * WaveSpeed / (Cell * Cell) * Step;
            float keep = 1f - Damping * Step;
            for (int z = 0; z < Nz; z++)
            {
                int row = z * Nx, up = (z > 0 ? z - 1 : 1) * Nx, down = (z < Nz - 1 ? z + 1 : Nz - 2) * Nx;
                for (int x = 0; x < Nx; x++)
                {
                    int i = row + x;
                    int l = x > 0 ? x - 1 : 1, r = x < Nx - 1 ? x + 1 : Nx - 2; // mirrored: the wall reflects
                    float lap = _h[row + l] + _h[row + r] + _h[up + x] + _h[down + x] - 4f * _h[i];
                    float vlap = _v[row + l] + _v[row + r] + _v[up + x] + _v[down + x] - 4f * _v[i];
                    _v[i] = (_v[i] + k * lap + Viscosity * vlap) * keep;
                }
            }
            for (int i = 0; i < _h.Length; i++)
                _h[i] = Mathf.Clamp(_h[i] + _v[i] * Step, -MaxHeight, MaxHeight);
        }

        /// <summary>Surface height in metres above still water at a point (bilinear between nodes; clamped at the edges).</summary>
        public float Height(float x, float z)
        {
            float fx = Mathf.Clamp(x / Cell, 0f, Nx - 1.001f), fz = Mathf.Clamp(z / Cell, 0f, Nz - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int i = iz * Nx + ix;
            float a = _h[i] + (_h[i + 1] - _h[i]) * tx;
            float b = _h[i + Nx] + (_h[i + Nx + 1] - _h[i + Nx]) * tx;
            return a + (b - a) * tz;
        }

        /// <summary>The surface's unit normal at a point (y up).</summary>
        public Vector3 Normal(float x, float z)
        {
            float dx = (Height(x + Cell, z) - Height(x - Cell, z)) / (2f * Cell);
            float dz = (Height(x, z + Cell) - Height(x, z - Cell)) / (2f * Cell);
            return new Vector3(-dx, 1f, -dz).normalized;
        }

        /// <summary>Kinetic plus stretch energy per unit density (for tests and tuning): sum of v² + c²|∇h|², times cell area.</summary>
        public float Energy()
        {
            double e = 0, c2 = WaveSpeed * WaveSpeed / (Cell * Cell);
            for (int z = 0; z < Nz; z++)
                for (int x = 0; x < Nx; x++)
                {
                    int i = z * Nx + x;
                    e += _v[i] * (double)_v[i];
                    if (x < Nx - 1) { double d = _h[i + 1] - _h[i]; e += c2 * d * d; }
                    if (z < Nz - 1) { double d = _h[i + Nx] - _h[i]; e += c2 * d * d; }
                }
            return (float)(e * Cell * Cell);
        }
    }
}
