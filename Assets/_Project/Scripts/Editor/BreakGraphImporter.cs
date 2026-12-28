using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Makes the glue graphs (spec §6.2) that the builders store beside each fractured prefab: from a Blender
    /// <c>&lt;item&gt;.break.json</c> when there is one, otherwise from the pieces' boxes (which pieces touch, and over how much).
    /// </summary>
    public static class BreakGraphImporter
    {
        /// <summary>Pieces whose boxes come within this distance (2 mm) of each other are glued.</summary>
        public const float TouchDistance = 0.002f;

        /// <summary>
        /// Reads a <c>.break.json</c> into the graph asset at <paramref name="assetPath"/> (created if missing, updated in place
        /// if not). Returns null, with the reason in <paramref name="error"/>, if the file is missing or invalid; nothing is
        /// saved then.
        /// </summary>
        internal static BreakGraph EnsureGraph(string jsonPath, string assetPath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(jsonPath) || !File.Exists(jsonPath))
            {
                error = $"'{jsonPath}' was not found";
                return null;
            }
            string json;
            try { json = File.ReadAllText(jsonPath); }
            catch (IOException e)
            {
                error = $"'{jsonPath}' could not be read: {e.Message}";
                return null;
            }

            return EnsureGraphFromText(json, Path.GetFileName(jsonPath), assetPath, out error);
        }

        /// <summary>
        /// <see cref="EnsureGraph"/> for JSON already read (from the TextAsset Unity imports a <c>.break.json</c> as).
        /// <paramref name="fileName"/> names the file in the error message.
        /// </summary>
        internal static BreakGraph EnsureGraphFromText(string json, string fileName, string assetPath, out string error)
        {
            error = null;
            BreakGraph existing = AssetDatabase.LoadAssetAtPath<BreakGraph>(assetPath);
            BreakGraph graph = existing != null ? existing : ScriptableObject.CreateInstance<BreakGraph>();
            if (!BreakGraphJson.TryRead(json, graph, out string problem))
            {
                error = $"'{fileName}': {problem}";
                if (existing == null) Object.DestroyImmediate(graph);
                return null;
            }
            graph.name = Path.GetFileNameWithoutExtension(assetPath);
            if (existing == null) AssetDatabase.CreateAsset(graph, assetPath);
            else EditorUtility.SetDirty(graph);
            return graph;
        }

        /// <summary>
        /// A graph from the pieces' boxes (local to the item, metres): two pieces are bonded when their boxes touch within
        /// <see cref="TouchDistance"/>, over the area of the face they share. Mass shares follow the volumes. Pieces left in
        /// separate groups (boxes that only meet at an edge, say) are joined to their nearest neighbour so the graph holds
        /// together. <paramref name="chunks"/> may be null (one chunk). Pairs are compared all against all: fine for the few
        /// hundred pieces an item has; a much larger piece count would want a spatial grid here.
        /// </summary>
        internal static BreakGraph FromBoxes(IReadOnlyList<Bounds> boxes, IReadOnlyList<float> volumes, IReadOnlyList<int> chunks,
            RealMaterial material, Vector3 size, string pieceNamePrefix)
        {
            int n = boxes.Count;
            float total = 0f;
            for (int i = 0; i < n; i++) total += Mathf.Max(0f, volumes[i]);
            var pieces = new BreakGraph.Piece[n];
            for (int i = 0; i < n; i++)
            {
                pieces[i] = new BreakGraph.Piece
                {
                    name = pieceNamePrefix + i.ToString("000"),
                    centroid = boxes[i].center,
                    volume = Mathf.Max(volumes[i], 1e-9f),
                    massFraction = total > 0f ? Mathf.Max(0f, volumes[i]) / total : 1f / n,
                    chunk = chunks != null ? chunks[i] : 0,
                    material = material,
                };
            }

            var bonds = new List<BreakGraph.Bond>();
            var uf = new UnionFind(n);
            for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
            {
                if (!Touch(boxes[a], boxes[b], out float area, out Vector3 centre, out Vector3 normal)) continue;
                bonds.Add(MakeBond(pieces, a, b, area, centre, normal));
                uf.Union(a, b);
            }

            // Join any separate groups to the main one through their closest pair of pieces.
            while (uf.Count > 1)
            {
                int root = uf.Find(0), bestA = -1, bestB = -1;
                float best = float.PositiveInfinity;
                for (int a = 0; a < n; a++)
                {
                    if (uf.Find(a) != root) continue;
                    for (int b = 0; b < n; b++)
                    {
                        if (uf.Find(b) == root) continue;
                        float d = SqrGap(boxes[a], boxes[b]);
                        if (d < best) { best = d; bestA = a; bestB = b; }
                    }
                }
                if (bestA < 0) break;
                float face = Mathf.Pow(Mathf.Min(pieces[bestA].volume, pieces[bestB].volume), 2f / 3f) * 0.25f;
                Vector3 c = (boxes[bestA].center + boxes[bestB].center) * 0.5f;
                Vector3 dir = boxes[bestB].center - boxes[bestA].center;
                bonds.Add(MakeBond(pieces, bestA, bestB, face, c, dir.sqrMagnitude > 1e-12f ? dir.normalized : Vector3.up));
                uf.Union(bestA, bestB);
            }

            var graph = ScriptableObject.CreateInstance<BreakGraph>();
            graph.material = material;
            graph.pieces = pieces;
            graph.bonds = bonds.ToArray();
            graph.size = size;
            return graph;
        }

        /// <summary>Saves a built graph as an asset (replacing one at the same path). Returns the saved graph.</summary>
        internal static BreakGraph Save(BreakGraph graph, string assetPath)
        {
            graph.name = Path.GetFileNameWithoutExtension(assetPath);
            BreakGraph existing = AssetDatabase.LoadAssetAtPath<BreakGraph>(assetPath);
            if (existing != null)
            {
                existing.material = graph.material;
                existing.pieces = graph.pieces;
                existing.bonds = graph.bonds;
                existing.size = graph.size;
                existing.Invalidate();
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(graph);
                return existing;
            }
            AssetDatabase.CreateAsset(graph, assetPath);
            return graph;
        }

        static BreakGraph.Bond MakeBond(BreakGraph.Piece[] pieces, int a, int b, float area, Vector3 centre, Vector3 normal) => new BreakGraph.Bond
        {
            a = a,
            b = b,
            area = Mathf.Max(area, 1e-8f),
            centroid = centre,
            normal = normal,
            betweenChunks = pieces[a].chunk != pieces[b].chunk,
        };

        /// <summary>
        /// Do two boxes touch (within <see cref="TouchDistance"/>) across a face? The contact axis is the one they overlap least
        /// along; the shared face is their overlap across the other two axes.
        /// </summary>
        static bool Touch(Bounds a, Bounds b, out float area, out Vector3 centre, out Vector3 normal)
        {
            area = 0f;
            centre = default;
            normal = default;
            Vector3 lo = Vector3.Max(a.min, b.min), hi = Vector3.Min(a.max, b.max);
            Vector3 overlap = hi - lo;
            if (overlap.x < -TouchDistance || overlap.y < -TouchDistance || overlap.z < -TouchDistance) return false;
            int axis = overlap.x <= overlap.y && overlap.x <= overlap.z ? 0 : overlap.y <= overlap.z ? 1 : 2;
            float u = Mathf.Max(0f, overlap[(axis + 1) % 3]), v = Mathf.Max(0f, overlap[(axis + 2) % 3]);
            area = u * v;
            // Boxes that meet only along an edge or at a corner share no face. The smaller piece's face sets the scale.
            Vector3 sa = a.size, sb = b.size;
            float faceA = sa[(axis + 1) % 3] * sa[(axis + 2) % 3], faceB = sb[(axis + 1) % 3] * sb[(axis + 2) % 3];
            if (area <= 0.01f * Mathf.Min(faceA, faceB)) return false;
            centre = (lo + hi) * 0.5f;
            Vector3 n = Vector3.zero;
            n[axis] = b.center[axis] >= a.center[axis] ? 1f : -1f;
            normal = n;
            return true;
        }

        static float SqrGap(Bounds a, Bounds b)
        {
            Vector3 gap = Vector3.Max(Vector3.zero, Vector3.Max(a.min - b.max, b.min - a.max));
            return gap.sqrMagnitude + 1e-6f * (a.center - b.center).sqrMagnitude; // ties go to the nearer centres
        }
    }
}
