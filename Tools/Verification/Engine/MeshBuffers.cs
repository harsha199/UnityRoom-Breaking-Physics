// Stand-in for Unity's advanced Mesh API (SetVertexBufferParams / SetVertexBufferData and friends): meshes written straight
// into their vertex and index buffers, part by part. It keeps the raw bytes and enforces the rules Unity enforces: attribute
// sizes are multiples of 4 bytes, the data's stride is the layout's, ranges fit, 16-bit indices reach 65,535 vertices, and
// nothing recalculates the bounds for you. Writing allocates nothing (as in Unity); reading decodes.
#pragma warning disable CS1591
using System;
using System.Runtime.InteropServices;

namespace UnityEngine.Rendering
{
    public enum IndexFormat { UInt16 = 0, UInt32 = 1 }
    public enum VertexAttribute { Position = 0, Normal = 1, Tangent = 2, Color = 3, TexCoord0 = 4, TexCoord1 = 5, TexCoord2 = 6, TexCoord3 = 7 }
    public enum VertexAttributeFormat { Float32 = 0, Float16 = 1, UNorm8 = 2, SNorm8 = 3, UNorm16 = 4, SNorm16 = 5, UInt8 = 6, SInt8 = 7, UInt16 = 8, SInt16 = 9, UInt32 = 10, SInt32 = 11 }
    [Flags] public enum MeshUpdateFlags { Default = 0, DontValidateIndices = 1, DontResetBoneBounds = 2, DontNotifyMeshUsers = 4, DontRecalculateBounds = 8 }

    public struct VertexAttributeDescriptor
    {
        public VertexAttribute attribute { get; set; }
        public VertexAttributeFormat format { get; set; }
        public int dimension { get; set; }
        public int stream { get; set; }
        public VertexAttributeDescriptor(VertexAttribute attribute = VertexAttribute.Position, VertexAttributeFormat format = VertexAttributeFormat.Float32, int dimension = 3, int stream = 0)
        {
            this.attribute = attribute; this.format = format; this.dimension = dimension; this.stream = stream;
        }
        internal int Bytes
        {
            get
            {
                int each = format == VertexAttributeFormat.Float32 || format == VertexAttributeFormat.UInt32 || format == VertexAttributeFormat.SInt32 ? 4
                    : format == VertexAttributeFormat.UNorm8 || format == VertexAttributeFormat.SNorm8 || format == VertexAttributeFormat.UInt8 || format == VertexAttributeFormat.SInt8 ? 1 : 2;
                return each * dimension;
            }
        }
    }

    public struct SubMeshDescriptor
    {
        public SubMeshDescriptor(int indexStart, int indexCount, MeshTopology topology = MeshTopology.Triangles)
        {
            this.indexStart = indexStart; this.indexCount = indexCount; this.topology = topology;
            bounds = default; baseVertex = 0; firstVertex = 0; vertexCount = 0;
        }
        public Bounds bounds { get; set; }
        public MeshTopology topology { get; set; }
        public int indexStart { get; set; }
        public int indexCount { get; set; }
        public int baseVertex { get; set; }
        public int firstVertex { get; set; }
        public int vertexCount { get; set; }
    }
}

namespace UnityEngine
{
    using UnityEngine.Rendering;

    public enum MeshTopology { Triangles = 0, Quads = 2, Lines = 3, LineStrip = 4, Points = 5 }

    public partial class Mesh
    {
        byte[] _bytes;
        ushort[] _index16;
        VertexAttributeDescriptor[] _layout;
        int _stride, _bufferCount;
        SubMeshDescriptor _part;
        bool _stale;

        public IndexFormat indexFormat { get; set; }

        /// <summary>Test hook: vertices sent to the graphics card since the last reset (a hit must only send what changed).</summary>
        public int UploadedVertices { get; set; }

        void DropBuffers() { _bytes = null; _index16 = null; _stale = false; }

        public void SetVertexBufferParams(int vertexCount, params VertexAttributeDescriptor[] attributes)
        {
            int stride = 0;
            foreach (VertexAttributeDescriptor a in attributes)
            {
                if (a.Bytes % 4 != 0) throw new ArgumentException($"{a.attribute}: vertex attributes must be a multiple of 4 bytes, this one is {a.Bytes}.");
                stride += a.Bytes;
            }
            _layout = (VertexAttributeDescriptor[])attributes.Clone();
            _stride = stride;
            _bufferCount = vertexCount;
            _bytes = new byte[stride * vertexCount];
            _stale = true;
        }

        public void SetVertexBufferData<T>(T[] data, int dataStart, int meshBufferStart, int count, int stream = 0, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct
        {
            if (_bytes == null) throw new InvalidOperationException("SetVertexBufferParams first.");
            if (Marshal.SizeOf<T>() != _stride) throw new ArgumentException($"the vertex struct is {Marshal.SizeOf<T>()} bytes, the layout {_stride}.");
            if (count < 0 || dataStart < 0 || dataStart + count > data.Length || meshBufferStart < 0 || meshBufferStart + count > _bufferCount)
                throw new ArgumentOutOfRangeException(nameof(count), $"{count} vertices at {meshBufferStart} do not fit {_bufferCount}.");
            MemoryMarshal.AsBytes(new Span<T>(data, dataStart, count)).CopyTo(new Span<byte>(_bytes, meshBufferStart * _stride, count * _stride));
            UploadedVertices += count;
            _stale = true;
        }

        public void SetIndexBufferParams(int indexCount, IndexFormat format)
        {
            if (format != IndexFormat.UInt16) throw new NotSupportedException("the stand-in keeps 16-bit index buffers.");
            indexFormat = format;
            _index16 = new ushort[indexCount];
            _stale = true;
        }

        public void SetIndexBufferData<T>(T[] data, int dataStart, int meshBufferStart, int count, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct
        {
            if (_index16 == null) throw new InvalidOperationException("SetIndexBufferParams first.");
            if (count < 0 || dataStart + count > data.Length || meshBufferStart + count > _index16.Length)
                throw new ArgumentOutOfRangeException(nameof(count), $"{count} indices at {meshBufferStart} do not fit {_index16.Length}.");
            Span<ushort> from = MemoryMarshal.Cast<T, ushort>(new Span<T>(data, dataStart, count));
            for (int i = 0; i < from.Length; i++)
                if (from[i] >= _bufferCount) throw new ArgumentException($"index {from[i]} is out of bounds ({_bufferCount} vertices)."); // Unity crashes or draws rubbish when told not to check
            from.CopyTo(new Span<ushort>(_index16, meshBufferStart, count));
            _stale = true;
        }

        public void SetSubMesh(int index, SubMeshDescriptor desc, MeshUpdateFlags flags = MeshUpdateFlags.Default)
        {
            if (index != 0) throw new NotSupportedException("the stand-in keeps one submesh for buffer-written meshes.");
            if (_index16 == null || desc.indexStart < 0 || desc.indexStart + desc.indexCount > _index16.Length)
                throw new ArgumentOutOfRangeException(nameof(desc), "the submesh reaches past the index buffer.");
            _part = desc;
            _stale = true;
        }

        /// <summary>The first stream's raw vertices (tests and the look-dev dump).</summary>
        public T[] ReadVertices<T>() where T : struct => MemoryMarshal.Cast<byte, T>(new Span<byte>(_bytes)).ToArray();

        void Decode()
        {
            if (_bytes == null || !_stale) return;
            _stale = false;
            _vertices = new Vector3[_bufferCount];
            _normals = new Vector3[_bufferCount];
            for (int i = 0; i < _bufferCount; i++)
            {
                int at = i * _stride;
                foreach (VertexAttributeDescriptor a in _layout)
                {
                    if (a.attribute == VertexAttribute.Position)
                        _vertices[i] = new Vector3(BitConverter.ToSingle(_bytes, at), BitConverter.ToSingle(_bytes, at + 4), BitConverter.ToSingle(_bytes, at + 8));
                    else if (a.attribute == VertexAttribute.Normal && a.format == VertexAttributeFormat.SNorm8)
                        _normals[i] = new Vector3((sbyte)_bytes[at] / 127f, (sbyte)_bytes[at + 1] / 127f, (sbyte)_bytes[at + 2] / 127f);
                    at += a.Bytes;
                }
            }
            var t = new int[_index16 == null ? 0 : _part.indexCount];
            for (int i = 0; i < t.Length; i++) t[i] = _index16[_part.indexStart + i];
            _sub.Clear();
            _sub.Add(t);
            Concat();
        }
    }
}
