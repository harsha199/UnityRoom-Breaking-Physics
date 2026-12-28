using UnityEngine;

namespace RageRoom
{
    /// <summary>What one frame of the player looks like from outside: everything the body needs to know, and nothing it can change.</summary>
    public struct BodyFrame
    {
        public float dt;
        /// <summary>The floor under the eye (world), how she moves (world, level) and the way she looks (degrees).</summary>
        public Vector3 ground, velocity;
        public float yaw, pitch;
        /// <summary>Each hand that holds something, as <see cref="HeldHands"/> has placed it (world).</summary>
        public bool rightHolds, leftHolds;
        public Vector3 rightAt, leftAt;
        public Quaternion rightTurn, leftTurn;
        /// <summary>How far the shoulders go round with the weapon (degrees, + to her right) and how far she bends back (-) or forward (+).</summary>
        public float twist, arch;
        /// <summary>She holds a weapon ready, so she stands wider and a little lower; 0 to 1 as she winds up.</summary>
        public bool armed;
        public float windup;
        /// <summary>1 seen from her own eyes: the body keeps upright, so it never comes into view from above. 0 from outside.</summary>
        public float ownEyes;
        /// <summary>The light version of the hair (Low).</summary>
        public bool lowHair;
        /// <summary>Real seconds, for the hair: it goes on swinging while a hit freezes the game.</summary>
        public float hairDt;
    }

    /// <summary>
    /// Moves the player's body: legs from <see cref="Gait"/>, hips and back leaning, turning and reaching so that the hands get
    /// to where the weapon really is, arms and fingers, head, and the hair on its springs. Plain numbers in, bone turns out.
    /// Nothing is allocated after the start.
    /// </summary>
    public sealed class BodyMotion
    {
        /// <summary>Her hips stand this far (m) behind the eye, so her own eyes are where the game's eye is.</summary>
        public const float BehindEye = 0.135f;

        const int Tries = 10;
        const float MostLunge = 0.95f, MostBend = 62f, MostDrop = 0.42f;
        const float LevelFold = 40f, LowFold = 80f; // degrees her chest may tip forward in all: for things at her own height, and near the floor

        public readonly BodyRig rig;
        public readonly Gait gait = new Gait();
        public readonly SpringChains chains;

        /// <summary>Where the model stands (world).</summary>
        public Vector3 Root { get; private set; }
        public Quaternion RootTurn { get; private set; } = Quaternion.identity;

        /// <summary>How far (m) the hands are from where they should be: 0 unless something is out of reach.</summary>
        public float Missing { get; private set; }

        /// <summary>How far (m) she has stepped into the swing.</summary>
        public float Lunge => _lunge.magnitude;

        readonly int _hips, _spine, _chest, _upperChest, _neck, _head;
        readonly Side[] _sides = new Side[2];

        sealed class Side
        {
            public Limb arm, leg;
            public int shoulder, upperArm, upperArmTwist, lowerArm, lowerArmTwist, wrist, foot, toes, upperLeg;
            public int[] finger;            // in the order of hand_spec.json
            public Vector3 wristRest, heel, ball, sole;
            public Quaternion handRest;
            public float hold;              // 0 the arm hangs, 1 it is on what she holds
            public Vector3 side;            // the way the elbow points
            public Quaternion hang;
            public Vector3 at;              // where the hand belongs, and how it is turned (model space); kept as it lets go
            public Quaternion turn = Quaternion.identity;
            public float s;                 // -1 left, +1 right
        }

        Vector3 _lunge;                     // model space, level
        float _drop, _bend, _bendYaw, _lean, _leanSide;
        Vector3 _speedWas;
        float _breath, _twist, _arch, _ready, _ownEyes;
        float _yaw;
        bool _placed;

        public BodyMotion(BodyRig rig, BodyFacts facts)
        {
            this.rig = rig;
            _hips = rig.Index("Hips");
            _spine = rig.Index("Spine");
            _chest = rig.Index("Chest");
            _upperChest = rig.Index("UpperChest");
            _neck = rig.Index("Neck");
            _head = rig.Index("Head");
            for (int i = 0; i < 2; i++) _sides[i] = MakeSide(facts, i == 0 ? "_L" : "_R", i == 0 ? -1f : 1f);
            chains = new SpringChains(rig, facts);
        }

        Side MakeSide(BodyFacts facts, string end, float s)
        {
            var side = new Side
            {
                s = s,
                arm = new Limb(rig, "UpperArm" + end, "UpperArmTwist" + end, "LowerArm" + end, "wrist" + end, Vector3.zero),
                leg = new Limb(rig, "UpperLeg" + end, "UpperLegTwist" + end, "LowerLeg" + end, "Foot" + end, Vector3.right),
                shoulder = rig.Index("Shoulder" + end), upperArm = rig.Index("UpperArm" + end), upperArmTwist = rig.Index("UpperArmTwist" + end),
                lowerArm = rig.Index("LowerArm" + end), lowerArmTwist = rig.Index("LowerArmTwist" + end), wrist = rig.Index("wrist" + end),
                foot = rig.Index("Foot" + end), toes = rig.Index("Toes" + end), upperLeg = rig.Index("UpperLeg" + end),
            };
            BodyFacts.Hand hand = facts.hands[s < 0f ? 0 : 1];
            side.wristRest = BodyFacts.V(hand.position);
            side.handRest = BodyFacts.Q(hand.rotation);
            // the file has the left shoe
            side.heel = Vector3.Scale(BodyFacts.V(facts.heelLeft), s < 0f ? Vector3.one : new Vector3(-1f, 1f, 1f));
            side.ball = rig.rest[side.toes];
            side.ball.y = side.heel.y;
            side.sole = rig.rest[side.foot];
            side.sole.y = side.heel.y;
            side.hang = Quaternion.AngleAxis(-s * 27f, Vector3.forward); // down from its resting slope
            side.side = new Vector3(s * 0.5f, -0.8f, -0.4f).normalized;
            side.finger = new int[HandBones.Length];
            for (int i = 0; i < HandBones.Length; i++) side.finger[i] = rig.Index(HandBones[i] + end);
            return side;
        }

        /// <summary>The finger bones, by their names in hand_spec.json.</summary>
        public static readonly string[] HandBones =
        {
            "index_1", "index_2", "index_3", "middle_1", "middle_2", "middle_3", "ring_1", "ring_2", "ring_3", "pinky_1", "pinky_2", "pinky_3", "thumb_1", "thumb_2",
        };

        /// <summary>
        /// Closes one hand: 'turns' are the fingers' own turns in the measured hand's frame, in the order of
        /// <see cref="HandBones"/>. Call before <see cref="Step"/>.
        /// </summary>
        public void SetFingers(bool left, Quaternion[] turns)
        {
            Side side = _sides[left ? 0 : 1];
            Quaternion q = side.handRest, back = Quaternion.Inverse(q);
            for (int i = 0; i < side.finger.Length; i++)
            {
                Quaternion r = turns[i];
                if (left) r = new Quaternion(r.x, -r.y, -r.z, r.w); // its mirror image
                rig.own[side.finger[i]] = q * r * back;
            }
        }

        /// <summary>Puts her at rest where she stands: the start, a reset, a jump.</summary>
        public void Settle() => _placed = false;

        Gait.Stance Stance(in BodyFrame f)
        {
            float w = _ready;
            Vector3 lean = RootTurn * _lunge;
            return new Gait.Stance
            {
                halfWidth = Mathf.Lerp(0.105f, 0.150f, w),
                leftAhead = Mathf.Lerp(0f, 0.10f + 0.05f * f.windup, w),
                rightAhead = Mathf.Lerp(-0.01f, -0.10f - 0.05f * f.windup, w),
                toesOut = Mathf.Lerp(7f, 14f, w),
                lean = lean,
                leading = Gait.Left,
            };
        }

        public void Step(in BodyFrame f)
        {
            RootTurn = Quaternion.Euler(0f, f.yaw, 0f);
            float down = Mathf.Clamp01((f.pitch - 45f) / 35f) * f.ownEyes;  // looking straight down she sees her shirt and shoes, not into her collar
            Root = f.ground - RootTurn * new Vector3(0f, 0f, BehindEye + 0.16f * down * down * (3f - 2f * down));
            float dt = f.dt;
            if (!_placed)
            {
                _placed = true;
                _yaw = f.yaw;
                _lunge = Vector3.zero;
                _drop = _bend = _lean = _leanSide = _twist = _arch = 0f;
                _speedWas = Vector3.zero;
                _ready = f.armed ? 1f : 0f;
                foreach (Side s in _sides) s.hold = Holds(s, f) ? 1f : 0f;
                gait.Place(Root, f.yaw, Stance(f));
                chains.Settle();
            }
            float Ease(float seconds) => 1f - Mathf.Exp(-dt / seconds);
            _ready = Mathf.Lerp(_ready, f.armed && gait.Moving < 0.5f ? 1f : 0f, Ease(0.12f));
            _ownEyes = f.ownEyes;
            _twist = f.twist;
            _arch = f.arch;
            gait.Step(dt, Root, f.velocity, f.yaw, Stance(f));
            _yaw = f.yaw;
            _breath = Mathf.Repeat(_breath + dt * Mathf.Lerp(0.24f, 0.55f, gait.Moving), 1f);

            // she leans into a start and against a stop
            if (dt > 0f)
            {
                Vector3 pushed = (Quaternion.Inverse(RootTurn) * (f.velocity - _speedWas)) / Mathf.Max(dt, 0.008f);
                _speedWas = f.velocity;
                _lean = Mathf.Lerp(_lean + Mathf.Clamp(pushed.z * dt * 3.2f, -9f, 9f), 0f, Ease(0.16f));
                _leanSide = Mathf.Lerp(_leanSide + Mathf.Clamp(pushed.x * dt * 3.2f, -9f, 9f), 0f, Ease(0.16f));
            }

            foreach (Side s in _sides)
            {
                bool holds = Holds(s, f);
                s.hold = Mathf.MoveTowards(s.hold, holds ? 1f : 0f, dt / 0.16f);
                if (!holds) continue;
                s.at = Local(s.s < 0f ? f.leftAt : f.rightAt);
                s.turn = Quaternion.Inverse(RootTurn) * (s.s < 0f ? f.leftTurn : f.rightTurn);
            }

            Torso(f);
            ReachForIt(f);
            Legs();
            foreach (Side s in _sides) Arm(s);
            rig.Solve();
            foreach (Side s in _sides) Untwist(s);
            Head(f);
            rig.Solve();
            chains.Run(f.hairDt, Root, RootTurn, f.lowHair);
        }

        static bool Holds(Side s, in BodyFrame f) => s.s < 0f ? f.leftHolds : f.rightHolds;

        Vector3 Local(Vector3 world) => Quaternion.Inverse(RootTurn) * (world - Root);

        // ---- hips and back ----------------------------------------------------------------------------------------------

        Vector3 _hipsAt;
        float _hipYaw, _backYaw, _backPitch, _backRoll;

        /// <summary>The body as walking and looking would have it, before the hands ask for anything.</summary>
        void Torso(in BodyFrame f)
        {
            float moving = gait.Moving, jog = gait.Jog, phase = gait.Phase * 2f * Mathf.PI, contact = Gait.Contact(jog);
            Vector3 way = Quaternion.Inverse(RootTurn) * gait.Way;
            float ahead = way.z, legYaw = Mathf.DeltaAngle(f.yaw, gait.LegYaw);
            Vector3 legs = Quaternion.Euler(0f, legYaw, 0f) * Vector3.forward;
            float stride = Mathf.Clamp01(gait.Speed / 1.4f) * moving;

            // up and down twice a stride: lowest as both feet carry her when walking, as one takes her weight when jogging
            float walkBob = -0.017f * Mathf.Cos(2f * (phase - 0.06f * 2f * Mathf.PI)), jogBob = -0.032f * Mathf.Cos(2f * (phase - contact * Mathf.PI));
            float bob = Mathf.Lerp(walkBob, jogBob, jog) * stride;
            float sway = -Mathf.Lerp(0.020f, 0.010f, jog) * Mathf.Cos(phase - contact * Mathf.PI) * stride;
            float low = Mathf.Lerp(0.012f, 0.030f, _ready) + 0.02f * f.windup * _ready + Mathf.Lerp(0.018f, 0.050f, jog) * moving;
            _hipsAt = new Vector3(0f, bob - low, 0f) + Quaternion.Euler(0f, legYaw, 0f) * new Vector3(sway, 0f, 0f);
            // her weight is between her feet standing still
            Vector3 middle = (Local(gait.feet[0].place) + Local(gait.feet[1].place)) * 0.5f;
            middle.y = 0f;
            _hipsAt += Vector3.ClampMagnitude(middle, 0.12f) * (0.6f * (1f - moving));

            float swing = Mathf.Lerp(6f, 8f, jog) * Mathf.Cos(phase) * stride * Vector3.Dot(legs, way);
            _hipYaw = legYaw * Mathf.Lerp(0.75f, 0.9f, moving) + swing + _twist * 0.35f * (1f - moving);
            float list = -Mathf.Lerp(3f, 4f, jog) * Mathf.Cos(phase - contact * Mathf.PI) * stride;
            float tip = (Mathf.Lerp(3.5f, 8f, jog) * stride * ahead + _lean * (1f - _ownEyes)) * (1f - 0.6f * _ownEyes);
            float across = (Mathf.Lerp(1f, 3f, jog) * stride * way.x + _leanSide) * (1f - _ownEyes);
            rig.own[_hips] = Quaternion.Euler(0f, _hipYaw, 0f) * Quaternion.AngleAxis(tip * 0.4f, Quaternion.Euler(0f, -_hipYaw, 0f) * Vector3.right)
                * Quaternion.AngleAxis(list - across * 0.4f, Vector3.forward);

            _backYaw = _twist - _hipYaw - swing * 0.6f;
            _backPitch = tip * 0.6f + _arch * (1f - _ownEyes) + Mathf.Clamp(f.pitch, -40f, 60f) * 0.30f * (1f - _ownEyes) + 2f * _ready;
            _backRoll = -list * 0.9f - across * 0.6f;
        }

        void Back(float extraBend, float bendYaw)
        {
            // bending towards the target: about the level axis across that way
            Vector3 axis = Quaternion.Euler(0f, bendYaw, 0f) * Vector3.right;
            float breath = Mathf.Sin(_breath * 2f * Mathf.PI) * 0.7f;
            for (int k = 0; k < 3; k++)
            {
                int bone = k == 0 ? _spine : k == 1 ? _chest : _upperChest;
                float yaw = k == 0 ? 0.30f : 0.35f, bend = k == 0 ? 0.42f : k == 1 ? 0.33f : 0.25f;
                // the bend is about an axis of the room, so take what the bones below have turned out of it
                int below = rig.parent[bone];
                Vector3 a = Quaternion.Inverse(rig.turn[below]) * axis, r = Quaternion.Inverse(rig.turn[below]) * Vector3.right;
                rig.own[bone] = Quaternion.AngleAxis(extraBend * bend, a) * Quaternion.AngleAxis(_backPitch * bend - (k == 2 ? breath : 0f), r)
                    * Quaternion.AngleAxis(_backYaw * yaw, Vector3.up) * Quaternion.AngleAxis(_backRoll * bend, Vector3.forward);
                rig.SolveOne(bone);
            }
        }

        // ---- reaching ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// The hands must get to the weapon. When an arm is too short she turns and bends towards it, steps in, and goes down in
        /// the knees, in that order.
        /// </summary>
        void ReachForIt(in BodyFrame f)
        {
            Vector3 lunge = Vector3.zero;
            float bend = 0f, drop = 0f, bendYaw = _bendYaw, fold = Fold(f);
            Missing = 0f;
            for (int k = 0; k <= Tries; k++)
            {
                rig.shift = _hipsAt + lunge + Vector3.down * drop;
                rig.SolveOne(_hips);
                Back(bend, bendYaw);
                Vector3 need = Vector3.zero;
                foreach (Side s in _sides)
                {
                    if (s.hold <= 0f || !Holds(s, f)) continue;
                    Shoulder(s);
                    Vector3 to = s.at - rig.at[s.upperArm];
                    float over = to.magnitude - s.arm.Reach * 0.985f;
                    if (over <= 0f) continue;
                    Vector3 n = to.normalized * (over * s.hold);
                    if (n.sqrMagnitude > need.sqrMagnitude) need = n;
                }
                Missing = need.magnitude;
                if (Missing < 0.002f || _ownEyes > 0.5f || k == Tries) break;
                Vector3 level = new Vector3(need.x, 0f, need.z);
                float far = level.magnitude;
                if (k == 0 && far > 0.01f) bendYaw = Mathf.Atan2(level.x, level.z) * Mathf.Rad2Deg;
                // the shoulders go round the hips: forward by their height, down by how far forward they already are
                Vector3 up = rig.at[_sides[1].upperArm] - rig.at[_spine];
                Vector3 along = Quaternion.Euler(0f, bendYaw, 0f) * Vector3.forward;
                float r = Mathf.Max(up.y, 0.1f), forward = Vector3.Dot(up, along);
                float wanted = (Vector3.Dot(level, along) * r - need.y * Mathf.Max(forward, 0.08f)) / (r * r + forward * forward);
                bend = Mathf.Clamp(bend + wanted * Mathf.Rad2Deg * (k < 3 ? 0.65f : 0.3f), -12f, fold);
                lunge = Vector3.ClampMagnitude(lunge + level * (k < 2 ? 0.55f : 0.9f), MostLunge);
                drop = Mathf.Clamp(drop - need.y * (k < 2 ? 0.4f : 0.8f), -0.03f, MostDrop);
            }
            _lunge = lunge;
            _drop = drop;
            _bend = bend;
            _bendYaw = bendYaw;
        }

        /// <summary>
        /// How far she may still bend to reach. Things at her own height she steps towards: folded over, her head would sink
        /// between her arms, out of your sight. Only for things near the floor does she fold.
        /// </summary>
        float Fold(in BodyFrame f)
        {
            float high = 0f;
            foreach (Side s in _sides) if (Holds(s, f)) high = Mathf.Max(high, s.at.y);
            float all = Mathf.Lerp(LowFold, LevelFold, Mathf.Clamp01((high - 0.45f) / 0.6f));
            return Mathf.Clamp(all - Mathf.Max(0f, _backPitch), 0f, MostBend);
        }

        /// <summary>The collar bone helps an arm that goes up or across.</summary>
        void Shoulder(Side s)
        {
            rig.own[s.shoulder] = Quaternion.identity;
            rig.SolveOne(s.shoulder);
            Vector3 joint = rig.at[s.shoulder] + rig.turn[s.shoulder] * (rig.rest[s.upperArm] - rig.rest[s.shoulder]);
            Vector3 to = Quaternion.Inverse(rig.turn[s.shoulder]) * (s.at - joint) / s.arm.Reach;
            float up = Mathf.Clamp(to.y * 26f + 6f, -4f, 28f) * s.hold, forward = Mathf.Clamp(to.z * 20f, -12f, 22f) * s.hold;
            float breath = Mathf.Sin(_breath * 2f * Mathf.PI) * 0.5f;
            rig.own[s.shoulder] = Quaternion.AngleAxis(-s.s * forward, Vector3.up) * Quaternion.AngleAxis(s.s * (up + breath), Vector3.forward);
            rig.SolveOne(s.shoulder);
            rig.own[s.upperArm] = Quaternion.identity;
            rig.SolveOne(s.upperArm);
        }

        // ---- legs -------------------------------------------------------------------------------------------------------

        void Legs()
        {
            // where the ankles are, from the soles; then the hips come down as far as the shorter leg needs
            Quaternion toModel = Quaternion.Inverse(RootTurn);
            float lower = 0f;
            for (int i = 0; i < 2; i++)
            {
                Side s = _sides[i];
                Gait.Foot foot = gait.feet[i];
                float yaw = Mathf.DeltaAngle(_yaw, foot.yaw);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                Quaternion tip = turn * Quaternion.AngleAxis(foot.heelUp, Vector3.right);
                Vector3 place = toModel * (foot.place - Root);
                place.y = foot.lift + (foot.place.y - Root.y);
                Vector3 pivot = foot.heelUp > 0f ? s.ball : s.heel;            // tipped onto the ball, or back onto the heel
                Vector3 ankle = place + turn * (pivot - s.sole) + tip * (rig.rest[s.foot] - pivot);
                _ankle[i] = ankle;
                _footTurn[i] = tip;
                _footWay[i] = turn * Vector3.forward;
                _toeBack[i] = Mathf.Clamp(foot.heelUp, 0f, 48f) * (foot.planted ? 1f : 0.4f);
                Vector3 hip = rig.at[_hips] + rig.turn[_hips] * (rig.rest[s.upperLeg] - rig.rest[_hips]);
                Vector3 level = ankle - hip;
                level.y = 0f;
                float reach = s.leg.Reach * 0.998f, most = ankle.y + Mathf.Sqrt(Mathf.Max(0.04f, reach * reach - level.sqrMagnitude));
                if (foot.planted || foot.lift < 0.03f) lower = Mathf.Max(lower, hip.y - most);
            }
            if (lower > 0f)
            {
                lower = Mathf.Min(lower, 0.30f);
                rig.shift += Vector3.down * lower;
                rig.Solve();
            }
            for (int i = 0; i < 2; i++)
            {
                Side s = _sides[i];
                Vector3 knee = _footWay[i] + new Vector3(s.s * 0.10f, 0f, 0f) + rig.turn[_hips] * Vector3.forward * 0.6f;
                s.leg.Solve(_ankle[i], knee);
                rig.TurnTo(s.foot, _footTurn[i]);
                rig.SolveOne(s.foot);
                rig.own[s.toes] = Quaternion.AngleAxis(-_toeBack[i], Vector3.right);
            }
        }

        readonly Vector3[] _ankle = new Vector3[2], _footWay = new Vector3[2];
        readonly Quaternion[] _footTurn = new Quaternion[2];
        readonly float[] _toeBack = new float[2];

        // ---- arms -------------------------------------------------------------------------------------------------------

        void Arm(Side s)
        {
            // hanging and swinging against the leg on the same side
            float phase = gait.Phase * 2f * Mathf.PI + (s.s < 0f ? 0f : Mathf.PI), stride = Mathf.Clamp01(gait.Speed / 1.4f) * gait.Moving, jog = gait.Jog;
            Vector3 way = Quaternion.Inverse(RootTurn) * gait.Way;
            float along = 0.4f + 0.6f * Mathf.Abs(way.z);
            float swing = Mathf.Cos(phase + 0.25f) * Mathf.Lerp(20f, 30f, jog) * stride * along;     // + is back
            float bend = Mathf.Lerp(14f, 24f, stride) + jog * 52f - swing * Mathf.Lerp(0.35f, 0.55f, jog);
            Vector3 u0 = rig.rest[s.lowerArm] - rig.rest[s.upperArm], hinge = Vector3.Cross(u0, s.arm.LowerRest).normalized;
            Quaternion hangUpper = Quaternion.AngleAxis(swing - 7f + jog * 14f, Vector3.right) * s.hang, hangLower = Quaternion.AngleAxis(bend, hinge);
            if (s.hold <= 0f)
            {
                rig.own[s.shoulder] = Quaternion.AngleAxis(-s.s * -swing * 0.12f, Vector3.up);
                rig.own[s.upperArm] = hangUpper;
                rig.own[s.upperArmTwist] = Quaternion.identity;
                rig.own[s.lowerArm] = hangLower;
                rig.own[s.lowerArmTwist] = Quaternion.AngleAxis(-s.s * 12f, s.arm.LowerRest);
                rig.own[s.wrist] = Quaternion.AngleAxis(-s.s * 8f, s.arm.LowerRest);
                return;
            }

            Shoulder(s);
            Vector3 at = s.at;
            Quaternion hand = s.turn;
            if (s.hold < 1f)
            {
                // from the side up to the grip, or back
                rig.own[s.upperArm] = hangUpper;
                rig.own[s.lowerArm] = hangLower;
                rig.SolveOne(s.upperArm);
                rig.own[s.upperArmTwist] = Quaternion.identity;
                rig.SolveOne(s.upperArmTwist);
                rig.SolveOne(s.lowerArm);
                float e = s.hold * s.hold * (3f - 2f * s.hold);
                at = Vector3.Lerp(rig.PointOn(s.lowerArm, rig.rest[s.wrist]), at, e);
                hand = Quaternion.Slerp(rig.turn[s.lowerArm] * s.handRest, hand, e);
            }

            // the elbow goes where the wrist bends least, but rather down and out than up
            Vector3 a = rig.at[s.upperArm];
            Vector3 ideal = at - hand * Vector3.forward * s.arm.lowerLength - a;
            Vector3 x = (at - a).normalized;
            ideal -= x * Vector3.Dot(ideal, x);
            Vector3 rather = rig.turn[_upperChest] * new Vector3(s.s * 0.55f, -0.75f, -0.35f);
            rather -= x * Vector3.Dot(rather, x);
            Vector3 side = ideal / Mathf.Max(s.arm.lowerLength, 0.01f) + rather * 0.55f;
            if (side.sqrMagnitude > 1e-6f) s.side = Vector3.Lerp(s.side, side.normalized, 0.5f);
            s.arm.Solve(at, s.side);
            rig.TurnTo(s.wrist, hand * Quaternion.Inverse(s.handRest));
        }

        /// <summary>The forearm takes most of the hand's roll, so the wrist only bends.</summary>
        void Untwist(Side s)
        {
            if (s.hold <= 0f) return;
            float roll = Limb.RollAbout(s.arm.LowerRest, rig.own[s.wrist]);
            rig.own[s.lowerArmTwist] = Quaternion.AngleAxis(roll * 0.75f, s.arm.LowerRest);
        }

        // ---- head -------------------------------------------------------------------------------------------------------

        void Head(in BodyFrame f)
        {
            // she looks where you look; the neck does a third of it
            Quaternion look = Quaternion.Euler(Mathf.Clamp(f.pitch, -55f, 50f) * 0.85f, 0f, 0f), chest = rig.turn[_upperChest];
            Quaternion off = Quaternion.Inverse(chest) * look;
            float angle = Quaternion.Angle(Quaternion.identity, off);
            if (angle > 72f) off = Quaternion.Slerp(Quaternion.identity, off, 72f / angle);
            rig.own[_neck] = Quaternion.Slerp(Quaternion.identity, off, 0.36f);
            rig.SolveOne(_neck);
            rig.TurnTo(_head, chest * off);
        }
    }
}
