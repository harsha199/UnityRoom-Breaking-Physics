using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The chips flying off a log, and the litter they become. A few chips are real bodies; once one lies still on the floor it
    /// is drawn into a single mesh with all the others and its body goes back to the pool, so a floor covered in chips costs
    /// one draw call and no physics. When the litter is full the oldest chips go.
    /// </summary>
    [AddComponentMenu("Rage Room/Wood Debris")]
    [DisallowMultipleComponent]
    public sealed class WoodDebris : MonoBehaviour
    {
        /// <summary>The room in the litter mesh: about 60 chips.</summary>
        public const int LitterVertices = 48000, LitterIndices = 200000;
        /// <summary>Slower than this (m/s) for this long (s) is lying still.</summary>
        const float StillSpeed = 0.05f, StillFor = 0.35f, OldAge = 8f, FreshFor = 0.25f;
        /// <summary>Bodies beyond the moving ones, for chips lying on things that move.</summary>
        const int Resting = 8;

        struct Laid { public int vertex, vertices, index, indices; }

        static WoodDebris s_instance;

        public WoodProfile Profile { get; private set; }
        /// <summary>Chips with a body now, and chips drawn into the litter.</summary>
        public int Loose => _loose.Count;
        public int Littered => _laid.Count;
        /// <summary>The weight of every chip thrown since the last reset (kg), for the scales.</summary>
        public double Thrown { get; private set; }
        public IReadOnlyList<WoodChip> Chips => _loose;
        public Mesh Litter { get; private set; }

        readonly Stack<WoodChip> _free = new Stack<WoodChip>();
        readonly List<WoodChip> _loose = new List<WoodChip>(); // oldest first
        readonly Queue<Laid> _laid = new Queue<Laid>();        // oldest first
        readonly WoodVertex[] _placed = new WoodVertex[WoodCutter.MaxVertices];
        readonly ushort[] _shifted = new ushort[WoodCutter.MaxIndices], _none = new ushort[WoodCutter.MaxIndices];
        readonly RaycastHit[] _under = new RaycastHit[8];
        int _vertexHead, _indexHead;
        uint _random = 12345;

        /// <summary>The scene's chips, made on first use (while the level loads).</summary>
        public static WoodDebris For(WoodProfile profile)
        {
            if (s_instance == null)
            {
                s_instance = new GameObject("[Wood Chips]").AddComponent<WoodDebris>();
                s_instance.Prepare(profile);
            }
            return s_instance;
        }

        public static WoodDebris Existing => s_instance;

        void Prepare(WoodProfile profile)
        {
            Profile = profile;
            FxPool.Warm(profile.splinterEffect);
            var litter = new GameObject("Litter");
            litter.transform.SetParent(transform, false);
            Litter = new Mesh { name = "Wood litter" };
            Litter.MarkDynamic();
            Litter.SetVertexBufferParams(LitterVertices, WoodVertex.Layout);
            Litter.SetIndexBufferParams(LitterIndices, UnityEngine.Rendering.IndexFormat.UInt16);
            Litter.SetIndexBufferData(new ushort[LitterIndices], 0, 0, LitterIndices, WoodVertex.Quiet);
            var room = new Bounds(Vector3.zero, new Vector3(60f, 20f, 60f)); // one mesh for the floor: always drawn
            Litter.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, 0) { bounds = room, vertexCount = LitterVertices }, WoodVertex.Quiet);
            Litter.bounds = room;
            litter.AddComponent<MeshFilter>().sharedMesh = Litter;
            litter.AddComponent<MeshRenderer>().sharedMaterial = profile.material;
            for (int i = 0; i < profile.movingChips + Resting; i++) _free.Push(MakeChip(i));
        }

        WoodChip MakeChip(int number)
        {
            var go = new GameObject("Wood chip " + number);
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var chip = go.AddComponent<WoodChip>();
            chip.owner = this;
            chip.Body = go.GetComponent<Rigidbody>();
            chip.Mesh = new Mesh { name = "Wood chip" };
            chip.Mesh.MarkDynamic();
            chip.Mesh.SetVertexBufferParams(WoodCutter.MaxVertices, WoodVertex.Layout);
            chip.Mesh.SetIndexBufferParams(WoodCutter.MaxIndices, UnityEngine.Rendering.IndexFormat.UInt16);
            go.AddComponent<MeshFilter>().sharedMesh = chip.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Profile.material;
            var box = new GameObject("Box"); // turned to lie flat in the chip, whose own axes are the log's
            box.transform.SetParent(go.transform, false);
            chip.box = box.AddComponent<BoxCollider>();
            chip.box.size = Vector3.one * 0.05f;
            var real = go.AddComponent<RealBody>();
            real.material = RealMaterial.Pine;
            real.bodyClass = BodyClass.SmallDebris;
            return chip;
        }

        void OnDestroy()
        {
            if (Litter != null) Destroy(Litter);
            foreach (WoodChip chip in _free) if (chip != null) Destroy(chip.Mesh);
            for (int i = 0; i < _loose.Count; i++) if (_loose[i] != null) Destroy(_loose[i].Mesh);
            if (s_instance == this) s_instance = null;
        }

        /// <summary>The piece the cutter has just built leaves the log, which stands where 'from' is.</summary>
        internal void Throw(WoodCutter cut, WoodPiece from, Vector3 way, float speed)
        {
            int moving = 0;
            for (int i = 0; i < _loose.Count; i++) if (!_loose[i].Body.IsSleeping()) moving++;
            while ((moving >= Profile.movingChips || _free.Count == 0) && _loose.Count > 0)
            {
                if (!_loose[0].Body.IsSleeping()) moving--;
                Settle(0, true);
            }
            WoodChip chip = _free.Pop();
            _loose.Add(chip);
            Thrown += cut.Mass.mass;

            System.Array.Copy(cut.Vertices, chip.vertices, cut.VertexCount);
            System.Array.Copy(cut.Indices, chip.indices, cut.IndexCount);
            chip.vertexCount = cut.VertexCount;
            chip.indexCount = cut.IndexCount;
            chip.Mesh.SetVertexBufferData(chip.vertices, 0, 0, chip.vertexCount, 0, WoodVertex.Quiet);
            chip.Mesh.SetIndexBufferData(chip.indices, 0, 0, chip.indexCount, WoodVertex.Quiet);
            chip.Mesh.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, chip.indexCount) { bounds = cut.Box, vertexCount = chip.vertexCount }, WoodVertex.Quiet);
            chip.Mesh.bounds = cut.Box;
            FitBox(chip, cut.Middle);

            Transform log = from.transform, t = chip.transform;
            way = way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.up;
            Vector3 at = log.TransformPoint(cut.Middle) + way * 0.01f;
            t.SetPositionAndRotation(at, log.rotation);
            chip.gameObject.layer = chip.box.gameObject.layer = RageRoomLayers.FreshDebris >= 0 ? RageRoomLayers.FreshDebris : 0;
            chip.gameObject.SetActive(true);
            chip.Body.position = at;
            chip.Body.rotation = log.rotation;
            cut.Mass.ApplyTo(chip.Body);
            chip.Body.maxDepenetrationVelocity = 1.5f; // it starts inside the log's convex block: eased out, not fired out
            Vector3 aside = new Vector3(Next() - 0.5f, 0.5f * Next(), Next() - 0.5f);
            chip.Body.linearVelocity = from.Body.GetPointVelocity(at) + (way + aside * 0.7f + Vector3.up * 0.25f) * (speed * (0.7f + 0.6f * Next()));
            chip.Body.angularVelocity = new Vector3(Next() - 0.5f, Next() - 0.5f, Next() - 0.5f) * (5f * speed);
            chip.Body.WakeUp();
            chip.born = Time.time;
            chip.stillSince = -1f;
            chip.fresh = true;
        }

        /// <summary>A thin box: as thick as the chip is towards the middle of the log, as long as it is along the grain.</summary>
        static void FitBox(WoodChip chip, Vector3 middle)
        {
            var radial = new Vector3(middle.x, 0f, middle.z);
            radial = radial.sqrMagnitude > 1e-6f ? radial.normalized : Vector3.right;
            Vector3 around = new Vector3(-radial.z, 0f, radial.x), low = Vector3.one * 1e3f, high = -low;
            for (int i = 0; i < chip.vertexCount; i++)
            {
                Vector3 p = chip.vertices[i].position;
                float r = p.x * radial.x + p.z * radial.z, a = p.x * around.x + p.z * around.z;
                if (r < low.x) low.x = r; if (r > high.x) high.x = r;
                if (p.y < low.y) low.y = p.y; if (p.y > high.y) high.y = p.y;
                if (a < low.z) low.z = a; if (a > high.z) high.z = a;
            }
            Vector3 middleOfBox = 0.5f * (low + high), size = (high - low) * 0.85f; // a wedge fills less than its box
            Transform t = chip.box.transform;
            t.localRotation = Quaternion.LookRotation(around, Vector3.up); // its x is then the radial way
            t.localPosition = radial * middleOfBox.x + Vector3.up * middleOfBox.y + around * middleOfBox.z;
            chip.box.center = Vector3.zero;
            chip.box.size = new Vector3(Mathf.Max(size.x, 0.006f), Mathf.Max(size.y, 0.006f), Mathf.Max(size.z, 0.006f));
        }

        float Next()
        {
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return (_random & 0xffffff) / 16777216f;
        }

        void FixedUpdate()
        {
            float now = Time.time;
            for (int i = _loose.Count - 1; i >= 0; i--)
            {
                WoodChip chip = _loose[i];
                if (chip.fresh && now - chip.born > FreshFor)
                {
                    chip.fresh = false;
                    chip.gameObject.layer = chip.box.gameObject.layer = RageRoomLayers.Debris >= 0 ? RageRoomLayers.Debris : 0;
                }
                if (chip.Body.position.y < -20f) { Settle(i, true); continue; }
                bool still = chip.Body.IsSleeping() || (chip.Body.linearVelocity.sqrMagnitude < StillSpeed * StillSpeed && chip.Body.angularVelocity.sqrMagnitude < 0.25f);
                if (!still) { chip.stillSince = -1f; if (now - chip.born < OldAge) continue; }
                else if (chip.stillSince < 0f) chip.stillSince = now;
                if (now - chip.stillSince >= StillFor || now - chip.born >= OldAge) Settle(i, false);
            }
        }

        /// <summary>
        /// Draws the chip into the litter where it lies and frees its body. A chip on something that can move keeps its body,
        /// unless it must go: then it just vanishes.
        /// </summary>
        void Settle(int i, bool must)
        {
            WoodChip chip = _loose[i];
            bool floor = OnFixedGround(chip);
            if (!floor && !must) return;
            if (floor) Lay(chip);
            _loose.RemoveAt(i);
            chip.gameObject.SetActive(false);
            _free.Push(chip);
        }

        bool OnFixedGround(WoodChip chip)
        {
            int n = Physics.RaycastNonAlloc(chip.Body.worldCenterOfMass, Vector3.down, _under, 0.12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool ground = false;
            for (int k = 0; k < n; k++)
            {
                RaycastHit h = _under[k];
                if (h.rigidbody == chip.Body || h.distance >= nearest) continue;
                nearest = h.distance;
                ground = h.rigidbody == null;
            }
            return ground;
        }

        void Lay(WoodChip chip)
        {
            int vertices = chip.vertexCount, indices = chip.indexCount;
            if (_vertexHead + vertices > LitterVertices) { ClearFrom(true); _vertexHead = 0; }
            if (_indexHead + indices > LitterIndices) { ClearFrom(false); _indexHead = 0; }
            while (_laid.Count > 0 && Overlaps(_laid.Peek(), vertices, indices)) Forget(_laid.Dequeue());

            Matrix4x4 place = chip.transform.localToWorldMatrix;
            for (int k = 0; k < vertices; k++)
            {
                WoodVertex v = chip.vertices[k];
                v.position = place.MultiplyPoint3x4(v.position);
                v.normal = WoodVertex.Pack(place.MultiplyVector(WoodVertex.Unpack(v.normal)), WoodVertex.IsSawnEnd(v.normal), WoodVertex.LookOf(v.normal));
                _placed[k] = v;
            }
            for (int k = 0; k < indices; k++) _shifted[k] = (ushort)(chip.indices[k] + _vertexHead);
            Litter.SetVertexBufferData(_placed, 0, _vertexHead, vertices, 0, WoodVertex.Quiet);
            Litter.SetIndexBufferData(_shifted, 0, _indexHead, indices, WoodVertex.Quiet);
            _laid.Enqueue(new Laid { vertex = _vertexHead, vertices = vertices, index = _indexHead, indices = indices });
            _vertexHead += vertices;
            _indexHead += indices;
            _drawn = Mathf.Max(_drawn, _indexHead);
            Draw();
        }

        int _drawn;

        void Draw() => Litter.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, _drawn) { bounds = Litter.bounds, vertexCount = LitterVertices }, WoodVertex.Quiet);

        /// <summary>The writing place goes back to the start: whatever still lies past it is the oldest and goes first.</summary>
        void ClearFrom(bool vertices)
        {
            while (_laid.Count > 0 && (vertices ? _laid.Peek().vertex >= _vertexHead : _laid.Peek().index >= _indexHead)) Forget(_laid.Dequeue());
        }

        bool Overlaps(in Laid l, int vertices, int indices)
            => (l.vertex < _vertexHead + vertices && _vertexHead < l.vertex + l.vertices) || (l.index < _indexHead + indices && _indexHead < l.index + l.indices);

        void Forget(in Laid l) => Litter.SetIndexBufferData(_none, 0, l.index, l.indices, WoodVertex.Quiet);

        /// <summary>Reset room: every chip gone.</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _loose.Count; i++) { _loose[i].gameObject.SetActive(false); _free.Push(_loose[i]); }
            _loose.Clear();
            _laid.Clear();
            _vertexHead = _indexHead = _drawn = 0;
            Thrown = 0;
            Draw();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession() => s_instance = null;
    }
}
