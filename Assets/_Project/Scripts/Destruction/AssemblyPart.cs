using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Added automatically by Assembly to every part that has a joint. Unity only tells the object that owns
    /// a joint when that joint breaks; this passes the news up to the Assembly.
    /// </summary>
    [AddComponentMenu("")] // hidden from the Add Component menu
    [DisallowMultipleComponent]
    public class AssemblyPart : MonoBehaviour
    {
        internal Assembly owner;

        // Called by Unity just before it removes a joint on this object that was overloaded.
        void OnJointBreak(float breakForce)
        {
            if (owner != null) owner.OnJointBrokenByPhysics(this, breakForce);
        }
    }
}
