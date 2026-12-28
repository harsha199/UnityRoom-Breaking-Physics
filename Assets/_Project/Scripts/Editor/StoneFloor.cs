using System.Collections.Generic;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Stone patches laid among the Wooden Room's floorboards: forty per cent of the floor, ten stones (cells 0 to 9 of
    /// the 4 x 4 atlas made by Tools/ContentGen/floor/make_floor_atlas.py --stone). The patches are one flat mesh just
    /// above the boards, with one material, so they cost one draw call. Looks only: you still walk on the boards.
    /// </summary>
    public static class StoneFloor
    {
        public const int Stones = 10;
        const float Coverage = 0.4f, PatchSize = 1.4f, Lift = 0.004f, Gutter = 16f / 2048f;

        public struct Patch { public Rect rect; public int stone; }

        /// <summary>
        /// Patches on a room of <paramref name="width"/> x <paramref name="length"/> metres. The floor is cut into rows of
        /// uneven depth and each row into lengths of uneven width; random lengths become stone until forty per cent is
        /// covered. Lengths wider than one repeat are split, so the stone is never stretched.
        /// </summary>
        public static List<Patch> Layout(float width, float length, int seed)
        {
            var random = new System.Random(seed);
            System.Func<float, float, float> between = (a, b) => a + (b - a) * (float)random.NextDouble();
            var lengths = new List<Rect>(); // in random order as they are added
            for (float z = 0f; z < length - 0.01f;)
            {
                float depth = Mathf.Min(between(0.8f, PatchSize), length - z);
                for (float x = -between(0f, 1.2f); x < width;)
                {
                    float run = between(0.6f, 2.4f), from = Mathf.Max(0f, x), to = Mathf.Min(width, x + run);
                    if (to - from > 0.3f) lengths.Insert(random.Next(lengths.Count + 1), new Rect(from, z, to - from, depth));
                    x += run;
                }
                z += depth;
            }

            var patches = new List<Patch>();
            var bag = new List<int>();
            float left = width * length * Coverage;
            foreach (Rect slot in lengths)
            {
                if (left < 0.05f) break;
                Rect r = slot;
                r.width = Mathf.Min(r.width, left / r.height);
                left -= r.width * r.height;
                if (bag.Count == 0)
                    for (int s = 0; s < Stones; s++) bag.Insert(random.Next(bag.Count + 1), s);
                int pick = Mathf.Max(0, bag.FindIndex(s => !patches.Exists(p => p.stone == s && Near(p.rect, r))));
                int stone = bag[pick];
                bag.RemoveAt(pick);
                int parts = Mathf.CeilToInt(r.width / PatchSize - 0.001f);
                for (int i = 0; i < parts; i++)
                    patches.Add(new Patch { rect = new Rect(r.x + i * r.width / parts, r.y, r.width / parts, r.height), stone = stone });
            }
            return patches;
        }

        static bool Near(Rect a, Rect b) =>
            a.xMin < b.xMax + 0.05f && b.xMin < a.xMax + 0.05f && a.yMin < b.yMax + 0.05f && b.yMin < a.yMax + 0.05f;

        /// <summary>One mesh of all the patches, from the floor's low corner. The second UV set is for the lightmap.</summary>
        public static Mesh Build(List<Patch> patches, Vector3 corner, float width, float length)
        {
            int n = patches.Count;
            var v = new Vector3[n * 4]; var normals = new Vector3[n * 4]; var tangents = new Vector4[n * 4];
            var uv = new Vector2[n * 4]; var light = new Vector2[n * 4]; var tris = new int[n * 6];
            float content = 0.25f - 2f * Gutter;
            for (int p = 0; p < n; p++)
            {
                Rect r = patches[p].rect;
                var cell = new Vector2(patches[p].stone % 4 * 0.25f + Gutter, 0.75f - patches[p].stone / 4 * 0.25f + Gutter);
                for (int c = 0; c < 4; c++)
                {
                    int i = p * 4 + c;
                    float x = c == 1 || c == 2 ? 1f : 0f, z = c >= 2 ? 1f : 0f;
                    v[i] = corner + new Vector3(r.xMin + x * r.width, Lift, r.yMin + z * r.height);
                    normals[i] = Vector3.up;
                    tangents[i] = new Vector4(1f, 0f, 0f, -1f);
                    uv[i] = cell + new Vector2(x * r.width, z * r.height) / PatchSize * content; // same scale on every patch
                    light[i] = new Vector2((r.xMin + x * r.width) / width, (r.yMin + z * r.height) / length);
                }
                int t = p * 6, o = p * 4;
                tris[t] = o; tris[t + 1] = o + 2; tris[t + 2] = o + 1;
                tris[t + 3] = o; tris[t + 4] = o + 3; tris[t + 5] = o + 2;
            }
            var mesh = new Mesh { name = "Stone patches" };
            mesh.vertices = v; mesh.normals = normals; mesh.tangents = tangents; mesh.uv = uv; mesh.uv2 = light;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
