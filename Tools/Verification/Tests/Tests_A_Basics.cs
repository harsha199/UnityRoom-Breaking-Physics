using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

static class A_Basics
{
    [Test]
    static void A01_ImpactFormula_MatchesTextbookCollisions()
    {
        Sim.Reset();
        var go = new GameObject("free body");
        go.AddComponent<BoxCollider>().size = new Vector3(0.08f, 0.3f, 0.08f);
        var body = go.AddComponent<Rigidbody>();
        body.mass = 0.5f;

        // Bat (1.5 kg, 17 m/s) on a free 0.5 kg bottle through its centre, e = 0.1: J = (1+e) * mu * v, mu = 0.375 kg.
        Vector3 n = Vector3.back; // the bottle's surface faces the batter
        T.Check(ImpactPhysics.ComputeStrike(1.5f, Vector3.forward * 17f, body, go.transform.position, n, 0.1f, 0.4f, out Vector3 impulse, out float jn), "strike registers");
        T.Near(jn, 1.1f * 0.375f * 17f, 0.01f, "impulse on a free bottle (Ns)");
        T.Near(impulse.z, jn, 1e-3f, "impulse pushes the bottle away from the batter");

        // Immovable target: J = (1+e) * m * v.
        T.Check(ImpactPhysics.ComputeStrike(1.5f, Vector3.forward * 17f, null, Vector3.zero, n, 0.1f, 0.4f, out _, out float wall), "strike on a wall registers");
        T.Near(wall, 1.1f * 1.5f * 17f, 0.01f, "impulse on a wall (Ns)");

        // Off-centre: part of the blow goes into spin, so the bottle 'feels' lighter and takes less impulse.
        Vector3 offCentre = go.transform.position + Vector3.up * 0.12f;
        ImpactPhysics.ComputeStrike(1.5f, Vector3.forward * 17f, body, offCentre, n, 0.1f, 0.4f, out _, out float glancing);
        T.Check(glancing < jn * 0.8f && glancing > 0f, $"off-centre hit delivers less ({glancing:F2} vs {jn:F2})");

        // Moving away from the surface is not a hit.
        T.Check(!ImpactPhysics.ComputeStrike(1.5f, Vector3.back * 5f, body, go.transform.position, n, 0.1f, 0.4f, out _, out _), "receding striker does not hit");

        // Glancing blow: friction drags sideways, never more than friction x normal impulse.
        ImpactPhysics.ComputeStrike(1.5f, new Vector3(10f, 0f, 3f), null, Vector3.zero, n, 0f, 0.4f, out Vector3 scrape, out float scrapeNormal);
        T.Near(scrape.x, 0.4f * scrapeNormal, 1e-3f, "sideways drag is capped by Coulomb friction");

        T.Near(ImpactPhysics.ReducedMass(1.5f, 0.5f), 0.375f, 1e-5f, "reduced mass");
        T.Near(ImpactPhysics.ReducedMass(0.5f, float.PositiveInfinity), 0.5f, 1e-5f, "reduced mass against something fixed");
        // Peak force goes as contact stiffness^0.4 (Hertz) and the hardness scale reads as stiffness^(1/5) (steel 1 ~ 200 GPa,
        // wood 0.6 ~ 16 GPa, porcelain 0.85 ~ 90 GPa), so a softer striker peaks lower by the hardness ratio squared.
        T.Near(ImpactPhysics.HardnessFactor(0.3f, 0.9f), 1f / 9f, 1e-4f, "rubber against glass softens the blow a lot");
        T.Near(ImpactPhysics.HardnessFactor(0.6f, 1f), 0.36f, 1e-4f, "a wooden bat peaks at about a third of a steel head on steel-hard porcelain");
        T.Near(ImpactPhysics.HardnessFactor(1f, 0.6f), 1f, 1e-5f, "steel against wood: no bonus above 1");

        // Applying that impulse to the body gives v = J / m (checks the stand-in's rigid-body maths too).
        body.AddForceAtPosition(impulse, body.worldCenterOfMass, ForceMode.Impulse);
        Sim.SimulateStep(); // PhysX applies an impulse in the next simulation step
        T.Near(body.linearVelocity.z, jn / 0.5f, 0.01f, "bottle speed after the hit (m/s)");
        T.Note($"bat on free bottle: {jn:F2} Ns -> bottle leaves at {body.linearVelocity.z:F1} m/s; bat on wall: {wall:F1} Ns");
    }

    [Test]
    static void A04_AFastLightHit_PeaksHarderThanASlowHeavyOne()
    {
        // Brittle things break at a peak force, not a total impulse. In a Hertz contact the blow lasts t ∝ m^(2/5)·v^(−1/5),
        // so the peak force J/t goes as J·v^(1/5)·m^(−2/5). The damage impulse is that, scaled to 1 kg at 1 m/s.
        T.Near(ImpactPhysics.FractureImpulse(1f, 1f, 1f), 1f, 1e-5f, "1 kg at 1 m/s: the impulse itself");
        T.Near(ImpactPhysics.FractureImpulse(1f, 1f, 32f), 2f, 1e-4f, "32× the speed: twice the peak per N·s (v^1/5)");
        T.Near(ImpactPhysics.FractureImpulse(1f, Mathf.Pow(2f, -2.5f), 1f), 2f, 1e-4f, "a 5.7× lighter body: twice the peak per N·s (m^−2/5)");
        T.Check(ImpactPhysics.FractureImpulse(13.9f, 0.82f, 17f) > ImpactPhysics.FractureImpulse(29f, 6f, 4.4f),
            "a bat swing (half the impulse) peaks harder on a melon than dropping it 1 m (§6.13)");
        T.Near(ImpactPhysics.FractureImpulse(2f, 1f, 0.1f), 2f, 1e-5f, "a slow push is never gentler than its impulse");
        T.Near(ImpactPhysics.FractureImpulse(2f, float.PositiveInfinity, 3f), 2f * Mathf.Pow(3f, 0.2f), 1e-4f, "nothing that can move: no mass term");
    }

    [Test]
    static void A02_TestRoom_BuildsCompleteAndConsistent()
    {
        Room.Build(play: false);
        T.Check(FakeProject.SavedScenes.Contains(RageRoom.EditorTools.TestRoomBuilder.ScenePath), "scene was saved");
        T.Check(UnityEditor.EditorBuildSettings.scenes.Length == 3, "menu and both rooms added to build settings");
        T.Check(UnityEditor.PlayerSettings.bakeCollisionMeshes, "collider pre-baking switched on");
        foreach (string layer in new[] { "Player", "Debris", "DebrisFresh" })
            T.Check(LayerMask.NameToLayer(layer) >= 8, $"layer '{layer}' created in a user slot");

        string[] presets = { "Glass", "Ceramic", "Porcelain_Heavy", "Wood_Light", "Wood_Heavy", "Electronics", "Terracotta", "Laminated_Glass", "Metal",
            "Stone", "Food", "Plastic", "Cardboard", "Polycarbonate", "PapierMache" };
        foreach (string preset in presets)
        {
            var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<BreakableMaterialProfile>($"Assets/_Project/ScriptableObjects/Materials/{preset}.asset");
            T.Check(profile != null, $"material preset {preset} exists");
            T.Check(profile.fragmentPhysicsMaterial != null, $"{preset} has a physics material");
        }

        List<Breakable> breakables = Sim.FindAll<Breakable>();
        T.Check(breakables.Count >= 60, $"at least 60 breakable items in the neon room (found {breakables.Count})");
        foreach (Breakable b in breakables)
        {
            T.Check(b.profile != null, $"{b.name} has a material profile");
            var body = b.GetComponent<Rigidbody>();
            T.Check(body != null && body.mass > 0.003f, $"{b.name} has a rigidbody with a real mass");
            T.Check(b.transform.lossyScale == Vector3.one, $"{b.name} root is at scale 1");
            T.Check(body.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative, $"{b.name} uses continuous collision detection");
            if (b.profile.breakMode == BreakMode.Shatter || b.profile.GivesWay)
            {
                T.Check(b.fracturedPrefab != null, $"{b.name} has a fractured prefab");
                BreakGraph graph = b.fracturedPrefab.Graph;
                T.Check(graph != null && b.graph == graph, $"{b.name}: the fractured prefab carries its glue graph");
                T.Check(graph.pieces.Length == b.fracturedPrefab.Count, $"{b.name}: one graph piece per fragment ({graph.pieces.Length} vs {b.fracturedPrefab.Count})");
                T.Check(BreakGraphJson.Validate(graph) == null, $"{b.name}: the graph is valid ({BreakGraphJson.Validate(graph)})");
                float sum = b.fracturedPrefab.Fragments.Sum(f => f.VolumeFraction);
                T.Near(sum, 1f, 0.01f, $"{b.name}: fragment volume shares add up to 1");
                // pieces must fill the same space as the intact object (§6.10: the item's shell colliders, in the world)
                Bounds intact = default; bool first = true;
                foreach (Collider c in b.GetComponentsInChildren<Collider>(true))
                {
                    if (c.GetComponent<Fragment>() != null) continue;
                    if (first) { intact = c.bounds; first = false; } else intact.Encapsulate(c.bounds);
                }
                intact.Expand(0.03f);
                foreach (Fragment f in b.fracturedPrefab.Fragments)
                {
                    T.Check(!first && intact.Contains(b.transform.TransformPoint(f.transform.localPosition)), $"{b.name}: piece '{f.name}' lies inside the intact shape");
                    T.Check(f.GetComponent<Rigidbody>() == null && f.GetComponent<Collider>() != null, $"{b.name}: piece has a collider and no body of its own (it rides on a group)");
                    T.Check(f.PieceIndex >= 0 && b.fracturedPrefab.PieceAt(f.PieceIndex) == f && f.LocalMass.mass > 0f, $"{b.name}: piece '{f.name}' knows its graph piece and its shape's mass");
                }
            }
            else T.Check(b.fracturedPrefab == null, $"{b.name} (crack-only) needs no fractured prefab");
        }

        var swing = Sim.FindAll<SwingController>().Single();
        T.Check(swing.loadout.Length == 14 && swing.loadout.All(w => w != null && w.strikePoints.Length >= 2), "fourteen swung weapons, each with strike points");
        T.Check(Sim.FindAll<Arsenal>().Single().weapons.Length == 18, "an arsenal of eighteen weapons");
        T.Check(Sim.FindAll<WeaponPickup>().Select(p => p.weaponIndex).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, 18)), "rack has a pickup for each of the 18 weapons (indices 0-17)");
        T.Check(Sim.FindAll<Assembly>().Count == 0 && Sim.FindAll<FixedJoint>().Count == 0, "no hand-jointed furniture: the glue graphs hold things together now (§6.10)");
        T.Check(Sim.FindAll<DebrisManager>().Count == 1 && Sim.FindAll<ImpactAudio>().Count == 1 && Sim.FindAll<FxPool>().Count == 1, "systems object present");
        T.Check(Sim.FindAll<SwingButton>().Single().player != null, "swing button is wired to the player for drag-to-look");
        T.Check(Sim.Find("Ceiling") != null, "room has a ceiling to keep debris in");

        // (Nothing starting inside something else is W03_NothingOverlaps..., which knows about shelf bays and things resting on things.)
        T.Note($"{breakables.Count} breakables, {Sim.FindAll<Collider>().Count} colliders, {FakeProject.Assets.Count} assets created");
    }

    [Test]
    static void A03_Play_BootstrapsCleanly()
    {
        Room.Build(mobile: true);
        T.Check(Application.targetFrameRate == 60, "mobile frame rate raised to 60");
        T.Check(Screen.sleepTimeout == SleepTimeout.NeverSleep, "screen kept awake");
        T.Check(Physics.reuseCollisionCallbacks, "collision callbacks reuse their object");
        int fresh = LayerMask.NameToLayer("DebrisFresh"), debris = LayerMask.NameToLayer("Debris"), player = LayerMask.NameToLayer("Player");
        T.Check(Sim.IgnoredLayerPairs[fresh, fresh], "fresh debris ignores fresh debris");
        T.Check(Sim.IgnoredLayerPairs[player, debris] && Sim.IgnoredLayerPairs[player, fresh], "player walks through debris");
        T.Check(Room.Player.layer == player, "player is on the Player layer");
        T.Check(Room.Arsenal.Current != null && Room.Arsenal.Current.id == "baseball_bat" && Room.Swing.Current == Room.Hand("baseball_bat"), "bat starts in hand");
        T.Check(Room.Swing.loadout.Skip(1).All(w => !w.gameObject.activeSelf), "other weapons are put away");
        T.Check(Sim.FindAll<AudioSource>().Count(a => a.GetComponentInParent<ImpactAudio>() != null) == 26, "26 pooled audio voices (18 one-shots, 6 loops, 2 for the swing)");
        Sim.Run(2f);
        // every stand-in should have a prewarmed fragment set waiting
        int pooled = Sim.FindAll<FragmentSet>().Count(s => !s.gameObject.activeSelf);
        T.Check(pooled >= 14, $"fractured prefabs are prewarmed into the pool ({pooled} sets)");
        T.Check(Sim.FindAll<DebrisManager>().Single().LiveCount == 0, "no debris before anything is hit");
        T.Check(Sim.FindAll<Breakable>().All(b => !b.IsBroken), "nothing broke by itself");
        T.Check(GUI.s_labels.Count == 0, "debug read-out draws only in OnGUI");
    }
}
