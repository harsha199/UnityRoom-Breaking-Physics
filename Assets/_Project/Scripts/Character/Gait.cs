using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Where the player's feet are. A foot that carries weight is fixed to a spot on the floor (in the world) until it is
    /// lifted, so it cannot slide, whatever way she walks. Walking and jogging run on a clock that follows her speed; standing
    /// still, a foot steps only when she has turned or shifted too far from it.
    /// </summary>
    public sealed class Gait
    {
        /// <summary>One foot: where its sole is, which way it points and how it is tipped (heel up is positive).</summary>
        public struct Foot
        {
            public Vector3 place;       // the spot under the ankle, on the floor (world)
            public float yaw;           // degrees, world
            public float lift;          // m above the floor
            public float heelUp;        // degrees: + the heel is up (on the ball), - the toes are up (on the heel)
            public bool planted;
            internal Vector3 from;
            internal float fromYaw, u, seconds, tall, since;
            internal bool byClock;
        }

        public const int Left = 0, Right = 1;

        public readonly Foot[] feet = new Foot[2];

        /// <summary>0..1 through a left and a right step; the left foot lands at 0, the right at 0.5.</summary>
        public float Phase { get; private set; }

        /// <summary>0 standing, 1 moving.</summary>
        public float Moving { get; private set; }

        /// <summary>0 walking, 1 jogging.</summary>
        public float Jog { get; private set; }

        /// <summary>Speed (m/s) the steps are made for, a little behind the real one.</summary>
        public float Speed { get; private set; }

        /// <summary>The way she moves (world, level); zero length standing.</summary>
        public Vector3 Way { get; private set; }

        /// <summary>The way her hips and legs face (degrees, world).</summary>
        public float LegYaw { get; private set; }

        const float StartSpeed = 0.25f;
        const float StepSeconds = 0.30f, LungeSeconds = 0.08f;  // a blow is out in 0.1 s, so the foot must be quick to be under her
        const float LungeFrom = 0.08f;                          // m: a smaller lean needs no step of its own

        bool _turning;
        int _last = Right;
        float _legSpeed;

        /// <summary>Share of a stride that a foot is on the floor.</summary>
        public static float Contact(float jog) => Mathf.Lerp(0.62f, 0.37f, jog);

        /// <summary>Seconds for a left and a right step together at this speed.</summary>
        public static float Stride(float speed) => speed < 1.4f ? Mathf.Lerp(1.25f, 1.04f, speed / 1.4f) : Mathf.Lerp(1.04f, 0.70f, (speed - 1.4f) / 1.35f);

        public static float JogShare(float speed) => Mathf.Clamp01((speed - 1.75f) / 0.55f);

        /// <summary>Puts both feet under her at once (the start, or back to the start after a reset).</summary>
        public void Place(Vector3 root, float yaw, in Stance stance)
        {
            LegYaw = yaw;
            Speed = Moving = Jog = 0f;
            Way = Vector3.zero;
            _turning = false;
            for (int i = 0; i < 2; i++)
            {
                Home(i, root, stance, out Vector3 at, out float footYaw);
                feet[i] = new Foot { place = at, yaw = footYaw, planted = true };
            }
        }

        /// <summary>How she stands: how wide, how far one foot is before the other, the toes' angle, and where her weight goes.</summary>
        public struct Stance
        {
            public float halfWidth, leftAhead, rightAhead, toesOut;
            /// <summary>The stance moves along with her when she lunges (world).</summary>
            public Vector3 lean;
            /// <summary>Which foot steps with a lunge.</summary>
            public int leading;
        }

        void Home(int i, Vector3 root, in Stance s, out Vector3 at, out float yaw)
        {
            Quaternion q = Quaternion.Euler(0f, LegYaw, 0f);
            float side = i == Left ? -1f : 1f, ahead = i == Left ? s.leftAhead : s.rightAhead;
            at = root + q * new Vector3(side * s.halfWidth, 0f, ahead) + s.lean * (i == s.leading ? 1.15f : 0.30f);
            yaw = LegYaw + side * s.toesOut;
        }

        /// <summary>
        /// One frame. 'root' is the floor under her hips; 'velocity' how she really moves (level); 'look' the way she faces.
        /// </summary>
        public void Step(float dt, Vector3 root, Vector3 velocity, float look, in Stance stance)
        {
            if (dt <= 0f) return;
            velocity.y = 0f;
            float real = velocity.magnitude;
            Speed = Mathf.Lerp(Speed, real, 1f - Mathf.Exp(-dt / 0.07f));
            bool going = real > StartSpeed;
            if (going) Way = velocity / real;
            bool wasGoing = Moving > 0f && _going;
            _going = going;
            Moving = Mathf.MoveTowards(Moving, going ? 1f : 0f, dt / 0.16f);
            Jog = JogShare(Speed);
            TurnLegs(dt, look, going);
            float contact = Contact(Jog);

            if (going)
            {
                if (!wasGoing) Begin(root, contact);
                float before = Phase;
                Phase = Mathf.Repeat(Phase + dt / Stride(Mathf.Max(Speed, 0.5f)), 1f);
                for (int i = 0; i < 2; i++)
                {
                    float p = Mathf.Repeat(Phase + 0.5f * i, 1f), was = Mathf.Repeat(before + 0.5f * i, 1f);
                    ref Foot f = ref feet[i];
                    if (f.planted)
                    {
                        if (p >= contact && p < 0.90f) { Lift(ref f, true, 0f); f.since = p; }
                    }
                    else if (f.byClock && p < was) Land(ref f, root, velocity, stance, i);
                    if (f.planted) { Roll(ref f, p / contact); continue; }
                    if (f.byClock) f.u = Mathf.Max(f.u, Mathf.Clamp01((p - f.since) / (1f - f.since)));
                    else f.u += dt / f.seconds;
                    float left = f.byClock ? (1f - p) * Stride(Mathf.Max(Speed, 0.5f)) : (1f - f.u) * f.seconds;
                    Vector3 to = Ahead(i, root, velocity, stance, left, contact);
                    Swing(ref f, to, LegYaw + (i == Left ? -4f : 4f));
                    if (!f.byClock && f.u >= 1f) Land(ref f, root, velocity, stance, i);
                }
                return;
            }

            // standing: finish the step under way, then put right whichever foot is worst placed, one at a time
            bool stepping = false;
            for (int i = 0; i < 2; i++)
            {
                ref Foot f = ref feet[i];
                if (f.planted) { f.heelUp = Mathf.MoveTowards(f.heelUp, 0f, 220f * dt); f.lift = 0f; continue; }
                stepping = true;
                if (f.byClock) { f.byClock = false; f.seconds = 0.2f / Mathf.Max(0.25f, 1f - f.u); }
                f.u += dt / f.seconds;
                Home(i, root, stance, out Vector3 to, out float yaw);
                Swing(ref f, to, yaw);
                if (f.u >= 1f) { f.planted = true; f.place = to; f.yaw = yaw; f.lift = f.heelUp = 0f; _last = i; }
            }
            bool lunge = stance.lean.sqrMagnitude > LungeFrom * LungeFrom;
            if (stepping && !lunge) return;
            float worst = 1f;
            int pick = -1;
            for (int k = 0; k < 2; k++)
            {
                int i = k == 0 ? 1 - _last : _last;      // the other foot first
                if (!feet[i].planted) continue;
                if (lunge && i != stance.leading) continue; // the back foot stays: she pushes off it
                Home(i, root, stance, out Vector3 to, out float yaw);
                float off = (to - feet[i].place).magnitude / (Moving > 0.05f ? 0.05f : 0.10f) + Mathf.Abs(Mathf.DeltaAngle(feet[i].yaw, yaw)) / 28f;
                if (off <= worst) continue;
                worst = off;
                pick = i;
            }
            if (pick < 0) return;
            Lift(ref feet[pick], false, lunge ? LungeSeconds : StepSeconds);
            if (!lunge) return;
            // it is on its way in this very frame
            ref Foot step = ref feet[pick];
            step.u = Mathf.Min(1f, dt / step.seconds);
            Home(pick, root, stance, out Vector3 there, out float turned);
            Swing(ref step, there, turned);
        }

        bool _going;

        /// <summary>The hips turn part of the way towards where she walks; standing, they follow the eyes once these are far round.</summary>
        void TurnLegs(float dt, float look, bool going)
        {
            float wanted = look;
            if (going)
            {
                float a = Mathf.DeltaAngle(look, Mathf.Atan2(Way.x, Way.z) * Mathf.Rad2Deg);
                if (Mathf.Abs(a) > 100f) a = Mathf.DeltaAngle(180f, a);   // walking back: the legs face the other way
                wanted = look + a * 0.55f;
                _turning = true;                                             // stopping: square up
            }
            float off = Mathf.DeltaAngle(LegYaw, wanted);
            if (!going)
            {
                if (Mathf.Abs(off) > 42f) _turning = true;
                if (!_turning) return;
                if (Mathf.Abs(off) < 1.5f) { _turning = false; return; }
            }
            float most = 540f * dt;
            LegYaw = Mathf.Repeat(LegYaw + Mathf.Clamp(off * (1f - Mathf.Exp(-dt / 0.10f)), -most, most), 360f);
            // never wrung: however fast the eyes go round, the legs are at most a quarter turn behind
            off = Mathf.DeltaAngle(LegYaw, look);
            if (Mathf.Abs(off) > 80f) LegYaw = Mathf.Repeat(look - Mathf.Sign(off) * 80f, 360f);
        }

        /// <summary>From standing: the foot that is behind steps off first.</summary>
        void Begin(Vector3 root, float contact)
        {
            float l = Vector3.Dot(feet[Left].place - root, Way), r = Vector3.Dot(feet[Right].place - root, Way);
            int first = !feet[Left].planted ? Left : !feet[Right].planted ? Right : l < r - 0.01f ? Left : r < l - 0.01f ? Right : 1 - _last;
            float p = contact + 0.02f;
            Phase = Mathf.Repeat(first == Left ? p : p - 0.5f, 1f);
        }

        static void Lift(ref Foot f, bool byClock, float seconds)
        {
            f.planted = false;
            f.byClock = byClock;
            f.seconds = Mathf.Max(0.05f, seconds);
            f.from = f.place;
            f.fromYaw = f.yaw;
            f.tall = f.heelUp;
            f.u = 0f;
        }

        void Land(ref Foot f, Vector3 root, Vector3 velocity, in Stance stance, int i)
        {
            f.place = Ahead(i, root, velocity, stance, 0f, Contact(Jog));
            f.yaw = LegYaw + (i == Left ? -4f : 4f);
            f.planted = true;
            f.lift = 0f;
            _last = i;
        }

        /// <summary>
        /// Where a foot in the air comes down: ahead of the hip, once that hip gets there. A little nearer than it will be behind
        /// when it leaves, where the raised heel makes the leg longer; so she need not sink into her stride.
        /// </summary>
        Vector3 Ahead(int i, Vector3 root, Vector3 velocity, in Stance stance, float seconds, float contact)
        {
            float carry = contact * Stride(Mathf.Max(Speed, 0.5f)) * Mathf.Lerp(0.46f, 0.40f, Jog);
            Quaternion q = Quaternion.Euler(0f, LegYaw, 0f);
            float width = Mathf.Lerp(0.085f, 0.055f, Jog) * (i == Left ? -1f : 1f);
            // sideways the feet pass each other, so they keep further apart
            float across = Mathf.Abs(Vector3.Dot(q * Vector3.right, Way));
            width *= 1f + 0.8f * across;
            return root + velocity * (seconds + carry) + q * new Vector3(width, 0f, 0f) + stance.lean * (i == stance.leading ? 0.9f : 0.3f);
        }

        /// <summary>A foot on the floor rolls from its heel onto its ball ('s' is 0 at landing, 1 as it leaves).</summary>
        void Roll(ref Foot f, float s)
        {
            float forward = Vector3.Dot(Quaternion.Euler(0f, f.yaw, 0f) * Vector3.forward, Way);
            float heel = Mathf.Lerp(16f, 4f, Jog) * Mathf.Max(0f, forward), toe = Mathf.Lerp(38f, 52f, Jog) * (forward > 0f ? 0.35f + 0.65f * forward : 0.35f);
            float strike = Mathf.Clamp01(1f - s / 0.16f), push = Mathf.Clamp01((s - 0.52f) / 0.48f);
            f.heelUp = push * push * toe - strike * strike * heel;
            if (forward < 0f) f.heelUp += strike * 14f * -forward;   // backwards she lands on the ball
            f.lift = 0f;
        }

        void Swing(ref Foot f, Vector3 to, float yaw)
        {
            float u = Mathf.Clamp01(f.u), e = u * u * (3f - 2f * u);
            if (!f.byClock && f.seconds <= LungeSeconds) e = u * (2f - u);   // thrown out before her, not placed
            f.place = Vector3.Lerp(f.from, to, e);
            f.yaw = f.fromYaw + Mathf.DeltaAngle(f.fromYaw, yaw) * e;
            float far = Mathf.Clamp01((to - f.from).magnitude / 0.5f);
            if (!f.byClock)
            {
                f.lift = Mathf.Sin(Mathf.PI * u) * Mathf.Lerp(0.035f, 0.09f, far);
                f.heelUp = Mathf.Lerp(f.tall, 0f, Mathf.Clamp01(u * 2f)) + Mathf.Sin(Mathf.PI * u) * 12f;
                return;
            }
            float forward = Vector3.Dot(Quaternion.Euler(0f, f.yaw, 0f) * Vector3.forward, Way);
            float early = Mathf.Pow(u, 0.62f);
            f.lift = Mathf.Sin(Mathf.PI * early) * Mathf.Lerp(0.085f, 0.24f, Jog) * (0.55f + (forward > 0f ? 0.45f : 0.15f) * forward); // going back the feet stay low
            // it leaves tipped onto its toes and comes down heel first (ball first going back)
            float landing = forward >= 0f ? -Mathf.Lerp(16f, 4f, Jog) * forward : 14f * -forward;
            float a = Mathf.Clamp01(u / 0.75f);
            f.heelUp = Mathf.Lerp(f.tall + Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.5f)) * 14f * Jog, landing, a * a * (3f - 2f * a));
        }
    }
}
