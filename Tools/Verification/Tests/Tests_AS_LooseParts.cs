using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

// The cup and papers on the writing desk were part of the room's fixed shell, so they hung in the air when the desk broke.
static class AS_LooseParts
{
    /// <summary>One shell mesh holding two boxes, their faces not sharing vertices (as an imported model's don't).</summary>
    static GameObject Shell(params Vector3[] centres)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<MeshFilter>().sharedMesh;
        var mesh = new Mesh
        {
            vertices = centres.SelectMany(c => cube.vertices.Select(v => v * 0.1f + c)).ToArray(),
            triangles = centres.SelectMany((c, i) => cube.triangles.Select(t => t + i * cube.vertices.Length)).ToArray()
        };
        var go = new GameObject("arch_paper");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>();
        return go;
    }

    [Test]
    static void AS01_WhatLiesOnTheDeskBecomesLoose_TheRestStaysInTheRoom()
    {
        Room.Build(play: false);
        var onDesk = new Vector3(0f, 0.9f, 0f);
        var onFloor = new Vector3(2f, 0.05f, 0f);
        GameObject shell = Shell(onDesk, onFloor);
        var desk = new Bounds(new Vector3(0f, 0.95f, 0f), new Vector3(2.6f, 0.3f, 1f));
        var loose = LooseParts.Split(shell, desk, null);
        T.Check(loose.Count == 1, $"{loose.Count} loose things");
        T.Check(Vector3.Distance(loose[0].transform.position, onDesk) < 1e-3f, "it is where it was");
        T.Check(loose[0].GetComponent<Rigidbody>() != null && loose[0].GetComponent<BoxCollider>() != null && loose[0].GetComponent<RealBody>() != null, "it can fall");
        T.Check(loose[0].GetComponent<BoxCollider>().size.y >= 0.02f, "thick enough not to slip through the floor");
        Mesh left = shell.GetComponent<MeshFilter>().sharedMesh;
        T.Check(left.triangles.Length == 36 && left.vertices.All(v => v.x > 1f), "only the floor's box stays in the shell");
    }

    [Test]
    static void AS02_AShellPartWithNothingLeft_IsRemoved()
    {
        Room.Build(play: false);
        GameObject shell = Shell(new Vector3(0f, 0.9f, 0f));
        var loose = LooseParts.Split(shell, new Bounds(new Vector3(0f, 0.95f, 0f), Vector3.one), null);
        T.Check(loose.Count == 1 && shell.GetComponent<MeshFilter>() == null, "no empty mesh left to give a collider");
    }

    /// <summary>Test 15: after the desk broke, Reset room left the papers, scrolls and cup on the floor.</summary>
    [Test]
    static void AS03_ResetPutsAFallenPaperBack()
    {
        Room.Build();
        var onDesk = new Vector3(0f, 0.9f, 0f);
        GameObject loose = LooseParts.Split(Shell(onDesk), new Bounds(new Vector3(0f, 0.95f, 0f), new Vector3(2.6f, 0.3f, 1f)), null)[0];
        Sim.Step();
        loose.transform.position = new Vector3(1f, 0.02f, 1f);
        loose.GetComponent<Rigidbody>().position = loose.transform.position;
        RoomReset.Run();
        T.Check(Vector3.Distance(loose.transform.position, onDesk) < 1e-3f, $"it is back on the desk, not at {loose.transform.position}");
    }
}
