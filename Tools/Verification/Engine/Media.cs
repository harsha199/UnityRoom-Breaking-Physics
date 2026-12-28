// Stand-ins for rendering, audio, particles and IMGUI. These record what the kit asks for (so tests can count
// sounds and effects) but draw and play nothing. Not shipped with the kit.
#pragma warning disable CS1591, CS0649
using System;
using System.Collections.Generic;
using FakeUnity;

namespace FakeUnity
{
    /// <summary>What the kit asked the audio and particle systems to do. Test scaffolding.</summary>
    public static class FakeMedia
    {
        public struct Played { public UnityEngine.AudioClip clip; public UnityEngine.Vector3 position; public float volume, pitch, time; }
        public static readonly List<Played> Sounds = new List<Played>();
        public static readonly List<UnityEngine.ParticleSystem> EffectsPlayed = new List<UnityEngine.ParticleSystem>();
        /// <summary>What AudioSettings.Reset or a new output does in Unity: every sound stops, then the game is told.</summary>
        public static void RestartAudio(bool deviceChanged, int sampleRate = 0)
        {
            if (sampleRate > 0) UnityEngine.AudioSettings.outputSampleRate = sampleRate;
            foreach (UnityEngine.AudioSource s in Sim.FindAll<UnityEngine.AudioSource>()) s.Stop();
            UnityEngine.AudioSettings.Tell(deviceChanged);
        }
        public static UnityEngine.AudioClip Clip(string name, float seconds) => new UnityEngine.AudioClip { name = name, m_Length = seconds };
        static FakeMedia() { Sim.OnReset(() => { UnityEngine.AudioSettings.ResetAll(); Sounds.Clear(); EffectsPlayed.Clear(); UnityEngine.ParticleSystem.s_playing.Clear(); }); }
        internal static void Touch() { }
    }
}

namespace UnityEngine
{
    public partial class Mesh : Object
    {
        Color[] _colors = new Color[0];
        public Color[] colors { get => (Color[])_colors.Clone(); set => _colors = (Color[])value.Clone(); }
        Vector3[] _vertices = new Vector3[0];
        int[] _triangles = new int[0];
        public Vector3[] vertices { get { Decode(); return (Vector3[])_vertices.Clone(); } set { DropBuffers(); _vertices = (Vector3[])value.Clone(); RecalculateBounds(); } }
        public int[] triangles { get { Decode(); return (int[])_triangles.Clone(); } set { _sub.Clear(); _sub.Add((int[])value.Clone()); Concat(); } }

        // Submeshes: _triangles is always every submesh's triangles in order (what Mesh.triangles returns in Unity).
        readonly System.Collections.Generic.List<int[]> _sub = new System.Collections.Generic.List<int[]> { new int[0] };
        void Concat()
        {
            int n = 0;
            foreach (int[] t in _sub) n += t.Length;
            var all = new int[n];
            int at = 0;
            foreach (int[] t in _sub) { Array.Copy(t, 0, all, at, t.Length); at += t.Length; }
            _triangles = all;
        }
        public int subMeshCount
        {
            get => _sub.Count;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                while (_sub.Count > value) _sub.RemoveAt(_sub.Count - 1);
                while (_sub.Count < value) _sub.Add(new int[0]);
                Concat();
            }
        }
        void CheckSubmesh(int submesh)
        {
            if (submesh < 0 || submesh >= _sub.Count) throw new IndexOutOfRangeException($"Mesh '{name}' has {_sub.Count} submeshes; there's no submesh {submesh}.");
        }
        void CheckIndices(System.Collections.Generic.IList<int> t)
        {
            if (t.Count % 3 != 0) throw new ArgumentException("Triangle index count must be a multiple of 3.");
            for (int i = 0; i < t.Count; i++)
                if (t[i] < 0 || t[i] >= _vertices.Length) throw new ArgumentException($"Mesh '{name}': index {t[i]} is out of bounds ({_vertices.Length} vertices).");
        }
        public void SetTriangles(int[] triangles, int submesh, bool calculateBounds = true) { CheckSubmesh(submesh); CheckIndices(triangles); _sub[submesh] = (int[])triangles.Clone(); Concat(); }
        public void SetTriangles(System.Collections.Generic.List<int> triangles, int submesh, bool calculateBounds = true) { CheckSubmesh(submesh); CheckIndices(triangles); _sub[submesh] = triangles.ToArray(); Concat(); }
        public int[] GetTriangles(int submesh) { Decode(); CheckSubmesh(submesh); return (int[])_sub[submesh].Clone(); }
        public void GetTriangles(System.Collections.Generic.List<int> triangles, int submesh) { CheckSubmesh(submesh); triangles.Clear(); triangles.AddRange(_sub[submesh]); }
        // Unity copies a list into the mesh's own buffer without a managed allocation: so does the stand-in when the size is unchanged.
        public void SetVertices(System.Collections.Generic.List<Vector3> inVertices)
        {
            if (_vertices.Length != inVertices.Count) { vertices = inVertices.ToArray(); return; }
            inVertices.CopyTo(_vertices);
            RecalculateBounds();
        }
        public void SetNormals(System.Collections.Generic.List<Vector3> inNormals)
        {
            if (_normals.Length != inNormals.Count) { normals = inNormals.ToArray(); return; }
            inNormals.CopyTo(_normals);
        }
        public void SetUVs(int channel, System.Collections.Generic.List<Vector2> uvs)
        {
            if (channel == 0) uv = uvs.ToArray();
            else if (channel == 1) uv2 = uvs.ToArray();
            else throw new ArgumentOutOfRangeException(nameof(channel), "The fake mesh keeps UV channels 0 and 1.");
        }
        public void GetVertices(System.Collections.Generic.List<Vector3> into) { into.Clear(); if (!Readable("vertices")) return; into.AddRange(_vertices); }
        /// <summary>Unity logs this, and hands back nothing, when a script reads a mesh whose import didn't enable Read/Write.</summary>
        bool Readable(string what)
        {
            if (isReadable) return true;
            Sim.Errors.Add($"Not allowed to access {what} on mesh '{name}' (isReadable is false; Read/Write must be enabled in import settings)");
            return false;
        }
        public void GetNormals(System.Collections.Generic.List<Vector3> into) { into.Clear(); into.AddRange(_normals); }
        public void GetUVs(int channel, System.Collections.Generic.List<Vector2> into)
        {
            into.Clear();
            if (channel == 0) into.AddRange(_uv);
            else if (channel == 1) into.AddRange(_uv2);
            else throw new ArgumentOutOfRangeException(nameof(channel), "The fake mesh keeps UV channels 0 and 1.");
        }
        /// <summary>Unity's Clear: drops vertices, attributes and triangles; one empty submesh remains.</summary>
        public void Clear(bool keepVertexLayout = true)
        {
            _vertices = new Vector3[0]; _normals = new Vector3[0]; _uv = new Vector2[0]; _uv2 = new Vector2[0]; _tangents = new Vector4[0];
            _sub.Clear(); _sub.Add(new int[0]); Concat();
            bounds = default;
        }
        public Bounds bounds { get; set; }
        public bool isReadable { get; internal set; } = true;
        /// <summary>Object.Instantiate(mesh): a copy with its own arrays, named "(Clone)" as Unity does.</summary>
        internal Mesh CopyForInstantiate()
        {
            var m = new Mesh { name = name + "(Clone)" };
            m._vertices = (Vector3[])_vertices.Clone();
            m._normals = (Vector3[])_normals.Clone();
            m._uv = (Vector2[])_uv.Clone();
            m._uv2 = (Vector2[])_uv2.Clone();
            m._tangents = (Vector4[])_tangents.Clone();
            m.isReadable = isReadable; // Instantiate of an unreadable mesh is unreadable too
            m._sub.Clear();
            foreach (int[] t in _sub) m._sub.Add((int[])t.Clone());
            m.Concat();
            m.RecalculateBounds();
            return m;
        }

        Vector2[] _uv = new Vector2[0], _uv2 = new Vector2[0];
        Vector3[] _normals = new Vector3[0];
        Vector4[] _tangents = new Vector4[0];
        public Vector2[] uv { get => (Vector2[])_uv.Clone(); set => _uv = (Vector2[])value.Clone(); }
        public Vector2[] uv2 { get => (Vector2[])_uv2.Clone(); set => _uv2 = (Vector2[])value.Clone(); }
        public Vector3[] normals { get { Decode(); return (Vector3[])_normals.Clone(); } set => _normals = (Vector3[])value.Clone(); }
        public Vector4[] tangents { get => (Vector4[])_tangents.Clone(); set => _tangents = (Vector4[])value.Clone(); }

        /// <summary>Face normals averaged per vertex (Unity also splits nothing: shared vertices get a blended normal).</summary>
        public void RecalculateNormals()
        {
            var n = new Vector3[_vertices.Length];
            for (int i = 0; i + 2 < _triangles.Length; i += 3)
            {
                int a = _triangles[i], b = _triangles[i + 1], c = _triangles[i + 2];
                Vector3 face = Vector3.Cross(_vertices[b] - _vertices[a], _vertices[c] - _vertices[a]);
                n[a] += face; n[b] += face; n[c] += face;
            }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].normalized;
            _normals = n;
        }

        /// <summary>Tangents from the UVs (needs normals and uv, as in Unity): the direction U increases in, per vertex.</summary>
        public void RecalculateTangents()
        {
            if (_normals.Length != _vertices.Length || _uv.Length != _vertices.Length)
                throw new InvalidOperationException("RecalculateTangents needs normals and UVs for every vertex.");
            var t = new Vector3[_vertices.Length];
            var w = new float[_vertices.Length];
            for (int i = 0; i + 2 < _triangles.Length; i += 3)
            {
                int a = _triangles[i], b = _triangles[i + 1], c = _triangles[i + 2];
                Vector3 e1 = _vertices[b] - _vertices[a], e2 = _vertices[c] - _vertices[a];
                Vector2 d1 = _uv[b] - _uv[a], d2 = _uv[c] - _uv[a];
                float det = d1.x * d2.y - d2.x * d1.y;
                if (Math.Abs(det) < 1e-12f) continue;
                Vector3 dir = (e1 * d2.y - e2 * d1.y) * (1f / det);
                t[a] += dir; t[b] += dir; t[c] += dir;
                Vector3 bi = (e2 * d1.x - e1 * d2.x) * (1f / det);
                w[a] += Vector3.Dot(Vector3.Cross(_normals[a], dir), bi);
                w[b] += Vector3.Dot(Vector3.Cross(_normals[b], dir), bi);
                w[c] += Vector3.Dot(Vector3.Cross(_normals[c], dir), bi);
            }
            _tangents = new Vector4[_vertices.Length];
            for (int i = 0; i < t.Length; i++)
            {
                Vector3 n = _normals[i];
                Vector3 tan = (t[i] - n * Vector3.Dot(n, t[i])).normalized;
                _tangents[i] = new Vector4(tan.x, tan.y, tan.z, w[i] < 0f ? -1f : 1f);
            }
        }

        public void MarkDynamic() { }
        public int vertexCount => _bytes != null ? _bufferCount : _vertices.Length;
        public void RecalculateBounds()
        {
            if (_vertices.Length == 0) { bounds = default; return; }
            var b = new Bounds(_vertices[0], Vector3.zero);
            for (int i = 1; i < _vertices.Length; i++) b.Encapsulate(_vertices[i]);
            bounds = b;
        }

        /// <summary>A closed box mesh (12 triangles, outward facing), like Unity's Cube primitive.</summary>
        public static Mesh Box(Vector3 size, Vector3 center, string name = "Box")
        {
            Vector3 h = size * 0.5f;
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++)
                v[i] = center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            int[] t =
            {
                0, 2, 1, 1, 2, 3,   // -z
                4, 5, 6, 5, 7, 6,   // +z
                0, 1, 4, 1, 5, 4,   // -y
                2, 6, 3, 3, 6, 7,   // +y
                0, 4, 2, 2, 4, 6,   // -x
                1, 3, 5, 3, 7, 5,   // +x
            };
            return new Mesh { name = name, vertices = v, triangles = t };
        }

        static readonly Dictionary<PrimitiveType, Mesh> s_primitives = new Dictionary<PrimitiveType, Mesh>();
        internal static Mesh Primitive(PrimitiveType type)
        {
            if (!s_primitives.TryGetValue(type, out Mesh mesh))
            {
                Vector3 size = type == PrimitiveType.Capsule || type == PrimitiveType.Cylinder ? new Vector3(1f, 2f, 1f)
                    : type == PrimitiveType.Quad ? new Vector3(1f, 1f, 0f)
                    : type == PrimitiveType.Plane ? new Vector3(10f, 0f, 10f) : Vector3.one;
                mesh = Box(size, Vector3.zero, type.ToString());
                s_primitives[type] = mesh;
            }
            return mesh;
        }
    }

    public sealed class MeshFilter : Component
    {
        public Mesh sharedMesh { get; set; }
        public Mesh mesh { get => sharedMesh; set => sharedMesh = value; }
    }

    public class Renderer : Component
    {
        public bool enabled { get; set; } = true;
        Material[] _materials = new Material[0];
        public Material sharedMaterial { get => _materials.Length > 0 ? _materials[0] : null; set => _materials = value != null ? new[] { value } : new Material[0]; }
        public Material[] sharedMaterials { get => (Material[])_materials.Clone(); set => _materials = value != null ? (Material[])value.Clone() : new Material[0]; }
        public Rendering.ShadowCastingMode shadowCastingMode { get; set; } = Rendering.ShadowCastingMode.On;
        public Rendering.ReflectionProbeUsage reflectionProbeUsage { get; set; } = Rendering.ReflectionProbeUsage.BlendProbes;
        public bool receiveShadows { get; set; } = true;
        /// <summary>Where the room's light probes are read for it; null: the middle of its own box.</summary>
        public Transform probeAnchor { get; set; }
        public Bounds bounds
        {
            get
            {
                MeshFilter filter = GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) return new Bounds(transform.position, Vector3.zero);
                Bounds local = filter.sharedMesh.bounds;
                var b = new Bounds(transform.TransformPoint(local.center), Vector3.zero);
                Vector3 e = local.extents;
                for (int i = 0; i < 8; i++)
                    b.Encapsulate(transform.TransformPoint(local.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
                return b;
            }
        }
    }
    public class MeshRenderer : Renderer
    {
        public ReceiveGI receiveGI { get; set; } = ReceiveGI.Lightmaps;
        public float scaleInLightmap { get; set; } = 1f;
    }

    /// <summary>A skinned mesh: only what the player's body sets on it. Its bones are plain transforms.</summary>
    public class SkinnedMeshRenderer : Renderer
    {
        public Mesh sharedMesh { get; set; }
        public Transform[] bones { get; set; } = new Transform[0];
        public Transform rootBone { get; set; }
        public Bounds localBounds { get; set; }
        public bool updateWhenOffscreen { get; set; }
        public bool skinnedMotionVectors { get; set; } = true;
        public bool forceMatrixRecalculationPerRender { get; set; }
        public SkinQuality quality { get; set; } = SkinQuality.Auto;
    }

    /// <summary>How many bones may move a vertex; Auto is what the quality level says.</summary>
    public enum SkinQuality { Auto = 0, Bone1 = 1, Bone2 = 2, Bone4 = 4 }

    /// <summary>An imported skeleton brings one; it plays nothing here.</summary>
    public class Animator : Behaviour { }

    public sealed class Shader : Object
    {
        /// <summary>Pretend this is a URP project: URP's shaders exist, and so do a few built-in ones.</summary>
        static readonly HashSet<string> s_known = new HashSet<string>
        {
            "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Particles/Unlit",
            "Universal Render Pipeline/Particles/Lit", "Universal Render Pipeline/Particles/Simple Lit", "Standard", "Sprites/Default",
            "RageRoom/WoodLog", "RageRoom/VisorDrop", "RageRoom/Skin", "RageRoom/Hair", "RageRoom/Cloth", // the kit's own shaders: their files are in the project the stand-in pretends to be
        };

        /// <summary>False where the device can't run the shader (a test can say so).</summary>
        public bool isSupported { get; set; } = true;

        static readonly List<string> s_ids = new List<string>();
        public static int PropertyToID(string name)
        {
            int id = s_ids.IndexOf(name);
            if (id >= 0) return id;
            s_ids.Add(name);
            return s_ids.Count - 1;
        }
        internal static string NameOf(int id) => s_ids[id];

        public static Shader Find(string name) => name != null && s_known.Contains(name) ? new Shader { name = name } : null;
    }

    public class Texture : Object { public TextureWrapMode wrapMode { get; set; } }
    public sealed class Texture2D : Texture
    {
        public Texture2D() { }
        public Texture2D(int width, int height) { this.width = width; this.height = height; }
        public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain) : this(width, height) { format = textureFormat; }
        public int width { get; }
        public int height { get; }
        public TextureFormat format { get; } = TextureFormat.RGBA32;
        /// <summary>Stand-in: remembers which render texture it read, so a test can see the pixels came from the camera.</summary>
        internal RenderTexture readFrom;
        public void ReadPixels(Rect source, int destX, int destY) { readFrom = RenderTexture.active; }
        public Color32[] GetPixels32() => new Color32[width * height];
        public void Apply() { }
        public void SetPixel(int x, int y, Color color) { }
    }

    public enum TextureFormat { RGB24 = 3, RGBA32 = 4, ARGB32 = 5 }
    public enum RenderTextureFormat { ARGB32 = 0, Default = 7, DefaultHDR = 9 }

    public sealed class RenderTexture : Texture
    {
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format) { this.width = width; this.height = height; this.depth = depth; this.format = format; }
        public int width { get; set; }
        public int height { get; set; }
        public int depth { get; set; }
        public RenderTextureFormat format { get; set; }
        public static RenderTexture active { get; set; }
        internal bool released;
        public void Release() { released = true; }
    }

    public static class ImageConversion
    {
        /// <summary>Not a real JPEG: nothing is drawn here, so there is no picture to pack.</summary>
        public static byte[] EncodeToJPG(this Texture2D tex, int quality) => new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
        /// <summary>Stand-in: the PNG signature, then the size, then which render texture the pixels came from.</summary>
        public static byte[] EncodeToPNG(this Texture2D tex)
        {
            var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            bytes.AddRange(BitConverter.GetBytes(tex.width));
            bytes.AddRange(BitConverter.GetBytes(tex.height));
            bytes.AddRange(BitConverter.GetBytes(tex.readFrom == null ? 0 : tex.readFrom.GetHashCode()));
            return bytes.ToArray();
        }
    }

    public static class ScreenCapture
    {
        /// <summary>Stand-in: the paths asked for, in order.</summary>
        internal static readonly List<string> Taken = new List<string>();
        public static void CaptureScreenshot(string filename) => Taken.Add(filename);
    }
    public enum TextureWrapMode { Repeat = 0, Clamp = 1, Mirror = 2, MirrorOnce = 3 }

    [Flags] public enum MaterialGlobalIlluminationFlags { None = 0, RealtimeEmissive = 1, BakedEmissive = 2, EmissiveIsBlack = 4, AnyEmissive = 3 }

    public class Material : Object
    {
        readonly Dictionary<string, object> _values = new Dictionary<string, object>();
        readonly HashSet<string> _keywords = new HashSet<string>();
        public Material(Shader shader)
        {
            this.shader = shader ?? throw new ArgumentNullException(nameof(shader));
            // Unity fills in every property's default from the shader; these are URP Lit's and Unlit's.
            if (shader.name == "Universal Render Pipeline/Lit")
                foreach (var (key, value) in s_litDefaults) _values[key] = value;
            else if (shader.name == "Universal Render Pipeline/Unlit")
                foreach (var (key, value) in s_unlitDefaults) _values[key] = value;
        }

        /// <summary>A copy of another material: the same shader and every value it holds (Unity's copy constructor).</summary>
        public Material(Material source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            shader = source.shader;
            name = source.name;
            foreach (var pair in source._values) _values[pair.Key] = pair.Value;
            foreach (string keyword in source._keywords) _keywords.Add(keyword);
            renderQueue = source.renderQueue;
        }

        static readonly (string, object)[] s_litDefaults =
        {
            ("_WorkflowMode", 1f), ("_Cutoff", 0.5f), ("_Smoothness", 0.5f), ("_SmoothnessTextureChannel", 0f), ("_Metallic", 0f),
            ("_SpecularHighlights", 1f), ("_EnvironmentReflections", 1f), ("_BumpScale", 1f), ("_OcclusionStrength", 1f),
            ("_Surface", 0f), ("_Blend", 0f), ("_Cull", 2f), ("_AlphaClip", 0f), ("_BlendModePreserveSpecular", 1f), ("_ReceiveShadows", 1f),
            ("_BaseColor", Color.white), ("_EmissionColor", Color.black),
        };
        static readonly (string, object)[] s_unlitDefaults =
        {
            ("_Cutoff", 0.5f), ("_Surface", 0f), ("_Blend", 0f), ("_Cull", 2f), ("_AlphaClip", 0f), ("_BaseColor", Color.white),
        };
        static readonly HashSet<string> s_litProperties = new HashSet<string>
        {
            "_WorkflowMode", "_BaseMap", "_BaseColor", "_Cutoff", "_Smoothness", "_SmoothnessTextureChannel", "_Metallic", "_MetallicGlossMap",
            "_SpecColor", "_SpecGlossMap", "_SpecularHighlights", "_EnvironmentReflections", "_BumpScale", "_BumpMap", "_Parallax", "_ParallaxMap",
            "_OcclusionStrength", "_OcclusionMap", "_EmissionColor", "_EmissionMap", "_Surface", "_Blend", "_Cull", "_AlphaClip",
            "_BlendModePreserveSpecular", "_ReceiveShadows", "_SrcBlend", "_DstBlend", "_ZWrite", "_MainTex", "_Color",
        };
        static readonly HashSet<string> s_unlitProperties = new HashSet<string>
        {
            "_BaseMap", "_BaseColor", "_Cutoff", "_Surface", "_Blend", "_Cull", "_AlphaClip", "_SrcBlend", "_DstBlend", "_ZWrite", "_MainTex", "_Color",
        };
        public Shader shader { get; set; }
        public Color color { get; set; } = Color.white;
        public MaterialGlobalIlluminationFlags globalIlluminationFlags { get; set; } = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        public bool HasProperty(string name)
        {
            switch (shader.name)
            {
                case "Universal Render Pipeline/Lit":
                    return s_litProperties.Contains(name);
                case "Universal Render Pipeline/Unlit":
                    return s_unlitProperties.Contains(name);
                case "Universal Render Pipeline/Particles/Unlit":
                    return name == "_BaseMap" || name == "_BaseColor" || name == "_Surface" || name == "_Blend" || name == "_EmissionColor";
                case "Universal Render Pipeline/Particles/Simple Lit":
                    return name == "_BaseMap" || name == "_BaseColor" || name == "_Surface" || name == "_Blend" || name == "_Smoothness"
                        || name == "_SpecularHighlights" || name == "_SpecColor" || name == "_EmissionColor";
                default:
                    return name == "_Glossiness" || name == "_Metallic" || name == "_EmissionColor" || name == "_Color" || name == "_MainTex";
            }
        }
        public Texture mainTexture { get; set; }
        public void SetFloat(string name, float value) => _values[name] = value;
        public void SetColor(string name, Color value) => _values[name] = value;
        public float GetFloat(string name) => _values.TryGetValue(name, out object v) ? (float)v : 0f;
        public Color GetColor(string name) => _values.TryGetValue(name, out object v) ? (Color)v : default;
        public void SetTexture(string name, Texture value) => _values[name] = value;
        public string[] GetTexturePropertyNames() => System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(
            System.Linq.Enumerable.Where(_values, v => v.Value is Texture), v => v.Key));
        public void SetVector(string name, Vector4 value) => _values[name] = value;
        public Vector4 GetVector(string name) => _values.TryGetValue(name, out object v) ? (Vector4)v : default;
        public void SetVector(int id, Vector4 value) => SetVector(Shader.NameOf(id), value);
        public Vector4 GetVector(int id) => GetVector(Shader.NameOf(id));
        public Texture GetTexture(string name) => _values.TryGetValue(name, out object v) ? (Texture)v : null;
        readonly Dictionary<string, Vector2> _scales = new Dictionary<string, Vector2>();
        /// <summary>A texture's Tiling (in URP Lit, the Base Map's tiling applies to every map).</summary>
        public void SetTextureScale(string name, Vector2 value) => _scales[name] = value;
        public Vector2 GetTextureScale(string name) => _scales.TryGetValue(name, out Vector2 v) ? v : new Vector2(1f, 1f);
        public void CopyPropertiesFromMaterial(Material other)
        {
            _values.Clear(); foreach (var v in other._values) _values[v.Key] = v.Value;
            _keywords.Clear(); foreach (string k in other._keywords) _keywords.Add(k);
        }
        public void EnableKeyword(string keyword) => _keywords.Add(keyword);
        public void DisableKeyword(string keyword) => _keywords.Remove(keyword);
        public bool IsKeywordEnabled(string keyword) => _keywords.Contains(keyword);
        public bool enableInstancing { get; set; }
        /// <summary>-1 = the shader's own queue (as in Unity).</summary>
        public int renderQueue { get; set; } = -1;
    }

    public sealed class Sprite : Object
    {
        /// <summary>The 9-slice border in pixels: x = left, y = bottom, z = right, w = top (as Unity's).</summary>
        public Vector4 border { get; internal set; }
        public Texture2D texture { get; internal set; }
        public float pixelsPerUnit { get; internal set; } = 100f;
    }
    public struct CharacterInfo { public int advance; }
    public sealed class Font : Object
    {
        /// <summary>The stand-in has no glyphs: every character advances 55% of the size, like a typical condensed UI face.</summary>
        public bool GetCharacterInfo(char ch, out CharacterInfo info, int size) { info = new CharacterInfo { advance = (int)System.Math.Round(size * 0.55f) }; return true; }
        public void RequestCharactersInTexture(string characters, int size) { }
    }
    public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }
    public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
    public enum HorizontalWrapMode { Wrap, Overflow }
    public enum VerticalWrapMode { Truncate, Overflow }
    public static class Resources
    {
        public static T GetBuiltinResource<T>(string path) where T : Object, new() => new T { name = path };
        /// <summary>Test scaffolding: the fake project answers Load (an asset under any Resources folder, by its path there, no extension).</summary>
        public static Func<string, Type, Object> Loader;
        public static T Load<T>(string path) where T : Object => Loader == null ? null : Loader(path, typeof(T)) as T;
    }

    public enum LightType { Spot = 0, Directional = 1, Point = 2, Rectangle = 3, Disc = 4 }
    public enum LightShadows { None = 0, Hard = 1, Soft = 2 }
    public sealed class Light : Behaviour
    {
        public LightType type { get; set; } = LightType.Point;
        public float intensity { get; set; } = 1f;
        public Color color { get; set; } = Color.white;
        public LightShadows shadows { get; set; }
        public float range { get; set; } = 10f;
        public Vector2 areaSize { get; set; } = Vector2.one;
        public float spotAngle { get; set; } = 30f;
        public float innerSpotAngle { get; set; } = 21.80208f;
        public float shadowStrength { get; set; } = 1f;
        public float bounceIntensity { get; set; } = 1f;
        public LightmapBakeType lightmapBakeType { get; set; } = LightmapBakeType.Realtime;
    }

    public sealed class Camera : Behaviour
    {
        public static float HorizontalToVerticalFieldOfView(float horizontalFieldOfView, float aspectRatio) =>
            2f * Mathf.Atan(Mathf.Tan(horizontalFieldOfView * Mathf.Deg2Rad * 0.5f) / aspectRatio) * Mathf.Rad2Deg;
        public float nearClipPlane { get; set; } = 0.3f;
        public Vector3 WorldToScreenPoint(Vector3 world)
        {
            Vector3 p = Quaternion.Inverse(transform.rotation) * (world - transform.position);
            float depth = Mathf.Abs(p.z) < 1e-5f ? 1e-5f : p.z;
            float half = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            return new Vector3((p.x / (depth * half * aspect) * 0.5f + 0.5f) * Screen.width, (p.y / (depth * half) * 0.5f + 0.5f) * Screen.height, p.z);
        }
        public float farClipPlane { get; set; } = 1000f;
        public float fieldOfView { get; set; } = 60f;
        /// <summary>The screen's shape; Unity's is that too until somebody sets it.</summary>
        public float aspect => (float)Screen.width / Mathf.Max(1, Screen.height);
        public int cullingMask { get; set; } = -1;
        public bool allowHDR { get; set; } = true;
        public bool allowMSAA { get; set; } = true;
        public CameraClearFlags clearFlags { get; set; } = CameraClearFlags.Skybox;
        public Color backgroundColor { get; set; } = new Color(0.192f, 0.302f, 0.475f, 0f);
        public RenderTexture targetTexture { get; set; }
        /// <summary>Stand-in: where the camera stood and what it drew into, each time Render ran.</summary>
        internal readonly List<(Vector3 position, Quaternion rotation, RenderTexture target)> Renders = new List<(Vector3, Quaternion, RenderTexture)>();
        public void Render() => Renders.Add((transform.position, transform.rotation, targetTexture));

        public static Camera main
        {
            get
            {
                foreach (GameObject go in Sim.Scene)
                    if (!go._destroyed && go.activeInHierarchy && go.tag == "MainCamera")
                    {
                        Camera cam = go.GetComponent<Camera>();
                        if (cam != null && cam.enabled) return cam;
                    }
                return null;
            }
        }

        /// <summary>Everything but the place and the name, as Unity's; and the enabled state stays.</summary>
        public void CopyFrom(Camera other)
        {
            nearClipPlane = other.nearClipPlane; farClipPlane = other.farClipPlane; fieldOfView = other.fieldOfView;
            cullingMask = other.cullingMask; allowHDR = other.allowHDR; allowMSAA = other.allowMSAA;
            clearFlags = other.clearFlags; backgroundColor = other.backgroundColor; targetTexture = other.targetTexture;
            transform.SetPositionAndRotation(other.transform.position, other.transform.rotation); // Unity's does move it
        }

        public Ray ScreenPointToRay(Vector3 pos)
        {
            float halfHeight = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = (float)Screen.width / Screen.height;
            float nx = (pos.x / Screen.width * 2f - 1f) * halfHeight * aspect;
            float ny = (pos.y / Screen.height * 2f - 1f) * halfHeight;
            return new Ray(transform.position, transform.rotation * new Vector3(nx, ny, 1f));
        }
    }

    public sealed class AudioListener : Behaviour
    {
        /// <summary>Test hook: nothing is really played here, so a test says how strong the output is (0 = silence).</summary>
        internal static Func<float> s_output;
        public static void GetOutputData(float[] samples, int channel) => Array.Fill(samples, s_output != null ? s_output() : 0f);
    }

    public enum AudioSpeakerMode { Raw = 0, Mono = 1, Stereo = 2, Quad = 3, Surround = 4, Mode5point1 = 5, Mode7point1 = 6, Prologic = 7 }

    public static class AudioSettings
    {
        public delegate void AudioConfigurationChangeHandler(bool deviceWasChanged);
        public static event AudioConfigurationChangeHandler OnAudioConfigurationChanged;
        public static AudioSpeakerMode speakerMode { get; set; } = AudioSpeakerMode.Stereo;
        public static AudioSpeakerMode driverCapabilities { get; internal set; } = AudioSpeakerMode.Stereo;
        public static int outputSampleRate { get; set; } = 48000;
        internal static string s_spatializer = "";
        public static string GetSpatializerPluginName() => s_spatializer;
        public static void GetDSPBufferSize(out int bufferLength, out int numBuffers) { bufferLength = 256; numBuffers = 4; }
        internal static void Tell(bool changed) => OnAudioConfigurationChanged?.Invoke(changed);
        internal static void ResetAll()
        {
            OnAudioConfigurationChanged = null;
            speakerMode = driverCapabilities = AudioSpeakerMode.Stereo;
            outputSampleRate = 48000;
            s_spatializer = "";
        }
    }

    public enum AudioSourceCurveType { CustomRolloff = 0, SpatialBlend = 1, ReverbZoneMix = 2, Spread = 3 }
    public enum AudioReverbPreset
    {
        Off = 0, Generic = 1, PaddedCell = 2, Room = 3, Bathroom = 4, Livingroom = 5, Stoneroom = 6, Auditorium = 7, Concerthall = 8,
        Cave = 9, Arena = 10, Hangar = 11, CarpetedHallway = 12, Hallway = 13, StoneCorridor = 14, Alley = 15, Forest = 16, City = 17,
        Mountains = 18, Quarry = 19, Plain = 20, ParkingLot = 21, SewerPipe = 22, Underwater = 23, Drugged = 24, Dizzy = 25, Psychotic = 26, User = 27,
    }

    public sealed class AudioLowPassFilter : Behaviour
    {
        public float cutoffFrequency { get; set; } = 5000f;
        public float lowpassResonanceQ { get; set; } = 1f;
        public AnimationCurve customCutoffCurve { get; set; }
    }

    public sealed class AudioReverbZone : Behaviour
    {
        public float minDistance { get; set; } = 10f;
        public float maxDistance { get; set; } = 15f;
        public AudioReverbPreset reverbPreset { get; set; } = AudioReverbPreset.Generic;
        // Unity only takes these with the User preset.
        public int room { get; set; } = -1000;
        public int roomHF { get; set; } = -100;
        public int reflections { get; set; } = -2602;
        public int reverb { get; set; } = 200;
        public float decayTime { get; set; } = 1.49f;
        public float decayHFRatio { get; set; } = 0.83f;
        public float reflectionsDelay { get; set; } = 0.007f;
        public float reverbDelay { get; set; } = 0.011f;
    }
    public enum AudioRolloffMode { Logarithmic = 0, Linear = 1, Custom = 2 }

    public enum AudioClipLoadType { DecompressOnLoad, CompressedInMemory, Streaming }
    public enum AudioCompressionFormat { PCM, Vorbis, ADPCM, MP3, VAG, HEVAG, XMA, AAC, GCADPCM, ATRAC9 }
    public sealed class AudioClip : Object
    {
        internal float m_Length = 1f;
        public float length => m_Length;
        public int samples => (int)(m_Length * 44100f);
        public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream) => new AudioClip { name = name, m_Length = lengthSamples / (float)frequency };
        public bool SetData(float[] data, int offsetSamples) => true;

        // A clip imported without "Preload Audio Data" is not in memory until asked for; with "Load In Background" that takes a moment.
        internal bool m_Preload = true, m_Background, m_Broken;
        [NoClone] internal bool _asked;
        [NoClone] internal float _readyAt;
        public AudioDataLoadState loadState => m_Preload && !_asked ? AudioDataLoadState.Loaded : !_asked ? AudioDataLoadState.Unloaded
            : m_Broken ? AudioDataLoadState.Failed : Sim.UnscaledNow < _readyAt ? AudioDataLoadState.Loading : AudioDataLoadState.Loaded;
        public bool LoadAudioData() { if (loadState == AudioDataLoadState.Unloaded) { _asked = true; _readyAt = Sim.UnscaledNow + (m_Background ? 0.2f : 0f); } return !m_Broken; }
        public bool UnloadAudioData() { m_Preload = false; _asked = false; return true; }
    }
    public enum AudioDataLoadState { Unloaded = 0, Loading = 1, Loaded = 2, Failed = 3 }

    public sealed class AudioSource : Behaviour
    {
        public AudioClip clip { get; set; }
        public float volume { get; set; } = 1f;
        public float pitch { get; set; } = 1f;
        public bool playOnAwake { get; set; } = true;
        public bool loop { get; set; }
        public float spatialBlend { get; set; }
        public AudioRolloffMode rolloffMode { get; set; }
        public float minDistance { get; set; } = 1f;
        public float maxDistance { get; set; } = 500f;
        public float dopplerLevel { get; set; } = 1f;
        public int priority { get; set; } = 128;
        public Audio.AudioMixerGroup outputAudioMixerGroup { get; set; }
        readonly System.Collections.Generic.Dictionary<AudioSourceCurveType, AnimationCurve> _curves = new System.Collections.Generic.Dictionary<AudioSourceCurveType, AnimationCurve>();
        public void SetCustomCurve(AudioSourceCurveType type, AnimationCurve curve) { _curves[type] = curve; }
        public AnimationCurve GetCustomCurve(AudioSourceCurveType type) => _curves.TryGetValue(type, out AnimationCurve c) ? c : null;
        [NoClone] internal float _playingUntil;
        public int timeSamples { get; set; }
        public float time
        {
            get => timeSamples / 44100f;
            set
            {
                if (value < 0f || (clip != null && value >= clip.length)) throw new ArgumentOutOfRangeException(nameof(value), "past the end of the clip");
                timeSamples = (int)(value * 44100f);
                if (isPlaying && !loop) _playingUntil = Sim.UnscaledNow + (clip.length - value) / Math.Max(0.01f, Math.Abs(pitch));
            }
        }
        public bool spatialize { get; set; }
        public float reverbZoneMix { get; set; } = 1f;
        public bool bypassReverbZones { get; set; }
        [NoClone] internal readonly System.Collections.Generic.Dictionary<int, float> _spatializer = new System.Collections.Generic.Dictionary<int, float>();
        public bool SetSpatializerFloat(int index, float value) { if (!spatialize || !isPlaying) return false; _spatializer[index] = value; return true; }
        public bool isPlaying => Sim.UnscaledNow < _playingUntil; // audio runs in real time, whatever Time.timeScale is

        public void Play()
        {
            FakeMedia.Touch();
            if (clip == null) return;
            timeSamples = 0;
            _spatializer.Clear(); // a new voice starts with the plugin's own settings
            _playingUntil = loop ? float.MaxValue : Sim.UnscaledNow + clip.length / Math.Max(0.01f, Math.Abs(pitch)); // a loop plays until stopped
            FakeMedia.Sounds.Add(new FakeMedia.Played { clip = clip, position = transform.position, volume = volume, pitch = pitch, time = Sim.UnscaledNow });
        }
        public void Stop() { _playingUntil = 0f; }
    }

    public enum ParticleSystemStopAction { None = 0, Disable = 1, Destroy = 2, Callback = 3 }
    public enum ParticleSystemStopBehavior { StopEmittingAndClear = 0, StopEmitting = 1 }

    public sealed partial class ParticleSystem : Component
    {
        internal bool _playOnAwake = true, _loop = true;
        internal float _duration = 0.5f;
        internal ParticleSystemStopAction _stopAction;
        internal bool _useUnscaledTime;
        [NoClone] internal float _remaining;
        [NoClone] internal bool _isPlaying;
        [NoClone] internal int _playCount;
        internal static readonly List<ParticleSystem> s_playing = new List<ParticleSystem>();

        /// <summary>Like Unity's: a small struct that reads and writes the owning system's settings.</summary>
        public partial struct MainModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal MainModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool playOnAwake { get => m_ParticleSystem._playOnAwake; set => m_ParticleSystem._playOnAwake = value; }
            public bool loop { get => m_ParticleSystem._loop; set => m_ParticleSystem._loop = value; }
            public float duration { get => m_ParticleSystem._duration; set => m_ParticleSystem._duration = value; }
            public ParticleSystemStopAction stopAction { get => m_ParticleSystem._stopAction; set => m_ParticleSystem._stopAction = value; }
            public bool useUnscaledTime { get => m_ParticleSystem._useUnscaledTime; set => m_ParticleSystem._useUnscaledTime = value; }
        }

        public MainModule main => new MainModule(this);
        public bool isPlaying => _isPlaying;

        public void Play() => Play(true);
        public void Play(bool withChildren)
        {
            FakeMedia.Touch();
            if (!gameObject.activeInHierarchy) return; // an inactive system cannot play
            _isPlaying = true;
            _remaining = _duration;
            _playCount++;
            FakeMedia.EffectsPlayed.Add(this);
            if (!s_playing.Contains(this)) s_playing.Add(this);
        }

        public void Stop(bool withChildren, ParticleSystemStopBehavior stopBehavior) { FakeMedia.Touch(); StopSilently(); }

        internal void StopSilently() { _isPlaying = false; s_playing.Remove(this); }

        internal static void TickAll(float dt)
        {
            foreach (ParticleSystem ps in s_playing.ToArray())
            {
                if (ps._destroyed || !ps._isPlaying) { s_playing.Remove(ps); continue; }
                if (ps._loop) continue; // a looping system never finishes
                ps._remaining -= dt;
                if (ps._remaining > 0f) continue;
                ps._isPlaying = false;
                s_playing.Remove(ps);
                if (ps._stopAction == ParticleSystemStopAction.Callback) Messages.SendAll(ps.gameObject, "OnParticleSystemStopped");
            }
        }
    }

    public enum RenderMode { ScreenSpaceOverlay = 0, ScreenSpaceCamera = 1, WorldSpace = 2 }
    public sealed class Canvas : Behaviour { public RenderMode renderMode { get; set; } public int sortingOrder { get; set; } }

    // ---- IMGUI (used only by the debug read-out) ----
    public sealed class GUIStyleState { public Color textColor { get; set; } }
    public sealed class GUIStyle
    {
        public GUIStyle() { normal = new GUIStyleState(); }
        public GUIStyle(GUIStyle other) { normal = new GUIStyleState { textColor = other.normal.textColor }; fontSize = other.fontSize; }
        public int fontSize { get; set; }
        public bool wordWrap { get; set; }
        public GUIStyleState normal { get; set; }
    }
    public sealed class GUISkin : ScriptableObject { public GUIStyle label { get; set; } = new GUIStyle(); }
    public partial class GUI
    {
        public static GUISkin skin { get; set; } = new GUISkin();
        public static readonly List<string> s_labels = new List<string>();
        public static void Label(Rect position, string text) => s_labels.Add(text);
        public static void Label(Rect position, string text, GUIStyle style) { s_labels.Add(text); s_lastRect = position; }
        public static Rect s_lastRect;
    }
}

namespace UnityEngine.Audio
{
    public class AudioMixerGroup : Object { }
}

namespace UnityEngine.Events
{
    public delegate void UnityAction<T0, T1>(T0 arg0, T1 arg1);
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        internal string m_Path;
        public readonly string path => m_Path;
        /// <summary>The stand-in has no unsaved changes: nothing is ever loaded from or saved to a scene file.</summary>
        public readonly bool isDirty => false;
        public readonly string name => System.IO.Path.GetFileNameWithoutExtension(m_Path ?? "");
        public readonly GameObject[] GetRootGameObjects()
        {
            var roots = new System.Collections.Generic.List<GameObject>();
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.parent == null) roots.Add(t.gameObject);
            return roots.ToArray();
        }
    }

    public enum LoadSceneMode { Single = 0, Additive = 1 }

    /// <summary>
    /// Stand-in for Unity's scene loading. A scene is only a path here: loading one records it and makes it the active scene
    /// (the objects the test built stay; tests inspect what was asked for). Like Unity, an async load reports progress up to 0.9
    /// and waits there while allowSceneActivation is false; it takes a few frames.
    /// </summary>
    public static class SceneManager
    {
        internal const int FramesToLoad = 3;
        static string s_active = "";
        internal static readonly System.Collections.Generic.List<string> s_loads = new System.Collections.Generic.List<string>();
        static readonly System.Collections.Generic.List<AsyncOperation> s_pending = new System.Collections.Generic.List<AsyncOperation>();

        /// <summary>Test hook: every scene path asked for, in order.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> LoadedPaths => s_loads;

        public static Scene GetActiveScene() { var scene = new Scene(); scene.m_Path = s_active; return scene; }

        public static void LoadScene(string sceneName) { Activate(sceneName); }

        public static AsyncOperation LoadSceneAsync(string sceneName)
        {
            var op = new AsyncOperation { m_Scene = sceneName };
            s_pending.Add(op);
            return op;
        }

        public static event UnityEngine.Events.UnityAction<Scene, Scene> activeSceneChanged;

        internal static void Activate(string path)
        {
            Scene from = GetActiveScene();
            s_active = path;
            s_loads.Add(path);
            activeSceneChanged?.Invoke(from, GetActiveScene());
        }

        internal static void Tick()
        {
            for (int i = s_pending.Count - 1; i >= 0; i--)
            {
                AsyncOperation op = s_pending[i];
                op.m_Frames++;
                if (op.m_Frames < FramesToLoad) { op.m_Progress = 0.9f * op.m_Frames / FramesToLoad; continue; }
                op.m_Progress = 0.9f;
                if (!op.allowSceneActivation) continue;
                op.m_Progress = 1f;
                op.m_Done = true;
                s_pending.RemoveAt(i);
                Activate(op.m_Scene);
            }
        }

        internal static void ResetStatics() { s_active = ""; s_loads.Clear(); s_pending.Clear(); activeSceneChanged = null; }
    }
}

namespace UnityEngine
{
    /// <summary>What an async load hands back: progress (0 to 0.9 while it waits for activation, then 1), isDone, allowSceneActivation.</summary>
    public class AsyncOperation
    {
        internal string m_Scene = "";
        internal int m_Frames;
        internal float m_Progress;
        internal bool m_Done;
        public bool allowSceneActivation { get; set; } = true;
        public float progress => m_Progress;
        public bool isDone => m_Done;
    }
}
