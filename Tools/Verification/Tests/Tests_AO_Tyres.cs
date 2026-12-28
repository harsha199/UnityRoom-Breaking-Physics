using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>
/// The SUV's tyres go flat: a blade at once, blunt weapons after a few blows, thrown stones never. The hub comes down,
/// the rubber lies on the floor, and the body sinks and leans toward the flat corners.
/// </summary>
static class AO_Tyres
{
    static VehicleSag Sag() => Sim.FindAll<VehicleSag>().Single();

    /// <summary>The wheel at a corner: the car faces -x, so the front is the low x and its left side is -z.</summary>
    static VehicleTyre Tyre(bool front, bool left)
        => Sag().tyres.Single(t => (t.Hub.x < 10.3f) == front && (t.Hub.z < 0f) == left);

    /// <summary>A point low on the tyre's outer face.</summary>
    static Vector3 Rubber(VehicleTyre t) => new Vector3(t.Hub.x, t.Hub.y - 0.4f, t.Hub.z + Mathf.Sign(t.Hub.z) * 0.09f);

    static Transform Part(string name) => Sag().body.Single(p => p.name == name);

    static float Lowest(VehicleTyre t, out int touching, out float top)
    {
        MeshFilter f = t.GetComponentInChildren<MeshFilter>();
        Vector3[] v = f.sharedMesh.vertices.Select(p => f.transform.TransformPoint(p)).ToArray();
        float low = v.Min(p => p.y);
        touching = v.Count(p => p.y < low + 0.001f);
        top = v.Max(p => p.y);
        return low;
    }

    static void Flatten(params VehicleTyre[] tyres)
    {
        foreach (VehicleTyre t in tyres) T.Check(t.Strike(Rubber(t), 20f, true), "a blade punctures it");
        Sim.Run(5f);
    }

    static void Ready()
    {
        Room.Build();
        Sim.Run(0.5f);
    }

    [Test]
    static void AO01_TheRoomBuilder_StandsTheCarOnFourTyres()
    {
        Ready();
        VehicleSag sag = Sag();
        T.Check(sag.name == "SUV Frame", "the frame carries the sag");
        T.Check(sag.tyres.Length == 4 && sag.tyres.All(t => t != null && t.name.StartsWith("SUV Wheel")), "four wheels, each with a tyre");
        T.Check(sag.tyres.All(t => t.hiss != null && t.hiss.HasClips), "each has its hiss");
        T.Check(sag.body.Length >= 30, $"the frame and its parts ride on them ({sag.body.Length})");
        T.Check(sag.body.All(p => p.name.StartsWith("SUV ") && !p.name.StartsWith("SUV Wheel")), "only the car's own parts, no wheels");
        T.Near(sag.tyres[0].FlatDrop, 0.14f, 0.01f, "a flat lets a 0.5 m tyre on a 0.3 m rim down 14 cm");
    }

    [Test]
    static void AO02_ABladeSwungAtATyre_FlattensItInOneHit()
    {
        foreach (string blade in new[] { "antique_katana_01", "chef_knife" })
        {
            Ready();
            VehicleTyre t = Tyre(true, true);
            Room.Equip(blade);
            // a short knife is aimed off to one side of the hub, so its point meets rubber and not the rim
            Room.StandAndAim(Rubber(t) + (blade.Contains("knife") ? new Vector3(0.3f, 0f, 0f) : Vector3.zero), blade.Contains("knife") ? 0.7f : 0.9f);
            Room.SwingOnce(0.6f);
            T.Check(t.Punctured, $"{blade}: one swing at the rubber lets the air out (hit {string.Join(", ", Room.Hits.Select(h => h.collider.name + " " + h.point))})");
            T.Check(Sag().tyres.Count(x => x.Punctured) == 1, "only that one");
        }
    }

    [Test]
    static void AO03_BluntWeapons_TakeAFewSwings()
    {
        foreach (string id in new[] { "baseball_bat", "sledgehammer_01" })
        {
            Ready();
            VehicleTyre t = Tyre(true, true);
            Room.Equip(id);
            Room.StandAndAim(Rubber(t), 0.9f);
            int swings = 0;
            var felt = new System.Collections.Generic.List<float>();
            while (!t.Punctured && swings < 10)
            {
                Room.SwingOnce(1f);
                swings++;
                felt.AddRange(Room.Hits.Select(h => h.impulse));
            }
            T.Note($"{id}: flat after {swings} swings (blows {string.Join(", ", felt.Select(f => f.ToString("F0")))} N·s)");
            T.Check(t.Punctured && swings >= 2 && swings <= 6, $"{id}: a few full swings burst a tyre ({swings}, {t.Punctured})");
            T.Check(t.GetComponent<Breakable>().Body.isKinematic, $"{id}: and the wheel is still on the car");
        }
    }

    [Test]
    static void AO04_TheRim_ATap_AndAThrownStone_PunctureNothing()
    {
        Ready();
        VehicleTyre t = Tyre(true, true);
        Vector3 rim = t.Hub + new Vector3(0.1f, 0.05f, -0.1f);
        for (int i = 0; i < 6; i++) { T.Check(!t.Strike(rim, 40f, i % 2 == 0), "the rim is metal"); Sim.Run(0.3f); }
        for (int i = 0; i < 30; i++) { t.Strike(Rubber(t), 3f, false); Sim.Run(0.3f); }
        Breakable wheel = t.GetComponent<Breakable>();
        for (int i = 0; i < 15; i++)
        {
            wheel.ApplyImpact(new ImpactInfo { point = Rubber(t), normal = Vector3.back, damageImpulse = 6f, peakFactor = 1f, approachSpeed = 14f, source = ImpactSource.Environment });
            Sim.Run(0.3f);
        }
        T.Check(!t.Punctured && !Sag().Moving && t.Drop == 0f, "the tyre is still up");
    }

    [Test]
    static void AO05_ItGoesDownQuicklyButNotAtOnce_AndSquashesOnTheFloor()
    {
        Ready();
        VehicleTyre t = Tyre(true, true);
        Lowest(t, out _, out float topBefore);
        Mesh original = t.GetComponentInChildren<MeshFilter>().sharedMesh;
        Vector3 wheelAt = t.transform.position;
        T.Check(t.Strike(Rubber(t), 20f, true), "punctured");
        Sim.Run(0.3f);
        float early = t.Drop;
        T.Check(early > 0.02f && early < t.FlatDrop * 0.6f, $"part way after 0.3 s ({early:F3} m)");
        Sim.Run(3f);
        T.Check(t.IsFlat, "flat");
        float low = Lowest(t, out int touching, out float top);
        T.Near(low, 0f, 0.01f, "the rubber rests on the floor, not in it");
        T.Check(touching >= 8, $"with a flat patch, not a point ({touching} vertices down)");
        T.Near(top, topBefore - t.FlatDrop, 0.005f, "the top of the wheel came down with the hub");
        T.Check(t.GetComponentInChildren<MeshFilter>().sharedMesh != original, "a copy of the mesh is bent, not the model");
        T.Check((t.transform.position - wheelAt).sqrMagnitude < 1e-8f, "the wheel's own transform stays (its pieces still fit)");
        Physics.SyncTransforms();
        T.Near(t.GetComponentInChildren<Collider>().bounds.max.y, top, 0.02f, "the collider is the flat tyre too");
    }

    [Test]
    static void AO06_TheBodySinksAndLeans_TowardTheFlats()
    {
        Ready();
        Transform hood = Part("SUV Hood"), tail = Part("SUV Tailgate"), left = Part("SUV Front Door"), right = Part("SUV Front Door (right)"), frame = Part("SUV Frame");
        float h0 = hood.position.y, t0 = tail.position.y, l0 = left.position.y, r0 = right.position.y, f0 = frame.position.y;

        Flatten(Tyre(true, true));
        T.Check(hood.position.y < h0 - 0.02f, $"the front drops ({h0 - hood.position.y:F3})");
        T.Check(l0 - left.position.y > r0 - right.position.y + 0.02f, "and more on the flat side");
        float tilt = Quaternion.Angle(frame.rotation, Quaternion.Euler(0f, 270f, 0f));
        T.Check(tilt > 1f && tilt < 5f, $"one flat leans the car a little ({tilt:F1} degrees)");
        float one = f0 - frame.position.y;
        T.Check(!Sag().Moving, "and it has settled");

        Flatten(Tyre(true, false));
        T.Check(h0 - hood.position.y > 0.09f && t0 - tail.position.y < 0.04f, $"two front flats nose it down ({h0 - hood.position.y:F3} front, {t0 - tail.position.y:F3} back)");
        T.Near(l0 - left.position.y, r0 - right.position.y, 0.01f, "without a roll");

        Flatten(Tyre(false, true), Tyre(false, false));
        float d = Tyre(true, true).FlatDrop;
        T.Near(Quaternion.Angle(frame.rotation, Quaternion.Euler(0f, 270f, 0f)), 0f, 0.1f, "all four flat sits level");
        T.Near(f0 - frame.position.y, d, 0.005f, "and low by the whole drop");
        T.Near(h0 - hood.position.y, d, 0.005f, "the hood too");
        T.Check(f0 - frame.position.y > one + 0.05f, "more flats, more sag");
    }

    [Test]
    static void AO07_WhatWasTornOff_StaysWhereItFell_AndResetPumpsThemUp()
    {
        Ready();
        Breakable bumper = Room.Get("SUV Bumper");
        bumper.Body.isKinematic = true;
        Transform mirror = Part("SUV Mirror");
        Rigidbody torn = mirror.GetComponent<Rigidbody>();
        torn.isKinematic = false;
        Sim.Run(2f);
        Vector3 fallen = mirror.position, hood = Part("SUV Hood").position, frame = Part("SUV Frame").position;
        VehicleTyre t = Tyre(true, true);
        Mesh original = t.GetComponentInChildren<MeshFilter>().sharedMesh;
        Flatten(t, Tyre(false, false));
        T.Check((mirror.position - fallen).magnitude < 0.01f, "a torn-off part is left alone");

        RoomReset.Run();
        Sim.Run(0.5f);
        T.Check(!t.Punctured && t.Drop == 0f && t.GetComponentInChildren<MeshFilter>().sharedMesh == original, "the tyre is whole again");
        T.Check((Part("SUV Hood").position - hood).magnitude < 0.001f && (Part("SUV Frame").position - frame).magnitude < 0.001f, "and the car stands level");
        T.Check(t.Strike(Rubber(t), 20f, true), "and can be punctured again");
    }

    [Test]
    static void AO08_SettlingAndStriking_AllocateNothing()
    {
        Ready();
        VehicleTyre a = Tyre(true, true), b = Tyre(false, true);
        T.Check(a.Strike(Rubber(a), 20f, true), "punctured");
        Sim.Run(0.5f);
        VehicleSag sag = Sag();
        var update = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), sag, typeof(VehicleSag).GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance));
        var bend = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), a, typeof(VehicleTyre).GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance));
        update(); bend();
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 20; k++) { b.Strike(Rubber(b), 3f, false); update(); }
        long striking = System.GC.GetAllocatedBytesForCurrentThread() - before;
        T.Check(striking == 0, $"the body's frames and a blow allocate nothing ({striking} bytes)");
        // the stand-in Mesh copies what it is given (Unity doesn't), so the bend is measured less those copies
        long engine = 0;
        foreach (MeshFilter filter in a.GetComponentsInChildren<MeshFilter>(true)) // what is drawn, and the hull
        {
            Mesh mesh = filter.sharedMesh;
            Vector3[] copy = mesh.vertices;
            before = System.GC.GetAllocatedBytesForCurrentThread();
            mesh.vertices = copy;
            engine += System.GC.GetAllocatedBytesForCurrentThread() - before;
        }
        before = System.GC.GetAllocatedBytesForCurrentThread();
        bend();
        long bending = System.GC.GetAllocatedBytesForCurrentThread() - before;
        T.Check(bending <= engine, $"bending allocates nothing of its own ({bending} bytes, the engine's copy {engine})");
    }
}
