// Stand-ins for Unity's lighting, reflection/light probes, render settings and URP's camera data, render-pipeline
// asset and Volume post-processing: the parts the kit's room builder sets up. They store what they are given (so tests
// can check the look is wired up) and render nothing. Names, defaults and enum values follow Unity 6.3 / URP 17.3.
// Not shipped with the kit.
#pragma warning disable CS1591, CS0649
using System;
using System.Collections.Generic;
using FakeUnity;

namespace UnityEngine
{
    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static implicit operator Vector4(Vector2 v) => new Vector4(v.x, v.y, 0f, 0f);
        public static bool operator ==(Vector4 a, Vector4 b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
        public static bool operator !=(Vector4 a, Vector4 b) => !(a == b);
        public override bool Equals(object other) => other is Vector4 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
        public override string ToString() => $"({x:F2}, {y:F2}, {z:F2}, {w:F2})";
    }

    public class UnityException : Exception { public UnityException(string message) : base(message) { } }

    public enum LightmapBakeType { Realtime = 4, Baked = 2, Mixed = 1 }
    public enum FogMode { Linear = 1, Exponential = 2, ExponentialSquared = 3 }
    public enum CameraClearFlags { Skybox = 1, Color = 2, SolidColor = 2, Depth = 3, Nothing = 4 }
    public enum LightmapCompression { None = 0, LowQuality = 1, NormalQuality = 2, HighQuality = 3 }
    public enum MixedLightingMode { IndirectOnly = 0, Shadowmask = 2, Subtractive = 1 }
    public enum LightmapsMode { NonDirectional = 0, CombinedDirectional = 1 }
    public enum ReceiveGI { Lightmaps = 1, LightProbes = 2 }

    public sealed class Cubemap : Texture { }

    public sealed class ReflectionProbe : Behaviour
    {
        public Vector3 size { get; set; } = new Vector3(10f, 10f, 10f);
        public Vector3 center { get; set; }
        public float nearClipPlane { get; set; } = 0.3f;
        public float farClipPlane { get; set; } = 1000f;
        public float intensity { get; set; } = 1f;
        public bool hdr { get; set; } = true;
        public bool renderDynamicObjects { get; set; }
        public int resolution { get; set; } = 128;
        public int cullingMask { get; set; } = -1;
        public Rendering.ReflectionProbeClearFlags clearFlags { get; set; } = Rendering.ReflectionProbeClearFlags.Skybox;
        public Color backgroundColor { get; set; } = new Color(0.192f, 0.302f, 0.475f, 0f);
        public float blendDistance { get; set; } = 1f;
        public bool boxProjection { get; set; }
        public Rendering.ReflectionProbeMode mode { get; set; } = Rendering.ReflectionProbeMode.Baked;
        public int importance { get; set; } = 1;
        public Rendering.ReflectionProbeRefreshMode refreshMode { get; set; } = Rendering.ReflectionProbeRefreshMode.OnAwake;
        public Rendering.ReflectionProbeTimeSlicingMode timeSlicingMode { get; set; } = Rendering.ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        public Texture bakedTexture { get; set; }
        public Texture customBakedTexture { get; set; }
    }

    public sealed class LightProbeGroup : Behaviour
    {
        Vector3[] _positions = new Vector3[0];
        public Vector3[] probePositions { get => (Vector3[])_positions.Clone(); set => _positions = value != null ? (Vector3[])value.Clone() : new Vector3[0]; }
    }

    /// <summary>The active scene's lighting environment (Window > Rendering > Lighting > Environment).</summary>
    public sealed class RenderSettings : Object
    {
        public static bool fog { get; set; }
        public static Light sun { get; set; }
        public static FogMode fogMode { get; set; } = FogMode.ExponentialSquared;
        public static Color fogColor { get; set; } = new Color(0.5f, 0.5f, 0.5f, 1f);
        public static float fogDensity { get; set; } = 0.01f;
        public static float fogStartDistance { get; set; }
        public static float fogEndDistance { get; set; } = 300f;
        public static Rendering.AmbientMode ambientMode { get; set; } = Rendering.AmbientMode.Skybox;
        public static Color ambientLight { get; set; } = new Color(0.212f, 0.227f, 0.259f, 1f);
        public static Color ambientSkyColor { get => ambientLight; set => ambientLight = value; }
        public static float ambientIntensity { get; set; } = 1f;
        public static Material skybox { get; set; }
        public static Color subtractiveShadowColor { get; set; } = new Color(0.42f, 0.478f, 0.627f, 1f);
        public static Rendering.DefaultReflectionMode defaultReflectionMode { get; set; } = Rendering.DefaultReflectionMode.Skybox;
        public static float reflectionIntensity { get; set; } = 1f;
        public static Texture customReflectionTexture { get; set; }

        /// <summary>A new scene starts with Unity's default environment: a skybox, its ambient light, no fog.</summary>
        internal static void ResetStatics()
        {
            fog = false; fogMode = FogMode.ExponentialSquared; fogColor = new Color(0.5f, 0.5f, 0.5f, 1f); fogDensity = 0.01f;
            fogStartDistance = 0f; fogEndDistance = 300f;
            ambientMode = Rendering.AmbientMode.Skybox; ambientLight = new Color(0.212f, 0.227f, 0.259f, 1f); ambientIntensity = 1f;
            skybox = new Material(Shader.Find("Standard")) { name = "Default-Skybox" };
            subtractiveShadowColor = new Color(0.42f, 0.478f, 0.627f, 1f);
            defaultReflectionMode = Rendering.DefaultReflectionMode.Skybox; reflectionIntensity = 1f; customReflectionTexture = null;
        }
    }

    /// <summary>A Lighting Settings asset (the baking setup a scene uses).</summary>
    public sealed class LightmapData { public Texture2D lightmapColor { get; set; } public Texture2D shadowMask { get; set; } }
    public sealed class LightmapSettings : Object
    {
        public static LightmapData[] lightmaps { get; set; } = new LightmapData[0];
    }

    public sealed class LightingSettings : Object
    {
        public enum Lightmapper { ProgressiveCPU = 1, ProgressiveGPU = 2 }
        public LightingSettings() { }
        public bool bakedGI { get; set; } = true;
        public bool realtimeGI { get; set; }
        public MixedLightingMode mixedBakeMode { get; set; } = MixedLightingMode.Shadowmask;
        public Lightmapper lightmapper { get; set; } = Lightmapper.ProgressiveGPU;
        public int lightmapMaxSize { get; set; } = 1024;
        public float lightmapResolution { get; set; } = 40f;
        public int lightmapPadding { get; set; } = 2;
        public LightmapCompression lightmapCompression { get; set; } = LightmapCompression.HighQuality;
        public bool ao { get; set; }
        public float aoMaxDistance { get; set; } = 1f;
        public LightmapsMode directionalityMode { get; set; } = LightmapsMode.CombinedDirectional;
        public int directSampleCount { get; set; } = 32;
        public int indirectSampleCount { get; set; } = 512;
        public int environmentSampleCount { get; set; } = 256;
        public int maxBounces { get; set; } = 2;
        public float indirectResolution { get; set; } = 2f;
    }

    public sealed partial class QualitySettings : Object
    {
        /// <summary>The project's quality levels, each with the render-pipeline asset it uses (null = the default one).</summary>
        internal static readonly List<(string name, Rendering.RenderPipelineAsset pipeline)> s_levels = new List<(string, Rendering.RenderPipelineAsset)>();
        public static float shadowDistance { get; set; } = 50f;
        public static int shadowCascades { get; set; } = 4;
        static QualitySettings() { FakeUnity.Sim.OnReset(() => { shadowDistance = 50f; shadowCascades = 4; }); }
        public static string[] names { get { var n = new string[s_levels.Count]; for (int i = 0; i < n.Length; i++) n[i] = s_levels[i].name; return n; } }
        public static Rendering.RenderPipelineAsset GetRenderPipelineAssetAt(int index)
        {
            if (index < 0 || index >= s_levels.Count) throw new IndexOutOfRangeException($"index is out of range [0..{s_levels.Count}[");
            return s_levels[index].pipeline;
        }
    }
}

namespace UnityEngine.Rendering
{
    public enum BlendMode { Zero = 0, One = 1, DstColor = 2, SrcColor = 3, OneMinusDstColor = 4, SrcAlpha = 5, OneMinusSrcColor = 6, DstAlpha = 7, OneMinusDstAlpha = 8, SrcAlphaSaturate = 9, OneMinusSrcAlpha = 10 }
    public enum RenderQueue { Background = 1000, Geometry = 2000, AlphaTest = 2450, GeometryLast = 2500, Transparent = 3000, Overlay = 4000 }
    public static class RenderPipeline
    {
        public static void SubmitRenderRequest<RequestData>(Camera camera, RequestData data) { }
        public static bool SupportsRenderRequest<RequestData>(Camera camera, RequestData data) => true;
    }

    public enum AmbientMode { Skybox = 0, Trilight = 1, Flat = 3, Custom = 4 }
    public enum DefaultReflectionMode { Skybox = 0, Custom = 1 }
    public enum ReflectionProbeClearFlags { Skybox = 1, SolidColor = 2 }
    public enum ReflectionProbeMode { Baked = 0, Realtime = 1, Custom = 2 }
    public enum ReflectionProbeRefreshMode { OnAwake = 0, EveryFrame = 1, ViaScripting = 2 }
    public enum ReflectionProbeTimeSlicingMode { AllFacesAtOnce = 0, IndividualFaces = 1, NoTimeSlicing = 2 }

    public abstract class RenderPipelineAsset : ScriptableObject { }

    public sealed class GraphicsSettings : Object
    {
        public static RenderPipelineAsset defaultRenderPipeline { get; set; }
        public static RenderPipelineAsset currentRenderPipeline => defaultRenderPipeline;
    }

    // ---- The Volume framework (com.unity.render-pipelines.core) ----

    public abstract class VolumeParameter
    {
        public bool overrideState { get; set; }
    }

    public class VolumeParameter<T> : VolumeParameter
    {
        protected T m_Value;
        public VolumeParameter() : this(default, false) { }
        protected VolumeParameter(T value, bool overrideState) { m_Value = value; this.overrideState = overrideState; }
        public virtual T value { get => m_Value; set => m_Value = value; }
        public void Override(T x) { overrideState = true; value = x; }
    }

    public class BoolParameter : VolumeParameter<bool> { public BoolParameter(bool value, bool overrideState = false) : base(value, overrideState) { } }
    public class FloatParameter : VolumeParameter<float> { public FloatParameter(float value, bool overrideState = false) : base(value, overrideState) { } }
    public class MinFloatParameter : FloatParameter
    {
        public float min;
        public MinFloatParameter(float value, float min, bool overrideState = false) : base(value, overrideState) { this.min = min; }
        public override float value { get => m_Value; set => m_Value = Math.Max(value, min); }
    }
    public class ClampedFloatParameter : FloatParameter
    {
        public float min, max;
        public ClampedFloatParameter(float value, float min, float max, bool overrideState = false) : base(value, overrideState) { this.min = min; this.max = max; }
        public override float value { get => m_Value; set => m_Value = Mathf.Clamp(value, min, max); }
    }
    public class ColorParameter : VolumeParameter<Color>
    {
        public ColorParameter(Color value, bool overrideState = false) : base(value, overrideState) { }
        public ColorParameter(Color value, bool hdr, bool showAlpha, bool showEyeDropper, bool overrideState = false) : base(value, overrideState) { }
    }
    public class Vector2Parameter : VolumeParameter<Vector2> { public Vector2Parameter(Vector2 value, bool overrideState = false) : base(value, overrideState) { } }

    public class VolumeComponent : ScriptableObject
    {
        public bool active = true;
    }

    public sealed class VolumeProfile : ScriptableObject
    {
        public List<VolumeComponent> components = new List<VolumeComponent>();

        public T Add<T>(bool overrides = false) where T : VolumeComponent
        {
            if (Has<T>()) throw new InvalidOperationException("Component already exists in the volume");
            var component = CreateInstance<T>();
            component.name = typeof(T).Name;
            components.Add(component);
            return component;
        }

        public bool Has<T>() where T : VolumeComponent => components.Exists(c => c is T);

        public bool TryGet<T>(out T component) where T : VolumeComponent
        {
            component = (T)components.Find(c => c is T);
            return component != null;
        }
    }

    public class Volume : MonoBehaviour
    {
        public bool isGlobal { get; set; } = true;
        public float priority = 0f;
        public float blendDistance = 0f;
        public float weight = 1f;
        public VolumeProfile sharedProfile = null;
    }
}

namespace UnityEngine.Rendering.Universal
{
    public sealed class WhiteBalance : VolumeComponent
    {
        public ClampedFloatParameter temperature = new ClampedFloatParameter(0f, -100f, 100f);
        public ClampedFloatParameter tint = new ClampedFloatParameter(0f, -100f, 100f);
    }
    public static class UniversalRenderPipeline
    {
        public class SingleCameraRequest { public RenderTexture destination; }
    }

    // ---- Post-processing overrides, with URP's defaults ----

    public sealed class Bloom : VolumeComponent
    {
        public MinFloatParameter threshold = new MinFloatParameter(0.9f, 0f);
        public MinFloatParameter intensity = new MinFloatParameter(0f, 0f);
        public ClampedFloatParameter scatter = new ClampedFloatParameter(0.7f, 0f, 1f);
        public MinFloatParameter clamp = new MinFloatParameter(65472f, 0f);
        public ColorParameter tint = new ColorParameter(Color.white, false, false, true);
        public BoolParameter highQualityFiltering = new BoolParameter(false);
    }

    public enum TonemappingMode { None, Neutral, ACES }
    public sealed class TonemappingModeParameter : VolumeParameter<TonemappingMode>
    {
        public TonemappingModeParameter(TonemappingMode value, bool overrideState = false) : base(value, overrideState) { }
    }
    public sealed class Tonemapping : VolumeComponent
    {
        public TonemappingModeParameter mode = new TonemappingModeParameter(TonemappingMode.None);
    }

    public sealed class ColorAdjustments : VolumeComponent
    {
        public FloatParameter postExposure = new FloatParameter(0f);
        public ClampedFloatParameter contrast = new ClampedFloatParameter(0f, -100f, 100f);
        public ColorParameter colorFilter = new ColorParameter(Color.white, true, false, true);
        public ClampedFloatParameter hueShift = new ClampedFloatParameter(0f, -180f, 180f);
        public ClampedFloatParameter saturation = new ClampedFloatParameter(0f, -100f, 100f);
    }

    public sealed class Vignette : VolumeComponent
    {
        public ColorParameter color = new ColorParameter(Color.black, false, false, true);
        public Vector2Parameter center = new Vector2Parameter(new Vector2(0.5f, 0.5f));
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
        public ClampedFloatParameter smoothness = new ClampedFloatParameter(0.2f, 0.01f, 1f);
        public BoolParameter rounded = new BoolParameter(false);
    }

    public enum FilmGrainLookup { Thin1, Thin2, Medium1, Medium2, Medium3, Medium4, Medium5, Medium6, Large01, Large02, Custom }
    public sealed class FilmGrainLookupParameter : VolumeParameter<FilmGrainLookup>
    {
        public FilmGrainLookupParameter(FilmGrainLookup value, bool overrideState = false) : base(value, overrideState) { }
    }
    public sealed class FilmGrain : VolumeComponent
    {
        public FilmGrainLookupParameter type = new FilmGrainLookupParameter(FilmGrainLookup.Thin1);
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
        public ClampedFloatParameter response = new ClampedFloatParameter(0.8f, 0f, 1f);
    }

    public sealed class ChromaticAberration : VolumeComponent
    {
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
    }

    public sealed class SplitToning : VolumeComponent
    {
        public ColorParameter shadows = new ColorParameter(Color.grey, false, false, true);
        public ColorParameter highlights = new ColorParameter(Color.grey, false, false, true);
        public ClampedFloatParameter balance = new ClampedFloatParameter(0f, -100f, 100f);
    }

    // ---- Cameras and the pipeline asset ----

    public enum LightRenderingMode { Disabled = 0, PerVertex = 2, PerPixel = 1 }
    public enum AntialiasingMode { None, FastApproximateAntialiasing, SubpixelMorphologicalAntiAliasing, TemporalAntiAliasing }
    public enum AntialiasingQuality { Low, Medium, High }

    public class UniversalAdditionalCameraData : MonoBehaviour
    {
        public bool renderPostProcessing { get; set; }
        public AntialiasingMode antialiasing { get; set; } = AntialiasingMode.None;
        public AntialiasingQuality antialiasingQuality { get; set; } = AntialiasingQuality.High;
        public bool dithering { get; set; }
        public bool stopNaN { get; set; }
        public bool requiresColorTexture { get; set; }
        public LayerMask volumeLayerMask { get; set; } = 1;
    }

    public static class CameraExtensions
    {
        public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera camera)
        {
            GameObject gameObject = camera.gameObject;
            if (!gameObject.TryGetComponent(out UniversalAdditionalCameraData cameraData))
                cameraData = gameObject.AddComponent<UniversalAdditionalCameraData>();
            return cameraData;
        }
    }

    /// <summary>URP's pipeline asset. Some settings only have internal setters, so editor code sets them through
    /// SerializedObject by their serialized field names, as here.</summary>
    public partial class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        [SerializeField] bool m_SupportsHDR = true;
        public float shadowDistance { get; set; } = 50f;
        public int shadowCascadeCount { get; set; } = 4;
        [SerializeField] bool m_ReflectionProbeBlending = false;
        [SerializeField] bool m_ReflectionProbeBoxProjection = false;
        [SerializeField] LightRenderingMode m_AdditionalLightsRenderingMode = LightRenderingMode.PerPixel;
        [SerializeField] int m_AdditionalLightsPerObjectLimit = 4;
        [SerializeField] bool m_RequireOpaqueTexture = false;

        public bool supportsHDR { get => m_SupportsHDR; set => m_SupportsHDR = value; }
        public bool reflectionProbeBlending { get => m_ReflectionProbeBlending; internal set => m_ReflectionProbeBlending = value; }
        public bool reflectionProbeBoxProjection { get => m_ReflectionProbeBoxProjection; internal set => m_ReflectionProbeBoxProjection = value; }
        public LightRenderingMode additionalLightsRenderingMode { get => m_AdditionalLightsRenderingMode; internal set => m_AdditionalLightsRenderingMode = value; }
        public bool supportsCameraOpaqueTexture { get => m_RequireOpaqueTexture; set => m_RequireOpaqueTexture = value; }
        float m_RenderScale = 1f;
        int m_MSAA = 1;
        public float renderScale { get => m_RenderScale; set => m_RenderScale = Mathf.Clamp(value, 0.1f, 2f); }
        public int msaaSampleCount { get => m_MSAA; set => m_MSAA = value <= 1 ? 1 : value <= 2 ? 2 : value <= 4 ? 4 : 8; }
        public int maxAdditionalLightsCount { get => m_AdditionalLightsPerObjectLimit; set => m_AdditionalLightsPerObjectLimit = Mathf.Clamp(value, 0, 8); }
    }
}
