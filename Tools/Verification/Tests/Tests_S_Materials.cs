using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Hits, breaks and falls sound of the weapon, the material, the force and the floor (sound plan, phase 3).</summary>
static class S_Materials
{
    static List<string> Heard() => FakeMedia.Sounds.Select(s => s.clip.name).ToList();
    static string Played => string.Join(", ", Heard());
    static bool Any(string start) => FakeMedia.Sounds.Any(s => s.clip.name.StartsWith(start));
    static int Count(string start) => FakeMedia.Sounds.Count(s => s.clip.name.StartsWith(start));
    internal static Vector3 Near => Room.Cam.transform.position + Vector3.forward * 1.5f;
    static readonly RealMaterial[] All = (RealMaterial[])Enum.GetValues(typeof(RealMaterial));
    static string Family(RealMaterial m) => MaterialSounds.FamilyOf(m).ToString().ToLowerInvariant();
    internal static Collider Concrete => Sim.Find("Floor (concrete)").GetComponent<Collider>();

    static Collider Block(string name, Vector3 at)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.position = at;
        return go.GetComponent<Collider>();
    }

    /// <summary>A piece comes down on something at this speed (m/s), as the physics reports it.</summary>
    internal static void Falls(PieceGroup piece, Collider on, float speed, float share = 1f)
        => FakePhysics.SendCollisionEnter(piece.Pieces[0].PieceCollider, on, Near, Vector3.up, Vector3.up * speed, Vector3.up * (piece.Body.mass * speed * share));

    internal static PieceGroup[] Promised() => Sim.FindAll<PieceGroup>().Where(g => g.landingPromised).ToArray();

    static void BreakUp(Breakable thing, float impulse = 60f)
        => thing.Break(new ImpactInfo { point = Room.CenterOf(thing), normal = Vector3.up, impulse = Vector3.down * 2f, damageImpulse = impulse, source = ImpactSource.Tool });

    [Test]
    static void S41_EveryMaterialHasAFamily_AndSetupFillsItsHitAndItsLanding()
    {
        Room.Build(play: false);
        MaterialSoundBank bank = Resources.Load<MaterialSoundBank>(MaterialSounds.ResourceName);
        T.Check(bank != null && MaterialSounds.Bank == bank, "Setup made the bank, and the game finds it");
        T.Check(All.Length == 33, $"33 materials ({All.Length}): a new one needs a line in MaterialSounds.FamilyOf");
        foreach (RealMaterial m in All)
        {
            FamilySounds s = MaterialSounds.Of(m);
            T.Check(s != null, $"{m} has sounds");
            foreach (SoundSet set in new[] { s.hit.light, s.hit.medium, s.hit.heavy })
                T.Check(set.clips.Length >= 3 && set.clips.All(c => c.name.StartsWith(Family(m) + "_hit_")), $"{m}: three takes or more of {Family(m)} at each strength");
            T.Check(s.landing.clips.Length >= 3 && s.landing.clips.All(c => c.name.StartsWith(Family(m) + "_debris_")), $"{m}: small pieces land");
        }
        SoundFamily[] unused = ((SoundFamily[])Enum.GetValues(typeof(SoundFamily))).Except(All.Select(MaterialSounds.FamilyOf)).ToArray();
        T.Check(unused.Length == 0, "no family without a material");
        AudioClip[] clips = bank.families.SelectMany(f => new[] { f.hit.light, f.hit.medium, f.hit.heavy, f.landing }).SelectMany(s => s.clips).ToArray();
        T.Check(clips.Distinct().Count() == clips.Length, "no two families share a recording");

        var mine = FakeMedia.Clip("mine", 1f);
        bank.Of(SoundFamily.Wood).landing = new SoundSet { clips = new[] { mine } };
        AudioContent.EnsureMaterialSounds(out bool changed);
        T.Check(!changed && bank.Of(SoundFamily.Wood).landing.clips.Single() == mine, "a second Setup changes nothing: your own sound stays");
    }

    [Test]
    static void S42_AHitIsTheWeaponAndTheMaterialAndTheForce_ForAll33()
    {
        Room.Build();
        MeleeWeapon pan = Room.Hand("frying_pan"), bat = Room.Hand("baseball_bat");
        foreach (RealMaterial m in All)
        {
            Collider block = Block("Block of " + m, Near + Vector3.right * 30f);
            block.gameObject.AddComponent<ImpactSurface>().material = m;
            foreach ((MeleeWeapon weapon, float force, string strength) in new[] { (pan, 0.5f, "light"), (pan, 40f, "heavy"), (bat, 40f, "heavy") })
            {
                Sim.Run(1.2f);
                FakeMedia.Sounds.Clear();
                weapon.PlayHitSounds(null, block, Near, Vector3.up, force, 0f);
                string own = weapon == pan ? "frying_pan_hit_" : "baseball_bat_hit_";
                T.Check(Count(own) == 1 && Count($"{Family(m)}_hit_{strength}") == 1 && Heard().Count == 2, $"{own} on {m} with {force} N·s ({Played})");
            }
            UnityEngine.Object.DestroyImmediate(block.gameObject);
        }
    }

    [Test]
    static void S43_AThingSoundsLikeWhatItIsMadeOf_WhereItIsStruck_AsLoudAsItsPreset()
    {
        Room.Build();
        // a melon on the Food preset, whose own recordings are plain soft ones
        var food = DefaultContent.Profile("Food");
        FamilySounds melon = MaterialSounds.Instead(food, RealMaterial.Watermelon);
        T.Check(melon != null && melon.family == SoundFamily.Wet && melon.breaks.HasClips, "a melon is wet");
        T.Check(MaterialSounds.Instead(food, RealMaterial.Cake) == null, "a cake keeps the preset's soft sounds");
        FakeMedia.Sounds.Clear();
        food.PlayBreak(BreakKind.Shatter, Near, 20f, melon.breaks);
        T.Check(Any("wet_break_light") && Any("wet_break_heavy") && !Any("soft_"), $"and breaks wet ({Played})");
        float loud = food.hitLayers.heavyAt;
        T.Check(Mathf.Abs(MaterialSounds.Scaled(loud, food, melon.hit) - melon.hit.heavyAt) < 1e-3f, "at full volume for the same blow as the preset");

        // your own recordings on a preset are never replaced
        var glass = DefaultContent.Profile("Glass");
        LayeredSound kept = glass.hitLayers;
        glass.hitLayers = new LayeredSound { light = new SoundSet { clips = new[] { FakeMedia.Clip("mine", 1f) } } };
        T.Check(MaterialSounds.Instead(glass, RealMaterial.Steel) == null, "your own sound stays");
        glass.hitLayers = kept;

        // a television: glass in front, a case full of parts behind
        Breakable set = Room.Get("Monitor");
        BreakGraph graph = set.graph;
        T.Check(graph != null && graph.pieces.Length > 1, "(the monitor has pieces)");
        for (int i = 0; i < graph.pieces.Length; i++) { graph.pieces[i].hasMaterial = i == 0; graph.pieces[i].material = i == 0 ? RealMaterial.Glass : graph.material; }
        graph.Invalidate();
        FamilySounds screen = set.SoundsAt(set.transform.TransformPoint(graph.pieces[0].centroid));
        T.Check(screen != null && screen.family == SoundFamily.Glass, "the screen rings like glass");
        int far = Enumerable.Range(1, graph.pieces.Length - 1).OrderByDescending(i => (graph.pieces[i].centroid - graph.pieces[0].centroid).sqrMagnitude).First();
        T.Check(set.SoundsAt(set.transform.TransformPoint(graph.pieces[far].centroid)) == null, "the case keeps its own sound");
        T.Check(MaterialSounds.Instead(set.profile, RealMaterial.ABS) != null && MaterialSounds.IsAssembled(set.profile), "a loose plastic part of it is plastic");
    }

    [Test]
    static void S44_FiveBreaksAtOnce_WithEveryVoiceBusy_AllFifteenBigPiecesAreHeard()
    {
        Room.Build();
        ImpactAudio audio = Sim.FindAll<ImpactAudio>().Single();
        BigPieces.ResetCounts();
        string[] names = Sim.FindAll<Breakable>().Where(b => b.graph != null && b.graph.pieces.Length > 4).Select(b => b.name).Distinct().ToArray();
        var broken = new List<Breakable>();
        foreach (string name in names)
        {
            if (broken.Count == 5) break;
            Breakable b = Room.Get(name);
            int before = Promised().Length;
            BreakUp(b);
            Sim.Run(0.1f); // a break has a budget of new bodies a frame
            int more = Promised().Length - before;
            PieceGroup[] own = Sim.FindAll<PieceGroup>().Where(g => g.Owner == b).ToArray();
            if (own.Length < 3) continue; // came apart in fewer parts: nothing to choose from
            T.Check(more == 3, $"{name}: 3 of its {own.Length} parts are promised a sound ({more})");
            float least = own.Where(g => g.landingPromised).Min(g => g.Body.mass), most = own.Where(g => !g.landingPromised).Select(g => g.Body.mass).DefaultIfEmpty(0f).Max();
            T.Check(least >= most, $"{name}: the heaviest ones ({least:F3} kg or more, the rest up to {most:F3})");
            broken.Add(b);
        }
        T.Check(broken.Count == 5, $"five things broke ({broken.Count})");
        PieceGroup[] big = Promised();
        T.Check(big.Length == 15, $"15 big pieces ({big.Length})");

        // every voice busy with something loud and long
        var noise = new SoundSet { clips = new[] { FakeMedia.Clip("noise", 5f) } };
        for (int i = 0; i < 40; i++) ImpactAudio.Play(noise, Near, 1f);
        for (int i = 0; i < 40; i++) ImpactAudio.PlayLanding(noise, Near, 1f, 1f, null, false); // and the clink limit is spent
        T.Check(audio.ActiveVoices >= 15, $"every ordinary voice is taken ({audio.ActiveVoices})");
        FakeMedia.Sounds.Clear();
        int heard = BigPieces.Heard;
        foreach (PieceGroup g in big)
        {
            int before = FakeMedia.Sounds.Count;
            Falls(g, Concrete, 2.5f);
            T.Check(FakeMedia.Sounds.Count > before, $"a piece of {g.Owner?.name} ({g.Body.mass:F3} kg) is heard");
        }
        T.Check(BigPieces.Heard - heard == 15 && Promised().Length == 0, $"15 of 15 ({BigPieces.Heard - heard})");
        T.Check(FakeMedia.Sounds.All(s => s.volume > 0.15f), "none of them a whisper");
        AudioSource[] took = Sim.FindAll<AudioSource>().Where(s => s.isPlaying && !s.loop && s.clip != null && s.clip.name != "noise").ToArray();
        T.Check(took.Length == 15, $"none took the voice of another ({took.Length} voices)");
        for (int i = 0; i < 20; i++) ImpactAudio.Play(noise, Near, 1f);
        T.Check(took.All(s => s.clip.name != "noise"), "and nothing takes theirs while they sound");
        T.Check(audio.ActiveVoices <= 20, $"never more than the 18 one-shot voices and the swing's 2 ({audio.ActiveVoices})");
    }

    [Test]
    static void S45_ANudgeDoesNotUseUpThePromise_AndAPieceSweptUpIsCountedAsNeverFallen()
    {
        Room.Build();
        BigPieces.ResetCounts();
        Breakable bottle = Room.Get("Wine Bottle");
        BreakUp(bottle);
        PieceGroup piece = Promised()[0];
        Falls(piece, Concrete, 0.2f);
        T.Check(piece.landingPromised && BigPieces.Heard == 0, "sliding against the shelf at 0.2 m/s is not the fall");
        Falls(piece, Concrete, 3f);
        T.Check(!piece.landingPromised && BigPieces.Heard == 1, "3 m/s is");
        int left = Promised().Length;
        int own = BigPieces.Promised - 1 - left; // what stayed on the bottle's own body may be one of the biggest too
        bottle.ResetToStart();
        T.Check(own >= 0 && own <= 1 && BigPieces.NeverFell == left + own && Promised().Length == 0, $"put back before they fell: {BigPieces.NeverFell} of {left}");
        T.Check(BigPieces.Promised == BigPieces.Heard + BigPieces.NeverFell, "every promise is accounted for");
    }

    [Test]
    static void S46_OneLandingIsOnePieceAndOneFloor_LouderWithSpeed_AndDifferentOnBoardsAndStone()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        BreakUp(bottle);
        PieceGroup piece = Promised().OrderByDescending(g => g.Body.mass).First();
        piece.landingPromised = false; // an ordinary landing
        Collider boards = Block("Boards", Near + Vector3.down), stone = Block("Stone", Near + Vector3.down * 3f);
        boards.gameObject.AddComponent<SoundSurface>().material = RealMaterial.Pine;
        stone.gameObject.AddComponent<SoundSurface>().material = RealMaterial.Sandstone;
        float[] volume = new float[2];
        string Land(Collider on, float speed, int slot = 0)
        {
            Sim.Run(1.5f);
            FakeMedia.Sounds.Clear();
            Falls(piece, on, speed);
            T.Check(Count("glass_") == 1 && Heard().Count <= 2, $"one sound of the glass and at most one of the floor ({Played})");
            volume[slot] = FakeMedia.Sounds.First(s => s.clip.name.StartsWith("glass_")).volume;
            return Heard().FirstOrDefault(n => !n.StartsWith("glass_")) ?? "";
        }
        float fast = 2f * Mathf.Max(1f, 0.5f / piece.Body.mass);
        T.Check(Land(boards, fast).StartsWith("wood_hit"), $"glass on boards ({Played})");
        T.Check(Land(stone, fast).StartsWith("stone_hit"), $"glass on stone ({Played})");
        Land(stone, 0.05f / piece.Body.mass, 0);
        Land(stone, 0.2f / piece.Body.mass, 1);
        T.Check(volume[1] > volume[0], $"faster is louder ({volume[0]:F2}, {volume[1]:F2})");
        T.Check(ImpactSurface.HardnessOf(boards) == 1f && ImpactSurface.HardnessOf(stone) == 1f, "sound only: what breaks on them stays as it was");

        // a whole glass dropped on each: the floor under it is heard too
        Breakable whole = Room.Get("Wine Bottle", 1);
        foreach ((Collider on, string floor) in new[] { (boards, "wood_hit"), (stone, "stone_hit") })
        {
            Sim.Run(1f);
            FakeMedia.Sounds.Clear();
            FakePhysics.Drop(whole.Body, on, 0.2f);
            T.Check(!whole.IsBroken && Any("glass_hit") && Any(floor), $"a bottle on {on.name} ({Played})");
        }

        // something thrown at a piece is a blow, not a landing
        Collider ball = Block("Ball", Near + Vector3.up * 5f);
        ball.gameObject.AddComponent<Rigidbody>().mass = 0.4f;
        Sim.Run(1f);
        FakeMedia.Sounds.Clear();
        FakePhysics.SendCollisionEnter(piece.Pieces[0].PieceCollider, ball, Near, Vector3.up, Vector3.up * 3f, Vector3.up * 0.3f);
        T.Check(!Any("glass_debris"), $"no clink ({Played})");
    }

    [Test]
    static void S47_SoundVibrationAndShake_StartInTheFrameOfTheHit()
    {
        Room.Build();
        foreach ((string weapon, string target) in new[] { ("frying_pan", "Wine Bottle"), ("sledgehammer_01", "Marble Bust"), ("baseball_bat", "Cardboard Box") })
        {
            Room.Equip(weapon);
            Breakable b = Room.Get(target);
            Room.StandAndAim(target == "Wine Bottle" ? Room.CenterOf(b) : Room.TopOf(b), 0.9f);
            Room.Hits.Clear();
            int felt = -1, struck = -1;
            float shake = 0f;
            Action<HitSignal> onFelt = s => { if (felt < 0) { felt = Time.frameCount; shake = s.strength; } };
            ImpactFeel.Felt += onFelt;
            FakeInput.Press(Mouse.current.leftButton);
            Sim.Run(1f);
            FakeInput.Release(Mouse.current.leftButton);
            for (int i = 0; i < 120 && struck < 0; i++)
            {
                FakeMedia.Sounds.Clear();
                Sim.Step();
                if (Room.Hits.Count > 0) struck = Time.frameCount;
            }
            ImpactFeel.Felt -= onFelt;
            T.Check(struck > 0, $"{weapon} lands on {target}");
            T.Check(felt == struck && shake > 0f, $"{target}: hit in frame {struck}, vibration and shake in {felt}");
            T.Check(FakeMedia.Sounds.Any(s => s.clip.name.StartsWith(weapon + "_hit_")), $"{target}: the weapon in that frame ({Played})");
            T.Check(FakeMedia.Sounds.Any(s => !s.clip.name.StartsWith(weapon) && (s.clip.name.Contains("_hit_") || s.clip.name.Contains("_break_"))), $"{target}: and the thing itself ({Played})");
            Sim.Run(1f);
        }
    }

    [Test]
    static void S48_ThingsBreakTheSame_WithSoundOnAndOff()
    {
        string With(float volume)
        {
            Room.Build();
            GameSettings.EffectsVolume = volume;
            var result = new List<string>();
            foreach (string name in new[] { "Wine Bottle", "Marble Bust", "Dinner Plate" })
            {
                Breakable b = Room.Get(name);
                UnityEngine.Random.InitState(7);
                bool broke = b.ApplyImpact(new ImpactInfo { point = Room.CenterOf(b), normal = Vector3.up, impulse = Vector3.down * 3f, damageImpulse = 30f, source = ImpactSource.Tool });
                PieceGroup[] parts = Sim.FindAll<PieceGroup>().Where(g => g.Owner == b).OrderBy(g => g.GroupId).ToArray();
                foreach (PieceGroup g in parts.Take(4)) Falls(g, Concrete, 2f);
                parts = Sim.FindAll<PieceGroup>().Where(g => g.Owner == b).OrderBy(g => g.GroupId).ToArray();
                result.Add($"{name} {broke} {parts.Length}: " + string.Join(" ", parts.Select(g => $"{g.Pieces.Count}/{g.Body.mass:F4}/{g.Body.linearVelocity}")));
            }
            return string.Join("\n", result);
        }
        string on = With(1f), off = With(0f);
        GameSettings.EffectsVolume = 1f;
        T.Check(on == off, $"with sound:\n{on}\nwithout:\n{off}");
    }

    [Test]
    static void S49_TheWoodenRoom_KnowsItsBoardsFromItsStones_WithoutBeingBuiltAgain()
    {
        Room.Build();
        var room = new GameObject("Wooden Room");
        Collider Part(string material, Vector3 at)
        {
            Collider c = Block("arch_" + material, at);
            c.transform.SetParent(room.transform, true);
            c.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = material };
            return c;
        }
        Collider floor = Part("old_wooden_floor_02.001", Vector3.zero), wall = Part("smoked_walnut_veneer.001", Vector3.right * 9f), hearth = Part("slate", Vector3.right * 12f),
                 vase = Part("cup", Vector3.right * 15f), odd = Part("gap", Vector3.right * 18f);
        vase.gameObject.AddComponent<Rigidbody>();
        var stones = new GameObject("Stone floor");
        stones.transform.SetParent(room.transform, false);
        List<StoneFloor.Patch> layout = StoneFloor.Layout(8f, 11f, 911);
        var corner = new Vector3(-4f, 0f, -10f);
        stones.AddComponent<MeshFilter>().sharedMesh = StoneFloor.Build(layout, corner, 8f, 11f);

        var box = new GameObject("Reflection probe").AddComponent<ReflectionProbe>(); // as big as the room
        box.transform.SetParent(room.transform, false);
        box.size = new Vector3(8.8f, 4.4f, 11.7f);

        RageRoom.WoodenRoom.WoodenRoomBuilder.GiveSounds();
        RageRoom.WoodenRoom.WoodenRoomBuilder.GiveSounds(); // again: brought up to date, not doubled
        T.Check(FakeProject.SavedScenes.Any(s => s.EndsWith("/WoodenRoom.unity")), "the scene is saved");
        T.Check(room.GetComponentsInChildren<AudioReverbZone>().Single().minDistance == 8f && room.GetComponentsInChildren<AmbienceSource>().Length == 1, "one reverb zone the size of the room, and one room tone");
        SoundSurface boards = floor.GetComponents<SoundSurface>().Single();
        T.Check(boards.patches.Length == layout.Count && layout.Count > 20, $"all {layout.Count} stone patches");
        Rect r = layout[0].rect;
        var on = new Vector3(corner.x + r.center.x, 0f, corner.z + r.center.y);
        Vector2 gap = Enumerable.Range(0, 800).Select(i => new Vector2(i % 80 * 0.1f + 0.05f, i / 80 * 1.1f + 0.05f)).First(p => !layout.Any(l => l.rect.Contains(p)));
        T.Check(boards.At(on) == RealMaterial.Sandstone && boards.At(new Vector3(corner.x + gap.x, 0f, corner.z + gap.y)) == RealMaterial.Pine, "stone on a patch, wood beside it");
        T.Check(wall.GetComponent<SoundSurface>().material == RealMaterial.Oak && hearth.GetComponent<SoundSurface>().material == RealMaterial.Sandstone, "wooden walls, a slate hearth");
        T.Check(vase.GetComponent<SoundSurface>() == null && odd.GetComponent<SoundSurface>() == null, "things that move and names that say nothing are left alone");
        T.Check(room.GetComponentsInChildren<ImpactSurface>().Length == 0, "sound only");
        T.Check(MaterialSounds.Touched(floor, on).light.clips[0].name.StartsWith("stone_hit") && MaterialSounds.Touched(wall, Vector3.zero).light.clips[0].name.StartsWith("wood_hit"), "and that is what they play");

        MeleeWeapon bat = Room.Hand("baseball_bat");
        FakeMedia.Sounds.Clear();
        bat.PlayHitSounds(null, wall, Near, Vector3.up, 40f, 0f);
        T.Check(Any("baseball_bat_hit") && Any("wood_hit"), $"a bat against the panelling ({Played})");
    }

    [Test]
    static void S50_LandingsMakeNoGarbage()
    {
        Room.Build();
        Breakable bottle = Room.Get("Wine Bottle");
        BreakUp(bottle);
        PieceGroup piece = Promised()[0];
        var l = new MaterialSounds.Landing { profile = bottle.profile, on = Concrete, point = Near, blow = 2f, size = 0.1f, mass = 1f, part = piece.transform };
        void Many(int n)
        {
            for (int i = 0; i < n; i++)
            {
                l.promised = i % 4 == 0;
                l.real = bottle.SoundsOf(0);
                MaterialSounds.Land(l);
            }
        }
        long Bytes(Action what)
        {
            what();
            FakeMedia.Sounds.Clear();
            FakeMedia.Sounds.Capacity = 4096;
            long before = GC.GetAllocatedBytesForCurrentThread();
            what();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        long landings = Bytes(() => Many(200)), sounds = Bytes(() => { for (int i = 0; i < 200; i++) ImpactAudio.PlayLanding(bottle.profile.DebrisSet, Near, 0.5f, 1f, piece.transform, true); });
        long asks = Bytes(() => { for (int i = 0; i < 200; i++) Breakable.Of(l.on); }); // the stand-in's GetComponent makes garbage, Unity's does not
        T.Note($"200 landings {landings} bytes, 200 plain sounds {sounds}, asking the stand-in engine once each {asks}");
        T.Check(sounds == 0 && landings <= asks, "nothing of ours");
    }
}
