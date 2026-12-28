using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A clock that goes. Its hands show the time on this device, the second hand steps once a second, and it ticks softly
    /// just as its pendulum swings through the middle. The minute hand is on the gears (<see cref="GearTrain"/>), so they
    /// creep round with it. As soon as a piece comes off, or it falls over, it stands still where it was. Reset room sets it going again,
    /// at the right time.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GearTrain))]
    public sealed class RealClock : MonoBehaviour
    {
        [Tooltip("Which wheels of the gear train the hands are, and which of its swinging parts the pendulum is.")]
        public int hour, minute, second, pendulum;

        [Tooltip("Where the hands pointed when they were modelled, in degrees clockwise from 12.")]
        public float hourAt, minuteAt, secondAt;

        [Tooltip("How far the pendulum swings to each side, in degrees. It takes a second from one side to the other.")]
        [Min(0f)] public float swing = 7.5f;

        [Tooltip("Tick and tock, by turns.")]
        public SoundSet tick = new SoundSet();

        const float Loudness = 0.3f; // it loses its voice to anything louder

        // DateTime.Now, without looking up the time zone in every frame.
        static TimeSpan s_zone;

        /// <summary>The time it shows. Tests set it.</summary>
        internal static Func<DateTime> Now = () => DateTime.UtcNow + s_zone;

        GearTrain _train;
        Breakable _breakable;
        int _second = -1;

        /// <summary>It goes: it is whole and stands upright.</summary>
        public bool Going { get; private set; } = true;

        void Awake()
        {
            _train = GetComponent<GearTrain>();
            _breakable = GetComponent<Breakable>();
        }

        void OnEnable()
        {
            _breakable.InPieces += OnInPieces;
            _breakable.Restored += OnRestored;
        }

        void OnDisable()
        {
            _breakable.InPieces -= OnInPieces;
            _breakable.Restored -= OnRestored;
        }

        void OnInPieces(FragmentSet set) => Going = false;

        void OnRestored(Breakable whole)
        {
            Going = true;
            _second = -1;
        }

        void OnApplicationPause(bool away) => _second = -1; // the time has jumped when the app comes back

        void Update()
        {
            if (Going && transform.up.y < 0.9f) Going = false;
            if (!Going) return;
            if (_second < 0) s_zone = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);
            double day = Now().TimeOfDay.TotalSeconds;
            int now = (int)day;
            _train.Tell(second, now % 60 * 6f - secondAt);
            _train.Tell(hour, (float)(day / 120.0 % 360.0) - hourAt);
            _train.TellSwing(pendulum, swing * Mathf.Sin((float)(day % 2.0) * Mathf.PI));
            _train.ShowWith(minute, day * 0.1 - minuteAt);
            if (now == _second) return;
            // Not when it has only just been set, and not behind a menu.
            if (_second >= 0 && !TimeControl.Paused) ImpactAudio.Play(tick, transform.TransformPoint(_train.wheels[minute].centre), Loudness, transform);
            _second = now;
        }
    }
}
