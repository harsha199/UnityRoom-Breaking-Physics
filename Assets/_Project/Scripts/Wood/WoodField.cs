using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A piece of a log as a map of radii: how much wood is left at each angle on each ring along its length. A blow lowers
    /// radii; the mesh never gains a vertex, so the hundredth blow costs what the first did. Weight, balance and volume are
    /// measured from the very triangles that are drawn, ring by ring, and only the changed rings are measured again.
    /// Local Y runs along the grain. Pure C#; all memory is reserved when it is made.
    /// </summary>
    public sealed class WoodField
    {
        /// <summary>Rings inside each end face, between its rim and its middle (a broken end is jagged there).</summary>
        public const int CapRings = 3;
        /// <summary>A ring is never cut thinner than this (m).</summary>
        const float Thinnest = 0.008f;
        /// <summary>Cuts shallower than this (m) are left out: they would only make a sliver nobody sees.</summary>
        const float Shallowest = 0.0008f;

        public readonly WoodBark Bark;
        public readonly int Angles;
        /// <summary>Rings in use, and which of the whole log's rings the first one is.</summary>
        public int Rows { get; private set; }
        public int FirstRow { get; private set; }

        readonly float[] _r, _cx, _cz, _area, _fullArea;
        readonly float[][] _capHeight = new float[2][];
        readonly bool[] _broken = new bool[2];
        readonly MassProperties.Integrals[] _bands;
        readonly MassProperties.Integrals[] _caps = new MassProperties.Integrals[2];
        readonly float[] _next; // one ring being worked out
        readonly bool[] _moved;
        readonly byte[] _state; // per angle while cutting: 0 not reached yet, 1 being cut, 2 out in the open

        public WoodField(WoodBark bark)
        {
            Bark = bark;
            Angles = bark.Angles;
            int rows = bark.Rows;
            _r = new float[rows * Angles];
            _cx = new float[rows];
            _cz = new float[rows];
            _area = new float[rows];
            _fullArea = new float[rows];
            _bands = new MassProperties.Integrals[rows];
            _next = new float[Angles];
            _moved = new bool[rows];
            _state = new byte[Angles];
            for (int e = 0; e < 2; e++) _capHeight[e] = new float[CapRings * Angles + 1];
        }

        // ---- shape ----

        public float Y(int row) => Bark.Bottom + (FirstRow + row) * Bark.Step;
        public float Radius(int row, int angle) => _r[row * Angles + angle];
        public Vector2 Centre(int row) => new Vector2(_cx[row], _cz[row]);
        public float Area(int row) => _area[row];
        /// <summary>How much of its section a ring still has (1 = untouched).</summary>
        public float Left(int row) => _fullArea[row] > 0f ? _area[row] / _fullArea[row] : 1f;
        public float Length => (Rows - 1) * Bark.Step;
        public bool IsBroken(int end) => _broken[end];
        internal float[] Radii => _r;

        public Vector3 Point(int row, int angle)
        {
            float r = _r[row * Angles + angle];
            return new Vector3(_cx[row] + r * Bark.Cos[angle], Y(row), _cz[row] + r * Bark.Sin[angle]);
        }

        /// <summary>The whole log, bark on.</summary>
        public void Fill()
        {
            Rows = Bark.Rows;
            FirstRow = 0;
            for (int j = 0; j < Rows; j++)
            {
                _cx[j] = _cz[j] = 0f;
                for (int a = 0; a < Angles; a++) _r[j * Angles + a] = Bark.At(j, a);
            }
            for (int e = 0; e < 2; e++) { _broken[e] = false; System.Array.Clear(_capHeight[e], 0, _capHeight[e].Length); }
            Measure(0, Rows - 1);
            System.Array.Copy(_area, _fullArea, Rows);
        }

        void CopyFrom(WoodField other)
        {
            Rows = other.Rows;
            FirstRow = other.FirstRow;
            System.Array.Copy(other._r, _r, Rows * Angles);
            System.Array.Copy(other._cx, _cx, Rows);
            System.Array.Copy(other._cz, _cz, Rows);
            System.Array.Copy(other._fullArea, _fullArea, Rows);
            for (int e = 0; e < 2; e++) { _broken[e] = other._broken[e]; System.Array.Copy(other._capHeight[e], _capHeight[e], _capHeight[e].Length); }
        }

        /// <summary>Is this point inside the wood?</summary>
        public bool Inside(Vector3 p)
        {
            float up = (p.y - Y(0)) / Bark.Step;
            if (up < 0f || up > Rows - 1) return false;
            int j = Mathf.Min((int)up, Rows - 2);
            float fj = up - j;
            float x = p.x - (_cx[j] * (1f - fj) + _cx[j + 1] * fj), z = p.z - (_cz[j] * (1f - fj) + _cz[j + 1] * fj);
            float turn = Mathf.Atan2(z, x) * Angles / (2f * Mathf.PI);
            if (turn < 0f) turn += Angles;
            int a = (int)turn;
            float fa = turn - a;
            if (a >= Angles) a -= Angles;
            int b = a + 1 == Angles ? 0 : a + 1, at = j * Angles;
            float r = (_r[at + a] * (1f - fa) + _r[at + b] * fa) * (1f - fj) + (_r[at + Angles + a] * (1f - fa) + _r[at + Angles + b] * fa) * fj;
            return x * x + z * z < r * r;
        }

        /// <summary>
        /// Where a straight line first enters the wood: how far along, and the surface's outward direction there (straight up or
        /// down on an end face).
        /// </summary>
        public bool Enter(Vector3 from, Vector3 direction, float reach, out float distance, out Vector3 normal)
        {
            distance = 0f;
            normal = Vector3.up;
            float low = Y(0), high = Y(Rows - 1), start = 0f, end = reach, face = 0f;
            if (Mathf.Abs(direction.y) > 1e-6f)
            {
                float a = (low - from.y) / direction.y, b = (high - from.y) / direction.y;
                face = direction.y > 0f ? -1f : 1f;
                if (a > b) { float t = a; a = b; b = t; }
                start = Mathf.Max(start, a);
                end = Mathf.Min(end, b);
                if (start != a) face = 0f;
            }
            else if (from.y < low || from.y > high) return false;
            // nothing of the log is further out than this from its middle line
            float bound = Bark.Radius * 1.15f, qa = direction.x * direction.x + direction.z * direction.z;
            if (qa > 1e-8f)
            {
                float qb = from.x * direction.x + from.z * direction.z, qc = from.x * from.x + from.z * from.z - bound * bound, disc = qb * qb - qa * qc;
                if (disc <= 0f) return false;
                disc = Mathf.Sqrt(disc);
                float a = (-qb - disc) / qa;
                if (a > start) { start = a; face = 0f; }
                end = Mathf.Min(end, (-qb + disc) / qa);
            }
            if (start >= end) return false;
            const float Coarse = 0.005f;
            float before = start;
            for (float t = start + 1e-5f; t < end; t += Coarse)
            {
                if (!Inside(from + direction * t)) { before = t; continue; }
                if (t < start + 2e-5f && face != 0f) { distance = start; normal = new Vector3(0f, face, 0f); return true; }
                for (int k = 0; k < 8; k++)
                {
                    float middle = 0.5f * (before + t);
                    if (Inside(from + direction * middle)) t = middle; else before = middle;
                }
                distance = t;
                normal = NormalNear(from + direction * t);
                return true;
            }
            return false;
        }

        Vector3 NormalNear(Vector3 p)
        {
            int j = Mathf.Clamp(Mathf.RoundToInt((p.y - Y(0)) / Bark.Step), 0, Rows - 1);
            return Normal(j, AngleOf(j, p));
        }

        /// <summary>The surface point's angle step, seen from its ring's centre.</summary>
        public int AngleOf(int row, Vector3 p)
        {
            int a = Mathf.RoundToInt(Mathf.Atan2(p.z - _cz[row], p.x - _cx[row]) * Angles / (2f * Mathf.PI));
            return a < 0 ? a + Angles : a >= Angles ? a - Angles : a;
        }

        public Vector3 Normal(int row, int a)
        {
            int left = a == 0 ? Angles - 1 : a - 1, right = a + 1 == Angles ? 0 : a + 1;
            Vector3 around = Point(row, right) - Point(row, left);
            Vector3 up = Point(Mathf.Min(row + 1, Rows - 1), a) - Point(Mathf.Max(row - 1, 0), a);
            return Vector3.Cross(up, around).normalized;
        }

        // ---- taking wood away ----

        /// <summary>
        /// Works out what the notch takes and lowers those radii. 'old' keeps the radii of the rows it looked at; 'from' and
        /// 'to' are the first and last ring that changed. False if it takes nothing.
        /// </summary>
        public bool Cut(in WoodNotch notch, float[] old, out int from, out int to) => Carve(notch, old, out from, out to, out _);

        /// <summary>About how much this notch would take (m³). Changes nothing.</summary>
        public double WouldTake(in WoodNotch notch)
        {
            Carve(notch, null, out _, out _, out double volume);
            return volume;
        }

        /// <summary>With no 'old' to fill it only adds up.</summary>
        bool Carve(in WoodNotch notch, float[] old, out int from, out int to, out double volume)
        {
            volume = 0;
            int first = Mathf.Clamp(Mathf.FloorToInt((notch.from - Y(0)) / Bark.Step), 0, Rows - 1);
            int last = Mathf.Clamp(Mathf.CeilToInt((notch.to - Y(0)) / Bark.Step), 0, Rows - 1);
            from = int.MaxValue;
            to = -1;
            // the radii around what changes too: a chip's rim lies on them
            int keepFrom = Mathf.Max(0, first - 1), keepTo = Mathf.Min(Rows - 1, last + 1);
            if (old != null) System.Array.Copy(_r, keepFrom * Angles, old, keepFrom * Angles, (keepTo - keepFrom + 1) * Angles);
            // from the bottom of the notch outwards, both ways: where the split comes out into the open it ends, and wood across
            // an earlier notch stays
            int start = Mathf.Clamp(Mathf.RoundToInt((notch.bottom.y - Y(0)) / Bark.Step), first, last);
            for (int step = 0; step <= last - first; step++)
            {
                int j = start + step <= last ? start + step : last - step;
                if (step == 0 || j == start - 1) System.Array.Clear(_state, 0, Angles);
                float y = Y(j);
                bool changed = false;
                for (int a = 0; a < Angles; a++)
                {
                    if (_state[a] == 2) continue;
                    int i = j * Angles + a;
                    float r = _r[i];
                    if (!notch.Takes(_cx[j], y, _cz[j], Bark.Cos[a], Bark.Sin[a], r, 0.015f, out float stays, out bool torn))
                    {
                        if (_state[a] == 1) _state[a] = 2;
                        continue;
                    }
                    _state[a] = 1;
                    float rough = notch.fibre * (torn ? 1f : 0.2f);
                    if (rough > 0f)
                    {
                        // long fibres: rough from one side to the next, smooth along the grain
                        float noise = WoodNoise.At(a * 0.83f + 3.1f, y * 11f, 7f) + 0.5f * WoodNoise.At(a * 2.3f, y * 31f, 2f);
                        stays += noise * Mathf.Min(rough, 0.4f * (r - stays));
                    }
                    stays = Mathf.Max(stays, Thinnest);
                    if (r - stays < Shallowest) continue;
                    if (old == null) { volume += r * r - stays * stays; continue; }
                    _r[i] = stays;
                    changed = true;
                }
                if (!changed) continue;
                from = Mathf.Min(from, j);
                to = Mathf.Max(to, j);
            }
            volume *= Mathf.PI / Angles * Bark.Step;
            if (to < 0) return false;
            Measure(from, to);
            return true;
        }

        /// <summary>A blunt blow: bark and wood crushed off in a shallow dish. Returns the volume it took (m³).</summary>
        public double Dent(Vector3 at, float size, float depth, float[] old, out int from, out int to)
        {
            double before = Volume;
            int first = Mathf.Clamp(Mathf.FloorToInt((at.y - size - Y(0)) / Bark.Step), 0, Rows - 1);
            int last = Mathf.Clamp(Mathf.CeilToInt((at.y + size - Y(0)) / Bark.Step), 0, Rows - 1);
            from = int.MaxValue;
            to = -1;
            for (int j = first; j <= last; j++)
            {
                bool changed = false;
                for (int a = 0; a < Angles; a++)
                {
                    float share = 1f - (Point(j, a) - at).sqrMagnitude / (size * size);
                    if (share <= 0f) continue;
                    int i = j * Angles + a;
                    float r = Mathf.Max(Thinnest, _r[i] - depth * share * (0.8f + 0.4f * WoodNoise.At(a * 0.7f, j * 0.5f, 1f)));
                    if (r >= _r[i]) continue;
                    _r[i] = r;
                    changed = true;
                }
                if (!changed) continue;
                if (from == int.MaxValue) from = j;
                to = j;
            }
            if (to < 0) return 0.0;
            Measure(from, to);
            return before - Volume;
        }

        /// <summary>
        /// Rings cut from one side get their centre moved into the wood that is left, so the next blow can go on past the
        /// middle. The piece keeps its volume. Returns true if any ring between 'from' and 'to' moved.
        /// </summary>
        public bool Recentre(int from, int to)
        {
            bool any = false;
            double before = Volume;
            for (int j = from; j <= to; j++)
            {
                _moved[j] = false;
                Section(j, out float area, out float x, out float z);
                if (x * x + z * z < 0.0144f * area / Mathf.PI) continue; // within 12% of its radius: near enough
                Resample(j, x, z, null, 0f, area);
                any = _moved[j] = true;
            }
            if (!any) return false;
            Measure(from, to);
            // the bands between a moved ring and a still one changed a little: a fraction of a millimetre on the moved rings puts it back
            for (int k = 0; k < 3; k++)
            {
                double gained = Volume - before, held = 0;
                for (int j = from; j <= to; j++) if (_moved[j]) held += _area[j] * Bark.Step;
                float scale = Mathf.Clamp(1f - (float)(0.5 * gained / held), 0.98f, 1.02f);
                for (int j = from; j <= to; j++)
                {
                    if (!_moved[j]) continue;
                    for (int a = 0; a < Angles; a++) _r[j * Angles + a] *= scale;
                }
                Measure(from, to);
            }
            return true;
        }

        /// <summary>A ring's area and its middle, measured from its present centre.</summary>
        void Section(int j, out float area, out float x, out float z)
        {
            double sum = 0, sx = 0, sz = 0;
            int at = j * Angles;
            for (int a = 0; a < Angles; a++)
            {
                int b = a + 1 == Angles ? 0 : a + 1;
                double ax = _r[at + a] * Bark.Cos[a], az = _r[at + a] * Bark.Sin[a], bx = _r[at + b] * Bark.Cos[b], bz = _r[at + b] * Bark.Sin[b];
                double cross = ax * bz - bx * az;
                sum += cross;
                sx += cross * (ax + bx);
                sz += cross * (az + bz);
            }
            area = (float)(0.5 * sum);
            x = (float)(sx / (3.0 * sum));
            z = (float)(sz / (3.0 * sum));
        }

        /// <summary>
        /// The same outline seen from a centre moved by (x, z), its radii scaled to enclose 'area'. With a 'side', only the wood
        /// on the inner side of that line stays (a log split along its length); 'rough' ripples the split.
        /// </summary>
        void Resample(int j, float x, float z, Vector3? side, float rough, float area)
        {
            int at = j * Angles;
            float step = 2f * Mathf.PI / Angles;
            System.Array.Clear(_next, 0, Angles);
            float px = _r[at] * Bark.Cos[0] - x, pz = _r[at] * Bark.Sin[0] - z, pa = Mathf.Atan2(pz, px) / step;
            for (int a = 1; a <= Angles; a++)
            {
                int k = a == Angles ? 0 : a;
                float qx = _r[at + k] * Bark.Cos[k] - x, qz = _r[at + k] * Bark.Sin[k] - z, qa = Mathf.Atan2(qz, qx) / step;
                while (qa - pa > 0.5f * Angles) qa -= Angles;
                while (qa - pa < -0.5f * Angles) qa += Angles;
                float ex = qx - px, ez = qz - pz, turn = px * ez - pz * ex;
                for (int i = Mathf.CeilToInt(pa); i <= qa; i++)
                {
                    int n = ((i % Angles) + Angles) % Angles;
                    float across = Bark.Cos[n] * ez - Bark.Sin[n] * ex;
                    if (across > 1e-9f) _next[n] = Mathf.Max(_next[n], turn / across);
                }
                px = qx; pz = qz; pa = qa;
            }
            float cx = _cx[j] + x, cz = _cz[j] + z, y = Y(j);
            for (int a = 0; a < Angles; a++)
            {
                if (_next[a] <= 0f) _next[a] = a > 0 ? _next[a - 1] : _next[Angles - 1];
                if (side.HasValue)
                {
                    Vector3 s = side.Value; // (nx, nz, d): what stays has nx·X + nz·Z <= d
                    float along = s.x * Bark.Cos[a] + s.y * Bark.Sin[a];
                    if (along > 1e-5f)
                    {
                        float to = (s.z - s.x * cx - s.y * cz) / along;
                        if (to < _next[a])
                        {
                            float ex = cx + to * Bark.Cos[a], ez = cz + to * Bark.Sin[a], t = Mathf.Abs(s.x * ez - s.y * ex);
                            // the same ripple for both halves (one gets it, the other gives it)
                            float ripple = rough * WoodNoise.At(t * 130f, y * 9f, 4f);
                            _next[a] = Mathf.Max(Thinnest, to + (s.x > 0f || (s.x == 0f && s.y > 0f) ? ripple : -ripple));
                        }
                    }
                }
                _next[a] = Mathf.Max(_next[a], Thinnest);
            }
            double sum = 0;
            for (int a = 0; a < Angles; a++) sum += (double)_next[a] * _next[a + 1 == Angles ? 0 : a + 1];
            float now = (float)(0.5 * sum) * Mathf.Sin(step), scale = Mathf.Clamp(Mathf.Sqrt(area / Mathf.Max(now, 1e-9f)), 0.97f, 1.03f);
            for (int a = 0; a < Angles; a++) _r[at + a] = _next[a] * scale;
            _cx[j] = cx;
            _cz[j] = cz;
        }

        // ---- breaking ----

        /// <summary>The thinnest ring, and how much of its section is left. Ends don't count: wood breaks between them.</summary>
        public int Weakest(int margin, out float left)
        {
            int row = -1;
            left = 1f;
            for (int j = margin; j < Rows - margin; j++)
            {
                float share = Left(j);
                if (share >= left) continue;
                left = share;
                row = j;
            }
            return row;
        }

        /// <summary>Breaks across the grain at a ring: this keeps the lower part, 'upper' gets the rest. The torn ends fit each other.</summary>
        public void BreakAt(int row, WoodField upper, float jagged)
        {
            upper.CopyFrom(this);
            int keep = Rows - row;
            System.Array.Copy(_r, row * Angles, upper._r, 0, keep * Angles);
            System.Array.Copy(_cx, row, upper._cx, 0, keep);
            System.Array.Copy(_cz, row, upper._cz, 0, keep);
            System.Array.Copy(_fullArea, row, upper._fullArea, 0, keep);
            upper.Rows = keep;
            upper.FirstRow = FirstRow + row;
            Rows = row + 1;
            _broken[1] = upper._broken[0] = true;
            for (int k = 0; k < CapRings; k++)
                for (int a = 0; a < Angles; a++)
                    _capHeight[1][k * Angles + a] = jagged * (0.6f * WoodNoise.At(a * 0.71f, k * 1.7f, row) + 0.4f * WoodNoise.At(a * 1.9f, k * 2.3f, row + 9f));
            _capHeight[1][CapRings * Angles] = 0.3f * jagged;
            System.Array.Copy(_capHeight[1], upper._capHeight[0], _capHeight[1].Length);
            Measure(0, Rows - 1);
            upper.Measure(0, upper.Rows - 1);
            // the torn ends count their wear from here, or the next tap beside them would break them again
            int near = Mathf.CeilToInt(0.12f / Bark.Step);
            for (int j = Mathf.Max(0, Rows - near); j < Rows; j++) _fullArea[j] = _area[j];
            for (int j = 0; j < Mathf.Min(near, upper.Rows); j++) upper._fullArea[j] = upper._area[j];
        }

        /// <summary>What share of the smallest and largest ring lies on the far side of the line nx·x + nz·z = d.</summary>
        public void ShareBeyond(float nx, float nz, float d, out float least, out float most)
        {
            least = 1f;
            most = 0f;
            for (int j = 0; j < Rows; j++)
            {
                Half(j, nx, nz, d, out float area, out _, out _);
                float share = 1f - area / Mathf.Max(_area[j], 1e-9f);
                least = Mathf.Min(least, share);
                most = Mathf.Max(most, share);
            }
        }

        /// <summary>Splits along the grain: this keeps the side where nx·x + nz·z is below d, 'other' gets the rest.</summary>
        public void SplitAlong(float nx, float nz, float d, WoodField other, float rough)
        {
            other.CopyFrom(this);
            KeepSide(nx, nz, d, rough);
            other.KeepSide(-nx, -nz, -d, rough);
        }

        void KeepSide(float nx, float nz, float d, float rough)
        {
            for (int j = 0; j < Rows; j++)
            {
                Half(j, nx, nz, d, out float area, out float x, out float z);
                Resample(j, x, z, new Vector3(nx, nz, d), rough, area);
            }
            Measure(0, Rows - 1);
            System.Array.Copy(_area, _fullArea, Rows);
        }

        /// <summary>The part of a ring on the near side of a line: its area, and its middle from the ring's present centre.</summary>
        void Half(int j, float nx, float nz, float d, out float area, out float x, out float z)
        {
            float line = d - nx * _cx[j] - nz * _cz[j]; // from the ring's own centre
            float ox = nx * line, oz = nz * line;       // a point on the line: the closing edge then adds nothing
            double sum = 0, sx = 0, sz = 0;
            int at = j * Angles;
            for (int a = 0; a < Angles; a++)
            {
                int b = a + 1 == Angles ? 0 : a + 1;
                float ax = _r[at + a] * Bark.Cos[a] - ox, az = _r[at + a] * Bark.Sin[a] - oz, bx = _r[at + b] * Bark.Cos[b] - ox, bz = _r[at + b] * Bark.Sin[b] - oz;
                float da = nx * ax + nz * az, db = nx * bx + nz * bz;
                if (da > 0f && db > 0f) continue;
                if (da > 0f) { float t = da / (da - db); ax += (bx - ax) * t; az += (bz - az) * t; }
                else if (db > 0f) { float t = da / (da - db); bx = ax + (bx - ax) * t; bz = az + (bz - az) * t; }
                double cross = (double)ax * bz - (double)bx * az;
                sum += cross;
                sx += cross * (ax + bx);
                sz += cross * (az + bz);
            }
            area = Mathf.Max(0f, (float)(0.5 * sum));
            x = sum > 1e-12 ? ox + (float)(sx / (3.0 * sum)) : 0f;
            z = sum > 1e-12 ? oz + (float)(sz / (3.0 * sum)) : 0f;
        }

        // ---- weight ----

        /// <summary>m³, from the drawn triangles.</summary>
        public double Volume
        {
            get
            {
                double v = _caps[0].SignedVolume + _caps[1].SignedVolume;
                for (int j = 0; j + 1 < Rows; j++) v += _bands[j].SignedVolume;
                return v;
            }
        }

        public MassProperties Mass(float density)
        {
            MassProperties.Integrals sum = _caps[0];
            sum.Add(_caps[1]);
            for (int j = 0; j + 1 < Rows; j++) sum.Add(_bands[j]);
            return sum.Finish(density);
        }

        /// <summary>Measures the rings from..to again, the bands touching them, and an end face whose rim moved.</summary>
        void Measure(int from, int to)
        {
            float half = 0.5f * Mathf.Sin(2f * Mathf.PI / Angles);
            for (int j = from; j <= to; j++)
            {
                double sum = 0;
                int at = j * Angles;
                for (int a = 0; a < Angles; a++) sum += (double)_r[at + a] * _r[at + (a + 1 == Angles ? 0 : a + 1)];
                _area[j] = (float)sum * half;
            }
            for (int j = Mathf.Max(0, from - 1); j <= to && j + 1 < Rows; j++)
            {
                var band = new MassProperties.Integrals(Vector3.zero);
                Vector3 a0 = Point(j, 0), a1 = Point(j + 1, 0), f0 = a0, f1 = a1;
                for (int a = 1; a <= Angles; a++)
                {
                    Vector3 b0 = a == Angles ? f0 : Point(j, a), b1 = a == Angles ? f1 : Point(j + 1, a);
                    band.Add(a0, a1, b1);
                    band.Add(a0, b1, b0);
                    a0 = b0;
                    a1 = b1;
                }
                _bands[j] = band;
            }
            if (from == 0) MeasureCap(0);
            if (to == Rows - 1) MeasureCap(1);
        }

        void MeasureCap(int end)
        {
            var sum = new MassProperties.Integrals(Vector3.zero);
            for (int k = 0; k < CapRings; k++)
                for (int a = 0; a < Angles; a++)
                {
                    int b = a + 1 == Angles ? 0 : a + 1;
                    Vector3 oa = CapPoint(end, k, a), ob = CapPoint(end, k, b), ia = CapPoint(end, k + 1, a), ib = CapPoint(end, k + 1, b);
                    if (end == 1) { sum.Add(ia, ob, oa); sum.Add(ia, ib, ob); }
                    else { sum.Add(ia, oa, ob); sum.Add(ia, ob, ib); }
                }
            Vector3 middle = CapPoint(end, CapRings + 1, 0);
            for (int a = 0; a < Angles; a++)
            {
                int b = a + 1 == Angles ? 0 : a + 1;
                if (end == 1) sum.Add(middle, CapPoint(end, CapRings, b), CapPoint(end, CapRings, a));
                else sum.Add(middle, CapPoint(end, CapRings, a), CapPoint(end, CapRings, b));
            }
            _caps[end] = sum;
        }

        /// <summary>A point of an end face: ring 0 is its rim, ring CapRings + 1 its middle.</summary>
        Vector3 CapPoint(int end, int ring, int a)
        {
            int row = end == 0 ? 0 : Rows - 1;
            float share = 1f - ring / (float)(CapRings + 1), r = _r[row * Angles + a] * share;
            float height = ring == 0 ? 0f : _capHeight[end][ring > CapRings ? CapRings * Angles : (ring - 1) * Angles + a];
            return new Vector3(_cx[row] + r * Bark.Cos[a], Y(row) + height, _cz[row] + r * Bark.Sin[a]);
        }

        // ---- the mesh: both end faces first, then the rings, so a shorter piece just draws fewer triangles ----

        static int CapVertices(int angles) => (CapRings + 1) * angles + 1;
        public static int VertexCount(int angles, int rows) => 2 * CapVertices(angles) + rows * angles;
        public static int IndexCount(int angles, int rows) => 2 * (CapRings * 6 + 3) * angles + (rows - 1) * angles * 6;
        /// <summary>The first vertex of a ring in the mesh.</summary>
        public int RowVertex(int row) => 2 * CapVertices(Angles) + row * Angles;

        /// <summary>The triangles of a whole log. Every piece of it uses the same list, up to its own length.</summary>
        public static ushort[] Triangles(int angles, int rows)
        {
            var t = new ushort[IndexCount(angles, rows)];
            int n = 0;
            void Add(int a, int b, int c) { t[n++] = (ushort)a; t[n++] = (ushort)b; t[n++] = (ushort)c; }
            for (int end = 0; end < 2; end++)
            {
                int start = end * CapVertices(angles), middle = start + (CapRings + 1) * angles;
                for (int a = 0; a < angles; a++)
                {
                    int b = a + 1 == angles ? 0 : a + 1;
                    for (int k = 0; k < CapRings; k++)
                    {
                        int oa = start + k * angles + a, ob = start + k * angles + b, ia = oa + angles, ib = ob + angles;
                        if (end == 1) { Add(ia, ob, oa); Add(ia, ib, ob); }
                        else { Add(ia, oa, ob); Add(ia, ob, ib); }
                    }
                    int la = start + CapRings * angles + a, lb = start + CapRings * angles + b;
                    if (end == 1) Add(middle, lb, la); else Add(middle, la, lb);
                }
            }
            int side = 2 * CapVertices(angles);
            for (int j = 0; j + 1 < rows; j++)
                for (int a = 0; a < angles; a++)
                {
                    int b = a + 1 == angles ? 0 : a + 1, p = side + j * angles;
                    Add(p + a, p + angles + a, p + angles + b);
                    Add(p + a, p + angles + b, p + b);
                }
            return t;
        }

        public WoodVertex VertexAt(Vector3 p, Vector3 normal, bool sawnEnd) => new WoodVertex
        {
            position = p,
            normal = WoodVertex.Pack(normal, sawnEnd, Bark.Look),
            wood = new Vector4(p.x, p.y, p.z, Bark.Depth(p.x, p.y, p.z)),
        };

        /// <summary>Writes the rings from..to. A cracked part that has lifted (see 'cracks') is drawn a little proud; it still weighs the same.</summary>
        public void WriteRows(WoodVertex[] into, int from, int to, WoodCrack[] cracks = null)
        {
            for (int j = from; j <= to; j++)
            {
                int v = RowVertex(j);
                for (int a = 0; a < Angles; a++)
                {
                    WoodVertex vertex = VertexAt(Point(j, a), Normal(j, a), false);
                    float lift = Lift(cracks, j, a);
                    if (lift > 0f)
                    {
                        vertex.position.x += lift * Bark.Cos[a];
                        vertex.position.z += lift * Bark.Sin[a];
                    }
                    into[v + a] = vertex;
                }
            }
        }

        /// <summary>Writes an end face (0 = lower, 1 = upper); returns its first vertex and how many there are.</summary>
        public int WriteCap(WoodVertex[] into, int end, out int count, WoodCrack[] cracks = null)
        {
            int start = end * CapVertices(Angles);
            count = CapVertices(Angles);
            Vector3 normal = end == 0 ? Vector3.down : Vector3.up;
            int row = end == 0 ? 0 : Rows - 1;
            for (int k = 0; k <= CapRings; k++)
                for (int a = 0; a < Angles; a++)
                {
                    WoodVertex vertex = VertexAt(CapPoint(end, k, a), normal, !_broken[end]);
                    float lift = Lift(cracks, row, a) * (1f - k / (float)(CapRings + 1));
                    vertex.position.x += lift * Bark.Cos[a];
                    vertex.position.z += lift * Bark.Sin[a];
                    into[start + k * Angles + a] = vertex;
                }
            into[start + count - 1] = VertexAt(CapPoint(end, CapRings + 1, 0), normal, !_broken[end]);
            return start;
        }

        float Lift(WoodCrack[] cracks, int row, int a)
        {
            if (cracks == null) return 0f;
            float lift = 0f, y = Y(row);
            for (int c = 0; c < cracks.Length; c++)
            {
                if (!cracks[c].open || cracks[c].lift <= 0f || y < cracks[c].notch.from || y > cracks[c].notch.to) continue;
                float r = _r[row * Angles + a];
                if (!cracks[c].notch.Takes(_cx[row], y, _cz[row], Bark.Cos[a], Bark.Sin[a], r, 0.015f, out float stays, out _)) continue;
                lift = Mathf.Max(lift, cracks[c].lift * Mathf.Clamp01((r - stays) / 0.01f));
            }
            return lift;
        }
    }
}
