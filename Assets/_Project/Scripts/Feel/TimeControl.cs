using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The one place that changes Time.timeScale and Time.fixedDeltaTime. Hit-stop, slow motion and pause ask it,
    /// and the game runs at the slowest speed anyone asked for: a hit-stop during slow motion freezes completely,
    /// slow motion carries on after it, and pause beats both. (If each effect set Time.timeScale itself and "put
    /// it back" afterwards, two effects at once would fight, and the game could be left frozen or slowed.)
    ///
    /// Slow motion also shrinks the physics step by the same factor, so debris keeps moving smoothly (the same
    /// number of physics steps per real second), and raises FixedStepChanged so jointed furniture (Assembly) keeps
    /// its joints exactly as strong.
    ///
    /// Everything is timed in real (unscaled) time: a 60 ms hit-stop lasts 60 ms of the player's time at any frame
    /// rate. Created automatically on first use. Removing it (scene change, quitting) puts time back to normal.
    /// </summary>
    [AddComponentMenu("Rage Room/Time Control")]
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public class TimeControl : MonoBehaviour
    {
        [Tooltip("Slow motion shrinks the physics step with it, down to this fraction of normal. Below it the step stays put, which keeps the physics cost bounded however slow you go.")]
        [Range(0.05f, 1f)] public float minPhysicsScale = 0.1f;

        /// <summary>Raised whenever the physics step (Time.fixedDeltaTime) is changed by slow motion.</summary>
        public static event System.Action FixedStepChanged;

        static TimeControl s_instance;

        /// <summary>The scene's time control, created on first use. Null in edit mode or while quitting.</summary>
        public static TimeControl Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Time Control]").AddComponent<TimeControl>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>Physics step when nothing is slowed (your project's Fixed Timestep).</summary>
        public static float BaseFixedDeltaTime => s_instance != null ? s_instance._baseFixedDeltaTime : Time.fixedDeltaTime;

        /// <summary>
        /// Sets the normal physics step (spec §6.12: one per graphics level). Slow motion scales from it, and it's
        /// what the step returns to when every time effect has ended.
        /// </summary>
        public static void SetBaseFixedStep(float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0.001f) seconds = 0.001f;
            if (s_instance == null)
            {
                Time.fixedDeltaTime = seconds;
                return;
            }
            s_instance._baseFixedDeltaTime = seconds;
            Time.fixedDeltaTime = s_instance._physicsScale == 1f ? seconds : seconds * s_instance._physicsScale;
            FixedStepChanged?.Invoke();
        }

        /// <summary>Freeze the game (for a pause menu). Hit-stop and slow motion keep their real-time clocks.</summary>
        public static bool Paused
        {
            get => s_instance != null && s_instance._paused;
            set
            {
                if (!value && s_instance == null) return;
                TimeControl control = Instance;
                if (control == null) return;
                control._paused = value;
                control.Apply();
            }
        }

        /// <summary>True while a hit-stop is holding the game still.</summary>
        public static bool InHitStop => s_instance != null && Time.unscaledTime + Tolerance < s_instance._hitStopEnd;

        /// <summary>True while slow motion (including its ease back to full speed) is running.</summary>
        public static bool InSlowMotion => s_instance != null && Time.unscaledTime + Tolerance < s_instance._slowEaseEnd;

        /// <summary>
        /// Stop game time for 'seconds' of real time (scale 0 = frozen). A longer or deeper request extends the one
        /// in progress; a shorter one changes nothing.
        /// </summary>
        public static void HitStop(float seconds, float scale = 0f)
        {
            if (!(seconds > 0f)) return;
            TimeControl control = Instance;
            if (control == null) return;
            float now = Time.unscaledTime;
            bool running = now + Tolerance < control._hitStopEnd;
            control._hitStopScale = running ? Mathf.Min(control._hitStopScale, Mathf.Clamp01(scale)) : Mathf.Clamp01(scale);
            control._hitStopEnd = Mathf.Max(control._hitStopEnd, now + seconds);
            control.Apply();
        }

        /// <summary>
        /// Run the game at 'scale' (0..1) for 'hold' seconds of real time, then ease back to full speed over 'easeOut'
        /// seconds. A request while slow motion is running replaces it.
        /// </summary>
        public static void SlowMotion(float scale, float hold, float easeOut)
        {
            TimeControl control = Instance;
            if (control == null) return;
            float now = Time.unscaledTime;
            control._slowScale = Mathf.Clamp(scale, 0.01f, 1f);
            control._slowHoldEnd = now + Mathf.Max(0f, hold);
            control._slowEaseEnd = control._slowHoldEnd + Mathf.Max(0f, easeOut);
            control.Apply();
        }

        /// <summary>
        /// Run the game no faster than 'scale' (0..1) until <see cref="ReleaseScale"/> is called with the same owner: the
        /// weapon menu holds time at a tenth while it is open. Holds don't expire by themselves and aren't cancelled by
        /// <see cref="CancelEffects"/>; each owner has one hold (asking again changes its scale). The slowest of every
        /// hold, hit-stop, slow motion and pause wins. A hold whose owner is a destroyed Unity object lets go by itself.
        /// </summary>
        public static void HoldScale(object owner, float scale)
        {
            if (owner == null) return;
            TimeControl control = Instance;
            if (control == null) return;
            scale = float.IsNaN(scale) ? 1f : Mathf.Clamp01(scale);
            for (int i = 0; i < control._holds.Count; i++)
            {
                if (!ReferenceEquals(control._holds[i].owner, owner)) continue;
                control._holds[i] = (owner, scale);
                control.Apply();
                return;
            }
            control._holds.Add((owner, scale));
            control.Apply();
        }

        /// <summary>Let go of a <see cref="HoldScale"/>. Harmless if this owner holds nothing.</summary>
        public static void ReleaseScale(object owner)
        {
            if (s_instance == null || owner == null) return;
            for (int i = 0; i < s_instance._holds.Count; i++)
            {
                if (!ReferenceEquals(s_instance._holds[i].owner, owner)) continue;
                s_instance._holds.RemoveAt(i);
                s_instance.Apply();
                return;
            }
        }

        /// <summary>Cancel hit-stop and slow motion (pause and holds stay as they are).</summary>
        public static void CancelEffects()
        {
            if (s_instance == null) return;
            s_instance._hitStopEnd = s_instance._slowHoldEnd = s_instance._slowEaseEnd = float.NegativeInfinity;
            s_instance.Apply();
        }

        // A frame that starts within this much of an effect's end counts as after it (absorbs float rounding).
        const float Tolerance = 1e-4f;

        float _baseFixedDeltaTime = 0.02f;
        bool _paused;
        float _hitStopEnd = float.NegativeInfinity;
        float _hitStopScale;
        float _slowScale = 1f;
        float _slowHoldEnd = float.NegativeInfinity;
        float _slowEaseEnd = float.NegativeInfinity;
        float _physicsScale = 1f;
        readonly System.Collections.Generic.List<(object owner, float scale)> _holds = new System.Collections.Generic.List<(object, float)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            // Static events survive between play sessions when domain reload is off; old scenes' listeners must go.
            FixedStepChanged = null;
            s_instance = null;
        }

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;
            _baseFixedDeltaTime = Time.fixedDeltaTime;
        }

        void OnDisable()
        {
            if (s_instance != this) return;
            // Never leave the game frozen or slowed.
            Time.timeScale = 1f;
            if (_physicsScale != 1f)
            {
                _physicsScale = 1f;
                Time.fixedDeltaTime = _baseFixedDeltaTime;
                FixedStepChanged?.Invoke();
            }
        }

        void OnEnable()
        {
            if (s_instance == this) Apply();
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void Update() => Apply();

        void Apply()
        {
            float now = Time.unscaledTime;

            float slow = 1f;
            if (now + Tolerance < _slowEaseEnd)
            {
                if (now + Tolerance < _slowHoldEnd)
                {
                    slow = _slowScale;
                }
                else
                {
                    float t = Mathf.Clamp01((now - _slowHoldEnd) / Mathf.Max(1e-4f, _slowEaseEnd - _slowHoldEnd));
                    slow = Mathf.Lerp(_slowScale, 1f, t * t * (3f - 2f * t));
                }
            }

            float scale = slow;
            if (now + Tolerance < _hitStopEnd) scale = Mathf.Min(scale, _hitStopScale);
            for (int i = _holds.Count - 1; i >= 0; i--)
            {
                if (_holds[i].owner is Object unityOwner && unityOwner == null) { _holds.RemoveAt(i); continue; } // its owner was destroyed
                scale = Mathf.Min(scale, _holds[i].scale);
            }
            if (_paused) scale = 0f;
            if (Time.timeScale != scale) Time.timeScale = scale;

            // Physics follows slow motion; while frozen it doesn't run at all, so leave its step alone.
            if (scale > 0f)
            {
                float physics = scale >= 1f ? 1f : Mathf.Max(minPhysicsScale, scale);
                if (Mathf.Abs(physics - _physicsScale) > 1e-4f || (physics == 1f && _physicsScale != 1f))
                {
                    _physicsScale = physics;
                    Time.fixedDeltaTime = physics == 1f ? _baseFixedDeltaTime : _baseFixedDeltaTime * physics;
                    FixedStepChanged?.Invoke();
                }
            }
        }
    }
}
