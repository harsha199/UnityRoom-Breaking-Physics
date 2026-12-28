using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace RageRoom
{
    /// <summary>
    /// One vertex of a log, a chip or the litter (32 bytes). 'wood' says which bit of the tree this is: where it grew in the
    /// log (xyz, metres) and how far under the bark (w). The shader takes bark, grain and growth rings from it, so a chip
    /// shows the same wood as the hole it left.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WoodVertex
    {
        public Vector3 position;
        public uint normal;   // four signed bytes: x, y, z, and the end byte: 1 on a sawn end, less a little for an old log's look
        public Vector4 wood;

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        };

        /// <summary>The kit always writes valid indices and sets the bounds itself, so Unity needn't check or measure.</summary>
        public const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>The looks the material holds: 0 an ordinary log, then the old ones.</summary>
        public const int Looks = 3;
        /// <summary>How much of the end byte each look takes (the shader undoes it).</summary>
        const int LookStep = 24;

        public static uint Pack(Vector3 n, bool sawnEnd, int look = 0)
        {
            float length = Mathf.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z), k = length > 1e-12f ? 127f / length : 0f;
            return Byte(n.x * k) | Byte(n.y * k) << 8 | Byte(n.z * k) << 16 | (uint)(byte)(sbyte)((sawnEnd ? 127 : 0) - LookStep * look) << 24;
        }

        public static Vector3 Unpack(uint n) => new Vector3((sbyte)(n & 255) / 127f, (sbyte)(n >> 8 & 255) / 127f, (sbyte)(n >> 16 & 255) / 127f);
        public static bool IsSawnEnd(uint n) => (sbyte)(n >> 24) > 0;
        public static int LookOf(uint n) => ((IsSawnEnd(n) ? 127 : 0) - (sbyte)(n >> 24)) / LookStep;

        static uint Byte(float v) => (uint)(byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(v), -127, 127);
    }
}
