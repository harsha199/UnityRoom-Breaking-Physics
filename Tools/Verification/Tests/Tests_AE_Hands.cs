using System;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>Your own hands holding every weapon (Part 3a, Task 6.3).</summary>
static class AE_Hands
{
#pragma warning disable 0649
    [Serializable] sealed class Hand { public float[] position = new float[3], rotation = new float[4], curl = new float[15], spread = new float[5]; public bool mirrored; }
    [Serializable] sealed class Entry { public string id = "", kind = ""; public bool twoHanded; public Hand main = new Hand(), off = new Hand(); }
    [Serializable] sealed class File_ { public Entry[] grips = new Entry[0]; }
    [Serializable] sealed class Bone { public string name = "", parent = ""; public float[] head = new float[3]; public float flexMin, flexMax, spreadMin, spreadMax; }
    [Serializable] sealed class Spec { public Bone[] bones = new Bone[0]; }
#pragma warning restore 0649

    static string Data(params string[] parts) => Path.Combine(new[] { FakeProject.KitRoot, "Assets", "_Project", "Data", "Hands" }.Concat(parts).ToArray());
    static File_ Grips => JsonUtility.FromJson<File_>(System.IO.File.ReadAllText(Data("grips.json")));
    static Spec SpecFile => JsonUtility.FromJson<Spec>(System.IO.File.ReadAllText(Data("hand_spec.json")));
    static HeldHands Hands => Sim.FindAll<HeldHands>().Single();

    /// <summary>The model a weapon is made of: the first of its variants (stones and balls have several).</summary>
    static string ModelOf(string weaponId) => weaponId == "stones" ? "stone_a" : weaponId == "balls" ? "baseball_01" : weaponId;

    static MeleeWeapon HandOf(string id)
    {
        int i = Room.Arsenal.IndexOf(id);
        T.Check(i >= 0, id + " is in the arsenal");
        return Room.Arsenal.hands[i];
    }

    static void Settle() { for (int i = 0; i < 40; i++) Sim.Step(); }

    static GripPose Pose(float curl, float spread)
    {
        var p = ScriptableObject.CreateInstance<GripPose>();
        for (int i = 0; i < p.curl.Length; i++) p.curl[i] = curl;
        for (int i = 0; i < p.spread.Length; i++) p.spread[i] = spread;
        return p;
    }

    [Test]
    static void AE01_EveryWeapon_NamesAGripKind_AndAttachPoints_TwoHandedOnesHaveBoth()
    {
        Room.Build();
        File_ file = Grips;
        T.Check(Room.Arsenal.weapons.Length == 18, "the arsenal has its eighteen weapons");
        foreach (WeaponDef def in Room.Arsenal.weapons)
        {
            Entry g = file.grips.FirstOrDefault(e => e.id == ModelOf(def.id));
            T.Check(g != null, def.id + " has a measured grip");
            T.Check(def.gripKind != GripKind.None && def.gripKind == GripKinds.Parse(g.kind), def.id + " names its grip kind: " + def.gripKind);
            T.Check(def.twoHanded == g.twoHanded, def.id + " says whether two hands hold it");
            T.Check((def.gripMainLocal - new Vector3(g.main.position[0], g.main.position[1], g.main.position[2])).magnitude < 1e-4f, def.id + " has the right hand's attach point");
            if (g.twoHanded)
                T.Check((def.gripOffLocal - new Vector3(g.off.position[0], g.off.position[1], g.off.position[2])).magnitude < 1e-4f
                        && (def.gripOffLocal - def.gripMainLocal).magnitude > 0.01f, def.id + " has the left hand's attach point, apart from the right's");
            MeleeWeapon w = HandOf(def.id);
            if (w == null) continue; // thrown and sprayed things get theirs when they are in your hands (Task 6.4)
            T.Check(w.gripMain != null && w.gripPose != null && w.gripPose.IsWellFormed, def.id + " has its main grip point and pose");
            T.Check(w.gripOff != null == g.twoHanded && w.gripPoseOff != null == g.twoHanded, def.id + " has a second grip exactly when it is two-handed");
        }
        foreach (string one in new[] { "chef_knife", "frying_pan", "cross_pein_hammer" })
            T.Check(!Room.Arsenal.weapons.First(d => d.id == one).twoHanded, one + " is held in one hand");
        foreach (string two in new[] { "baseball_bat", "sledgehammer_01", "antique_katana_01", "wooden_axe", "crowbar_01", "pipe_wrench" })
            T.Check(Room.Arsenal.weapons.First(d => d.id == two).twoHanded, two + " is held in two hands");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AE02_ABlend_StartsEmpty_EndsExactlyOnThePose_In0_12Seconds()
    {
        Room.Build();
        Room.Arsenal.Equip("chef_knife"); // one hand: the left hangs relaxed and is free to be posed
        Settle();
        HandRig rig = Hands.left;
        FingerAngles relaxed = GripPose.Relaxed;
        for (int i = 0; i < 15; i++) T.Near(rig.Curl[i], relaxed.curl[i], 1e-3f, "the free hand is relaxed, joint " + i);
        GripPose pose = Pose(30f, 5f);
        rig.SetPose(pose, 0.12f);
        for (int i = 0; i < 15; i++) T.Near(rig.Curl[i], relaxed.curl[i], 1e-3f, "a blend starts from the empty hand, joint " + i);
        Sim.Run(0.06f, 1f / 60f);
        float mid = rig.Curl[3]; // index base joint: relaxed 18, target 30
        T.Check(mid > 18.5f && mid < 29.5f && rig.IsBlending, "halfway it is between: " + mid);
        Sim.Run(0.07f, 1f / 60f);
        T.Check(!rig.IsBlending, "0.13 s later the blend is over");
        float want = Mathf.Min(30f, rig.TryLimits(3, out float lo, out float hi) ? hi : 30f);
        T.Near(rig.Curl[3], want, 1e-4f, "it ends exactly on the pose: " + rig.Curl[3]);
        T.Near(rig.Spread[1], 5f, 1e-4f, "and the spread too");
        // slow motion does not freeze a hand: the blend runs on real time
        rig.SetPose(null, 0.12f);
        TimeControl.HoldScale(rig, 0.05f);
        Sim.Run(0.2f, 1f / 60f);
        TimeControl.ReleaseScale(rig);
        for (int i = 0; i < 15; i++) T.Near(rig.Curl[i], relaxed.curl[i], 1e-3f, "even in slow motion it opens in 0.12 s, joint " + i);
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    [Test]
    static void AE03_Poses_StayInsideTheAnatomicalLimits()
    {
        Room.Build();
        Spec spec = SpecFile;
        HandRig rig = Hands.right;
        foreach (WeaponDef def in Room.Arsenal.weapons)
        {
            MeleeWeapon w = HandOf(def.id);
            if (w == null) continue;
            foreach (GripPose pose in new[] { w.gripPose, w.gripPoseOff })
            {
                if (pose == null) continue;
                var into = new FingerAngles();
                for (float t = 0f; t <= 1.0001f; t += 0.25f)
                {
                    pose.Evaluate(t, into);
                    for (int slot = 0; slot < 15; slot++)
                        if (rig.TryLimits(slot, out float lo, out float hi))
                            T.Check(into.curl[slot] >= lo - 1e-3f && into.curl[slot] <= hi + 1e-3f, $"{def.id} slot {slot} at t={t}: {into.curl[slot]} is inside {lo}..{hi}");
                }
            }
        }
        // a pose asked far beyond the limits is held at them
        Room.Arsenal.Equip("chef_knife");
        Settle();
        HandRig free = Hands.left;
        free.SetPose(Pose(500f, 90f), 0f);
        foreach (Bone b in spec.bones)
        {
            if (!b.name.Contains("_")) continue;
            T.Check(free.CurlOf(b.name) <= b.flexMax + 1e-3f && free.CurlOf(b.name) >= b.flexMin - 1e-3f, b.name + " is clamped to its limit: " + free.CurlOf(b.name));
        }
        T.Near(free.Spread[1], 20f, 1e-3f, "a finger's spread is held at 20 degrees");
        T.Near(free.CurlOf("index_1"), 90f, 1e-3f, "the base joint stops at 90");
    }

    [Test]
    static void AE03b_BonesTurnAboutTheSpecsAxes_WhateverTheirRestOrientation()
    {
        foreach (bool turned in new[] { false, true })
        {
            Sim.Reset();
            FakeProject.Reset();
            HandModel.Import(turned); // every bone turned arbitrarily when 'turned', as a real model's bones are
            GameObject hand = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(HandModel.Path));
            Spec spec = SpecFile;
            var bones = spec.bones.Select(b => hand.GetComponentsInChildren<Transform>(true).First(t => t.name == b.name)).ToArray();
            var rig = hand.AddComponent<HandRig>();
            rig.specJson = (TextAsset)FakeProject.Assets[HandModel.SpecPath];
            rig.bones = bones;
            T.Check(rig.Prepare(), "the rig reads its bones (turned: " + turned + ")");
            T.Check(rig.RestError < 1e-3f, "the model's rest positions match the spec: " + rig.RestError);
            var pose = ScriptableObject.CreateInstance<GripPose>();
            pose.curl[12] = 0f; pose.curl[13] = 0f; // pinky left alone
            pose.curl[6] = 70f; pose.curl[7] = 50f; pose.curl[8] = 0f; // middle finger: 70 then 50
            rig.SetPose(pose, 0f);
            Vector3 h0 = Head(spec, "middle_1"), h1 = Head(spec, "middle_2"), h2 = Head(spec, "middle_3");
            Vector3 n1 = h0 + Quaternion.AngleAxis(70f, Vector3.right) * (h1 - h0);
            Vector3 n2 = n1 + Quaternion.AngleAxis(120f, Vector3.right) * (h2 - h1);
            Vector3 p1 = hand.transform.InverseTransformPoint(bones.First(b => b.name == "middle_2").position);
            Vector3 p2 = hand.transform.InverseTransformPoint(bones.First(b => b.name == "middle_3").position);
            T.Check((p1 - n1).magnitude < 1e-3f, $"middle_2 lands where the spec's kinematics put it ({turned}): {p1} vs {n1}");
            T.Check((p2 - n2).magnitude < 1e-3f, $"middle_3 lands where the spec's kinematics put it ({turned}): {p2} vs {n2}");
        }
    }

    static Vector3 Head(Spec spec, string name)
    {
        Bone b = spec.bones.First(x => x.name == name);
        return new Vector3(b.head[0], b.head[1], b.head[2]);
    }

    [Test]
    static void AE04_Hands_FollowTheWeapon_WithNoSlip_AcrossAFullSwing()
    {
        Room.Build();
        Room.Arsenal.Equip("baseball_bat");
        Settle();
        HeldHands hands = Hands;
        MeleeWeapon bat = HandOf("baseball_bat");
        T.Check(hands.RightHolds && hands.LeftHolds && hands.Shown, "both hands hold the bat");
        Room.StandAndAim(new Vector3(0f, 1f, 2f), 3f);
        Vector3 start = bat.gripMain.position;
        float worstRight = 0f, worstLeft = 0f, travelled = 0f, maxTilt = 0f, maxTurn = 0f;
        Room.Swing.BeginCharge();
        for (int i = 0; i < 40; i++) Sim.Step();
        Room.Swing.Release();
        for (int i = 0; i < 100; i++)
        {
            Sim.Step();
            worstRight = Mathf.Max(worstRight, (hands.right.transform.position - bat.gripMain.position).magnitude);
            worstLeft = Mathf.Max(worstLeft, (hands.left.transform.position - bat.gripOff.position).magnitude);
            travelled = Mathf.Max(travelled, (bat.gripMain.position - start).magnitude);
            maxTilt = Mathf.Max(maxTilt, Mathf.Abs(hands.MainTilt));
            maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(hands.right.transform.rotation, bat.gripMain.rotation));
        }
        T.Check(travelled > 0.1f, "the bat really swung: " + travelled + " m");
        T.Check(worstRight < 0.001f, "the right hand never slips off its grip: " + worstRight * 1000f + " mm");
        T.Check(worstLeft < 0.001f, "the left hand never slips off its grip: " + worstLeft * 1000f + " mm");
        T.Check(maxTurn <= HeldHands.MaxTiltDegrees + 0.01f, "the wrist tilts at most 8 degrees: " + maxTurn);
        T.Check(maxTilt > 0.5f, "and it does tilt with the swing: " + maxTilt);
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    [Test]
    static void AE05_OneHandedWeapons_LeaveTheOtherHandRelaxed_AndTwoHandedHoldBoth()
    {
        Room.Build();
        HeldHands hands = Hands;
        Room.Arsenal.Equip("chef_knife");
        Settle();
        MeleeWeapon knife = HandOf("chef_knife");
        T.Check(hands.RightHolds && !hands.LeftHolds, "the knife: the right hand holds, the left does not");
        T.Check(hands.right.Pose == knife.gripPose, "the right hand closes on the knife's pose");
        T.Check(hands.left.Pose == null, "the left hand is relaxed");
        T.Check((hands.left.transform.position - hands.relaxedLeft.position).magnitude < 1e-3f, "and hangs at the side, not on the knife");
        T.Check((hands.right.transform.position - knife.gripMain.position).magnitude < 1e-3f, "the right hand is on the knife's grip point");

        Room.Arsenal.Equip("sledgehammer_01");
        Settle();
        MeleeWeapon hammer = HandOf("sledgehammer_01");
        T.Check(hands.RightHolds && hands.LeftHolds, "the sledgehammer: both hands hold");
        T.Check(hands.right.Pose == hammer.gripPose && hands.left.Pose == hammer.gripPoseOff, "each hand closes on its own pose");
        T.Check((hands.left.transform.position - hammer.gripOff.position).magnitude < 1e-3f, "the left hand is on the second grip");
        T.Check(Mathf.Abs(hands.left.transform.localScale.x + 1f) < 1e-4f && Mathf.Abs(hands.right.transform.localScale.x - 1f) < 1e-4f, "the left hand is the mirror of the right");
    }

    [Test]
    static void AE06_ThreeSkinTones_SwitchTheMaterial()
    {
        Room.Build();
        HeldHands hands = Hands;
        T.Check(hands.skins.Length == GameSettings.SkinTones && hands.skins.All(m => m != null), "there is a skin material for each tone");
        T.Check(hands.skins.Distinct().Count() == GameSettings.SkinTones, "and they are three different materials");
        for (int tone = 0; tone < GameSettings.SkinTones; tone++)
        {
            GameSettings.SkinTone = tone;
            Sim.Step();
            foreach (HandRig rig in new[] { hands.right, hands.left })
            {
                Renderer[] rs = rig.GetComponentsInChildren<Renderer>(true);
                T.Check(rs.Length > 0 && rs.All(r => r.sharedMaterial == hands.skins[tone]), $"tone {tone}: every part of {rig.name} wears it");
            }
        }
        GameSettings.SkinTone = 99;
        T.Check(GameSettings.SkinTone == GameSettings.SkinTones - 1, "an out-of-range tone is held to the last");
    }

    [Test]
    static void AE07_ChangingWeaponMidGrip_ReleasesTheOldPose_AndNeverLeavesAFrozenHand()
    {
        Room.Build();
        HeldHands hands = Hands;
        Room.Arsenal.Equip("sledgehammer_01"); // (the bat is the weapon you start with: taking it again changes nothing)
        Sim.Run(0.05f, 1f / 60f); // the fingers are still closing on the hammer
        T.Check(hands.right.IsBlending, "the fingers are mid-blend when the weapon changes");
        float before = hands.right.Curl[4];
        Room.Arsenal.Equip("chef_knife");
        Sim.Step();
        MeleeWeapon knife = HandOf("chef_knife"), hammer = HandOf("sledgehammer_01");
        T.Check(!hammer.gameObject.activeInHierarchy, "the hammer is put away");
        T.Check((hands.right.transform.position - knife.gripMain.position).magnitude < 1e-3f, "the same frame, the right hand is on the knife, not the hammer");
        T.Check(hands.right.Pose == knife.gripPose && hands.left.Pose == null && !hands.LeftHolds, "it closes on the knife's pose and the left hand lets go");
        T.Check(Mathf.Abs(hands.right.Curl[4] - before) < 25f, "the fingers move on from where they were, with no jump");
        Sim.Run(0.2f, 1f / 60f);
        T.Check(!hands.right.IsBlending && !hands.left.IsBlending, "both hands settle");
        for (int i = 0; i < 15; i++)
        {
            float want = hands.right.TryLimits(i, out float lo, out float hi) ? Mathf.Clamp(knife.gripPose.curl[i], lo, hi) : hands.right.Curl[i];
            T.Near(hands.right.Curl[i], want, 1e-3f, "the right hand ends on the knife grip, joint " + i);
        }
        // a thrown weapon puts the hands away; a swung one brings them back
        Room.Arsenal.Equip("stones");
        Sim.Step();
        T.Check(hands.Shown && hands.RightHolds, "the stone is held in your hand: the right hand closes on it");
        Room.Arsenal.Equip("antique_katana_01");
        Settle();
        T.Check(hands.Shown && hands.RightHolds && hands.LeftHolds, "taking the katana brings both hands back on it");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    // ---------------------------------------------------------------- Task 6.4: pick-up, throw and spray

    static Grabber Grab => Sim.FindAll<Grabber>().Single();

    static Rigidbody Loose(string name, PrimitiveType shape, Vector3 size, float mass)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        go.transform.localScale = size;
        go.transform.position = Room.Cam.transform.position + Room.Cam.transform.forward * 1.2f;
        var body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        return body;
    }

    static void FaceOpenSpace() => Room.StandAndAim(new Vector3(-2.2f, 1.2f, 1.5f), 1.8f, Vector3.right);

    [Test]
    static void AE08_PickingUpAThing_ShowsBothHandsOnIt_AndLettingGoOpensThem()
    {
        Room.Build();
        FaceOpenSpace();
        HeldHands hands = Hands;
        Rigidbody box = Loose("box", PrimitiveType.Cube, new Vector3(0.4f, 0.3f, 0.35f), 2f);
        Sim.Step();
        T.Check(Grab.TryGrab(new Ray(Room.Cam.transform.position, Room.Cam.transform.forward)), "the box is picked up");
        Sim.Run(0.3f, 1f / 60f);
        T.Check(hands.Shown && hands.RightHolds && hands.LeftHolds, "a box that size is held in both hands");
        T.Check(hands.right.Pose != null && hands.right.Pose.kind == GripKind.Pickup && hands.left.Pose != null && hands.left.Pose.kind == GripKind.Pickup, "with the pick-up pose");
        Collider c = box.GetComponent<Collider>();
        T.Check((c.ClosestPoint(hands.right.transform.position) - hands.right.transform.position).magnitude < 0.12f, "the right hand is on the box's surface");
        T.Check((c.ClosestPoint(hands.left.transform.position) - hands.left.transform.position).magnitude < 0.12f, "and so is the left");
        T.Check((hands.right.transform.position - hands.left.transform.position).magnitude > 0.1f, "on two different places");
        Vector3 local = box.transform.InverseTransformPoint(hands.right.transform.position);
        Sim.Run(0.5f, 1f / 60f);
        T.Check((box.transform.InverseTransformPoint(hands.right.transform.position) - local).magnitude < 0.02f, "the hand stays on the same spot of the box as it moves");
        Grab.Drop();
        Sim.Step();
        T.Check(!hands.RightHolds && !hands.LeftHolds, "letting go lets go with both hands");
        T.Check(hands.right.IsBlending, "and the fingers open");
        Sim.Run(0.2f, 1f / 60f);
        FingerAngles relaxed = GripPose.Relaxed;
        T.Near(hands.right.Curl[4], relaxed.curl[4], 12f, "open again");
        Sim.Run(0.5f, 1f / 60f);
        T.Check(hands.Shown && hands.RightHolds && hands.right.Pose == HandOf("baseball_bat").gripPose, "a moment later the hands take up the bat again");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AE09_ObjectsFromAPeaToAChair_AreHeldWithoutClippingTheCamera_OrBeingDroppedWhenDestroyed()
    {
        Room.Build();
        FaceOpenSpace();
        HeldHands hands = Hands;
        Grab.maxMass = 12f;
        var makers = new Func<Rigidbody>[]
        {
            () => Loose("shard", PrimitiveType.Cube, Vector3.one * 0.01f, 0.001f),
            () => Loose("bottle", PrimitiveType.Cylinder, new Vector3(0.07f, 0.13f, 0.07f), 0.4f),
            () => Loose("chair", PrimitiveType.Cube, new Vector3(0.45f, 0.9f, 0.45f), 10f),
        };
        foreach (Func<Rigidbody> make in makers)
        {
            Rigidbody thing = make(); // one at a time, so the big one does not hide the small
            Sim.Step();
            T.Check(Grab.TryGrab(new Ray(Room.Cam.transform.position, (thing.position - Room.Cam.transform.position).normalized)), thing.name + " is picked up");
            Sim.Run(0.4f, 1f / 60f);
            T.Check(hands.RightHolds, thing.name + ": the right hand holds it");
            T.Check(Grab.Held == thing, thing.name + ": it is the thing itself that is held, not something behind it (" + (Grab.Held != null ? Grab.Held.name : "nothing") + ")");
            T.Check(hands.LeftHolds == (thing.name == "chair"), thing.name + ": the second hand joins for something big");
            float near = (hands.right.transform.position - Room.Cam.transform.position).magnitude;
            if (hands.LeftHolds) near = Mathf.Min(near, (hands.left.transform.position - Room.Cam.transform.position).magnitude);
            T.Check(near > 0.2f, thing.name + ": the hands stay out of the camera (" + near.ToString("0.000") + " m)");
            Grab.Drop();
            Sim.Run(0.1f, 1f / 60f);
            thing.gameObject.SetActive(false);
        }
        Rigidbody bottle = Loose("bottle 2", PrimitiveType.Cylinder, new Vector3(0.07f, 0.13f, 0.07f), 0.4f);
        Sim.Step();
        T.Check(Grab.TryGrab(new Ray(Room.Cam.transform.position, Room.Cam.transform.forward)) && hands.RightHolds, "a bottle is held");
        UnityEngine.Object.Destroy(bottle.gameObject);
        Sim.Run(0.1f, 1f / 60f);
        T.Check(!hands.RightHolds && !hands.LeftHolds, "destroyed in your hands, it is let go: no hand is left holding nothing");
        Sim.Run(0.6f, 1f / 60f);
        T.Check(hands.RightHolds && hands.right.Pose == HandOf("baseball_bat").gripPose, "and the bat is taken up again");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AE10_AThrow_OpensTheFingersOnRelease()
    {
        Room.Build();
        FaceOpenSpace();
        HeldHands hands = Hands;
        Room.Arsenal.Equip("stones");
        Settle();
        T.Check(hands.RightHolds, "a stone is held");
        float closed = hands.right.Curl[4];
        ThrowController tc = Sim.FindAll<ThrowController>().Single();
        tc.BeginWindup();
        Sim.Run(0.3f, 1f / 60f);
        T.Check(hands.RightHolds, "still holding it through the wind-up");
        tc.Release();
        Sim.Step();
        T.Check(!hands.RightHolds && hands.right.IsBlending, "the throw lets go: the fingers start to open");
        Sim.Run(0.15f, 1f / 60f);
        T.Check(hands.right.Curl[4] < closed - 5f, "they are open a moment later");
        Sim.Run(0.7f, 1f / 60f);
        T.Check(hands.RightHolds && Mathf.Abs(hands.right.Curl[4] - closed) < 3f, "the next stone is taken in the hand");
        // something picked up and thrown opens the fingers too
        Room.Arsenal.Equip("baseball_bat");
        Rigidbody box = Loose("box", PrimitiveType.Cube, Vector3.one * 0.15f, 1f);
        Sim.Step();
        T.Check(Grab.TryGrab(new Ray(Room.Cam.transform.position, Room.Cam.transform.forward)), "a box is picked up");
        Sim.Run(0.3f, 1f / 60f);
        T.Check(hands.RightHolds, "held");
        Grab.Throw(1f);
        Sim.Step();
        T.Check(!hands.RightHolds, "thrown: the hands let go");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AE11_TheExtinguisher_IsHeldInBothHands_AndTheNozzleHandSqueezes()
    {
        Room.Build();
        FaceOpenSpace();
        HeldHands hands = Hands;
        Room.Arsenal.Equip("korean_fire_extinguisher_01");
        Settle();
        T.Check(hands.Shown && hands.RightHolds && hands.LeftHolds, "the extinguisher is held in both hands");
        Extinguisher ex = Sim.FindAll<Extinguisher>().Single();
        T.Check(ex.hands == hands, "the extinguisher knows the hands");
        float resting = hands.right.Curl[4];
        float other = hands.left.Curl[4];
        ex.BeginSpray();
        T.Check(ex.IsSpraying, "spraying");
        Sim.Run(0.3f, 1f / 60f);
        T.Check(hands.right.Curl[4] > resting + 4f, "the nozzle hand squeezes: its fingers close further (" + resting.ToString("0.0") + " -> " + hands.right.Curl[4].ToString("0.0") + ")");
        T.Near(hands.left.Curl[4], other, 0.01f, "the other hand holds still");
        ex.EndSpray();
        Sim.Run(0.3f, 1f / 60f);
        T.Near(hands.right.Curl[4], resting, 0.5f, "letting go of the trigger, it relaxes back");
        T.Check(hands.RightHolds && hands.LeftHolds, "and still holds");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AE11b_EverythingHeldInTheHand_HasHandsInViewAndPointingAwayFromYou()
    {
        Room.Build();
        FaceOpenSpace();
        HeldHands hands = Hands;
        foreach (string id in new[] { "stones", "balls", "bowling_ball", "korean_fire_extinguisher_01" })
        {
            Room.Arsenal.Equip(id);
            Settle();
            T.Check(hands.Shown && hands.RightHolds, id + ": the right hand holds it");
            foreach (HandRig hand in new[] { hands.right, hands.left })
            {
                if (hand == hands.left && !hands.LeftHolds) continue;
                Vector3 p = Room.Cam.transform.InverseTransformPoint(hand.transform.position);
                Vector3 f = Room.Cam.transform.InverseTransformDirection(hand.transform.forward);
                T.Check(p.z > 0.2f && p.z < 1.0f && Mathf.Abs(p.x) < 0.7f && p.y > -0.8f && p.y < 0.3f, id + ": " + hand.name + " is in view at " + p);
                T.Check(f.z > 0.15f, id + ": " + hand.name + " points away from the camera (" + f + ")");
            }
        }
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    // ---------------------------------------------------------------- Task 6.5: blade and metal reflections

    static GameObject LookOf(string id)
    {
        MeleeWeapon w = HandOf(id);
        Transform holder = w.transform.Find("Model Holder");
        T.Check(holder != null, id + " has its model");
        return holder.gameObject;
    }

    static Material[] MaterialsOf(GameObject look) => look.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).ToArray();

    [Test]
    static void AE12_EveryBlade_HasAMetalMaterial_InRange_AndUsesTheProbe()
    {
        Room.Build();
        var blades = Room.Arsenal.weapons.Where(RageRoom.EditorTools.MetalContent.Shines).ToArray();
        T.Check(blades.Length == 4, "four blades: " + blades.Length);
        foreach (WeaponDef def in Room.Arsenal.weapons)
        {
            if (HandOf(def.id) == null) continue; // thrown and sprayed things are pictures in your hand, not swung weapons
            GameObject look = LookOf(def.id);
            foreach (Renderer r in look.GetComponentsInChildren<Renderer>(true))
                T.Check(r.reflectionProbeUsage == UnityEngine.Rendering.ReflectionProbeUsage.BlendProbesAndSkybox, def.id + ": " + r.name + " picks up the room's reflections");
            if (!RageRoom.EditorTools.MetalContent.Shines(def)) continue;
            Material[] mats = MaterialsOf(look);
            T.Check(mats.Any(m => m.GetFloat("_Metallic") >= 0.8f && m.GetFloat("_Smoothness") >= 0.8f && m.GetFloat("_Smoothness") <= 0.97f),
                    def.id + " is metal that is polished but not a perfect mirror: " + string.Join(", ", mats.Select(m => m.name + " m" + m.GetFloat("_Metallic") + " s" + m.GetFloat("_Smoothness"))));
        }
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void AE12b_ASteelSlotBecomesMirrorSteel_AHandleAndATexturedBladeKeepTheirLook()
    {
        Room.Build();
        WeaponDef knife = Room.Arsenal.weapons.First(d => d.id == "chef_knife");
        var go = new GameObject("two slots");
        var steel = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Steel_Polished" };
        var plastic = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Plastic_Black" };
        plastic.SetFloat("_Smoothness", 0.3f);
        plastic.SetFloat("_Metallic", 0f);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = new[] { steel, plastic };
        RageRoom.EditorTools.MetalContent.Apply(go, knife);
        Material[] after = r.sharedMaterials;
        T.Check(after[0] != steel && after[0].GetFloat("_Metallic") >= 0.99f && after[0].GetFloat("_Smoothness") >= 0.95f, "the steel is mirror steel");
        T.Check(after[1] == plastic && after[1].GetFloat("_Metallic") == 0f, "the black handle is left alone");
        T.Check(r.reflectionProbeUsage == UnityEngine.Rendering.ReflectionProbeUsage.BlendProbesAndSkybox, "and the knife uses the probe");

        var atlas = new GameObject("atlas");
        var texture = new Texture2D(2, 2);
        var one = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "machete" };
        one.SetTexture("_BaseMap", texture);
        var r2 = atlas.AddComponent<MeshRenderer>();
        r2.sharedMaterials = new[] { one };
        RageRoom.EditorTools.MetalContent.Apply(atlas, Room.Arsenal.weapons.First(d => d.id == "machete"));
        Material m = r2.sharedMaterials[0];
        T.Check(m != one && m.GetTexture("_BaseMap") == texture, "a blade painted on one texture keeps its texture (its handle too)");
        T.Check(m.GetFloat("_Metallic") >= 0.8f && m.GetFloat("_Smoothness") >= 0.8f, "and shines like steel");
        T.Check(one.GetFloat("_Metallic") < 0.8f || !one.HasProperty("_Metallic"), "the shared original is not changed");
    }

    [Test]
    static void AE13_TheProbe_CoversTheStartPointAndThePegboard()
    {
        Room.Build();
        ReflectionProbe probe = Sim.FindAll<ReflectionProbe>().Single(p => p.name == "Reflections (wet floor, glass, steel)"); // the garage has its own
        Bounds box = new Bounds(probe.transform.position, probe.size);
        T.Check(box.Contains(Room.Cam.transform.position), "the start point is inside the probe's box");
        for (int i = 0; i < 18; i++)
            T.Check(box.Contains(RageRoom.EditorTools.TestRoomBuilder.RackSlot(i)), "the pegboard slot " + i + " is inside it");
        T.Check(probe.boxProjection && probe.hdr, "box projection and HDR, so the neon reflects where it is");
    }

    [Test]
    static void AE14_TheKnife_IsTheMostPolished_AndSkinIsNotMetal()
    {
        Room.Build();
        float Shine(string id) => MaterialsOf(LookOf(id)).Max(m => m.GetFloat("_Smoothness"));
        float knife = Shine("chef_knife");
        foreach (string other in new[] { "antique_katana_01", "wooden_handle_saber", "machete" })
            T.Check(knife > Shine(other), "the knife (" + knife + ") is more polished than the " + other + " (" + Shine(other) + ")");
        T.Check(knife >= 0.95f, "a clear mirror finish");
        foreach (Material skin in Hands.skins)
            T.Check(skin.GetFloat("_Metallic") == 0f && skin.GetFloat("_Smoothness") < 0.5f, "skin is not metal: " + skin.name);
    }
}
