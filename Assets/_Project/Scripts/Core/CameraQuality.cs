using UnityEngine;
using UnityEngine.Rendering;
#if RAGEROOM_URP
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom
{
    /// <summary>
    /// Keeps the view camera from doing GPU work the screen never shows, in every room:
    ///  - edges are smoothed once: with MSAA on (High, Ultra) the camera's SMAA passes are off;
    ///  - the screen is copied (the "opaque texture") only while something on the visor is bending it.
    /// One is made at launch and survives scene changes.
    /// </summary>
    [AddComponentMenu("Rage Room/Camera Quality")]
    [DefaultExecutionOrder(1000)] // after the visor and everything else has decided what is on screen
    public sealed class CameraQuality : MonoBehaviour
    {
        static CameraQuality s_instance;

        /// <summary>Makes one that survives scene changes. Called once at launch.</summary>
        public static void EnsureExists()
        {
            if (!Application.isPlaying || AppState.Quitting) return;
            if (s_instance != null) return;
            var go = new GameObject("[Camera Quality]");
            DontDestroyOnLoad(go);
            go.AddComponent<CameraQuality>();
        }

        void Awake() => s_instance = this;

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

#if RAGEROOM_URP
        Camera _camera;
        UniversalAdditionalCameraData _data;
        AntialiasingMode _authored; // what the scene's camera was built with

        void LateUpdate()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Camera view = Camera.main;
            if (urp == null || view == null) return;
            if (view != _camera)
            {
                if (_data != null) { _data.antialiasing = _authored; _data.requiresColorTexture = false; } // the other view may come back
                _camera = view;
                _data = view.GetUniversalAdditionalCameraData();
                _authored = _data.antialiasing;
            }

            AntialiasingMode smoothing = urp.msaaSampleCount > 1 ? AntialiasingMode.None : _authored;
            if (_data.antialiasing != smoothing) _data.antialiasing = smoothing;

            Visor visor = Visor.Main;
            bool bending = visor != null && !visor.Covered && visor.Refracting && visor.ActiveCount > 0;
            if (_data.requiresColorTexture != bending) _data.requiresColorTexture = bending;
        }
#endif
    }
}
