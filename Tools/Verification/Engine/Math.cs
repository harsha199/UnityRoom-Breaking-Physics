// Stand-in for the UnityEngine maths types, with REAL maths so the kit's code can be executed and tested
// outside Unity. Signatures mirror Unity 6000.3; they are cross-checked against Unity's C# reference source
// by the API audit tool. Not shipped with the kit.
#pragma warning disable CS0660, CS0661, CS1591
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public partial struct Mathf
    {
        public const float PI = 3.14159274f;
        public const float Infinity = float.PositiveInfinity;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;
        public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
        public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
        /// <summary>sRGB to linear, as Unity does it (values above 1 follow the same curve).</summary>
        public static float GammaToLinearSpace(float value)
            => value <= 0.04045f ? value / 12.92f : (float)Math.Pow((value + 0.055) / 1.055, 2.4);
        public static float LinearToGammaSpace(float value)
            => value <= 0.0031308f ? value * 12.92f : (float)(1.055 * Math.Pow(value, 1.0 / 2.4) - 0.055);
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Abs(float f) => Math.Abs(f);
        public static int Abs(int value) => Math.Abs(value);
        public static float Exp(float power) => (float)Math.Exp(power);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Asin(float f) => (float)Math.Asin(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float DeltaAngle(float current, float target) { float d = Repeat(target - current, 360f); return d > 180f ? d - 360f : d; }
        public static float Repeat(float t, float length) => Clamp(t - (float)Math.Floor(t / length) * length, 0f, length);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public readonly float magnitude => (float)Math.Sqrt(x * x + y * y);
        public readonly float sqrMagnitude => x * x + y * y;
        public static Vector2 zero => new Vector2(0f, 0f);
        public static Vector2 one => new Vector2(1f, 1f);
        public static Vector2 right => new Vector2(1f, 0f);
        public static Vector2 up => new Vector2(0f, 1f);
        public static Vector2 down => new Vector2(0f, -1f);
        public readonly Vector2 normalized { get { float m = magnitude; return m > 1e-5f ? new Vector2(x / m, y / m) : zero; } }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { t = Math.Max(0f, Math.Min(1f, t)); return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t); }
        public static Vector2 Min(Vector2 a, Vector2 b) => new Vector2(Math.Min(a.x, b.x), Math.Min(a.y, b.y));
        public static Vector2 Max(Vector2 a, Vector2 b) => new Vector2(Math.Max(a.x, b.x), Math.Max(a.y, b.y));
        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
        public static Vector2 ClampMagnitude(Vector2 vector, float maxLength)
        {
            float m = vector.magnitude;
            return m > maxLength && m > 0f ? vector * (maxLength / m) : vector;
        }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static bool operator ==(Vector2 lhs, Vector2 rhs) => (lhs - rhs).sqrMagnitude < 9.99999944E-11f;
        public static bool operator !=(Vector2 lhs, Vector2 rhs) => !(lhs == rhs);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0f);
        public override readonly string ToString() => $"({x:F3}, {y:F3})";
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0f; }
        public readonly float magnitude => (float)Math.Sqrt(x * x + y * y + z * z);
        public readonly float sqrMagnitude => x * x + y * y + z * z;
        public readonly Vector3 normalized
        {
            get { float m = magnitude; return m > 1E-05f ? this / m : zero; }
        }
        public void Normalize() { this = normalized; }
        public float this[int index]
        {
            readonly get => index == 0 ? x : index == 1 ? y : index == 2 ? z : throw new IndexOutOfRangeException("Invalid Vector3 index!");
            set { if (index == 0) x = value; else if (index == 1) y = value; else if (index == 2) z = value; else throw new IndexOutOfRangeException("Invalid Vector3 index!"); }
        }
        public static Vector3 zero => new Vector3(0f, 0f, 0f);
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 positiveInfinity => new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        public static Vector3 negativeInfinity => new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
        public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static Vector3 back => new Vector3(0f, 0f, -1f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 left => new Vector3(-1f, 0f, 0f);
        public static float Dot(Vector3 lhs, Vector3 rhs) => lhs.x * rhs.x + lhs.y * rhs.y + lhs.z * rhs.z;
        /// <summary>The angle between two directions, in degrees (0 to 180).</summary>
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis) => Angle(from, to) * (Dot(axis, Cross(from, to)) < 0f ? -1f : 1f);
        public static float Angle(Vector3 from, Vector3 to)
        {
            float denominator = (float)Math.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
            if (denominator < 1e-15f) return 0f;
            float dot = Math.Clamp(Dot(from, to) / denominator, -1f, 1f);
            return (float)Math.Acos(dot) * 57.29578f;
        }
        public static Vector3 Cross(Vector3 lhs, Vector3 rhs)
            => new Vector3(lhs.y * rhs.z - lhs.z * rhs.y, lhs.z * rhs.x - lhs.x * rhs.z, lhs.x * rhs.y - lhs.y * rhs.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        public static Vector3 ClampMagnitude(Vector3 vector, float maxLength)
        {
            float m = vector.magnitude;
            return m > maxLength && m > 0f ? vector * (maxLength / m) : vector;
        }
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal)
        {
            float sqr = Dot(planeNormal, planeNormal);
            if (sqr < 1E-15f) return vector;
            return vector - planeNormal * (Dot(vector, planeNormal) / sqr);
        }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 lhs, Vector3 rhs) => (lhs - rhs).sqrMagnitude < 9.99999944E-11f;
        public static bool operator !=(Vector3 lhs, Vector3 rhs) => !(lhs == rhs);
        public override readonly string ToString() => $"({x:F3}, {y:F3}, {z:F3})";
    }

    public struct Vector3Int
    {
        int m_X, m_Y, m_Z;
        public int x { readonly get => m_X; set => m_X = value; }
        public int y { readonly get => m_Y; set => m_Y = value; }
        public int z { readonly get => m_Z; set => m_Z = value; }
        public Vector3Int(int x, int y, int z) { m_X = x; m_Y = y; m_Z = z; }
        public static Vector3Int one => new Vector3Int(1, 1, 1);
        public static Vector3Int zero => new Vector3Int(0, 0, 0);
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);
        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        /// <summary>Angle in degrees between two rotations (Unity returns 0 when they are within float precision).</summary>
        public static float Angle(Quaternion a, Quaternion b)
        {
            float dot = Math.Min(Math.Abs(Dot(a, b)), 1f);
            return dot > 1f - 1E-06f ? 0f : (float)(Math.Acos(dot) * 2.0 * 180.0 / Math.PI);
        }

        public static Quaternion AngleAxis(float angle, Vector3 axis)
        {
            axis = axis.normalized;
            float half = angle * Mathf.Deg2Rad * 0.5f;
            float s = Mathf.Sin(half);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(half));
        }

        /// <summary>The shortest rotation turning 'from' onto 'to' (Unity's Quaternion.FromToRotation).</summary>
        public static Quaternion FromToRotation(Vector3 fromDirection, Vector3 toDirection)
        {
            Vector3 f = fromDirection.normalized, t = toDirection.normalized;
            if (f.sqrMagnitude < 1e-12f || t.sqrMagnitude < 1e-12f) return identity;
            float d = Vector3.Dot(f, t);
            if (d < -0.999999f)
            {
                Vector3 axis = Vector3.Cross(Vector3.right, f);
                if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(Vector3.up, f);
                return AngleAxis(180f, axis);
            }
            Vector3 c = Vector3.Cross(f, t);
            var q = new Quaternion(c.x, c.y, c.z, 1f + d);
            float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        // Unity applies z, then x, then y: q = qY * qX * qZ.
        public static Quaternion Euler(float x, float y, float z)
            => AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);
        public static Quaternion Euler(Vector3 euler) => Euler(euler.x, euler.y, euler.z);

        public static Quaternion Inverse(Quaternion rotation)
        {
            float n = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
            if (n < 1E-12f) return identity;
            return new Quaternion(-rotation.x / n, -rotation.y / n, -rotation.z / n, rotation.w / n);
        }

        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
        {
            Vector3 f = forward.normalized;
            if (f == Vector3.zero) return identity;
            Vector3 r = Vector3.Cross(upwards, f).normalized;
            if (r == Vector3.zero) r = Vector3.Cross(Mathf.Abs(f.y) > 0.99f ? Vector3.forward : Vector3.up, f).normalized;
            if (r == Vector3.zero) r = Vector3.right;
            Vector3 u = Vector3.Cross(f, r);
            return FromBasis(r, u, f);
        }

        /// <summary>Rotation whose matrix has these columns (x, y and z axes).</summary>
        internal static Quaternion FromBasis(Vector3 r, Vector3 u, Vector3 f)
        {
            float m00 = r.x, m01 = u.x, m02 = f.x, m10 = r.y, m11 = u.y, m12 = f.y, m20 = r.z, m21 = u.z, m22 = f.z;
            float trace = m00 + m11 + m22;
            Quaternion q;
            if (trace > 0f)
            {
                float s = Mathf.Sqrt(trace + 1f) * 2f;
                q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s);
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = Mathf.Sqrt(1f + m00 - m11 - m22) * 2f;
                q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }
            else if (m11 > m22)
            {
                float s = Mathf.Sqrt(1f + m11 - m00 - m22) * 2f;
                q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s);
            }
            else
            {
                float s = Mathf.Sqrt(1f + m22 - m00 - m11) * 2f;
                q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s);
            }
            return q;
        }

        public readonly Vector3 eulerAngles
        {
            get
            {
                // Rotation matrix of q = Ry * Rx * Rz.
                float m02 = 2f * (x * z + y * w), m12 = 2f * (y * z - x * w), m22 = 1f - 2f * (x * x + y * y);
                float m10 = 2f * (x * y + z * w), m11 = 1f - 2f * (x * x + z * z);
                float ex = Mathf.Asin(Mathf.Clamp(-m12, -1f, 1f));
                float ey, ez;
                if (Mathf.Abs(m12) < 0.9999f) { ey = Mathf.Atan2(m02, m22); ez = Mathf.Atan2(m10, m11); }
                else { ey = Mathf.Atan2(-(2f * (x * z - y * w)), 1f - 2f * (y * y + z * z)); ez = 0f; }
                return new Vector3(Wrap(ex * Mathf.Rad2Deg), Wrap(ey * Mathf.Rad2Deg), Wrap(ez * Mathf.Rad2Deg));
            }
        }
        static float Wrap(float degrees) { degrees %= 360f; if (degrees < 0f) degrees += 360f; return degrees; }

        /// <summary>Along the shorter way, t held to 0..1, as Unity's.</summary>
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            t = Mathf.Clamp01(t);
            float d = Dot(a, b);
            float sign = d < 0f ? -1f : 1f;
            d = Mathf.Abs(d);
            float wa = 1f - t, wb = t;
            if (d < 0.9995f)
            {
                float angle = (float)Math.Acos(d), s = Mathf.Sin(angle);
                wa = Mathf.Sin((1f - t) * angle) / s;
                wb = Mathf.Sin(t * angle) / s;
            }
            wb *= sign;
            var q = new Quaternion(a.x * wa + b.x * wb, a.y * wa + b.y * wb, a.z * wa + b.z * wb, a.w * wa + b.w * wb);
            float n = Mathf.Sqrt(Dot(q, q));
            return new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        public static Quaternion operator *(Quaternion lhs, Quaternion rhs) => new Quaternion(
            lhs.w * rhs.x + lhs.x * rhs.w + lhs.y * rhs.z - lhs.z * rhs.y,
            lhs.w * rhs.y + lhs.y * rhs.w + lhs.z * rhs.x - lhs.x * rhs.z,
            lhs.w * rhs.z + lhs.z * rhs.w + lhs.x * rhs.y - lhs.y * rhs.x,
            lhs.w * rhs.w - lhs.x * rhs.x - lhs.y * rhs.y - lhs.z * rhs.z);

        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            var q = new Vector3(rotation.x, rotation.y, rotation.z);
            Vector3 t = 2f * Vector3.Cross(q, point);
            return point + rotation.w * t + Vector3.Cross(q, t);
        }
        public override readonly string ToString() => $"({x:F3}, {y:F3}, {z:F3}, {w:F3})";
    }

    public struct Matrix4x4
    {
        // rotation*scale in the 3x3 part, translation in the last column
        internal Vector3 c0, c1, c2, t;
        public static Matrix4x4 TRS(Vector3 pos, Quaternion q, Vector3 s)
            => new Matrix4x4 { c0 = q * new Vector3(s.x, 0f, 0f), c1 = q * new Vector3(0f, s.y, 0f), c2 = q * new Vector3(0f, 0f, s.z), t = pos };
        public static Matrix4x4 identity => TRS(Vector3.zero, Quaternion.identity, Vector3.one);
        // the inverse of TRS (not Unity API; Transform.worldToLocalMatrix uses it): x = S⁻¹·R⁻¹·(y − t)
        internal static Matrix4x4 InverseTRS(Vector3 pos, Quaternion q, Vector3 s)
        {
            Quaternion inv = Quaternion.Inverse(q);
            Vector3 Col(Vector3 axis) { Vector3 v = inv * axis; return new Vector3(Div(v.x, s.x), Div(v.y, s.y), Div(v.z, s.z)); }
            var m = new Matrix4x4 { c0 = Col(new Vector3(1f, 0f, 0f)), c1 = Col(new Vector3(0f, 1f, 0f)), c2 = Col(new Vector3(0f, 0f, 1f)) };
            m.t = -m.MultiplyVector(pos);
            return m;
        }
        static float Div(float a, float b) => Math.Abs(b) > 1e-12f ? a / b : 0f;
        public readonly Vector3 MultiplyPoint3x4(Vector3 point) => c0 * point.x + c1 * point.y + c2 * point.z + t;
        public readonly Vector3 MultiplyVector(Vector3 vector) => c0 * vector.x + c1 * vector.y + c2 * vector.z;
        public static Matrix4x4 operator *(Matrix4x4 lhs, Matrix4x4 rhs)
            => new Matrix4x4 { c0 = lhs.MultiplyVector(rhs.c0), c1 = lhs.MultiplyVector(rhs.c1), c2 = lhs.MultiplyVector(rhs.c2), t = lhs.MultiplyPoint3x4(rhs.t) };
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; a = 1f; }
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color grey => new Color(0.5f, 0.5f, 0.5f, 1f);
        public static Color gray => grey;
        public readonly float maxColorComponent => Math.Max(Math.Max(r, g), b);
        public static Color operator *(Color a, float b) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);
        public static Color operator *(float b, Color a) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);
        public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
        public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
        public static Color clear => new Color(0f, 0f, 0f, 0f);
        public static Color red => new Color(1f, 0f, 0f, 1f);
        public static Color green => new Color(0f, 1f, 0f, 1f);
        public static Color blue => new Color(0f, 0f, 1f, 1f);
        public static Color cyan => new Color(0f, 1f, 1f, 1f);
        public static Color magenta => new Color(1f, 0f, 1f, 1f);
        public static Color yellow => new Color(1f, 0.921568632f, 0.0156862754f, 1f);
        public readonly Color linear => new Color(Mathf.GammaToLinearSpace(r), Mathf.GammaToLinearSpace(g), Mathf.GammaToLinearSpace(b), a);
        public readonly Color gamma => new Color(Mathf.LinearToGammaSpace(r), Mathf.LinearToGammaSpace(g), Mathf.LinearToGammaSpace(b), a);
        // Like Unity's: equal when every component is within a hair (it compares them as a Vector4).
        public static bool operator ==(Color lhs, Color rhs)
            => Math.Abs(lhs.r - rhs.r) + Math.Abs(lhs.g - rhs.g) + Math.Abs(lhs.b - rhs.b) + Math.Abs(lhs.a - rhs.a) < 1e-5f;
        public static bool operator !=(Color lhs, Color rhs) => !(lhs == rhs);
        public override bool Equals(object other) => other is Color c && r.Equals(c.r) && g.Equals(c.g) && b.Equals(c.b) && a.Equals(c.a);
        public override int GetHashCode() => HashCode.Combine(r, g, b, a);
        public static Color Lerp(Color a, Color b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }
        public override string ToString() => $"RGBA({r:0.000}, {g:0.000}, {b:0.000}, {a:0.000})";
    }

    public struct Bounds
    {
        Vector3 m_Center, m_Extents;
        public Bounds(Vector3 center, Vector3 size) { m_Center = center; m_Extents = size * 0.5f; }
        public Vector3 center { readonly get => m_Center; set => m_Center = value; }
        public Vector3 size { readonly get => m_Extents * 2f; set => m_Extents = value * 0.5f; }
        public Vector3 extents { readonly get => m_Extents; set => m_Extents = value; }
        public Vector3 min { readonly get => m_Center - m_Extents; set => SetMinMax(value, max); }
        public Vector3 max { readonly get => m_Center + m_Extents; set => SetMinMax(min, value); }
        public void SetMinMax(Vector3 min, Vector3 max) { m_Extents = (max - min) * 0.5f; m_Center = min + m_Extents; }
        public void Encapsulate(Vector3 point)
        {
            Vector3 lo = min, hi = max;
            SetMinMax(new Vector3(Math.Min(lo.x, point.x), Math.Min(lo.y, point.y), Math.Min(lo.z, point.z)),
                      new Vector3(Math.Max(hi.x, point.x), Math.Max(hi.y, point.y), Math.Max(hi.z, point.z)));
        }
        public void Encapsulate(Bounds bounds) { Encapsulate(bounds.min); Encapsulate(bounds.max); }
        public void Expand(float amount) { amount *= 0.5f; m_Extents += new Vector3(amount, amount, amount); }
        public readonly bool Intersects(Bounds bounds)
            => min.x <= bounds.max.x && max.x >= bounds.min.x && min.y <= bounds.max.y && max.y >= bounds.min.y && min.z <= bounds.max.z && max.z >= bounds.min.z;
        public readonly Vector3 ClosestPoint(Vector3 p) => new Vector3(Mathf.Clamp(p.x, min.x, max.x), Mathf.Clamp(p.y, min.y, max.y), Mathf.Clamp(p.z, min.z, max.z));
        public readonly bool IntersectRay(Ray ray, out float distance)
        {
            float enter = 0f, leave = float.PositiveInfinity;
            distance = 0f;
            for (int k = 0; k < 3; k++)
            {
                float o = ray.origin[k], d = ray.direction[k], lo = min[k], hi = max[k];
                if (Mathf.Abs(d) < 1e-9f) { if (o < lo || o > hi) return false; continue; }
                float a = (lo - o) / d, b = (hi - o) / d;
                enter = Mathf.Max(enter, Mathf.Min(a, b));
                leave = Mathf.Min(leave, Mathf.Max(a, b));
            }
            distance = enter;
            return enter <= leave;
        }
        public readonly bool Contains(Vector3 point)
            => point.x >= min.x && point.x <= max.x && point.y >= min.y && point.y <= max.y && point.z >= min.z && point.z <= max.z;
    }

    public struct Ray
    {
        Vector3 m_Origin, m_Direction;
        public Ray(Vector3 origin, Vector3 direction) { m_Origin = origin; m_Direction = direction.normalized; }
        public Vector3 origin { readonly get => m_Origin; set => m_Origin = value; }
        public Vector3 direction { readonly get => m_Direction; set => m_Direction = value.normalized; }
        public readonly Vector3 GetPoint(float distance) => m_Origin + m_Direction * distance;
    }

    public struct Rect
    {
        float m_X, m_Y, m_W, m_H;
        public Rect(float x, float y, float width, float height) { m_X = x; m_Y = y; m_W = width; m_H = height; }
        public float x { readonly get => m_X; set => m_X = value; }
        public float y { readonly get => m_Y; set => m_Y = value; }
        public float width { readonly get => m_W; set => m_W = value; }
        public float height { readonly get => m_H; set => m_H = value; }
        public Rect(Vector2 position, Vector2 size) { m_X = position.x; m_Y = position.y; m_W = size.x; m_H = size.y; }
        public Vector2 center => new Vector2(m_X + m_W * 0.5f, m_Y + m_H * 0.5f);
        public bool Contains(Vector2 p) => p.x >= xMin && p.x < xMin + System.Math.Abs(m_W) && p.y >= System.Math.Min(m_Y, m_Y + m_H) && p.y < System.Math.Max(m_Y, m_Y + m_H);
        public static bool operator ==(Rect lhs, Rect rhs) => lhs.m_X == rhs.m_X && lhs.m_Y == rhs.m_Y && lhs.m_W == rhs.m_W && lhs.m_H == rhs.m_H;
        public static bool operator !=(Rect lhs, Rect rhs) => !(lhs == rhs);
        public override bool Equals(object other) => other is Rect r && this == r;
        public override int GetHashCode() => System.HashCode.Combine(m_X, m_Y, m_W, m_H);
        public float xMin => System.Math.Min(m_X, m_X + m_W);
        public float xMax => System.Math.Max(m_X, m_X + m_W);
        public float yMin => System.Math.Min(m_Y, m_Y + m_H);
        public float yMax => System.Math.Max(m_Y, m_Y + m_H);
        // Unity: true if the rectangles overlap (touching edges don't count)
        public bool Overlaps(Rect other) => other.xMax > xMin && other.xMin < xMax && other.yMax > yMin && other.yMin < yMax;
    }

    public struct Keyframe
    {
        float m_Time, m_Value;
        public Keyframe(float time, float value) { m_Time = time; m_Value = value; }
        public float time { readonly get => m_Time; set => m_Time = value; }
        public float value { readonly get => m_Value; set => m_Value = value; }
    }

    public class AnimationCurve
    {
        readonly List<Keyframe> _keys = new List<Keyframe>();
        bool _linear;
        public AnimationCurve(params Keyframe[] keys) { _keys.AddRange(keys); }
        public AnimationCurve() { }
        public int length => _keys.Count;
        public Keyframe this[int index] => _keys[index];
        public Keyframe[] keys { get => _keys.ToArray(); set { _keys.Clear(); _keys.AddRange(value); } }
        public int AddKey(float time, float value)
        {
            int at = 0;
            while (at < _keys.Count && _keys[at].time < time) at++;
            _keys.Insert(at, new Keyframe(time, value));
            return at;
        }
        /// <summary>Hermite interpolation with flat tangents at the keys (what EaseInOut creates), or straight lines.</summary>
        public float Evaluate(float time)
        {
            if (_keys.Count == 0) return 0f;
            if (time <= _keys[0].time) return _keys[0].value;
            if (time >= _keys[_keys.Count - 1].time) return _keys[_keys.Count - 1].value;
            for (int i = 0; i < _keys.Count - 1; i++)
            {
                Keyframe a = _keys[i], b = _keys[i + 1];
                if (time > b.time) continue;
                float s = (time - a.time) / (b.time - a.time);
                float w = _linear ? s : s * s * (3f - 2f * s);
                return a.value + (b.value - a.value) * w;
            }
            return _keys[_keys.Count - 1].value;
        }
        public static AnimationCurve EaseInOut(float timeStart, float valueStart, float timeEnd, float valueEnd)
            => new AnimationCurve(new Keyframe(timeStart, valueStart), new Keyframe(timeEnd, valueEnd));
        public static AnimationCurve Linear(float timeStart, float valueStart, float timeEnd, float valueEnd)
            => new AnimationCurve(new Keyframe(timeStart, valueStart), new Keyframe(timeEnd, valueEnd)) { _linear = true };
    }

    public static class Random
    {
        static System.Random s_rng = new System.Random(12345);
        public static void InitState(int seed) { s_rng = new System.Random(seed); }
        public static float value => (float)s_rng.NextDouble();
        public static float Range(float minInclusive, float maxInclusive) => minInclusive + (maxInclusive - minInclusive) * (float)s_rng.NextDouble();
        public static int Range(int minInclusive, int maxExclusive) => maxExclusive <= minInclusive ? minInclusive : s_rng.Next(minInclusive, maxExclusive);
        public static Vector3 insideUnitSphere
        {
            get
            {
                while (true)
                {
                    var v = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f));
                    if (v.sqrMagnitude <= 1f) return v;
                }
            }
        }
        public static Vector3 onUnitSphere
        {
            get
            {
                while (true)
                {
                    Vector3 v = insideUnitSphere;
                    if (v.sqrMagnitude > 1E-4f) return v.normalized;
                }
            }
        }
    }
}
