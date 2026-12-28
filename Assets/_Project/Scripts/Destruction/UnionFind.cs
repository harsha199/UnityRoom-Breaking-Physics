namespace RageRoom
{
    /// <summary>Disjoint sets over 0..n-1 with path halving and union by size. Allocates only when it grows.</summary>
    public sealed class UnionFind
    {
        int[] parent = new int[0];
        int[] size = new int[0];
        int count;

        public UnionFind(int n) { Reset(n); }

        /// <summary>Number of elements.</summary>
        public int Count => count;

        /// <summary>Every element in its own set again (and room for <paramref name="n"/>).</summary>
        public void Reset(int n)
        {
            if (n < 0) n = 0;
            if (parent.Length < n) { parent = new int[n]; size = new int[n]; }
            count = n;
            for (int i = 0; i < n; i++) { parent[i] = i; size[i] = 1; }
        }

        public int Find(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        /// <summary>Joins the sets of a and b; true when they were separate.</summary>
        public bool Union(int a, int b)
        {
            int ra = Find(a), rb = Find(b);
            if (ra == rb) return false;
            if (size[ra] < size[rb]) { int t = ra; ra = rb; rb = t; }
            parent[rb] = ra;
            size[ra] += size[rb];
            return true;
        }
    }
}
