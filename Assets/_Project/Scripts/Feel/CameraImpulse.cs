using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Camera jolts for impacts. Put it on its own object between the look pivot and the camera
    /// (Camera Pivot > Camera Shake > Main Camera); Create Test Room Scene does this for you.
    ///
    /// Three layers, all in real time, so they keep moving through a hit-stop (the fighting-game freeze):
    ///  - shake: smooth noise scaled by trauma squared. Each hit adds trauma, which drains away. Squaring makes
    ///    small hits barely move the view and big ones really rock it;
    ///  - kick: the view is knocked a couple of degrees and springs back with a little overshoot;
    ///  - punch: the field of view narrows for an instant (and a little while you wind up a swing).
    ///
    /// The offsets exist only for the eyes: they are applied after gameplay (LateUpdate) and removed before the
    /// next gameplay update, so aiming and the weapon's hit detection never see them.
    /// FeelSettings.ShakeScale scales all of it (0 turns it off for players who get motion sick).
    /// </summary>
    [AddComponentMenu("Rage Room/Camera Impulse")]
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public class CameraImpulse : MonoBehaviour
    {
        [Tooltip("Camera whose field of view punches. Leave empty to use the camera under this object.")]
        public Camera targetCamera;

        [Header("Shake")]
        [Tooltip("Largest shake (degrees) at full trauma: pitch, yaw, roll.")]
        public Vector3 maxShakeAngles = new Vector3(2f, 1.6f, 2.4f);

        [Tooltip("Largest position shake (m) at full trauma. Keep it tiny: rotation sells the shake, moving the camera can push it into walls.")]
        [Min(0f)] public float maxShakeOffset = 0.012f;

        [Tooltip("How fast the shake wobbles (Hz).")]
        [Min(0.1f)] public float shakeFrequency = 18f;

        [Tooltip("Trauma lost per second. 1.6 drains a full jolt in about 0.6 s.")]
        [Min(0.01f)] public float traumaDecay = 1.6f;

        [Header("Kick and punch (springs)")]
        [Tooltip("Spring stiffness: higher snaps back faster.")]
        [Min(1f)] public float springStiffness = 380f;

        [Tooltip("1 = settles without overshoot; lower overshoots a little, which reads as a recoil.")]
        [Range(0.1f, 1.5f)] public float springDamping = 0.45f;

        [Header("Wind-up")]
        [Tooltip("The field of view narrows by this much (degrees) at a full wind-up, building tension before the swing.")]
        [Range(0f, 10f)] public float chargeSqueeze = 2.5f;

        static CameraImpulse s_main;

        /// <summary>The active camera rig (the last one enabled).</summary>
        public static CameraImpulse Main => s_main;

        /// <summary>Current trauma, 0..1.</summary>
        public float Trauma => _trauma;

        float _trauma;
        float _time;
        float _seed;
        Vector3 _kick, _kickVelocity;   // degrees, degrees per second
        float _fov, _fovVelocity;       // degrees, degrees per second
        float _charge, _chargeTarget;
        float _baseFov;
        bool _fovApplied;

        /// <summary>Add trauma (0..1). The shake grows with trauma squared.</summary>
        public void AddTrauma(float amount)
        {
            if (amount > 0f) _trauma = Mathf.Clamp01(_trauma + amount);
        }

        /// <summary>
        /// Knock the view by about 'eulerDegrees' (pitch, yaw, roll) and the field of view by about 'fovDegrees'
        /// (negative zooms in); both spring back.
        /// </summary>
        public void Kick(Vector3 eulerDegrees, float fovDegrees)
        {
            // An underdamped spring that starts at rest with velocity v peaks at v / w x PeakFactor.
            float launch = Omega / PeakFactor(springDamping);
            _kickVelocity += eulerDegrees * launch;
            _fovVelocity += fovDegrees * launch;
        }

        /// <summary>How wound-up the swing is (0..1), for the wind-up squeeze.</summary>
        public void SetCharge(float charge01) => _chargeTarget = Mathf.Clamp01(charge01);

        float Omega => Mathf.Sqrt(springStiffness);

        static float PeakFactor(float zeta)
        {
            if (zeta >= 0.999f) return 1f / 2.71828f; // critically damped
            float root = Mathf.Sqrt(1f - zeta * zeta);
            return Mathf.Exp(-zeta / root * Mathf.Atan2(root, zeta));
        }

        void Awake()
        {
            if (targetCamera == null) targetCamera = GetComponentInChildren<Camera>();
            _seed = Random.Range(0f, 100f);
        }

        void OnEnable() => s_main = this;

        void OnDisable()
        {
            if (s_main == this) s_main = null;
            Restore();
            _trauma = 0f;
            _kick = _kickVelocity = Vector3.zero;
            _fov = _fovVelocity = 0f;
            _charge = _chargeTarget = 0f;
        }

        // Before gameplay: the rig is at rest, so aiming and hit detection never see the shake.
        void Update() => Restore();

        // After gameplay: work out this frame's offsets (real time) and apply them for rendering.
        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // a long hitch shouldn't explode the springs
            if (dt > 0f) Simulate(dt);

            float scale = FeelSettings.ShakeScale;
            float shake = _trauma * _trauma * scale;
            Vector3 angles = _kick * scale;
            Vector3 offset = Vector3.zero;
            if (shake > 0f)
            {
                float t = _time * shakeFrequency;
                angles += new Vector3(maxShakeAngles.x * Noise(1, t), maxShakeAngles.y * Noise(2, t), maxShakeAngles.z * Noise(3, t)) * shake;
                offset = new Vector3(Noise(4, t), Noise(5, t), Noise(6, t)) * (maxShakeOffset * shake);
                offset = Vector3.ClampMagnitude(offset, maxShakeOffset);
            }
            transform.localRotation = Quaternion.Euler(angles);
            transform.localPosition = offset;

            if (targetCamera != null)
            {
                float fovOffset = (_fov - chargeSqueeze * _charge) * scale;
                _baseFov = targetCamera.fieldOfView; // whatever gameplay set this frame
                if (fovOffset != 0f)
                {
                    targetCamera.fieldOfView = _baseFov + fovOffset;
                    _fovApplied = true;
                }
            }
        }

        void Simulate(float dt)
        {
            _time = Mathf.Repeat(_time + dt, 1000f); // keeps the noise input small (float precision) over long sessions
            _trauma = Mathf.Max(0f, _trauma - traumaDecay * dt);

            // Springs in small steps: stable at any frame rate.
            float k = springStiffness;
            float c = 2f * springDamping * Omega;
            int steps = Mathf.CeilToInt(dt / (1f / 240f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                _kickVelocity += (-k * _kick - c * _kickVelocity) * h;
                _kick += _kickVelocity * h;
                _fovVelocity += (-k * _fov - c * _fovVelocity) * h;
                _fov += _fovVelocity * h;
            }
            if (_kick.sqrMagnitude < 1e-8f && _kickVelocity.sqrMagnitude < 1e-6f) _kick = _kickVelocity = Vector3.zero;
            if (Mathf.Abs(_fov) < 1e-4f && Mathf.Abs(_fovVelocity) < 1e-3f) _fov = _fovVelocity = 0f;

            // Squeeze in gently while winding up; let go fast when the swing starts.
            float rate = _chargeTarget > _charge ? 4f : 25f;
            _charge = Mathf.MoveTowards(_charge, _chargeTarget, rate * dt);
        }

        void Restore()
        {
            transform.localRotation = Quaternion.identity;
            transform.localPosition = Vector3.zero;
            if (_fovApplied && targetCamera != null) targetCamera.fieldOfView = _baseFov;
            _fovApplied = false;
        }

        float Noise(int channel, float t) => Mathf.PerlinNoise(_seed + channel * 17.31f, t) * 2f - 1f;
    }
}
