using UnityEngine;

namespace RageRoom
{
    /// <summary>What a blow did to a log.</summary>
    public enum WoodResult { None, Dent, Chip, Crack, Shatter, Broke }

    public struct WoodOutcome
    {
        public WoodResult result;
        /// <summary>The weight of what came apart when it broke in two (kg).</summary>
        public float brokenMass;
    }

    /// <summary>
    /// One body of a chopped log: its radius map, the mesh drawn from it, and a row of convex blocks to collide with. A blow
    /// touches only the rings it changed: those vertices, those one or two blocks, and the weight.
    /// <see cref="WoodLog"/> makes the pieces and hands out the spare ones when a log breaks.
    /// </summary>
    [AddComponentMenu("Rage Room/Wood Piece")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class WoodPiece : MonoBehaviour
    {
        /// <summary>One convex block about every this many metres.</summary>
        public const float BlockLength = 0.1f;
        public const int MostCracks = 4;
        const int HullAngles = 16, HullRings = 5;

        [Tooltip("What draws the twigs this piece still has (WoodLog makes it; none on a log without twigs).")]
        public MeshFilter twigs;

        public WoodLog Log { get; private set; }
        public WoodField Field { get; private set; }
        public Rigidbody Body { get; private set; }
        public Mesh Mesh { get; private set; }
        public float Mass { get; private set; }
        internal bool InUse { get; private set; }

        readonly WoodCrack[] _cracks = new WoodCrack[MostCracks];
        int _nextCrack;
        float _nextKnock;
        MeshCollider[] _blocks;
        Mesh[] _hulls;
        int[] _joints;
        int _blockCount;
        static readonly Vector3[] s_hull = new Vector3[HullRings * HullAngles];
        Material _material;
        Mesh _twigMesh;
        uint _twigsHeld;

        static readonly int[] s_crackA = Ids("A"), s_crackB = Ids("B"), s_crackC = Ids("C");

        static int[] Ids(string part)
        {
            var ids = new int[MostCracks];
            for (int i = 0; i < MostCracks; i++) ids[i] = Shader.PropertyToID("_Crack" + i + part);
            return ids;
        }

        public WoodCrack Crack(int i) => _cracks[i];
        public int OpenCracks
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MostCracks; i++) if (_cracks[i].open) n++;
                return n;
            }
        }

        /// <summary>Reserves everything this piece will ever need. WoodLog calls it once, before the body wakes.</summary>
        internal void Prepare(WoodLog log, ushort[] triangles, Material material)
        {
            Log = log;
            Field = new WoodField(log.Bark);
            Body = GetComponent<Rigidbody>();
            _material = material;
            GetComponent<MeshRenderer>().sharedMaterial = material;

            int vertices = WoodField.VertexCount(log.Bark.Angles, log.Bark.Rows);
            Mesh = new Mesh { name = name };
            Mesh.MarkDynamic();
            Mesh.SetVertexBufferParams(vertices, WoodVertex.Layout);
            Mesh.SetIndexBufferParams(triangles.Length, UnityEngine.Rendering.IndexFormat.UInt16);
            Mesh.SetIndexBufferData(triangles, 0, 0, triangles.Length, WoodVertex.Quiet);
            GetComponent<MeshFilter>().sharedMesh = Mesh;

            if (twigs != null && log.Twigs != null)
            {
                _twigMesh = new Mesh { name = name + " twigs" };
                _twigMesh.MarkDynamic();
                _twigMesh.SetVertexBufferParams(log.Twigs.Vertices.Length, WoodVertex.Layout);
                _twigMesh.SetVertexBufferData(log.Twigs.Vertices, 0, 0, log.Twigs.Vertices.Length, 0, WoodVertex.Quiet);
                _twigMesh.SetIndexBufferParams(log.Twigs.Indices.Length, UnityEngine.Rendering.IndexFormat.UInt16);
                twigs.sharedMesh = _twigMesh;
                twigs.GetComponent<MeshRenderer>().sharedMaterial = material;
                DrawTwigs(0);
            }

            _blocks = GetComponents<MeshCollider>();
            _hulls = new Mesh[_blocks.Length];
            _joints = new int[_blocks.Length + 1];
            int[] faces = HullTriangles();
            for (int i = 0; i < _blocks.Length; i++)
            {
                _hulls[i] = new Mesh { name = name + " block", vertices = s_hull, triangles = faces };
                _hulls[i].MarkDynamic();
                _blocks[i].convex = true;
                _blocks[i].enabled = false;
            }
        }

        void OnDestroy()
        {
            if (Mesh != null) Destroy(Mesh);
            if (_twigMesh != null) Destroy(_twigMesh);
            if (_hulls != null) for (int i = 0; i < _hulls.Length; i++) if (_hulls[i] != null) Destroy(_hulls[i]);
            if (_material != null) Destroy(_material);
        }

        /// <summary>Blocks a whole log of this length needs.</summary>
        public static int BlocksFor(float length) => Mathf.Clamp(Mathf.RoundToInt(length / BlockLength), 1, 40);

        /// <summary>Shows the wood the field now holds, all of it.</summary>
        internal void Show()
        {
            InUse = true;
            _blockCount = Mathf.Min(_blocks.Length, BlocksFor(Field.Length));
            for (int k = 0; k <= _blockCount; k++) _joints[k] = Mathf.RoundToInt(k * (Field.Rows - 1) / (float)_blockCount);
            for (int k = 0; k < _blocks.Length; k++)
            {
                if (k < _blockCount) BuildBlock(k);
                _blocks[k].enabled = k < _blockCount;
            }
            float reach = 2.3f * Field.Bark.Radius;
            var box = new Bounds(new Vector3(0f, 0.5f * (Field.Y(0) + Field.Y(Field.Rows - 1)), 0f), new Vector3(reach, Field.Length + 0.06f, reach));
            Mesh.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, WoodField.IndexCount(Field.Angles, Field.Rows))
                { bounds = box, vertexCount = Mesh.vertexCount }, WoodVertex.Quiet);
            Mesh.bounds = box;
            Upload(0, Field.Rows - 1);
            Weigh();
            ShowCracks();
            KeepTwigs();
        }

        /// <summary>Drops the twigs whose wood is gone (and takes back every one it has the wood for, when it is whole again).</summary>
        void KeepTwigs()
        {
            if (_twigMesh == null) return;
            uint held = Log.Twigs.Held(Field);
            if (held != _twigsHeld) DrawTwigs(held);
        }

        void DrawTwigs(uint held)
        {
            _twigsHeld = held;
            int indices = Log.Twigs.Write(held, Log.TwigScratch);
            if (indices > 0) _twigMesh.SetIndexBufferData(Log.TwigScratch, 0, 0, indices, WoodVertex.Quiet);
            _twigMesh.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, indices) { bounds = Log.Twigs.Box, vertexCount = Log.Twigs.Vertices.Length }, WoodVertex.Quiet);
            _twigMesh.bounds = Log.Twigs.Box;
            twigs.GetComponent<MeshRenderer>().enabled = indices > 0;
        }

        /// <summary>The twigs still on this piece, a bit each (WoodTwigs.Held).</summary>
        public uint TwigsHeld => _twigsHeld;

        internal void ClearCracks()
        {
            for (int i = 0; i < MostCracks; i++) _cracks[i] = default;
            _nextCrack = 0;
        }

        internal void Retire()
        {
            InUse = false;
            ClearCracks();
            gameObject.SetActive(false);
        }

        void Weigh()
        {
            MassProperties mass = Field.Mass(Log.profile.density);
            Mass = mass.mass;
            mass.ApplyTo(Body);
        }

        /// <summary>Sends the changed rings to the graphics card (and an end face, if its rim is among them).</summary>
        void Upload(int from, int to)
        {
            WoodVertex[] v = Log.Scratch;
            from = Mathf.Max(0, from - 1); // its neighbours' normals lean on them
            to = Mathf.Min(Field.Rows - 1, to + 1);
            Field.WriteRows(v, from, to, _cracks);
            int start = Field.RowVertex(from);
            Mesh.SetVertexBufferData(v, start, start, (to - from + 1) * Field.Angles, 0, WoodVertex.Quiet);
            for (int end = 0; end < 2; end++)
            {
                if (end == 0 ? from > 0 : to < Field.Rows - 1) continue;
                start = Field.WriteCap(v, end, out int count, _cracks);
                Mesh.SetVertexBufferData(v, start, start, count, 0, WoodVertex.Quiet);
            }
        }

        // ---- colliders ----

        static int[] HullTriangles()
        {
            var t = new int[(HullRings - 1) * HullAngles * 6 + 2 * (HullAngles - 2) * 3];
            int n = 0;
            for (int j = 0; j + 1 < HullRings; j++)
                for (int a = 0; a < HullAngles; a++)
                {
                    int b = (a + 1) % HullAngles, p = j * HullAngles, q = p + HullAngles;
                    t[n++] = p + a; t[n++] = q + a; t[n++] = q + b;
                    t[n++] = p + a; t[n++] = q + b; t[n++] = p + b;
                }
            int top = (HullRings - 1) * HullAngles;
            for (int a = 1; a + 1 < HullAngles; a++)
            {
                t[n++] = 0; t[n++] = a; t[n++] = a + 1;
                t[n++] = top; t[n++] = top + a + 1; t[n++] = top + a;
            }
            return t;
        }

        void BuildBlock(int k)
        {
            int from = _joints[k], to = _joints[k + 1], every = Field.Angles / HullAngles;
            for (int j = 0; j < HullRings; j++)
            {
                int row = from + (to - from) * j / (HullRings - 1);
                for (int a = 0; a < HullAngles; a++) s_hull[j * HullAngles + a] = Field.Point(row, a * every);
            }
            _hulls[k].vertices = s_hull;
            _hulls[k].RecalculateBounds();
            _blocks[k].sharedMesh = null; // assigning the same mesh again would not cook it again
            _blocks[k].sharedMesh = _hulls[k];
        }

        /// <summary>A convex block can't have a dent, so the joint between two blocks moves to the bottom of the notch.</summary>
        void RebuildBlocks(int from, int to)
        {
            int lowest = from;
            for (int j = from; j <= to; j++) if (Field.Area(j) < Field.Area(lowest)) lowest = j;
            int near = 0;
            for (int k = 1; k < _blockCount; k++) if (near == 0 || Mathf.Abs(_joints[k] - lowest) < Mathf.Abs(_joints[near] - lowest)) near = k;
            if (near > 0 && lowest - _joints[near - 1] >= 3 && _joints[near + 1] - lowest >= 3 && Field.Left(lowest) < Field.Left(_joints[near]) - 0.01f)
            {
                from = Mathf.Min(from, _joints[near]);
                to = Mathf.Max(to, _joints[near]);
                _joints[near] = lowest;
            }
            for (int k = 0; k < _blockCount; k++)
                if (_joints[k] <= to && _joints[k + 1] >= from) BuildBlock(k);
        }

        // ---- blows ----

        public static WoodPiece Of(Rigidbody body) => body != null && body.TryGetComponent(out WoodPiece piece) && piece.InUse ? piece : null;

        /// <summary>
        /// A blade's edge lands. The line from..to is the real edge, 'motion' the way it moves, 'contact' where the swing met
        /// the collider (all in the world); 'edge' is what the blade sounds like in wood (null = the log's own chop). None if the edge doesn't meet the wood: then it's a blunt blow.
        /// </summary>
        public WoodOutcome Strike(Vector3 edgeFrom, Vector3 edgeTo, Vector3 motion, Vector3 contact, float energy, SoundSet edge = null)
        {
            _edge = edge != null && edge.HasClips ? edge : null;
            WoodOutcome outcome = Bite(edgeFrom, edgeTo, motion, contact, energy);
            _edge = null;
            return outcome;
        }

        SoundSet _edge; // the sound of the blade now in the wood, until it has been heard; null for a blunt blow

        /// <summary>Wood giving way: its own sound, and under it the blade that did it. One bite a blow.</summary>
        void Give(SoundSet sound, Vector3 at, float loudness)
        {
            ImpactAudio.Play(sound, at, loudness);
            if (_edge == null) return;
            ImpactAudio.Play(_edge, at, UnderBreak * loudness);
            _edge = null;
        }

        const float UnderBreak = 0.6f;

        WoodOutcome Bite(Vector3 edgeFrom, Vector3 edgeTo, Vector3 motion, Vector3 contact, float energy)
        {
            var blow = new WoodBlow
            {
                edgeFrom = transform.InverseTransformPoint(edgeFrom),
                edgeTo = transform.InverseTransformPoint(edgeTo),
                motion = transform.InverseTransformDirection(motion).normalized,
                energy = energy * Log.soft,
            };
            WoodProfile p = Log.profile;
            if (!WoodChop.Bite(Field, blow, p, out WoodBite bite))
            {
                // the head met the wood but its edge line just passes it by: the wood takes it where they touched
                Vector3 at = transform.InverseTransformPoint(contact), shift = at - Vector3.Lerp(blow.edgeFrom, blow.edgeTo, 0.5f);
                shift -= blow.motion * Vector3.Dot(shift, blow.motion);
                blow.edgeFrom += shift;
                blow.edgeTo += shift;
                if (!WoodChop.Bite(Field, blow, p, out bite)) return default;
            }

            float share = Mathf.Clamp01(energy / p.fullBlow);
            int crack = CrackNear(bite.point, p.samePlace);
            if (crack >= 0) return Finish(crack, blow, bite, share);

            if (bite.grain == WoodGrain.End)
            {
                float rim = RimDistance(bite.point);
                if (rim > p.edge) return CrackAcrossEnd(blow, bite, share);
                return CrackEdge(blow, bite, bite.outward, false, share);
            }
            float down = bite.point.y - Field.Y(0), up = Field.Y(Field.Rows - 1) - bite.point.y;
            if (Mathf.Min(down, up) < p.edge) return CrackEdge(blow, bite, down < up ? Vector3.down : Vector3.up, true, share);
            Vector3 lip = LipBeside(bite.point, p.edge);
            if (lip != Vector3.zero) return CrackEdge(blow, bite, lip, false, share); // it rises to the surface or comes out in the notch, whichever is first
            return Chip(BestNotch(bite, Vector3.zero, false), 1, share, WoodResult.Chip);
        }

        /// <summary>
        /// Where a line of sight (world space) meets the floor or wall of a notch: wood well below where the bark was. The
        /// collider blocks bridge notches, so a ray against the physics stops short of it. False on uncut wood.
        /// </summary>
        public bool InNotch(Vector3 from, Vector3 way, float far, out Vector3 point)
        {
            point = default;
            Vector3 start = transform.InverseTransformPoint(from), along = transform.InverseTransformDirection(way).normalized;
            if (!Field.Enter(start, along, far, out float at, out _)) return false;
            Vector3 met = start + along * at;
            if (Field.Bark.Depth(met.x, met.y, met.z) < NotchDeep) return false;
            point = transform.TransformPoint(met);
            return true;
        }

        const float NotchDeep = 0.035f;

        /// <summary>A blunt tool lands: a dent and crumbs. It can still finish a crack.</summary>
        public WoodOutcome Bump(Vector3 contact, Vector3 motion, float energy)
        {
            WoodProfile p = Log.profile;
            Vector3 at = transform.InverseTransformPoint(contact), way = transform.InverseTransformDirection(motion).normalized;
            // the blocks bridge notches: find the wood itself
            if (Field.Enter(at - way * 0.3f, way, 0.6f, out float reach, out _)) at += way * (reach - 0.3f);
            float share = Mathf.Clamp01(energy / p.fullBlow);
            int crack = CrackNear(at, p.samePlace);
            if (crack >= 0 && share >= p.shatterFrom)
            {
                Vector3 around = Vector3.Cross(way, Vector3.up);
                if (around.sqrMagnitude < 1e-4f) around = Vector3.right;
                around = around.normalized * 0.05f;
                var blow = new WoodBlow { edgeFrom = at - around, edgeTo = at + around, motion = way, energy = 0.5f * energy };
                return Finish(crack, blow, default, share);
            }
            if (Mathf.Abs(at.y - Field.Y(0)) < 0.01f || Mathf.Abs(at.y - Field.Y(Field.Rows - 1)) < 0.01f) return default; // an end face has no bark to bruise
            double took = Field.Dent(at, 0.035f, Mathf.Lerp(0.0015f, 0.007f, share), Log.Cutter.Old, out int from, out int to);
            if (took <= 0.0) return default;
            Splinters(at, -way);
            Changed(from, to);
            return new WoodOutcome { result = WoodResult.Dent };
        }

        /// <summary>It fell, rolled into something, or something heavy fell on it.</summary>
        void OnCollisionEnter(Collision collision)
        {
            if (collision.rigidbody != null && collision.rigidbody.mass < 0.5f) return; // its own chips leaving it
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal));
            if (speed < 0.5f || Log == null || Time.time < _nextKnock) return;
            _nextKnock = Time.time + 0.12f; // a log rocking on its ends is one knock, not a rattle
            ImpactAudio.Play(Log.profile.knock, collision.GetContact(0).point, Mathf.Clamp01(speed / 4f), transform);
        }

        /// <summary>
        /// The wedge a bite takes out: the way it wants to break if there is wood there. On the lip of an earlier notch that
        /// way can be thin air; then the standing wood on the other side goes, or the edge turns straight in, as a blade that
        /// has stuck does. So no swing that lands is wasted.
        /// </summary>
        WoodNotch BestNotch(in WoodBite bite, Vector3 towards, bool runsOut)
        {
            const double Enough = 6e-6; // 3 g of pine
            WoodProfile p = Log.profile;
            WoodNotch best = WoodChop.Notch(bite, p, towards, runsOut);
            double most = Field.WouldTake(best);
            if (most >= Enough) return best;
            for (int k = 0; k < 3; k++)
            {
                WoodBite other = bite;
                if (k > 0)
                {
                    other.motion = -bite.outward + bite.edge * Vector3.Dot(bite.outward, bite.edge);
                    if (other.motion.sqrMagnitude < 0.01f) break;
                    other.motion = other.motion.normalized;
                    other.depth = Mathf.Max(bite.depth, 0.015f);
                }
                WoodNotch notch = WoodChop.Notch(other, p, k == 1 ? best.aside : -best.aside, false);
                double takes = Field.WouldTake(notch);
                if (takes <= most * 1.2) continue;
                most = takes;
                best = notch;
                if (most >= Enough) break;
            }
            return best;
        }

        int CrackNear(Vector3 at, float reach)
        {
            int best = -1;
            for (int i = 0; i < MostCracks; i++)
            {
                if (!_cracks[i].open) continue;
                float d = _cracks[i].Distance(at);
                if (d >= reach) continue;
                reach = d;
                best = i;
            }
            return best;
        }

        float RimDistance(Vector3 at)
        {
            int row = at.y > 0.5f * (Field.Y(0) + Field.Y(Field.Rows - 1)) ? Field.Rows - 1 : 0;
            Vector2 c = Field.Centre(row);
            return Field.Radius(row, Field.AngleOf(row, at)) - new Vector2(at.x - c.x, at.z - c.y).magnitude;
        }

        /// <summary>Is there an earlier notch beside this standing wood? The way to it along the log, or zero.</summary>
        Vector3 LipBeside(Vector3 at, float reach)
        {
            int row = Mathf.Clamp(Mathf.RoundToInt((at.y - Field.Y(0)) / Field.Bark.Step), 0, Field.Rows - 1), a = Field.AngleOf(row, at);
            float depth = DepthAt(row, a);
            if (depth > 0.012f) return Vector3.zero; // it is in the notch itself
            for (int step = 1; step * Field.Bark.Step <= reach; step++)
            {
                if (row + step < Field.Rows && DepthAt(row + step, a) > depth + 0.015f) return Vector3.up;
                if (row - step >= 0 && DepthAt(row - step, a) > depth + 0.015f) return Vector3.down;
            }
            return Vector3.zero;
        }

        float DepthAt(int row, int a)
        {
            Vector3 q = Field.Point(row, a);
            return Field.Bark.Depth(q.x, q.y, q.z);
        }

        /// <summary>First blow on an edge: a small chip, and the wood round it splits and lifts, ready to go.</summary>
        WoodOutcome CrackEdge(in WoodBlow blow, in WoodBite bite, Vector3 towards, bool atEnd, float share)
        {
            WoodProfile p = Log.profile;
            WoodNotch notch = BestNotch(bite, towards, atEnd);
            bool runsOut = atEnd && Vector3.Dot(notch.aside, towards) > 0f;
            towards = notch.aside;
            WoodBlow nick = blow;
            nick.energy *= p.nickShare;
            if (WoodChop.Bite(Field, nick, p, out WoodBite small))
                Chip(BestNotch(small, towards, false), 1, share, WoodResult.Crack);
            Vector3 radial = new Vector3(bite.outward.x, 0f, bite.outward.z).normalized;
            // the crack you see runs along the grain from the blow, in the plane through the middle of the log
            var crack = new WoodCrack
            {
                open = true,
                at = bite.point,
                blow = blow,
                towards = towards,
                runsOut = runsOut,
                notch = notch,
                lift = p.lift,
                normal = new Vector2(-radial.z, radial.x),
                side = new Vector2(radial.x, radial.z),
                reach = 0f,
                width = Mathf.Lerp(0.0015f, 0.004f, share),
            };
            crack.offset = Vector2.Dot(crack.normal, new Vector2(bite.point.x, bite.point.z));
            float run = 0.05f + 0.13f * share;
            crack.from = bite.point.y - run;
            crack.to = bite.point.y + run;
            Open(crack);
            Upload(RowNear(notch.from), RowNear(notch.to));
            Give(p.crack, transform.TransformPoint(bite.point), Mathf.Max(0.35f, share));
            return new WoodOutcome { result = WoodResult.Crack };
        }

        /// <summary>First blow on the middle of an end face: a split right across it, running down into the wood.</summary>
        WoodOutcome CrackAcrossEnd(in WoodBlow blow, in WoodBite bite, float share)
        {
            WoodProfile p = Log.profile;
            var line = new Vector2(bite.edge.x, bite.edge.z).normalized;
            bool upper = bite.normal.y > 0f;
            var crack = new WoodCrack
            {
                open = true, splits = true, at = bite.point, blow = blow, normal = new Vector2(-line.y, line.x), side = line, reach = -10f,
                width = Mathf.Lerp(0.002f, 0.005f, share),
            };
            crack.offset = Vector2.Dot(crack.normal, new Vector2(bite.point.x, bite.point.z));
            float run = Mathf.Max(0.03f, p.splitPerBlow * share);
            crack.from = upper ? Field.Y(Field.Rows - 1) - run : Field.Y(0) - 0.02f;
            crack.to = upper ? Field.Y(Field.Rows - 1) + 0.02f : Field.Y(0) + run;
            Splinters(bite.point, bite.normal);
            Vector3 at = transform.TransformPoint(bite.point);
            if (run >= Field.Length) return SplitInTwo(crack, share);
            Open(crack);
            Give(p.crack, at, Mathf.Max(0.35f, share));
            return new WoodOutcome { result = WoodResult.Crack };
        }

        /// <summary>A second blow on a crack: a split runs on (and through), a cracked edge shatters.</summary>
        WoodOutcome Finish(int i, in WoodBlow blow, in WoodBite bite, float share)
        {
            WoodProfile p = Log.profile;
            WoodCrack crack = _cracks[i];
            Vector3 at = transform.TransformPoint(crack.at);
            if (crack.splits)
            {
                float run = p.splitPerBlow * share;
                if (crack.at.y > 0.5f * (Field.Y(0) + Field.Y(Field.Rows - 1))) crack.from -= run; else crack.to += run;
                crack.width = Mathf.Min(0.012f, crack.width + 0.003f * share);
                _cracks[i] = crack;
                if (crack.from <= Field.Y(0) + 0.01f && crack.to >= Field.Y(Field.Rows - 1) - 0.01f) return SplitInTwo(crack, share);
                Splinters(crack.at, Vector3.up * Mathf.Sign(crack.at.y - 0.5f * (Field.Y(0) + Field.Y(Field.Rows - 1))));
                ShowCracks();
                Give(p.crack, at, Mathf.Max(0.35f, share));
                return new WoodOutcome { result = WoodResult.Crack };
            }
            if (share < p.shatterFrom)
            {
                crack.from -= 0.12f * share + 0.01f;
                crack.to += 0.12f * share + 0.01f;
                crack.width = Mathf.Min(0.006f, crack.width + 0.0007f);
                _cracks[i] = crack;
                ShowCracks();
                Give(p.crack, at, Mathf.Max(0.25f, share));
                return new WoodOutcome { result = WoodResult.Crack };
            }
            // everything the first blow loosened goes, driven by both
            _cracks[i] = default;
            WoodBlow both = crack.blow;
            both.energy = crack.blow.energy * (1f - p.nickShare) + blow.energy;
            WoodNotch notch = WoodChop.Bite(Field, both, p, out WoodBite deep) ? BestNotch(deep, crack.towards, crack.runsOut) : crack.notch;
            int parts = Mathf.RoundToInt(Mathf.Lerp(p.fewestSplinters, p.mostSplinters, share));
            WoodOutcome outcome = Chip(notch, parts, share, WoodResult.Shatter);
            Upload(RowNear(crack.notch.from), RowNear(crack.notch.to)); // what had lifted but stayed lies down again
            ShowCracks();
            if (outcome.result == WoodResult.None) return bite.depth > 0f ? Chip(BestNotch(bite, Vector3.zero, false), parts, share, WoodResult.Shatter) : outcome;
            return outcome;
        }

        int RowNear(float y) => Mathf.Clamp(Mathf.RoundToInt((y - Field.Y(0)) / Field.Bark.Step), 0, Field.Rows - 1);

        void Open(in WoodCrack crack)
        {
            int slot = -1;
            for (int i = 0; i < MostCracks && slot < 0; i++) if (!_cracks[i].open) slot = i;
            if (slot < 0)
            {
                slot = _nextCrack;
                _nextCrack = (_nextCrack + 1) % MostCracks;
                WoodCrack old = _cracks[slot];
                _cracks[slot] = default;
                if (!old.splits) Upload(RowNear(old.notch.from), RowNear(old.notch.to));
            }
            _cracks[slot] = crack;
            ShowCracks();
        }

        /// <summary>Tells the shader where the cracks run.</summary>
        void ShowCracks()
        {
            for (int i = 0; i < MostCracks; i++)
            {
                WoodCrack c = _cracks[i];
                _material.SetVector(s_crackA[i], c.open ? new Vector4(c.normal.x, c.normal.y, c.offset, c.width) : default);
                _material.SetVector(s_crackB[i], c.open ? new Vector4(c.side.x, c.side.y, c.reach, 0f) : default);
                _material.SetVector(s_crackC[i], c.open ? new Vector4(c.from, c.to, c.at.y, 0f) : default);
            }
        }

        /// <summary>Takes the notch out of the log and throws it away as 'parts' pieces.</summary>
        WoodOutcome Chip(in WoodNotch notch, int parts, float share, WoodResult result)
        {
            WoodProfile p = Log.profile;
            WoodCutter cutter = Log.Cutter;
            if (!Field.Cut(notch, cutter.Old, out int from, out int to)) return default;
            int cells = cutter.Begin(Field, from, to);
            cutter.Splinter(cells, parts, Log.NextSeed());
            Vector3 leaves = transform.TransformDirection(notch.leaves);
            for (int k = 0; k < cutter.Parts; k++)
                if (cutter.Build(k, p.density) && cutter.Mass.mass >= p.crumb)
                    Log.Chips.Throw(cutter, this, leaves, Mathf.Lerp(p.chipSpeed.x, p.chipSpeed.y, share));
            Splinters(notch.bottom, notch.leaves);
            Field.Recentre(from, to);
            Vector3 bottom = transform.TransformPoint(notch.bottom);
            if (result == WoodResult.Shatter) Give(p.shatter, bottom, Mathf.Max(0.3f, share));
            else if (result == WoodResult.Chip)
            {
                ImpactAudio.Play(_edge ?? p.chop, bottom, Mathf.Max(0.3f, share));
                _edge = null;
            }
            WoodOutcome broke = Changed(from, to);
            return broke.result == WoodResult.Broke ? broke : new WoodOutcome { result = result };
        }

        void Splinters(Vector3 at, Vector3 way)
        {
            Vector3 out_ = transform.TransformDirection(way);
            FxPool.Play(Log.profile.splinterEffect, transform.TransformPoint(at), out_.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(out_) : Quaternion.identity);
        }

        /// <summary>After wood is gone: break if too little is left, else redraw, reweigh and collide with the new shape.</summary>
        WoodOutcome Changed(int from, int to)
        {
            WoodProfile p = Log.profile;
            for (int i = 0; i < MostCracks; i++)
            {
                if (!_cracks[i].open || _cracks[i].splits) continue;
                Vector3 at = _cracks[i].at;
                var inward = new Vector3(-_cracks[i].side.x, 0f, -_cracks[i].side.y);
                if (!Field.Inside(at + inward * 0.02f)) _cracks[i] = default; // the cracked wood itself has gone
            }
            int margin = Mathf.Max(2, Mathf.RoundToInt(0.03f / Field.Bark.Step));
            int row = Field.Weakest(margin, out float left);
            if (row >= 0 && left < Log.BreakAt && Log.HasSpare) return BreakAcross(row);
            Upload(from, to);
            RebuildBlocks(from, to);
            Weigh();
            ShowCracks();
            KeepTwigs();
            return default;
        }

        // ---- breaking ----

        WoodOutcome BreakAcross(int row)
        {
            float whole = Field.Mass(Log.profile.density).mass;
            WoodPiece other = Log.TakeSpare();
            Vector3 at = transform.TransformPoint(new Vector3(Field.Centre(row).x, Field.Y(row), Field.Centre(row).y));
            Field.BreakAt(row, other.Field, Log.profile.jagged);
            float y = Field.Y(Field.Rows - 1);
            other.ClearCracks();
            for (int i = 0; i < MostCracks; i++)
            {
                if (!_cracks[i].open || _cracks[i].at.y <= y) continue;
                other._cracks[i] = _cracks[i];
                _cracks[i] = default;
            }
            return Part(other, transform.up, whole, at);
        }

        WoodOutcome SplitInTwo(in WoodCrack crack, float share)
        {
            Field.ShareBeyond(crack.normal.x, crack.normal.y, crack.offset, out float least, out float most);
            Vector3 at = transform.TransformPoint(crack.at);
            float offset = crack.offset;
            if (least < 0.12f || most > 0.88f)
            {
                // too near one side to leave two pieces: it runs through the middle instead, as a real split does
                Vector2 c = Field.Centre(Field.Rows / 2);
                offset = Vector2.Dot(crack.normal, c);
            }
            if (!Log.HasSpare)
            {
                Give(Log.profile.crack, at, Mathf.Max(0.35f, share));
                return new WoodOutcome { result = WoodResult.Crack };
            }
            float whole = Mass;
            WoodPiece other = Log.TakeSpare();
            Field.SplitAlong(crack.normal.x, crack.normal.y, offset, other.Field, 0.0025f);
            ClearCracks();
            other.ClearCracks();
            return Part(other, transform.TransformDirection(new Vector3(crack.normal.x, 0f, crack.normal.y)), whole, at);
        }

        /// <summary>The other half gets a body of its own; a part too light to be a log bursts into chunks.</summary>
        WoodOutcome Part(WoodPiece other, Vector3 way, float whole, Vector3 at)
        {
            WoodProfile p = Log.profile;
            Transform t = other.transform;
            t.SetPositionAndRotation(transform.position, transform.rotation);
            other.gameObject.SetActive(true);
            other.Show();
            Vector3 velocity = Body.linearVelocity, spin = Body.angularVelocity, middle = Body.worldCenterOfMass;
            Show();
            other.Body.position = t.position;
            other.Body.rotation = t.rotation;
            Body.linearVelocity = velocity + Vector3.Cross(spin, Body.worldCenterOfMass - middle) - way * (0.25f * other.Mass / whole);
            other.Body.linearVelocity = velocity + Vector3.Cross(spin, other.Body.worldCenterOfMass - middle) + way * (0.25f * Mass / whole);
            Body.angularVelocity = other.Body.angularVelocity = spin;
            Body.WakeUp();
            other.Body.WakeUp();
            Give(p.breakInTwo, at, 1f);
            FxPool.Play(p.splinterEffect, at, Quaternion.LookRotation(Vector3.up));
            if (Mass < p.smallestPiece) Burst();
            if (other.Mass < p.smallestPiece) other.Burst();
            Log.CameApart(at);
            return new WoodOutcome { result = WoodResult.Broke, brokenMass = whole };
        }

        /// <summary>The whole piece goes to chunks.</summary>
        void Burst()
        {
            WoodProfile p = Log.profile;
            WoodCutter cutter = Log.Cutter;
            cutter.Splinter(cutter.BeginWhole(Field), p.mostSplinters, Log.NextSeed());
            float density = cutter.DensityFor(Mass);
            for (int k = 0; k < cutter.Parts; k++)
                if (density > 0f && cutter.Build(k, density) && cutter.Mass.mass >= p.crumb)
                    Log.Chips.Throw(cutter, this, transform.TransformDirection(cutter.Middle - Body.centerOfMass) + Vector3.up * 0.05f, 0.5f * p.chipSpeed.x);
            Retire();
        }
    }
}
