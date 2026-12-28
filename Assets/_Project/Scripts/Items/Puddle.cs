using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Water on the floor (spec §6.13): a flat disc 2 mm deep that grows as more is poured into it, and a wet patch for
    /// friction (<see cref="WetPatches"/>) of the same size. It stays where it first formed.
    /// </summary>
    public sealed class Puddle : MonoBehaviour
    {
        /// <summary>The water's depth, metres.</summary>
        public const float Depth = 0.002f;

        /// <summary>The widest a puddle spreads, metres: the rest runs off, or soaks away.</summary>
        public const float MaxRadius = 2.5f;

        /// <summary>A puddle of this many litres of water, 2 mm deep: its radius in metres.</summary>
        public static float RadiusFor(float litres) => Mathf.Min(MaxRadius, Mathf.Sqrt(Mathf.Max(0f, litres) * 0.001f / (Mathf.PI * Depth)));

        static Mesh s_disc;

        int _patch = -1;
        float _litres;

        public float Litres => _litres;

        public float Radius { get; private set; }

        /// <summary>A new, empty puddle on a surface at a point. The material is shared by every puddle.</summary>
        public static Puddle Create(Vector3 centre, Material water)
        {
            var go = new GameObject("Puddle");
            go.transform.position = centre + Vector3.up * 0.003f; // above the floor's own surface, below anything standing on it
            go.transform.localScale = Vector3.zero;
            go.AddComponent<MeshFilter>().sharedMesh = Disc();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = water;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var puddle = go.AddComponent<Puddle>();
            puddle._patch = WetPatches.Add(centre, 0f);
            return puddle;
        }

        /// <summary>Pour more in.</summary>
        public void Add(float litres)
        {
            if (litres <= 0f) return;
            _litres += litres;
            Radius = RadiusFor(_litres);
            transform.localScale = new Vector3(Radius, 1f, Radius);
            WetPatches.SetRadius(_patch, Radius);
        }

        void OnDestroy() => WetPatches.SetRadius(_patch, 0f);

        /// <summary>One unit disc, facing up, shared by every puddle.</summary>
        static Mesh Disc()
        {
            if (s_disc != null) return s_disc;
            const int Segments = 32;
            var vertices = new Vector3[Segments + 1];
            var uv = new Vector2[Segments + 1];
            var triangles = new int[Segments * 3];
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                vertices[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                uv[i + 1] = new Vector2(0.5f + 0.5f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a));
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = 1 + (i + 1) % Segments; // counter-clockwise seen from above
                triangles[i * 3 + 2] = 1 + i;
            }
            uv[0] = new Vector2(0.5f, 0.5f);
            s_disc = new Mesh { name = "Puddle disc", vertices = vertices, uv = uv, triangles = triangles };
            s_disc.RecalculateNormals();
            s_disc.RecalculateBounds();
            return s_disc;
        }
    }
}
