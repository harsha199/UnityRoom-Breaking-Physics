using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// How a blow or a throw looks from outside. From her own eyes the weapon turns about hands that hardly move, which is
    /// right for the player but looks stiff on a body. So, seen from outside, the hands also go back and across, and the
    /// shoulders and back go with them. All of it is for the eye only and is gone by the time the weapon can touch anything:
    /// the blow lands where and when it does in first person.
    /// </summary>
    public sealed class HeldSway
    {
        /// <summary>Looking down, a resting weapon keeps this much of its level hold, or it would be inside her chest.</summary>
        public const float Level = 0.75f;

        const float Landing = 0.42f;    // share of the swing by which the weapon is truly where the game has it
        const float ThrowSeconds = 0.34f;

        /// <summary>From where the hands are to where they are drawn (m; right, up, forward of the way she faces).</summary>
        public Vector3 Offset { get; private set; }

        /// <summary>1 at rest and winding up, 0 while the weapon can hit: how free the drawing is from the game's own pose.</summary>
        public float Free { get; private set; } = 1f;

        /// <summary>Degrees the shoulders are turned (+ to her right) and the back bent (+ forward).</summary>
        public float Twist { get; private set; }
        public float Arch { get; private set; }

        /// <summary>0..1 how far she is wound up.</summary>
        public float Windup { get; private set; }

        /// <summary>1 the moment a throw leaves the hand, falling to 0 as the arm swings through.</summary>
        public float Thrown { get; private set; }

        /// <summary>The throw was made with both hands.</summary>
        public bool ThrownWithBoth { get; private set; }

        readonly SwingController _swing;
        readonly ThrowController _thrower;
        readonly Grabber _grabber;

        struct Lean { public Vector3 offset; public float free, twist, arch; }

        Lean _now = new Lean { free = 1f }, _from;
        bool _wasSwinging, _chop, _wasWinding, _wasBoth;
        float _power;

        public HeldSway(SwingController swing, ThrowController thrower, Grabber grabber)
        {
            _swing = swing;
            _thrower = thrower;
            _grabber = grabber;
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        static Lean Wound(bool chop, float w) => chop
            ? new Lean { offset = new Vector3(-0.06f, 0.30f, -0.06f) * w, free = 1f, twist = 8f * w, arch = -11f * w }
            : new Lean { offset = new Vector3(0.10f, 0.07f, -0.17f) * w, free = 1f, twist = 36f * w, arch = -3f * w };

        static Lean Through(bool chop) => chop
            ? new Lean { offset = new Vector3(-0.05f, 0f, 0f), free = 0f, twist = -8f, arch = 22f }
            : new Lean { offset = new Vector3(-0.15f, 0.02f, -0.02f), free = 0f, twist = -40f, arch = 5f };

        static Lean Mix(in Lean a, in Lean b, float t) => new Lean
        {
            offset = Vector3.LerpUnclamped(a.offset, b.offset, t), free = Mathf.LerpUnclamped(a.free, b.free, t),
            twist = Mathf.LerpUnclamped(a.twist, b.twist, t), arch = Mathf.LerpUnclamped(a.arch, b.arch, t),
        };

        /// <summary>One frame, after the weapon has moved.</summary>
        public void Step(float dt)
        {
            bool swinging = _swing != null && _swing.IsSwinging, winding = false;
            Windup = 0f;
            if (swinging)
            {
                float p = _swing.Through01;
                if (!_wasSwinging) { _from = _now; _chop = _swing.IsChop; }
                Lean end = Through(_chop);
                Lean at = Mix(_from, end, p);                                     // shoulders and back go right through
                float land = Smooth(p / Landing), after = Smooth((p - 0.6f) / 0.4f);
                at.offset = _from.offset * (1f - land) + end.offset * after;
                at.free = _from.free * (1f - land);
                _now = at;
            }
            else if (_swing != null && _swing.IsRecovering)
            {
                if (_wasSwinging) _from = _now;
                _now = Mix(_from, new Lean { free = 1f }, Smooth(_swing.Recovered01));
            }
            else if (_swing != null && _swing.IsCharging)
            {
                Windup = Smooth(_swing.Charge01);
                Ease(Wound(_swing.IsChop, Windup), 0.05f, dt);
            }
            else
            {
                bool both = _grabber != null && _grabber.Held != null;
                float power = both ? (_grabber.IsWindingUp ? _grabber.Power01 : 0f) : _thrower != null && _thrower.IsWindingUp ? _thrower.Power01 : 0f;
                winding = both ? _grabber.IsWindingUp : _thrower != null && _thrower.IsWindingUp;
                if (_wasWinding && !winding && (_wasBoth ? _grabber.Held == null : _thrower.Power01 <= 0f && _power > 0f)) { Thrown = 1f; ThrownWithBoth = _wasBoth; }
                _wasBoth = both;
                _power = power;
                float w = Smooth(power);
                Windup = w;
                Lean want = new Lean { free = 1f, twist = (both ? 14f : 42f) * w, arch = -9f * w };
                if (!both) want.offset = new Vector3(0.17f, 0.27f, -0.42f) * w;    // a loose thing is held by its spring: only she moves
                Ease(want, 0.06f, dt);
            }
            _wasWinding = winding;
            _wasSwinging = swinging;
            if (Thrown > 0f)
            {
                Thrown = Mathf.Max(0f, Thrown - dt / ThrowSeconds);
                float t = 1f - Thrown, there = Smooth(t / 0.4f) * (1f - Smooth((t - 0.5f) / 0.5f));
                _now.twist = Mathf.Lerp(_now.twist, -34f, there);
                _now.arch = Mathf.Lerp(_now.arch, 14f, there);
            }
            Offset = _now.offset;
            Free = Mathf.Clamp01(_now.free);
            Twist = _now.twist;
            Arch = _now.arch;
        }

        void Ease(in Lean want, float seconds, float dt) => _now = Mix(_now, want, 1f - Mathf.Exp(-dt / seconds));
    }
}
