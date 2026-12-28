using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>The player's character in the game: both views, the switch between them, and that nothing about hitting changes.</summary>
static class BF_PlayerInGame
{
    const float Dt = 1f / 60f;

    static PlayerView View => PlayerView.Current;
    static PlayerBody Body => PlayerBody.Current;

    static void Start(bool third, bool mobile = false)
    {
        Room.Build(mobile: mobile, character: true);
        T.Check(View != null && Body != null, "the room has her");
        if (third) GoThird();
    }

    static void GoThird()
    {
        GameSettings.ThirdPerson = true;
        Sim.Run(0.5f);
    }

    static Renderer Part(string name) => Body.Model.GetComponentsInChildren<Renderer>(true).First(r => r.name == name);
    static string Seen(Renderer r) => !r.enabled || !r.gameObject.activeInHierarchy ? "off" : r.shadowCastingMode == ShadowCastingMode.ShadowsOnly ? "shadow" : "seen";

    static void V()
    {
        FakeInput.Press(Keyboard.current.vKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.vKey);
        Sim.Step();
    }

    [Test]
    static void BF10_FirstPerson_ShowsHerBodyAndArms_HeadAndHairOnlyAsShadow_ThirdShowsHerWhole()
    {
        Start(false);
        Room.Equip("baseball_bat");
        T.Check(Seen(Part("Body_High")) == "seen", "looking down you see her body");
        foreach (string p in new[] { "Head_High", "Hair_High", "Arms_High" }) T.Check(Seen(Part(p)) == "shadow", p + " is only in the shadow: " + Seen(Part(p)));
        foreach (string l in new[] { "Medium", "Low" }) T.Check(Seen(Part("Body_" + l)) == "off", "only one level of detail is drawn");
        HeldHands hands = Sim.FindAll<HeldHands>().Single();
        Renderer[] arms = hands.right.GetComponentsInChildren<Renderer>(true).Concat(hands.left.GetComponentsInChildren<Renderer>(true)).ToArray();
        T.Check(arms.Count(r => Seen(r) == "seen") == 2 && arms.All(r => r.shadowCastingMode == ShadowCastingMode.Off), "her two own arms hold the bat, without a second shadow");
        T.Check(hands.left.transform.localScale.x < 0f, "the left one is the mirror image");
        T.Check(Sim.FindAll<HandRig>().Count(h => h.isActiveAndEnabled) == 2, "the plain hands are gone");
        GoThird();
        foreach (string p in new[] { "Body_High", "Head_High", "Hair_High", "Arms_High" }) T.Check(Seen(Part(p)) == "seen", p + " is seen from outside: " + Seen(Part(p)));
        T.Check(arms.All(r => Seen(r) == "off"), "the arms of the first person are not drawn twice");
        GameSettings.ThirdPerson = false;
        Sim.Run(0.5f);
        T.Check(Seen(Part("Head_High")) == "shadow" && arms.Count(r => Seen(r) == "seen") == 2, "and back again");
        T.Check(Sim.Errors.Count == 0, "no errors: " + string.Join("; ", Sim.Errors));
    }

    [Test]
    static void BF11_TheVKey_ChangesTheView_AndItIsRemembered_NotWhileAMenuIsOpen()
    {
        Start(false);
        T.Check(!GameSettings.ThirdPerson && View.Shown == View.Eye, "you start in first person");
        V();
        Sim.Run(0.4f);
        T.Check(GameSettings.ThirdPerson && View.Shown == View.Outside && View.Share == 1f, "V goes outside");
        T.Check(Camera.main == View.Outside && !View.Eye.enabled, "one camera is drawn from at a time");
        SettingsStore.Save();
        SettingsStore.Load();
        T.Check(GameSettings.ThirdPerson, "a new launch starts as you left it");
        V();
        Sim.Run(0.4f);
        T.Check(!GameSettings.ThirdPerson && Camera.main == View.Eye && View.Share == 0f, "V goes back");
        RowSpec row = SettingsBindings.For(SettingsTab.Controls).FirstOrDefault(r => r.id == "view");
        T.Check(row != null, "Settings has it under Controls");
        PauseMenu menu = Sim.FindAll<PauseMenu>().Single();
        menu.Open();
        Sim.Step();
        V();
        T.Check(!GameSettings.ThirdPerson, "V does nothing while the menu is open");
        GameSettings.ThirdPerson = true; // the settings row does
        Sim.Run(0.4f);
        T.Check(View.Shown == View.Outside && View.Share == 1f, "changed in the menu, you see it behind the menu");
        menu.Resume();
    }

    [Test]
    static void BF12_ThePhone_HasAButtonForIt()
    {
        Start(false, mobile: true);
        ViewButton button = Sim.FindAll<ViewButton>().Single();
        button.OnPointerClick(new PointerEventData(EventSystem.current));
        T.Check(GameSettings.ThirdPerson, "a tap goes to third person");
        button.OnPointerClick(new PointerEventData(EventSystem.current));
        T.Check(!GameSettings.ThirdPerson, "a tap goes back");
        var at = (RectTransform)button.transform;
        foreach (string other in new[] { "Swing Button", "Drop Button", "Weapons Button", "Next Button", "Overdrive Button" })
        {
            var b = (RectTransform)at.parent.Find(other);
            Vector2 Mid(RectTransform r) => r.anchoredPosition + new Vector2((0.5f - r.pivot.x) * r.sizeDelta.x, (0.5f - r.pivot.y) * r.sizeDelta.y);
            T.Check((Mid(at) - Mid(b)).magnitude >= (at.sizeDelta.x + b.sizeDelta.x) * 0.5f, "it does not overlap the " + other);
        }
    }

    [Test]
    static void BF13_TheChange_TakesAQuarterSecond_WithoutAJump_AndTheCrosshairStaysOnItsTarget()
    {
        Start(false);
        Vector3 seen = Room.CenterOf(Room.Get("Wine Bottle"));
        Room.StandAndAim(seen, 1.6f, new Vector3(0f, 0f, 0f) - new Vector3(seen.x, 0f, seen.z));
        for (int way = 0; way < 2; way++)
        {
            GameSettings.ThirdPerson = way == 0;
            Vector3 was = View.Shown.transform.position;
            Quaternion turned = View.Shown.transform.rotation;
            int frames = 0;
            float jump = 0f, spin = 0f, off = 0f;
            float goal = way == 0 ? 1f : 0f;
            for (int i = 0; i < 40; i++)
            {
                Sim.Step(Dt);
                if (View.Share != goal) frames++;
                Transform cam = View.Shown.transform;
                jump = Mathf.Max(jump, (cam.position - was).magnitude);
                spin = Mathf.Max(spin, Quaternion.Angle(cam.rotation, turned));
                off = Mathf.Max(off, Vector3.Angle(cam.forward, seen - cam.position));
                was = cam.position;
                turned = cam.rotation;
            }
            float seconds = (frames + 1) * Dt;
            T.Check(seconds > 0.2f && seconds < 0.3f, $"it takes {seconds:0.00} s");
            T.Check(jump < 0.32f && spin < 6f, $"no jump: at most {jump:0.00} m and {spin:0.0} degrees in one picture");
            T.Check(off < 1.5f, $"the crosshair stays on the bottle ({off:0.0} degrees off)");
            T.Note($"{(way == 0 ? "out" : "back")}: {seconds:0.00} s, at most {jump * 100f:0} cm and {spin:0.0} degrees a picture, crosshair {off:0.0} degrees off");
        }
    }

    struct Blow { public string what; public Vector3 point; public float strength, impulse; public int frame; public bool broke; }

    /// <summary>Turns the view until the eye looks this way.</summary>
    static void TurnEye(Vector3 way)
    {
        for (int i = 0; i < 25; i++)
        {
            Vector3 have = Room.Controller.cameraPivot.forward;
            float yaw = Mathf.DeltaAngle(Mathf.Atan2(have.x, have.z) * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
            float pitch = (Mathf.Asin(have.y) - Mathf.Asin(way.y)) * Mathf.Rad2Deg;
            FakeInput.MouseDelta(new Vector2(yaw / Room.Controller.mouseSensitivity, -pitch / Room.Controller.mouseSensitivity) * 0.7f);
            Sim.Step(Dt);
        }
    }

    /// <summary>One blow at a thing. 'look' is the way the eye looks: taken from it if it is zero, else set.</summary>
    static List<Blow> Strike(bool third, string weapon, string target, int index, float distance, float charge, float lift, ref Vector3 look)
    {
        Start(third);
        Room.Equip(weapon);
        Breakable b = Room.Get(target, index);
        Vector3 at = Room.CenterOf(b) + Vector3.up * lift;
        Room.StandAndAim(at, distance);
        Sim.Run(0.4f);
        Room.AimAt(at);
        if (look == Vector3.zero) look = Room.Controller.cameraPivot.forward;
        else
        {
            float aside = Vector3.Angle(look, Room.Controller.cameraPivot.forward);
            T.Check(aside < 3f, $"aimed at the same thing the eye looks the same way ({aside:0.0} degrees apart)");
            TurnEye(look);
            aside = Vector3.Angle(look, Room.Controller.cameraPivot.forward);
            T.Check(aside < 0.1f, $"the eye can be turned that way ({aside:0.00} degrees off)");
        }
        var blows = new List<Blow>();
        int frame = 0;
        Action<MeleeHit> note = h => blows.Add(new Blow { what = h.collider != null ? h.collider.transform.root.name + "/" + h.collider.name : "", point = h.point, strength = h.strength, impulse = h.impulse, frame = frame, broke = h.broke });
        Room.Swing.Current.Struck += note;
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(Dt);
        Sim.Run(charge, Dt);
        FakeInput.Release(Mouse.current.leftButton);
        for (frame = 1; frame < 80; frame++) Sim.Step(Dt);
        Room.Swing.Current.Struck -= note;
        return blows;
    }

    [Test]
    static void BF14_ABlow_HitsTheSameThing_AtTheSamePointAndTime_JustAsHard_InBothViews()
    {
        float worstPoint = 0f, worstHard = 0f;
        foreach ((string weapon, string target, float distance, float charge, float lift) c in new[]
                 { ("baseball_bat", "Wine Bottle", 1.1f, 0.9f, 0f), ("baseball_bat", "Wine Bottle", 1.3f, 0.2f, 0f), ("sledgehammer_01", "Marble Bust", 1.3f, 1.2f, 0.1f), ("baseball_bat", "Marble Bust", 1.4f, 0.6f, 0f),
                   ("chef_knife", "Wine Bottle", 0.9f, 0.3f, 0f), ("antique_katana_01", "Marble Bust", 1.2f, 0.8f, 0.05f) })
        {
            Vector3 look = Vector3.zero;
            List<Blow> first = Strike(false, c.weapon, c.target, 0, c.distance, c.charge, c.lift, ref look), third = Strike(true, c.weapon, c.target, 0, c.distance, c.charge, c.lift, ref look);
            string name = $"{c.weapon} on {c.target}, wound up {c.charge:0.0} s";
            T.Check(first.Count > 0, name + " hits in first person");
            T.Check(third.Count > 0, name + " hits in third person");
            for (int i = 0; i < 1; i++)
            {
                T.Check(first[i].what == third[i].what, $"{name}: {first[i].what} and {third[i].what}");
                float apart = (first[i].point - third[i].point).magnitude, hard = Mathf.Abs(third[i].impulse / Mathf.Max(first[i].impulse, 1e-4f) - 1f);
                worstPoint = Mathf.Max(worstPoint, apart);
                worstHard = Mathf.Max(worstHard, hard);
                T.Check(apart < 0.01f, $"{name}: the points are {apart * 100f:0.0} cm apart");
                T.Check(hard < 0.02f, $"{name}: {first[i].impulse:0.0} and {third[i].impulse:0.0} N·s");
                T.Check(Mathf.Abs(first[i].frame - third[i].frame) <= 1, $"{name}: after {first[i].frame} and {third[i].frame} pictures");
                T.Check(first[i].broke == third[i].broke, name + ": breaks it in both or in neither");
            }
        }
        T.Note($"hit points at most {worstPoint * 1000f:0} mm apart, blows at most {worstHard * 100f:0.0}% different");
    }

    [Test]
    static void BF15_AThrow_LandsOnTheSamePlace_AndEReachesForTheSameThing()
    {
        var spots = new List<Vector3>();
        var taken = new List<string>();
        foreach (bool third in new[] { false, true })
        {
            Start(third);
            Room.Equip("stones");
            Vector3 at = Room.CenterOf(Room.Get("Wine Bottle"));
            Room.StandAndAim(at, 2.2f);
            Sim.Run(0.3f);
            Room.AimAt(at);
            HashSet<Rigidbody> before = new HashSet<Rigidbody>(Sim.FindAll<Rigidbody>().Where(r => r.gameObject.activeInHierarchy));
            var thrower = Room.Player.GetComponent<ThrowController>();
            Vector3 left = Vector3.zero;
            FakeInput.Press(Mouse.current.leftButton);
            Sim.Step(Dt);
            Sim.Run(0.5f, Dt);
            FakeInput.Release(Mouse.current.leftButton);
            Sim.Step(Dt);
            Sim.Step(Dt);
            Rigidbody stone = Sim.FindAll<Rigidbody>().FirstOrDefault(r => r.gameObject.activeInHierarchy && !before.Contains(r) && r.linearVelocity.magnitude > 3f);
            T.Check(stone != null, "a stone is in the air");
            spots.Add(stone.linearVelocity.normalized);
            spots.Add(stone.position);

            Start(third);
            Breakable b = Room.Get("Wine Bottle");
            Room.StandAndAim(Room.CenterOf(b), 1.0f);
            Sim.Run(0.3f);
            Room.AimAt(Room.CenterOf(b));
            FakeInput.Press(Keyboard.current.eKey);
            Sim.Step();
            FakeInput.Release(Keyboard.current.eKey);
            Sim.Run(0.3f);
            Rigidbody held = Room.Controller.grabber.Held;
            taken.Add(held != null ? held.name : "nothing");
        }
        T.Check(Vector3.Angle(spots[0], spots[2]) < 1.5f, $"the stones fly {Vector3.Angle(spots[0], spots[2]):0.0} degrees apart");
        T.Check((spots[1] - spots[3]).magnitude < 0.06f, $"from the same hand ({(spots[1] - spots[3]).magnitude * 100f:0.0} cm apart)");
        T.Check(taken[0] == taken[1] && taken[0] != "nothing", $"E takes {taken[0]} and {taken[1]}");
    }

    [Test]
    static void BF16_TheCamera_NeverStandsInAWall_OrInHer_WhereverSheStands()
    {
        Start(true);
        int looked = 0, own = 0;
        var walls = new Collider[16];
        int solid = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask & ~RageRoomLayers.DebrisMask;
        var capsule = Room.Player.GetComponent<CharacterController>();
        for (float x = -3.2f; x <= 3.21f; x += 0.8f)
            for (float z = -3.2f; z <= 3.21f; z += 0.8f)
            {
                var feet = new Vector3(x, 0.02f, z);
                if (Physics.OverlapBoxNonAlloc(feet + Vector3.up * (capsule.height * 0.5f + 0.05f), new Vector3(capsule.radius, capsule.height * 0.5f, capsule.radius), walls, Quaternion.identity, solid, QueryTriggerInteraction.Ignore) > 0) continue; // no room to stand here
                Room.Player.transform.position = new Vector3(x, 0f, z);
                for (int turn = 0; turn < 8; turn++)
                {
                    FakeInput.MouseDelta(new Vector2(45f / Room.Controller.mouseSensitivity, (turn % 3 - 1) * 25f / Room.Controller.mouseSensitivity));
                    for (int i = 0; i < 3; i++)
                    {
                        Sim.Step(Dt);
                        looked++;
                        Vector3 cam = View.Shown.transform.position, eye = Room.Controller.cameraPivot.position;
                        if (View.Shown == View.Eye) { own++; continue; }
                        int n = Physics.OverlapBoxNonAlloc(cam, Vector3.one * View.Outside.nearClipPlane, walls, View.Shown.transform.rotation, solid, QueryTriggerInteraction.Ignore);
                        for (int k = 0; k < n; k++)
                            T.Check(walls[k].attachedRigidbody != null && !walls[k].attachedRigidbody.isKinematic, $"the camera is in {walls[k].name} at {cam} (she stands at {x:0.0}, {z:0.0}, turn {turn})");
                        T.Check(!Physics.Raycast(eye, (cam - eye).normalized, out RaycastHit hit, (cam - eye).magnitude, solid, QueryTriggerInteraction.Ignore) || hit.rigidbody != null && !hit.rigidbody.isKinematic,
                            $"nothing stands between her and the camera ({(hit.collider != null ? hit.collider.name : "")}, she stands at {x:0.0}, {z:0.0}, turn {turn})");
                        if (View.SeenFromOutside)
                        {
                            Vector3 head = Head();
                            T.Check((cam - head).magnitude > 0.16f, $"the camera is not in her head ({(cam - head).magnitude:0.00} m)");
                        }
                    }
                }
            }
        T.Check(looked > 500, "she stood in many places: " + looked);
        T.Check(own < looked * 0.35f, $"the camera is outside most of the time ({own} of {looked} from her eyes)");
        T.Note($"{looked} pictures looked at, {own} from her own eyes for want of room");
    }

    static Vector3 Head()
    {
        BodyMotion m = Body.Motion;
        return m.Root + m.RootTurn * m.rig.at[m.rig.Index("Head")] + Vector3.up * 0.08f;
    }

    [Test]
    static void BF17_HerHands_AreOnTheGrip_OfEveryWeapon_AtRestAndInTheSwing()
    {
        Start(true);
        HeldHands hands = Sim.FindAll<HeldHands>().Single();
        float worst = 0f;
        string where = "";
        void Look(string what)
        {
            BodyMotion m = Body.Motion;
            foreach (bool left in new[] { false, true })
            {
                if (!hands.Shown || !(left ? hands.LeftHolds : hands.RightHolds)) continue;
                Vector3 wrist = m.Root + m.RootTurn * m.rig.at[m.rig.Index(left ? "wrist_L" : "wrist_R")];
                HandRig hand = left ? hands.left : hands.right;
                Vector3 want = hand.bones[hand.IndexOf("wrist")].position;
                float off = (wrist - want).magnitude;
                if (off > worst) { worst = off; where = $"{what}, {(left ? "left" : "right")}"; }
            }
        }
        foreach (string id in Room.Arsenal.weapons.Select(w => w.id))
        {
            Room.Equip(id);
            Sim.Run(0.4f);
            Look(id);
            if (Room.Swing.Current == null) continue;
            FakeInput.Press(Mouse.current.leftButton);
            for (int i = 0; i < 40; i++) { Sim.Step(Dt); if (i > 12) Look(id + " wound up"); }
            FakeInput.Release(Mouse.current.leftButton);
            for (int i = 0; i < 50; i++) { Sim.Step(Dt); Look(id + " in the swing"); }
            Sim.Run(0.6f);
        }
        T.Note($"wrists at most {worst * 100f:0.0} cm from where the hands hold ({where})");
        T.Check(worst < 0.04f, $"her hands are on what she holds: {worst * 100f:0.0} cm off ({where})");
    }

    [Test]
    static void BF18_GraphicsLow_HasTheLightMeshes_AndSkinTonesReachHer()
    {
        Start(true);
        GameSettings.Level = GraphicsLevel.Low; SettingsBindings.ApplyGraphics();
        Sim.Run(0.2f);
        T.Check(Body.Detail == "Low" && Seen(Part("Hair_Low")) == "seen" && Seen(Part("Hair_High")) == "off", "Low draws the light meshes");
        T.Check(Part("Hair_Low").sharedMaterials[0].name == "hair_low", "with the light materials: " + Part("Hair_Low").sharedMaterials[0].name);
        GameSettings.SkinTone = 2;
        Sim.Step();
        Material skin = Part("Head_Low").sharedMaterials.First(m => m.name.StartsWith("skin_head"));
        T.Check(skin.GetColor("_BaseColor") == PlayerLook.Tones[2], "the skin takes the tone from Settings");
        GameSettings.Level = GraphicsLevel.High; SettingsBindings.ApplyGraphics();
        GameSettings.SkinTone = 0;
        Sim.Run(0.2f);
        T.Check(Body.Detail == "High" && Seen(Part("Hair_High")) == "seen", "and High the full ones again");
        T.Check(Part("Hair_High").sharedMaterials[0].name == "hair", "in the full materials: " + Part("Hair_High").sharedMaterials[0].name);
        T.Check(Part("Head_High").sharedMaterials.First(m => m.name.StartsWith("skin_head")).GetColor("_BaseColor") == Color.white, "painted skin as it is");
    }

    [Test]
    static void BF19_WithoutTheCharacter_TheGameIsAsBefore()
    {
        if (Environment.GetEnvironmentVariable("PLAYER") == "1") return;
        Room.Build(mobile: true);
        T.Check(PlayerView.Current == null && PlayerBody.Current == null, "no second view");
        T.Check(Sim.FindAll<ViewButton>().Count() == 0, "and no button for it");
        T.Check(Camera.main == Room.Controller.viewCamera, "one camera");
    }

    [Test]
    static void BF20_YouHearFromYourOwnHead_InBothViews_AndNothingSticksToTheThirdPersonsScreen()
    {
        Start(false);
        Transform ears = PlayerView.Ears;
        GoThird();
        T.Check(PlayerView.Ears == ears, "the listener does not move away with the camera");
        T.Check(Sim.FindAll<AudioListener>().Count(l => l.isActiveAndEnabled) == 1, "there is one listener");
        T.Check(Visor.Main == null || Visor.Main.Covered, "what sticks to your eyes is not on this camera");
        GameSettings.ThirdPerson = false;
        Sim.Run(0.4f);
        T.Check(Visor.Main == null || !Visor.Main.Covered, "in first person it is back");
    }

    /// <summary>Where a physics step finds the eye: what holds and sprays starts from there.</summary>
    sealed class EyeInPhysics : MonoBehaviour
    {
        internal float worst;
        internal int steps;
        void FixedUpdate()
        {
            PlayerController player = Room.Controller;
            steps++;
            worst = Mathf.Max(worst, Quaternion.Angle(player.viewCamera.transform.rotation, player.cameraPivot.rotation));
            worst = Mathf.Max(worst, (player.viewCamera.transform.position - player.cameraPivot.position).magnitude * 100f);
        }
    }

    [Test]
    static void BF21_PhysicsSteps_FindTheEyeWhereItLooks_NotWhereTheHandsAreDrawn()
    {
        Start(true);
        var probe = Room.Player.AddComponent<EyeInPhysics>();
        Room.Equip("baseball_bat");
        for (int i = 0; i < 60; i++)
        {
            FakeInput.MouseDelta(new Vector2(20f, i < 30 ? -12f : 12f));
            Sim.Step(Dt);
        }
        T.Check(probe.steps > 30, "steps were made: " + probe.steps);
        T.Check(probe.worst < 0.01f, $"the eye is where it looks ({probe.worst:0.00} degrees or cm off)");
    }

    [Test]
    static void BF22_TheWoodenRoomsPlainShadow_IsOffWhenSheIsThere()
    {
        foreach (bool her in new[] { true, false })
        {
            Room.Build(play: false, character: her);
            var blocks = new GameObject("Player shadow body"); // as the Wooden Room's builder makes it
            blocks.transform.SetParent(Sim.Find("Player").transform, false);
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            part.transform.SetParent(blocks.transform, false);
            Room.Play();
            T.Check(Sim.FindAll<MeshRenderer>().Single(r => r.transform.parent != null && r.transform.parent.name == "Player shadow body").enabled != her, her ? "she throws the shadow herself" : "without her the plain one stays");
        }
    }

    [Test]
    static void BF23_TheViewAndTheBody_AllocateNothing_WhileYouPlay()
    {
        foreach (bool third in new[] { false, true })
        {
            Start(third);
            Room.Equip("baseball_bat");
            Action Late(object o) => (Action)Delegate.CreateDelegate(typeof(Action), o, o.GetType().GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance));
            Action view = Late(View), body = Late(Body);
            float yaw = 0f, pitch = 10f;
            long used = 0;
            FakeInput.Press(Keyboard.current.wKey);
            for (int i = 0; i < 90; i++)
            {
                FakeInput.MouseDelta(new Vector2(12f, 0f));
                Sim.Step(Dt);
                yaw += 2f;
                long before = GC.GetAllocatedBytesForCurrentThread() - FakePhysics.QueryBytes;
                View.Aim(ref yaw, ref pitch);
                view();
                body();
                if (i >= 30) used += GC.GetAllocatedBytesForCurrentThread() - FakePhysics.QueryBytes - before; // the first ones fill the buffers
            }
            FakeInput.Release(Keyboard.current.wKey);
            T.Check(used == 0, $"{(third ? "third" : "first")} person: 60 frames ask for {used} bytes");
        }
    }

    [Test]
    static void BF24_ThePowderIsAStream_FromHerHandToTheCrosshair_InBothViews()
    {
        foreach (bool third in new[] { false, true })
        {
            string view = third ? "third person" : "first person";
            Start(third);
            Room.Arsenal.Equip(Array.FindIndex(Room.Arsenal.weapons, w => w.kind == WeaponKind.Spray));
            Sim.Run(0.6f, Dt);
            var ex = Sim.FindAll<Extinguisher>().Single();
            var before = new HashSet<ParticleSystem>(Sim.FindAll<ParticleSystem>().Where(p => p.isPlaying));
            var seen = new HashSet<ParticleSystem>();
            float quiet = 0f, longest = 0f, farthest = 0f, off = 0f;
            Transform eye = Room.Controller.cameraPivot;
            ex.BeginSpray();
            for (float t = 0f; t < 2f; t += Dt)
            {
                Sim.Step(Dt);
                bool any = false;
                foreach (ParticleSystem p in Sim.FindAll<ParticleSystem>())
                {
                    if (!p.isPlaying || before.Contains(p)) continue;
                    // a burst is over in one picture; only a stream goes on giving powder
                    if (p.main.loop && p.emission.rateOverTime.constant >= 20f || seen.Add(p)) any = true;
                    farthest = Mathf.Max(farthest, (p.transform.position - ex.hands.right.transform.position).magnitude);
                    Vector3 aim = Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, ex.range, Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask, QueryTriggerInteraction.Ignore)
                        ? hit.point : eye.position + eye.forward * ex.range;
                    if (t > 0.3f) off = Mathf.Max(off, Vector3.Angle(p.transform.forward, aim - p.transform.position));
                }
                quiet = any ? 0f : quiet + Dt;
                longest = Mathf.Max(longest, quiet);
            }
            T.Check(longest < 0.12f, $"{view}: powder keeps coming while the button is held ({longest:0.00} s without any)");
            T.Check(farthest < 0.35f, $"{view}: it comes out of what she holds ({farthest:0.00} m from her hand)");
            T.Check(off < 3f, $"{view}: towards the crosshair ({off:0.0} degrees off)");
            ex.EndSpray();
            Sim.Step(Dt);
            T.Check(!Sim.FindAll<ParticleSystem>().Any(p => p.isPlaying && p.main.loop && !before.Contains(p)), $"{view}: and stops with the button");
        }

        // the stream itself: it gets somewhere before it fades, it is no wall of white, and few enough pictures for a phone
        ParticleSystem powder = Sim.FindAll<Extinguisher>().Single().powderEffect;
        ParticleSystem.MainModule main = powder.main;
        float drag = powder.limitVelocityOverLifetime.drag.constant, life = main.startLifetime.constantMin, speed = main.startSpeed.constantMin;
        float gets = drag > 0f ? speed / drag * (1f - Mathf.Exp(-drag * life)) : speed * life;
        T.Check(gets >= 2f, $"even the slowest powder flies {gets:0.0} m before it is gone");
        Material look = powder.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        Color c = look.GetColor("_BaseColor");
        T.Check(look.shader.name.EndsWith("Particles/Unlit") && c.maxColorComponent < 0.65f, $"no sun or lamp makes it glow ({look.shader.name}, {c.maxColorComponent:0.00})");
        float alive = powder.emission.rateOverTime.constant * main.startLifetime.constantMax;
        T.Check(alive <= 40f && main.maxParticles >= alive, $"{alive:0} puffs in the air at most");
        T.Note($"{alive:0} puffs, the slowest flies {gets:0.0} m");
    }

    /// <summary>Where a point is in the picture on screen: 0..1 across and up, z metres before the camera.</summary>
    static Vector3 InPicture(Vector3 point)
    {
        Camera cam = View.Shown;
        Vector3 p = Quaternion.Inverse(cam.transform.rotation) * (point - cam.transform.position);
        float half = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = (float)Screen.width / Screen.height;
        if (p.z < 1e-3f) return new Vector3(-9f, -9f, p.z);
        return new Vector3(p.x / (p.z * half * aspect) * 0.5f + 0.5f, p.y / (p.z * half) * 0.5f + 0.5f, p.z);
    }

    static GameObject Wall(Vector3 at, Vector3 size)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Test wall";
        wall.transform.position = at;
        wall.transform.localScale = size;
        return wall;
    }

    static void Face(float yaw, float pitch)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector3 e = View.Shown.transform.eulerAngles;
            FakeInput.MouseDelta(new Vector2(Mathf.DeltaAngle(e.y, yaw), -Mathf.DeltaAngle(e.x, pitch)) / Room.Controller.mouseSensitivity);
            Sim.Step(Dt);
        }
    }

    [Test]
    static void BF25_BackingIntoAWall_SheIsInThePictureWhileSheIsDrawnFromOutside_AndHerWeaponIsNeverAlone()
    {
        const float Pace = 2.75f; // m/s
        int looked = 0, outside = 0;
        float lonely = 0f, leap = 0f;
        string where = "", leapt = "";
        var wrong = new List<string>();
        foreach (string walls in new[] { "behind", "behind and right", "behind and left", "behind, low ceiling" })
            foreach (float pitch in new[] { 0f, -40f, -15f, 20f, 50f, 75f })
            {
                Start(true);
                Room.Equip("baseball_bat");
                Vector3 open = new Vector3(200f, 0f, 0f); // far from the room: nothing but these walls
                Wall(open + new Vector3(0f, -0.5f, 0f), new Vector3(30f, 1f, 30f));
                Wall(open + new Vector3(0f, 1.5f, -3.5f), new Vector3(20f, 5f, 1f)); // its face is at z = -3
                if (walls.Contains("right")) Wall(open + new Vector3(0.95f, 1.5f, 0f), new Vector3(1f, 5f, 20f));
                if (walls.Contains("left")) Wall(open + new Vector3(-0.95f, 1.5f, 0f), new Vector3(1f, 5f, 20f));
                if (walls.Contains("ceiling")) Wall(open + new Vector3(0f, 2.6f, 0f), new Vector3(20f, 1f, 20f));
                Room.Player.transform.position = open;
                Face(0f, pitch);
                Sim.Run(0.6f, Dt);
                HeldHands hands = Sim.FindAll<HeldHands>().Single();
                Vector3 was = Vector3.zero;
                bool first = true;
                for (int i = 0; i < 150; i++)
                {
                    float z = i < 75 ? Mathf.Max(-2.68f, -i * Pace * Dt) : -2.68f + (i - 75) * Pace * Dt; // back until she touches it, then away again
                    Room.Player.transform.position = open + new Vector3(0f, 0f, z);
                    Sim.Step(Dt);
                    looked++;
                    string here = $"{walls}, looking {pitch:0} down, {3f + z:0.00} m from the wall, share {View.Share:0.00}";
                    Vector3 eye = InPicture(Room.Controller.cameraPivot.position);
                    if (View.SeenFromOutside)
                    {
                        outside++;
                        if (eye.z < 0f || eye.x < 0f || eye.x > 1f || eye.y < 0f || eye.y > 1f) wrong.Add($"out of the picture at {eye.x:0.00}, {eye.y:0.00}, {eye.z:0.00} m: {here}");
                    }
                    // what is drawn of the weapon and of the hands on it, as the camera sees it
                    Transform grip = Room.Swing.Current.gripMain;
                    Vector3 hand = InPicture(hands.right.bones[hands.right.IndexOf("wrist")].position), tip = InPicture(grip.position + grip.up * 0.45f);
                    bool tipSeen = tip.z > 0f && tip.x > 0f && tip.x < 1f && tip.y > 0f && tip.y < 1f, handSeen = hand.z > 0f && hand.x > -0.05f && hand.x < 1.05f && hand.y > -0.12f && hand.y < 1.05f;
                    bool herself = View.SeenFromOutside && eye.z > 0f && eye.x > 0f && eye.x < 1f && eye.y > 0f && eye.y < 1f;
                    if (tipSeen && !herself && (View.SeenFromOutside || pitch == 0f && !handSeen)) { lonely += Dt; where = here + $", hand at {hand.x:0.00}, {hand.y:0.00}"; }
                    // how far the weapon leaps in the picture, beyond what the camera's own way explains
                    Transform cam = View.Shown.transform;
                    Vector3 rel = Quaternion.Inverse(cam.rotation) * (grip.position - cam.position);
                    if (!first && (rel - was).magnitude > leap) { leap = (rel - was).magnitude; leapt = here; }
                    was = rel;
                    first = false;
                }
            }
        T.Note($"{looked} pictures, {outside} from outside; weapon without hands {lonely:0.00} s in all; it moves at most {leap * 100f:0} cm a picture ({leapt})");
        T.Check(wrong.Count == 0, $"{wrong.Count} pictures without her, such as: " + string.Join("; ", wrong.Where((w, i) => i % Mathf.Max(1, wrong.Count / 6) == 0).Take(6)));
        T.Check(lonely < 0.02f, $"the bat hangs alone for {lonely:0.00} s ({where})");
        T.Check(leap < 0.45f, $"the weapon does not leap: {leap:0.00} m in one picture ({leapt})");
        T.Check(outside > looked / 3, $"she is mostly seen from outside: {outside} of {looked}");
    }

    [Test]
    static void BF26_TheChange_TakesAQuarterSecond_AlsoWhenPicturesAreSlow()
    {
        foreach (float dt in new[] { 1f / 60f, 1f / 30f, 0.1f, 0.2f, 0.24f })
        {
            Start(false);
            for (int way = 0; way < 2; way++)
            {
                float goal = way == 0 ? 1f : 0f, took = 0f;
                GameSettings.ThirdPerson = way == 0;
                while (View.Share != goal && took < 3f) { Sim.Step(dt); took += dt; }
                T.Check(took < 0.25f + dt + 1e-3f, $"at {1f / dt:0} pictures a second it takes {took:0.00} s");
            }
        }
    }

    [Test]
    static void BF27_AllOfHer_IsLitFromOnePlace()
    {
        // each mesh reads the room's light at the middle of its own box unless told otherwise: by the cyan lamp her sleeves came out
        // brighter than her shirt, with a jagged line where the two meshes meet
        Start(true);
        Renderer[] all = Body.Model.GetComponentsInChildren<Renderer>(true);
        HeldHands hands = Sim.FindAll<HeldHands>().Single();
        Renderer[] arms = hands.right.GetComponentsInChildren<Renderer>(true).Concat(hands.left.GetComponentsInChildren<Renderer>(true)).ToArray();
        Transform at = all[0].probeAnchor;
        T.Check(at != null, "there is one place for it");
        T.Check(all.Concat(arms).All(r => r.probeAnchor == at), "every part of her uses it: " + string.Join(", ", all.Concat(arms).Where(r => r.probeAnchor != at).Select(r => r.name)));
        float height = at.position.y - Room.Player.transform.position.y;
        T.Check(height > 1.0f && height < 1.5f, $"in her chest ({height:0.00} m up)");
    }

    [Test]
    static void BF28_TheArmsYouSee_TakeNoShadowFromTheHiddenOnesInTheSamePlace()
    {
        Start(false);
        HeldHands hands = Sim.FindAll<HeldHands>().Single();
        foreach (GraphicsLevel level in new[] { GraphicsLevel.High, GraphicsLevel.Low })
        {
            GameSettings.Level = level;
            SettingsBindings.ApplyGraphics();
            GameSettings.SkinTone = 1;
            Sim.Run(0.2f);
            Renderer[] arms = hands.right.GetComponentsInChildren<Renderer>(true).Concat(hands.left.GetComponentsInChildren<Renderer>(true)).Where(r => Seen(r) == "seen").ToArray();
            T.Check(arms.Length == 2, "two arms are seen");
            foreach (Material m in arms.SelectMany(r => r.sharedMaterials))
            {
                T.Check(m.GetFloat("_ShadowLift") > 0.05f, $"{m.name} on {level} looks past the hidden arm for shadow ({m.GetFloat("_ShadowLift")} m)");
                if (m.name.StartsWith("skin")) T.Check(m.GetColor("_BaseColor") == PlayerLook.Tones[1], "and has her skin tone");
            }
            foreach (Material m in Body.Model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)) T.Check(m.GetFloat("_ShadowLift") == 0f, m.name + " on the rest of her does not");
        }
        GameSettings.SkinTone = 0;
        GameSettings.Level = GraphicsLevel.High;
        SettingsBindings.ApplyGraphics();
        T.Check(Body.Model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m.name.StartsWith("skin")).All(m => m.GetColor("_BaseColor") == Color.white), "the first tone is the painted skin");
    }

    [Test]
    static void BF29_ReachingFar_SheStepsIn_HerHeadStaysUp_AndAFootIsUnderHer()
    {
        float lowest = 9f, falling = 0f, apart = 0f;
        string low = "", fell = "", off = "";
        foreach (float dt in new[] { Dt, 1f / 30f })
            foreach (string id in new[] { "baseball_bat", "sledgehammer_01" })
                foreach (float below in new[] { -90f, 89f }) // a chop, a side swing
                    foreach (float far in new[] { 1.5f, 2.3f })
                        foreach (float pitch in new[] { -20f, 0f, 20f })
                        {
                            Start(true);
                            Room.Equip(id);
                            Room.Player.transform.position = new Vector3(200f, 0f, 0f);
                            Room.Swing.chopBelowAngle = below;
                            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            block.transform.localScale = Vector3.one * 0.25f;
                            block.transform.position = Room.Controller.cameraPivot.position + Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward * (far + 0.12f);
                            for (int i = 0; i < 4; i++)
                            {
                                Vector3 to = block.transform.position - View.Shown.transform.position;
                                Face(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg);
                            }
                            Sim.Run(0.4f, dt);
                            BodyMotion m = Body.Motion;
                            Vector3 At(string bone) => m.rig.at[m.rig.Index(bone)];
                            FakeInput.Press(Mouse.current.leftButton);
                            Sim.Step(dt);
                            Sim.Run(0.9f, dt);
                            FakeInput.Release(Mouse.current.leftButton);
                            float air = 0f;
                            for (float t = 0f; t < 0.8f; t += dt)
                            {
                                Sim.Step(dt);
                                string here = $"{id} {(below < 0f ? "down on" : "sideways at")} a thing {far:0.0} m away, {-pitch:0} degrees up, {1f / dt:0} pictures/s, {t:0.00} s in";
                                Vector3 skull = At("Head") + m.rig.turn[m.rig.Index("Head")] * new Vector3(0f, 0.09f, 0.02f);
                                float over = (Quaternion.Inverse(View.Shown.transform.rotation) * m.RootTurn * (skull - At("UpperChest"))).y;
                                if (over < lowest) { lowest = over; low = here; }
                                float foot = Mathf.Max(At("Foot_L").z, At("Foot_R").z), hips = At("Hips").z;
                                air = hips - foot > 0.30f ? air + dt : 0f;
                                if (air > falling) { falling = air; fell = here + $", hips {hips - foot:0.00} m past her front foot"; }
                                if (Room.Swing.IsSwinging && m.Missing > apart) { apart = m.Missing; off = here; }
                            }
                            UnityEngine.Object.Destroy(block);
                        }
        T.Note($"head at least {lowest * 100f:0} cm over her shoulders in the picture ({low}); without a foot under her for {falling:0.00} s ({fell}); hands at most {apart * 100f:0} cm short ({off})");
        T.Check(lowest > 0.19f, $"her head is in sight: {lowest * 100f:0} cm over her shoulders ({low})");
        T.Check(falling < 0.10f, $"a foot comes under her as fast as it can (its step takes 0.08 s): {falling:0.00} s ({fell})");
    }

    [Test]
    static void BF30_LookingStraightDown_SheSeesHerShirtAndShoes_NotIntoHerCollar()
    {
        Start(false);
        Face(0f, 80f);
        Sim.Run(0.5f, Dt);
        BodyMotion m = Body.Motion;
        Vector3 World(string bone) => m.Root + m.RootTurn * m.rig.at[m.rig.Index(bone)];
        Vector3 pitch = View.Shown.transform.eulerAngles, collar = InPicture(World("Neck") + m.RootTurn * new Vector3(0f, -0.03f, 0.13f));
        Vector3 toes = InPicture(World("Toes_L"));
        T.Note($"looking {pitch.x:0} degrees down: the front of her collar at {collar.y:0.00} of the picture's height, her toes at {toes.y:0.00}");
        T.Check(collar.y < 0f, $"her collar is below the picture ({collar.y:0.00})");
        T.Check(toes.y > 0f && toes.y < 1f, $"her shoes are in it ({toes.y:0.00})");
    }
}
