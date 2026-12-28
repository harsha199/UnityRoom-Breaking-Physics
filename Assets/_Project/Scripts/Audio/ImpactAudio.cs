using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace RageRoom
{
    /// <summary>
    /// Pooled 3D sound player with a hard voice limit (spec §6.9). A shelf of glasses can ask for dozens of sounds in one
    /// frame; this keeps the ones loudest at the listener, drops the rest, and rate-limits debris clinks so the mix stays
    /// clean and the CPU stays cool. 26 voices: 18 for one-shots (3 of them kept for the biggest pieces of a break), 6 for loops (rolling and sliding) and 2 for the
    /// weapon being swung, so none ever takes a voice another needs. A sound made by a thing that moves goes with it. Each voice darkens with distance (a low-pass filter) and takes more of the room's
    /// reverb the further away it is. On headphones everything but small clinks is placed all round the head
    /// (<see cref="HeadphoneSound"/>), and when Unity restarts its audio the sounds go on where they were. One is created automatically if the scene has none.
    /// </summary>
    [AddComponentMenu("Rage Room/Impact Audio")]
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class ImpactAudio : MonoBehaviour
    {
        [Tooltip("One-shot sounds that can play at once. Unity's default real-voice limit is 32; with the loops this leaves room for music and UI.")]
        [Range(4, 26)] public int oneShotVoices = 18;

        [Tooltip("Looping sounds (rolling, sliding) that can play at once. Their own voices: they never take a one-shot's.")]
        [Range(0, 8)] public int loopVoices = 6;

        [Tooltip("Debris clinks allowed per second. A glass pile asks for hundreds; about 25 sounds just as rich.")]
        [Min(1)] public int maxDebrisClinksPerSecond = 25;

        [Tooltip("Optional mixer group. Put an SFX Reverb on it for that echoing plywood-room sound.")]
        public AudioMixerGroup output;

        [Tooltip("Full volume within this distance (m).")]
        [Min(0.01f)] public float minDistance = 1f;

        [Tooltip("Sounds further away than this (m) aren't played at all.")]
        [Min(0.1f)] public float maxDistance = 30f;

        /// <summary>One-shot voices nothing but a promised landing may use: a big piece coming down is always heard.</summary>
        public const int LandingVoices = 3;

        /// <summary>Fade time of a loop starting or stopping, seconds.</summary>
        public const float LoopFade = 0.15f;

        /// <summary>One object's sounds are spaced at least this far apart, seconds.</summary>
        public const float ClaimSpacing = 0.06f;

        /// <summary>The swung weapon's own voices: the body of the whoosh and its bright edge (<see cref="SwingVoice"/>).</summary>
        public const int SwingVoices = 2;

        /// <summary>The swing is at full volume within this distance (m): how far the tip is from your ear must not shape the whoosh.</summary>
        public const float SwingMinDistance = 3f;

        /// <summary>All the pooled voices.</summary>
        public int voices => oneShotVoices + loopVoices + SwingVoices;

        struct Voice
        {
            public AudioSource source;
            public float startTime, endTime;
            public float priority;
            public bool around;      // placed all round the head on headphones; a small clink only goes left and right
            public bool promised;    // a big piece landing: nothing takes its voice while it plays
            public Transform follow; // the thing that makes the sound, while it plays; null = it stays where it was
            public Vector3 offset;   // from it, in its own directions
        }

        struct LoopVoice
        {
            public AudioSource source;
            public object owner;
            public int generation;
            public bool active, releasing;
            public float volume, pitch, gain, priority, setVolume, fade;
        }

        static ImpactAudio s_instance;

        /// <summary>The scene's audio player, created on first use. Null in edit mode or while quitting.</summary>
        public static ImpactAudio Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Impact Audio]").AddComponent<ImpactAudio>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>The same without creating one.</summary>
        internal static ImpactAudio Existing => s_instance;

        Voice[] _voices = new Voice[0];
        LoopVoice[] _loops = new LoopVoice[0];
        AudioSource[] _swing = new AudioSource[0];
        readonly Dictionary<int, float> _claims = new Dictionary<int, float>();
        readonly List<int> _stale = new List<int>();
        float _debrisTokens;
        Transform _listener;

        float BurstAllowance => Mathf.Max(1f, maxDebrisClinksPerSecond * 0.25f);

        /// <summary>How many of the pooled voices (one-shots and loops) are playing right now.</summary>
        public int ActiveVoices
        {
            get
            {
                float now = Time.unscaledTime;
                int busy = 0;
                for (int i = 0; i < _voices.Length; i++)
                    if (_voices[i].endTime > now) busy++;
                for (int i = 0; i < _loops.Length; i++)
                    if (_loops[i].active) busy++;
                for (int i = 0; i < _swing.Length; i++)
                    if (_swing[i] != null && _swing[i].isPlaying) busy++;
                return busy;
            }
        }

        /// <summary>How many one-shots and loops should be sounding and are not: more than 0 only after Unity has restarted its audio.</summary>
        public static int Missing
        {
            get
            {
                if (s_instance == null) return 0;
                int missing = 0;
                foreach (Voice v in s_instance._voices)
                    if (v.endTime > Time.unscaledTime && v.source != null && !v.source.isPlaying) missing++;
                foreach (LoopVoice l in s_instance._loops)
                    if (l.active && !l.source.isPlaying) missing++;
                return missing;
            }
        }

        /// <summary>Play a sound from a set at a position. Loudness 0..1. It moves with 'follow' (the thing that makes it) if there is one.</summary>
        public static void Play(SoundSet set, Vector3 position, float loudness, Transform follow = null)
        {
            if (set == null || !set.HasClips) return;
            ImpactAudio audio = Instance;
            if (audio != null) audio.PlayInternal(set, position, loudness, false, 1f, follow);
        }

        /// <summary>Like Play, but rate-limited and lower priority: for fragments clinking together.</summary>
        public static void PlayDebris(SoundSet set, Vector3 position, float loudness, float pitchScale = 1f, Transform follow = null)
        {
            if (set == null || !set.HasClips) return;
            ImpactAudio audio = Instance;
            if (audio != null) audio.PlayInternal(set, position, loudness, true, pitchScale, follow);
        }

        /// <summary>
        /// A piece of something broken comes down. An ordinary one counts as debris: limited in number, and first to go. A
        /// 'promised' one (<see cref="BigPieces"/>) is always heard: it has voices kept for it, and when those are busy it takes
        /// the least of the others, never another promised one that is still sounding. Returns true if it plays.
        /// </summary>
        public static bool PlayLanding(SoundSet set, Vector3 position, float loudness, float pitchScale, Transform follow, bool promised)
        {
            if (set == null || !set.HasClips) return false;
            ImpactAudio audio = Instance;
            return audio != null && audio.PlayInternal(set, position, loudness, !promised, pitchScale, follow, promised);
        }

        /// <summary>
        /// Play the recording that fits a blow (spec §6.9): the layer by impulse (N·s), the volume by how it compares with
        /// the sound's loud impulse (its heavy threshold), the pitch by the piece's size (m). 'source' (an object or null)
        /// is the thing that made the sound: one object makes no more than one sound each 60 ms,
        /// and its sound moves with it.
        /// </summary>
        public static void PlayLayered(LayeredSound sound, Vector3 position, float impulse, float size, float mass, Object source, float gain = 1f)
        {
            if (sound == null || !sound.HasClips) return;
            ImpactAudio audio = Instance;
            if (audio == null) return;
            float loudness = SoundChoice.Volume(impulse, Mathf.Max(sound.heavyAt, 1e-3f)) * Mathf.Clamp01(gain);
            if (loudness <= 0f) return;
            SoundSet set = sound.Pick(impulse, Random.value);
            if (set == null || !set.HasClips) return;
            if (!TryClaim(source)) return;
            Transform follow = source is Component part ? part.transform : source is GameObject thing ? thing.transform : null;
            audio.PlayInternal(set, position, loudness, false, SoundChoice.SizePitch(size, sound.referenceSize, Random.value), follow);
            // A heavy thing landing adds the weight of it hitting the ground.
            if (SoundChoice.HeavyThud(mass) && sound.thud != null && sound.thud.HasClips)
                audio.PlayInternal(sound.thud, position, loudness, false, 1f, follow);
        }

        /// <summary>
        /// Play one named layer of a layered sound at a loudness (0..1): for a break, whose layers are chosen by what broke
        /// (the crack, the body of a split, the body of a shatter) and not by the blow's strength.
        /// </summary>
        public static void PlayLayer(LayeredSound sound, SoundChoice.Layer layer, Vector3 position, float loudness, float size, Object source)
        {
            if (sound == null) return;
            SoundSet set = sound.Of(layer);
            if (set == null || !set.HasClips) return;
            ImpactAudio audio = Instance;
            if (audio == null || !TryClaim(source)) return;
            audio.PlayInternal(set, position, loudness, false, SoundChoice.SizePitch(size, sound.referenceSize, Random.value), null); // a break stays where it broke
        }

        /// <summary>False if this source made a sound within the last 60 ms; otherwise it is noted and true. No source: always true.</summary>
        public static bool TryClaim(Object source)
        {
            if (source == null) return true;
            ImpactAudio audio = Instance;
            return audio == null || audio.ClaimInternal(source.GetInstanceID());
        }

        bool ClaimInternal(int id)
        {
            float now = Time.unscaledTime;
            if (_claims.TryGetValue(id, out float last) && now - last < ClaimSpacing) return false;
            if (_claims.Count >= 256) PruneClaims(now);
            _claims[id] = now;
            return true;
        }

        // The table must not grow with every object that ever made a sound: drop the old entries when it gets big.
        void PruneClaims(float now)
        {
            _stale.Clear();
            foreach (KeyValuePair<int, float> pair in _claims)
                if (now - pair.Value >= ClaimSpacing) _stale.Add(pair.Key);
            for (int i = 0; i < _stale.Count; i++) _claims.Remove(_stale[i]);
        }

        /// <summary>
        /// Start a looping sound for an owner (something rolling or sliding). Returns a handle for UpdateLoop and ReleaseLoop,
        /// or -1 if every loop voice is busy with something louder at the listener. Asking again for the same owner returns
        /// its handle. The loop fades in over 150 ms, or the time given.
        /// </summary>
        public static int RequestLoop(object owner, SoundSet set, Vector3 position, float volume, float pitch, float fade = LoopFade)
        {
            if (owner == null || set == null || !set.HasClips) return -1;
            ImpactAudio audio = Instance;
            return audio != null ? audio.RequestLoopInternal(owner, set, position, volume, pitch, fade) : -1;
        }

        /// <summary>Move a loop and change its volume and pitch. Does nothing for a handle that is no longer live.</summary>
        public static void UpdateLoop(int handle, Vector3 position, float volume, float pitch)
        {
            ImpactAudio audio = s_instance;
            if (audio != null) audio.UpdateLoopInternal(handle, position, volume, pitch);
        }

        /// <summary>End a loop: it fades out over 150 ms, or the time given, and its voice is free again.</summary>
        public static void ReleaseLoop(int handle, float fade = LoopFade)
        {
            ImpactAudio audio = s_instance;
            if (audio != null) audio.ReleaseLoopInternal(handle, fade);
        }

        /// <summary>
        /// The air around the weapon being swung, set anew every frame by <see cref="SwingVoice"/>: where it is, how loud its
        /// low and its bright part are (0..1) and their pitch. The loops start with the first call and run until
        /// <see cref="StopSwingAir"/>. What is set here is what plays: no fade that could lag behind the weapon.
        /// </summary>
        public static void SwingAir(SoundSet low, SoundSet edge, Vector3 position, float lowVolume, float edgeVolume, float pitch)
        {
            ImpactAudio audio = Instance;
            if (audio == null || audio._swing.Length < SwingVoices) return;
            float gain = VolumeBus.Gain(VolumeKind.Effects);
            audio.SetSwing(0, low, position, lowVolume * gain, pitch);
            audio.SetSwing(1, edge, position, edgeVolume * gain, pitch);
        }

        /// <summary>The swing is over: its two loops stop.</summary>
        public static void StopSwingAir()
        {
            ImpactAudio audio = s_instance;
            if (audio == null) return;
            for (int i = 0; i < audio._swing.Length; i++)
            {
                if (audio._swing[i] == null) continue;
                audio._swing[i].volume = 0f;
                audio._swing[i].Stop();
            }
        }

        /// <summary>How loud the swing is at the ear now, its two loops together: read back from what is playing, for the sound log.</summary>
        internal static float SwingHeard
        {
            get
            {
                if (s_instance == null) return 0f;
                float power = 0f;
                foreach (AudioSource source in s_instance._swing)
                {
                    if (source == null || !source.isPlaying) continue;
                    float at = source.volume / Mathf.Max(1f, s_instance.ListenerDistance(source.transform.position) / source.minDistance);
                    power += at * at;
                }
                return Mathf.Sqrt(power);
            }
        }

        void SetSwing(int i, SoundSet set, Vector3 position, float volume, float pitch)
        {
            AudioSource source = _swing[i];
            if (source == null || set == null || !set.HasClips) return;
            source.transform.position = position;
            source.volume = set.volume * Mathf.Clamp01(volume);
            source.pitch = pitch;
            if (source.isPlaying && source.clip == set.clips[0] && source.spatialize == HeadphoneSound.On) return;
            source.clip = set.clips[0];
            Begin(source, true);
            source.timeSamples = Random.Range(0, Mathf.Max(1, source.clip.samples)); // no two swings start on the same air
        }

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;

            _voices = new Voice[oneShotVoices];
            for (int i = 0; i < oneShotVoices; i++) _voices[i].source = NewVoice("Voice " + i);
            _loops = new LoopVoice[loopVoices];
            for (int i = 0; i < loopVoices; i++)
            {
                _loops[i].source = NewVoice("Loop " + i);
                _loops[i].source.loop = true;
            }
            _swing = new AudioSource[SwingVoices];
            for (int i = 0; i < SwingVoices; i++)
            {
                _swing[i] = NewVoice("Swing " + i);
                _swing[i].loop = true;
                _swing[i].minDistance = SwingMinDistance;
            }
            _debrisTokens = BurstAllowance;
        }

        void OnEnable() => OutputWatcher.Changed += GoOn;
        void OnDisable() => OutputWatcher.Changed -= GoOn;

        /// <summary>Starts a source. 'around': through the head filter, if headphones are on.</summary>
        static void Begin(AudioSource source, bool around)
        {
            source.spatialize = around && HeadphoneSound.On; // read when a sound starts, so it is set before
            source.Play();
            if (source.spatialize) source.SetSpatializerFloat(HeadphoneSound.Interpolation, 1f);
        }

        /// <summary>
        /// The output changed. If Unity stopped the sounds, each goes on from where it would be by now, with the volume and
        /// pitch it had. Loops also change over to or from headphone sound; the swing does so by itself (<see cref="SetSwing"/>).
        /// </summary>
        void GoOn()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < _voices.Length; i++)
            {
                AudioSource source = _voices[i].source;
                if (source == null || _voices[i].endTime <= now || source.isPlaying) continue;
                Begin(source, _voices[i].around);
                source.time = Mathf.Min((now - _voices[i].startTime) * Mathf.Abs(source.pitch), source.clip.length * 0.999f);
            }
            for (int i = 0; i < _loops.Length; i++)
            {
                AudioSource source = _loops[i].source;
                if (!_loops[i].active || (source.isPlaying && source.spatialize == HeadphoneSound.On)) continue;
                Begin(source, true);
                source.timeSamples = Random.Range(0, Mathf.Max(1, source.clip.samples));
            }
        }

        AudioSource NewVoice(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f; // fast-moving shards shouldn't warble
            source.outputAudioMixerGroup = output;
            // Further away: duller (a low-pass) and wetter (more of the room's reverb). The curves' x axis is distance in metres.
            source.SetCustomCurve(AudioSourceCurveType.ReverbZoneMix, DistanceCurve(SoundChoice.ReverbMix));
            var filter = go.AddComponent<AudioLowPassFilter>();
            filter.customCutoffCurve = DistanceCurve(SoundChoice.LowPassCutoff);
            return source;
        }

        AnimationCurve DistanceCurve(System.Func<float, float> of)
        {
            var curve = new AnimationCurve();
            const int keys = 16;
            for (int i = 0; i < keys; i++)
            {
                float distance = maxDistance * i / (keys - 1);
                curve.AddKey(distance, of(distance));
            }
            return curve;
        }

        void OnDestroy()
        {
            SoundSurface.Forget();
            if (s_instance == this) s_instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _debrisTokens = Mathf.Min(BurstAllowance, _debrisTokens + maxDebrisClinksPerSecond * dt);
            FollowSources();
            for (int i = 0; i < _loops.Length; i++)
            {
                if (!_loops[i].active) continue;
                float step = dt / _loops[i].fade;
                _loops[i].gain = _loops[i].releasing ? Mathf.Max(0f, _loops[i].gain - step) : Mathf.Min(1f, _loops[i].gain + step);
                if (_loops[i].releasing && _loops[i].gain <= 0f)
                {
                    _loops[i].source.Stop();
                    _loops[i].active = false;
                    _loops[i].owner = null;
                    continue;
                }
                ApplyLoop(i);
            }
        }

        /// <summary>Moves each playing one-shot along with the thing that makes it; once that is gone, its sound rings out where it was.</summary>
        void FollowSources()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < _voices.Length; i++)
            {
                Transform follow = _voices[i].follow;
                if (follow == null) continue;
                if (_voices[i].endTime <= now || !follow.gameObject.activeInHierarchy) _voices[i].follow = null;
                else _voices[i].source.transform.position = follow.position + follow.rotation * _voices[i].offset;
            }
        }

        void ApplyLoop(int i)
        {
            _loops[i].source.volume = _loops[i].setVolume * _loops[i].volume * _loops[i].gain * VolumeBus.Gain(VolumeKind.Effects);
            _loops[i].source.pitch = _loops[i].pitch;
        }

        float ListenerDistance(Vector3 position)
        {
            if (_listener == null) _listener = PlayerView.Ears;
            return _listener != null ? (position - _listener.position).magnitude : 0f;
        }

        bool PlayInternal(SoundSet set, Vector3 position, float loudness, bool debris, float pitchScale, Transform follow, bool promised = false)
        {
            float effectsGain = VolumeBus.Gain(VolumeKind.Effects);
            float distance = ListenerDistance(position);
            string dropped = effectsGain <= 0.0001f ? "slider at 0" // no voice is spent on a sound nobody will hear
                : debris && _debrisTokens < 1f ? "too many clinks"
                : distance > maxDistance ? "too far"
                : !SoundChoice.Audible(loudness, distance) ? "too soft" : null;
            if (dropped != null)
            {
                SoundLog.Dropped(set, position, distance, loudness, dropped, promised);
                return false;
            }

            // Priority is loudness at the listener, so the quietest voice is the first one taken over.
            float priority = (debris ? loudness * 0.5f : loudness) / Mathf.Max(1f, distance);
            int index = promised ? FindKeptVoice() : FindVoice(priority);
            if (index < 0)
            {
                SoundLog.Dropped(set, position, distance, loudness, "louder ones have the voices", promised);
                return false;
            }

            AudioClip clip = set.Pick();
            if (clip == null) return false;
            if (debris) _debrisTokens -= 1f;
            bool took = _voices[index].endTime > Time.unscaledTime;

            AudioSource source = _voices[index].source;
            source.transform.position = position;
            source.clip = clip;
            source.pitch = set.PickPitch() * pitchScale;
            source.volume = set.volume * Mathf.Lerp(0.15f, 1f, loudness) * effectsGain;
            Begin(source, !debris);
            _voices[index].startTime = Time.unscaledTime;
            _voices[index].around = !debris;
            _voices[index].endTime = Time.unscaledTime + clip.length / Mathf.Max(0.05f, Mathf.Abs(source.pitch));
            _voices[index].priority = priority;
            _voices[index].promised = promised;
            _voices[index].follow = follow;
            if (follow != null) _voices[index].offset = Quaternion.Inverse(follow.rotation) * (position - follow.position);
            SoundLog.Sound(source, distance, loudness, index, ActiveVoices, debris, promised, took);
            return true;
        }

        /// <summary>A free voice, or the weakest one if the new sound matters more; -1 to drop the sound.</summary>
        int FindVoice(float priority)
        {
            float now = Time.unscaledTime;
            int weakest = -1;
            float weakestScore = float.MaxValue;
            for (int i = Mathf.Min(LandingVoices, _voices.Length - 1); i < _voices.Length; i++)
            {
                if (_voices[i].source == null) continue;
                if (_voices[i].endTime <= now) return i;
                if (_voices[i].promised) continue;
                // A sound that's nearly finished is cheap to cut off.
                float score = _voices[i].priority * Mathf.Clamp01((_voices[i].endTime - now) / 0.5f);
                if (score < weakestScore)
                {
                    weakestScore = score;
                    weakest = i;
                }
            }
            return weakest >= 0 && priority > weakestScore ? weakest : -1;
        }

        /// <summary>For a promised landing: a kept voice, any free one, the weakest ordinary one, or (every voice a big landing) the one nearest its end.</summary>
        int FindKeptVoice()
        {
            float now = Time.unscaledTime;
            int weakest = -1, ending = -1;
            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i].source == null) continue;
                if (_voices[i].endTime <= now) return i;
                if (ending < 0 || _voices[i].endTime < _voices[ending].endTime) ending = i;
                if (!_voices[i].promised && (weakest < 0 || _voices[i].priority < _voices[weakest].priority)) weakest = i;
            }
            return weakest >= 0 ? weakest : ending;
        }

        int RequestLoopInternal(object owner, SoundSet set, Vector3 position, float volume, float pitch, float fade)
        {
            float priority = volume / Mathf.Max(1f, ListenerDistance(position));
            int free = -1, quietest = -1;
            float quietestPriority = float.MaxValue;
            for (int i = 0; i < _loops.Length; i++)
            {
                if (_loops[i].active && ReferenceEquals(_loops[i].owner, owner) && !_loops[i].releasing)
                    return Handle(i); // this owner already has its loop
                if (!_loops[i].active) { if (free < 0) free = i; continue; }
                if (_loops[i].priority < quietestPriority) { quietestPriority = _loops[i].priority; quietest = i; }
            }
            int slot = free >= 0 ? free : (priority > quietestPriority ? quietest : -1);
            if (slot < 0) return -1;

            AudioClip clip = set.Pick();
            if (clip == null) return -1;
            AudioSource source = _loops[slot].source;
            _loops[slot].generation++;
            _loops[slot].owner = owner;
            _loops[slot].active = true;
            _loops[slot].releasing = false;
            _loops[slot].gain = 0f;
            _loops[slot].fade = Mathf.Max(0.001f, fade);
            _loops[slot].volume = Mathf.Clamp01(volume);
            _loops[slot].setVolume = set.volume;
            _loops[slot].pitch = pitch;
            _loops[slot].priority = priority;
            source.transform.position = position;
            source.clip = clip;
            source.loop = true;
            ApplyLoop(slot);
            Begin(source, true);
            SoundLog.Loop(source, volume, slot);
            return Handle(slot);
        }

        int Handle(int slot) => (_loops[slot].generation << 8) | slot;

        bool TryLoop(int handle, out int slot)
        {
            slot = handle & 0xFF;
            return handle >= 0 && slot < _loops.Length && _loops[slot].active && _loops[slot].generation == (handle >> 8);
        }

        void UpdateLoopInternal(int handle, Vector3 position, float volume, float pitch)
        {
            if (!TryLoop(handle, out int slot) || _loops[slot].releasing) return;
            _loops[slot].source.transform.position = position;
            _loops[slot].volume = Mathf.Clamp01(volume);
            _loops[slot].pitch = pitch;
            _loops[slot].priority = volume / Mathf.Max(1f, ListenerDistance(position));
            ApplyLoop(slot);
        }

        void ReleaseLoopInternal(int handle, float fade)
        {
            if (!TryLoop(handle, out int slot)) return;
            _loops[slot].releasing = true;
            _loops[slot].fade = Mathf.Max(0.001f, fade);
        }
    }
}
