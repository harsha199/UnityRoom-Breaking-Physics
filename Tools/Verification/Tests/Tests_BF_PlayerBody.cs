using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>The player's body by itself: skeleton, legs, arms, hair. No room and no weapon.</summary>
static class BF_PlayerBody
{
    const float Dt = 1f / 60f;

    sealed class Walker
    {
        public BodyMotion motion;
        public Vector3 at;
        public float yaw;
        public BodyFrame frame = new BodyFrame { dt = Dt, hairDt = Dt };
        public float sole;
        public int L, R, kneeL, kneeR, ballL, ballR;

        public void Go(Vector3 velocity, float seconds, Action each = null, float turning = 0f)
        {
            int n = Mathf.RoundToInt(seconds / frame.dt);
            for (int i = 0; i < n; i++)
            {
                at += velocity * frame.dt;
                yaw += turning * frame.dt;
                frame.velocity = velocity;
                frame.ground = at;
                frame.yaw = yaw;
                motion.Step(frame);
                each?.Invoke();
            }
        }

        public Vector3 World(int bone) => motion.Root + motion.RootTurn * motion.rig.at[bone];
        public Quaternion Turn(int bone) => motion.RootTurn * motion.rig.turn[bone];
    }

    static Walker Make()
    {
        Sim.Reset();
        FakeProject.Reset();
        GameObject model = PlayerModel.Make();
        BodyFacts facts = PlayerModel.Facts();
        T.Check(facts != null, "player.json can be read");
        BodyRig rig = BodyRig.Read(model.transform, facts);
        T.Check(rig != null, "every bone is there");
        return new Walker
        {
            motion = new BodyMotion(rig, facts), sole = BodyFacts.V(facts.heelLeft).y, L = rig.Index("Foot_L"), R = rig.Index("Foot_R"), kneeL = rig.Index("LowerLeg_L"), kneeR = rig.Index("LowerLeg_R"),
            ballL = rig.Index("Toes_L"), ballR = rig.Index("Toes_R"),
        };
    }

    static Vector3 Way(float degrees, float speed) => Quaternion.Euler(0f, degrees, 0f) * new Vector3(0f, 0f, speed);

    [Test]
    static void BF01_AFootOnTheFloor_StaysWhereItIs_WhateverWaySheWalks()
    {
        float worst = 0f;
        string where = "";
        int planted = 0;
        foreach (float speed in new[] { 1.2f, 2.75f })
            for (int way = 0; way < 360; way += 45)
            {
                Walker w = Make();
                w.Go(Vector3.zero, 0.3f);
                Vector3[] was = new Vector3[2];
                bool[] down = new bool[2];
                void Look()
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Gait.Foot f = w.motion.gait.feet[i];
                        // the sole under the ball is what stays on the floor from landing to leaving, but for the first moment on the heel
                        Vector3 sole = w.motion.rig.rest[i == 0 ? w.ballL : w.ballR];
                        sole.y = w.sole;
                        Vector3 ball = w.motion.Root + w.motion.RootTurn * w.motion.rig.PointOn(i == 0 ? w.L : w.R, sole);
                        bool on = f.planted && f.heelUp >= 0f;
                        if (on && down[i])
                        {
                            planted++;
                            float moved = (ball - was[i]).magnitude;
                            if (moved > worst) { worst = moved; where = $"way {way}, {speed} m/s"; }
                        }
                        down[i] = on;
                        was[i] = ball;
                    }
                }
                w.Go(Way(way, speed), 2f, Look);
                w.Go(Vector3.zero, 0.8f, Look);
            }
        T.Note($"a planted foot moves at most {worst * 1000f:0.0} mm in a frame ({where}; {planted} frames looked at)");
        T.Check(planted > 2000, "feet do stand on the floor");
        T.Check(worst < 0.003f, $"no foot slides: {worst * 1000f:0.0} mm in one frame, {where}");
    }

    [Test]
    static void BF02_LegsBendForwards_AndAreNotWrung()
    {
        foreach (int way in new[] { 0, 45, 90, 135, 180, 225, 270, 315 })
        {
            Walker w = Make();
            void Look()
            {
                for (int i = 0; i < 2; i++)
                {
                    int knee = i == 0 ? w.kneeL : w.kneeR, foot = i == 0 ? w.L : w.R;
                    float together = Vector3.Dot(w.Turn(knee) * Vector3.forward, w.Turn(foot) * Vector3.forward);
                    T.Check(together > 0.2f, $"shin and foot face the same way (way {way}: {together:0.00})");
                    float ankle = w.World(foot).y;
                    T.Check(ankle > 0.03f, $"the foot stays above the floor ({ankle:0.000})");
                }
            }
            w.Go(Vector3.zero, 0.3f, Look);
            w.Go(Way(way, 2.75f), 1.6f, Look);
            w.Go(Vector3.zero, 0.6f, Look);
        }
    }

    [Test]
    static void BF03_TurningOnTheSpot_SheSteps_AndEndsSquare()
    {
        Walker w = Make();
        w.Go(Vector3.zero, 0.5f);
        w.Go(Vector3.zero, 0.5f, null, 240f);
        w.Go(Vector3.zero, 1.5f);
        float off = Mathf.Abs(Mathf.DeltaAngle(w.motion.gait.LegYaw, w.yaw));
        T.Check(off < 3f, $"her legs face where she looks after a turn ({off:0} degrees off)");
        for (int i = 0; i < 2; i++)
        {
            Gait.Foot f = w.motion.gait.feet[i];
            T.Check(f.planted, "both feet are down");
            T.Check((f.place - w.motion.Root).magnitude < 0.35f, $"and under her ({(f.place - w.motion.Root).magnitude:0.00} m)");
        }
    }

    static float Trail(Walker w, Vector3[] ends)
    {
        int n = w.motion.chains.Ends(ends, w.frame.lowHair);
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < n; i++) sum += Quaternion.Inverse(w.motion.RootTurn) * (ends[i] - w.motion.Root);
        return (sum / n).z;
    }

    [Test]
    static void BF04_TheHair_StaysOutsideHer_LagsAndSwings_ThenHangsStill()
    {
        foreach (bool low in new[] { false, true })
        {
            Walker w = Make();
            w.frame.lowHair = low;
            var ends = new Vector3[5];
            float deepest = 0f, most = 0f, least = 9f, rest;
            w.Go(Vector3.zero, 1f);
            var still = new Vector3[5];
            int n = w.motion.chains.Ends(still, low);
            for (int i = 0; i < n; i++) still[i] = Quaternion.Inverse(w.motion.RootTurn) * (still[i] - w.motion.Root);
            rest = Trail(w, ends);
            void Look()
            {
                deepest = Mathf.Max(deepest, w.motion.chains.Deepest(low));
                float t = Trail(w, ends);
                most = Mathf.Max(most, t);
                least = Mathf.Min(least, t);
            }
            w.Go(Way(0f, 2.75f), 0.25f, Look);
            T.Check(least < rest - 0.03f, $"it is left behind as she sets off ({(rest - least) * 100f:0} cm)");
            w.Go(Way(0f, 2.75f), 1.5f, Look);
            w.Go(Vector3.zero, 0.5f, Look);
            w.Go(Vector3.zero, 0.4f, Look, 400f);
            w.Go(Vector3.zero, 0.2f, Look, -600f);
            w.Go(Way(120f, 2.75f), 1f, Look, 120f);
            w.frame.twist = 40f; w.frame.arch = 22f; w.frame.pitch = 60f;
            w.Go(Vector3.zero, 0.5f, Look);
            w.frame.twist = -40f; w.frame.arch = -11f; w.frame.pitch = -60f;
            w.Go(Vector3.zero, 0.5f, Look);
            w.frame.twist = w.frame.arch = w.frame.pitch = 0f;
            w.Go(Vector3.zero, 3f, Look);
            T.Check(deepest < 0.002f, $"no strand is ever inside her ({deepest * 1000f:0.0} mm, low {low})");
            w.motion.chains.Ends(ends, w.frame.lowHair);
            // breathing and the resting place move her a little, so the ends are compared as she carries them
            for (int i = 0; i < n; i++)
            {
                float off = (Quaternion.Inverse(w.motion.RootTurn) * (ends[i] - w.motion.Root) - still[i]).magnitude;
                T.Check(off < 0.04f, $"it hangs as before three seconds later ({off * 100f:0.0} cm, low {low})");
            }
            Vector3 before = ends[0];
            w.Go(Vector3.zero, 0.1f);
            w.motion.chains.Ends(ends, w.frame.lowHair);
            T.Check((ends[0] - before).magnitude < 0.004f, "and is still");
        }
    }

    [Test]
    static void BF05_TheHair_MovesTheSame_At30And120Pictures()
    {
        Vector3[] End(float dt)
        {
            Walker w = Make();
            w.frame.dt = w.frame.hairDt = dt;
            w.Go(Vector3.zero, 0.5f);
            w.Go(Way(0f, 2f), 0.5f);
            w.Go(Vector3.zero, 0.2f);
            var e = new Vector3[5];
            w.motion.chains.Ends(e);
            return e.Select(p => p - w.motion.Root).ToArray();
        }
        Vector3[] slow = End(1f / 30f), fast = End(1f / 120f);
        Vector3 apart = Vector3.zero;
        for (int i = 0; i < 5; i++) apart += (slow[i] - fast[i]) / 5f;
        T.Check(apart.magnitude < 0.07f, $"the hair as a whole is {apart.magnitude * 100f:0.0} cm apart, of the 17 it can swing");
    }

    [Test]
    static void BF06_AllOfIt_AllocatesNothing()
    {
        Walker w = Make();
        w.Go(Way(30f, 2f), 0.5f);
        w.frame.rightHolds = w.frame.leftHolds = true;
        w.frame.rightTurn = w.frame.leftTurn = Quaternion.identity;
        w.Go(Way(30f, 2f), 0.2f, () => { w.frame.rightAt = w.at + new Vector3(0.2f, 1.3f, 0.4f); w.frame.leftAt = w.at + new Vector3(0f, 1.2f, 0.4f); });
        var f = w.frame;
        w.motion.Step(f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 120; i++)
        {
            f.ground += new Vector3(0f, 0f, 0.03f);
            f.velocity = new Vector3(0f, 0f, 1.8f);
            f.rightAt = f.ground + new Vector3(0.2f, 1.3f, 0.4f);
            f.leftAt = f.ground + new Vector3(0f, 1.2f, 0.4f);
            w.motion.Step(f);
        }
        long used = GC.GetAllocatedBytesForCurrentThread() - before;
        T.Check(used == 0, $"two seconds of walking allocate nothing ({used} bytes)");
    }

    [Test]
    static void BF07_HerHands_GetToWhereTheyAreAsked_WithElbowsAndWristsWhole()
    {
        Walker w = Make();
        BodyRig rig = w.motion.rig;
        w.Go(Vector3.zero, 0.5f);
        w.frame.rightHolds = true;
        w.frame.rightTurn = Quaternion.identity;
        float worst = 0f;
        foreach (Vector3 p in new[] { new Vector3(0.22f, 1.3f, 0.45f), new Vector3(0.3f, 1.7f, 0.1f), new Vector3(-0.15f, 1.2f, 0.4f), new Vector3(0.2f, 0.9f, 0.6f), new Vector3(0.1f, 0.35f, 0.8f),
                                      new Vector3(0.6f, 1.4f, 0.2f), new Vector3(0.25f, 1.5f, 1.1f) })
        {
            w.frame.rightAt = p;
            w.Go(Vector3.zero, 0.6f);
            worst = Mathf.Max(worst, w.motion.Missing);
            T.Check(w.motion.Missing < 0.02f, $"the hand is {w.motion.Missing * 100f:0.0} cm short of {p}");
            float bend = Vector3.Angle(rig.at[rig.Index("UpperArm_R")] - rig.at[rig.Index("LowerArm_R")], rig.at[rig.Index("wrist_R")] - rig.at[rig.Index("LowerArm_R")]);
            T.Check(bend > 30f, $"the elbow is not folded shut ({bend:0} degrees at {p})");
        }
        T.Note($"hands are at most {worst * 1000f:0.0} mm from their grips");
    }
}
