// Stand-ins added for the v3 "impact feel" systems: more Mathf, PlayerPrefs, Gradient, TrailRenderer and gamepad
// rumble. Each behaves the way Unity's documentation describes, as far as the kit relies on it. Not shipped with the kit.
#pragma warning disable CS1591, CS0649
using System;
using System.Collections.Generic;
using FakeUnity;

namespace UnityEngine
{
    public partial struct Mathf
    {
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Log(float f) => (float)Math.Log(f);
        public static float Log10(float f) => (float)Math.Log10(f);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static float Acos(float f) => (float)Math.Acos(f);
        public static float Atan(float f) => (float)Math.Atan(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f; // Unity returns 1 for zero
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float InverseLerp(float a, float b, float value) => a != b ? Clamp01((value - a) / (b - a)) : 0f;
        public static float SmoothStep(float from, float to, float t) { t = Clamp01(t); t = -2f * t * t * t + 3f * t * t; return to * t + from * (1f - t); }
        public static float MoveTowards(float current, float target, float maxDelta)
            => Math.Abs(target - current) <= maxDelta ? target : current + Math.Sign(target - current) * maxDelta;
        public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed, float deltaTime)
        {
            smoothTime = Math.Max(0.0001f, smoothTime);
            float omega = 2f / smoothTime, x = omega * deltaTime, exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float change = current - target, original = target, most = maxSpeed * smoothTime;
            change = Clamp(change, -most, most);
            target = current - change;
            float temp = (currentVelocity + omega * change) * deltaTime;
            currentVelocity = (currentVelocity - omega * temp) * exp;
            float output = target + (change + temp) * exp;
            if (original - current > 0f == output > original) { output = original; currentVelocity = (output - original) / deltaTime; }
            return output;
        }
        public static bool Approximately(float a, float b)
            => Math.Abs(b - a) < Math.Max(1E-06f * Math.Max(Math.Abs(a), Math.Abs(b)), float.Epsilon * 8f);

        /// <summary>2D gradient noise in about 0..1 (Unity's is "may slightly exceed 0..1"). Smooth and repeatable.</summary>
        public static float PerlinNoise(float x, float y) => Clamp01(0.5f + 0.5f * Perlin.Noise(x, y) * 1.41f);
    }

    /// <summary>Ken Perlin's improved noise, 2D.</summary>
    static class Perlin
    {
        static readonly int[] P = Build();
        static int[] Build()
        {
            var rng = new System.Random(1337);
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            for (int i = 255; i > 0; i--) { int j = rng.Next(i + 1); (p[i], p[j]) = (p[j], p[i]); }
            var table = new int[512];
            for (int i = 0; i < 512; i++) table[i] = p[i & 255];
            return table;
        }
        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
        static float Grad(int hash, float x, float y)
        {
            switch (hash & 7)
            {
                case 0: return x + y; case 1: return -x + y; case 2: return x - y; case 3: return -x - y;
                case 4: return x; case 5: return -x; case 6: return y; default: return -y;
            }
        }
        public static float Noise(float x, float y)
        {
            int xi = (int)Math.Floor(x) & 255, yi = (int)Math.Floor(y) & 255;
            float xf = x - (float)Math.Floor(x), yf = y - (float)Math.Floor(y);
            float u = Fade(xf), v = Fade(yf);
            int aa = P[P[xi] + yi], ab = P[P[xi] + yi + 1], ba = P[P[xi + 1] + yi], bb = P[P[xi + 1] + yi + 1];
            float x1 = Grad(aa, xf, yf) + (Grad(ba, xf - 1f, yf) - Grad(aa, xf, yf)) * u;
            float x2 = Grad(ab, xf, yf - 1f) + (Grad(bb, xf - 1f, yf - 1f) - Grad(ab, xf, yf - 1f)) * u;
            return (x1 + (x2 - x1) * v) * 0.7071f;
        }
    }

    /// <summary>In-memory PlayerPrefs, emptied by Sim.Reset.</summary>
    public class PlayerPrefs
    {
        static readonly Dictionary<string, object> s_values = new Dictionary<string, object>();
        static PlayerPrefs() { Sim.OnReset(() => s_values.Clear()); }
        internal static void Touch() { }
        public static void SetFloat(string key, float value) => s_values[key] = value;
        public static float GetFloat(string key) => GetFloat(key, 0f);
        public static float GetFloat(string key, float defaultValue) => s_values.TryGetValue(key, out object v) && v is float f ? f : defaultValue;
        public static void SetInt(string key, int value) => s_values[key] = value;
        public static int GetInt(string key) => GetInt(key, 0);
        public static int GetInt(string key, int defaultValue) => s_values.TryGetValue(key, out object v) && v is int i ? i : defaultValue;
        public static bool HasKey(string key) => s_values.ContainsKey(key);
        public static void DeleteKey(string key) => s_values.Remove(key);
        public static void Save() { }
    }

    public struct GradientColorKey { public Color color; public float time; public GradientColorKey(Color col, float time) { color = col; this.time = time; } }
    public struct GradientAlphaKey { public float alpha; public float time; public GradientAlphaKey(float alpha, float time) { this.alpha = alpha; this.time = time; } }

    public class Gradient
    {
        GradientColorKey[] _colors = { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) };
        GradientAlphaKey[] _alphas = { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) };
        public GradientColorKey[] colorKeys { get => (GradientColorKey[])_colors.Clone(); set => _colors = (GradientColorKey[])value.Clone(); }
        public GradientAlphaKey[] alphaKeys { get => (GradientAlphaKey[])_alphas.Clone(); set => _alphas = (GradientAlphaKey[])value.Clone(); }
        public void SetKeys(GradientColorKey[] colorKeys, GradientAlphaKey[] alphaKeys)
        {
            if (colorKeys.Length > 8 || alphaKeys.Length > 8) Sim.Errors.Add("Gradient: more than 8 keys is not supported.");
            _colors = (GradientColorKey[])colorKeys.Clone();
            _alphas = (GradientAlphaKey[])alphaKeys.Clone();
        }
        public Color Evaluate(float time)
        {
            Color c = Sample(_colors, time);
            float a = SampleAlpha(_alphas, time);
            return new Color(c.r, c.g, c.b, a);
        }
        static Color Sample(GradientColorKey[] keys, float t)
        {
            if (keys.Length == 0) return Color.white;
            if (t <= keys[0].time) return keys[0].color;
            for (int i = 0; i < keys.Length - 1; i++)
                if (t <= keys[i + 1].time)
                {
                    float s = (t - keys[i].time) / Math.Max(1e-6f, keys[i + 1].time - keys[i].time);
                    Color a = keys[i].color, b = keys[i + 1].color;
                    return new Color(a.r + (b.r - a.r) * s, a.g + (b.g - a.g) * s, a.b + (b.b - a.b) * s, 1f);
                }
            return keys[keys.Length - 1].color;
        }
        static float SampleAlpha(GradientAlphaKey[] keys, float t)
        {
            if (keys.Length == 0) return 1f;
            if (t <= keys[0].time) return keys[0].alpha;
            for (int i = 0; i < keys.Length - 1; i++)
                if (t <= keys[i + 1].time)
                {
                    float s = (t - keys[i].time) / Math.Max(1e-6f, keys[i + 1].time - keys[i].time);
                    return keys[i].alpha + (keys[i + 1].alpha - keys[i].alpha) * s;
                }
            return keys[keys.Length - 1].alpha;
        }
    }

    public enum LineAlignment { View = 0, TransformZ = 1 }

    /// <summary>Records whether it is laying down a trail; draws nothing.</summary>
    public sealed class TrailRenderer : Renderer
    {
        public float time { get; set; } = 5f;
        public float widthMultiplier { get; set; } = 1f;
        public AnimationCurve widthCurve { get; set; } = AnimationCurve.Linear(0f, 1f, 1f, 1f);
        public Gradient colorGradient { get; set; } = new Gradient();
        public float minVertexDistance { get; set; } = 0.1f;
        public int numCapVertices { get; set; }
        public int numCornerVertices { get; set; }
        public bool autodestruct { get; set; }
        public bool emitting { get; set; } = true;
        public LineAlignment alignment { get; set; }
        [NoClone] internal float _ageOfNewestPoint = float.PositiveInfinity;
        [NoClone] internal int _clears;
        public int positionCount => _ageOfNewestPoint < time ? 2 : 0;
        public void Clear() { _clears++; _ageOfNewestPoint = float.PositiveInfinity; }

        static readonly List<TrailRenderer> s_all = new List<TrailRenderer>();
        static TrailRenderer() { Sim.OnReset(() => s_all.Clear()); }
        internal override void OnAttached() { s_all.Add(this); }

        /// <summary>Points age with game time (a trail freezes with Time.timeScale = 0, as in Unity).</summary>
        internal static void TickAll(float dt)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                TrailRenderer t = s_all[i];
                if (t._destroyed) { s_all.RemoveAt(i); continue; }
                if (t.emitting && t.enabled && t.gameObject.activeInHierarchy) t._ageOfNewestPoint = 0f;
                else t._ageOfNewestPoint += dt;
            }
        }
    }
}

namespace UnityEngine.Rendering
{
    public enum ShadowCastingMode { Off = 0, On = 1, TwoSided = 2, ShadowsOnly = 3 }
    public enum ReflectionProbeUsage { Off = 0, BlendProbes = 1, BlendProbesAndSkybox = 2, Simple = 3 }
}

namespace UnityEngine.InputSystem
{
    /// <summary>A connected gamepad. Records rumble requests.</summary>
    public class Gamepad : InputDevice
    {
        internal static Gamepad s_current;
        public static Gamepad current => s_current;
        public Controls.DpadControl dpad { get; } = new Controls.DpadControl();
        public Controls.ButtonControl buttonSouth { get; } = new Controls.ButtonControl();
        public Controls.ButtonControl buttonEast { get; } = new Controls.ButtonControl();
        public Controls.ButtonControl leftShoulder { get; } = new Controls.ButtonControl();
        public Controls.ButtonControl rightShoulder { get; } = new Controls.ButtonControl();
        public Controls.ButtonControl startButton { get; } = new Controls.ButtonControl();
        public float LowMotor { get; private set; }
        public float HighMotor { get; private set; }
        public int MotorCalls { get; private set; }
        public bool HapticsPaused { get; private set; }
        public virtual void SetMotorSpeeds(float lowFrequency, float highFrequency)
        {
            LowMotor = Mathf.Clamp01(lowFrequency); HighMotor = Mathf.Clamp01(highFrequency); MotorCalls++;
        }
        public virtual void PauseHaptics() { HapticsPaused = true; }
        public virtual void ResumeHaptics() { HapticsPaused = false; }
        public virtual void ResetHaptics() { LowMotor = 0f; HighMotor = 0f; HapticsPaused = false; }
    }
}

namespace UnityEngine.Profiling
{
    public static class Profiler { public static long GetTotalAllocatedMemoryLong() => System.GC.GetTotalMemory(false); public static long GetRuntimeMemorySizeLong(UnityEngine.Object o) => 0; }
}

namespace UnityEngine
{
    public enum LogType { Error, Assert, Warning, Log, Exception }
}

namespace UnityEngine.Rendering
{
    public sealed class DebugManager
    {
        public static DebugManager instance { get; } = new DebugManager();
        public bool enableRuntimeUI { get; set; } = true;
    }
}
