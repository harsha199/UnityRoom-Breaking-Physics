using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The dishwasher's door (spec §6.10): latched shut (kinematic) until you press E at it or a blow of at least
    /// <see cref="openImpulse"/> N·s lands on it. Then it is let go on a hinge along its bottom edge, limited to 0-95
    /// degrees, and swings down under its own weight.
    /// </summary>
    /// <remarks>
    /// The door is its own item (dishwasher_door): the dishwasher's body is hollow so plates can stand in it, and a
    /// single convex collider for body and door together would fill the tub.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DishwasherDoor : MonoBehaviour
    {
        [Tooltip("The body the door hangs from: the dishwasher's own. Set when the room is built.")]
        public Rigidbody body;

        [Tooltip("The least blow (N·s) that knocks the latch open.")]
        [Min(0f)] public float openImpulse = 15f;

        [Tooltip("How far the door swings open, degrees.")]
        [Range(1f, 180f)] public float openAngle = 95f;

        HingeJoint _joint;
        Rigidbody _own;

        /// <summary>The hinge, once the door has been let go (null while it is latched).</summary>
        public HingeJoint Joint => _joint;

        public bool IsOpen => _joint != null;

        void Awake() => _own = GetComponent<Rigidbody>();

        // The door sits in the dishwasher's opening, touching its frame: the two never push each other apart.
        void Start()
        {
            if (body == null) return;
            Collider[] mine = GetComponentsInChildren<Collider>();
            Collider[] frame = body.GetComponentsInChildren<Collider>();
            for (int i = 0; i < mine.Length; i++)
                for (int j = 0; j < frame.Length; j++)
                    Physics.IgnoreCollision(mine[i], frame[j], true);
        }

        void OnEnable() => MeleeWeapon.AnyStruck += OnStruck;

        void OnDisable() => MeleeWeapon.AnyStruck -= OnStruck;

        void OnStruck(MeleeHit hit)
        {
            if (IsOpen || hit.collider == null || hit.collider.GetComponentInParent<DishwasherDoor>() != this) return;
            Strike(hit.impulse);
        }

        // A thrown or falling thing: the engine's own contact impulse.
        void OnCollisionEnter(Collision collision)
        {
            if (!IsOpen) Strike(collision.impulse.magnitude);
        }

        /// <summary>A blow of this many N·s. Opens the door if it is hard enough. True if it did.</summary>
        public bool Strike(float impulse)
        {
            if (IsOpen || impulse < openImpulse) return false;
            Open();
            return true;
        }

        /// <summary>Lets the door go: it swings open on its hinge.</summary>
        public void Open()
        {
            if (IsOpen) return;
            if (_own == null) _own = GetComponent<Rigidbody>();
            _own.isKinematic = false;
            _joint = gameObject.AddComponent<HingeJoint>();
            _joint.connectedBody = body;
            _joint.anchor = Vector3.zero; // the door's origin is the middle of its bottom edge
            _joint.axis = Vector3.right;  // along its width: positive swings the top out of the front
            _joint.useLimits = true;
            _joint.limits = new JointLimits { min = 0f, max = openAngle };
            _joint.enableCollision = false;
        }
    }
}
