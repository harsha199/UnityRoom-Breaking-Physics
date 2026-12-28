// Stand-in for the parts of Unity's particle system the kit sets up in editor code: the modules (settings only,
// nothing is simulated), MinMaxCurve/MinMaxGradient/Burst, and the renderer. Defaults are those of a particle system
// added with AddComponent in Unity. Not shipped with the kit.
#pragma warning disable CS1591
using System;

namespace UnityEngine
{
    public enum ParticleSystemNoiseQuality { Low = 0, Medium = 1, High = 2 }
    public enum ParticleSystemShapeType { Sphere = 0, Hemisphere = 2, Cone = 4, Box = 5, Mesh = 6, ConeVolume = 8, Circle = 10, SingleSidedEdge = 12, Donut = 17, Rectangle = 18 }
    public enum ParticleSystemRenderMode { Billboard = 0, Stretch = 1, HorizontalBillboard = 2, VerticalBillboard = 3, Mesh = 4, None = 5 }
    public enum ParticleSystemScalingMode { Hierarchy = 0, Local = 1, Shape = 2 }
    public enum ParticleSystemSimulationSpace { Local = 0, World = 1, Custom = 2 }
    public enum ParticleSystemCurveMode { Constant = 0, Curve = 1, TwoCurves = 2, TwoConstants = 3 }
    public enum ParticleSystemGradientMode { Color = 0, Gradient = 1, TwoGradients = 2, TwoColors = 3, RandomColor = 4 }

    // Unity adds the renderer natively when a particle system is added; the stand-in uses RequireComponent for that.
    [RequireComponent(typeof(ParticleSystemRenderer))]
    public sealed partial class ParticleSystem
    {
        internal MinMaxCurve _startLifetime = 5f, _startSpeed = 5f, _startSize = 1f, _startRotation = 0f, _gravityModifier = 0f;
        internal MinMaxGradient _startColor = Color.white;
        internal ParticleSystemSimulationSpace _simulationSpace = ParticleSystemSimulationSpace.Local;
        internal ParticleSystemScalingMode _scalingMode = ParticleSystemScalingMode.Local;
        internal int _maxParticles = 1000;

        internal bool _emissionEnabled = true;
        internal MinMaxCurve _rateOverTime = 10f;
        internal Burst[] _bursts = new Burst[0];

        internal bool _shapeEnabled = true;
        internal ParticleSystemShapeType _shapeType = ParticleSystemShapeType.Cone;
        internal float _shapeRadius = 1f, _shapeAngle = 25f, _shapeRadiusThickness = 1f, _shapeRandomDirection;
        internal Vector3 _shapeScale = Vector3.one;
        internal bool _prewarm;

        internal bool _colorOverLifetimeEnabled;
        internal MinMaxGradient _colorOverLifetime = Color.white;
        internal bool _sizeOverLifetimeEnabled;
        internal MinMaxCurve _sizeOverLifetime = 1f;
        internal bool _rotationOverLifetimeEnabled;
        internal MinMaxCurve _rotationOverLifetimeZ = new MinMaxCurve(0.7853982f);
        internal bool _limitVelocityEnabled;
        internal MinMaxCurve _drag = 0f;
        internal bool _multiplyDragByParticleSize = true, _multiplyDragByParticleVelocity = true;
        internal bool _collisionEnabled;

        public partial struct MainModule
        {
            public MinMaxCurve startLifetime { get => m_ParticleSystem._startLifetime; set => m_ParticleSystem._startLifetime = value; }
            public MinMaxCurve startSpeed { get => m_ParticleSystem._startSpeed; set => m_ParticleSystem._startSpeed = value; }
            public MinMaxCurve startSize { get => m_ParticleSystem._startSize; set => m_ParticleSystem._startSize = value; }
            /// <summary>Radians, as in Unity's scripting API (the Inspector shows degrees).</summary>
            public MinMaxCurve startRotation { get => m_ParticleSystem._startRotation; set => m_ParticleSystem._startRotation = value; }
            public MinMaxGradient startColor { get => m_ParticleSystem._startColor; set => m_ParticleSystem._startColor = value; }
            public MinMaxCurve gravityModifier { get => m_ParticleSystem._gravityModifier; set => m_ParticleSystem._gravityModifier = value; }
            public ParticleSystemSimulationSpace simulationSpace { get => m_ParticleSystem._simulationSpace; set => m_ParticleSystem._simulationSpace = value; }
            public ParticleSystemScalingMode scalingMode { get => m_ParticleSystem._scalingMode; set => m_ParticleSystem._scalingMode = value; }
            public int maxParticles { get => m_ParticleSystem._maxParticles; set => m_ParticleSystem._maxParticles = Math.Max(0, value); }
            /// <summary>A looping system starts as if it had already run one full cycle.</summary>
            public bool prewarm { get => m_ParticleSystem._prewarm; set => m_ParticleSystem._prewarm = value; }
        }

        public partial struct EmissionModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal EmissionModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._emissionEnabled; set => m_ParticleSystem._emissionEnabled = value; }
            public MinMaxCurve rateOverTime { get => m_ParticleSystem._rateOverTime; set => m_ParticleSystem._rateOverTime = value; }
            public int burstCount { get => m_ParticleSystem._bursts.Length; }
            public void SetBursts(Burst[] bursts) { m_ParticleSystem._bursts = bursts != null ? (Burst[])bursts.Clone() : new Burst[0]; }
            public Burst GetBurst(int index) => m_ParticleSystem._bursts[index];
        }

        public partial struct ShapeModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal ShapeModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._shapeEnabled; set => m_ParticleSystem._shapeEnabled = value; }
            public ParticleSystemShapeType shapeType { get => m_ParticleSystem._shapeType; set => m_ParticleSystem._shapeType = value; }
            public float radius { get => m_ParticleSystem._shapeRadius; set => m_ParticleSystem._shapeRadius = value; }
            public float angle { get => m_ParticleSystem._shapeAngle; set => m_ParticleSystem._shapeAngle = value; }
            public float radiusThickness { get => m_ParticleSystem._shapeRadiusThickness; set => m_ParticleSystem._shapeRadiusThickness = value; }
            /// <summary>The emitter shape's size (a Box shape's box), in the system's local space.</summary>
            public Vector3 scale { get => m_ParticleSystem._shapeScale; set => m_ParticleSystem._shapeScale = value; }
            public float randomDirectionAmount { get => m_ParticleSystem._shapeRandomDirection; set => m_ParticleSystem._shapeRandomDirection = Mathf.Clamp01(value); }
        }

        /// <summary>Turbulence: particles drift along a slowly changing noise field.</summary>
        public partial struct NoiseModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal NoiseModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._noiseEnabled; set => m_ParticleSystem._noiseEnabled = value; }
            public MinMaxCurve strength { get => m_ParticleSystem._noiseStrength; set => m_ParticleSystem._noiseStrength = value; }
            public float frequency { get => m_ParticleSystem._noiseFrequency; set => m_ParticleSystem._noiseFrequency = value; }
            public MinMaxCurve scrollSpeed { get => m_ParticleSystem._noiseScrollSpeed; set => m_ParticleSystem._noiseScrollSpeed = value; }
            public ParticleSystemNoiseQuality quality { get => m_ParticleSystem._noiseQuality; set => m_ParticleSystem._noiseQuality = value; }
        }

        public partial struct ColorOverLifetimeModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal ColorOverLifetimeModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._colorOverLifetimeEnabled; set => m_ParticleSystem._colorOverLifetimeEnabled = value; }
            public MinMaxGradient color { get => m_ParticleSystem._colorOverLifetime; set => m_ParticleSystem._colorOverLifetime = value; }
        }

        public partial struct SizeOverLifetimeModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal SizeOverLifetimeModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._sizeOverLifetimeEnabled; set => m_ParticleSystem._sizeOverLifetimeEnabled = value; }
            public MinMaxCurve size { get => m_ParticleSystem._sizeOverLifetime; set => m_ParticleSystem._sizeOverLifetime = value; }
        }

        public partial struct RotationOverLifetimeModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal RotationOverLifetimeModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._rotationOverLifetimeEnabled; set => m_ParticleSystem._rotationOverLifetimeEnabled = value; }
            /// <summary>Radians per second.</summary>
            public MinMaxCurve z { get => m_ParticleSystem._rotationOverLifetimeZ; set => m_ParticleSystem._rotationOverLifetimeZ = value; }
        }

        public partial struct LimitVelocityOverLifetimeModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal LimitVelocityOverLifetimeModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._limitVelocityEnabled; set => m_ParticleSystem._limitVelocityEnabled = value; }
            public MinMaxCurve drag { get => m_ParticleSystem._drag; set => m_ParticleSystem._drag = value; }
            public bool multiplyDragByParticleSize { get => m_ParticleSystem._multiplyDragByParticleSize; set => m_ParticleSystem._multiplyDragByParticleSize = value; }
            public bool multiplyDragByParticleVelocity { get => m_ParticleSystem._multiplyDragByParticleVelocity; set => m_ParticleSystem._multiplyDragByParticleVelocity = value; }
        }

        public partial struct CollisionModule
        {
            internal ParticleSystem m_ParticleSystem;
            internal CollisionModule(ParticleSystem particleSystem) { m_ParticleSystem = particleSystem; }
            public bool enabled { get => m_ParticleSystem._collisionEnabled; set => m_ParticleSystem._collisionEnabled = value; }
        }

        public EmissionModule emission => new EmissionModule(this);
        public ShapeModule shape => new ShapeModule(this);
        public ColorOverLifetimeModule colorOverLifetime => new ColorOverLifetimeModule(this);
        public SizeOverLifetimeModule sizeOverLifetime => new SizeOverLifetimeModule(this);
        public RotationOverLifetimeModule rotationOverLifetime => new RotationOverLifetimeModule(this);
        public LimitVelocityOverLifetimeModule limitVelocityOverLifetime => new LimitVelocityOverLifetimeModule(this);
        public NoiseModule noise => new NoiseModule(this);
        internal bool _noiseEnabled;
        internal MinMaxCurve _noiseStrength = new MinMaxCurve(1f);
        internal float _noiseFrequency = 0.5f;
        internal MinMaxCurve _noiseScrollSpeed = new MinMaxCurve(0f);
        internal ParticleSystemNoiseQuality _noiseQuality = ParticleSystemNoiseQuality.High;
        public CollisionModule collision => new CollisionModule(this);

        public partial struct MinMaxCurve
        {
            ParticleSystemCurveMode m_Mode;
            float m_CurveMultiplier, m_ConstantMin, m_ConstantMax;
            AnimationCurve m_CurveMin, m_CurveMax;

            public MinMaxCurve(float constant) { m_Mode = ParticleSystemCurveMode.Constant; m_CurveMultiplier = 0f; m_CurveMin = null; m_CurveMax = null; m_ConstantMin = 0f; m_ConstantMax = constant; }
            public MinMaxCurve(float multiplier, AnimationCurve curve) { m_Mode = ParticleSystemCurveMode.Curve; m_CurveMultiplier = multiplier; m_CurveMin = null; m_CurveMax = curve; m_ConstantMin = 0f; m_ConstantMax = 0f; }
            public MinMaxCurve(float multiplier, AnimationCurve min, AnimationCurve max) { m_Mode = ParticleSystemCurveMode.TwoCurves; m_CurveMultiplier = multiplier; m_CurveMin = min; m_CurveMax = max; m_ConstantMin = 0f; m_ConstantMax = 0f; }
            public MinMaxCurve(float min, float max) { m_Mode = ParticleSystemCurveMode.TwoConstants; m_CurveMultiplier = 0f; m_CurveMin = null; m_CurveMax = null; m_ConstantMin = min; m_ConstantMax = max; }

            public ParticleSystemCurveMode mode { get => m_Mode; set => m_Mode = value; }
            public float curveMultiplier { get => m_CurveMultiplier; set => m_CurveMultiplier = value; }
            public AnimationCurve curveMax { get => m_CurveMax; set => m_CurveMax = value; }
            public AnimationCurve curveMin { get => m_CurveMin; set => m_CurveMin = value; }
            public float constantMax { get => m_ConstantMax; set => m_ConstantMax = value; }
            public float constantMin { get => m_ConstantMin; set => m_ConstantMin = value; }
            public float constant { get => m_ConstantMax; set => m_ConstantMax = value; }
            public AnimationCurve curve { get => m_CurveMax; set => m_CurveMax = value; }

            public float Evaluate(float time) => Evaluate(time, 1f);
            public float Evaluate(float time, float lerpFactor)
            {
                switch (m_Mode)
                {
                    case ParticleSystemCurveMode.Constant: return m_ConstantMax;
                    case ParticleSystemCurveMode.TwoConstants: return m_ConstantMin + (m_ConstantMax - m_ConstantMin) * lerpFactor;
                    case ParticleSystemCurveMode.Curve: return m_CurveMax != null ? m_CurveMax.Evaluate(time) * m_CurveMultiplier : 0f;
                    default:
                        float a = m_CurveMin != null ? m_CurveMin.Evaluate(time) : 0f, b = m_CurveMax != null ? m_CurveMax.Evaluate(time) : 0f;
                        return (a + (b - a) * lerpFactor) * m_CurveMultiplier;
                }
            }

            public static implicit operator MinMaxCurve(float constant) => new MinMaxCurve(constant);
        }

        public partial struct MinMaxGradient
        {
            ParticleSystemGradientMode m_Mode;
            Gradient m_GradientMin, m_GradientMax;
            Color m_ColorMin, m_ColorMax;

            public MinMaxGradient(Color color) { m_Mode = ParticleSystemGradientMode.Color; m_GradientMin = null; m_GradientMax = null; m_ColorMin = Color.black; m_ColorMax = color; }
            public MinMaxGradient(Gradient gradient) { m_Mode = ParticleSystemGradientMode.Gradient; m_GradientMin = null; m_GradientMax = gradient; m_ColorMin = Color.black; m_ColorMax = Color.black; }
            public MinMaxGradient(Color min, Color max) { m_Mode = ParticleSystemGradientMode.TwoColors; m_GradientMin = null; m_GradientMax = null; m_ColorMin = min; m_ColorMax = max; }
            public MinMaxGradient(Gradient min, Gradient max) { m_Mode = ParticleSystemGradientMode.TwoGradients; m_GradientMin = min; m_GradientMax = max; m_ColorMin = Color.black; m_ColorMax = Color.black; }

            public ParticleSystemGradientMode mode { get => m_Mode; set => m_Mode = value; }
            public Gradient gradientMax { get => m_GradientMax; set => m_GradientMax = value; }
            public Gradient gradientMin { get => m_GradientMin; set => m_GradientMin = value; }
            public Color colorMax { get => m_ColorMax; set => m_ColorMax = value; }
            public Color colorMin { get => m_ColorMin; set => m_ColorMin = value; }
            public Color color { get => m_ColorMax; set => m_ColorMax = value; }
            public Gradient gradient { get => m_GradientMax; set => m_GradientMax = value; }

            public Color Evaluate(float time) => Evaluate(time, 1f);
            public Color Evaluate(float time, float lerpFactor)
            {
                switch (m_Mode)
                {
                    case ParticleSystemGradientMode.Color: return m_ColorMax;
                    case ParticleSystemGradientMode.TwoColors: return Color.Lerp(m_ColorMin, m_ColorMax, lerpFactor);
                    case ParticleSystemGradientMode.Gradient: return m_GradientMax != null ? m_GradientMax.Evaluate(time) : Color.white;
                    default:
                        Color a = m_GradientMin != null ? m_GradientMin.Evaluate(time) : Color.white, b = m_GradientMax != null ? m_GradientMax.Evaluate(time) : Color.white;
                        return Color.Lerp(a, b, lerpFactor);
                }
            }

            public static implicit operator MinMaxGradient(Color color) => new MinMaxGradient(color);
            public static implicit operator MinMaxGradient(Gradient gradient) => new MinMaxGradient(gradient);
        }

        public partial struct Burst
        {
            float m_Time;
            MinMaxCurve m_Count;
            public Burst(float _time, short _count) { m_Time = _time; m_Count = new MinMaxCurve(_count); }
            public Burst(float _time, short _minCount, short _maxCount) { m_Time = _time; m_Count = new MinMaxCurve(_minCount, _maxCount); }
            public Burst(float _time, MinMaxCurve _count) { m_Time = _time; m_Count = _count; }
            public float time { get => m_Time; set => m_Time = value; }
            public MinMaxCurve count { get => m_Count; set => m_Count = value; }
            public short minCount { get => (short)m_Count.constantMin; set => m_Count.constantMin = value; }
            public short maxCount { get => (short)m_Count.constantMax; set => m_Count.constantMax = value; }
        }
    }

    public sealed partial class ParticleSystemRenderer : Renderer
    {
        public ParticleSystemRenderMode renderMode { get; set; } = ParticleSystemRenderMode.Billboard;
        public float velocityScale { get; set; }
        public float lengthScale { get; set; } = 2f;
        public float cameraVelocityScale { get; set; }
        public float minParticleSize { get; set; }
        public float maxParticleSize { get; set; } = 0.5f;
    }
}
