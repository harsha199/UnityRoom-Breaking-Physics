using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;

/// <summary>4.3 lighting: the neon lights the room through a bake that starts by itself.</summary>
static class AH_Lighting
{
    static Light[] Lamps() => Sim.Find("Lights").GetComponentsInChildren<Light>(true);

    [Test]
    static void AH01_TheNeonLightsWholeAreas_TubesGlowIntoTheBake_AndProbesCoverTheFloor()
    {
        Room.Build(play: false);
        Light[] lamps = Lamps();
        T.Check(lamps.Length == 11, "one light per neon area, three of them in the garage (" + lamps.Length + ")");
        foreach (Light lamp in lamps)
            T.Check(lamp.range >= 5f && lamp.range <= 6f && lamp.intensity >= 3f, $"{lamp.name}: reaches its whole area ({lamp.range} m, {lamp.intensity})");
        T.Check(Sim.FindAll<Light>().Count(l => l.lightmapBakeType == LightmapBakeType.Mixed) <= 2,
            "live (Mixed) only where it must be: the work light's shadow and the hanging lamp that can be smashed out");

        foreach (MeshRenderer tube in Sim.Find("Neon").GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("Neon") || r.name.StartsWith("Blacklight")))
        {
            T.Check((GameObjectUtility.GetStaticEditorFlags(tube.gameObject) & StaticEditorFlags.ContributeGI) != 0, tube.name + ": takes part in the bake");
            T.Check((tube.sharedMaterial.globalIlluminationFlags & MaterialGlobalIlluminationFlags.BakedEmissive) != 0, tube.name + ": its glow is baked into the room");
        }

        LightProbeGroup group = Sim.FindAll<LightProbeGroup>().Single();
        Vector3[] probes = group.probePositions.Select(p => group.transform.TransformPoint(p)).ToArray();
        foreach (float y in new[] { 0.3f, 1.2f, 2.3f })
            for (float x = -6.5f; x <= 6.5f; x += 1f)
                for (float z = -4.5f; z <= 4.5f; z += 1f)
                    T.Check(probes.Any(p => Mathf.Abs(p.x - x) < 0.01f && Mathf.Abs(p.y - y) < 0.01f && Mathf.Abs(p.z - z) < 0.01f), $"a probe at ({x}, {y}, {z})");
    }

    [Test]
    static void AH02_TheBakeSetup_IsSharperWithShadowmask_AndAnOld4_2SetupIsRewritten_ButAnEditedOneIsKept()
    {
        LightingSettings bake = RoomLook.Lighting();
        CheckSharp(bake, "a new setup");
        bake.mixedBakeMode = MixedLightingMode.IndirectOnly; bake.lightmapResolution = 16f; bake.lightmapMaxSize = 1024; // 4.2's
        T.Check(RoomLook.Lighting() == bake, "the same file");
        CheckSharp(bake, "a 4.2 setup");
        bake.lightmapResolution = 25f; // the owner's own choice
        RoomLook.Lighting();
        T.Near(bake.lightmapResolution, 25f, 1e-6f, "an edited setup is left alone");
    }

    static void CheckSharp(LightingSettings bake, string which)
    {
        T.Check(bake.mixedBakeMode == MixedLightingMode.Shadowmask, which + ": Shadowmask (the work light's shadow is baked for the still room)");
        T.Check(bake.lightmapResolution >= 40f && bake.lightmapMaxSize == 2048, which + ": 40 texels a metre, 2048 maps");
        T.Check(bake.ao && bake.lightmapCompression == LightmapCompression.HighQuality, which + ": contact shadows, high quality compression");
    }

    [Test]
    static void AH03_BuildingTheRoom_StartsTheBake_ReflectionsFollowIt_AndAFailedBakeLeavesItLitLive()
    {
        Room.Build(play: false);
        T.Check(FakeProject.BakesStarted == 1 && Lightmapping.isRunning, "building the room starts the lighting bake");
        T.Check(Lamps().All(l => l.lightmapBakeType == LightmapBakeType.Baked), "the neon is baked");
        Sim.Warnings.Clear();
        FakeProject.FinishBake(false); // cancelled, or no GPU and the CPU gave up
        T.Check(Lamps().All(l => l.lightmapBakeType == LightmapBakeType.Realtime && l.range <= RoomBake.LiveRange),
            "not baked: the neon lights the room live instead (at its short range), so it is never dark");
        T.Check(Sim.Warnings.Count(w => w.Contains("Bake Lighting")) == 1 && Sim.Errors.Count == 0, "one warning saying how to bake, no error");

        int probesBefore = FakeProject.ProbeBakes.Count, scenesBefore = FakeProject.SavedScenes.Count;
        T.Check(RoomBake.Start(), "Tools > Rage Room > Bake Lighting starts another");
        T.Check(Lamps().All(l => l.lightmapBakeType == LightmapBakeType.Baked && l.range == RoomBake.BakedRange), "baked again, at full reach");
        FakeProject.FinishBake(true);
        T.Check(FakeProject.ProbeBakes.Count == probesBefore + 2, "when it is done the reflections are taken again, with the baked light in them");
        T.Check(FakeProject.SavedScenes.Count > scenesBefore && FakeProject.SavedScenes.Last() == TestRoomBuilder.ScenePath, "and the room is saved");

        RoomBake.Start();
        FakeProject.FinishBake(false);
        T.Check(Lamps().All(l => l.lightmapBakeType == LightmapBakeType.Baked), "a later bake cancelled: the earlier one still lights the room");
        T.Check(Sim.Errors.Count == 0, "no errors");

        RoomBake.Start();
        T.Check(!RoomBake.Start(), "one bake at a time");
    }
}
