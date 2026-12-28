using UnityEngine;

namespace RageRoom
{
    /// <summary>Where a grid's particles are in its sim: <see cref="cols"/> × <see cref="rows"/> from <see cref="first"/>, row by row.</summary>
    public struct ClothGridInfo
    {
        public int first, cols, rows;
        public int Index(int col, int row) => first + row * cols + col;
    }

    /// <summary>Builds the particles, links and triangles of the shapes the soft things are made of (spec §6.4).</summary>
    public static class ClothShapes
    {
        /// <summary>
        /// A cols × rows lattice of particles from <paramref name="origin"/>, spread along <paramref name="right"/> over
        /// <paramref name="width"/> and along <paramref name="down"/> over <paramref name="height"/>: stretch links on the
        /// lattice edges, shear links on both diagonals, bend links two apart, two triangles per cell, UVs 0–1.
        /// </summary>
        public static ClothGridInfo Grid(ClothSim sim, Vector3 origin, Vector3 right, Vector3 down, float width, float height, int cols, int rows, float kgPerSquareMetre)
        {
            cols = Mathf.Max(2, cols);
            rows = Mathf.Max(2, rows);
            right = right.normalized;
            down = down.normalized;
            float dx = width / (cols - 1), dy = height / (rows - 1);
            // lumped mass: each particle carries the cloth around it, so edges carry half and corners a quarter
            float cellMass = kgPerSquareMetre * dx * dy;
            var g = new ClothGridInfo { first = sim.ParticleCount, cols = cols, rows = rows };
            int firstTriangle = sim.TriangleCount;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    sim.AddParticle(origin + right * (c * dx) + down * (r * dy),
                        cellMass * (c == 0 || c == cols - 1 ? 0.5f : 1f) * (r == 0 || r == rows - 1 ? 0.5f : 1f), new Vector2(c / (float)(cols - 1), 1f - r / (float)(rows - 1)));
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int i = g.Index(c, r);
                    if (c + 1 < cols) sim.AddLink(i, g.Index(c + 1, r), LinkKind.Stretch);
                    if (r + 1 < rows) sim.AddLink(i, g.Index(c, r + 1), LinkKind.Stretch);
                    if (c + 1 < cols && r + 1 < rows)
                    {
                        sim.AddLink(i, g.Index(c + 1, r + 1), LinkKind.Shear);
                        sim.AddLink(g.Index(c + 1, r), g.Index(c, r + 1), LinkKind.Shear);
                        // two triangles per cell, wound the same way so the normals agree
                        sim.AddTriangle(i, g.Index(c, r + 1), g.Index(c + 1, r));
                        sim.AddTriangle(g.Index(c + 1, r), g.Index(c, r + 1), g.Index(c + 1, r + 1));
                    }
                    if (c + 2 < cols) sim.AddLink(i, g.Index(c + 2, r), LinkKind.Bend, g.Index(c + 1, r));
                    if (r + 2 < rows) sim.AddLink(i, g.Index(c, r + 2), LinkKind.Bend, g.Index(c, r + 1));
                }
            LumpMassOntoTriangles(sim, g.first, cols * rows, firstTriangle, kgPerSquareMetre);
            return g;
        }

        /// <summary>
        /// A closed pillow sewn as a real one is: two panels joined along one seam ring, inflated to <paramref name="size"/>
        /// (thickest in the middle, flat-topped, thin at the seam), with <paramref name="resolution"/> cells along its
        /// longest side. Stretch and shear links on both panels, triangles wound outward, pressure on. The shell's mass is
        /// lumped by area; the fill's is spread evenly. Emptied, the two panels lie flat on each other.
        /// </summary>
        public static void Pillow(ClothSim sim, Vector3 centre, Quaternion rotation, Vector3 size, int resolution, float shellKg, float fillKg)
        {
            float longest = Mathf.Max(size.x, size.z);
            int nx = Mathf.Max(2, Mathf.RoundToInt(resolution * size.x / longest));
            int nz = Mathf.Max(2, Mathf.RoundToInt(resolution * size.z / longest));
            Vector3 half = size * 0.5f;
            int first = sim.ParticleCount, firstTriangle = sim.TriangleCount;
            var top = new int[nx + 1, nz + 1];
            var bottom = new int[nx + 1, nz + 1];
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i <= nx; i++)
                    for (int k = 0; k <= nz; k++)
                    {
                        bool seam = i == 0 || k == 0 || i == nx || k == nz;
                        if (pass == 1 && seam) { bottom[i, k] = top[i, k]; continue; }
                        float u = i / (float)nx * 2f - 1f, v = k / (float)nz * 2f - 1f;
                        // flat-topped inflation profile, zero on the seam
                        float lift = Mathf.Sqrt(Mathf.Max(0f, (1f - u * u * u * u) * (1f - v * v * v * v)));
                        Vector3 local = new Vector3(u * half.x, (pass == 0 ? 1f : -1f) * lift * half.y, v * half.z);
                        int idx = sim.AddParticle(centre + rotation * local, 1f, new Vector2(i / (float)nx, (pass == 0 ? 0.5f : 0f) + 0.5f * k / nz));
                        if (pass == 0) top[i, k] = idx; else bottom[i, k] = idx;
                    }
            var linked = new System.Collections.Generic.HashSet<long>();
            void Link(int a, int b, LinkKind kind)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (linked.Add(key)) sim.AddLink(a, b, kind);
            }
            void Panel(int[,] g, bool up)
            {
                for (int i = 0; i < nx; i++)
                    for (int k = 0; k < nz; k++)
                    {
                        int p00 = g[i, k], p10 = g[i + 1, k], p11 = g[i + 1, k + 1], p01 = g[i, k + 1];
                        // seen from outside: the top panel from above (+y), the bottom from below
                        if (up) { sim.AddTriangle(p00, p01, p11); sim.AddTriangle(p00, p11, p10); }
                        else { sim.AddTriangle(p00, p11, p01); sim.AddTriangle(p00, p10, p11); }
                        Link(p00, p10, LinkKind.Stretch); Link(p10, p11, LinkKind.Stretch);
                        Link(p11, p01, LinkKind.Stretch); Link(p01, p00, LinkKind.Stretch);
                        Link(p00, p11, LinkKind.Shear); Link(p10, p01, LinkKind.Shear);
                    }
            }
            Panel(top, true);
            Panel(bottom, false);
            int count = sim.ParticleCount - first;
            float area = 0f;
            for (int t = firstTriangle * 3; t < sim.TriangleCount * 3; t += 3)
                area += 0.5f * Vector3.Cross(sim.Position[sim.Triangles[t + 1]] - sim.Position[sim.Triangles[t]], sim.Position[sim.Triangles[t + 2]] - sim.Position[sim.Triangles[t]]).magnitude;
            LumpMassOntoTriangles(sim, first, count, firstTriangle, shellKg / Mathf.Max(area, 1e-6f));
            for (int i = first; i < first + count; i++) sim.SetMass(i, sim.MassOf(i) + fillKg / count);
            sim.EnablePressure();
            if (sim.RestVolume < 0f) Debug.LogError("ClothShapes.Pillow: the triangles wind inward");
        }

        /// <summary>
        /// Gathers a grid into folds (a curtain's): every column is moved along <paramref name="outward"/> by
        /// <paramref name="amplitude"/> × sin(2π × its distance along the top row ÷ <paramref name="wavelength"/>), and every
        /// link's rest length becomes the new distance, so the folds are the cloth's rest shape and it hangs in them.
        /// Call it right after <see cref="Grid"/>, before the grid is pinned.
        /// </summary>
        public static void Pleats(ClothSim sim, ClothGridInfo grid, Vector3 outward, float amplitude, float wavelength)
        {
            if (amplitude <= 0f || wavelength <= 1e-4f || outward.sqrMagnitude < 1e-12f) return;
            outward = outward.normalized;
            for (int r = 0; r < grid.rows; r++)
            {
                Vector3 start = sim.Position[grid.Index(0, r)];
                for (int c = 0; c < grid.cols; c++)
                {
                    int i = grid.Index(c, r);
                    Vector3 shift = outward * (amplitude * Mathf.Sin(2f * Mathf.PI * (sim.Position[i] - start).magnitude / wavelength));
                    sim.Position[i] += shift;
                    sim.Previous[i] += shift;
                }
            }
            int end = grid.first + grid.cols * grid.rows;
            for (int l = 0; l < sim.LinkCount; l++)
            {
                ClothLink k = sim.Links[l];
                if (k.a >= grid.first && k.a < end && k.b >= grid.first && k.b < end)
                    sim.Links[l].rest = (sim.Position[k.a] - sim.Position[k.b]).magnitude;
            }
            sim.MarkTopologyChanged();
        }

        /// <summary>The line's segments at <paramref name="resolution"/> (never fewer than 4).</summary>
        public static int LineSegments(int resolution) => Mathf.Max(4, resolution);

        /// <summary>Particles along a hung cloth's width and height: about one per segment of line.</summary>
        public static void HungCells(HungCloth h, ClothesLineSpec spec, int resolution, out int cols, out int rows)
        {
            float cell = Mathf.Max(spec.postDistance, 0.1f) / LineSegments(resolution);
            cols = Mathf.Max(3, Mathf.RoundToInt(h.width / cell) + 1);
            rows = Mathf.Max(3, Mathf.RoundToInt(h.height / cell) + 1);
        }

        /// <summary>Particles a clothesline at <paramref name="resolution"/> has: the line's and every hung cloth's.</summary>
        public static int ClothesLineParticles(ClothesLineSpec spec, int resolution)
        {
            int n = LineSegments(resolution) + 1;
            foreach (HungCloth h in spec.hung)
            {
                HungCells(h, spec, resolution, out int cols, out int rows);
                n += cols * rows;
            }
            return n;
        }

        /// <summary>
        /// A clothesline from <paramref name="left"/> along <paramref name="along"/>: a rope of
        /// <see cref="ClothesLineSpec.postDistance"/> × (1 + slack), and each hung cloth a grid hanging from it, tied to the
        /// nearest line particle at each of its pegs by a <see cref="LinkKind.Peg"/> link of rest length
        /// |<see cref="HungCloth.depth"/>| (0 for a cloth hanging right on the line). <paramref name="group"/> says which sub-mesh
        /// each hung cloth is drawn in. Returns the line's first particle; its last is first + <see cref="LineSegments"/>.
        /// </summary>
        public static int ClothesLine(ClothSim sim, Vector3 left, Vector3 along, ClothesLineSpec spec, int resolution, float lineKgPerMetre, int[] group)
        {
            along = along.normalized;
            int segments = LineSegments(resolution);
            int line = Rope(sim, left, left + along * spec.postDistance, segments, lineKgPerMetre, spec.slack, true);
            Vector3 front = Vector3.Cross(along, Vector3.up).normalized;
            for (int k = 0; k < spec.hung.Length; k++)
            {
                HungCloth h = spec.hung[k];
                HungCells(h, spec, resolution, out int cols, out int rows);
                ClothGridInfo g = Grid(sim, left + along * h.from + front * h.depth, along, Vector3.down, h.width, h.height, cols, rows, h.kgPerSquareMetre);
                byte sub = (byte)Mathf.Clamp(group != null && k < group.Length ? group[k] : 0, 0, 255);
                for (int i = g.first; i < g.first + cols * rows; i++) sim.Group[i] = sub;
                var tied = new System.Collections.Generic.HashSet<int>();
                foreach (float f in h.pegs)
                {
                    int c = Mathf.Clamp(Mathf.RoundToInt(f * (cols - 1)), 0, cols - 1);
                    int j = Mathf.Clamp(Mathf.RoundToInt((h.from + f * h.width) / Mathf.Max(spec.postDistance, 1e-3f) * segments), 0, segments);
                    if (!tied.Add(c)) continue;
                    int l = sim.AddLink(g.Index(c, 0), line + j, LinkKind.Peg, -1, false);
                    sim.Links[l].rest = Mathf.Abs(h.depth);
                }
            }
            return line;
        }

        /// <summary>
        /// Gives each particle a third of the mass of every triangle it is a corner of, so the air (which pushes each
        /// triangle's corners equally) accelerates every part of a flat sheet the same.
        /// </summary>
        public static void LumpMassOntoTriangles(ClothSim sim, int firstParticle, int particleCount, int firstTriangle, float kgPerSquareMetre)
        {
            for (int i = firstParticle; i < firstParticle + particleCount; i++) sim.SetMass(i, 0f);
            var mass = new float[particleCount];
            for (int t = firstTriangle * 3; t < sim.TriangleCount * 3; t += 3)
            {
                int a = sim.Triangles[t], b = sim.Triangles[t + 1], c = sim.Triangles[t + 2];
                float third = kgPerSquareMetre * 0.5f * Vector3.Cross(sim.Position[b] - sim.Position[a], sim.Position[c] - sim.Position[a]).magnitude / 3f;
                mass[a - firstParticle] += third;
                mass[b - firstParticle] += third;
                mass[c - firstParticle] += third;
            }
            for (int i = 0; i < particleCount; i++) sim.SetMass(firstParticle + i, mass[i]);
        }

        /// <summary>
        /// A rope of <paramref name="segments"/> links from <paramref name="from"/> to <paramref name="to"/>, each
        /// |to − from| × (1 + slack) / segments long at rest. Returns the first particle; the last is first + segments.
        /// </summary>
        public static int Rope(ClothSim sim, Vector3 from, Vector3 to, int segments, float kgPerMetre, float slack, bool cuttable)
        {
            segments = Mathf.Max(1, segments);
            float rest = (to - from).magnitude * (1f + slack) / segments;
            float mass = kgPerMetre * rest * segments / (segments + 1);
            int first = sim.ParticleCount;
            for (int i = 0; i <= segments; i++)
                sim.AddParticle(Vector3.Lerp(from, to, i / (float)segments), mass, new Vector2(0f, i / (float)segments));
            int firstLink = sim.LinkCount;
            for (int i = 0; i < segments; i++)
            {
                int l = sim.AddLink(first + i, first + i + 1, LinkKind.Stretch, -1, cuttable);
                sim.Links[l].rest = rest;
            }
            sim.AddChain(firstLink, segments);
            for (int i = 0; i + 2 <= segments; i++)
            {
                int l = sim.AddLink(first + i, first + i + 2, LinkKind.Bend, first + i + 1, cuttable);
                sim.Links[l].rest = 2f * rest;
            }
            return first;
        }
    }
}
