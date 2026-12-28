using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>
    /// Throws the stones and balls and rolls the bowling ball (spec §6.7). Hold the button to wind up (up to 0.7 s), let
    /// go to throw: faster the longer you held, 3 degrees above where you look. Look down 25 degrees or more and the
    /// bowling ball is rolled along the floor instead. What you can throw is what is in your pouch; things you threw come
    /// back when you walk over them.
    /// </summary>
    [AddComponentMenu("Rage Room/Throw Controller")]
    [DisallowMultipleComponent]
    public class ThrowController : MonoBehaviour
    {
        public Arsenal arsenal;
        public ThrowablePool pool;

        [Tooltip("The extinguisher: a full one sprays instead of being thrown. Leave empty if there is none.")]
        public Extinguisher extinguisher;

        [Tooltip("While this holds something, the button throws that instead.")]
        public Grabber grabber;

        [Tooltip("The view you aim with. Leave empty to use the camera under this object.")]
        public Camera viewCamera;

        [Tooltip("Use the left mouse button (desktop and Editor).")]
        public bool mouseInput = true;

        /// <summary>Raised for every throw, with the body that was thrown.</summary>
        public event Action<Rigidbody, WeaponDef> Thrown;

        /// <summary>0..1 how wound-up the throw is.</summary>
        public float Power01 { get; private set; }

        /// <summary>True from the button going down to letting go.</summary>
        public bool IsWindingUp => _winding != null;

        readonly Dictionary<WeaponDef, Pouch> _pouches = new Dictionary<WeaponDef, Pouch>();
        WeaponDef _winding;
        float _held;

        /// <summary>True for a weapon that is thrown or rolled, and for the extinguisher once its spray is out.</summary>
        public static bool Throws(WeaponDef def) => def != null && (def.kind == WeaponKind.Thrown || def.kind == WeaponKind.Rolled || def.kind == WeaponKind.Spray);

        /// <summary>What you carry of this weapon.</summary>
        public Pouch PouchFor(WeaponDef def)
        {
            if (!_pouches.TryGetValue(def, out Pouch pouch))
                _pouches[def] = pouch = new Pouch(ThrowPhysics.CapacityFor(def.id, def.kind));
            return pouch;
        }

        /// <summary>True if the weapon in your hands is thrown or rolled (whether or not any is left in the pouch).</summary>
        public bool HoldsThrowable => arsenal != null && Throws(arsenal.Current) && !Sprays;

        /// <summary>The extinguisher is in your hands with spray left: the button sprays it, it does not throw it.</summary>
        bool Sprays => arsenal != null && arsenal.Current != null && arsenal.Current.kind == WeaponKind.Spray && extinguisher != null && !extinguisher.IsEmpty;

        /// <summary>True if the weapon in your hands is thrown and you have one to throw.</summary>
        public bool CanThrow => HoldsThrowable && PouchFor(arsenal.Current).Count > 0;

        void Awake()
        {
            if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
            // What it all sounds like. Rooms built before these existed get them too.
            if (GetComponent<ThrownVoice>() == null) gameObject.AddComponent<ThrownVoice>();
            if (extinguisher != null && extinguisher.GetComponent<SprayVoice>() == null) extinguisher.gameObject.AddComponent<SprayVoice>();
        }

        void Start()
        {
            if (pool == null) return;
            if (pool.collector == null) pool.collector = transform;
            pool.canTake = d => PouchFor(d).Count < PouchFor(d).Capacity;
            pool.Returned += OnReturned;
            if (arsenal != null)
                foreach (WeaponDef def in arsenal.weapons)
                    if (Throws(def)) pool.Warm(def); // everything is made now, so a throw never has to create anything
        }

        void OnDestroy()
        {
            if (pool != null) pool.Returned -= OnReturned;
        }

        void OnReturned(WeaponDef def) => PouchFor(def).Return();

        void Update()
        {
            float dt = Time.deltaTime;
            foreach (Pouch pouch in _pouches.Values) pouch.Tick(dt);
            if (mouseInput) ReadMouse();
            if (_winding != null)
            {
                if (arsenal == null || arsenal.Current != _winding) { _winding = null; Power01 = 0f; return; } // you changed weapon
                _held += dt;
                Power01 = Mathf.Clamp01(_held / ThrowPhysics.WindupSeconds);
            }
        }

        void ReadMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame) BeginWindup();
            // A release always counts: the cursor can be freed mid-wind-up (Esc, the weapon menu), and the wind-up must still end.
            if (mouse.leftButton.wasReleasedThisFrame) { if (PauseMenu.AnyOpen) { _winding = null; Power01 = 0f; } else Release(); }
        }

        /// <summary>Start winding up (button pressed). Nothing happens unless you hold a thrown weapon and have one to throw.</summary>
        public void BeginWindup()
        {
            if (_winding != null || !CanThrow) return;
            if (grabber != null && grabber.Held != null) return;
            _winding = arsenal.Current;
            _held = 0f;
            Power01 = 0f;
        }

        /// <summary>Throw (button released).</summary>
        public void Release()
        {
            WeaponDef def = _winding;
            _winding = null;
            if (def == null || arsenal == null || arsenal.Current != def || pool == null) return;
            if (!PouchFor(def).TryTake()) return;

            Transform view = viewCamera != null ? viewCamera.transform : transform;
            Vector3 aim = view.forward;
            float lookDown = -Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
            float power = Mathf.Clamp01(_held / ThrowPhysics.WindupSeconds);
            Power01 = 0f;

            Rigidbody body;
            if (def.kind == WeaponKind.Rolled && ThrowPhysics.IsRoll(lookDown)) body = Roll(def, view, power);
            else if (def.kind == WeaponKind.Rolled) body = Heave(def, view, aim, power);
            else if (def.kind == WeaponKind.Spray) body = Hurl(def, view, aim, power);
            else body = Throw(def, view, aim, power);
            if (body != null) ThrownHit.Arm(body, FullSpeed(def, body, lookDown));
            if (body != null) Thrown?.Invoke(body, def);
            else PouchFor(def).Return(); // nothing could be thrown: keep it
        }

        /// <summary>The speed this throw would have had at full wind-up: what its hit is measured against.</summary>
        float FullSpeed(WeaponDef def, Rigidbody body, float lookDown)
        {
            if (def.kind == WeaponKind.Rolled) return ThrowPhysics.IsRoll(lookDown) ? ThrowPhysics.RollSpeed(1f) : ThrowPhysics.OverhandBowlSpeed(1f);
            if (def.kind == WeaponKind.Spray) return ThrowPhysics.SpeedForEnergy(def.mass, ThrowPhysics.EnergyFor(1f), ThrowPhysics.SpeedCap);
            return ThrowPhysics.LaunchSpeed(1f, ThrowPhysics.MaxSpeedFor(body.TryGetComponent(out Throwable t) ? t.ModelId : def.id));
        }

        /// <summary>Radius (m) of a round weapon (the bowling ball), from its model.</summary>
        public float RadiusOf(WeaponDef def)
        {
            var real = def.prefab != null ? def.prefab.GetComponent<RealBody>() : null;
            if (real != null && real.rollRadius > 0f) return real.rollRadius;
            var sphere = def.prefab != null ? def.prefab.GetComponentInChildren<SphereCollider>() : null;
            return sphere != null ? sphere.radius : 0.1f;
        }

        Rigidbody Roll(WeaponDef def, Transform view, float power)
        {
            Vector3 along = view.forward;
            along.y = 0f;
            if (along.sqrMagnitude < 1e-4f) along = transform.forward;
            along.Normalize();
            float radius = RadiusOf(def);
            float speed = ThrowPhysics.RollSpeed(power);
            Vector3 feet = transform.position;
            Vector3 at = new Vector3(view.position.x, feet.y + radius, view.position.z) + along * ThrowPhysics.RollStartAhead;
            return pool.Spawn(def, 0, at, along * speed, ThrowPhysics.RollSpin(along, speed, radius));
        }

        Rigidbody Heave(WeaponDef def, Transform view, Vector3 aim, float power)
        {
            Vector3 at = view.position + aim * 0.45f + Vector3.down * 0.1f;
            return pool.Spawn(def, 0, at, ThrowPhysics.LaunchVelocity(aim, ThrowPhysics.OverhandBowlSpeed(power)), Vector3.zero);
        }

        /// <summary>An empty extinguisher thrown like anything else: 60 J at full wind-up, so 5.2 m/s for 4.5 kg.</summary>
        Rigidbody Hurl(WeaponDef def, Transform view, Vector3 aim, float power)
        {
            float speed = ThrowPhysics.SpeedForEnergy(def.mass, ThrowPhysics.EnergyFor(power), ThrowPhysics.SpeedCap);
            Vector3 at = view.position + aim * 0.45f + Vector3.down * 0.1f;
            return pool.Spawn(def, 0, at, ThrowPhysics.LaunchVelocity(aim, speed), UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(3f, 8f));
        }

        Rigidbody Throw(WeaponDef def, Transform view, Vector3 aim, float power)
        {
            GameObject[] models = def.variants != null && def.variants.Length > 0 ? def.variants : new[] { def.prefab };
            int variant = ThrowPhysics.PicksShapeAtRandom(def.id) ? UnityEngine.Random.Range(0, models.Length)
                        : arsenal.BallIsFootball ? models.Length - 1 : 0;
            string model = models[variant] != null ? models[variant].name : def.id;
            float speed = ThrowPhysics.LaunchSpeed(power, ThrowPhysics.MaxSpeedFor(model));
            Vector3 at = view.position + aim * 0.45f + Vector3.down * 0.1f;
            return pool.Spawn(def, variant, at, ThrowPhysics.LaunchVelocity(aim, speed), SpinFor(model, aim));
        }

        /// <summary>Stones tumble 5-15 rad/s on a random axis; a baseball leaves with 20 rad/s of backspin; a football spins 5 rad/s about its flight.</summary>
        static Vector3 SpinFor(string model, Vector3 aim)
        {
            if (model.Contains("baseball"))
            {
                Vector3 across = Vector3.Cross(Vector3.up, aim);
                return across.sqrMagnitude < 1e-6f ? Vector3.zero : -across.normalized * 20f;
            }
            if (model.Contains("football")) return aim.normalized * 5f;
            return UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(5f, 15f);
        }
    }
}
