using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>
    /// Picks up any loose thing (spec §6.7): press E, or tap it on a phone. It floats in front of you, held by a spring,
    /// and stays a real body: sweep a bottle into the table and it hits the table. Hold the button and let go to throw it
    /// (a throw puts about 60 J into it, however heavy it is), or press E again to put it down.
    /// </summary>
    [AddComponentMenu("Rage Room/Grabber")]
    [DisallowMultipleComponent]
    public class Grabber : MonoBehaviour
    {
        [Tooltip("The view you grab with. Leave empty to use the camera under this object.")]
        public Camera viewCamera;

        [Tooltip("How far away you can grab something (m), from your eyes.")]
        [Min(0.5f)] public float reach = 2.5f;

        [Tooltip("The heaviest thing you can lift (kg). A chair and the like count as the whole piece.")]
        [Min(0.1f)] public float maxMass = 8f;

        [Tooltip("How far in front of your eyes it floats (m).")]
        [Min(0.2f)] public float holdDistance = 0.7f;

        [Header("The hold: a spring and a damper")]
        [Tooltip("How stiffly it follows your view (rad/s). 12 takes a moment to catch up, like a held thing does.")]
        [Min(1f)] public float omega0 = 12f;

        [Tooltip("1 is critically damped; a little less feels lively without bouncing.")]
        [Range(0.2f, 2f)] public float zeta = 0.9f;

        [Tooltip("The most force your arm gives it (N), weight included: 150 N holds 8 kg and still moves it.")]
        [Min(10f)] public float maxForce = 150f;

        [Tooltip("It lets go by itself if it gets stuck this far (m) from where you hold it.")]
        [Min(0.3f)] public float breakDistance = 1.2f;

        [Tooltip("Use the left mouse button to throw (desktop and Editor).")]
        public bool mouseInput = true;

        /// <summary>What you are holding, or null.</summary>
        public Rigidbody Held { get; private set; }

        /// <summary>0..1 how wound-up the throw is.</summary>
        public float Power01 { get; private set; }

        /// <summary>True from the button going down to letting go, while holding something.</summary>
        public bool IsWindingUp => _winding;

        public event Action<Rigidbody> Grabbed;
        public event Action<Rigidbody> Dropped;

        bool _winding;
        float _wound;

        /// <summary>Every enabled grabber (Reset room lets go of what they hold).</summary>
        internal static readonly System.Collections.Generic.List<Grabber> s_enabled = new System.Collections.Generic.List<Grabber>(2);

        void OnEnable() { if (!s_enabled.Contains(this)) s_enabled.Add(this); }
        void OnDisable() => s_enabled.Remove(this);

        void Awake()
        {
            if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
        }

        /// <summary>
        /// The force that holds a thing at 'error' metres from where it should be, moving at 'velocity': a critically damped
        /// spring (m x (w0^2 x error - 2 z w0 x velocity)) plus enough to carry its weight, never more than 'maxForce'.
        /// </summary>
        public static Vector3 HoldForce(Vector3 error, Vector3 velocity, float mass, Vector3 gravity, float omega0, float zeta, float maxForce)
        {
            Vector3 spring = mass * (omega0 * omega0 * error - 2f * zeta * omega0 * velocity);
            return Vector3.ClampMagnitude(spring - mass * gravity, maxForce);
        }

        /// <summary>Grab what is under the crosshair. False if nothing there can be lifted.</summary>
        public bool TryGrab()
        {
            if (viewCamera == null) return false;
            return TryGrab(new Ray(viewCamera.transform.position, viewCamera.transform.forward));
        }

        /// <summary>Grab what the ray hits (a tap on a phone).</summary>
        public bool TryGrab(Ray ray)
        {
            if (Held != null) return false;
            int mask = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask;
            if (!Physics.Raycast(ray, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore)) return false;
            Rigidbody body = hit.collider.attachedRigidbody;
            if (body == null || body.isKinematic) return false;                       // fixed in place
            if (body.GetComponent<Throwable>() != null) return false;                 // thrown things are picked up by walking over them
            var assembly = body.GetComponentInParent<Assembly>();
            float mass = assembly != null ? assembly.ConnectedMass(body) : body.mass;  // a chair is lifted whole
            if (mass > maxMass) return false;
            Held = body;
            Power01 = 0f;
            _winding = false;
            body.WakeUp();
            Grabbed?.Invoke(body);
            return true;
        }

        /// <summary>Put it down, with no speed added.</summary>
        public void Drop()
        {
            Rigidbody body = Held;
            if (body == null) return;
            Held = null;
            _winding = false;
            Power01 = 0f;
            Dropped?.Invoke(body);
        }

        /// <summary>Throw it with 'power01' of the wind-up: 60 J at full power, a tenth of that for a toss.</summary>
        public void Throw(float power01)
        {
            Rigidbody body = Held;
            if (body == null) return;
            Vector3 aim = viewCamera != null ? viewCamera.transform.forward : transform.forward;
            float speed = ThrowPhysics.SpeedForEnergy(body.mass, ThrowPhysics.EnergyFor(power01), ThrowPhysics.SpeedCap);
            Drop();
            body.linearVelocity = ThrowPhysics.LaunchVelocity(aim, speed);
            ThrownHit.Arm(body, ThrowPhysics.SpeedForEnergy(body.mass, ThrowPhysics.EnergyFor(1f), ThrowPhysics.SpeedCap));
            body.WakeUp();
        }

        /// <summary>Start winding up a throw (button pressed). Only while holding something.</summary>
        public void BeginWindup()
        {
            if (Held == null || _winding) return;
            _winding = true;
            _wound = 0f;
            Power01 = 0f;
        }

        /// <summary>Throw (button released).</summary>
        public void Release()
        {
            if (!_winding) return;
            float power = Mathf.Clamp01(_wound / ThrowPhysics.WindupSeconds);
            _winding = false;
            Throw(power);
        }

        void Update()
        {
            if (Held == null) return;
            if (mouseInput) ReadMouse();
            if (_winding)
            {
                _wound += Time.deltaTime;
                Power01 = Mathf.Clamp01(_wound / ThrowPhysics.WindupSeconds);
            }
        }

        void ReadMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame) BeginWindup();
            // A release always counts: the cursor can be freed mid-wind-up (Esc, the weapon menu), and the wind-up must still end.
            if (mouse.leftButton.wasReleasedThisFrame) { if (PauseMenu.AnyOpen) { _winding = false; Power01 = 0f; } else Release(); }
        }

        void FixedUpdate()
        {
            Rigidbody body = Held;
            if (body == null) return;
            if (!body.gameObject.activeInHierarchy || viewCamera == null) { Drop(); return; }
            Transform view = viewCamera.transform;
            Vector3 error = view.position + view.forward * holdDistance - body.worldCenterOfMass;
            if (error.magnitude > breakDistance) { Drop(); return; } // wedged behind something
            body.AddForce(HoldForce(error, body.linearVelocity, body.mass, Physics.gravity, omega0, zeta, maxForce), ForceMode.Force);
            body.angularVelocity = Vector3.Lerp(body.angularVelocity, Vector3.zero, 0.1f); // a hand steadies what it holds
        }
    }
}
