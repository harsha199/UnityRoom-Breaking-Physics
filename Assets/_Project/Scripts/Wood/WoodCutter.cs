using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Turns the space between a log's old and new surface into loose pieces: the chip is exactly the wood the log lost, so it
    /// fits its hole and weighs the difference. One is shared by every log; all memory is reserved when it is made.
    /// Use: <see cref="Begin"/> (or <see cref="BeginWhole"/>), label the parts, then <see cref="Build"/> each.
    /// </summary>
    public sealed class WoodCutter
    {
        /// <summary>The most vertices and indices one loose piece can have (its pooled mesh has exactly this room).</summary>
        public const int MaxVertices = 1800, MaxIndices = 7200;
        /// <summary>A part of about this many surface cells fits those limits whatever its outline.</summary>
        const int CellsPerPiece = 380;
        public const int MostParts = 12;

        /// <summary>The radii before the cut (WoodField.Cut fills it).</summary>
        public readonly float[] Old;
        public readonly WoodVertex[] Vertices = new WoodVertex[MaxVertices];
        public readonly ushort[] Indices = new ushort[MaxIndices];
        public int VertexCount { get; private set; }
        public int IndexCount { get; private set; }
        /// <summary>The last built piece: weight and balance about its own middle, where that middle was in the log, its box.</summary>
        public MassProperties Mass { get; private set; }
        public Vector3 Middle { get; private set; }
        public Bounds Box { get; private set; }
        public int Parts { get; private set; }

        const byte None = 255;
        readonly byte[] _part;
        readonly int[] _top, _under; // chip vertex of a grid point's old and new surface, for the piece being built
        WoodField _field;
        bool _whole;
        int _from, _to, _angles; // cells from.._to-1 (a cell lies between two rings)
        int _rowStep = 1, _angleStep = 1; // a whole piece that bursts is cut coarser, so it fits the pooled meshes
        readonly int[] _count, _cut = new int[MostParts];

        public WoodCutter(int angles, int rows)
        {
            Old = new float[angles * rows];
            _part = new byte[angles * rows];
            _top = new int[angles * rows];
            _under = new int[angles * rows];
            _count = new int[Mathf.Max(angles, rows)];
        }

        /// <summary>After a cut that changed the rings from..to: every cell that lost wood is one part, number 0.</summary>
        public int Begin(WoodField field, int from, int to)
        {
            _field = field;
            _whole = false;
            _rowStep = _angleStep = 1;
            _angles = field.Angles;
            _from = Mathf.Max(0, from - 1);
            _to = Mathf.Min(field.Rows - 1, to + 1);
            int cells = 0;
            for (int j = _from; j < _to; j++)
                for (int a = 0; a < _angles; a++)
                {
                    int b = a + 1 == _angles ? 0 : a + 1;
                    bool lost = Lost(j, a) || Lost(j, b) || Lost(j + 1, a) || Lost(j + 1, b);
                    _part[j * _angles + a] = lost ? (byte)0 : None;
                    if (lost) cells++;
                }
            Parts = cells > 0 ? 1 : 0;
            return cells;
        }

        /// <summary>The whole piece comes apart: all of it, down to its middle line.</summary>
        public int BeginWhole(WoodField field)
        {
            _field = field;
            _whole = true;
            _angles = field.Angles;
            _from = 0;
            _to = field.Rows - 1;
            System.Array.Copy(field.Radii, Old, field.Rows * _angles);
            const int Most = MostParts * CellsPerPiece * 3 / 4;
            _angleStep = _to * _angles > Most ? 2 : 1;
            _rowStep = Mathf.Max(1, (_to * (_angles / _angleStep) + Most - 1) / Most);
            int cells = 0;
            for (int j = 0; j < _to; j += _rowStep)
                for (int a = 0; a < _angles; a += _angleStep) { _part[j * _angles + a] = 0; cells++; }
            Parts = 1;
            return cells;
        }

        bool Lost(int row, int a) => _whole || Old[row * _angles + a] > _field.Radius(row, a);

        /// <summary>
        /// Breaks what came off into about 'wanted' splinters lying along the grain, more if it is too big for that, some of
        /// them snapped across. The cracks between them wander.
        /// </summary>
        public int Splinter(int cells, int wanted, int seed)
        {
            wanted = Mathf.Clamp(Mathf.Max(Mathf.Min(wanted, cells / 14), (cells + CellsPerPiece - 1) / CellsPerPiece), 1, MostParts);
            if (wanted == 1) return Parts;
            // where it starts, from the largest gap round the log
            int start = 0;
            if (!_whole) Span(out start, out _);
            bool halves = (_to - _from) / _rowStep > 10 && wanted >= 4;
            int strips = Mathf.Max(1, halves ? (wanted + 1) / 2 : wanted), middle = HalfWay(cells);
            // strips of equal cells, not of equal width: the wedge is long in the middle and short at its sides
            System.Array.Clear(_count, 0, _angles);
            for (int j = _from; j < _to; j += _rowStep)
                for (int a = 0; a < _angles; a += _angleStep)
                    if (_part[j * _angles + a] != None) _count[a >= start ? a - start : a - start + _angles]++;
            int sum = 0, next = 0;
            for (int a = 0; a < _angles && next < strips - 1; a++)
            {
                sum += _count[a];
                if (sum * strips >= cells * (next + 1)) _cut[next++] = a + 1;
            }
            while (next < strips - 1) _cut[next++] = _angles;
            for (int j = _from; j < _to; j += _rowStep)
                for (int a = 0; a < _angles; a += _angleStep)
                {
                    int i = j * _angles + a;
                    if (_part[i] == None) continue;
                    float along = (a >= start ? a - start : a - start + _angles) + (_whole ? 0f : 1.3f * WoodNoise.At(j * 0.35f, seed, 1f));
                    int strip = 0;
                    while (strip < strips - 1 && along >= _cut[strip]) strip++;
                    int cut = middle + _rowStep * (Mathf.RoundToInt(2f * WoodNoise.At(strip * 1.7f, seed, 5f)) + (int)(2f * WoodNoise.At(a * 1.3f, seed, 8f)));
                    _part[i] = (byte)(halves && j >= cut ? strip + strips : strip);
                }
            Parts = halves ? strips * 2 : strips;
            return Parts;
        }

        /// <summary>The row with half of the cells below it.</summary>
        int HalfWay(int cells)
        {
            int below = 0;
            for (int j = _from; j < _to; j += _rowStep)
            {
                for (int a = 0; a < _angles; a += _angleStep) if (_part[j * _angles + a] != None) below++;
                if (2 * below >= cells) return j;
            }
            return _to;
        }

        void Span(out int start, out int span)
        {
            int best = 0, bestEnd = 0, run = 0;
            for (int k = 0; k < 2 * _angles; k++)
            {
                int a = k % _angles;
                bool used = false;
                for (int j = _from; j < _to && !used; j++) used = _part[j * _angles + a] != None;
                run = used ? 0 : run + 1;
                if (run > best) { best = run; bestEnd = a; }
            }
            best = Mathf.Min(best, _angles - 1);
            start = (bestEnd + 1) % _angles;
            span = _angles - best;
        }

        /// <summary>
        /// Makes one part a closed mesh about its own middle: the old surface on top, the new one below, walls where it tore from
        /// its neighbours. False if the part is empty or too big for a pooled mesh.
        /// </summary>
        public bool Build(int part, float density)
        {
            VertexCount = IndexCount = 0;
            for (int j = _from; j <= _to; j++)
                for (int a = 0; a < _angles; a++) _top[j * _angles + a] = _under[j * _angles + a] = -1;
            var sum = new MassProperties.Integrals(new Vector3(0f, _field.Y((_from + _to) / 2), 0f));
            for (int j = _from; j < _to; j += _rowStep)
                for (int a = 0; a < _angles; a += _angleStep)
                {
                    if (_part[j * _angles + a] != part) continue;
                    if (VertexCount > MaxVertices - 24 || IndexCount > MaxIndices - 36) { VertexCount = IndexCount = 0; return false; }
                    int b = a + _angleStep >= _angles ? 0 : a + _angleStep, before = a == 0 ? _angles - _angleStep : a - _angleStep, up = Mathf.Min(j + _rowStep, _to);
                    int t00 = Top(j, a), t10 = Top(up, a), t11 = Top(up, b), t01 = Top(j, b);
                    int u00 = Under(j, a), u10 = Under(up, a), u11 = Under(up, b), u01 = Under(j, b);
                    Triangle(ref sum, t00, t10, t11);
                    Triangle(ref sum, t00, t11, t01);
                    Triangle(ref sum, u00, u11, u10);
                    Triangle(ref sum, u00, u01, u11);
                    if (_part[j * _angles + before] != part) Wall(ref sum, t00, t10, u00, u10, false);
                    if (_part[j * _angles + b] != part) Wall(ref sum, t11, t01, u11, u01, false);
                    if (up == _to || _part[up * _angles + a] != part) Wall(ref sum, t10, t11, u10, u11, up == _field.Rows - 1 && !_field.IsBroken(1));
                    if (j == _from || _part[(j - _rowStep) * _angles + a] != part) Wall(ref sum, t01, t00, u01, u00, j == 0 && !_field.IsBroken(0));
                }
            if (IndexCount == 0) return false;
            MassProperties mass = sum.Finish(density);
            if (mass.mass <= 0f) { VertexCount = IndexCount = 0; return false; }
            Middle = mass.centerOfMass;
            mass.centerOfMass = Vector3.zero;
            Mass = mass;
            Vector3 low = Vertices[0].position, high = low;
            for (int i = 0; i < VertexCount; i++)
            {
                Vector3 p = Vertices[i].position;
                low = Vector3.Min(low, p);
                high = Vector3.Max(high, p);
                Vertices[i].position = p - Middle;
            }
            Box = new Bounds(0.5f * (low + high) - Middle, high - low);
            return true;
        }

        /// <summary>
        /// The density that makes the parts of a burst piece weigh exactly what it did: they are cut coarser than it was drawn,
        /// so their volume differs by a percent or two. Builds each part once.
        /// </summary>
        public float DensityFor(float mass)
        {
            double volume = 0;
            for (int k = 0; k < Parts; k++)
                if (Build(k, 1f)) volume += Mass.mass;
            return volume > 0 ? (float)(mass / volume) : 0f;
        }

        int Top(int row, int a)
        {
            int i = row * _angles + a;
            if (_top[i] >= 0) return _top[i];
            Vector2 c = _field.Centre(row);
            var p = new Vector3(c.x + Old[i] * _field.Bark.Cos[a], _field.Y(row), c.y + Old[i] * _field.Bark.Sin[a]);
            return _top[i] = Add(p, new Vector3(_field.Bark.Cos[a], 0f, _field.Bark.Sin[a]), false);
        }

        int Under(int row, int a)
        {
            int i = row * _angles + a;
            if (_under[i] >= 0) return _under[i];
            Vector2 c = _field.Centre(row);
            Vector3 p = _whole ? new Vector3(c.x, _field.Y(row), c.y) : _field.Point(row, a);
            return _under[i] = Add(p, new Vector3(-_field.Bark.Cos[a], 0f, -_field.Bark.Sin[a]), false);
        }

        int Add(Vector3 p, Vector3 normal, bool sawnEnd)
        {
            Vertices[VertexCount] = _field.VertexAt(p, normal, sawnEnd);
            return VertexCount++;
        }

        /// <summary>The torn side between a stretch of the old surface (p to q) and the new surface under it.</summary>
        void Wall(ref MassProperties.Integrals sum, int p, int q, int up, int uq, bool sawnEnd)
        {
            Vector3 a = Vertices[p].position, b = Vertices[q].position, c = Vertices[up].position, d = Vertices[uq].position;
            if ((a - c).sqrMagnitude < 1e-12f && (b - d).sqrMagnitude < 1e-12f) return; // the rim: both surfaces meet here
            Vector3 normal = Vector3.Cross(a - b, c - b) + Vector3.Cross(c - b, d - b);
            int v = VertexCount;
            Add(b, normal, sawnEnd);
            Add(a, normal, sawnEnd);
            Add(c, normal, sawnEnd);
            Add(d, normal, sawnEnd);
            Triangle(ref sum, v, v + 1, v + 2);
            Triangle(ref sum, v, v + 2, v + 3);
        }

        void Triangle(ref MassProperties.Integrals sum, int a, int b, int c)
        {
            Vector3 p = Vertices[a].position, q = Vertices[b].position, r = Vertices[c].position;
            if (Vector3.Cross(q - p, r - p).sqrMagnitude < 1e-20f) return; // nothing to draw (on the rim, or at the middle line)
            Indices[IndexCount++] = (ushort)a;
            Indices[IndexCount++] = (ushort)b;
            Indices[IndexCount++] = (ushort)c;
            sum.Add(p, q, r);
        }
    }
}
