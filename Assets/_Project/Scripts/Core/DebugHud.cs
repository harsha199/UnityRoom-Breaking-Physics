using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;

namespace RageRoom
{
    /// <summary>
    /// A small on-screen readout so you can watch the budgets work while you play: frame rate, live debris
    /// against its cap, busy sound voices, what the sound comes out of, and how the last hit was felt (its weight and freeze). F1 toggles it on
    /// desktop; untick 'Visible' to hide it on a phone.
    /// For real performance numbers use Unity's Profiler; this is a quick sanity check.
    /// </summary>
    [AddComponentMenu("Rage Room/Debug HUD")]
    [DisallowMultipleComponent]
    public class DebugHud : MonoBehaviour
    {
        public bool visible = true;

        float _smoothedFrameTime = 1f / 60f;
        float _nextRefresh;
        string _text = "";
        GUIStyle _style;
        string _error = ""; // the latest one, so a phone test can report it without a cable

        void Awake()
        {
            useGUILayout = false; // we only draw one label; skip Unity's layout pass
            // Players don't see it: IMGUI and the text it builds make garbage every frame. Development builds keep it.
            if (Application.isMobilePlatform && !Debug.isDebugBuild) enabled = false;
        }

        void OnEnable() => Application.logMessageReceived += Keep;
        void OnDisable() => Application.logMessageReceived -= Keep;

        void Keep(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception) _error = "\nerror: " + (message.Length > 90 ? message.Substring(0, 90) : message);
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) visible = !visible;

            _smoothedFrameTime = Mathf.Lerp(_smoothedFrameTime, Time.unscaledDeltaTime, 0.05f);
            if (!visible || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f; // rebuilding the text 4 times a second is plenty

            float fps = 1f / Mathf.Max(_smoothedFrameTime, 1e-4f);
            DebrisManager debris = DebrisManager.Instance;
            ImpactAudio sound = ImpactAudio.Instance;
            _text = Mathf.RoundToInt(fps) + " fps"
                + (debris != null ? "   debris " + debris.LiveCount + "/" + debris.AwakeBodies + " (" + debris.FrozenCount + " settled)" : "")
                + (sound != null ? "   voices " + sound.ActiveVoices + "/" + sound.voices : "")
                + "   memory " + (Profiler.GetTotalAllocatedMemoryLong() >> 20) + " MB"
                + ClothLine()
                + (OutputWatcher.Line.Length > 0 ? "\n" + OutputWatcher.Line : "")
                + (SoundLog.Verdict.Length > 0 ? "\n" + SoundLog.Verdict : "")
                + (ImpactFeel.LastHitSummary.Length > 0 ? "\n" + ImpactFeel.LastHitSummary : "")
                + _error;
        }

        // cloth cost, shown once a scene has cloth (spec §6.12)
        static string ClothLine()
        {
            ClothWorld cloth = ClothWorld.Existing;
            return cloth != null ? "   cloth " + cloth.LastFrameMs.ToString("0.0") + " ms (" + cloth.ActiveParticles + " active)" : "";
        }

        void OnGUI()
        {
            if (!visible || MenuState.AnyOpen) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40) };
                _style.normal.textColor = Color.white;
                _style.wordWrap = true;
            }
            float left = Screen.safeArea.x + 12f; // clear of the Dynamic Island
            // wraps before the damage box in the top centre
            float box = Screen.width * 0.5f - HudConsole.Width * 0.5f / HudMesh.UnitsPerPixel;
            // below the WEAPONS button in the top left corner, which hid the last hit's N·s
            GUI.Label(new Rect(left, Screen.height * 0.19f, box - left - 12f, _style.fontSize * 14f), _text, _style);
        }
    }
}
