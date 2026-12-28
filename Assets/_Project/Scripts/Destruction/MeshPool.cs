using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>Meshes for cut halves, reused instead of made fresh for every cut.</summary>
    public static class MeshPool
    {
        static readonly Stack<Mesh> s_free = new Stack<Mesh>();

        public static Mesh Get() => s_free.Count > 0 ? s_free.Pop() : new Mesh { name = "Cut Piece" };

        public static void Return(Mesh m)
        {
            if (ReferenceEquals(m, null) || m == null) return;
            m.Clear();
            s_free.Push(m);
        }
    }
}
