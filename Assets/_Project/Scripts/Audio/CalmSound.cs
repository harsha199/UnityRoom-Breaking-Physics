using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The calm background sound (Settings > Sound > Calm sound), in the menus and in every room. It takes the place of the
    /// room's own tone while it plays. Hard play (<see cref="PlayIntensity"/>) makes it deeper and softer, by a low-pass
    /// filter and less volume: never louder than at rest, and its speed and pitch never change. Every change is a slow
    /// fade: 4 to 8 seconds, however the play or the choice jumps about.
    /// </summary>
    [AddComponentMenu("")] // created automatically
    [DisallowMultipleComponent]
    public sealed class CalmSound : MonoBehaviour
    {
        /// <summary>Seconds from one choice to another.</summary>
        internal const float BlendTime = 5f;
        /// <summary>Seconds to silence when Off is chosen.</summary>
        internal const float OffTime = 1f;
        /// <summary>A choice must stand this long before it is loaded: stepping through the list doesn't start each one.</summary>
        internal const float SettleTime = 0.4f;
        /// <summary>How fast the filter follows the play: after a jump 95% of the way in 5.2 s and 99% in 7.3 s.</summary>
        internal const float FollowTime = 2.2f;
        /// <summary>The filter at rest (Hz): as good as open.</summary>
        internal const float OpenHz = 16000f;
        /// <summary>The volume at the hardest play: 4 dB less.</summary>
        internal const float Softest = 0.63f;
        /// <summary>One plays, one leaves, and one spare for a player who changes their mind.</summary>
        const int Decks = 3;

        sealed class Deck
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public CalmBank.Entry entry;
            public float share;
            public int at; // where it is, for after a restart
        }

        /// <summary>How much of the room's own tone is heard: 1 with no calm sound, 0 while one plays or with Off, which means silence.</summary>
        public static float RoomGain => s_instance != null ? Gain(s_instance._room) : 1f;

        /// <summary>0 = as at rest, 1 = as deep and soft as it gets.</summary>
        public static float Depth => s_instance != null ? s_instance._depth : 0f;

        internal static CalmBank Bank;

        /// <summary>What it is doing now, for the sound log.</summary>
        internal struct State
        {
            public string name;
            public float volume, cutoff; // all that plays together, and the filter of the one that stays
            public int playing;
            public bool settled;         // no fade from one sound to another is going on
        }

        /// <summary>False if there is no calm sound in the project.</summary>
        internal static bool Look(out State now)
        {
            now = default;
            if (s_instance == null) return false;
            float power = 0f;
            foreach (Deck deck in s_instance._decks)
            {
                if (deck.entry == null) continue;
                now.playing++;
                power += deck.source.volume * deck.source.volume;
                if (deck.entry == s_instance._wanted)
                {
                    now.cutoff = deck.filter.cutoffFrequency;
                    now.settled = deck.share >= 1f;
                }
            }
            now.volume = Mathf.Sqrt(power);
            now.settled = now.playing == 0 || (now.settled && now.playing == 1);
            now.name = CalmBank.Names[s_instance._wanted != null ? (int)s_instance._wanted.choice : 0];
            return true;
        }

        static CalmSound s_instance;
        readonly Deck[] _decks = new Deck[Decks];
        CalmBank.Entry _wanted;
        CalmChoice _asked;
        float _askedFor = float.MaxValue, _room = 1f, _depth, _depthSpeed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Restart()
        {
            s_instance = null;
            Bank = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void EnsureExists()
        {
            if (s_instance != null || !Application.isPlaying) return;
            if (Bank == null) Bank = Resources.Load<CalmBank>(CalmBank.ResourceName);
            if (Bank == null) return; // Setup Project hasn't made it: the rooms keep their own tone
            var go = new GameObject("[Calm Sound]");
            DontDestroyOnLoad(go);
            go.AddComponent<CalmSound>();
        }

        void Awake()
        {
            s_instance = this;
            for (int i = 0; i < Decks; i++)
            {
                var go = new GameObject("Calm " + (i + 1));
                go.transform.SetParent(transform, false);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = true;
                source.spatialBlend = 0f;
                source.bypassReverbZones = true; // it is not in the room
                source.priority = 0;             // the first to keep its voice
                source.volume = 0f;
                _decks[i] = new Deck { source = source, filter = go.AddComponent<AudioLowPassFilter>() };
            }
            _asked = GameSettings.Calm;
            if (_asked == CalmChoice.Off) _room = 0f;
        }

        void OnEnable() => OutputWatcher.Changed += GoOn;
        void OnDisable() => OutputWatcher.Changed -= GoOn;

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        // Unity restarted its audio and stopped the loop. It fades in again from where it was; the two beating tones only for headphones.
        void GoOn()
        {
            foreach (Deck deck in _decks)
            {
                if (deck.entry == null || deck.source.isPlaying) continue;
                deck.share = 0f;
                if (deck.entry != Choose()) { Free(deck); continue; }
                deck.source.volume = 0f;
                deck.source.Play();
                deck.source.timeSamples = deck.at;
            }
        }

        /// <summary>What should play now. The Alpha beat is two tones, one for each ear: from a speaker they would mix.</summary>
        CalmBank.Entry Choose()
        {
            if (_asked == CalmChoice.AlphaBeat && !OutputWatcher.Now.OnEars) return null;
            return Bank != null ? Bank.Find(_asked) : null;
        }

        void Update()
        {
            // Real time: slow motion and the pause menu don't stretch a fade. A long frame (loading a room) doesn't skip one.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (GameSettings.Calm != _asked) { _asked = GameSettings.Calm; _askedFor = 0f; }
            else if (_askedFor < SettleTime) _askedFor += dt;
            if (_askedFor >= SettleTime) Want(Choose());

            float play = Time.timeScale > 0f ? PlayIntensity.Now : 0f;
            _depth = Mathf.Clamp01(Mathf.SmoothDamp(_depth, play, ref _depthSpeed, FollowTime, float.PositiveInfinity, Mathf.Max(dt, 1e-4f)));

            bool off = _asked == CalmChoice.Off;
            float step = dt / (off ? OffTime : BlendTime), bus = VolumeBus.Gain(VolumeKind.Ambience) * Mathf.Lerp(1f, Softest, _depth);
            _room = Mathf.MoveTowards(_room, _wanted == null && !off ? 1f : 0f, step);
            foreach (Deck deck in _decks)
            {
                if (deck.entry == null) continue;
                bool stays = deck.entry == _wanted;
                deck.share = Mathf.MoveTowards(deck.share, stays ? 1f : 0f, step);
                if (!stays && deck.share <= 0f) { Free(deck); continue; }
                deck.source.volume = deck.entry.volume * bus * Gain(deck.share);
                deck.filter.cutoffFrequency = Cutoff(deck.entry.deepHz, _depth);
                deck.at = deck.source.timeSamples;
            }
        }

        // The old sound only starts to leave when the new one is in memory and has a free deck.
        void Want(CalmBank.Entry entry)
        {
            if (entry == _wanted) return;
            if (entry != null)
            {
                Deck free = null;
                foreach (Deck deck in _decks)
                {
                    if (deck.entry == entry) { _wanted = entry; return; } // it was on its way out
                    if (deck.entry == null) free = deck;
                }
                if (free == null) return;
                if (entry.clip.loadState == AudioDataLoadState.Unloaded) entry.clip.LoadAudioData();
                if (entry.clip.loadState == AudioDataLoadState.Loading) return;
                if (entry.clip.loadState != AudioDataLoadState.Loaded) entry = null; // it can't be read: as if Off
                else
                {
                    free.entry = entry;
                    free.share = 0f;
                    free.at = 0;
                    free.source.clip = entry.clip;
                    free.source.volume = 0f;
                    free.filter.cutoffFrequency = Cutoff(entry.deepHz, _depth);
                    free.source.Play();
                }
            }
            _wanted = entry;
        }

        static void Free(Deck deck)
        {
            deck.source.Stop();
            deck.source.clip = null;
            deck.entry.clip.UnloadAudioData();
            deck.entry = null;
        }

        /// <summary>Equal power: two sounds that share 1 between them are together as loud as one.</summary>
        static float Gain(float share) => Mathf.Sin(share * Mathf.PI * 0.5f);

        /// <summary>Glides evenly to the ear: the same part of the way is the same step in pitch.</summary>
        internal static float Cutoff(float deepHz, float depth) => OpenHz * Mathf.Pow(deepHz / OpenHz, depth);
    }
}
