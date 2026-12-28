using System.IO;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

// Test 14: one light blow at the middle of the desk top broke the whole 90 kg desk. The blow fell between the middles
// of its few big pieces, so hardly any material was counted as taking it, and the stress came out enormous.
static class BB_BigPieces
{
    static BondSolver Desk()
    {
        Room.Build(play: false);
        RageRoomSetup.EnsureFolder("Assets/_Tests");
        BreakGraph graph = BreakGraphImporter.EnsureGraph(Path.Combine(FakeProject.KitRoot, "Assets/Models/Modelled/wd_desk/wd_desk.break.json"),
            "Assets/_Tests/desk_Graph.asset", out string error);
        T.Check(graph != null, "the desk's break graph: " + error);
        BreakableMaterialProfile wood = RageRoom.EditorTools.DefaultContent.Profile("Wood_Heavy");
        var solver = new BondSolver(graph, GlueParams.From(wood, 1f, wood.crackArrest));
        solver.SetMaterialVolume(90f / MaterialTable.Density(graph.material));
        return solver;
    }

    [Test]
    static void BB01_ASoftBlowOnTheDeskTopOnlyChipsIt()
    {
        foreach (float blow in new[] { 8f, 20f, 39f, 80f }) // 80: a fast bat at the glue (peakFactor)
            foreach (float x in new[] { 0f, 0.5f, 1.2f })
            {
                BondSolver desk = Desk();
                desk.ApplyHit(new Vector3(x, 0.83f, 0f), blow, 0.04f, -1, desk.Glue.falloff, soft: true);
                T.Check(desk.GroupCount <= 4, $"at x {x}: one blow of {blow} left {desk.GroupCount} parts");
            }
    }

    [Test]
    static void BB02_AnItemWithoutThatRuleBreaksAsBefore()
    {
        BondSolver desk = Desk();
        desk.ApplyHit(new Vector3(0f, 0.83f, 0f), 43f, 0.04f);
        T.Check(desk.GroupCount >= 12, $"one blow of 43 left only {desk.GroupCount} parts");
    }
}
