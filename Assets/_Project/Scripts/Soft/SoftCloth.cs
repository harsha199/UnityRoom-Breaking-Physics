using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>What a <see cref="SoftCloth"/> is made of: a flat grid (curtain, sheet, towel, duvet), a rope, a stuffed pillow, or a clothesline with its cloths.</summary>
    public enum ClothShapeKind { Grid, Rope, Pillow, ClothesLine }

    /// <summary>Which particles a <see cref="SoftCloth"/> pins where it was built.</summary>
    public enum ClothPins
    {
        /// <summary>Nothing pinned: it lies or falls.</summary>
        None,
        /// <summary>A grid's whole top row (a curtain on rings); a rope's top end.</summary>
        TopRow,
        /// <summary>Both ends of a rope; a grid's two top corners.</summary>
        Ends,
        /// <summary>A grid's top row every 0.25 m plus both corners (pegs on a line); a rope's two ends.</summary>
        Pegs,
    }

    /// <summary>
    /// A cloth item in the scene (spec §6.4, §6.12). <see cref="ClothWorld"/> grants it a share of the level's particle
    /// budget and builds its <see cref="Sim"/> at its first tick after the cloth is enabled (so every cloth enabled in the
    /// same frame is granted from the same total); the cloth then writes its mesh, in its own local space, every frame.
    /// A grid hangs from this transform: its top edge is centred on the transform's position along its right axis, and it
    /// spans <see cref="size"/>.y down along −up. A rope hangs <see cref="size"/>.y down along −up. A pillow is centred.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class SoftCloth : MonoBehaviour
    {
        [Tooltip("Grid: a flat sheet. Rope: a line of links. Pillow: a stuffed closed shell.")]
        public ClothShapeKind shape = ClothShapeKind.Grid;
        [Tooltip("Metres. Grid: width (x) × height (y). Rope: length (the larger of x and y). Pillow: width (x) × thickness (y) × length (z).")]
        public Vector3 size = new Vector3(1f, 1.5f, 0f);
        [Tooltip("Cells along the longest side at the High graphics level.")]
        public int highResolution = 20;
        [Tooltip("Never fewer cells than this along the longest side, at any level.")]
        public int minResolution = 8;
        [Tooltip("kg per square metre (a rope: kg per metre). Curtains 0.3, sheets 0.15, towels 0.4, duvet 0.4, rope 0.05.")]
        public float kgPerSquareMetre = 0.3f;
        [Tooltip("A pillow's filling (kg).")]
        public float fillKg = 0.45f;
        public ClothPins pins = ClothPins.TopRow;
        [Tooltip("A grid's folds: how far each column is moved toward the viewer (m). 0: flat. Curtains 0.04.")]
        public float pleatAmplitude;
        [Tooltip("A grid's folds: the distance along the top edge from one fold to the next (m). Curtains 0.15.")]
        public float pleatWavelength = 0.15f;
        [Tooltip("ClothesLine only: the line between the posts and what is pegged on it. The transform is the left post's end of the line, the line runs along its right axis.")]
        public ClothesLineSpec line = new ClothesLineSpec();
        public Material fabric;
        [Tooltip("Blades can cut it.")]
        public bool cuttable = true;
        [Tooltip("What fills it, for a cut to let out: a pillow's cotton or feathers (it deflates and streams it), a duvet's cotton (a few tufts).")]
        public StuffingKind stuffing = StuffingKind.None;

        /// <summary>
        /// Where the cloth is before it has been built (the editor places things by this, and the room's checks too): its resting
        /// extent in world space, from <see cref="shape"/>, <see cref="size"/> and this transform. A grid hangs down from the
        /// transform, a pillow is centred on it, a clothesline runs along its right axis.
        /// </summary>
        public Bounds WorldRestBounds()
        {
            Vector3 min, max;
            switch (shape)
            {
                case ClothShapeKind.Pillow:
                    min = -size * 0.5f;
                    max = size * 0.5f;
                    break;
                case ClothShapeKind.Rope:
                    min = new Vector3(-0.01f, -Mathf.Max(size.x, size.y), -0.01f);
                    max = new Vector3(0.01f, 0f, 0.01f);
                    break;
                case ClothShapeKind.ClothesLine:
                {
                    float low = 0f, front = 0.01f, back = -0.01f;
                    foreach (HungCloth h in line.hung)
                    {
                        low = Mathf.Max(low, h.height);
                        front = Mathf.Max(front, h.depth + 0.01f);
                        back = Mathf.Min(back, h.depth - 0.01f);
                    }
                    min = new Vector3(0f, -low, back);
                    max = new Vector3(line.postDistance, 0f, front);
                    break;
                }
                default:
                {
                    float fold = Mathf.Abs(pleatAmplitude) + 0.01f;
                    min = new Vector3(-size.x * 0.5f, -size.y, -fold);
                    max = new Vector3(size.x * 0.5f, 0f, fold);
                    break;
                }
            }
            Matrix4x4 toWorld = transform.localToWorldMatrix;
            Bounds bounds = new Bounds(toWorld.MultiplyPoint3x4(min), Vector3.zero);
            for (int i = 1; i < 8; i++)
                bounds.Encapsulate(toWorld.MultiplyPoint3x4(new Vector3((i & 1) != 0 ? max.x : min.x, (i & 2) != 0 ? max.y : min.y, (i & 4) != 0 ? max.z : min.z)));
            return bounds;
        }

        /// <summary>A cut pillow's stuffing leaves at this many tufts a second per metre of cut at full pressure (spec §6.4).</summary>
        public const float PillowTuftsPerMetrePerSecond = 400f;
        /// <summary>Seconds a cut pillow takes to go flat.</summary>
        public const float DeflateSeconds = 2f;
        /// <summary>A cut duvet lets out min(<see cref="DuvetMaxTufts"/>, this × the cut's length in metres) tufts: "a few".</summary>
        public const float DuvetTuftsPerMetre = 30f;
        public const int DuvetMaxTufts = 10;

        /// <summary>
        /// A blade's edge swept through this cloth but it is not <see cref="cuttable"/> (a chain): where it met it. Raised by
        /// <see cref="ClothWorld"/> once per tick at most.
        /// </summary>
        public event System.Action<Vector3> EdgeStopped;

        internal void RaiseEdgeStopped(Vector3 point) => EdgeStopped?.Invoke(point);

        /// <summary>A rope's length: SoftBuilder's manifests give it in x, the Inspector's tooltip in y; the larger counts.</summary>
        public float RopeLength => Mathf.Max(size.x, size.y);

        /// <summary>The running cloth, or null until <see cref="ClothWorld"/> has built it.</summary>
        public ClothSim Sim { get; private set; }

        /// <summary>The particles <see cref="ClothWorld"/> granted (0 until built).</summary>
        public int Granted { get; private set; }

        /// <summary>Cells along the longest side it was built with.</summary>
        public int Resolution { get; private set; }

        /// <summary>Where a grid's particles are in <see cref="Sim"/>.</summary>
        public ClothGridInfo Grid { get; private set; }

        Mesh _mesh;
        readonly List<Vector3> _positions = new List<Vector3>(), _normals = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<int> _triangles = new List<int>();

        /// <summary>Particles a build at <paramref name="resolution"/> cells along the longest side makes.</summary>
        public int ParticlesAt(int resolution)
        {
            resolution = Mathf.Max(1, resolution);
            switch (shape)
            {
                case ClothShapeKind.Rope:
                    return resolution + 1;
                case ClothShapeKind.ClothesLine:
                    return ClothShapes.ClothesLineParticles(line, resolution);
                case ClothShapeKind.Pillow:
                {
                    float longest = Mathf.Max(Mathf.Max(size.x, size.z), 1e-4f);
                    int nx = Mathf.Max(2, Mathf.RoundToInt(resolution * size.x / longest));
                    int nz = Mathf.Max(2, Mathf.RoundToInt(resolution * size.z / longest));
                    return (nx + 1) * (nz + 1) + (nx - 1) * (nz - 1);
                }
                default:
                {
                    GridCells(resolution, out int cols, out int rows);
                    return cols * rows;
                }
            }
        }

        // particles along x and y for a grid (ClothShapes.Grid takes particle counts, at least 2)
        void GridCells(int resolution, out int cols, out int rows)
        {
            float longest = Mathf.Max(Mathf.Max(size.x, size.y), 1e-4f);
            cols = Mathf.Max(2, Mathf.RoundToInt(resolution * size.x / longest) + 1);
            rows = Mathf.Max(2, Mathf.RoundToInt(resolution * size.y / longest) + 1);
        }

        /// <summary>Particles at <see cref="highResolution"/>: the weight of this cloth in the budget split.</summary>
        public int HighParticles => ParticlesAt(Mathf.Max(highResolution, minResolution));

        /// <summary>Particles at <see cref="minResolution"/>: the least it is ever granted.</summary>
        public int MinParticles => ParticlesAt(minResolution);

        /// <summary>The finest resolution (at least <see cref="minResolution"/>) whose build fits in <paramref name="particles"/>.</summary>
        public int ResolutionFor(int particles)
        {
            int r = Mathf.Max(1, minResolution);
            int ceiling = Mathf.Max(r, highResolution) * 4;
            while (r < ceiling && ParticlesAt(r + 1) <= particles) r++;
            return r;
        }

        void OnEnable()
        {
            if (Sim != null) return; // re-enabled: keep the cloth as it was
            ClothWorld world = ClothWorld.Instance;
            if (world != null) world.Register(this);
        }

        void OnDisable()
        {
            ClothWorld world = ClothWorld.Existing;
            if (world != null && Sim == null) world.Unregister(this);
        }

        void OnDestroy()
        {
            ClothWorld world = ClothWorld.Existing;
            if (world != null) world.Unregister(this);
            if (_mesh != null) Destroy(_mesh);
        }

        /// <summary>Put the cloth back as it hung at the start: rebuilt whole at rest, leaks stopped (Reset room).</summary>
        public void ResetToStart()
        {
            if (Sim == null) return; // not built yet: it will be built whole
            int headroom = Sim.SplitHeadroom;
            Sim.Torn -= OnTorn;
            _leaking = false;
            _leakLength = 0f;
            _burstLeft = 0;
            Build(Granted, headroom);
        }

        /// <summary>Builds the sim from a grant (called by <see cref="ClothWorld"/>). <paramref name="headroom"/> extra particles are kept for cuts.</summary>
        // the swish (SoftSounds): was the cloth's fastest point over the swish speed last tick, and when it last swished
        internal bool swishFast;
        internal float lastSwish = -1e9f;

        internal void Build(int granted, int headroom)
        {
            Granted = granted;
            Resolution = ResolutionFor(granted);
            int particles = ParticlesAt(Resolution);
            headroom = Mathf.Max(0, headroom);
            int capacity = particles + headroom;
            var sim = new ClothSim(capacity, capacity * 8 + 16, capacity * 2 + 8, new ClothSettings());
            sim.SplitHeadroom = headroom;
            Transform t = transform;
            Vector3 origin = t.position, right = t.right, down = -t.up;
            switch (shape)
            {
                case ClothShapeKind.Rope:
                {
                    int first = ClothShapes.Rope(sim, origin, origin + down * Mathf.Max(RopeLength, 0.01f), Resolution, kgPerSquareMetre, 0f, cuttable);
                    int last = first + Resolution;
                    if (pins != ClothPins.None) sim.Pin(first, sim.Position[first]);
                    if (pins == ClothPins.Ends || pins == ClothPins.Pegs) sim.Pin(last, sim.Position[last]);
                    break;
                }
                case ClothShapeKind.ClothesLine:
                {
                    int first = ClothShapes.ClothesLine(sim, origin, right, line, Resolution, LineKgPerMetre, FabricGroups(null));
                    int last = first + ClothShapes.LineSegments(Resolution);
                    if (pins != ClothPins.None) { sim.Pin(first, sim.Position[first]); sim.Pin(last, sim.Position[last]); }
                    if (!cuttable)
                        for (int l = 0; l < sim.LinkCount; l++) sim.Links[l].cuttable = false;
                    break;
                }
                case ClothShapeKind.Pillow:
                {
                    float shellKg = kgPerSquareMetre * 2f * size.x * size.z;
                    ClothShapes.Pillow(sim, origin, t.rotation, size, Resolution, shellKg, fillKg);
                    break;
                }
                default:
                {
                    GridCells(Resolution, out int cols, out int rows);
                    float width = Mathf.Max(size.x, 0.01f), height = Mathf.Max(size.y, 0.01f);
                    ClothGridInfo g = ClothShapes.Grid(sim, origin - right * (width * 0.5f), right, down, width, height, cols, rows, kgPerSquareMetre);
                    ClothShapes.Pleats(sim, g, t.forward, pleatAmplitude, pleatWavelength);
                    Grid = g;
                    if (!cuttable)
                        for (int l = 0; l < sim.LinkCount; l++) sim.Links[l].cuttable = false;
                    PinGrid(sim, g, width);
                    break;
                }
            }
            Sim = sim;
            sim.Torn += OnTorn;

            if (_mesh == null)
            {
                _mesh = new Mesh { name = name + " (cloth)" };
                _mesh.MarkDynamic();
            }
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = GetComponent<MeshRenderer>();
            if (shape == ClothShapeKind.ClothesLine)
            {
                var materials = new List<Material>();
                FabricGroups(materials);
                if (materials.Count > 0) meshRenderer.sharedMaterials = materials.ToArray();
                else if (fabric != null) meshRenderer.sharedMaterial = fabric;
                _groups = new List<int>[Mathf.Max(1, materials.Count)];
                for (int g = 0; g < _groups.Length; g++) _groups[g] = new List<int>();
            }
            else if (fabric != null) meshRenderer.sharedMaterial = fabric;
            WriteMesh();
        }

        void PinGrid(ClothSim sim, ClothGridInfo g, float width)
        {
            if (pins == ClothPins.None) return;
            int last = g.cols - 1;
            if (pins == ClothPins.Ends) { PinAt(sim, g.Index(0, 0)); PinAt(sim, g.Index(last, 0)); return; }
            float dx = width / last;
            int every = pins == ClothPins.Pegs ? Mathf.Max(1, Mathf.RoundToInt(0.25f / Mathf.Max(dx, 1e-4f))) : 1;
            for (int c = 0; c <= last; c++)
                if (c % every == 0 || c == last) PinAt(sim, g.Index(c, 0));
        }

        static void PinAt(ClothSim sim, int i) => sim.Pin(i, sim.Position[i]);

        void LateUpdate()
        {
            if (Sim != null) WriteMesh();
        }

        // a cut pillow: it deflates over DeflateSeconds and streams its stuffing from the cut at EmitRate(cut length, pressure, 400)
        bool _leaking;
        float _leakLength;
        Vector3 _leakAt;
        // a cut duvet: a few tufts per cut, at most DuvetMaxTufts until it has been left alone a while
        float _lastBurst = -1e9f;
        int _burstLeft;

        void OnTorn(ClothTearEvent e)
        {
            if (!e.byBlade || e.links == 0 || stuffing == StuffingKind.None) return;
            if (Sim.HasPressure)
            {
                _leakAt = _leakLength <= 0f ? e.point : Vector3.Lerp(_leakAt, e.point, e.length / (_leakLength + e.length));
                _leakLength += e.length;
                if (!_leaking) { _leaking = true; Sim.StartDeflating(DeflateSeconds); }
                return;
            }
            StuffingPool pool = StuffingPool.Instance;
            if (pool == null) return;
            if (Time.time - _lastBurst > 1.5f) _burstLeft = DuvetMaxTufts;
            _lastBurst = Time.time;
            int n = Mathf.Min(_burstLeft, Mathf.Max(1, Mathf.RoundToInt(DuvetTuftsPerMetre * e.length)));
            if (n <= 0) return;
            _burstLeft -= n;
            pool.Emit(stuffing, e.point, Vector3.up * 0.8f, n, 0.6f);
        }

        void FixedUpdate()
        {
            if (!_leaking || Sim == null) return;
            StuffingPool pool = StuffingPool.Instance;
            if (pool == null) return;
            float pressure = Sim.PressureScale;
            float rate = pressure > 0.005f ? StuffingSim.EmitRate(_leakLength, pressure, PillowTuftsPerMetrePerSecond) : 0f;
            pool.Stream(this, stuffing, _leakAt, Vector3.up, rate);
            if (rate <= 0f) _leaking = false;
        }

        // ClothesLine: one sub-mesh per distinct fabric of the cloths hung on it
        List<int>[] _groups;

        /// <summary>The line's own mass per metre (kg): a stout cord, heavier than a rope so a wet sheet doesn't stretch it.</summary>
        public const float LineKgPerMetre = 0.08f;

        /// <summary>Which sub-mesh each hung cloth goes in (its fabric's place in <paramref name="materials"/>, filled in order of first use).</summary>
        int[] FabricGroups(List<Material> materials)
        {
            var group = new int[line.hung.Length];
            var seen = materials ?? new List<Material>();
            for (int k = 0; k < group.Length; k++)
            {
                Material m = line.hung[k].fabric;
                int at = seen.IndexOf(m);
                if (at < 0) { seen.Add(m); at = seen.Count - 1; }
                group[k] = at;
            }
            return group;
        }

        void WriteMesh() => ClothMeshWriter.Write(Sim, _mesh, transform.worldToLocalMatrix, _positions, _normals, _uvs, _triangles, _groups);
    }
}
