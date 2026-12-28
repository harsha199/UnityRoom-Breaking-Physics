using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The safety visor: what a nearby break throws at the camera, and how it sticks and slides (spec §6.14).</summary>
static class V_Visor
{
    static Visor VisorOn => Sim.FindAll<Visor>().Single();

    static SoundSet Clip(string name) => new SoundSet { clips = new[] { FakeMedia.Clip(name, 0.05f) }, volume = 1f, pitchRange = new Vector2(1f, 1f) };

    static Vector2 Centre => new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
    static float CentreRadius => Screen.height * 0.12f;

    /// <summary>The room with the visor listening to nothing: tests feed it breaks by hand, so nothing random reaches it.</summary>
    static Visor Quiet()
    {
        FeelSettings.ResetToDefaults();
        Room.Build();
        Visor visor = VisorOn;
        visor.tick = Clip("tick");
        visor.splat = Clip("splat");
        visor.enabled = false; // stops it hearing real breaks
        visor.enabled = true;
        return visor;
    }

    /// <summary>Break the wine bottle in front of the player for real, with the visor deaf to it, and return its live pieces.</summary>
    static List<PieceGroup> BrokenPieces(Visor visor, out Vector3 point)
    {
        visor.enabled = false;
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        Room.SwingOnce(1f);
        T.Check(bottle.IsBroken, "the bottle broke");
        visor.enabled = true;
        point = Room.CenterOf(bottle);
        var groups = Sim.FindAll<PieceGroup>().Where(g => g.gameObject.activeInHierarchy && g.Owner != null && g.Body != null).ToList();
        T.Check(groups.Count >= 1, $"it left pieces ({groups.Count})");
        return groups;
    }

    static Vector2 ProjectByHand(Camera cam, Vector3 world)
    {
        Vector3 local = cam.transform.InverseTransformPoint(world);
        float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = (float)Screen.width / Screen.height;
        return new Vector2((local.x / (local.z * halfH * aspect) * 0.5f + 0.5f) * Screen.width, (local.y / (local.z * halfH) * 0.5f + 0.5f) * Screen.height);
    }

    [Test]
    static void V01_APieceFiredAtTheCamera_HitsWhereItCrossesTheNearPlane_AndStopsThere()
    {
        Visor visor = Quiet();
        List<PieceGroup> pieces = BrokenPieces(visor, out _);
        Camera cam = Room.Cam;
        PieceGroup piece = pieces[0];
        Vector3 fwd = cam.transform.forward, up = cam.transform.up;
        float near = cam.nearClipPlane;
        piece.transform.position = cam.transform.position + fwd * 1.5f + up * 0.01f;
        piece.Body.linearVelocity = -fwd * 8f;
        Vector3 expected = cam.transform.position + fwd * near + up * 0.01f;

        visor.Consider(cam.transform.position + fwd * 1.5f, BreakKind.Split, RealMaterial.Glass, new[] { piece });
        T.Check(visor.ActiveCount == 0, "nothing sticks until the piece arrives");
        Sim.Run(0.1f);
        T.Check(visor.ActiveCount == 0 && piece.Owner != null, "still in flight half way there");
        Sim.Run(0.15f); // 1.47 m at 8 m/s is 0.184 s
        T.Check(visor.ActiveCount >= 1, $"it hit the visor ({visor.ActiveCount} items)");
        T.Check(piece.Owner == null && !piece.gameObject.activeInHierarchy, "its group went back to the pool at that moment, so nothing passes into the camera");
        Vector2 want = ProjectByHand(cam, expected);
        T.Check((visor.LastHitScreen - want).magnitude < 2f, $"at the near-plane crossing, {visor.LastHitScreen} vs {want}");
    }

    [Test]
    static void V12_ABatBlow_IsInThePiecesSpeed_WhenTheVisorJudgesThem()
    {
        // PhysX applies an impulse in the next step, so a body's velocity right at the break still reads 0. The visor must look
        // after the blow has landed, or a melee break (the commonest close one) would never send a piece anywhere.
        Visor visor = Quiet();
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        Room.SwingOnce(1f);
        T.Check(bottle.IsBroken, "the bottle broke under the bat");
        Sim.Run(0.3f);
        T.Check(visor.LastSeenSpeeds.Count >= 1, $"the visor looked at the pieces ({visor.LastSeenSpeeds.Count})");
        float fastest = visor.LastSeenSpeeds.Count > 0 ? visor.LastSeenSpeeds.Max() : 0f;
        T.Check(fastest > 1f, $"and saw the blow in their speed ({fastest:F2} m/s at the fastest)");
    }

    [Test]
    static void V02_ABreakThreeAndAHalfMetresAway_NeverReachesTheVisor()
    {
        Visor visor = Quiet();
        List<PieceGroup> pieces = BrokenPieces(visor, out _);
        Camera cam = Room.Cam;
        Vector3 fwd = cam.transform.forward;
        PieceGroup piece = pieces[0];
        piece.transform.position = cam.transform.position + fwd * 3.5f;
        piece.Body.linearVelocity = -fwd * 30f; // fast enough to arrive inside 0.2 s from far away, if it were considered
        visor.Consider(cam.transform.position + fwd * 3.5f, BreakKind.Shatter, RealMaterial.Glass, new[] { piece });
        Sim.Run(1f);
        T.Check(visor.ActiveCount == 0, "nothing stuck");
        T.Check(piece.Owner != null, "and the piece was left alone");
        T.Check(!VisorHits.InRange(3.5f) && VisorHits.InRange(3f) && VisorHits.InRange(0.5f), "the range is 3 m");
    }

    [Test]
    static void V03_AHeavyBreakClose_SendsUpToThreePiecesAtTheEdges_InsideItsSpread()
    {
        Visor visor = Quiet();
        List<PieceGroup> pieces = BrokenPieces(visor, out _);
        Camera cam = Room.Cam;
        Vector3 fwd = cam.transform.forward;
        Vector3 point = cam.transform.position + fwd * 1.5f;
        Vector3 toCam = (cam.transform.position - point).normalized;
        // Spread the pieces round the way to the camera: 5, 10, 15, 20 degrees (inside the spread) and 40, 60 (outside it).
        float[] angles = { 5f, 10f, 15f, 20f, 40f, 60f };
        var groups = new List<PieceGroup>();
        var before = new Dictionary<PieceGroup, Vector3>();
        for (int i = 0; i < angles.Length; i++)
        {
            PieceGroup g = i < pieces.Count ? pieces[i] : MakeGroup(pieces[0]);
            g.transform.position = point;
            Vector3 axis = Quaternion.AngleAxis(i * 60f, toCam) * cam.transform.up; // a different side each time
            Vector3 v = Quaternion.AngleAxis(angles[i], axis) * toCam * 4f;
            g.Body.linearVelocity = v;
            before[g] = v;
            groups.Add(g);
        }
        visor.Consider(point, BreakKind.Shatter, RealMaterial.Glass, groups);

        var redirects = visor.LastRedirects;
        T.Check(redirects.Count >= 1 && redirects.Count <= 3, $"1 to 3 pieces were sent at the visor ({redirects.Count})");
        foreach (Visor.Redirect r in redirects)
        {
            float turned = Vector3.Angle(before[r.group], r.group.Body.linearVelocity);
            T.Check(turned <= Visor.SpreadHalfAngle + 0.01f, $"turned {turned:F1} degrees, inside the {Visor.SpreadHalfAngle} degree spread");
            T.Check(Vector3.Angle(before[r.group], toCam) <= Visor.SpreadHalfAngle + 0.01f, "only a piece already heading roughly that way");
            T.Check((r.screen - Centre).magnitude >= CentreRadius, $"aimed at the edges, not the middle ({(r.screen - Centre).magnitude:F0} px out)");
        }
        // a medium break doesn't get this help, and a break beyond 2 m doesn't either
        visor.Consider(point, BreakKind.Split, RealMaterial.Glass, groups);
        T.Check(visor.LastRedirects.Count == 0, "a split sends nothing on purpose");
        visor.Consider(cam.transform.position + fwd * 2.5f, BreakKind.Shatter, RealMaterial.Glass, groups);
        T.Check(visor.LastRedirects.Count == 0, "and neither does a break 2.5 m away");
    }

    static PieceGroup MakeGroup(PieceGroup like)
    {
        PieceGroup g = Object.Instantiate(like);
        g.gameObject.SetActive(true);
        return g;
    }

    [Test]
    static void V04_EachMaterialSticksWhatTheTableSays_ForAsLongAsItSays()
    {
        void Rule(RealMaterial m, VisorItemKind kind, float life, bool hasSecond, VisorItemKind second, float secondLife)
        {
            VisorRule rule = VisorHits.RuleFor(m, out VisorItemKind got);
            T.Check(rule.any && got == kind && rule.kind == kind, $"{m}: {kind} (got {got})");
            T.Near(VisorHits.Lifetime(kind), life, 1e-4f, $"{m}: {kind} lasts {life} s");
            T.Check(rule.hasSecond == hasSecond, $"{m}: {(hasSecond ? "also leaves" : "leaves only")} one thing");
            if (hasSecond)
            {
                T.Check(rule.second == second, $"{m}: and a {second}");
                T.Near(VisorHits.Lifetime(second), secondLife, 1e-4f, $"{m}: {second} lasts {secondLife} s");
            }
        }
        Rule(RealMaterial.Glass, VisorItemKind.GlassShard, 1.5f, true, VisorItemKind.Scratch, 3f);
        Rule(RealMaterial.Porcelain, VisorItemKind.Chip, 0.3f, true, VisorItemKind.DustSmudge, 1.5f);
        Rule(RealMaterial.Terracotta, VisorItemKind.Chip, 0.3f, true, VisorItemKind.DustSmudge, 1.5f);
        Rule(RealMaterial.Marble, VisorItemKind.Chip, 0.3f, true, VisorItemKind.DustSmudge, 1.5f);
        Rule(RealMaterial.Oak, VisorItemKind.Splinter, 1.5f, true, VisorItemKind.DustSmudge, 1.5f);
        Rule(RealMaterial.Pine, VisorItemKind.Splinter, 1.5f, true, VisorItemKind.DustSmudge, 1.5f);
        Rule(RealMaterial.Fruit, VisorItemKind.Juice, 2f, false, default, 0f);
        Rule(RealMaterial.Cake, VisorItemKind.Juice, 2f, false, default, 0f);
        Rule(RealMaterial.Watermelon, VisorItemKind.Juice, 2f, true, VisorItemKind.Seed, 2.5f);
        Rule(RealMaterial.Pumpkin, VisorItemKind.Juice, 2f, true, VisorItemKind.Seed, 2.5f);
        Rule(RealMaterial.Electronics, VisorItemKind.Spark, 0.15f, false, default, 0f);
        T.Near(VisorHits.Lifetime(VisorItemKind.Powder), 2f, 1e-4f, "powder lasts 2 s");
        T.Near(VisorHits.Lifetime(VisorItemKind.WaterDrop), 2f, 1e-4f, "water drops last 2 s");
        T.Check(!VisorHits.RuleFor(RealMaterial.Steel, out _).any, "steel breaks into nothing that sticks");
    }

    [Test]
    static void V05_ThirtyHits_LeaveTwentyFourItems_AndTheSixOldestWentFirst()
    {
        Visor visor = Quiet();
        for (int i = 0; i < 30; i++)
        {
            visor.Hit(VisorItemKind.Splinter, new Vector2(100f + i * 50f, 150f));
            Sim.Run(0.05f);
        }
        T.Check(visor.ActiveCount == 24, $"24 items ({visor.ActiveCount})");
        T.Check(visor.EvictedCount == 6, $"the 6 oldest were faded out ({visor.EvictedCount})");
        List<int> serials = visor.Serials().OrderBy(s => s).ToList();
        T.Check(serials.SequenceEqual(Enumerable.Range(7, 24)), $"what is left is the newest 24 ({serials.First()}..{serials.Last()})");
    }

    [Test]
    static void V06_AHitInTheMiddle_IsOutOfTheCentre_InHalfASecond()
    {
        Visor visor = Quiet();
        visor.Hit(VisorItemKind.GlassShard, Centre);
        T.Check(visor.AnyInCentre(), "it starts in the middle of the view");
        Sim.Run(0.5f);
        T.Check(visor.ActiveCount == 1, "still stuck (a shard lasts 1.5 s)");
        T.Check(!visor.AnyInCentre(), "but it slid out of the crosshair's way");
    }

    [Test]
    static void V07_SwitchingVisorEffectsOff_StopsEveryItem()
    {
        Visor visor = Quiet();
        visor.Hit(VisorItemKind.Juice, new Vector2(300f, 300f));
        T.Check(visor.ActiveCount == 1, "one on the visor");
        FeelSettings.VisorEffectsEnabled = false;
        Sim.Step();
        T.Check(visor.ActiveCount == 0, "switching them off clears it");
        visor.Hit(VisorItemKind.Juice, new Vector2(300f, 300f));
        T.Check(visor.ActiveCount == 0, "and nothing new sticks");
        FeelSettings.VisorEffectsEnabled = true;
        visor.Hit(VisorItemKind.Juice, new Vector2(300f, 300f));
        T.Check(visor.ActiveCount == 1, "switching them back on works again");
        FeelSettings.ResetToDefaults();
    }

    [Test]
    static void V08_EachHitTicks_AndJuiceAndWaterSplat()
    {
        Visor visor = Quiet();
        List<string> Heard() => FakeMedia.Sounds.Select(s => s.clip.name).ToList();
        void Hit(VisorItemKind kind)
        {
            Sim.Run(0.2f);
            FakeMedia.Sounds.Clear();
            visor.Hit(kind, new Vector2(300f, 300f));
        }
        Hit(VisorItemKind.GlassShard);
        T.Check(Heard().SequenceEqual(new[] { "tick" }), $"a shard ticks ({string.Join(",", Heard())})");
        Hit(VisorItemKind.Chip);
        T.Check(Heard().SequenceEqual(new[] { "tick" }), $"a chip ticks ({string.Join(",", Heard())})");
        Hit(VisorItemKind.Juice);
        T.Check(Heard().SequenceEqual(new[] { "splat" }), $"juice splats ({string.Join(",", Heard())})");
        Hit(VisorItemKind.WaterDrop);
        T.Check(Heard().SequenceEqual(new[] { "splat" }), $"water splats ({string.Join(",", Heard())})");
        // a glass hit is one shard and one scratch but only one tick
        Sim.Run(0.2f);
        FakeMedia.Sounds.Clear();
        visor.Strike(VisorHits.RuleFor(RealMaterial.Glass, out _), new Vector2(500f, 300f));
        T.Check(Heard().Count == 1 && visor.CountOf(VisorItemKind.Scratch) == 1, $"a glass strike is two things and one tick ({string.Join(",", Heard())})");
    }

    [Test]
    static void V10_SprayingTheExtinguisherAtAWallWithinAMetre_DustsTheVisor()
    {
        Visor visor = Quiet();
        Room.Equip("korean_fire_extinguisher_01");
        // find a wall ahead and stand 0.8 m from it, facing it
        Vector3 eye = Room.Cam.transform.position;
        Room.AimAt(eye + Vector3.forward * 100f);
        T.Check(Physics.Raycast(Room.Cam.transform.position, Room.Cam.transform.forward, out RaycastHit wall, 100f, Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask, QueryTriggerInteraction.Ignore), "there is a wall ahead");
        Room.Player.transform.position += Room.Cam.transform.forward * (wall.distance - 0.8f);
        Sim.Step();
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(0.5f);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(visor.CountOf(VisorItemKind.Powder) >= 1, $"powder on the visor ({visor.CountOf(VisorItemKind.Powder)})");
        T.Check(visor.CountOf(VisorItemKind.Powder) <= 2, "but a dusting, not a blizzard");

        // from far away, none
        Sim.Run(3f);
        Room.Player.transform.position -= Room.Cam.transform.forward * 3f;
        Sim.Step();
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        Sim.Run(0.5f);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();
        T.Check(visor.CountOf(VisorItemKind.Powder) == 0, "spraying a wall 3.8 m away leaves the visor clean");
    }

    static string ShaderOfItem(int i) => Sim.Find("Visor Item " + i).GetComponent<MeshRenderer>().sharedMaterial.shader.name;

    [Test]
    static void V09_TheVisorBendsTheView_OnlyWhereTheShaderIsThere_IsSupported_AndNotOnLow()
    {
        Visor visor = Quiet();
        try
        {
            T.Check(visor.Refracting && ShaderOfItem(0) == "RageRoom/VisorDrop", $"by default the quads bend the view ({ShaderOfItem(0)})");

            LevelBudgets.Current = GraphicsLevel.Low;
            visor.RefreshMaterials();
            T.Check(!visor.Refracting && ShaderOfItem(0) != "RageRoom/VisorDrop", $"on Low they are plain sprites ({ShaderOfItem(0)})");
            LevelBudgets.Current = GraphicsLevel.High;
            visor.RefreshMaterials();
            T.Check(visor.Refracting, "back on High, they bend the view again");

            visor.refractionMaterial.shader.isSupported = false;
            visor.RefreshMaterials();
            T.Check(!visor.Refracting && ShaderOfItem(5) != "RageRoom/VisorDrop", "a shader this device can't run falls back to sprites");
            visor.refractionMaterial.shader.isSupported = true;

            Material lost = visor.refractionMaterial;
            visor.refractionMaterial = null; // the shader isn't in the project
            visor.RefreshMaterials();
            T.Check(!visor.Refracting && ShaderOfItem(23) != "RageRoom/VisorDrop", "with no shader there are sprites, and nothing fails");
            visor.refractionMaterial = lost;
            visor.RefreshMaterials();

            // each shape gets its own mask and normal map
            visor.masks[(int)VisorShape.Drop] = new Texture2D();
            visor.normals[(int)VisorShape.Drop] = new Texture2D();
            visor.RefreshMaterials();
            visor.Hit(VisorItemKind.Juice, new Vector2(300f, 300f));
            Material m = Sim.FindAll<MeshRenderer>().Where(r => r.gameObject.activeSelf && r.name.StartsWith("Visor Item")).Select(r => r.sharedMaterial).Single();
            T.Check(m.GetTexture("_MainTex") == visor.masks[(int)VisorShape.Drop] && m.GetTexture("_NormalMap") == visor.normals[(int)VisorShape.Drop],
                "a drop of juice uses the drop's mask and normal map");
        }
        finally { LevelBudgets.Current = GraphicsLevel.High; }
    }

    [Test]
    static void V11_TheShaderFile_HasWhatTheKitAndURPNeed()
    {
        string path = Path.Combine(FakeProject.KitRoot, "Assets", "_Project", "Shaders", "VisorDrop.shader");
        T.Check(File.Exists(path), "the shader is in the kit");
        string text = File.ReadAllText(path);
        foreach (string needle in new[]
        {
            "Shader \"RageRoom/VisorDrop\"", "\"RenderPipeline\"=\"UniversalPipeline\"", "\"Queue\"=\"Transparent+100\"", "\"RenderType\"=\"Transparent\"",
            "ZWrite Off", "ZTest Always", "Blend SrcAlpha OneMinusSrcAlpha",
            "_MainTex", "_NormalMap", "_Refraction", "_Tint", "_Highlight",
            "DeclareOpaqueTexture.hlsl", "SampleSceneColor(", "UnityPerMaterial",
        })
            T.Check(text.Contains(needle), $"the shader has {needle}");
        T.Check(text.Contains("_Refraction (\"Refraction\", Range(0, 0.1)) = 0.02"), "refraction defaults to 0.02");
        int open = text.Count(c => c == '{'), close = text.Count(c => c == '}');
        T.Check(open == close && open > 0, $"its braces balance ({open}/{close})");
    }

    [Test]
    static void V13_ACandyAtThreeMetresASecond_ShowsOneCandy_GoneWithinAThirdOfASecond_ASlowOneNone()
    {
        Visor visor = Quiet();
        Camera cam = Room.Cam;
        Vector3 fwd = cam.transform.forward, right = cam.transform.right;
        bool Fly(float speed)
        {
            Vector3 p = cam.transform.position + fwd * 0.8f + right * 0.06f, v = -fwd * speed;
            const float dt = 1f / 60f;
            for (int i = 0; i < 120; i++)
            {
                p += v * dt;
                if (visor.HitByCandy(p, v, dt)) return true;
                Sim.Step();
            }
            return false;
        }
        T.Check(!Fly(1.5f) && visor.CountOf(VisorItemKind.Candy) == 0, "a candy lobbed at 1.5 m/s leaves nothing");
        T.Check(Fly(3f), "a candy at 3 m/s reaches the visor");
        T.Check(visor.CountOf(VisorItemKind.Candy) == 1, $"one Candy item ({visor.CountOf(VisorItemKind.Candy)})");
        Sim.Run(0.3f);
        T.Check(visor.CountOf(VisorItemKind.Candy) == 0, "it bounces off within 0.3 s");
    }

    [Test]
    static void V14_ACottonTuftDriftingIntoTheCamera_Clings_StillThereAt1point4s_GoneBy4point1s()
    {
        Visor visor = Quiet();
        Camera cam = Room.Cam;
        StuffingPool pool = StuffingPool.Instance;
        pool.Sim.Emit(StuffingKind.Cotton, cam.transform.position + Vector3.up * 0.3f + cam.transform.forward * 0.03f, Vector3.zero, 1, 0f);
        float waited = 0f;
        while (visor.CountOf(VisorItemKind.Stuffing) == 0 && waited < 2f) { Sim.Step(); waited += Time.deltaTime; }
        T.Check(visor.CountOf(VisorItemKind.Stuffing) == 1, $"the tuft lands on the visor (after {waited:F2} s)");
        T.Check(pool.Sim.Alive == 0, "and is gone from the air");
        Sim.Run(1.4f);
        T.Check(visor.CountOf(VisorItemKind.Stuffing) == 1, "it still clings at 1.4 s");
        Sim.Run(2.7f);
        T.Check(visor.CountOf(VisorItemKind.Stuffing) == 0, "and has drifted off by 4.1 s");
    }
}
