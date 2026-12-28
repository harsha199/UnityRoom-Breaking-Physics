using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// How a pre-fractured item's pieces are glued together (spec §6.2): one node per piece and one bond per
    /// shared face. Read from the item's <c>&lt;item&gt;.break.json</c> by <see cref="BreakGraphJson"/>.
    /// Coordinates are in Unity axes, in metres, relative to the item's pivot.
    /// </summary>
    public sealed class BreakGraph : ScriptableObject
    {
        [System.Serializable]
        public struct Piece
        {
            [Tooltip("Mesh name in <item>_Fractured.fbx: <item>_piece_<i:000>.")]
            public string name;
            public Vector3 centroid;
            [Tooltip("Volume in m³.")]
            public float volume;
            [Tooltip("Share of the item's mass, worked out from volume × density when the file is read.")]
            public float massFraction;
            [Tooltip("Which chunk the piece belongs to. Bonds between chunks are weaker (spec §6.2).")]
            public int chunk;
            [Tooltip("Fixed to the world (a shelf's wall bracket, a TV's stand).")]
            public bool anchor;
            [Tooltip("The piece's own material, when hasMaterial is set (a glass screen in a plastic case).")]
            public RealMaterial material;
            public bool hasMaterial;

            // How it moves once it is off on its own (a body carrying just this piece). All zero: like any shard.
            [Tooltip("A round part (a gear, a wheel, a scroll): its rolling radius in metres. 0 = it doesn't roll.")]
            public float rollRadius;
            [Tooltip("Drag coefficient and frontal area (m²) once it's loose. For a sheet the area is its face.")]
            public float dragCoefficient, dragArea;
            [Tooltip("A thin sheet: the direction its face points, in the item's frame. Zero = not a sheet.")]
            public Vector3 sheetNormal;
            [Tooltip("The sheet's shorter side, as a direction and a length in metres, in the item's frame.")]
            public Vector3 sheetChord;

            public bool Rolls => rollRadius > 0f;
            public bool Flutters => dragArea > 0f && sheetNormal != Vector3.zero && sheetChord != Vector3.zero;

            /// <summary>Loose, it is a thing of its own (a gear that rolls, a page that glides), never dust or a plain shard.</summary>
            public bool MovesByItself => Rolls || Flutters;
        }

        [System.Serializable]
        public struct Bond
        {
            public int a, b;
            [Tooltip("Area of the shared face in m².")]
            public float area;
            public Vector3 centroid, normal;
            public bool betweenChunks;
        }

        [Tooltip("What the item is made of. A piece may have its own (see Piece.hasMaterial).")]
        public RealMaterial material;
        public Piece[] pieces = new Piece[0];
        public Bond[] bonds = new Bond[0];
        [Tooltip("The intact item's bounding size in metres.")]
        public Vector3 size;

        [System.NonSerialized] int[][] bondsOf;

        public float TotalVolume
        {
            get
            {
                float total = 0f;
                if (pieces != null) for (int i = 0; i < pieces.Length; i++) total += pieces[i].volume;
                return total;
            }
        }

        /// <summary>Indices into <see cref="bonds"/> of the bonds touching <paramref name="piece"/>. Built on first use.</summary>
        internal IReadOnlyList<int> BondsOf(int piece)
        {
            if (bondsOf == null) BuildAdjacency();
            return bondsOf[piece];
        }

        /// <summary>Forget the adjacency; call after changing <see cref="pieces"/> or <see cref="bonds"/>.</summary>
        internal void Invalidate()
        {
            bondsOf = null;
            mixed = -1;
            moving = -1;
        }

        [System.NonSerialized] int moving = -1;

        /// <summary>True if some piece rolls or flutters once it is loose. Found on first use.</summary>
        internal bool HasMovingParts
        {
            get
            {
                if (moving >= 0) return moving > 0;
                moving = 0;
                for (int i = 0; pieces != null && i < pieces.Length; i++) if (pieces[i].MovesByItself) moving = 1;
                return moving > 0;
            }
        }

        [System.NonSerialized] int mixed = -1;

        /// <summary>True if some piece is made of something else than the item (a glass screen, a brass foot). Found on first use.</summary>
        internal bool HasMixedMaterials
        {
            get
            {
                if (mixed >= 0) return mixed > 0;
                mixed = 0;
                for (int i = 0; pieces != null && i < pieces.Length; i++) if (pieces[i].hasMaterial) mixed = 1;
                return mixed > 0;
            }
        }

        void BuildAdjacency()
        {
            int n = pieces == null ? 0 : pieces.Length;
            var counts = new int[n];
            if (bonds != null)
                for (int i = 0; i < bonds.Length; i++)
                {
                    if ((uint)bonds[i].a < (uint)n) counts[bonds[i].a]++;
                    if ((uint)bonds[i].b < (uint)n && bonds[i].b != bonds[i].a) counts[bonds[i].b]++;
                }
            var table = new int[n][];
            for (int p = 0; p < n; p++) { table[p] = new int[counts[p]]; counts[p] = 0; }
            if (bonds != null)
                for (int i = 0; i < bonds.Length; i++)
                {
                    int a = bonds[i].a, b = bonds[i].b;
                    if ((uint)a < (uint)n) table[a][counts[a]++] = i;
                    if ((uint)b < (uint)n && b != a) table[b][counts[b]++] = i;
                }
            bondsOf = table;
        }
    }
}
