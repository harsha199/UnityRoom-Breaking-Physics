namespace RageRoom
{
    /// <summary>
    /// The separate pieces a cloth is in after cuts (spec §6.4): particles joined by live links or shared triangles.
    /// Wraps Part 1's <see cref="UnionFind"/>; arrays grow only when the cloth's capacity does.
    /// </summary>
    public sealed class ClothPieces
    {
        readonly UnionFind _sets = new UnionFind(0);
        int[] _pieceOf = new int[0], _rootPiece = new int[0], _triangles = new int[0];
        bool[] _pinned = new bool[0];

        /// <summary>How many pieces there are.</summary>
        public int Count { get; private set; }

        /// <summary>The piece a particle is in, or −1 for a particle removed from the solver.</summary>
        public int PieceOf(int particle) => particle >= 0 && particle < _pieceOf.Length ? _pieceOf[particle] : -1;

        /// <summary>True when the piece still holds at least one pin.</summary>
        public bool IsPinned(int piece) => piece >= 0 && piece < Count && _pinned[piece];

        public int TrianglesIn(int piece) => piece >= 0 && piece < Count ? _triangles[piece] : 0;

        public void Rebuild(ClothSim sim)
        {
            int n = sim.ParticleCount;
            if (_pieceOf.Length < sim.ParticleCapacity)
            {
                _pieceOf = new int[sim.ParticleCapacity];
                _rootPiece = new int[sim.ParticleCapacity];
                _pinned = new bool[sim.ParticleCapacity];
                _triangles = new int[sim.ParticleCapacity];
            }
            _sets.Reset(n);
            for (int l = 0; l < sim.LinkCount; l++)
            {
                ClothLink k = sim.Links[l];
                if (k.alive) _sets.Union(k.a, k.b);
            }
            for (int t = 0; t < sim.TriangleCount * 3; t += 3)
            {
                _sets.Union(sim.Triangles[t], sim.Triangles[t + 1]);
                _sets.Union(sim.Triangles[t], sim.Triangles[t + 2]);
            }
            for (int i = 0; i < n; i++) _rootPiece[i] = -1;
            Count = 0;
            for (int i = 0; i < n; i++)
            {
                if (sim.IsRemoved(i)) { _pieceOf[i] = -1; continue; }
                int r = _sets.Find(i);
                if (_rootPiece[r] < 0) { _rootPiece[r] = Count; _pinned[Count] = false; _triangles[Count] = 0; Count++; }
                int piece = _rootPiece[r];
                _pieceOf[i] = piece;
                if (sim.IsPinned(i)) _pinned[piece] = true;
            }
            for (int t = 0; t < sim.TriangleCount * 3; t += 3)
            {
                int piece = _pieceOf[sim.Triangles[t]];
                if (piece >= 0) _triangles[piece]++;
            }
        }
    }
}
