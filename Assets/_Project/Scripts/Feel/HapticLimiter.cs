namespace RageRoom
{
    /// <summary>
    /// Never two vibration starts within 50 ms (a second pulse counts as a start). Inside that window only the strongest
    /// is kept, and it plays when the window opens; a pulse weaker than what is still playing is dropped.
    /// </summary>
    public sealed class HapticLimiter
    {
        const float Slack = 1e-4f; // frame times are not exact

        float _lastStart = float.NegativeInfinity, _playingUntil = float.NegativeInfinity, _playing;
        HapticPulse _held;
        bool _holding;

        bool Open(float now) => now >= _lastStart + Haptics.MinInterval - Slack;

        public bool Offer(in HapticPulse pulse, float now, out HapticPulse play)
        {
            play = default;
            if (now < _playingUntil && pulse.intensity < _playing) return false;
            if (!Open(now))
            {
                if (!_holding || pulse.intensity > _held.intensity) _held = pulse;
                _holding = true;
                return false;
            }
            play = _holding && _held.intensity > pulse.intensity ? _held : pulse;
            Start(play, now);
            return true;
        }

        /// <summary>A held pulse whose time has come.</summary>
        public bool Due(float now, out HapticPulse play)
        {
            play = default;
            if (!_holding || !Open(now)) return false;
            play = _held;
            Start(play, now);
            return true;
        }

        public void Clear()
        {
            _holding = false;
            _playing = 0f;
            _lastStart = _playingUntil = float.NegativeInfinity;
        }

        void Start(in HapticPulse p, float now)
        {
            _holding = false;
            _playing = p.intensity;
            bool echo = p.echoSeconds > 0f;
            _lastStart = echo ? now + p.seconds + p.echoDelay : now;
            _playingUntil = now + p.seconds + (echo ? p.echoDelay + p.echoSeconds : 0f);
        }
    }
}
