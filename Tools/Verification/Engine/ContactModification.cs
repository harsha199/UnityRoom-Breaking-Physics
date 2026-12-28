// Stand-in for Unity's contact modification (Physics.ContactModifyEvent): PhysX hands each step's contacts for pairs
// where a collider has modifiable contacts to these events, possibly on worker threads, before solving them.
// Sim.RaiseContactModify plays that part: it fills the contacts with PhysX's own combined material values, then raises
// the event on a worker thread, so code that calls main-thread-only Unity API from a handler fails here as it would
// on a device.
#pragma warning disable CS1591
using System;
using System.Threading.Tasks;
using FakeUnity;

namespace Unity.Collections
{
    /// <summary>Just the part of NativeArray the kit reads: length and indexer.</summary>
    public struct NativeArray<T> where T : struct
    {
        readonly T[] m_Items;
        internal NativeArray(T[] items) { m_Items = items; }
        public bool IsCreated => m_Items != null;
        public int Length => m_Items != null ? m_Items.Length : 0;
        public T this[int index] { get => m_Items[index]; set => m_Items[index] = value; }
    }
}

namespace FakeUnity
{
    /// <summary>One contact point of a modifiable pair. A class, so copies of the pair share it, as in PhysX's buffer.</summary>
    internal sealed class FakeContact
    {
        public UnityEngine.Vector3 point, normal;
        public float separation, staticFriction, dynamicFriction, bounciness;
        public bool ignored;
    }

    internal static class PhysXCombine
    {
        // PhysX picks the higher-priority mode of the two: Average < Minimum < Multiply < Maximum.
        static int Priority(UnityEngine.PhysicsMaterialCombine m)
            => m == UnityEngine.PhysicsMaterialCombine.Average ? 0 : m == UnityEngine.PhysicsMaterialCombine.Minimum ? 1
             : m == UnityEngine.PhysicsMaterialCombine.Multiply ? 2 : 3;

        public static float Combine(float a, float b, UnityEngine.PhysicsMaterialCombine ma, UnityEngine.PhysicsMaterialCombine mb)
        {
            UnityEngine.PhysicsMaterialCombine mode = Priority(ma) >= Priority(mb) ? ma : mb;
            switch (mode)
            {
                case UnityEngine.PhysicsMaterialCombine.Minimum: return Math.Min(a, b);
                case UnityEngine.PhysicsMaterialCombine.Multiply: return a * b;
                case UnityEngine.PhysicsMaterialCombine.Maximum: return Math.Max(a, b);
                default: return (a + b) * 0.5f;
            }
        }
    }
}

namespace UnityEngine
{
    public struct PhysicsScene
    {
        public bool IsValid() => true;
    }

    public struct ModifiableContactPair
    {
        internal int m_Collider, m_OtherCollider, m_Body, m_OtherBody;
        internal FakeContact[] m_Contacts;

        public int colliderInstanceID => m_Collider;
        public int otherColliderInstanceID => m_OtherCollider;
        public int bodyInstanceID => m_Body;
        public int otherBodyInstanceID => m_OtherBody;
        public int contactCount => m_Contacts != null ? m_Contacts.Length : 0;

        public Vector3 GetPoint(int i) => m_Contacts[i].point;
        public Vector3 GetNormal(int i) => m_Contacts[i].normal;
        public void SetNormal(int i, Vector3 normal) => m_Contacts[i].normal = normal;
        public float GetSeparation(int i) => m_Contacts[i].separation;
        public float GetStaticFriction(int i) => m_Contacts[i].staticFriction;
        public void SetStaticFriction(int i, float staticFriction) => m_Contacts[i].staticFriction = staticFriction;
        public float GetDynamicFriction(int i) => m_Contacts[i].dynamicFriction;
        public void SetDynamicFriction(int i, float dynamicFriction) => m_Contacts[i].dynamicFriction = dynamicFriction;
        public void IgnoreContact(int i) => m_Contacts[i].ignored = true;
        internal bool IsIgnored(int i) => m_Contacts[i].ignored;
        public float GetBounciness(int i) => m_Contacts[i].bounciness;
        public void SetBounciness(int i, float bounciness) => m_Contacts[i].bounciness = bounciness;
    }

    public partial class Physics
    {
        public static event Action<PhysicsScene, Unity.Collections.NativeArray<ModifiableContactPair>> ContactModifyEvent;
        public static event Action<PhysicsScene, Unity.Collections.NativeArray<ModifiableContactPair>> ContactModifyEventCCD;

        internal static void ClearContactModifyEvents() { ContactModifyEvent = null; ContactModifyEventCCD = null; }

        internal static void RaiseContactModify(bool ccd, ModifiableContactPair[] pairs)
        {
            Action<PhysicsScene, Unity.Collections.NativeArray<ModifiableContactPair>> handler = ccd ? ContactModifyEventCCD : ContactModifyEvent;
            if (handler == null) return;
            var array = new Unity.Collections.NativeArray<ModifiableContactPair>(pairs);
            // PhysX may call this from a worker thread; so does the stand-in.
            Task.Run(() => handler(new PhysicsScene(), array)).GetAwaiter().GetResult();
        }
    }
}
