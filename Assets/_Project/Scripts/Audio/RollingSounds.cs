using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The sound of things rolling and sliding (spec §6.9). Each frame it reads the rolling contacts the physics reported
    /// and gives the loop voices to the loudest ones at the listener: the loop's volume and pitch follow the speed, it
    /// fades in and out, and a sliding body is quieter and lower than a rolling one. A heavy round body with a thump sound
    /// (the bowling ball) also thumps once for every full turn it makes. One is created automatically on first use.
    /// </summary>
    [AddComponentMenu("Rage Room/Rolling Sounds")]
    [DisallowMultipleComponent]
    public class RollingSounds : MonoBehaviour
    {
        [Tooltip("Ground speed (m/s) at which a roll reaches full volume.")]
        [Min(0.1f)] public float fullVolumeSpeed = 2f;

        [Tooltip("Below this speed (m/s) a body makes no rolling sound.")]
        [Min(0f)] public float minimumSpeed = 0.05f;

        static RollingSounds s_instance;

        /// <summary>The scene's rolling sounds, created on first use. Null in edit mode or while quitting.</summary>
        public static RollingSounds Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Rolling Sounds]").AddComponent<RollingSounds>();
                return s_instance;
            }
        }

        struct Candidate
        {
            public RealWorldPhysics.RollingReport report;
            public float volume, pitch, priority;
        }

        readonly List<Candidate> _candidates = new List<Candidate>();
        readonly Dictionary<RealBody, int> _loops = new Dictionary<RealBody, int>();
        readonly Dictionary<RealBody, float> _turned = new Dictionary<RealBody, float>();
        readonly HashSet<RealBody> _keep = new HashSet<RealBody>();
        readonly List<RealBody> _gone = new List<RealBody>();
        Transform _listener;

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void Update()
        {
            RealWorldPhysics world = RealWorldPhysics.Existing;
            ImpactAudio audio = ImpactAudio.Instance;
            _candidates.Clear();
            _keep.Clear();
            if (world != null && audio != null)
            {
                List<RealWorldPhysics.RollingReport> reports = world.RollingReports;
                for (int i = 0; i < reports.Count; i++)
                {
                    RealWorldPhysics.RollingReport report = reports[i];
                    RealBody body = report.body;
                    if (body == null) continue;
                    Thump(body, report);
                    if (body.rollLoop == null || !body.rollLoop.HasClips || report.groundSpeed < minimumSpeed) continue;
                    if (report.motion == SoundChoice.ContactMotion.None && report.groundSpeed < minimumSpeed * 4f) continue;

                    bool sliding = report.motion == SoundChoice.ContactMotion.Sliding;
                    float volume = Mathf.Clamp01(report.groundSpeed / fullVolumeSpeed) * (sliding ? 0.6f : 1f);
                    float pitch = Mathf.Lerp(0.85f, 1.25f, Mathf.Clamp01(report.groundSpeed / 3f)) * (sliding ? 0.85f : 1f);
                    _candidates.Add(new Candidate { report = report, volume = volume, pitch = pitch, priority = volume / Mathf.Max(1f, DistanceToListener(report.position)) });
                }
                _candidates.Sort((a, b) => b.priority.CompareTo(a.priority));
                for (int i = 0; i < _candidates.Count; i++)
                {
                    Candidate c = _candidates[i];
                    RealBody body = c.report.body;
                    int handle = ImpactAudio.RequestLoop(body, body.rollLoop, c.report.position, c.volume, c.pitch);
                    if (handle < 0) continue; // the loudest already have the voices
                    ImpactAudio.UpdateLoop(handle, c.report.position, c.volume, c.pitch);
                    _loops[body] = handle;
                    _keep.Add(body);
                }
            }

            if (_turned.Count > 64) // bodies that were destroyed while counting turns
            {
                _gone.Clear();
                foreach (RealBody body in _turned.Keys) if (body == null) _gone.Add(body);
                foreach (RealBody body in _gone) _turned.Remove(body);
            }

            // Everything that no longer rolls (or lost its voice) fades out.
            _gone.Clear();
            foreach (KeyValuePair<RealBody, int> pair in _loops)
                if (pair.Key == null || !_keep.Contains(pair.Key)) _gone.Add(pair.Key);
            foreach (RealBody body in _gone)
            {
                ImpactAudio.ReleaseLoop(_loops[body]);
                _loops.Remove(body);
            }
        }

        // One thump for every full turn of a heavy round body that rolls (not slides).
        void Thump(RealBody body, RealWorldPhysics.RollingReport report)
        {
            if (body.rollThump == null || !body.rollThump.HasClips || report.motion != SoundChoice.ContactMotion.Rolling) return;
            _turned.TryGetValue(body, out float angle);
            angle += report.turn;
            const float fullTurn = 2f * Mathf.PI;
            while (angle >= fullTurn)
            {
                angle -= fullTurn;
                ImpactAudio.Play(body.rollThump, report.position, Mathf.Clamp(0.4f + 0.4f * report.groundSpeed / fullVolumeSpeed, 0.4f, 0.9f), body.transform);
            }
            _turned[body] = angle;
        }

        float DistanceToListener(Vector3 position)
        {
            if (_listener == null) _listener = PlayerView.Ears;
            return _listener != null ? (position - _listener.position).magnitude : 0f;
        }
    }
}
