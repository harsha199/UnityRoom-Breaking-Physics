using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Draws a rope, or a clothesline's cord, as a thin six-sided tube along its cloth's first particles (a rope has no
    /// triangles of its own, so without this it would be invisible). The tube lives on its own object at the world origin
    /// and is rewritten each frame from the simulation, so it swings, sags and parts where the cord is cut: a cut segment
    /// is collapsed to a point, leaving the gap. One mesh, no per-frame allocation.
    /// </summary>
    [AddComponentMenu("Rage Room/Cord Tube")]
    [DisallowMultipleComponent]
    public class CordTube : MonoBehaviour
    {
        [Tooltip("The rope or clothesline whose line is drawn.")]
        public SoftCloth cloth;
        [Tooltip("Metres. A rope is about 6 mm, a clothesline cord 2 mm.")]
        [Min(0.0005f)] public float radius = 0.006f;
        public Material material;

        public const int Sides = 6;

        /// <summary>The tube's mesh (null until the cloth has been built).</summary>
        public Mesh Mesh { get; private set; }

        GameObject _holder;
        Vector3[] _vertices = new Vector3[0];
        int _segments;
        Vector3 _lo, _hi;

        void Awake()
        {
            if (cloth == null) cloth = GetComponent<SoftCloth>();
        }

        void OnDestroy()
        {
            if (_holder != null) Destroy(_holder);
            if (Mesh != null) Destroy(Mesh);
        }

        /// <summary>How many segments this cloth's cord has.</summary>
        static int SegmentsOf(SoftCloth c) => c.shape == ClothShapeKind.ClothesLine ? ClothShapes.LineSegments(c.Resolution) : c.Resolution;

        void Create(int segments)
        {
            _segments = segments;
            _vertices = new Vector3[segments * 2 * Sides];
            var triangles = new int[segments * Sides * 6];
            int t = 0;
            for (int s = 0; s < segments; s++)
            {
                int a = s * 2 * Sides, b = a + Sides;
                for (int k = 0; k < Sides; k++)
                {
                    int k2 = (k + 1) % Sides;
                    triangles[t++] = a + k; triangles[t++] = b + k; triangles[t++] = b + k2;
                    triangles[t++] = a + k; triangles[t++] = b + k2; triangles[t++] = a + k2;
                }
            }
            Mesh = new Mesh { name = name + " (cord)" };
            Mesh.MarkDynamic();
            Mesh.vertices = _vertices;
            Mesh.triangles = triangles;
            _holder = new GameObject(name + " cord");
            _holder.AddComponent<MeshFilter>().sharedMesh = Mesh;
            MeshRenderer r = _holder.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            else if (cloth.fabric != null) r.sharedMaterial = cloth.fabric;
        }

        void LateUpdate()
        {
            if (cloth == null || cloth.Sim == null) return;
            ClothSim sim = cloth.Sim;
            int segments = Mathf.Min(SegmentsOf(cloth), sim.ParticleCount - 1);
            if (segments < 1) return;
            if (Mesh == null) Create(segments);
            if (segments != _segments) return; // the cloth was rebuilt at another resolution; the next frame's component restarts it

            for (int s = 0; s < _segments; s++)
            {
                Vector3 p = sim.Position[s], q = sim.Position[s + 1];
                bool alive = s >= sim.LinkCount || sim.Links[s].alive;
                if (!alive) q = p; // a cut segment collapses to a point
                Vector3 axis = q - p;
                float len = axis.magnitude;
                Vector3 dir = len > 1e-6f ? axis / len : Vector3.down;
                Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
                Vector3 up = Vector3.Cross(dir, side);
                float r = alive ? radius : 0f;
                int a = s * 2 * Sides;
                for (int k = 0; k < Sides; k++)
                {
                    float angle = k * (Mathf.PI * 2f / Sides);
                    Vector3 off = (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * r;
                    _vertices[a + k] = p + off;
                    _vertices[a + Sides + k] = q + off;
                }
            }
            Mesh.vertices = _vertices;
            Mesh.RecalculateNormals();
            Mesh.RecalculateBounds();
        }
    }
}
