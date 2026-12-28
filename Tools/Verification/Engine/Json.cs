using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace UnityEngine
{
    /// <summary>
    /// Stand-in for Unity's JsonUtility, following its rules: it reads and writes fields only (public,
    /// or marked [SerializeField]; never static, const, readonly or [NonSerialized]); nested custom
    /// classes and structs are written only when they are [Serializable]; Unity's own structs (Vector3...)
    /// are written as their fields; arrays and List&lt;T&gt; work, dictionaries do not; enums are numbers;
    /// a key missing from the document keeps the field's default; the root must be an object; malformed
    /// JSON throws ArgumentException.
    /// </summary>
    public static class JsonUtility
    {
        public static T FromJson<T>(string json) => (T)FromJson(json, typeof(T));

        public static object FromJson(string json, Type type)
        {
            if (string.IsNullOrEmpty(json)) return null;
            if (type == null) throw new ArgumentNullException(nameof(type));
            if (type.IsPrimitive || type == typeof(string) || type.IsArray || typeof(Object).IsAssignableFrom(type))
                throw new ArgumentException("Cannot deserialize JSON to new instances of type '" + type.Name + ".'");
            object parsed = new Parser(json).ParseDocument();
            if (!(parsed is Dictionary<string, object> obj)) throw new ArgumentException("JSON parse error: The document root must be an object.");
            object instance = Activator.CreateInstance(type, true);
            Fill(instance, type, obj);
            return instance;
        }

        public static void FromJsonOverwrite(string json, object objectToOverwrite)
        {
            if (string.IsNullOrEmpty(json)) return;
            if (objectToOverwrite == null) throw new ArgumentNullException(nameof(objectToOverwrite));
            object parsed = new Parser(json).ParseDocument();
            if (!(parsed is Dictionary<string, object> obj)) throw new ArgumentException("JSON parse error: The document root must be an object.");
            Fill(objectToOverwrite, objectToOverwrite.GetType(), obj);
        }

        public static string ToJson(object obj) => ToJson(obj, false);

        public static string ToJson(object obj, bool prettyPrint)
        {
            if (obj == null) return "";
            var sb = new StringBuilder();
            WriteObject(sb, obj, obj.GetType(), prettyPrint, 0);
            return sb.ToString();
        }

        // ---- reflection ----

        static IEnumerable<FieldInfo> SerializedFields(Type type)
        {
            var chain = new List<Type>();
            for (Type t = type; t != null && t != typeof(object) && t != typeof(Object) && t != typeof(ScriptableObject) && t != typeof(ValueType); t = t.BaseType)
                chain.Insert(0, t);
            foreach (Type t in chain)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsInitOnly || f.IsLiteral || f.IsNotSerialized) continue;
                    if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                    if (!Supported(f.FieldType)) continue;
                    yield return f;
                }
        }

        static bool IsUnityStruct(Type t) => t.IsValueType && !t.IsPrimitive && !t.IsEnum && t.Namespace == "UnityEngine";

        static bool Supported(Type t)
        {
            if (t.IsPrimitive || t == typeof(string) || t.IsEnum) return t != typeof(IntPtr) && t != typeof(UIntPtr);
            if (t.IsArray) return t.GetArrayRank() == 1 && !t.GetElementType().IsArray && Supported(t.GetElementType());
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return Supported(t.GetGenericArguments()[0]);
            if (typeof(IDictionary).IsAssignableFrom(t)) return false;
            if (IsUnityStruct(t)) return true;
            if (typeof(Object).IsAssignableFrom(t)) return false; // object references are written as instance ids in Unity; not modelled
            return t.IsSerializable && !t.IsAbstract && !t.IsInterface && !t.IsGenericType;
        }

        static void Fill(object target, Type type, Dictionary<string, object> obj)
        {
            foreach (FieldInfo f in SerializedFields(type))
            {
                if (!obj.TryGetValue(f.Name, out object value)) continue;
                f.SetValue(target, Convert(value, f.FieldType, f.GetValue(target)));
            }
        }

        static object Convert(object value, Type t, object current)
        {
            if (t == typeof(string)) return value is string s ? s : value == null ? "" : System.Convert.ToString(value, CultureInfo.InvariantCulture);
            if (t == typeof(bool)) return value is bool b ? b : value is double d0 && d0 != 0;
            if (t.IsEnum) return Enum.ToObject(t, value is double de ? (long)de : 0L);
            if (t.IsPrimitive) return System.Convert.ChangeType(value is double d ? d : value is bool bb ? (bb ? 1.0 : 0.0) : 0.0, t, CultureInfo.InvariantCulture);
            if (t.IsArray)
            {
                Type e = t.GetElementType();
                var list = value as List<object> ?? new List<object>();
                Array a = Array.CreateInstance(e, list.Count);
                for (int i = 0; i < list.Count; i++) a.SetValue(Convert(list[i], e, e.IsValueType ? Activator.CreateInstance(e) : null), i);
                return a;
            }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
            {
                Type e = t.GetGenericArguments()[0];
                var l = (IList)Activator.CreateInstance(t);
                foreach (object item in value as List<object> ?? new List<object>()) l.Add(Convert(item, e, e.IsValueType ? Activator.CreateInstance(e) : null));
                return l;
            }
            object instance = current ?? Activator.CreateInstance(t, true);
            if (value is Dictionary<string, object> o) Fill(instance, t, o);
            return instance;
        }

        // ---- writing ----

        static void WriteValue(StringBuilder sb, object v, Type t, bool pretty, int depth)
        {
            if (t == typeof(string)) { WriteString(sb, (string)v ?? ""); return; }
            if (t == typeof(bool)) { sb.Append((bool)v ? "true" : "false"); return; }
            if (t.IsEnum) { sb.Append(System.Convert.ToInt64(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return; }
            if (t == typeof(float)) { sb.Append(((float)v).ToString("R", CultureInfo.InvariantCulture)); return; }
            if (t == typeof(double)) { sb.Append(((double)v).ToString("R", CultureInfo.InvariantCulture)); return; }
            if (t.IsPrimitive) { sb.Append(System.Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
            if (t.IsArray || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)))
            {
                Type e = t.IsArray ? t.GetElementType() : t.GetGenericArguments()[0];
                sb.Append('[');
                bool first = true;
                if (v != null)
                    foreach (object item in (IEnumerable)v)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Newline(sb, pretty, depth + 1);
                        WriteValue(sb, item, e, pretty, depth + 1);
                    }
                if (!first) Newline(sb, pretty, depth);
                sb.Append(']');
                return;
            }
            WriteObject(sb, v ?? Activator.CreateInstance(t, true), t, pretty, depth);
        }

        static void WriteObject(StringBuilder sb, object obj, Type type, bool pretty, int depth)
        {
            sb.Append('{');
            bool first = true;
            foreach (FieldInfo f in SerializedFields(type))
            {
                if (!first) sb.Append(',');
                first = false;
                Newline(sb, pretty, depth + 1);
                WriteString(sb, f.Name);
                sb.Append(pretty ? ": " : ":");
                WriteValue(sb, f.GetValue(obj), f.FieldType, pretty, depth + 1);
            }
            if (!first) Newline(sb, pretty, depth);
            sb.Append('}');
        }

        static void Newline(StringBuilder sb, bool pretty, int depth)
        {
            if (!pretty) return;
            sb.Append('\n');
            sb.Append(' ', depth * 4);
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            sb.Append('"');
        }

        // ---- parsing: objects become Dictionary<string, object>, arrays List<object>, numbers double ----

        sealed class Parser
        {
            readonly string s;
            int i;
            public Parser(string text) { s = text; }

            ArgumentException Error(string what) => new ArgumentException("JSON parse error: " + what + " (at character " + i + ").");

            public object ParseDocument()
            {
                object v = Value(0);
                Skip();
                if (i != s.Length) throw Error("Unexpected text after the root value");
                return v;
            }

            void Skip() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

            object Value(int depth)
            {
                if (depth > 64) throw Error("Nesting too deep");
                Skip();
                if (i >= s.Length) throw Error("The document ended early");
                char c = s[i];
                if (c == '{') return Obj(depth);
                if (c == '[') return Arr(depth);
                if (c == '"') return Str();
                if (c == '-' || (c >= '0' && c <= '9')) return Num();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                throw Error("Invalid value");
            }

            bool Word(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
                i += w.Length;
                return true;
            }

            Dictionary<string, object> Obj(int depth)
            {
                var d = new Dictionary<string, object>();
                i++;
                Skip();
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Skip();
                    if (i >= s.Length || s[i] != '"') throw Error("Missing a name for object member");
                    string key = Str();
                    Skip();
                    if (i >= s.Length || s[i] != ':') throw Error("Missing a colon after a name of object member");
                    i++;
                    d[key] = Value(depth + 1);
                    Skip();
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return d; }
                    throw Error("Missing a comma or '}' after an object member");
                }
            }

            List<object> Arr(int depth)
            {
                var l = new List<object>();
                i++;
                Skip();
                if (i < s.Length && s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(depth + 1));
                    Skip();
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return l; }
                    throw Error("Missing a comma or ']' after an array element");
                }
            }

            string Str()
            {
                var sb = new StringBuilder();
                i++;
                while (true)
                {
                    if (i >= s.Length) throw Error("Missing a closing quotation mark in string");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (i >= s.Length) throw Error("Invalid escape character in string");
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                throw Error("Incorrect hex digit after \\u escape in string");
                            sb.Append((char)code);
                            i += 4;
                            break;
                        default: throw Error("Invalid escape character in string");
                    }
                }
            }

            double Num()
            {
                int start = i;
                if (s[i] == '-') i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
                if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    throw Error("Invalid number");
                return v;
            }
        }
    }

    /// <summary>Stand-in for a text file imported as an asset (.json, .txt, .bytes...).</summary>
    public class TextAsset : Object
    {
        readonly string _text;
        public TextAsset() : this("") { }
        public TextAsset(string text) { _text = text ?? ""; }
        public string text => _text;
        public byte[] bytes => Encoding.UTF8.GetBytes(_text);
        public long dataSize => bytes.LongLength;
        public override string ToString() => _text;
    }
}
