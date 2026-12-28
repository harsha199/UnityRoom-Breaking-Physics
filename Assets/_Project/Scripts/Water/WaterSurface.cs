using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Draws the pool's water: a 64 x 64 grid whose heights and normals follow the wave grid every frame. The vertex
    /// lists are built once and reused, so redrawing allocates nothing. Sits on a child of the <see cref="WaterBody"/>,
    /// at the basin's centre.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WaterSurface : MonoBehaviour
    {
        public const int Resolution = 64;

        public WaterBody water;

        Mesh _mesh;
        List<Vector3> _vertices, _normals;
        float[] _gridX, _gridZ;

        void Awake() => Build();

        void LateUpdate() => Refresh();

        void Build()
        {
            if (water == null) water = GetComponentInParent<WaterBody>();
            if (water == null) return;
            var filter = GetComponent<MeshFilter>();
            _mesh = filter.sharedMesh;
            int side = Resolution + 1;
            if (_mesh == null || _mesh.vertexCount != side * side)
            {
                _mesh = Plane(water.Size);
                filter.sharedMesh = _mesh;
            }
            _mesh.MarkDynamic();
            _vertices = new List<Vector3>(side * side);
            _normals = new List<Vector3>(side * side);
            _mesh.GetVertices(_vertices);
            _mesh.GetNormals(_normals);
            if (_normals.Count != _vertices.Count) { _normals.Clear(); for (int i = 0; i < _vertices.Count; i++) _normals.Add(Vector3.up); }
            _gridX = new float[side];
            _gridZ = new float[side];
            for (int i = 0; i < side; i++)
            {
                _gridX[i] = water.Size.x * i / Resolution;
                _gridZ[i] = water.Size.y * i / Resolution;
            }
        }

        /// <summary>Moves the drawn surface to the waves as they are now.</summary>
        public void Refresh()
        {
            if (_vertices == null) Build();
            if (_vertices == null || water.Grid == null) return;
            WaveGrid grid = water.Grid;
            int side = Resolution + 1;
            for (int z = 0, i = 0; z < side; z++)
            for (int x = 0; x < side; x++, i++)
            {
                Vector3 v = _vertices[i];
                v.y = grid.Height(_gridX[x], _gridZ[z]);
                _vertices[i] = v;
                _normals[i] = grid.Normal(_gridX[x], _gridZ[z]);
            }
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
        }

        /// <summary>The flat surface: (Resolution + 1)² vertices over the pool, centred, UVs in metres.</summary>
        public static Mesh Plane(Vector2 size)
        {
            int side = Resolution + 1;
            var vertices = new Vector3[side * side];
            var uvs = new Vector2[side * side];
            var normals = new Vector3[side * side];
            for (int z = 0, i = 0; z < side; z++)
            for (int x = 0; x < side; x++, i++)
            {
                float px = size.x * x / Resolution, pz = size.y * z / Resolution;
                vertices[i] = new Vector3(px - size.x * 0.5f, 0f, pz - size.y * 0.5f);
                uvs[i] = new Vector2(px, pz);
                normals[i] = Vector3.up;
            }
            var triangles = new int[Resolution * Resolution * 6];
            for (int z = 0, t = 0; z < Resolution; z++)
            for (int x = 0; x < Resolution; x++)
            {
                int a = z * side + x;
                triangles[t++] = a; triangles[t++] = a + side; triangles[t++] = a + 1;
                triangles[t++] = a + 1; triangles[t++] = a + side; triangles[t++] = a + side + 1;
            }
            var mesh = new Mesh { name = "Pool water surface" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.normals = normals;
            mesh.triangles = triangles;
            // The waves stay within a few centimetres: bounds that allow for them, so the surface is never culled.
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size.x, 0.2f, size.y));
            return mesh;
        }
    }
}
