using System.Linq;
using FakeUnity;
using UnityEngine;

/// <summary>4.3 props: what the player sees is modelled, not a stand-in shape. (The triangle, texture and texel bars
/// are checked on the real FBX files by Tools/ContentGen/blender/quality_gate.py; this harness holds stand-in meshes.)</summary>
static class AI_Props
{
    static readonly string[] Primitives = { "Cube", "Cylinder", "Sphere", "Capsule", "Quad", "Plane" };

    // Effect cards and thin room hardware, where a Unity primitive is the right shape: a neon tube is a cylinder.
    static readonly string[] Allowed = { "Neon", "Blacklight", "Bracket", "Cage", "Cable", "Wire", "LED", "Glow on the wall", "Spray paint", "Pool Caustics" };

    [Test]
    static void AI01_NoPrimitiveShape_IsVisibleInTheRoom_ExceptTubesWiresAndEffectCards()
    {
        Room.Build(play: false);
        var offenders = Sim.FindAll<MeshRenderer>()
            .Where(r => r.enabled && r.gameObject.activeInHierarchy && r.GetComponentInParent<Camera>() == null)
            .Select(r => (r, f: r.GetComponent<MeshFilter>()))
            .Where(x => x.f != null && x.f.sharedMesh != null && Primitives.Contains(x.f.sharedMesh.name))
            .Where(x => !Allowed.Any(a => x.r.name.StartsWith(a)))
            .Select(x => $"{x.r.name} ({x.f.sharedMesh.name})").ToList();
        T.Check(offenders.Count == 0, "stand-in shapes in view: " + string.Join(", ", offenders.Take(10)));
        T.Check(Sim.FindAll<MeshRenderer>().Count(r => r.name.StartsWith("Neon")) >= 6, "and the check saw the room (its neon tubes)");
    }
}
