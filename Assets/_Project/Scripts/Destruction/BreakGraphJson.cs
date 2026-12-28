using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Reads and checks <c>&lt;item&gt;.break.json</c> (version 1, written by the Blender fracture step).
    /// Broken input gives an error message, never an exception.
    /// </summary>
    public static class BreakGraphJson
    {
        public const int Version = 1;
        const float FractionTolerance = 0.02f;

#pragma warning disable 0649 // filled by JsonUtility
        [System.Serializable]
        internal sealed class FileDto
        {
            public int version;
            public string name = "";
            public string material = "";
            public Vector3 size;
            public PieceDto[] pieces = new PieceDto[0];
            public BondDto[] bonds = new BondDto[0];
        }

        [System.Serializable]
        internal sealed class PieceDto
        {
            public string name = "";
            public Vector3 centroid;
            public float volume;
            public int chunk;
            public bool anchor;
            public string material = "";
            // Optional: how it moves once it is loose.
            public float rollRadius, dragCd, dragArea;
            public Vector3 sheetNormal, sheetChord;
        }

        [System.Serializable]
        internal sealed class BondDto
        {
            public int a, b;
            public float area;
            public Vector3 centroid, normal;
            public bool between;
        }
#pragma warning restore 0649

        /// <summary>Fill <paramref name="into"/> from <paramref name="json"/>. On failure <paramref name="into"/> is left unchanged.</summary>
        public static bool TryRead(string json, BreakGraph into, out string error)
        {
            error = null;
            if (ReferenceEquals(into, null)) { error = "no BreakGraph to read into"; return false; }
            if (string.IsNullOrEmpty(json)) { error = "the file is empty"; return false; }

            FileDto file;
            try { file = JsonUtility.FromJson<FileDto>(json); }
            catch (System.Exception e) { error = "not valid JSON: " + e.Message; return false; }
            if (file == null) { error = "the file is empty"; return false; }
            if (file.version != Version) { error = "unsupported break.json version " + file.version + " (this build reads version " + Version + ")"; return false; }
            if (!TryParseMaterial(file.material, out RealMaterial itemMaterial)) { error = "unknown item material \"" + file.material + "\""; return false; }

            int n = file.pieces == null ? 0 : file.pieces.Length;
            var pieces = new BreakGraph.Piece[n];
            float totalMass = 0f;
            for (int i = 0; i < n; i++)
            {
                PieceDto p = file.pieces[i];
                if (p == null) { error = "piece " + i + ": missing"; return false; }
                bool has = !string.IsNullOrEmpty(p.material);
                RealMaterial m = itemMaterial;
                if (has && !TryParseMaterial(p.material, out m)) { error = "piece " + i + ": unknown material \"" + p.material + "\""; return false; }
                pieces[i] = new BreakGraph.Piece
                {
                    name = p.name ?? "",
                    centroid = p.centroid,
                    volume = p.volume,
                    chunk = p.chunk,
                    anchor = p.anchor,
                    material = has ? m : itemMaterial,
                    hasMaterial = has,
                    rollRadius = p.rollRadius,
                    dragCoefficient = p.dragCd,
                    dragArea = p.dragArea,
                    sheetNormal = p.sheetNormal,
                    sheetChord = p.sheetChord,
                };
                error = MotionProblem(pieces[i]);
                if (error != null) { error = "piece " + i + ": " + error; return false; }
                float mass = p.volume * MaterialTable.Density(m);
                pieces[i].massFraction = mass;
                if (mass > 0f) totalMass += mass;
            }
            for (int i = 0; i < n; i++) pieces[i].massFraction = totalMass > 0f ? pieces[i].massFraction / totalMass : 0f;

            int nb = file.bonds == null ? 0 : file.bonds.Length;
            var bonds = new BreakGraph.Bond[nb];
            for (int i = 0; i < nb; i++)
            {
                BondDto b = file.bonds[i];
                if (b == null) { error = "bond " + i + ": missing"; return false; }
                bonds[i] = new BreakGraph.Bond { a = b.a, b = b.b, area = b.area, centroid = b.centroid, normal = b.normal, betweenChunks = b.between };
            }

            var check = ScriptableObject.CreateInstance<BreakGraph>();
            check.pieces = pieces;
            check.bonds = bonds;
            check.size = file.size;
            error = Validate(check);
            if (error != null) return false;

            into.material = itemMaterial;
            into.pieces = pieces;
            into.bonds = bonds;
            into.size = file.size;
            into.Invalidate();
            return true;
        }

        /// <summary>Null when the graph is usable; otherwise what's wrong with it.</summary>
        public static string Validate(BreakGraph g)
        {
            if (ReferenceEquals(g, null)) return "no graph";
            int n = g.pieces == null ? 0 : g.pieces.Length;
            if (n == 0) return "no pieces";
            float fractions = 0f;
            for (int i = 0; i < n; i++)
            {
                if (!(g.pieces[i].volume > 0f)) return "piece " + i + ": volume must be above 0";
                fractions += g.pieces[i].massFraction;
            }
            if (Mathf.Abs(fractions - 1f) > FractionTolerance) return "mass fractions add up to " + fractions + ", not 1";

            int nb = g.bonds == null ? 0 : g.bonds.Length;
            var seen = new HashSet<long>();
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int groups = n;
            for (int i = 0; i < nb; i++)
            {
                BreakGraph.Bond b = g.bonds[i];
                if ((uint)b.a >= (uint)n) return "bond " + i + ": piece " + b.a + " out of range (" + n + " pieces)";
                if ((uint)b.b >= (uint)n) return "bond " + i + ": piece " + b.b + " out of range (" + n + " pieces)";
                if (b.a == b.b) return "bond " + i + ": joins piece " + b.a + " to itself";
                if (!(b.area > 0f)) return "bond " + i + ": area must be above 0";
                int lo = Mathf.Min(b.a, b.b), hi = Mathf.Max(b.a, b.b);
                if (!seen.Add(((long)lo << 32) | (uint)hi)) return "bond " + i + ": pieces " + lo + " and " + hi + " are already bonded";
                int ra = Root(parent, lo), rb = Root(parent, hi);
                if (ra != rb) { parent[ra] = rb; groups--; }
            }
            if (groups != 1) return "pieces are not connected: they fall into " + groups + " separate groups";
            return null;
        }

        /// <summary>What's wrong with how a piece is said to move, or null.</summary>
        static string MotionProblem(in BreakGraph.Piece p)
        {
            if (!(p.rollRadius >= 0f) || !(p.dragCoefficient >= 0f) || !(p.dragArea >= 0f)) return "rolling and drag values must not be negative";
            bool normal = p.sheetNormal != Vector3.zero, chord = p.sheetChord != Vector3.zero;
            if (!normal && !chord) return null;
            if (!normal || !chord || !(p.dragArea > 0f)) return "a sheet needs its normal, its chord and its face area (dragArea)";
            if (Mathf.Abs(Vector3.Dot(p.sheetNormal.normalized, p.sheetChord.normalized)) > 0.05f) return "a sheet's chord must lie in its face";
            return null;
        }

        static int Root(int[] parent, int i)
        {
            while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
            return i;
        }

        static bool TryParseMaterial(string name, out RealMaterial m)
        {
            m = default;
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < name.Length; i++) if (!char.IsLetter(name[i])) return false; // no numbers: "3" is not a material
            return System.Enum.TryParse(name, false, out m) && System.Enum.IsDefined(typeof(RealMaterial), m);
        }
    }
}
