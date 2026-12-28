using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The kit's own content: generated sounds and particle effects, and how Setup hands them out. The real .wav and .png
/// files in Assets/_Project are loaded into the stand-in project, so these tests use exactly what ships.
/// </summary>
static class K_Content
{
    static readonly string[] Presets =
    {
        DefaultContent.Glass, DefaultContent.Ceramic, DefaultContent.PorcelainHeavy, DefaultContent.WoodLight,
        DefaultContent.WoodHeavy, DefaultContent.Electronics, DefaultContent.Terracotta, DefaultContent.LaminatedGlass, "Metal",
        "Stone", "Food", "Plastic", "Cardboard", "Polycarbonate", "PapierMache", DefaultContent.TemperedGlass, DefaultContent.SheetMetal,
    };

    static readonly string[] NewEffects =
        { "FX_StoneDust", "FX_StoneChips", "FX_JuiceBurst", "FX_JuiceSpray", "FX_CakeCrumbs", "FX_PaperShreds", "FX_WaterSplash", "FX_Powder" };

    static void NewProject()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
    }

    static bool AllFrom(SoundSet set, string baseName)
        => set != null && set.HasClips && set.clips.All(c => c != null && c.name.StartsWith(baseName + "_")
            && AssetDatabase.GetAssetPath(c).StartsWith(AudioContent.Folder + "/"));

    static int ContentVersionOf(Object asset)
        => (int)asset.GetType().GetField("contentVersion", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(asset);

    static void SetContentVersion(Object asset, int version)
        => asset.GetType().GetField("contentVersion", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(asset, version);

    static IEnumerable<ParticleSystem> Layers(ParticleSystem effect) => effect.GetComponentsInChildren<ParticleSystem>(true);

    static string Played(string prefix) => FakeMedia.Sounds.Select(s => s.clip.name).FirstOrDefault(n => n.StartsWith(prefix));

    [Test]
    static void K01_Setup_GivesEveryMaterialItsSounds_Effects_AndFlashColour()
    {
        NewProject();
        int clips = 0;
        foreach (string name in Presets)
        {
            BreakableMaterialProfile p = DefaultContent.Profile(name);
            T.Check(p.breakSounds.HasClips && p.hitSounds.HasClips && p.debrisSounds.HasClips, $"{name}: break, hit and debris sounds");
            T.Check(p.breakSounds.clips.Concat(p.hitSounds.clips).Concat(p.debrisSounds.clips).All(c => c != null), $"{name}: no missing clips");
            clips += p.breakSounds.clips.Length + p.hitSounds.clips.Length + p.debrisSounds.clips.Length;
            T.Check(p.breakEffect != null && p.hitEffect != null, $"{name}: a break effect and a hit effect");
            T.Check((p.smallDebrisEffect != null) == (p.breakMode == BreakMode.Shatter && p.smallFragmentFraction > 0f),
                $"{name}: crumbs for the tiniest pieces, only if it shatters into crumbs (steel doesn't)");
            T.Check(p.impactFlashColor.a > 0.99f, $"{name}: its own flash colour");
            T.Check((p.cutEffect != null) == !float.IsPositiveInfinity(p.cutResistance),
                $"{name}: a cut effect exactly when a blade can cut it (cut resistance {p.cutResistance})");
            T.Check(ContentVersionOf(p) == DefaultContent.ContentVersion, $"{name}: marked as done, so it's never refilled over your edits");
        }

        BreakableMaterialProfile glass = DefaultContent.Profile(DefaultContent.Glass);
        T.Check(AllFrom(glass.breakSounds, "Glass_Break") && glass.breakSounds.clips.Length == 4, "glass smashes with the four Glass_Break takes");
        T.Check(AllFrom(glass.debrisSounds, "Glass_Debris") && glass.debrisSounds.volume < glass.breakSounds.volume, "glass tinkles, quieter than the smash");
        T.Check(glass.breakEffect.name == FxContent.GlassShatter && glass.hitEffect.name == FxContent.GlassTick, "glints for glass");
        BreakableMaterialProfile porcelain = DefaultContent.Profile(DefaultContent.PorcelainHeavy);
        T.Check(AllFrom(porcelain.breakSounds, "Porcelain_Break") && AllFrom(porcelain.hitSounds, "Porcelain_Hit"), "the toilet has its own heavy sounds");
        BreakableMaterialProfile heavy = DefaultContent.Profile(DefaultContent.WoodHeavy), light = DefaultContent.Profile(DefaultContent.WoodLight);
        T.Check(heavy.hitSounds.pitchRange.y < light.hitSounds.pitchRange.x, "a chair knocks lower than a pine crate (same clips, lower pitch)");
        BreakableMaterialProfile laminated = DefaultContent.Profile(DefaultContent.LaminatedGlass);
        T.Check(AllFrom(laminated.breakSounds, "Laminated_Crack") && laminated.breakEffect.name == FxContent.GlassCrack, "the windshield crunches and cracks");
        BreakableMaterialProfile metal = DefaultContent.Profile("Metal");
        T.Check(AllFrom(metal.breakSounds, "Metal_Clang") && AllFrom(metal.hitSounds, "Metal_Clang") && metal.hitEffect.name == FxContent.Sparks,
            "a metal bin clangs like the steel wall, and sparks");
        T.Check(metal.breakSounds.pitchRange.y < metal.hitSounds.pitchRange.x, "its lid flying off rings lower than a hit");

        // §6.2's new materials and §6.3's cut effects.
        BreakableMaterialProfile stone = DefaultContent.Profile("Stone"), food = DefaultContent.Profile("Food"),
            plastic = DefaultContent.Profile("Plastic"), cardboard = DefaultContent.Profile("Cardboard"), poly = DefaultContent.Profile("Polycarbonate");
        T.Check(stone.breakEffect.name == "FX_StoneChips" && stone.hitEffect.name == "FX_StoneDust" && float.IsPositiveInfinity(stone.cutResistance),
            "stone breaks into chips and dust, and no blade cuts it");
        T.Check(Mathf.Abs(stone.crackShare - 0.3f) < 1e-4f, "stone passes 0.3 of a broken bond's load on (§6.2)");
        T.Check(food.breakEffect.name == "FX_JuiceBurst" && food.cutEffect.name == "FX_JuiceSpray" && food.cutResistance <= 6000f,
            "food bursts with juice, and a blade sprays it");
        T.Check(cardboard.breakEffect.name == "FX_PaperShreds" && cardboard.cutEffect.name == "FX_PaperShreds", "cardboard shreds");
        T.Check(plastic.cutEffect.name == FxContent.PlasticCrumbs && light.cutEffect.name == FxContent.WoodCrumbs
            && heavy.cutEffect.name == FxContent.WoodCrumbs, "plastic shavings and wood chips where a blade cuts");
        T.Check(poly.breakMode == BreakMode.CrackOnly && Mathf.Abs(poly.loadFalloff - 0.05f) < 1e-5f && Mathf.Abs(poly.crackShare - 0.2f) < 1e-5f,
            "the cooler bottle's polycarbonate cracks and never shatters (λ 0.05, crack share 0.2)");
        T.Check(poly.breakEffect.name == "FX_WaterSplash", "and a crack splashes water");
        T.Check(DefaultContent.ContentVersion == 2, "a new round of content (4.0)");

        FeelProfile feel = DefaultContent.EnsureFeelProfile();
        T.Check(AllFrom(feel.punchSounds, "Punch"), "the feel profile has the punch thump");
        T.Check(feel.sparkEffect != null && feel.sparkEffect.name == FxContent.Sparks, "and the metal sparks");
        T.Note($"{Presets.Length} materials, {clips} clips in their sound sets, {FxContent.EffectNames.Count()} effects");
    }

    [Test]
    static void K08_AnOlderProject_GetsTheCalibratedGlue()
    {
        // Task 7.2 recalibrated the glue against the §6.13 cases (X03–X11): a project set up before that gets the new values.
        NewProject();
        BreakableMaterialProfile glass = DefaultContent.Profile(DefaultContent.Glass);
        glass.glueVersion = 1;
        glass.bondStrength = 4300f;
        BreakableMaterialProfile oak = DefaultContent.Profile(DefaultContent.WoodHeavy);
        oak.glueVersion = 1;
        oak.betweenChunkFactor = 0.6f;
        RageRoomSetup.SetupProject(false);
        T.Check(oak.betweenChunkFactor == 0.3f, $"a chair's joints get the calibrated 0.3 of the wood's strength ({oak.betweenChunkFactor})");
        T.Check(DefaultContent.GlueVersion >= 2, "the calibration raised the glue version");
        T.Check(glass.glueVersion == DefaultContent.GlueVersion && glass.bondStrength == 7800f,
            $"a glass preset from before it gets the calibrated 7,800 N·s/m² ({glass.bondStrength})");
    }

    [Test]
    static void K02_Setup_NeverReplacesYourChoices_ButFillsWhatAnUpgradeLeftEmpty()
    {
        NewProject();
        BreakableMaterialProfile glass = DefaultContent.Profile(DefaultContent.Glass);
        FeelProfile feel = DefaultContent.EnsureFeelProfile();
        AudioClip mine = FakeMedia.Clip("MyBottleSmash", 1f);
        ParticleSystem myEffect = FxContent.Effect(FxContent.Sparks);
        glass.breakSounds = new SoundSet { clips = new[] { mine } };
        glass.hitEffect = myEffect;
        glass.impactFlashColor = new Color(1f, 0f, 1f, 1f);
        glass.debrisSounds = new SoundSet();   // silenced on purpose
        glass.smallDebrisEffect = null;        // switched off on purpose
        feel.punchSounds = new SoundSet();
        feel.sparkEffect = null;

        RageRoomSetup.SetupProject(false);
        T.Check(glass.breakSounds.clips.Length == 1 && glass.breakSounds.clips[0] == mine, "your own smash sound stays");
        T.Check(glass.hitEffect == myEffect, "your own hit effect stays");
        T.Check(glass.impactFlashColor == new Color(1f, 0f, 1f, 1f), "your own flash colour stays");
        T.Check(!glass.debrisSounds.HasClips && glass.smallDebrisEffect == null, "a slot you emptied on purpose stays empty");
        T.Check(!feel.punchSounds.HasClips && feel.sparkEffect == null, "the same for the feel profile");

        // A project from before this content existed: presets made by an older kit, some slots set by hand.
        NewProject();
        glass = DefaultContent.Profile(DefaultContent.Glass);
        SetContentVersion(glass, 0);
        glass.hitSounds = new SoundSet { clips = new[] { mine } };
        glass.breakSounds = new SoundSet();
        glass.breakEffect = null;
        glass.impactFlashColor = new Color(1f, 1f, 1f, 0f);
        RageRoomSetup.SetupProject(false);
        T.Check(glass.hitSounds.clips.Single() == mine, "upgrading keeps the sound you had chosen");
        T.Check(AllFrom(glass.breakSounds, "Glass_Break") && glass.breakEffect != null && glass.impactFlashColor.a > 0.99f,
            "and fills the slots that were empty");
        T.Check(ContentVersionOf(glass) == DefaultContent.ContentVersion, "once");

        // A 3.2 project's presets (content round 1) get 4.0's cut effects, and keep everything else.
        NewProject();
        BreakableMaterialProfile pine = DefaultContent.Profile(DefaultContent.WoodLight);
        SetContentVersion(pine, 1);
        pine.cutEffect = null;
        pine.hitEffect = myEffect = FxContent.Effect(FxContent.Sparks);
        RageRoomSetup.SetupProject(false);
        T.Check(pine.cutEffect != null && pine.cutEffect.name == FxContent.WoodCrumbs && pine.hitEffect == myEffect,
            "upgrading a 3.2 project adds the wood chips for cuts and keeps your hit effect");
    }

    [Test]
    static void K03_Setup_WithoutTheSoundFiles_TriesAgainOnceTheyArrive()
    {
        Sim.Reset();
        FakeProject.Reset();
        var audio = FakeProject.Assets.Where(a => a.Key.StartsWith(AudioContent.Folder + "/")).ToList();
        T.Check(audio.Count == 71, $"the kit ships 71 generated sounds ({audio.Count})"); // 4.3: + 9 water (splash, plop, step x 3); then the 2 swing loops
        foreach (var entry in audio) FakeProject.Assets.Remove(entry.Key);

        RageRoomSetup.SetupProject(false);
        BreakableMaterialProfile glass = DefaultContent.Profile(DefaultContent.Glass);
        T.Check(!glass.breakSounds.HasClips && glass.breakEffect != null, "without the sound files: effects, but no sounds yet");
        T.Check(Sim.Warnings.Any(w => w.Contains("Glass_Break_01.wav")), "and a warning saying which sounds are missing and how to get them");
        T.Check(ContentVersionOf(glass) == 0, "the preset isn't marked as done");

        foreach (var entry in audio) FakeProject.Assets[entry.Key] = entry.Value;
        RageRoomSetup.SetupProject(false);
        T.Check(AllFrom(glass.breakSounds, "Glass_Break") && AllFrom(DefaultContent.EnsureFeelProfile().punchSounds, "Punch"),
            "copy the sounds in, run Setup again, and they're used");
    }

    [Test]
    static void K04_Effects_AreLightOneShotBursts_ThatThePoolCanReuse()
    {
        NewProject();
        foreach (string name in NewEffects)
            T.Check(FxContent.EffectNames.Contains(name), $"{name} is one of the kit's pooled effects");
        int largest = 0;
        string largestName = "";
        foreach (string name in FxContent.EffectNames)
        {
            ParticleSystem effect = FxContent.Effect(name);
            T.Check(effect != null && AssetDatabase.GetAssetPath(effect) == $"{FxContent.Folder}/{name}.prefab", $"{name} is a prefab");
            float longest = 0f;
            int total = 0;
            foreach (ParticleSystem layer in Layers(effect))
            {
                ParticleSystem.MainModule main = layer.main;
                ParticleSystem.EmissionModule emission = layer.emission;
                bool stream = name == FxContent.Powder; // the extinguisher's: its own copy runs for as long as you spray
                T.Check(main.loop == stream && !main.playOnAwake, $"{name}/{layer.name}: plays {(stream ? "until it is stopped" : "once")}, only when asked");
                T.Check(stream ? emission.rateOverTime.constant > 0f && emission.burstCount == 0 : emission.rateOverTime.constant == 0f && emission.burstCount == 1,
                    $"{name}/{layer.name}: {(stream ? "an even stream" : "a single burst")}");
                int count = stream ? Mathf.CeilToInt(emission.rateOverTime.constant * main.startLifetime.constantMax) : emission.GetBurst(0).maxCount;
                T.Check(main.maxParticles >= count, $"{name}/{layer.name}: room for its whole burst");
                T.Check(!layer.collision.enabled, $"{name}/{layer.name}: no particle collisions (expensive on phones)");
                T.Check(main.simulationSpace == ParticleSystemSimulationSpace.World, $"{name}/{layer.name}: particles stay where they were thrown");
                var renderer = layer.GetComponent<ParticleSystemRenderer>();
                T.Check(renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.GetTexture("_BaseMap") != null,
                    $"{name}/{layer.name}: drawn with a textured material");
                T.Check(renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off, $"{name}/{layer.name}: casts no shadows");
                longest = Mathf.Max(longest, main.startLifetime.constantMax);
                total += count;
            }
            T.Check(effect.main.duration >= longest, $"{name}: lasts until its last particle is gone, so the pool never cuts it short");
            T.Check(total <= 40, $"{name}: {total} particles at most (budget 40)");
            if (total > largest) { largest = total; largestName = name; }
        }
        T.Check(FxContent.Effect(FxContent.Sparks).main.useUnscaledTime, "sparks keep flying through the hit-stop freeze");
        T.Check(!FxContent.Effect(FxContent.GlassShatter).main.useUnscaledTime, "shards freeze with the hit, like the pieces");
        T.Note($"{FxContent.EffectNames.Count()} effects; the biggest is {largestName} with {largest} particles");
    }

    [Test]
    static void K05_EffectMaterials_AreSetUpLikeTheInspectorWould()
    {
        NewProject();
        var materials = FxContent.EffectNames.SelectMany(n => Layers(FxContent.Effect(n)))
            .Select(l => l.GetComponent<ParticleSystemRenderer>().sharedMaterial).Distinct().ToList();
        materials.Add(FxContent.TrailMaterial());
        foreach (Material m in materials)
        {
            T.Check(FakeProject.KeywordSetups.Contains(m) && m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && m.renderQueue == 3000,
                $"{m.name}: transparent, with URP's keywords and blend states");
            bool additive = m.GetFloat("_Blend") == 2f;
            bool powder = m.name == "FX_Powder"; // its own pale grey in sun and in the dark
            T.Check((additive || powder) == (m.shader.name == "Universal Render Pipeline/Particles/Unlit"),
                $"{m.name}: {(additive ? "glows (unlit, additive)" : powder ? "unlit, alpha-blended" : "lit by the room (Simple Lit, alpha-blended)")}");
        }
        T.Check(materials.Count == 7, $"seven materials shared by every effect ({materials.Count})");
        T.Check(FxContent.TrailMaterial().GetTexture("_BaseMap").name == "FX_Trail", "the swing trail has its streaky texture");

        foreach (string texture in new[] { "FX_SoftDot", "FX_Glint", "FX_Smoke", "FX_Chip", "FX_Trail" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{FxContent.TextureFolder}/{texture}.png");
            T.Check(importer.alphaIsTransparency && importer.wrapMode == TextureWrapMode.Clamp, $"{texture}: imported for particles (alpha is transparency, clamped)");
        }
        int setups = FakeProject.KeywordSetups.Count;
        RageRoomSetup.SetupProject(false);
        T.Check(FakeProject.KeywordSetups.Count == setups, "running Setup again rebuilds nothing");
    }

    [Test]
    static void K06_TestRoom_EveryToolAndSurfaceSoundsLikeWhatItIs()
    {
        Room.Build(play: false);
        // Wood knocks, steel and iron ring (the bat is the one wooden weapon); each whooshes.
        MeleeWeapon[] tools = Sim.FindAll<SwingController>().Single().loadout;
        foreach (MeleeWeapon tool in tools)
        {
            string impact = tool == Room.Hand("baseball_bat") ? "Wood_Hit" : "Metal_ToolHit";
            T.Check(AllFrom(tool.impactSounds, impact), $"{tool.name} sounds like {impact}");
            T.Check(AllFrom(tool.swingSounds, "Whoosh"), $"{tool.name} whooshes");
        }
        MeleeWeapon whip = Room.Hand("chef_knife"), sledge = Room.Hand("sledgehammer_01");
        T.Check(sledge.swingSounds.pitchRange.y < 0.9f && whip.swingSounds.pitchRange.x > 1.1f, "the sledgehammer's whoosh is deep, the knife's a whip");

        ImpactSurface Surface(string name) => Sim.Find(name).GetComponent<ImpactSurface>();
        T.Check(AllFrom(Surface("Steel Throwing Wall").impactSounds, "Metal_Clang"), "the steel wall clangs");
        T.Check(AllFrom(Surface("Floor (concrete)").impactSounds, "Floor_Thud") && AllFrom(Surface("Gym Mat (rubber)").impactSounds, "Floor_Thud"), "the floor and the mat thud");
        T.Check(AllFrom(Surface("Plywood Wall South").impactSounds, "Wood_Hit"), "plywood knocks");
        T.Check(AllFrom(Surface("Rack: Crowbar").impactSounds, "Metal_ToolHit"), "rack hooks ring");

        ImpactFlash flash = Sim.FindAll<ImpactFlash>().Single();
        T.Check(flash.sparkMaterial == FxContent.GlintMaterial(), "the impact flash has its white hit star");
        FeelProfile feel = Sim.FindAll<ImpactFeel>().Single().profile;
        T.Check(AllFrom(feel.punchSounds, "Punch") && feel.sparkEffect != null, "heavy hits get the punch thump, metal on metal the sparks");
    }

    [Test]
    static void K07_RealSwings_PlayTheRightSoundsAndEffects()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        Room.StandAndAim(Room.CenterOf(bottle), 1.2f);
        FakeMedia.Sounds.Clear();
        FakeMedia.EffectsPlayed.Clear();
        Room.SwingOnce(1f);
        T.Check(bottle.IsBroken, "a full swing shatters the wine bottle");
        T.Check(Played("baseball_bat_air_body") != null && Played("baseball_bat_air_bright") != null, "the swing whooshes (the two loops that follow the tip)");
        T.Check(Played("glass_break_") != null, "the bottle smashes with a recorded glass break");
        T.Check(FakeMedia.EffectsPlayed.Any(e => e.name.StartsWith(FxContent.GlassShatter)), "and bursts into glints and shards");
        // The stand-in has no physics solver: land one shard on the mats by hand, as the debris tests do.
        Fragment shard = Sim.FindAll<Fragment>().First(f => f.gameObject.activeInHierarchy);
        Collider floor = Sim.Find("Floor (concrete)").GetComponent<Collider>();
        Sim.Run(0.3f);
        FakePhysics.SendCollisionEnter(shard.PieceCollider, floor, shard.transform.position, Vector3.up, Vector3.down * 3f, Vector3.up * 0.2f);
        T.Check(Played("glass_debris_") != null, "then the shards tinkle as they land (the recording)");

        Room.Equip("crowbar_01"); // not on a number key: reached with the wheel
        Room.StandAndAim(new Vector3(1.2f, 1.4f, 4.9f), 0.8f, Vector3.back);
        FakeMedia.Sounds.Clear();
        FakeMedia.EffectsPlayed.Clear();
        Room.SwingOnce(1f);
        T.Check(Played("metal_hit_") != null && Played("Metal_Clang_") != null, "a crowbar on the steel wall: the bar rings and the wall clangs");
        T.Check(FakeMedia.EffectsPlayed.Any(e => e.name.StartsWith(FxContent.Sparks)), "and throws sparks");
        T.Note($"crowbar on steel: {string.Join(", ", FakeMedia.Sounds.Select(s => s.clip.name).Distinct())}");
    }

    /// <summary>Part 2's new items (Task 3.2): modelled in soft_items.py, or Poly Haven models from catalogue.py.</summary>
    internal static readonly string[] SoftModelled =
    {
        "curtain_rod", "window_frame", "clothesline_post", "clothes_peg", "ceiling_hook", "chain_link", "mattress",
        "punching_bag", "light_bulb", "pinata", "candy_wrapped", "candy_toffee", "candy_lollipop", "candy_foil", "bedside_lamp",
    };
    internal static readonly string[] SoftPolyHaven =
        { "GothicBed_01", "ClassicNightstand_01", "sofa_02", "alarm_clock_01", "Ottoman_01", "Lantern_01", "Chandelier_02" };

    [Test]
    static void K09_EveryPart2Item_HasAManifest_AndACreditLine_PolyHavenOnesCC0()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
        var credits = AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        T.Check(credits != null, "Setup makes the Credits list");
        if (credits == null) return;
        foreach (string id in SoftModelled)
        {
            T.Check(ItemBuilder.TryLoad($"Assets/Models/Modelled/{id}/{id}.model.json", out ModelManifest m, out string error), $"{id}: a manifest ({error})");
            T.Check(m == null || m.source == "modelled:" + id, $"{id}: says it was modelled for the kit");
            T.Check(credits.entries.Any(e => e.what == Pretty(id)), $"{id}: credited");
        }
        foreach (string id in SoftPolyHaven)
        {
            T.Check(ItemBuilder.TryLoad($"Assets/Models/PolyHaven/{id}/{id}.model.json", out ModelManifest m, out string error), $"{id}: a manifest ({error})");
            T.Check(m == null || (m.licence == "CC0" && m.source == "polyhaven:" + id), $"{id}: CC0, from Poly Haven");
            T.Check(credits.entries.Any(e => e.source.EndsWith("/" + id) && e.licence == "CC0"), $"{id}: credited as CC0");
        }
    }

    static string Pretty(string id) => RageRoomSetup.Pretty(id);
}
