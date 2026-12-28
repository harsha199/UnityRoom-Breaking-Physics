using UnityEngine;
using UnityEngine.Rendering;
#if RAGEROOM_URP
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom
{
    /// <summary>
    /// Makes a graphics level real: the render scale and MSAA of the URP asset, shadow distance and cascades, the frame
    /// rate, the physics step and the budgets every system reads from <see cref="LevelBudgets"/>. The only writer of
    /// <see cref="LevelBudgets.Current"/>. (In the editor the URP asset keeps the last level played; the next launch
    /// applies the saved level again, so nothing is left to clean up.)
    /// </summary>
    public static class GraphicsApplier
    {
        /// <summary>The numbers for a level. An unknown level gets High's.</summary>
        public static LevelRow Rows(GraphicsLevel level)
        {
            switch (level)
            {
                case GraphicsLevel.Low: return new LevelRow { renderScale = 0.7f, shadowDistance = 8f, shadowCascades = 1, msaa = 1, defaultFrameCap = 30, ambientOcclusion = false };
                case GraphicsLevel.Medium: return new LevelRow { renderScale = 0.85f, shadowDistance = 12f, shadowCascades = 1, msaa = 1, defaultFrameCap = 60, ambientOcclusion = false };
                case GraphicsLevel.Ultra: return new LevelRow { renderScale = 1f, shadowDistance = 25f, shadowCascades = 4, msaa = 4, defaultFrameCap = 60, ambientOcclusion = true };
                default: return new LevelRow { renderScale = 1f, shadowDistance = 18f, shadowCascades = 2, msaa = 4, /* 4.3: cheap on a phone's tile GPU, clean neon edges */ defaultFrameCap = 60, ambientOcclusion = true };
            }
        }

        /// <summary>Applies a level and a frame cap (30, 60 or 120; anything else becomes 60).</summary>
        public static void Apply(GraphicsLevel level, int frameCap)
        {
            level = GameSettings.ClampLevel(level);
            if (frameCap != 30 && frameCap != 60 && frameCap != 120) frameCap = 60;
            LevelRow row = Rows(level);
            LevelBudgets.Current = level;
            QualitySettings.shadowDistance = row.shadowDistance;
            QualitySettings.shadowCascades = row.shadowCascades;
#if RAGEROOM_URP
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = row.renderScale;
                urp.shadowDistance = row.shadowDistance;       // URP ignores QualitySettings for these
                urp.shadowCascadeCount = row.shadowCascades;
                urp.msaaSampleCount = row.msaa;
            }
#endif
            Application.targetFrameRate = frameCap;
            TimeControl.SetBaseFixedStep(LevelBudgets.PhysicsStep);
        }

        /// <summary>
        /// At launch: on a first run with Auto on, pick the level for this device (and its default frame rate), then apply
        /// whatever is saved. 'deviceClass' is <see cref="AutoLevel.DeviceClass"/>.
        /// </summary>
        public static void ApplySaved(string deviceClass)
        {
            if (SettingsStore.IsFirstRun)
            {
                SettingsStore.IsFirstRun = false;
                if (GameSettings.AutoLevel)
                {
                    GameSettings.Level = AutoLevel.Pick(SystemInfo.systemMemorySize, SystemInfo.graphicsMemorySize, SystemInfo.processorCount, deviceClass);
                    GameSettings.FrameCap = Rows(GameSettings.Level).defaultFrameCap;
                }
            }
            Apply(GameSettings.Level, GameSettings.FrameCap);
        }
    }
}
