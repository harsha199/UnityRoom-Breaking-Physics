// Stand-in for the UnityEngine object model: GameObjects, Components, Transforms, the MonoBehaviour lifecycle
// and Instantiate/Destroy. Functional (not just signatures) so the kit's code can run outside Unity.
// Simplified where the kit doesn't care. Not shipped with the kit.
#pragma warning disable CS0660, CS0661, CS0067, CS1591, CS0649
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using FakeUnity;

[assembly: InternalsVisibleTo("FakeUnityEditor")]
[assembly: InternalsVisibleTo("Tests")]

namespace FakeUnity
{
    /// <summary>Marks engine-side fields that describe identity or runtime state and must not be copied by Instantiate.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NoCloneAttribute : Attribute { }

    /// <summary>Stand-in for the object in ProjectSettings/DynamicsManager.asset. Unity's Physics settings inspector edits
    /// "m_SolverType" (Modules/PhysicsEditor/PhysicsManagerInspector.cs): 0 = Projected Gauss-Seidel, 1 = Temporal Gauss-Seidel.</summary>
    public sealed class DynamicsManagerAsset : UnityEngine.Object
    {
        [UnityEngine.SerializeField] int m_SolverType;
        public int SolverType => m_SolverType;
    }

    /// <summary>Controls the simulation: play mode, frames, logs. This is test scaffolding, not a Unity API.</summary>
    public static class Sim
    {
        /// <summary>The thread the tests run on: Unity's main thread.</summary>
        public static readonly int MainThreadId = Environment.CurrentManagedThreadId;
        public static bool PlayMode { get; private set; }
        /// <summary>Test hook: how many times Object.Instantiate has run (a pool should stop making things once warm).</summary>
        public static int InstantiateCount;
        /// <summary>True (the Editor's behaviour): GetComponent with no match returns a fake null instead of a real null.</summary>
        public static bool EditorFakeNull = true;
        /// <summary>True (PhysX's behaviour): AddForce/AddTorque change velocity at the next simulation step, not at once.</summary>
        public static bool DeferredImpulses = true;

        /// <summary>A simulation step: every body takes the forces and impulses that were added since the last one.</summary>
        public static void SimulateStep()
        {
            foreach (UnityEngine.GameObject go in Scene.ToArray())
                if (!go._destroyed)
                    foreach (UnityEngine.Component c in go._components)
                        if (c is UnityEngine.Rigidbody rb && !rb._destroyed) rb.ApplyPending();
        }
        public static bool Mobile;
        public static int ScreenWidth = 1920, ScreenHeight = 1080;
        public static UnityEngine.Rect? SafeAreaOverride;
        /// <summary>What SystemInfo reports; tests set these to pretend to be a particular device. The default is a mid-range computer, which Auto graphics puts at High, the level every 4.0 and 4.1 test assumes.</summary>
        public static int SystemMemoryMB = 6144, GraphicsMemoryMB = 4096, ProcessorCount = 8;
        public static string DeviceModel = "";
        /// <summary>Game time (scaled by Time.timeScale) and real time, as Unity keeps them.</summary>
        public static float TimeNow, DeltaTime = 1f / 60f, FixedDeltaTime = 0.02f;
        public static float UnscaledNow, UnscaledDeltaTime = 1f / 60f, TimeScale = 1f;
        public static int FrameCount;
        /// <summary>Fixed (physics) steps taken so far, and game time not yet covered by one.</summary>
        public static int FixedSteps;
        static float s_fixedBacklog;
        /// <summary>True while FixedUpdate runs (Time.deltaTime then reads the physics step, as in Unity).</summary>
        internal static bool InFixedStep;
        /// <summary>Unity's Time.maximumDeltaTime default: a long frame is cut down to this much game time.</summary>
        public const float MaximumDeltaTime = 1f / 3f;
        /// <summary>Time.maximumDeltaTime as the game has set it.</summary>
        public static float MaxDeltaTime = MaximumDeltaTime;
        /// <summary>What Debug.isDebugBuild reports: true in the editor and development builds.</summary>
        public static bool DebugBuild = true;
        public static readonly List<string> Logs = new List<string>();
        public static readonly List<string> Warnings = new List<string>();
        public static readonly List<string> Errors = new List<string>();
        public static readonly string[] Layers = new string[32];
        public static readonly bool[,] IgnoredLayerPairs = new bool[32, 32];
        public static readonly UnityEngine.Object TagManager = new UnityEngine.Object { name = "TagManager" };
        /// <summary>ProjectSettings/DynamicsManager.asset: Unity's Physics settings, with the solver type its inspector edits.</summary>
        public static UnityEngine.Object DynamicsManager = new DynamicsManagerAsset { name = "PhysicsManager" };

        internal static readonly List<UnityEngine.GameObject> Scene = new List<UnityEngine.GameObject>();
        internal static int Suppress;
        internal static int Sequence;
        static readonly List<UnityEngine.Object> s_destroyQueue = new List<UnityEngine.Object>();
        static readonly List<Action> s_resetHooks = new List<Action>();

        internal static void OnReset(Action hook) => s_resetHooks.Add(hook);

        /// <summary>Back to an empty project in edit mode.</summary>
        public static void Reset()
        {
            PlayMode = false; Mobile = false; TimeNow = 0f; DeltaTime = 1f / 60f; FixedDeltaTime = 0.02f; FrameCount = 0;
            FixedSteps = 0; s_fixedBacklog = 0f; InFixedStep = false;
            UnscaledNow = 0f; UnscaledDeltaTime = 1f / 60f; TimeScale = 1f; SafeAreaOverride = null; SystemMemoryMB = 6144; GraphicsMemoryMB = 4096; ProcessorCount = 8; DeviceModel = "";
            MaxDeltaTime = MaximumDeltaTime; DebugBuild = true;
            Logs.Clear(); Warnings.Clear(); Errors.Clear(); UnityEngine.Physics.BakedMeshes.Clear(); UnityEngine.Graphics.ClearDraws();
            DynamicsManager = new DynamicsManagerAsset { name = "PhysicsManager" };
            UnityEngine.Physics.ResetDefaults();
            UnityEngine.Physics.ResetSimulation();
            UnloadScene(); s_destroyQueue.Clear(); Suppress = 0;
            Array.Clear(Layers, 0, Layers.Length);
            Layers[0] = "Default"; Layers[1] = "TransparentFX"; Layers[2] = "Ignore Raycast"; Layers[4] = "Water"; Layers[5] = "UI";
            Array.Clear(IgnoredLayerPairs, 0, IgnoredLayerPairs.Length);
            UnityEngine.Random.InitState(12345);
            UnityEngine.Application.ResetStatics();
            UnityEngine.ScreenCapture.Taken.Clear();
            UnityEngine.RenderTexture.active = null;
            UnityEngine.RenderSettings.ResetStatics();
            UnityEngine.SceneManagement.SceneManager.ResetStatics();
            UnityEngine.QualitySettings.s_levels.Clear();
            UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = null;
            UnityEngine.Cursor.lockState = UnityEngine.CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            foreach (Action hook in s_resetHooks) hook();
        }

        /// <summary>
        /// PhysX's contact modification for one pair touching at 'points' (normals: ContactNormal), as in a physics step: each
        /// contact starts with the two colliders' physics materials combined the way PhysX combines them, then
        /// Physics.ContactModifyEvent (or ContactModifyEventCCD for fast, continuous-collision contacts) is raised on a
        /// worker thread, but only if one of the colliders has modifiable contacts. Returns the pair as it ends up.
        /// </summary>
        public static UnityEngine.Vector3 ContactNormal = UnityEngine.Vector3.up;
        public static UnityEngine.ModifiableContactPair RaiseContactModify(UnityEngine.Collider a, UnityEngine.Collider b, bool ccd, params UnityEngine.Vector3[] points)
        {
            UnityEngine.PhysicsMaterial ma = a.sharedMaterial, mb = b.sharedMaterial;
            float sa = ma != null ? ma.staticFriction : 0.6f, sb = mb != null ? mb.staticFriction : 0.6f;
            float da = ma != null ? ma.dynamicFriction : 0.6f, db = mb != null ? mb.dynamicFriction : 0.6f;
            float ea = ma != null ? ma.bounciness : 0f, eb = mb != null ? mb.bounciness : 0f;
            UnityEngine.PhysicsMaterialCombine fa = ma != null ? ma.frictionCombine : UnityEngine.PhysicsMaterialCombine.Average;
            UnityEngine.PhysicsMaterialCombine fb = mb != null ? mb.frictionCombine : UnityEngine.PhysicsMaterialCombine.Average;
            UnityEngine.PhysicsMaterialCombine ba = ma != null ? ma.bounceCombine : UnityEngine.PhysicsMaterialCombine.Average;
            UnityEngine.PhysicsMaterialCombine bb = mb != null ? mb.bounceCombine : UnityEngine.PhysicsMaterialCombine.Average;
            var contacts = new FakeContact[points.Length];
            for (int i = 0; i < points.Length; i++)
                contacts[i] = new FakeContact
                {
                    point = points[i], normal = ContactNormal,
                    staticFriction = PhysXCombine.Combine(sa, sb, fa, fb),
                    dynamicFriction = PhysXCombine.Combine(da, db, fa, fb),
                    bounciness = PhysXCombine.Combine(ea, eb, ba, bb),
                };
            UnityEngine.Rigidbody ra = a.attachedRigidbody, rb = b.attachedRigidbody;
            var pair = new UnityEngine.ModifiableContactPair
            {
                m_Collider = a.GetInstanceID(), m_OtherCollider = b.GetInstanceID(),
                m_Body = ra != null ? ra.GetInstanceID() : 0, m_OtherBody = rb != null ? rb.GetInstanceID() : 0,
                m_Contacts = contacts,
            };
            if (a.hasModifiableContacts || b.hasModifiableContacts) UnityEngine.Physics.RaiseContactModify(ccd, new[] { pair });
            return pair;
        }

        /// <summary>A new empty scene (edit mode), with Unity's default lighting environment.</summary>
        public static void NewScene() { UnloadScene(); UnityEngine.RenderSettings.ResetStatics(); }

        internal static readonly HashSet<UnityEngine.Object> Kept = new HashSet<UnityEngine.Object>();

        /// <summary>Test hook: the scene is gone as when another is loaded in Play mode. Only DontDestroyOnLoad objects stay.</summary>
        public static void LeaveScene()
        {
            foreach (UnityEngine.GameObject go in Scene.ToArray())
                if (go.transform.parent == null && !Kept.Contains(go)) UnityEngine.Object.Destroy(go);
            Step();
        }

        /// <summary>Unity destroys every object of a scene it unloads; references to them then compare equal to null.</summary>
        static void UnloadScene()
        {
            foreach (UnityEngine.GameObject go in Scene.ToArray())
            {
                go._destroyed = true;
                go._lifecycleActive = false;
                foreach (UnityEngine.Component c in go._components) c._destroyed = true;
            }
            Scene.Clear();
            Kept.Clear();
        }

        /// <summary>Press Play: run [RuntimeInitializeOnLoadMethod] code, then wake up the scene.</summary>
        public static void EnterPlayMode(params Assembly[] gameAssemblies)
        {
            PlayMode = true;
            var initializers = new List<(int phase, MethodInfo method)>();
            foreach (Assembly assembly in gameAssemblies)
                foreach (Type type in assembly.GetTypes())
                    foreach (MethodInfo m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        var attribute = m.GetCustomAttribute<UnityEngine.RuntimeInitializeOnLoadMethodAttribute>();
                        if (attribute != null) initializers.Add((Phase(attribute.loadType), m));
                    }
            foreach (var (phase, method) in initializers.Where(i => i.phase < 4).OrderBy(i => i.phase)) Invoke(method, null);

            // Scene load: Awake + OnEnable for everything active, in script execution order.
            var behaviours = new List<UnityEngine.MonoBehaviour>();
            foreach (UnityEngine.GameObject go in Scene.ToArray())
                if (!go._destroyed && go.activeInHierarchy)
                {
                    go._lifecycleActive = true;
                    foreach (UnityEngine.Component c in go._components)
                        if (c is UnityEngine.MonoBehaviour b) behaviours.Add(b);
                }
            foreach (UnityEngine.MonoBehaviour b in Ordered(behaviours)) b.Wake();

            foreach (var (phase, method) in initializers.Where(i => i.phase == 4)) Invoke(method, null);
        }

        static int Phase(UnityEngine.RuntimeInitializeLoadType type)
        {
            switch (type)
            {
                case UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration: return 0;
                case UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded: return 1;
                case UnityEngine.RuntimeInitializeLoadType.BeforeSplashScreen: return 2;
                case UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad: return 3;
                default: return 4;
            }
        }

        public static void ExitPlayMode()
        {
            foreach (UnityEngine.GameObject go in Scene.ToArray()) // as in Unity's editor: every script is told when Play stops
                foreach (UnityEngine.Component c in go._components.ToArray())
                    if (c is UnityEngine.MonoBehaviour b && !b._destroyed && b.Running) Messages.Send(b, "OnApplicationQuit");
            UnityEngine.Application.RaiseQuitting();
            PlayMode = false;
        }

        /// <summary>
        /// One rendered frame of 'dt' real seconds: Start (where due), Update, LateUpdate, particle callbacks, then
        /// deferred Destroy. Like Unity, game time advances by dt x Time.timeScale (so deltaTime is 0 while
        /// timeScale is 0) and real ("unscaled") time by dt; a timeScale set during this frame applies from the next.
        /// </summary>
        public static void Step(float dt = 1f / 60f)
        {
            UnscaledDeltaTime = dt; UnscaledNow += dt;
            DeltaTime = dt * TimeScale; TimeNow += DeltaTime; FrameCount++;
            var behaviours = new List<UnityEngine.MonoBehaviour>();
            foreach (UnityEngine.GameObject go in Scene.ToArray())
                if (!go._destroyed && go._lifecycleActive)
                    foreach (UnityEngine.Component c in go._components)
                        if (c is UnityEngine.MonoBehaviour b && !b._destroyed) behaviours.Add(b);
            List<UnityEngine.MonoBehaviour> ordered = Ordered(behaviours);
            foreach (UnityEngine.MonoBehaviour b in ordered)
                if (b.Running && !b._started) { b._started = true; Messages.Send(b, "Start"); }
            // Unity's frame: as many fixed steps as the game time that passed calls for (none while frozen), then
            // Update, then LateUpdate. There is no physics solver here (see Physics.cs); FixedUpdate is only called.
            s_fixedBacklog += Math.Min(DeltaTime, MaxDeltaTime);
            while (s_fixedBacklog >= FixedDeltaTime - 1e-6f)
            {
                s_fixedBacklog -= FixedDeltaTime;
                FixedSteps++;
                InFixedStep = true;
                foreach (UnityEngine.MonoBehaviour b in ordered)
                    if (b.Running && b._started) Messages.Send(b, "FixedUpdate");
                InFixedStep = false;
                SimulateStep();
            }
            foreach (UnityEngine.MonoBehaviour b in ordered)
                if (b.Running && b._started) Messages.Send(b, "Update");
            foreach (UnityEngine.MonoBehaviour b in ordered)
                if (b.Running && b._started) Messages.Send(b, "LateUpdate");
            UnityEngine.ParticleSystem.TickAll(DeltaTime);
            UnityEngine.TrailRenderer.TickAll(DeltaTime);
            UnityEngine.SceneManagement.SceneManager.Tick();
            UnityEngine.InputSystem.FakeInput.EndFrame();
            FlushDestroyed();
        }

        /// <summary>Run frames until 'seconds' have passed.</summary>
        public static void Run(float seconds, float dt = 1f / 60f)
        {
            int frames = Math.Max(1, (int)Math.Round(seconds / dt));
            for (int i = 0; i < frames; i++) Step(dt);
        }

        static List<UnityEngine.MonoBehaviour> Ordered(List<UnityEngine.MonoBehaviour> list)
            => list.OrderBy(b => ExecutionOrder(b.GetType())).ThenBy(b => b._sequence).ToList();

        static readonly Dictionary<Type, int> s_orders = new Dictionary<Type, int>();
        static int ExecutionOrder(Type type)
        {
            if (!s_orders.TryGetValue(type, out int order))
            {
                var attribute = type.GetCustomAttribute<UnityEngine.DefaultExecutionOrder>();
                order = attribute != null ? attribute.order : 0;
                s_orders[type] = order;
            }
            return order;
        }

        internal static void QueueDestroy(UnityEngine.Object obj)
        {
            if (!s_destroyQueue.Contains(obj)) s_destroyQueue.Add(obj);
        }

        public static void FlushDestroyed()
        {
            while (s_destroyQueue.Count > 0)
            {
                UnityEngine.Object obj = s_destroyQueue[0];
                s_destroyQueue.RemoveAt(0);
                UnityEngine.Object.DestroyNow(obj);
            }
        }

        internal static void Invoke(MethodInfo method, object target, params object[] args)
        {
            try { method.Invoke(target, args.Length == 0 ? null : args); }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        }

        /// <summary>Every live scene object of a type (active or not). Test helper.</summary>
        public static List<T> FindAll<T>() where T : class
        {
            var found = new List<T>();
            foreach (UnityEngine.GameObject go in Scene)
                if (!go._destroyed)
                    foreach (UnityEngine.Component c in go._components)
                        if (!c._destroyed && c is T t) found.Add(t);
            return found;
        }

        public static UnityEngine.GameObject Find(string name)
            => Scene.FirstOrDefault(go => !go._destroyed && go.name == name);
    }

    /// <summary>Calls Unity "message" methods (Awake, Update, OnCollisionEnter...) by name, as the engine does.</summary>
    public static class Messages
    {
        static readonly Dictionary<(Type, string), MethodInfo> s_cache = new Dictionary<(Type, string), MethodInfo>();

        public static bool Send(UnityEngine.MonoBehaviour target, string name, params object[] args)
        {
            var key = (target.GetType(), name);
            if (!s_cache.TryGetValue(key, out MethodInfo method))
            {
                for (Type t = target.GetType(); t != null && t != typeof(UnityEngine.MonoBehaviour); t = t.BaseType)
                {
                    method = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (method != null) break;
                }
                s_cache[key] = method;
            }
            if (method == null) return false;
            Sim.Invoke(method, target, method.GetParameters().Length == 0 ? new object[0] : args);
            return true;
        }

        /// <summary>Send to every running script on a GameObject.</summary>
        public static void SendAll(UnityEngine.GameObject go, string name, params object[] args)
        {
            if (go == null || !go._lifecycleActive) return;
            foreach (UnityEngine.Component c in go._components.ToArray())
                if (c is UnityEngine.MonoBehaviour b && b.Running) Send(b, name, args);
        }
    }

    sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new ReferenceComparer();
        bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
        int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
    }

    /// <summary>Instantiate: deep copy of a GameObject tree, copying what Unity would serialize.</summary>
    static class Cloner
    {
        internal static UnityEngine.GameObject Clone(UnityEngine.GameObject source, Dictionary<object, object> map)
        {
            Sim.Suppress++;
            try
            {
                UnityEngine.GameObject clone = CloneTree(source, map);
                foreach (var pair in map.ToArray())
                    if (pair.Key is UnityEngine.Component from && !(from is UnityEngine.Transform)) CopyState(from, (UnityEngine.Component)pair.Value, map);
                return clone;
            }
            finally { Sim.Suppress--; }
        }

        static UnityEngine.GameObject CloneTree(UnityEngine.GameObject source, Dictionary<object, object> map)
        {
            var go = new UnityEngine.GameObject(source.name) { layer = source.layer, tag = source.tag, isStatic = source.isStatic };
            go._activeSelf = source._activeSelf;
            if (source.transform is UnityEngine.RectTransform) go.ReplaceTransform(new UnityEngine.RectTransform());
            go.transform.CopyLocalFrom(source.transform);
            map[source] = go;
            map[source.transform] = go.transform;
            foreach (UnityEngine.Component c in source._components)
            {
                if (c is UnityEngine.Transform || c._destroyed) continue;
                var copy = (UnityEngine.Component)Activator.CreateInstance(c.GetType(), true);
                go.Attach(copy);
                map[c] = copy;
            }
            foreach (UnityEngine.Transform child in source.transform._children)
            {
                if (child._destroyed) continue;
                UnityEngine.GameObject childClone = CloneTree(child.gameObject, map);
                childClone.transform.SetParentRaw(go.transform);
            }
            return go;
        }

        static bool IsUserScript(Type type)
            => typeof(UnityEngine.MonoBehaviour).IsAssignableFrom(type) && type.Assembly != typeof(UnityEngine.MonoBehaviour).Assembly;

        static void CopyState(UnityEngine.Component from, UnityEngine.Component to, Dictionary<object, object> map)
        {
            Type type = from.GetType();
            if (from is UnityEngine.Behaviour fb) ((UnityEngine.Behaviour)to)._enabled = fb._enabled;
            if (IsUserScript(type))
            {
                CopySerializedFields(from, to, type, typeof(UnityEngine.MonoBehaviour), map);
                return;
            }
            for (Type t = type; t != null && t != typeof(UnityEngine.Component); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsDefined(typeof(NoCloneAttribute))) continue;
                    f.SetValue(to, CopyValue(f.GetValue(from), map, true));
                }
        }

        /// <summary>Unity's serialization rules: public fields, or private ones marked [SerializeField], of supported types.</summary>
        static void CopySerializedFields(object from, object to, Type type, Type stopAt, Dictionary<object, object> map)
        {
            for (Type t = type; t != null && t != stopAt && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsInitOnly || f.IsLiteral || f.IsNotSerialized) continue;
                    if (!f.IsPublic && !f.IsDefined(typeof(UnityEngine.SerializeField))) continue;
                    if (!IsSerializableType(f.FieldType)) continue;
                    f.SetValue(to, CopyValue(f.GetValue(from), map, false));
                }
        }

        static bool IsSerializableType(Type t)
        {
            if (t.IsPrimitive || t.IsEnum || t == typeof(string)) return true;
            if (typeof(UnityEngine.Object).IsAssignableFrom(t)) return true;
            if (t == typeof(UnityEngine.AnimationCurve)) return true;
            if (t.IsArray) return t.GetArrayRank() == 1 && IsSerializableType(t.GetElementType());
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return IsSerializableType(t.GetGenericArguments()[0]);
            if (t.IsValueType && t.Namespace != null && t.Namespace.StartsWith("UnityEngine")) return true;
            if (typeof(Delegate).IsAssignableFrom(t)) return false;
            return t.IsDefined(typeof(SerializableAttribute), false);
        }

        static object CopyValue(object value, Dictionary<object, object> map, bool engineField)
        {
            if (value == null) return null;
            if (value is UnityEngine.Object) return map.TryGetValue(value, out object mapped) ? mapped : value;
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is string) return value;
            if (value is Array array)
            {
                var copy = Array.CreateInstance(type.GetElementType(), array.Length);
                for (int i = 0; i < array.Length; i++) copy.SetValue(CopyValue(array.GetValue(i), map, engineField), i);
                return copy;
            }
            if (value is IList list && type.IsGenericType)
            {
                var copy = (IList)Activator.CreateInstance(type);
                foreach (object item in list) copy.Add(CopyValue(item, map, engineField));
                return copy;
            }
            if (type.IsValueType) // already a boxed copy; what a script's own struct refers to moves with the copy, as in Unity
            {
                if (!engineField && type.IsDefined(typeof(SerializableAttribute), false) && type.Assembly != typeof(UnityEngine.Object).Assembly && type.Assembly != typeof(int).Assembly)
                    CopySerializedFields(value, value, type, typeof(ValueType), map);
                return value;
            }
            if (value is UnityEngine.AnimationCurve) return value;
            if (!engineField && type.IsDefined(typeof(SerializableAttribute), false))
            {
                object copy = Activator.CreateInstance(type, true);
                CopySerializedFields(value, copy, type, typeof(object), map);
                return copy;
            }
            return value; // engine-side shared data (meshes, materials...) is shared, as in Unity
        }
    }
}

namespace UnityEngine
{
    /// <summary>Unity 6.3's object id (replaces int instance ids in newer APIs such as Physics.BakeMesh).</summary>
    public struct EntityId : IEquatable<EntityId>
    {
        int m_Data;
        public static EntityId None => default;
        public override bool Equals(object obj) => obj is EntityId other && Equals(other);
        public bool Equals(EntityId other) => m_Data == other.m_Data;
        public static bool operator ==(EntityId left, EntityId right) => left.Equals(right);
        public static bool operator !=(EntityId left, EntityId right) => !left.Equals(right);
        public override int GetHashCode() => m_Data;
        public bool IsValid() => m_Data != 0;
        public static implicit operator int(EntityId entityId) => entityId.m_Data;
        public static implicit operator EntityId(int intValue) => new EntityId { m_Data = intValue };
        public override string ToString() => m_Data.ToString();
    }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { loadType = RuntimeInitializeLoadType.AfterSceneLoad; }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { this.loadType = loadType; }
        public RuntimeInitializeLoadType loadType { get; private set; }
    }

    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class HideInInspector : Attribute { }
    public abstract class PropertyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public class HeaderAttribute : PropertyAttribute { public readonly string header; public HeaderAttribute(string header) { this.header = header; } }
    [AttributeUsage(AttributeTargets.Field)]
    public class TooltipAttribute : PropertyAttribute { public readonly string tooltip; public TooltipAttribute(string tooltip) { this.tooltip = tooltip; } }
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class RangeAttribute : PropertyAttribute { public readonly float min, max; public RangeAttribute(float min, float max) { this.min = min; this.max = max; } }
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class MinAttribute : PropertyAttribute { public readonly float min; public MinAttribute(float min) { this.min = min; } }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class CreateAssetMenuAttribute : Attribute { public string menuName { get; set; } public string fileName { get; set; } public int order { get; set; } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class RequireComponent : Attribute
    {
        public Type m_Type0, m_Type1, m_Type2;
        public RequireComponent(Type requiredComponent) { m_Type0 = requiredComponent; }
        public RequireComponent(Type requiredComponent, Type requiredComponent2) { m_Type0 = requiredComponent; m_Type1 = requiredComponent2; }
    }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class AddComponentMenu : Attribute { public AddComponentMenu(string menuName) { componentMenu = menuName; } public string componentMenu { get; } }
    [AttributeUsage(AttributeTargets.Class)]
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int order) { this.order = order; } public int order { get; private set; } }

    public class Object
    {
        [NoClone] internal bool _destroyed;
        [NoClone] internal string _assetPath;
        [NoClone] string _name = "";
        [NoClone] int _instanceId;
        static int s_lastInstanceId;

        /// <summary>Unique per object (runtime objects get negative ids, as in Unity). Main thread only, as in a player.</summary>
        public int GetInstanceID()
        {
            if (Environment.CurrentManagedThreadId != Sim.MainThreadId)
                throw new UnityException("GetInstanceID can only be called from the main thread.");
            if (_instanceId == 0) _instanceId = --s_lastInstanceId;
            return _instanceId;
        }
        /// <summary>Unity 6.3's id for an object (the same value as its instance id). Main thread only.</summary>
        public EntityId GetEntityId() => GetInstanceID();
        public virtual string name { get => _name; set => _name = value; }

        static bool IsNull(Object o) => ReferenceEquals(o, null) || o._destroyed;
        public static bool operator ==(Object x, Object y)
        {
            bool xn = IsNull(x), yn = IsNull(y);
            if (xn || yn) return xn && yn;
            return ReferenceEquals(x, y);
        }
        public static bool operator !=(Object x, Object y) => !(x == y);
        public static implicit operator bool(Object exists) => !IsNull(exists);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
        public override string ToString() => name + " (" + GetType().Name + ")";

        public static T Instantiate<T>(T original) where T : Object => (T)InstantiateInternal(original, null, false, default, default);
        public static T Instantiate<T>(T original, Transform parent) where T : Object => (T)InstantiateInternal(original, parent, false, default, default);
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object => (T)InstantiateInternal(original, null, true, position, rotation);
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation, Transform parent) where T : Object => (T)InstantiateInternal(original, parent, true, position, rotation);

        static Object InstantiateInternal(Object original, Transform parent, bool placed, Vector3 position, Quaternion rotation)
        {
            if (original == null) throw new ArgumentException("The Object you want to instantiate is null.");
            Sim.InstantiateCount++;
            if (original is Mesh mesh) return mesh.CopyForInstantiate();
            GameObject source = original as GameObject ?? (original as Component)?.gameObject;
            if (source == null) throw new NotSupportedException("The stand-in can only Instantiate GameObjects and Components.");
            var map = new Dictionary<object, object>(ReferenceComparer.Instance);
            GameObject clone = Cloner.Clone(source, map);
            clone.name = source.name + "(Clone)";
            if (parent != null) clone.transform.SetParentRaw(parent);
            if (placed) { clone.transform.position = position; clone.transform.rotation = rotation; }
            clone.RefreshLifecycle();
            return original is GameObject ? (Object)clone : (Object)map[original];
        }

        /// <summary>Real Unity keeps the object across scene loads; the stand-in has no scene loading, so there is nothing to do.</summary>
        public static void DontDestroyOnLoad(Object target) { Sim.Kept.Add(target); }
        public static void Destroy(Object obj)
        {
            if (obj == null) return;
            if (!Sim.PlayMode) { DestroyNow(obj); return; }
            Sim.QueueDestroy(obj);
        }

        /// <summary>The first active object of a type in the loaded scenes, or null.</summary>
        public static T FindFirstObjectByType<T>() where T : Object
        {
            foreach (T found in Sim.FindAll<T>())
                if (!(found is Component c) || c.gameObject.activeInHierarchy) return found;
            return null;
        }

        public static T[] FindObjectsByType<T>(FindObjectsSortMode sort) where T : Object
        {
            var all = new List<T>();
            foreach (T found in Sim.FindAll<T>())
                if (!(found is Component c) || c.gameObject.activeInHierarchy) all.Add(found);
            return all.ToArray();
        }

        public static void DestroyImmediate(Object obj)
        {
            if (obj == null) return;
            DestroyNow(obj);
        }

        internal static void DestroyNow(Object obj)
        {
            if (ReferenceEquals(obj, null) || obj._destroyed) return;
            if (obj is GameObject go) { go.DestroyTree(); return; }
            if (obj is Transform t) { t.gameObject.DestroyTree(); return; }
            if (obj is Component c) { c.TearDown(); c.gameObject?._components.Remove(c); return; }
            obj._destroyed = true;
        }
    }

    public class Component : Object
    {
        [NoClone] internal GameObject _gameObject;
        [NoClone] internal int _sequence;
        public GameObject gameObject => _gameObject;
        public Transform transform => _gameObject?._transform;
        public override string name { get => _gameObject != null ? _gameObject.name : base.name; set { if (_gameObject != null) _gameObject.name = value; else base.name = value; } }
        public string tag { get => _gameObject.tag; set => _gameObject.tag = value; }

        public T GetComponent<T>() => _gameObject.GetComponent<T>();
        public bool TryGetComponent<T>(out T component) { return _gameObject.TryGetComponent(out component); }
        public T[] GetComponents<T>() => _gameObject.GetComponents<T>();
        public void GetComponents<T>(List<T> results) => _gameObject.GetComponents(results);
        public T GetComponentInChildren<T>() => _gameObject.GetComponentInChildren<T>(false);
        public T GetComponentInChildren<T>(bool includeInactive) => _gameObject.GetComponentInChildren<T>(includeInactive);
        public T[] GetComponentsInChildren<T>() => _gameObject.GetComponentsInChildren<T>(false);
        public T[] GetComponentsInChildren<T>(bool includeInactive) => _gameObject.GetComponentsInChildren<T>(includeInactive);
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) => _gameObject.GetComponentsInChildren(includeInactive, result);
        public T GetComponentInParent<T>() => _gameObject.GetComponentInParent<T>(false);
        public T GetComponentInParent<T>(bool includeInactive) => _gameObject.GetComponentInParent<T>(includeInactive);

        internal virtual void TearDown() { _destroyed = true; }
        internal virtual void OnAttached() { }
    }

    public class Behaviour : Component
    {
        [NoClone] internal bool _enabled = true;
        public bool enabled
        {
            get => _enabled;
            set { if (_enabled == value) return; _enabled = value; OnEnabledChanged(); }
        }
        public bool isActiveAndEnabled => _enabled && _gameObject != null && _gameObject.activeInHierarchy;
        internal virtual void OnEnabledChanged() { }
    }

    public class MonoBehaviour : Behaviour
    {
        [NoClone] internal bool _awoken, _started, _enableSent;
        public bool useGUILayout { get; set; } = true;

        /// <summary>Awake, Start and Update are being delivered to this script.</summary>
        internal bool Running => !_destroyed && _awoken && _enabled && _gameObject != null && _gameObject._lifecycleActive;

        internal void Wake()
        {
            if (_destroyed || Sim.Suppress > 0) return;
            if (!_awoken) { _awoken = true; Messages.Send(this, "Awake"); }
            if (!_destroyed && _enabled && !_enableSent) { _enableSent = true; Messages.Send(this, "OnEnable"); }
        }

        internal void Quiet()
        {
            if (_enableSent) { _enableSent = false; Messages.Send(this, "OnDisable"); }
        }

        internal override void OnEnabledChanged()
        {
            if (_gameObject == null || !_gameObject._lifecycleActive || !_awoken) return;
            if (_enabled) Wake(); else Quiet();
        }

        internal override void TearDown()
        {
            if (_destroyed) return;
            if (_awoken && Sim.PlayMode) { Quiet(); Messages.Send(this, "OnDestroy"); }
            _destroyed = true;
        }
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject => (T)Activator.CreateInstance(typeof(T), true);
    }

    public enum PrimitiveType { Sphere, Capsule, Cylinder, Cube, Plane, Quad }

    public sealed class GameObject : Object
    {
        [NoClone] internal readonly List<Component> _components = new List<Component>();
        [NoClone] internal Transform _transform;
        [NoClone] internal bool _activeSelf = true;
        [NoClone] internal bool _isAsset;
        [NoClone] internal bool _prefabInstance;
        [NoClone] internal bool _lifecycleActive;

        /// <summary>The first active object with this name in the open scene (Unity also takes a path; the kit passes names).</summary>
        public static GameObject Find(string name)
        {
            foreach (GameObject go in Sim.Scene)
                if (!go._destroyed && !go._isAsset && go.activeInHierarchy && go.name == name) return go;
            return null;
        }

        public GameObject() : this("New Game Object") { }
        public GameObject(string name) : this(name, new Type[0]) { }
        public GameObject(string name, params Type[] components)
        {
            this.name = name;
            _transform = new Transform();
            Attach(_transform);
            Sim.Scene.Add(this);
            _lifecycleActive = Sim.PlayMode && Sim.Suppress == 0;
            foreach (Type type in components) AddComponent(type);
        }

        public Transform transform => _transform;
        public int layer { get; set; }
        public string tag { get; set; } = "Untagged";
        /// <summary>Like Unity's: true when any static flag is set; setting it sets or clears them all.</summary>
        public bool isStatic { get => _staticEditorFlags != 0; set => _staticEditorFlags = value ? 0x7F : 0; }
        internal int _staticEditorFlags;
        public bool activeSelf => _activeSelf;
        public bool activeInHierarchy
        {
            get
            {
                if (_isAsset) return false;
                for (Transform t = _transform; t != null; t = t._parent)
                    if (!t.gameObject._activeSelf) return false;
                return true;
            }
        }

        public void SetActive(bool value)
        {
            if (_activeSelf == value) return;
            _activeSelf = value;
            RefreshLifecycle();
        }

        internal void Attach(Component component)
        {
            component._gameObject = this;
            component._sequence = ++Sim.Sequence;
            _components.Add(component);
        }

        internal void ReplaceTransform(Transform replacement)
        {
            _components.Remove(_transform);
            replacement._gameObject = this;
            replacement._sequence = _transform._sequence;
            replacement.AdoptFrom(_transform);
            _transform = replacement;
            _components.Insert(0, replacement);
        }

        public T AddComponent<T>() where T : Component => (T)AddComponent(typeof(T));

        public Component AddComponent(Type componentType)
        {
            if (componentType == typeof(RectTransform))
            {
                if (!(_transform is RectTransform)) ReplaceTransform(new RectTransform());
                return _transform;
            }
            if (componentType == typeof(Transform)) return _transform;
            for (Type t = componentType; t != null && t != typeof(Component); t = t.BaseType)
                foreach (RequireComponent required in t.GetCustomAttributes<RequireComponent>(false))
                    foreach (Type need in new[] { required.m_Type0, required.m_Type1, required.m_Type2 })
                        if (need != null && !_components.Any(c => need.IsInstanceOfType(c))) AddComponent(need);

            var component = (Component)Activator.CreateInstance(componentType, true);
            Attach(component);
            component.OnAttached();
            if (component is MonoBehaviour b && Sim.PlayMode && !_isAsset && _lifecycleActive) b.Wake();
            return component;
        }

        internal T FindComponent<T>()
        {
            foreach (Component c in _components)
                if (!c._destroyed && c is T t) return t;
            return default;
        }

        /// <summary>In the Unity Editor a GetComponent that finds nothing hands back a "fake null": an object that == null but is not
        /// null, so '?? AddComponent' and '?.' skip their fallback and the first real use throws MissingComponentException. A player build
        /// gives a plain null. The stand-in behaves like the Editor (Sim.EditorFakeNull) so such a bug shows up here.</summary>
        public T GetComponent<T>()
        {
            T found = FindComponent<T>();
            if (found != null || !Sim.EditorFakeNull) return found;
            Type type = typeof(T);
            if (type.IsAbstract || type.IsInterface || !typeof(Component).IsAssignableFrom(type) || type.GetConstructor(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null) == null)
                return found;
            var fake = (Component)Activator.CreateInstance(type, true);
            fake._destroyed = true;
            fake._gameObject = this;
            return (T)(object)fake;
        }

        public bool TryGetComponent<T>(out T component) { component = FindComponent<T>(); return component != null; }

        public T[] GetComponents<T>() { var list = new List<T>(); GetComponents(list); return list.ToArray(); }

        public void GetComponents<T>(List<T> results)
        {
            results.Clear();
            foreach (Component c in _components)
                if (!c._destroyed && c is T t) results.Add(t);
        }

        public T GetComponentInChildren<T>() => GetComponentInChildren<T>(false);
        public T GetComponentInChildren<T>(bool includeInactive)
        {
            var list = new List<T>();
            Collect(includeInactive, list, true);
            return list.Count > 0 ? list[0] : default;
        }

        public T[] GetComponentsInChildren<T>() => GetComponentsInChildren<T>(false);
        public T[] GetComponentsInChildren<T>(bool includeInactive) { var list = new List<T>(); Collect(includeInactive, list, false); return list.ToArray(); }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) { results.Clear(); Collect(includeInactive, results, false); }

        void Collect<T>(bool includeInactive, List<T> results, bool firstOnly)
        {
            if (includeInactive || activeInHierarchy)
                foreach (Component c in _components)
                    if (!c._destroyed && c is T t) { results.Add(t); if (firstOnly) return; }
            foreach (Transform child in _transform._children)
            {
                if (child._destroyed) continue;
                child.gameObject.Collect(includeInactive, results, firstOnly);
                if (firstOnly && results.Count > 0) return;
            }
        }

        public T GetComponentInParent<T>() => GetComponentInParent<T>(false);
        public T GetComponentInParent<T>(bool includeInactive)
        {
            for (Transform t = _transform; t != null; t = t._parent)
            {
                if (!includeInactive && !t.gameObject.activeInHierarchy) continue;
                T found = t.gameObject.FindComponent<T>();
                if (found != null) return found;
            }
            return default;
        }

        /// <summary>Bring Awake/OnEnable/OnDisable into line with the current active state of this subtree.</summary>
        internal void RefreshLifecycle()
        {
            if (Sim.Suppress > 0) return;
            bool should = Sim.PlayMode && !_isAsset && !_destroyed && activeInHierarchy;
            if (should != _lifecycleActive)
            {
                _lifecycleActive = should;
                foreach (Component c in _components.ToArray())
                {
                    if (c._destroyed) continue;
                    if (c is MonoBehaviour b) { if (should) b.Wake(); else b.Quiet(); }
                    else if (c is ParticleSystem ps && !should) ps.StopSilently();
                }
            }
            foreach (Transform child in _transform._children.ToArray())
                if (!child._destroyed) child.gameObject.RefreshLifecycle();
        }

        internal void MarkAsset(bool isAsset, string path)
        {
            _isAsset = isAsset;
            _assetPath = path;
            if (isAsset) { Sim.Scene.Remove(this); _lifecycleActive = false; }
            foreach (Component c in _components) c._assetPath = path;
            foreach (Transform child in _transform._children) child.gameObject.MarkAsset(isAsset, path);
        }

        internal void DestroyTree()
        {
            if (_destroyed) return;
            foreach (Transform child in _transform._children.ToArray()) child.gameObject.DestroyTree();
            foreach (Component c in _components.ToArray())
                if (!(c is Transform)) c.TearDown();
            _transform._destroyed = true;
            _destroyed = true;
            _lifecycleActive = false;
            _transform._parent?._children.Remove(_transform);
            Sim.Scene.Remove(this);
        }

        public static GameObject CreatePrimitive(PrimitiveType type)
        {
            var go = new GameObject(type.ToString());
            go.AddComponent<MeshFilter>().sharedMesh = Mesh.Primitive(type);
            go.AddComponent<MeshRenderer>();
            switch (type)
            {
                case PrimitiveType.Cube: go.AddComponent<BoxCollider>(); break;
                case PrimitiveType.Sphere: go.AddComponent<SphereCollider>(); break;
                case PrimitiveType.Capsule:
                case PrimitiveType.Cylinder: go.AddComponent<CapsuleCollider>(); break;
                default: var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; break;
            }
            return go;
        }
    }

    public enum FindObjectsSortMode { None, InstanceID }

    public class Transform : Component, IEnumerable
    {
        [NoClone] internal Transform _parent;
        [NoClone] internal readonly List<Transform> _children = new List<Transform>();
        [NoClone] Vector3 _localPosition;
        [NoClone] Quaternion _localRotation = Quaternion.identity;
        [NoClone] Vector3 _localScale = Vector3.one;

        public int GetSiblingIndex() => _parent == null ? 0 : _parent._children.IndexOf(this);
        public void SetSiblingIndex(int index)
        {
            if (_parent == null) return;
            _parent._children.Remove(this);
            _parent._children.Insert(System.Math.Max(0, System.Math.Min(index, _parent._children.Count)), this);
        }
        public void SetAsFirstSibling() => SetSiblingIndex(0);

        internal void AdoptFrom(Transform old)
        {
            _parent = old._parent;
            if (_parent != null) { int i = _parent._children.IndexOf(old); if (i >= 0) _parent._children[i] = this; }
            _children.AddRange(old._children);
            foreach (Transform child in _children) child._parent = this;
            CopyLocalFrom(old);
        }

        internal virtual void CopyLocalFrom(Transform other)
        {
            _localPosition = other._localPosition; _localRotation = other._localRotation; _localScale = other._localScale;
        }

        public Vector3 localPosition { get => _localPosition; set => _localPosition = value; }
        public Quaternion localRotation { get => _localRotation; set => _localRotation = value; }
        public Vector3 localScale { get => _localScale; set => _localScale = value; }
        public Vector3 localEulerAngles { get => _localRotation.eulerAngles; set => _localRotation = Quaternion.Euler(value); }
        public Vector3 eulerAngles { get => rotation.eulerAngles; set => rotation = Quaternion.Euler(value); }

        public Vector3 position
        {
            get => _parent == null ? _localPosition : _parent.TransformPoint(_localPosition);
            set => _localPosition = _parent == null ? value : _parent.InverseTransformPoint(value);
        }
        public Quaternion rotation
        {
            get => _parent == null ? _localRotation : _parent.rotation * _localRotation;
            set => _localRotation = _parent == null ? value : Quaternion.Inverse(_parent.rotation) * value;
        }
        public Vector3 lossyScale => _parent == null ? _localScale : Vector3.Scale(_parent.lossyScale, _localScale);
        public Vector3 forward { get => rotation * Vector3.forward; set => rotation = Quaternion.LookRotation(value); }
        public Vector3 right => rotation * Vector3.right;
        public Vector3 up => rotation * Vector3.up;
        public Transform parent { get => _parent; set => SetParent(value, true); }
        /// <summary>True if this transform is 'parent' or anywhere below it.</summary>
        public bool IsChildOf(Transform parent)
        {
            for (Transform t = this; t != null; t = t._parent) if (t == parent) return true;
            return false;
        }
        public Transform root { get { Transform t = this; while (t._parent != null) t = t._parent; return t; } }
        public int childCount => _children.Count;
        public Transform GetChild(int index) => _children[index];
        // Unity: finds a child by name; "a/b" walks down the hierarchy. Null if there is none.
        public Transform Find(string n)
        {
            Transform at = this;
            foreach (string part in n.Split('/'))
            {
                Transform next = null;
                foreach (Transform c in at._children) if (c.name == part) { next = c; break; }
                if (next == null) return null;
                at = next;
            }
            return at;
        }
        public IEnumerator GetEnumerator() => _children.GetEnumerator();
        public Matrix4x4 localToWorldMatrix
        {
            get
            {
                Matrix4x4 local = Matrix4x4.TRS(_localPosition, _localRotation, _localScale);
                return _parent == null ? local : _parent.localToWorldMatrix * local;
            }
        }

        public Matrix4x4 worldToLocalMatrix
        {
            get
            {
                Matrix4x4 local = Matrix4x4.InverseTRS(_localPosition, _localRotation, _localScale);
                return _parent == null ? local : local * _parent.worldToLocalMatrix;
            }
        }

        public void SetPositionAndRotation(Vector3 position, Quaternion rotation) { this.position = position; this.rotation = rotation; }

        public Vector3 TransformPoint(Vector3 position)
        {
            Vector3 p = _localPosition + _localRotation * Vector3.Scale(_localScale, position);
            return _parent == null ? p : _parent.TransformPoint(p);
        }

        public Vector3 InverseTransformPoint(Vector3 position)
        {
            Vector3 p = _parent == null ? position : _parent.InverseTransformPoint(position);
            Vector3 q = Quaternion.Inverse(_localRotation) * (p - _localPosition);
            return new Vector3(Div(q.x, _localScale.x), Div(q.y, _localScale.y), Div(q.z, _localScale.z));
        }

        public Vector3 TransformDirection(Vector3 direction) => rotation * direction;
        public Vector3 InverseTransformDirection(Vector3 direction) => Quaternion.Inverse(rotation) * direction;

        static float Div(float a, float b) => Math.Abs(b) > 1e-12f ? a / b : 0f;

        public void SetParent(Transform p) => SetParent(p, true);

        public void SetParent(Transform parent, bool worldPositionStays)
        {
            if (parent == _parent) return;
            // Unity's editor refuses to restructure a prefab instance (moving a child of it elsewhere), outside Play mode
            if (!Application.isPlaying && _parent != null && !gameObject._prefabInstance && InPrefabInstance())
            {
                Sim.Errors.Add($"Cannot restructure Prefab instance: {gameObject.name} is a child of a prefab instance (unpack it first)");
                return;
            }
            Vector3 worldPosition = position; Quaternion worldRotation = rotation; Vector3 worldScale = lossyScale;
            SetParentRaw(parent);
            if (worldPositionStays)
            {
                position = worldPosition;
                rotation = worldRotation;
                Vector3 ps = parent != null ? parent.lossyScale : Vector3.one;
                _localScale = new Vector3(Div(worldScale.x, ps.x), Div(worldScale.y, ps.y), Div(worldScale.z, ps.z));
            }
            gameObject.RefreshLifecycle();
        }

        bool InPrefabInstance()
        {
            for (Transform t = this; t != null; t = t.parent) if (t.gameObject._prefabInstance) return true;
            return false;
        }

        internal void SetParentRaw(Transform parent)
        {
            _parent?._children.Remove(this);
            _parent = parent;
            parent?._children.Add(this);
            // A scene object parented under an asset (or the other way round) follows its new owner.
            if (parent != null && parent.gameObject._isAsset != gameObject._isAsset)
                gameObject.MarkAsset(parent.gameObject._isAsset, parent.gameObject._assetPath);
        }
    }

    public sealed class RectTransform : Transform
    {
        public Vector2 anchorMin { get; set; }
        public Vector2 anchorMax { get; set; }
        public Vector2 pivot { get; set; }
        public Vector2 anchoredPosition { get; set; }
        public Vector2 sizeDelta { get; set; }
        /// <summary>For a rect that does not stretch: its size about its pivot.</summary>
        public Rect rect => new Rect(-pivot.x * sizeDelta.x, -pivot.y * sizeDelta.y, sizeDelta.x, sizeDelta.y);
        public Vector2 offsetMin { get; set; }
        public Vector2 offsetMax { get; set; }
        internal override void CopyLocalFrom(Transform other)
        {
            base.CopyLocalFrom(other);
            if (other is RectTransform r) { anchorMin = r.anchorMin; anchorMax = r.anchorMax; pivot = r.pivot; anchoredPosition = r.anchoredPosition; sizeDelta = r.sizeDelta; }
        }
    }

    public static class Time
    {
        public static float time => Sim.TimeNow;
        public static float fixedTime => Sim.TimeNow;
        public static float maximumDeltaTime { get => Sim.MaxDeltaTime; set => Sim.MaxDeltaTime = value; }
        public static float deltaTime => Sim.InFixedStep ? Sim.FixedDeltaTime : Sim.DeltaTime;
        public static float unscaledTime => Sim.UnscaledNow;
        public static float unscaledDeltaTime => Sim.UnscaledDeltaTime;
        public static float realtimeSinceStartup => Sim.UnscaledNow;
        public static int frameCount => Sim.FrameCount;

        /// <summary>Unity refuses values outside 0..100 with an error and keeps the old one.</summary>
        public static float timeScale
        {
            get => Sim.TimeScale;
            set
            {
                if (float.IsNaN(value) || value < 0f || value > 100f) { Sim.Errors.Add("Time.timeScale is out of range. Needs to be between 0 and 100."); return; }
                Sim.TimeScale = value;
            }
        }

        /// <summary>Unity clamps the physics step to at least 0.0001 s; asking for less is a bug in the caller.</summary>
        public static float fixedDeltaTime
        {
            get => Sim.FixedDeltaTime;
            set
            {
                if (float.IsNaN(value) || value < 0.0001f) { Sim.Warnings.Add("Time.fixedDeltaTime below 0.0001 is not supported (clamped)."); value = 0.0001f; }
                Sim.FixedDeltaTime = value;
            }
        }
    }

    public class Application
    {
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
#pragma warning disable CS0067
        public static event LogCallback logMessageReceived;
#pragma warning restore CS0067
        public static bool isPlaying => Sim.PlayMode;
        public static bool isMobilePlatform => Sim.Mobile;
        /// <summary>Unity started from the command line with -batchmode (a build server): no one to show a dialog to.</summary>
        public static bool isBatchMode { get; internal set; }
        /// <summary>The project's Assets folder, as Unity gives it (forward slashes).</summary>
        public static string dataPath { get; internal set; } = DefaultDataPath;
        /// <summary>The app's own folder: here one in the system's temporary folder, for this test run only.</summary>
        public static string persistentDataPath { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RageRoomTests-" + System.Diagnostics.Process.GetCurrentProcess().Id);
        internal const string DefaultDataPath = "C:/Users/Player/RageRoomProject/Assets";
        public static int targetFrameRate { get; set; } = -1;
        public static event Action quitting;
        internal static void RaiseQuitting() => quitting?.Invoke();
        /// <summary>Quits the game (a built player; in the Editor Unity only stops Play mode). The stand-in raises quitting, as the player does.</summary>
        public static void Quit() => RaiseQuitting();
        internal static void ResetStatics() { targetFrameRate = -1; quitting = null; Screen.sleepTimeout = SleepTimeout.SystemSetting; isBatchMode = false; dataPath = DefaultDataPath; }
    }

    public static class SystemInfo
    {
        public static int systemMemorySize => Sim.SystemMemoryMB;
        public static int graphicsMemorySize => Sim.GraphicsMemoryMB;
        public static int processorCount => Sim.ProcessorCount;
        public static string deviceModel => Sim.DeviceModel;
    }

    public sealed class SleepTimeout { public const int NeverSleep = -1; public const int SystemSetting = -2; }

    public sealed class Screen
    {
        public static int width => Sim.ScreenWidth;
        public static int height => Sim.ScreenHeight;
        /// <summary>The part of the screen not covered by a notch or the home bar (the whole screen unless a test sets Sim.SafeAreaOverride).</summary>
        public static Rect safeArea => Sim.SafeAreaOverride ?? new Rect(0f, 0f, Sim.ScreenWidth, Sim.ScreenHeight);
        public static int sleepTimeout { get; set; } = SleepTimeout.SystemSetting;
        public static Resolution currentResolution => new Resolution { width = Sim.ScreenWidth, height = Sim.ScreenHeight, refreshRateRatio = new RefreshRate { numerator = 60, denominator = 1 } };
    }

    public struct RefreshRate
    {
        public uint numerator, denominator;
        public double value => denominator == 0 ? 0.0 : (double)numerator / denominator;
    }

    public struct Resolution
    {
        public int width, height;
        public RefreshRate refreshRateRatio;
    }

    public enum CursorLockMode { None, Locked, Confined }
    public class Cursor { public static CursorLockMode lockState { get; set; } public static bool visible { get; set; } = true; }

    public class Debug
    {
        public static bool isDebugBuild => Sim.DebugBuild;
        public static bool developerConsoleEnabled { get; set; } = true;
        public static void Log(object message) => Sim.Logs.Add(message?.ToString());
        public static void Log(object message, Object context) => Sim.Logs.Add(message?.ToString());
        public static void LogWarning(object message) => Sim.Warnings.Add(message?.ToString());
        public static void LogWarning(object message, Object context) => Sim.Warnings.Add(message?.ToString());
        public static void LogError(object message) => Sim.Errors.Add(message?.ToString());
        public static void LogError(object message, Object context) => Sim.Errors.Add(message?.ToString());
    }

    public struct LayerMask
    {
        int m_Mask;
        public int value { readonly get => m_Mask; set => m_Mask = value; }
        public static implicit operator int(LayerMask mask) => mask.m_Mask;
        public static implicit operator LayerMask(int intVal) { LayerMask mask; mask.m_Mask = intVal; return mask; }
        public static int NameToLayer(string layerName)
        {
            for (int i = 0; i < 32; i++) if (!string.IsNullOrEmpty(Sim.Layers[i]) && Sim.Layers[i] == layerName) return i;
            return -1;
        }
        public static string LayerToName(int layer) => layer >= 0 && layer < 32 ? Sim.Layers[layer] ?? "" : "";
    }
}
