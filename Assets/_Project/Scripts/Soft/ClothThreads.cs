using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Frayed threads where cloth is cut or torn, and where a scrap too small to keep is removed (spec §6.4): short
    /// thin strands that drift down and are gone after <see cref="Life"/> seconds. A fixed pool drawn as one mesh, so
    /// fraying never creates anything. Raises <see cref="Ripped"/> for every blade tear (the rip sound listens).
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class ClothThreads : MonoBehaviour
    {
        /// <summary>Most threads alive at once; the oldest is reused first.</summary>
        public const int Capacity = 96;

        /// <summary>How long a thread lasts (s).</summary>
        public const float Life = 0.5f;

        const float Width = 0.0008f;

        [Tooltip("The threads' material (a plain unlit or lit colour).")]
        public Material material;

        /// <summary>Every blade tear: where (world), and how long the tear is (m).</summary>
        public static event System.Action<Vector3, float> Ripped;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession() => Ripped = null; // static events survive play sessions when domain reload is off

        internal static void RaiseRipped(Vector3 point, float length)
        {
            System.Action<Vector3, float> ripped = Ripped;
            if (ripped != null) ripped(point, length);
        }

        /// <summary>Threads alive now.</summary>
        public int Active { get; private set; }

        readonly Vector3[] _a = new Vector3[Capacity], _b = new Vector3[Capacity], _velocity = new Vector3[Capacity];
        readonly float[] _age = new float[Capacity];
        readonly List<Vector3> _vertices = new List<Vector3>(Capacity * 4);
        readonly List<int> _triangles = new List<int>(Capacity * 6);
        Mesh _mesh;
        int _next;
        bool _drawn;

        void Awake()
        {
            for (int i = 0; i < Capacity; i++) _age[i] = -1f;
            _mesh = new Mesh { name = "Cloth Threads" };
            _mesh.MarkDynamic();
            for (int i = 0; i < Capacity * 4; i++) _vertices.Add(Vector3.zero);
            for (int i = 0; i < Capacity; i++)
            {
                int v = i * 4;
                _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
                _triangles.Add(v + 2); _triangles.Add(v + 1); _triangles.Add(v + 3);
            }
            _mesh.SetVertices(_vertices);
            _mesh.SetTriangles(_triangles, 0);
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            if (material != null) GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        /// <summary>Frays <paramref name="count"/> threads along a tear of <paramref name="length"/> metres around <paramref name="point"/>.</summary>
        public void Spawn(Vector3 point, float length, int count)
        {
            float spread = Mathf.Max(0.01f, length * 0.5f);
            for (int k = 0; k < count; k++)
            {
                int i = _next;
                _next = (_next + 1) % Capacity;
                if (_age[i] < 0f) Active++;
                _age[i] = 0f;
                _a[i] = point + Random.insideUnitSphere * spread;
                _b[i] = _a[i] + Random.onUnitSphere * Random.Range(0.01f, 0.03f);
                _velocity[i] = Random.insideUnitSphere * 0.3f;
            }
        }

        void LateUpdate()
        {
            if (Active == 0 && !_drawn) return;
            float dt = Time.deltaTime;
            // light strands: they fall slowly (air holds them), so a third of gravity
            Vector3 fall = Physics.gravity * (0.33f * dt);
            Vector3 lo = Vector3.zero, hi = Vector3.zero;
            bool any = false;
            for (int i = 0; i < Capacity; i++)
            {
                int v = i * 4;
                if (_age[i] >= 0f)
                {
                    _age[i] += dt;
                    if (_age[i] >= Life) { _age[i] = -1f; Active--; }
                }
                if (_age[i] < 0f)
                {
                    _vertices[v] = _vertices[v + 1] = _vertices[v + 2] = _vertices[v + 3] = Vector3.zero;
                    continue;
                }
                _velocity[i] += fall;
                Vector3 move = _velocity[i] * dt;
                _a[i] += move;
                _b[i] += move;
                Vector3 along = _b[i] - _a[i];
                Vector3 side = Vector3.Cross(along, Vector3.up);
                if (side.sqrMagnitude < 1e-10f) side = Vector3.Cross(along, Vector3.right);
                side = side.normalized * (Width * 0.5f);
                _vertices[v] = _a[i] - side;
                _vertices[v + 1] = _a[i] + side;
                _vertices[v + 2] = _b[i] - side;
                _vertices[v + 3] = _b[i] + side;
                if (!any) { lo = Vector3.Min(_a[i], _b[i]); hi = Vector3.Max(_a[i], _b[i]); any = true; }
                else { lo = Vector3.Min(lo, Vector3.Min(_a[i], _b[i])); hi = Vector3.Max(hi, Vector3.Max(_a[i], _b[i])); }
            }
            _mesh.SetVertices(_vertices);
            _mesh.bounds = any ? new Bounds((lo + hi) * 0.5f, hi - lo + Vector3.one * Width) : new Bounds(transform.position, Vector3.zero);
            _drawn = any;
        }
    }
}
