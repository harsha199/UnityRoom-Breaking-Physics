using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Watches the frame time while Auto graphics is on. If frames keep missing the target for ten seconds of real
    /// time it steps the level down once (never more than once a session, never up, never below Low), applies it and
    /// saves it. A slow frame here and there never counts: good frames wipe misses out twice as fast as they pile up,
    /// and a frame over a quarter second (a scene loading) is ignored altogether. A manual choice (Auto off) stops it.
    /// </summary>
    [AddComponentMenu("Rage Room/Auto Watch")]
    public sealed class AutoWatch : MonoBehaviour
    {
        public const float SecondsToStepDown = 10f;
        const float MissFactor = 1.2f;   // 20% over the target frame time counts as a miss
        const float LoadHitch = 0.25f;

        static bool s_stepped;
        static AutoWatch s_instance;
        float _missed;

        /// <summary>A new session: the step-down is available again (tests, and a fresh launch).</summary>
        public static void ResetSession() => s_stepped = false;

        /// <summary>Makes one that survives scene changes. Called once at launch.</summary>
        public static void EnsureExists()
        {
            if (!Application.isPlaying || AppState.Quitting) return;
            if (s_instance != null) return;
            var go = new GameObject("[Auto Watch]");
            DontDestroyOnLoad(go);
            go.AddComponent<AutoWatch>();
        }

        void Awake() => s_instance = this;

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void Update()
        {
            Feed(Time.unscaledDeltaTime, TargetSeconds(Application.targetFrameRate, (float)Screen.currentResolution.refreshRateRatio.value));
        }

        /// <summary>
        /// How long a frame should take: the frame cap, but never faster than the screen can show (a 120 fps cap on a 60 Hz
        /// screen is judged at 60, or every frame would count as missed).
        /// </summary>
        public static float TargetSeconds(int cap, float refreshHz)
        {
            float fps = cap > 0 ? cap : 60f;
            if (refreshHz > 1f && refreshHz < fps) fps = refreshHz;
            return 1f / fps;
        }

        /// <summary>One frame: how long it took and how long it should have.</summary>
        public void Feed(float frameSeconds, float targetSeconds)
        {
            if (s_stepped || !GameSettings.AutoLevel) { _missed = 0f; return; }
            if (!(frameSeconds > 0f) || frameSeconds > LoadHitch || !(targetSeconds > 0f)) return;
            if (frameSeconds > targetSeconds * MissFactor) _missed += frameSeconds;
            else _missed = Mathf.Max(0f, _missed - frameSeconds * 2f);
            if (_missed < SecondsToStepDown) return;
            s_stepped = true;
            _missed = 0f;
            if (GameSettings.Level > GraphicsLevel.Low)
            {
                GameSettings.Level = GameSettings.Level - 1;
                GraphicsApplier.Apply(GameSettings.Level, GameSettings.FrameCap);
            }
        }
    }
}
