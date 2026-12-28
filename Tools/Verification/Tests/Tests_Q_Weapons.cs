using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEngine.UI;

/// <summary>Weapons as data, with their physics taken from the model (spec §6.6).</summary>
static class Q_Weapons
{
    /// <summary>Spec §6.6's table: model id → real mass (kg).</summary>
    static readonly (string id, float kg)[] Table =
    {
        ("baseball_bat", 0.9f), ("iron_rod", 2.5f), ("crowbar_01", 1.5f), ("sledgehammer_01", 4.5f),
        ("ornate_medieval_mace", 1.8f), ("ornate_war_hammer", 2.0f),
        ("frying_pan", 1.1f), ("cross_pein_hammer", 0.7f), ("pipe_wrench", 1.8f),
        ("antique_katana_01", 1.1f), ("wooden_handle_saber", 0.9f), ("machete", 0.6f), ("wooden_axe", 1.6f), ("chef_knife", 0.2f),
        ("stone_a", 0.3f), ("stone_b", 0.45f), ("stone_c", 0.6f),
        ("baseball_01", 0.145f), ("football", 0.43f), ("bowling_ball", 6.4f), ("korean_fire_extinguisher_01", 4.5f),
    };

    static MassProperties MassOf(string id, out ModelManifest manifest)
    {
        T.Check(RealMeshes.Import(id), $"{id}: real meshes exported");
        ItemBuilder.TryLoad(RealMeshes.ManifestPath(id), out manifest, out _);
        GameObject item = X_Calibration.Spawn(id);
        return item.GetComponent<RealBody>().massProperties;
    }

    [Test]
    static void Q01_EveryWeaponsMassAndBalance_ComeFromItsModel_AndMatchTheRealThing()
    {
        X_Calibration.Begin();
        var off = new List<string>();
        foreach ((string id, float kg) in Table)
        {
            MassProperties p = MassOf(id, out _);
            if (Mathf.Abs(p.mass - kg) > 0.15f * kg) off.Add($"{id} {p.mass:F3} kg (real {kg})");
        }
        T.Check(off.Count == 0, "every weapon's mass is within 15% of the real thing; off: " + string.Join(", ", off));

        // A sledgehammer, a hammer and an axe are all head: their steel parts put the balance point in the head end.
        // The axe's head is a wedge over the top fifth of a long handle, so it balances nearer 75% (ruled in the ledger).
        var light = new List<string>();
        foreach ((string id, float least) in new[] { ("sledgehammer_01", 0.8f), ("cross_pein_hammer", 0.8f), ("wooden_axe", 0.7f) })
        {
            MassProperties p = MassOf(id, out ModelManifest m);
            float along = (p.centerOfMass.y - m.weapon.grip.y) / (m.boundsMax.y - m.weapon.grip.y);
            T.Note($"{id}: centre of mass {along:P0} of the way from the grip to the tip");
            if (along < least) light.Add($"{id} {along:P0}");
        }
        T.Check(light.Count == 0, "the head-heavy weapons' centres of mass lie in the head end (sledgehammer and hammer ≥ 80% of the way from the grip, axe ≥ 70%); short: " + string.Join(", ", light));
    }

    // The melee weapons (spec §6.6), by model id.
    static readonly string[] Melee =
    {
        "baseball_bat", "iron_rod", "crowbar_01", "sledgehammer_01", "ornate_medieval_mace", "ornate_war_hammer",
        "frying_pan", "cross_pein_hammer", "pipe_wrench",
        "antique_katana_01", "wooden_handle_saber", "machete", "wooden_axe", "chef_knife",
    };

    static float GripInertiaOf(string id)
    {
        MassProperties p = MassOf(id, out ModelManifest m);
        return WeaponPhysics.GripInertia(p, m.weapon.grip, WeaponPhysics.SwingAxis(m.Size));
    }

    [Test]
    static void Q02_AUniformRod_HasAThirdOfItsMassAtTheTip()
    {
        // A 1 m rod of 0.4 kg held at one end: I = m·L²/3, so at the tip (r = L) it hits like m/3.
        MassProperties rod = MassProperties.FromBox(new Vector3(0.02f, 1f, 0.02f), 1000f);
        float inertia = WeaponPhysics.GripInertia(rod, new Vector3(0f, -0.5f, 0f), Vector3.right);
        float effective = WeaponPhysics.EffectiveMass(inertia, 1f);
        T.Check(Mathf.Abs(effective - rod.mass / 3f) <= 0.02f * rod.mass / 3f, $"effective mass at the tip is {effective:F4} kg, a third of {rod.mass:F3} kg");
        T.Check(Mathf.Abs(WeaponPhysics.EffectiveMass(inertia, 0.5f) - rod.mass * 4f / 3f) <= 0.03f * rod.mass,
            "halfway along, the same swing hits like 4m/3 (r² is a quarter)");
    }

    [Test]
    static void Q03_HeavierHeadsSwingSlower_TheKnifeFastestAndTheSledgehammerSlowest()
    {
        X_Calibration.Begin();
        var swing = new List<(string id, float inertia, float seconds)>();
        foreach (string id in Melee)
        {
            float inertia = GripInertiaOf(id);
            swing.Add((id, inertia, WeaponPhysics.SwingDuration(inertia)));
            T.Note($"{id}: I_grip {inertia:F3} kg·m², swing {WeaponPhysics.SwingDuration(inertia):F3} s");
        }
        // The lightest weapons all reach the 0.6 floor together, so "fastest" means no slower than any other.
        float knife = swing.First(w => w.id == "chef_knife").seconds, sledge = swing.First(w => w.id == "sledgehammer_01").seconds;
        T.Check(swing.All(w => knife <= w.seconds + 1e-6f), "the kitchen knife swings fastest (as fast as any)");
        T.Check(swing.All(w => sledge >= w.seconds - 1e-6f) && swing.Count(w => w.seconds > knife + 1e-6f) > 8, "the sledgehammer swings slowest, and the weapons in between are spread out");
        T.Check(sledge > 2f * knife, $"the sledgehammer ({sledge:F2} s) takes over twice as long as the knife ({knife:F2} s)");
        var byInertia = swing.OrderBy(w => w.inertia).ToList();
        for (int i = 1; i < byInertia.Count; i++)
            T.Check(byInertia[i].seconds >= byInertia[i - 1].seconds, $"{byInertia[i].id} (I {byInertia[i].inertia:F3}) swings no faster than {byInertia[i - 1].id}");
        T.Check(swing.All(w => w.seconds >= 0.6f * WeaponPhysics.BatSwingSeconds - 1e-4f && w.seconds <= 2.2f * WeaponPhysics.BatSwingSeconds + 1e-4f),
            "every swing stays within 0.6-2.2 times the bat's");
        T.Check(WeaponPhysics.SwingTimeFactor(1e-6f) == 0.6f && WeaponPhysics.SwingTimeFactor(1e6f) == 2.2f, "the factor is clamped to 0.6-2.2");
    }

    [Test]
    static void Q04_TheBatSwingsAsFastAsIn32_AndTheReferenceIsTheBatsOwnInertia()
    {
        X_Calibration.Begin();
        float inertia = GripInertiaOf("baseball_bat");
        float threeTwo = 0.18f; // 3.2's bat: SwingController.fastestSwing at full power, swingTimeScale 1
        float seconds = WeaponPhysics.SwingDuration(inertia);
        T.Check(Mathf.Abs(seconds - threeTwo) <= 0.1f * threeTwo, $"the bat swings in {seconds:F3} s, within 10% of 3.2's {threeTwo} s");
        T.Check(Mathf.Abs(WeaponPhysics.BatGripInertia - inertia) <= 0.05f * inertia,
            $"the reference inertia {WeaponPhysics.BatGripInertia} is the bat model's {inertia:F4} kg·m² (±5%)");
    }

    [Test]
    static void Q05_AWeaponWithAGripInertia_StrikesWithTheMassAtTheContactPoint()
    {
        X_Calibration.Begin();
        var w = new GameObject("w").AddComponent<MeleeWeapon>();
        w.strikeMass = 1f;
        T.Check(w.EffectiveMassAt(new Vector3(0f, 0.5f, 0f)) == 1f, "without a grip inertia the hand-set strike mass applies");
        w.gripInertia = 2f;
        T.Check(Mathf.Abs(w.EffectiveMassAt(new Vector3(0f, 0.5f, 0f)) - 8f) < 1e-3f, "2 kg·m² at 0.5 m hits like 8 kg");
        T.Check(Mathf.Abs(w.EffectiveMassAt(new Vector3(0f, 1f, 0f)) - 2f) < 1e-3f, "and like 2 kg at 1 m");
        w.grip = new GameObject("grip").transform;
        w.grip.position = new Vector3(0f, 1f, 0f);
        T.Check(Mathf.Abs(w.EffectiveMassAt(new Vector3(0f, 2f, 0f)) - 2f) < 1e-3f, "the distance runs from the grip, wherever it is");
        T.Check(Mathf.Abs(w.SwingTimeScale - WeaponPhysics.SwingTimeFactor(2f)) < 1e-6f, "its swing and wind-up scale with the inertia");
        w.gripInertia = 0f; w.swingTimeScale = 1.7f;
        T.Check(w.SwingTimeScale == 1.7f, "without one, the hand-set time scale applies");

        // The same tool with and without the inertia. The test's one-metre sweep leaves the grip ~0.9 m from the contact when
        // the blow is worked out, so 4 kg·m² carries about 4.6 kg there, against the plain tool's 1 kg.
        var plain = new X_Calibration.Tool { name = "plain", strikeMass = 1f, speed = 12f, hardness = 0.75f, radius = 0.035f, restitution = 0.3f };
        var heavy = new X_Calibration.Tool { name = "heavy", strikeMass = 1f, speed = 12f, hardness = 0.75f, radius = 0.035f, restitution = 0.3f, gripInertia = 4f };
        Breakable a = X_Calibration.Place("metal_trash_can"), b = X_Calibration.Place("metal_trash_can");
        MeleeHit light = X_Calibration.Swing(plain, a, a.GetComponentInChildren<Collider>().bounds.center, Vector3.right);
        MeleeHit strong = X_Calibration.Swing(heavy, b, b.GetComponentInChildren<Collider>().bounds.center, Vector3.right);
        T.Check(strong.impulse > 2f * light.impulse, $"the inertia-weighted blow delivers {strong.impulse:F2} N·s against {light.impulse:F2} N·s");
    }

    [Test]
    static void Q06_TheMenuBars_FollowPhysics_AndTheStrongestFillsItsBar()
    {
        X_Calibration.Begin();
        var defs = new List<WeaponDef>();
        foreach (string id in Melee.Concat(new[] { "stone_b", "bowling_ball", "korean_fire_extinguisher_01" }))
        {
            MassProperties p = MassOf(id, out ModelManifest m);
            var d = ScriptableObject.CreateInstance<WeaponDef>();
            d.id = id; d.mass = p.mass; d.grip = m.weapon.grip; d.sweetSpot = m.weapon.sweetSpot;
            bool melee = Melee.Contains(id);
            d.kind = melee ? (m.weapon.group == "blade" ? WeaponKind.Blade : WeaponKind.Blunt) : id == "bowling_ball" ? WeaponKind.Rolled : id.StartsWith("stone") ? WeaponKind.Thrown : WeaponKind.Spray;
            d.gripInertia = melee ? WeaponPhysics.GripInertia(p, m.weapon.grip, WeaponPhysics.SwingAxis(m.Size)) : 0f;
            defs.Add(d);
        }
        WeaponPhysics.MenuStats(defs);
        WeaponDef Of(string id) => defs.First(d => d.id == id);
        T.Check(defs.All(d => d.power01 > 0f && d.power01 <= 1f && d.speed01 > 0f && d.speed01 <= 1f && d.reach01 > 0f && d.reach01 <= 1f), "every bar is in (0, 1]");
        T.Check(Mathf.Approximately(defs.Max(d => d.power01), 1f) && Mathf.Approximately(defs.Max(d => d.speed01), 1f) && Mathf.Approximately(defs.Max(d => d.reach01), 1f),
            "the strongest, fastest and longest-reaching fill their bars");
        T.Check(Of("sledgehammer_01").power01 > Of("baseball_bat").power01 && Of("baseball_bat").power01 > Of("chef_knife").power01, "power: sledgehammer > bat > knife");
        T.Check(Of("chef_knife").speed01 > Of("baseball_bat").speed01 && Of("baseball_bat").speed01 > Of("sledgehammer_01").speed01, "speed: knife > bat > sledgehammer");
        T.Check(Of("iron_rod").reach01 > Of("chef_knife").reach01, "reach: a rod beyond a knife");
    }

    // ---- Task 8.2: the arsenal ----------------------------------------------------------------------------

    static readonly string[] Primitives = { "Cube", "Cylinder", "Sphere", "Capsule", "Quad", "Plane" };

    [Test]
    static void Q07_AllEighteenWeapons_AreInTheArsenal_EachBuiltFromItsRealModel()
    {
        Room.Build();
        WeaponDef[] defs = Room.Arsenal.weapons;
        T.Check(defs.Length == 18 && defs.All(d => d != null), $"the arsenal holds 18 weapons (found {defs.Length})");
        T.Check(defs.Select(d => d.id).Distinct().Count() == 18, "each has its own id");
        T.Check(defs.Count(d => d.group == WeaponGroup.Smash) == 9 && defs.Count(d => d.group == WeaponGroup.Cut) == 5
                && defs.Count(d => d.group == WeaponGroup.Throw) == 3 && defs.Count(d => d.group == WeaponGroup.Spray) == 1,
            "nine to smash with, five that cut, three to throw and one to spray");
        T.Check(Room.Arsenal.hands.Length == defs.Length, "a hand slot for every weapon");
        T.Check(Room.Swing.loadout.Length == 14 && Room.Swing.loadout.All(w => w != null), "the swung weapons are the controller's loadout");

        var problems = new List<string>();
        for (int i = 0; i < defs.Length; i++)
        {
            WeaponDef d = defs[i];
            if (string.IsNullOrEmpty(d.displayName) || string.IsNullOrEmpty(d.credit)) problems.Add($"{d.id}: name and credit");
            if (d.prefab == null) { problems.Add($"{d.id}: no built item"); continue; }
            string modelId = d.variants != null && d.variants.Length > 0 ? d.variants[0].name : d.prefab.name;
            string manifestPath = RealMeshes.ManifestPath(modelId);
            if (manifestPath == null) { problems.Add($"{d.id}: model {modelId} has no manifest"); continue; }
            ItemBuilder.TryLoad(manifestPath, out ModelManifest m, out _);
            string expected = $"Assets/_Project/Prefabs/Weapons/{modelId}.prefab";
            if (UnityEditor.AssetDatabase.GetAssetPath(d.prefab) != expected) problems.Add($"{d.id}: built item is at {UnityEditor.AssetDatabase.GetAssetPath(d.prefab)}, not {expected}");
            if (Mathf.Abs(d.mass - d.prefab.GetComponent<Rigidbody>().mass) > 1e-4f) problems.Add($"{d.id}: mass {d.mass} is not its body's");
            if (!(d.power01 > 0f && d.speed01 > 0f && d.reach01 > 0f)) problems.Add($"{d.id}: menu bars are empty");

            bool swung = d.kind == WeaponKind.Blunt || d.kind == WeaponKind.Blade;
            MeleeWeapon hand = swung ? Room.Arsenal.hands[i] : null;
            if (swung != (Room.Arsenal.hands[i] != null)) { problems.Add($"{d.id}: swung={swung} but hand is {(Room.Arsenal.hands[i] != null)}"); continue; }
            if (!swung) continue;

            // Built from the model: its meshes, not primitives, at the model's real size.
            MeshFilter[] filters = hand.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0 || filters.Any(f => f.sharedMesh == null || Primitives.Contains(f.sharedMesh.name)))
                problems.Add($"{d.id}: its visual is not the model's meshes");
            Bounds look = default;
            bool any = false;
            foreach (MeshFilter f in filters)
            {
                Bounds b = f.sharedMesh.bounds;
                foreach (Vector3 corner in new[] { b.min, b.max, new Vector3(b.min.x, b.min.y, b.max.z), new Vector3(b.min.x, b.max.y, b.min.z),
                                                   new Vector3(b.max.x, b.min.y, b.min.z), new Vector3(b.min.x, b.max.y, b.max.z),
                                                   new Vector3(b.max.x, b.min.y, b.max.z), new Vector3(b.max.x, b.max.y, b.min.z) })
                {
                    Vector3 p = hand.transform.InverseTransformPoint(f.transform.TransformPoint(corner)); // in the weapon's own space, as held
                    if (!any) { look = new Bounds(p, Vector3.zero); any = true; } else look.Encapsulate(p);
                }
            }
            Vector3 size = look.size, want = m.Size;
            float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z)), modelLongest = Mathf.Max(want.x, Mathf.Max(want.y, want.z));
            if (Mathf.Abs(longest - modelLongest) > 0.03f * modelLongest)
                problems.Add($"{d.id}: longest side {longest:F3} m, the model's is {modelLongest:F3} m");
            // Held along the arm (local Z), by its grip, which sits at the hand.
            if (size.z < Mathf.Max(size.x, size.y) * 0.99f) problems.Add($"{d.id}: not along the arm ({size.x:F2} x {size.y:F2} x {size.z:F2})");
            // The grip is at the hand (the weapon's origin): the model runs from a little behind it to the tip, ahead of the hand.
            float tip = m.boundsMax.y - m.weapon.grip.y, butt = m.boundsMin.y - m.weapon.grip.y;
            if (Mathf.Abs(look.max.z - tip) > 0.02f || Mathf.Abs(look.min.z - butt) > 0.02f)
                problems.Add($"{d.id}: runs {look.min.z:F3}..{look.max.z:F3} m from the hand, should be {butt:F3}..{tip:F3}");
            Blade edge = hand.GetComponent<Blade>();
            if (edge != null)
            {
                // A cutting weapon's edge leads the sideways swing (local -X) and lies along the blade.
                if (Vector3.Dot(edge.edgeDirection.normalized, Vector3.left) < 0.99f) problems.Add($"{d.id}: its edge faces {edge.edgeDirection}, not the way the swing leads");
                if (edge.edgeTo.z - edge.edgeFrom.z < 0.1f) problems.Add($"{d.id}: its edge is only {edge.edgeTo.z - edge.edgeFrom.z:F3} m long");
            }
            if (hand.GetComponent<Blade>() != null != (d.kind == WeaponKind.Blade)) problems.Add($"{d.id}: blade component {(hand.GetComponent<Blade>() != null)} for kind {d.kind}");
            if (hand.strikePoints.Length < 3 || hand.strikePoints.Any(sp => sp.localPosition.z < 0.02f)) problems.Add($"{d.id}: strike points not out along the weapon");
            if (!(hand.gripInertia > 0f)) problems.Add($"{d.id}: no grip inertia");
        }
        T.Check(problems.Count == 0, "every weapon is built from its model: " + string.Join("; ", problems));

        // No procedural builders are left to fall back on.
        string[] gone = { "MakeBat", "MakeCrowbar", "MakeGolfClub", "MakeSledgehammer", "MakePipe" };
        var left = typeof(TestRoomBuilder).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .Select(mi => mi.Name).Where(n => gone.Contains(n)).ToList();
        T.Check(left.Count == 0, "the old primitive weapon builders are removed: " + string.Join(", ", left));
    }

    [Test]
    static void Q08_NumberKeysAndTheWheel_TakeEveryWeapon()
    {
        Room.Build();
        Keyboard kb = Keyboard.current;
        var keys = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key, kb.digit0Key };
        T.Check(Arsenal.NumberKeyOrder.Length == 10, "ten keys: 1 to 9, then 0");
        var taken = new List<WeaponDef>();
        Room.Arsenal.Equipped += d => taken.Add(d);

        // keys 1-9 and 0, from the far end back so every press is a change
        for (int k = 9; k >= 0; k--)
        {
            FakeInput.Press(keys[k]);
            Sim.Step();
            FakeInput.Release(keys[k]);
            Sim.Run(0.2f);
            string id = Arsenal.NumberKeyOrder[k];
            T.Check(Room.Arsenal.Current != null && Room.Arsenal.Current.id == id, $"key {(k + 1) % 10} takes {id} (got {Room.Arsenal.Current?.id})");
        }
        T.Check(taken.Count == 10 && taken[0].id == "bowling_ball" && taken[9].id == "baseball_bat", "the Equipped event announces each weapon taken");
        T.Check(Room.Swing.Current == Room.Arsenal.hands[Room.Arsenal.CurrentIndex], "the bat is in the hands again");

        // a weapon with nothing in the hands to swing (the stones) puts the other away
        Room.Equip("stones");
        T.Check(Room.Swing.Current == null && Room.Swing.loadout.All(w => !w.gameObject.activeSelf), "stones in hand: no bat, and nothing to swing");
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        T.Check(!Room.Swing.IsBusy, "so a click doesn't start a swing");
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step();

        // the wheel: all 18 in order, then round to the start; the other way too
        Room.Equip("baseball_bat");
        var seen = new List<int>();
        for (int notch = 0; notch < 18; notch++)
        {
            FakeInput.MouseScroll(-1f);
            Sim.Step();
            Sim.Step();
            seen.Add(Room.Arsenal.CurrentIndex);
        }
        T.Check(seen.SequenceEqual(Enumerable.Range(1, 17).Concat(new[] { 0 })), "one notch towards you is the next weapon; after the 18th it wraps to the first: " + string.Join(",", seen));
        FakeInput.MouseScroll(1f);
        Sim.Step();
        Sim.Step();
        T.Check(Room.Arsenal.CurrentIndex == 17, "one notch the other way wraps to the last");

        // not while a swing is under way
        Room.Equip("baseball_bat");
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step();
        T.Check(Room.Swing.IsBusy, "winding up");
        FakeInput.MouseScroll(-1f);
        FakeInput.Press(keys[3]);
        Sim.Step();
        FakeInput.Release(keys[3]);
        Sim.Step();
        T.Check(Room.Arsenal.CurrentIndex == 0, "neither wheel nor key swaps the weapon in the middle of a swing");
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Run(1.5f);
    }

    [Test]
    static void Q09_TheRack_HoldsAllEighteen_InThreeRowsOfSix_AndEYieldsTheOneYouLookAt()
    {
        Room.Build();
        List<WeaponPickup> slots = Sim.FindAll<WeaponPickup>().OrderBy(p => p.weaponIndex).ToList();
        T.Check(slots.Count == 18 && slots.Select(p => p.weaponIndex).SequenceEqual(Enumerable.Range(0, 18)), "18 slots, one per arsenal index");
        float[] rows = slots.Select(p => Mathf.Round(p.transform.position.y * 100f) / 100f).Distinct().OrderByDescending(y => y).ToArray();
        float[] cols = slots.Select(p => Mathf.Round(p.transform.position.x * 100f) / 100f).Distinct().OrderBy(x => x).ToArray(); // §6.10: the rack is on the south wall now, so its columns run along x
        T.Check(rows.Length == 3 && cols.Length == 6, $"3 rows of 6 (found {rows.Length} rows, {cols.Length} columns)");
        for (int i = 0; i < 18; i++)
        {
            Vector3 p = slots[i].transform.position;
            T.Check(Mathf.Abs(p.y - rows[i / 6]) < 0.011f && Mathf.Abs(p.x - cols[i % 6]) < 0.011f, $"slot {i} is row {i / 6}, column {i % 6}");
            T.Check(p.z < -4.7f && p.z > -5f, $"slot {i} is on the south wall");
            T.Check(slots[i].GetComponent<Collider>() != null, $"slot {i} can be looked at");
        }
        T.Check(rows[0] < 2.1f && rows[2] > 0.5f, "the rack is within easy reach, below the neon tube");

        // from the back of the rack to the front, so each E is a change; ten weapons need a hand free, the rest are the throwing kit
        for (int i = 17; i >= 0; i--)
        {
            Room.StandAndAim(slots[i].transform.position, 1.5f, Vector3.forward);
            FakeInput.Press(Keyboard.current.eKey);
            Sim.Step();
            FakeInput.Release(Keyboard.current.eKey);
            Sim.Run(0.2f);
            T.Check(Room.Arsenal.CurrentIndex == i, $"looking at slot {i} ({Room.Arsenal.weapons[i].id}) and pressing E takes it (got {Room.Arsenal.CurrentIndex})");
        }
    }

    // ---------------------------------------------------------------- 8.5: the weapon menu, credits and the time hold

    static WeaponMenu Menu => Sim.FindAll<WeaponMenu>().Single();

    static void Tab()
    {
        FakeInput.Press(Keyboard.current.tabKey);
        Sim.Step();
        FakeInput.Release(Keyboard.current.tabKey);
        Sim.Step();
    }

    static void ScaleIs(float want, string what) =>
        T.Check(Mathf.Abs(Time.timeScale - want) < 1e-4f, $"{what}: time runs at {Time.timeScale:F4} (wanted {want:F4})");

    static void TimeIsNormal(string what)
    {
        T.Check(Time.timeScale == 1f, $"{what}: time is back to exactly 1 (it is {Time.timeScale:R})");
        T.Check(Time.fixedDeltaTime == TimeControl.BaseFixedDeltaTime, $"{what}: the physics step is back to the base step ({Time.fixedDeltaTime:R} vs {TimeControl.BaseFixedDeltaTime:R})");
    }

    [Test]
    static void Q10_TheMenuSlowsTimeToATenth_WhateverIsHappening_AndGivesItBackExactly()
    {
        // ---- during a swing: the button is still held when the menu opens, and the swing must still go
        Room.Build();
        Room.Equip("baseball_bat");
        Room.StandAndAim(new Vector3(0f, 1f, 4f), 3f);
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(1f / 60f);
        Sim.Run(0.4f, 1f / 60f);
        T.Check(Room.Swing.IsCharging, "winding up");
        Tab();
        T.Check(Menu.IsOpen, "Tab opens the weapon menu");
        ScaleIs(0.1f, "menu open during a wind-up");
        T.Check(Cursor.lockState != CursorLockMode.Locked, "the cursor is free to click a card");
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step(1f / 60f);
        T.Check(Room.Swing.IsBusy && !Room.Swing.IsCharging, "letting go with the menu open still swings");
        Sim.Run(0.5f, 1f / 60f);
        T.Check(Menu.IsOpen && Room.Swing.IsBusy, "half a second later the swing is still crawling along, the menu still open");
        Tab();
        T.Check(!Menu.IsOpen, "Tab closes it");
        TimeIsNormal("closed after a swing");
        T.Check(Cursor.lockState == CursorLockMode.Locked, "the cursor is captured again");
        Sim.Run(2f, 1f / 60f);
        T.Check(!Room.Swing.IsBusy, "the swing finished");

        // ---- during a hit-stop: the freeze is slower than the menu, so it wins until it ends
        Room.Build();
        TimeControl.HitStop(0.5f);
        Sim.Step(1f / 60f);
        ScaleIs(0f, "hit-stop");
        Menu.Open();
        ScaleIs(0f, "menu opened inside a hit-stop (the slowest wins)");
        Sim.Run(0.7f, 1f / 60f);
        ScaleIs(0.1f, "the hit-stop is over, the menu still holds");
        Menu.Close();
        TimeIsNormal("closed after a hit-stop");

        // ---- during slow motion: the menu is slower, and on closing the slow motion carries on
        Room.Build();
        TimeControl.SlowMotion(0.3f, 3f, 0.5f);
        Sim.Step(1f / 60f);
        ScaleIs(0.3f, "slow motion");
        Menu.Open();
        ScaleIs(0.1f, "menu opened inside slow motion");
        Menu.Close();
        ScaleIs(0.3f, "closed: slow motion is still running");
        T.Check(Mathf.Abs(Time.fixedDeltaTime - TimeControl.BaseFixedDeltaTime * 0.3f) < 1e-5f, "and the physics step follows it");
        TimeControl.CancelEffects();
        Sim.Step(1f / 60f);
        TimeIsNormal("slow motion ended");

        // ---- holding something: it stays in the hand
        Room.Build();
        Room.StandAndAim(new Vector3(-2.2f, 1.2f, 1.5f), 1.8f, Vector3.right);
        var thing = GameObject.CreatePrimitive(PrimitiveType.Cube);
        thing.transform.localScale = Vector3.one * 0.2f;
        thing.transform.position = Room.Cam.transform.position + Room.Cam.transform.forward * 1.2f;
        var body = thing.AddComponent<Rigidbody>();
        body.mass = 1f;
        Grabber hands = Sim.FindAll<Grabber>().Single();
        T.Check(hands.TryGrab(), "picked a thing up");
        Menu.Open();
        Sim.Run(0.4f, 1f / 60f);
        T.Check(hands.Held == body, "still held with the menu open");
        Menu.Close();
        Sim.Run(0.4f, 1f / 60f);
        T.Check(hands.Held == body, "still held after it closes");
        TimeIsNormal("closed while holding");

        // ---- two owners: the hold lasts until both let go; a dead owner can't keep time slow
        TimeControl.HoldScale("a", 0.5f);
        TimeControl.HoldScale("b", 0.2f);
        Sim.Step(1f / 60f);
        ScaleIs(0.2f, "two holds: the slowest");
        TimeControl.ReleaseScale("b");
        Sim.Step(1f / 60f);
        ScaleIs(0.5f, "one let go: the other remains");
        TimeControl.ReleaseScale("a");
        Sim.Step(1f / 60f);
        TimeIsNormal("both let go");
        TimeControl.ReleaseScale("never held"); // harmless
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    [Test]
    static void Q11_EighteenCards_InGroupsOfNineFiveThreeAndOne_InFourGroupRows()
    {
        Room.Build();
        WeaponCard[] cards = Menu.cards;
        T.Check(cards.Length == 18, $"18 cards (found {cards.Length})");
        for (int i = 0; i < 18; i++) T.Check(cards[i].def == Room.Arsenal.weapons[i], $"card {i} is arsenal weapon {i} ({Room.Arsenal.weapons[i].id})");
        int[] counts = Enumerable.Range(0, 4).Select(g => cards.Count(c => (int)c.def.group == g)).ToArray();
        T.Check(counts.SequenceEqual(new[] { 9, 5, 3, 1 }), $"Smash 9, Cut 5, Throw 3, Spray 1 (found {string.Join(", ", counts)})");
        T.Check(cards.Select(c => (int)c.def.group).SequenceEqual(cards.Select(c => (int)c.def.group).OrderBy(g => g)), "the cards run in group order");
        // 4.2.1: each group is a tab with its own 3-column grid (4.3.1), filled left to right, top to bottom
        for (int i = 0; i < 18; i++)
        {
            int n = cards.Take(i).Count(c => c.def.group == cards[i].def.group);
            WeaponCard first = cards.First(c => c.def.group == cards[i].def.group);
            Vector2 at = ((RectTransform)cards[i].transform).anchoredPosition, origin = ((RectTransform)first.transform).anchoredPosition;
            float w = ((RectTransform)first.transform).sizeDelta.x, h = ((RectTransform)first.transform).sizeDelta.y;
            T.Check(Mathf.Abs(at.x - origin.x - (n % 3) * (w + 20f)) < 1f && Mathf.Abs(origin.y - at.y - (n / 3) * (h + 20f)) < 1f,
                $"card {i} ({cards[i].def.id}) sits at column {n % 3}, row {n / 3} of its tab");
        }
        T.Check(!Menu.IsOpen && !Menu.panel.activeSelf, "closed to begin with");
        Menu.Open();
        T.Check(Menu.IsOpen && Menu.panel.activeSelf, "open shows the panel");
        T.Check(cards.All(c => c.nameLabel.text == c.def.displayName && c.nameLabel.font != null), "every card names its weapon, in a font");
        T.Check(cards.All(c => c.thumbnail != null), "every card has its picture slot");
        T.Check(cards.Count(c => c.ballToggle != null) == 1 && cards.Single(c => c.ballToggle != null).def.id == "balls", "only the Balls card has the baseball/football toggle");
    }

    [Test]
    static void Q12_ClickingACardTakesTheWeaponAndCloses_AndTheBallsToggleSwitchesTheBall()
    {
        Room.Build();
        WeaponMenu menu = Menu;
        WeaponCard Card(string id) => menu.cards.Single(c => c.def.id == id);

        menu.Open();
        Card("sledgehammer_01").OnPointerClick(null);
        T.Check(Room.Arsenal.Current.id == "sledgehammer_01", "the sledgehammer is in hand");
        T.Check(!menu.IsOpen, "the menu closed");
        TimeIsNormal("after choosing");

        menu.Open();
        Card("balls").OnPointerClick(null);
        T.Check(Room.Arsenal.Current.id == "balls" && !menu.IsOpen, "the Balls card takes the balls");

        menu.Open();
        BallToggle toggle = Card("balls").ballToggle;
        T.Check(!Room.Arsenal.BallIsFootball, "baseball to begin with");
        T.Check(toggle.label.text.Contains("Baseball"), "the toggle reads Baseball");
        toggle.OnPointerClick(null);
        T.Check(Room.Arsenal.BallIsFootball && menu.IsOpen && Room.Arsenal.Current.id == "balls", "the toggle switches to the football and leaves the menu open");
        T.Check(toggle.label.text.Contains("Football"), "and now reads Football");
        toggle.OnPointerClick(null);
        T.Check(!Room.Arsenal.BallIsFootball, "and back");
        menu.Close();

        // a swing in progress can't be interrupted: the card refuses and the menu stays
        Room.Equip("baseball_bat");
        Room.StandAndAim(new Vector3(0f, 1f, 4f), 3f);
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(1f / 60f);
        Sim.Run(0.3f, 1f / 60f);
        FakeInput.Release(Mouse.current.leftButton);
        Sim.Step(1f / 60f);
        T.Check(Room.Swing.IsBusy, "swinging");
        menu.Open();
        Card("sledgehammer_01").OnPointerClick(null);
        T.Check(menu.IsOpen && Room.Arsenal.Current.id == "baseball_bat", "mid-swing the card changes nothing and the menu stays open");
        menu.Close();
        Sim.Run(2f, 1f / 60f);

        // Part 3 turns the menu off in the Challenge Hall
        menu.available = false;
        Tab();
        T.Check(!menu.IsOpen, "with the menu unavailable Tab does nothing");
        menu.Open();
        T.Check(!menu.IsOpen, "and neither does Open()");
        TimeIsNormal("never opened");
    }

    [Test]
    static void Q13_TheBars_ComeFromThePhysics_NotFromTheMenu()
    {
        Room.Build();
        foreach (WeaponCard card in Menu.cards)
        {
            T.Check(Mathf.Approximately(card.PowerShown, card.def.power01) && Mathf.Approximately(card.SpeedShown, card.def.speed01) && Mathf.Approximately(card.ReachShown, card.def.reach01),
                $"{card.def.id}: the bars show the weapon's own power, speed and reach");
            T.Check(Mathf.Abs(card.powerBar.GetComponent<RectTransform>().anchorMax.x - card.def.power01) < 1e-4f
                && Mathf.Abs(card.speedBar.GetComponent<RectTransform>().anchorMax.x - card.def.speed01) < 1e-4f
                && Mathf.Abs(card.reachBar.GetComponent<RectTransform>().anchorMax.x - card.def.reach01) < 1e-4f,
                $"{card.def.id}: and they are drawn that long");
        }
        WeaponDef[] melee = Menu.cards.Select(c => c.def).Where(d => d.group == WeaponGroup.Smash || d.group == WeaponGroup.Cut).ToArray();
        foreach (WeaponDef d in melee.OrderByDescending(d => d.reach01)) T.Note($"{d.id}: power {d.power01:F2}, speed {d.speed01:F2}, reach {d.reach01:F2}");
        T.Check(melee.OrderByDescending(d => d.power01).First().id == "sledgehammer_01", "the sledgehammer has the most power");
        WeaponDef knife = melee.Single(d => d.id == "chef_knife");
        T.Check(melee.All(d => d.speed01 <= knife.speed01 + 1e-4f), "no weapon is quicker than the knife (the lightest ones share the top, at the swing-time floor)");
        T.Check(melee.Single(d => d.id == "sledgehammer_01").speed01 == melee.Min(d => d.speed01), "and the sledgehammer is the slowest");
        // The longest reach belongs to a long weapon (spec: "the iron rod or the katana" was a guess made before the models were measured; the measured sledgehammer reaches further).
        string[] longWeapons = { "sledgehammer_01", "wooden_handle_saber", "iron_rod", "antique_katana_01" };
        T.Check(longWeapons.Contains(melee.OrderByDescending(d => d.reach01).First().id), "the longest reach is a long weapon's");
        T.Check(melee.Single(d => d.id == "iron_rod").reach01 > melee.Single(d => d.id == "cross_pein_hammer").reach01 + 0.2f
             && melee.Single(d => d.id == "antique_katana_01").reach01 > knife.reach01 + 0.2f, "the rod and the katana outreach the hammer and the knife by a wide margin");
        T.Check(melee.Min(d => d.reach01) == knife.reach01, "the knife reaches least");
    }

    static string Pretty(string id) => string.Join(" ", id.Split('_').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)));

    [Test]
    static void Q14_Credits_NameEveryModel_AndTheSoundPack_WithNoBlankLicence()
    {
        Sim.Reset();
        FakeProject.Reset();
        RageRoomSetup.SetupProject(false);
        var credits = AssetDatabase.LoadAssetAtPath<Credits>(RageRoomSetup.CreditsPath);
        T.Check(credits != null, "Setup makes Credits.asset");
        T.Check(credits.entries.Length >= 90, $"it lists the sources (found {credits.entries.Length})");
        T.Check(Credits.MetaCreditLine == "Sound effects from the Oculus Audio Pack by Meta Platforms, Inc., used under CC BY 4.0 (creativecommons.org/licenses/by/4.0). Sounds were trimmed, layered and processed for this game.",
            "the Meta line is the one the licence needs, word for word");
        var blank = credits.entries.Where(e => string.IsNullOrWhiteSpace(e.licence) || string.IsNullOrWhiteSpace(e.what) || string.IsNullOrWhiteSpace(e.source)).Select(e => e.what).ToList();
        T.Check(blank.Count == 0, "no entry lacks a name, a source or a licence; blank: " + string.Join(", ", blank));

        string models = Path.Combine(FakeProject.KitRoot, "Assets", "Models");
        var missing = new List<string>();
        foreach (string dir in Directory.GetDirectories(Path.Combine(models, "PolyHaven")).Select(Path.GetFileName))
        {
            T.Check(ItemBuilder.TryLoad($"Assets/Models/PolyHaven/{dir}/{dir}.model.json", out ModelManifest m, out string error), $"{dir}: manifest ({error})");
            string source = m.source.Substring(m.source.IndexOf(':') + 1);
            if (!credits.entries.Any(e => e.source.EndsWith("/" + source) && e.licence == "CC0")) missing.Add($"{dir} ({source})");
        }
        foreach (string dir in Directory.GetDirectories(Path.Combine(models, "Modelled")).Select(Path.GetFileName))
            if (!credits.entries.Any(e => e.what == Pretty(dir))) missing.Add(dir);
        T.Check(missing.Count == 0, "every model folder is credited; missing: " + string.Join(", ", missing));

        string page = CreditsPanel.Compose(credits);
        T.Check(page.Contains(Credits.MetaCreditLine), "the Credits page prints the Meta line");
        T.Check(credits.entries.All(e => page.Contains(e.what) && page.Contains(e.licence)), "and every entry with its licence");
        // every recording's source is credited too: S03 checks sounds.json against this list
        AudioContent.SoundsFile sounds = AudioContent.LoadSounds();
        T.Check(sounds != null && sounds.sources.All(src => credits.entries.Any(e => e.what == src.name)), "every sound pack in sounds.json is listed");
    }

    [Test]
    static void Q16_Settings_FromThe3_2Kit_ResetToTheDefaults_AndKeepTheirChoicesAfterThat()
    {
        Sim.Reset();
        T.Check(FeelSettings.SettingsVersion == 4, "the settings are version 4");
        // 3.2 stored its choices with no version at all: the new feel (comic sounds, visor, the new hit-stop) needs the defaults
        PlayerPrefs.SetFloat("RageRoom.Feel.ShakeScale", 0.3f);
        PlayerPrefs.SetInt("RageRoom.Feel.Haptics", 0);
        PlayerPrefs.SetInt("RageRoom.Feel.HitStop", 0);
        FeelSettings.Reload();
        T.Check(FeelSettings.ShakeScale == 1f && FeelSettings.HapticsEnabled && FeelSettings.HitStopEnabled && FeelSettings.ComicSoundsEnabled && FeelSettings.VisorEffectsEnabled,
            "3.2's stored choices are replaced by the defaults");
        T.Check(PlayerPrefs.GetInt("RageRoom.Feel.Version", 0) == 4, "and version 4 is stored");
        FeelSettings.ShakeScale = 0.4f;
        FeelSettings.HapticsEnabled = false;
        FeelSettings.Reload();
        T.Check(Mathf.Approximately(FeelSettings.ShakeScale, 0.4f) && !FeelSettings.HapticsEnabled, "a second load keeps what the player chose");
        // an older stored version resets too, a newer one is left alone
        PlayerPrefs.SetInt("RageRoom.Feel.Version", 3);
        PlayerPrefs.SetFloat("RageRoom.Feel.ShakeScale", 0.2f);
        FeelSettings.Reload();
        T.Check(FeelSettings.ShakeScale == 1f, "a stored version below 4 resets");
        PlayerPrefs.SetInt("RageRoom.Feel.Version", 5);
        PlayerPrefs.SetFloat("RageRoom.Feel.ShakeScale", 0.2f);
        FeelSettings.Reload();
        T.Check(Mathf.Approximately(FeelSettings.ShakeScale, 0.2f), "a newer version is kept as stored");
        // a brand new install has nothing stored: defaults, and the version is written
        Sim.Reset();
        FeelSettings.Reload();
        T.Check(FeelSettings.ShakeScale == 1f && PlayerPrefs.GetInt("RageRoom.Feel.Version", 0) == 4, "a new install gets the defaults and version 4");
    }

    [Test]
    static void Q15_OnAPhone_AWeaponsButtonOpensTheMenu_AndTheCardsAreTappable()
    {
        Room.Build(mobile: true);
        MenuButton button = Sim.FindAll<MenuButton>().Single();
        Sim.Step();
        T.Check(button.graphic.enabled, "the button is shown on a phone");
        T.Check(!Menu.IsOpen, "the menu is closed");
        button.OnPointerClick(null);
        T.Check(Menu.IsOpen, "tapping the button opens the menu");
        ScaleIs(0.1f, "and slows time");
        Menu.cards.Single(c => c.def.id == "wooden_axe").OnPointerClick(null);
        T.Check(Room.Arsenal.Current.id == "wooden_axe" && !Menu.IsOpen, "tapping a card takes the axe and closes it");
        TimeIsNormal("after the tap");

        Room.Build();
        Sim.Step();
        T.Check(!Sim.FindAll<MenuButton>().Single().graphic.enabled, "on a desktop the button is hidden (Tab does it)");
    }

    // ---------------------------------------------------------------- Part 2, Task 0.1: the menu faults the owner found in 4.0

    static Rect PanelRect(Transform t)
    {
        var r = (RectTransform)t;
        Vector2 at = r.anchoredPosition;
        for (Transform p = t.parent; p != null && p.GetComponent<WeaponMenu>() == null && p.name != "Panel"; p = p.parent)
            at += ((RectTransform)p).anchoredPosition;
        return new Rect(at - r.sizeDelta * 0.5f, r.sizeDelta);
    }

    [Test]
    static void Q17_TheCreditsPage_HidesTheWeaponGrid_WhileItIsOpen()
    {
        Room.Build();
        WeaponMenu menu = Menu;
        menu.Open();
        T.Check(menu.credits != null && menu.credits.hideWhileOpen != null && menu.credits.hideWhileOpen.Length > 0, "the credits page knows what to hide");
        menu.credits.Show();
        T.Check(menu.cards.All(c => !c.gameObject.activeInHierarchy), "with Credits open no weapon card shows");
        T.Check(!menu.creditsButton.gameObject.activeInHierarchy, "nor the Credits button under it");
        menu.credits.Hide();
        T.Check(menu.cards.Where(c => (int)c.def.group == menu.picker.Group).All(c => c.gameObject.activeInHierarchy) && menu.creditsButton.gameObject.activeInHierarchy, "Back brings the grid and the button back"); // 4.2.1: only the shown tab's cards
        menu.credits.Show();
        menu.Close();
        menu.Open();
        T.Check(menu.cards.Where(c => (int)c.def.group == menu.picker.Group).All(c => c.gameObject.activeInHierarchy) && !menu.credits.root.activeSelf, "closing the menu from Credits also restores the grid");
        menu.Close();
    }

    [Test]
    static void Q18_TheHint_SitsClearOfEveryButtonAndCard()
    {
        Room.Build();
        WeaponMenu menu = Menu;
        Transform hint = menu.panel.transform.Find("Hint");
        T.Check(hint != null, "the menu has its hint line");
        Rect h = PanelRect(hint);
        var others = menu.cards.Select(c => (c.def.id, PanelRect(c.transform))).ToList();
        others.Add(("credits button", PanelRect(menu.creditsButton.transform)));
        foreach (var (name, r) in others) T.Check(!h.Overlaps(r), $"the hint is clear of {name}");
        // 4.0's fault: the credits page's own buttons (< > Back) sat in the hint's strip, and the hint showed under them
        menu.Open();
        menu.credits.Show();
        foreach (UiClick b in new[] { menu.credits.previousButton, menu.credits.nextButton, menu.credits.closeButton })
            T.Check(!hint.gameObject.activeInHierarchy || !h.Overlaps(PanelRect(b.transform)), $"with Credits open the hint doesn't show under {b.name}");
        menu.Close();
    }

    [Test]
    static void Q19_TheBars_SpreadAcrossTheArsenal_AndAreBright()
    {
        Room.Build();
        WeaponDef[] defs = Menu.cards.Select(c => c.def).ToArray();
        foreach (var (name, values) in new[] { ("power", defs.Select(d => d.power01).ToArray()), ("speed", defs.Select(d => d.speed01).ToArray()), ("reach", defs.Select(d => d.reach01).ToArray()) })
        {
            int distinct = values.Select(v => Mathf.Round(v / 0.05f)).Distinct().Count();
            T.Note($"{name}: min {values.Min():F2}, max {values.Max():F2}, {distinct} distinct");
            T.Check(values.Min() <= 0.2f && Mathf.Approximately(values.Max(), 1f), $"{name} runs from ≤ 0.2 to 1");
            T.Check(distinct >= 6, $"{name} has at least 6 distinct lengths");
        }
        foreach (WeaponCard c in Menu.cards)
            T.Check(c.powerBar.color.a >= 0.9f && c.speedBar.color.a >= 0.9f && c.reachBar.color.a >= 0.9f, $"{c.def.id}: the bars are drawn opaque");
        WeaponCard any = Menu.cards[0];
        T.Check(any.powerBar.color != any.speedBar.color && any.speedBar.color != any.reachBar.color, "each stat has its own colour");
    }

    [Test]
    static void Q20_TheThumbnails_AreImportedWithTransparency_AndLoaded()
    {
        Room.Build();
        foreach (WeaponCard c in Menu.cards)
        {
            T.Check(c.def.thumbnail != null, $"{c.def.id}: its picture is loaded");
            string path = AssetDatabase.GetAssetPath(c.def.thumbnail);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            T.Check(importer != null && importer.alphaIsTransparency && !importer.mipmapEnabled, $"{c.def.id}: {path} is imported with its transparent background and no mipmaps");
        }
    }
}

