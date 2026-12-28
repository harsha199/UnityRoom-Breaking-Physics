using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The broken-off branch stubs and thin twigs on an old log: something to look at only. They have no body and no collider,
    /// so an axe goes through them into the wood, and they weigh nothing. Each knows the wood it grows from; a piece of the log
    /// draws the ones whose wood it still has (<see cref="Held"/>), so none is left hanging in the air.
    /// Made once from the log's bark, in the log's own space. Plain C#.
    /// </summary>
    public sealed class WoodTwigs
    {
        /// <summary>One bit each in <see cref="Held"/>.</summary>
        public const int Most = 32;
        /// <summary>Points under a twig's foot that must all still be wood, this deep under the bark (m). The foot goes in deeper.</summary>
        const int FootPoints = 5;
        const float FootDepth = 0.012f, Sunk = 0.04f;
        /// <summary>Added to the height a twig's surface says it grew at: cracks in the log never run on into its twigs.</summary>
        const float OffTheLog = 10f;

        public readonly int Count;
        public readonly WoodVertex[] Vertices;
        public readonly ushort[] Indices;
        public readonly Bounds Box;

        readonly Vector3[] _feet;
        readonly int[] _firstIndex; // Count + 1 of them
        readonly int _look;
        int _v, _i;
        uint _random;

        const int StubSides = 10, TwigSides = 6, StubRings = 4, TwigRings = 6, ShootRings = 4, Shoots = 2;
        const int TwigVertices = TwigSides * (TwigRings + Shoots * ShootRings) + 1 + Shoots;
        const int TwigIndices = TwigSides * (6 * (TwigRings - 1 + Shoots * (ShootRings - 1)) + 3 * (1 + Shoots));

        public WoodTwigs(WoodBark bark, int count, int seed, bool lies)
        {
            count = Mathf.Clamp(count, 0, Most);
            _look = bark.Look;
            _random = (uint)seed * 2654435761u | 1u;
            _feet = new Vector3[count * FootPoints];
            _firstIndex = new int[count + 1];
            // room for all of them being twigs, which take more than stubs
            var vertices = new WoodVertex[count * TwigVertices];
            var indices = new ushort[count * TwigIndices];
            Vertices = vertices;
            Indices = indices;
            var roots = new Vector3[count];
            for (int tries = 0; tries < count * 40 && Count < count; tries++)
            {
                float angle = 2f * Mathf.PI * Next(), y = (Next() - 0.5f) * 0.84f * bark.Length;
                var out_ = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                if (lies && out_.x > 0f) continue; // it lies on that side
                Vector3 root = Under(bark, angle, y, 0f);
                bool crowded = false;
                for (int k = 0; k < Count; k++) crowded |= (roots[k] - root).sqrMagnitude < 0.06f;
                if (crowded) continue;
                roots[Count] = root;
                bool stub = Next() < 0.55f;
                float thick = stub ? Range(0.025f, 0.06f) : Range(0.009f, 0.016f), aside = thick / bark.Radius;
                int foot = Count * FootPoints;
                _feet[foot] = Under(bark, angle, y, FootDepth);
                _feet[foot + 1] = Under(bark, angle + aside, y, FootDepth);
                _feet[foot + 2] = Under(bark, angle - aside, y, FootDepth);
                _feet[foot + 3] = Under(bark, angle, y + thick, FootDepth);
                _feet[foot + 4] = Under(bark, angle, y - thick, FootDepth);
                if (stub) Stub(root, out_, thick); else Twig(root, out_, thick);
                _firstIndex[++Count] = _i;
            }
            System.Array.Resize(ref vertices, _v);
            System.Array.Resize(ref indices, _i);
            Vertices = vertices;
            Indices = indices;
            Vector3 low = Vector3.zero, high = Vector3.zero;
            for (int k = 0; k < _v; k++)
            {
                low = k == 0 ? vertices[k].position : Vector3.Min(low, vertices[k].position);
                high = k == 0 ? vertices[k].position : Vector3.Max(high, vertices[k].position);
            }
            Box = new Bounds(0.5f * (low + high), high - low);
        }

        /// <summary>Which twigs still have all the wood they grow from in this piece: a bit each.</summary>
        public uint Held(WoodField wood)
        {
            uint held = 0;
            for (int k = 0; k < Count; k++)
            {
                bool all = true;
                for (int p = 0; p < FootPoints && all; p++) all = wood.Inside(_feet[k * FootPoints + p]);
                if (all) held |= 1u << k;
            }
            return held;
        }

        /// <summary>The triangles of those twigs, one after the other; returns how many indices.</summary>
        public int Write(uint held, ushort[] into)
        {
            int n = 0;
            for (int k = 0; k < Count; k++)
            {
                if ((held & 1u << k) == 0) continue;
                int length = _firstIndex[k + 1] - _firstIndex[k];
                System.Array.Copy(Indices, _firstIndex[k], into, n, length);
                n += length;
            }
            return n;
        }

        static Vector3 Under(WoodBark bark, float angle, float y, float depth)
        {
            int a = Mathf.RoundToInt(angle * bark.Angles / (2f * Mathf.PI)) % bark.Angles;
            if (a < 0) a += bark.Angles;
            int row = Mathf.Clamp(Mathf.RoundToInt((y - bark.Bottom) / bark.Step), 0, bark.Rows - 1);
            float r = bark.At(row, a) - depth;
            return new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
        }

        /// <summary>Where a branch broke off: a short thick peg on a collar, with rings on its end.</summary>
        void Stub(Vector3 root, Vector3 out_, float thick)
        {
            Vector3 way = (out_ + Vector3.up * Range(0.15f, 0.8f)).normalized;
            float length = Range(0.07f, 0.18f);
            Frame(way, out Vector3 u, out Vector3 v);
            int first = _v;
            Ring(root - way * Sunk, u, v, thick * 1.5f, StubSides, 0f);
            Ring(root + way * 0.004f, u, v, thick * 1.35f, StubSides, Sunk);
            Ring(root + way * (0.25f * length), u, v, thick, StubSides, Sunk + 0.25f * length);
            Vector3 end = root + way * length;
            Ring(end, u, v, thick * 0.92f, StubSides, Sunk + length);
            for (int j = 0; j + 1 < StubRings; j++) Join(first + j * StubSides, StubSides);
            // the broken face: the middle lies as deep under the bark as the stub is thick
            float r = thick * 0.92f, tilt = Range(-0.35f, 0.35f) * r;
            int rim = _v;
            for (int a = 0; a < StubSides; a++)
            {
                float turn = 2f * Mathf.PI * a / StubSides, c = Mathf.Cos(turn), s = Mathf.Sin(turn);
                Add(Vertices[rim - StubSides + a].position, way, true, new Vector4(c * r, OffTheLog, s * r, 0f));
            }
            Add(end + way * Mathf.Abs(tilt), way, true, new Vector4(0f, OffTheLog, 0f, r));
            for (int a = 0; a < StubSides; a++) Triangle(rim + StubSides, rim + (a + 1) % StubSides, rim + a);
        }

        /// <summary>A thin dead twig that bends as it goes, with two shoots of its own.</summary>
        void Twig(Vector3 root, Vector3 out_, float thick)
        {
            Vector3 way = (out_ + Vector3.up * Range(0.2f, 1.1f) + Vector3.Cross(Vector3.up, out_) * Range(-0.5f, 0.5f)).normalized;
            float length = Range(0.26f, 0.42f), step = (length + Sunk) / (TwigRings - 1);
            Vector3 at = root - way * Sunk;
            int first = _v;
            for (int j = 0; j < TwigRings; j++)
            {
                Frame(way, out Vector3 u, out Vector3 v);
                float r = Mathf.Lerp(thick, thick * 0.35f, j / (TwigRings - 1f));
                Ring(at, u, v, r, TwigSides, j * step);
                if (j == TwigRings - 1) break;
                at += way * step;
                if (j > 0) way = (way + new Vector3(Range(-0.35f, 0.35f), Range(-0.2f, 0.35f), Range(-0.35f, 0.35f))).normalized;
            }
            for (int j = 0; j + 1 < TwigRings; j++) Join(first + j * TwigSides, TwigSides);
            Tip(at + way * (2f * thick), way);
            for (int k = 0; k < Shoots; k++)
            {
                int ring = first + (2 + k) * TwigSides; // from the middle of the twig
                Vector3 from = Vector3.zero;
                for (int a = 0; a < TwigSides; a++) from += Vertices[ring + a].position / TwigSides;
                Vector3 off = (way + new Vector3(Range(-1f, 1f), Range(-0.4f, 1f), Range(-1f, 1f)) * 1.2f + out_ * 0.4f).normalized;
                float reach = Range(0.08f, 0.17f);
                Frame(off, out Vector3 u, out Vector3 v);
                int start = _v;
                for (int j = 0; j < ShootRings; j++) Ring(from + off * (reach * j / (ShootRings - 1f)), u, v, thick * Mathf.Lerp(0.55f, 0.2f, j / (ShootRings - 1f)), TwigSides, reach * j / (ShootRings - 1f));
                for (int j = 0; j + 1 < ShootRings; j++) Join(start + j * TwigSides, TwigSides);
                Tip(from + off * (reach + thick), off);
            }
        }

        static void Frame(Vector3 way, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(way, Mathf.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            v = Vector3.Cross(u, way); // turned like the log's own rings: x, then z, about y
        }

        void Ring(Vector3 at, Vector3 u, Vector3 v, float r, int sides, float along)
        {
            for (int a = 0; a < sides; a++)
            {
                float turn = 2f * Mathf.PI * a / sides, c = Mathf.Cos(turn), s = Mathf.Sin(turn);
                Vector3 n = u * c + v * s;
                Add(at + n * r, n, false, new Vector4(c * r, OffTheLog + along, s * r, 0f)); // all of it is bark
            }
        }

        /// <summary>Closes the last ring in a point.</summary>
        void Tip(Vector3 at, Vector3 way)
        {
            int ring = _v - TwigSides;
            Vector4 wood = Vertices[ring].wood;
            Add(at, way, false, wood);
            for (int a = 0; a < TwigSides; a++) Triangle(ring + TwigSides, ring + (a + 1) % TwigSides, ring + a);
        }

        void Join(int ring, int sides)
        {
            for (int a = 0; a < sides; a++)
            {
                int b = (a + 1) % sides;
                Triangle(ring + a, ring + sides + a, ring + sides + b);
                Triangle(ring + a, ring + sides + b, ring + b);
            }
        }

        void Add(Vector3 p, Vector3 normal, bool sawnEnd, Vector4 wood)
            => Vertices[_v++] = new WoodVertex { position = p, normal = WoodVertex.Pack(normal, sawnEnd, _look), wood = wood };

        void Triangle(int a, int b, int c)
        {
            Indices[_i++] = (ushort)a;
            Indices[_i++] = (ushort)b;
            Indices[_i++] = (ushort)c;
        }

        float Range(float low, float high) => low + (high - low) * Next();

        float Next()
        {
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return (_random & 0xffffff) / 16777216f;
        }
    }
}
