using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>The jointed wooden chair: parts held together by joints that snap when a blow is too much for them.</summary>
static class E_Assembly
{
    /// <summary>§6.10: the room's chairs are glued graphs now, so each of these tests builds its own jointed chair, in the clear middle of the room.</summary>
    public static void BuildWithChair()
    {
        Room.Build(play: false);
        Fixtures.MakeJointedChair(new Vector3(0f, 0f, 0.4f), Quaternion.Euler(0f, 200f, 0f));
        Room.Play();
    }

    static Rigidbody Part(string name) => Sim.Find(name).GetComponent<Rigidbody>();

    [Test]
    static void E01_Chair_KnowsHowMuchMassIsBehindEachPart()
    {
        BuildWithChair();
        Assembly chair = Sim.FindAll<Assembly>().Single();
        T.Check(chair.IntactJoints == 5, "five joints hold the chair together");
        T.Near(chair.ConnectedMass(Part("Leg 1")), 5.0f, 0.01f, "a leg is braced by the whole 5 kg chair");
        T.Near(chair.ConnectedMass(Part("Seat")), 5.0f, 0.01f, "so is the seat");
        foreach (FixedJoint joint in Sim.FindAll<FixedJoint>())
        {
            // §6.12 physics step 1/90: the budget is a 30 N·s impulse per step, so the force follows the step
            T.Near(joint.breakForce, 15f * 2f / Time.fixedDeltaTime, 1f, "joints get a finite break force for falls (N)");
            T.Check(joint.GetComponent<AssemblyPart>() != null, "each jointed part reports joint breaks to the assembly");
        }

        // bolting the seat down makes everything attached to it immovable
        Part("Seat").isKinematic = true;
        T.Check(float.IsPositiveInfinity(chair.ConnectedMass(Part("Leg 1"))), "a leg joined to a bolted-down seat is braced by something immovable");
    }

    [Test]
    static void E02_Chair_GentleHitShovesIt_HardHitSnapsThePartOff()
    {
        BuildWithChair();
        Assembly chair = Sim.FindAll<Assembly>().Single();
        Rigidbody back = Part("Backrest"), seat = Part("Seat");
        Collider backCollider = back.GetComponent<Collider>();
        var detached = new List<Rigidbody>();
        chair.PartDetached += (a, body) => detached.Add(body);

        Room.StandAndAim(Room.CenterOf(back), 1.1f);
        Room.SwingOnce(0f); // a tap
        T.Check(Room.Hits.Any(h => h.collider == backCollider), "a tap reaches the backrest");
        MeleeHit tap = Room.Hits.First(h => h.collider == backCollider);
        T.Check(!tap.snappedOff && chair.IntactJoints == 5 && detached.Count == 0, "a tap leaves the chair in one piece");
        T.Check(back.linearVelocity.magnitude > 0.1f, "but it does shove it");

        BuildWithChair();
        chair = Sim.FindAll<Assembly>().Single();
        back = Part("Backrest"); seat = Part("Seat");
        backCollider = back.GetComponent<Collider>();
        detached.Clear();
        chair.PartDetached += (a, body) => detached.Add(body);
        Room.StandAndAim(Room.CenterOf(back), 1.1f);
        Room.SwingOnce(1f); // full swing
        T.Check(Room.Hits.Any(h => h.collider == backCollider), "a full swing reaches the backrest");
        MeleeHit hard = Room.Hits.First(h => h.collider == backCollider);
        T.Check(hard.snappedOff, $"a full swing snaps the backrest off ({hard.impulse:F1} Ns on the freed part)");
        T.Check(chair.IntactJoints == 4 && detached.Count == 1 && detached[0] == back, "one joint is gone and the assembly announced which part came off");
        T.Near(chair.ConnectedMass(back), 1.2f, 0.01f, "the backrest is now a loose 1.2 kg board");
        T.Near(chair.ConnectedMass(seat), 3.8f, 0.01f, "and the rest of the chair is 3.8 kg");
        T.Check(back.linearVelocity.magnitude > 3f, $"the loose backrest is knocked away ({back.linearVelocity.magnitude:F1} m/s)");
        T.Check(seat._impulseReceived.magnitude >= chair.jointStrength - 0.5f, $"the rest of the chair gets at least the shove the joint could carry ({seat._impulseReceived.magnitude:F1} Ns)");
        Sim.Step();
        T.Check(Sim.FindAll<FixedJoint>().Count == 4, "the snapped joint component has been removed");
        T.Note($"tap {tap.impulse:F1} Ns: chair intact. full swing: backrest snapped off and left at {back.linearVelocity.magnitude:F1} m/s");
    }

    [Test]
    static void E03_Chair_SledgehammerOnTheSeat_BringsTheWholeThingDown()
    {
        BuildWithChair();
        Assembly chair = Sim.FindAll<Assembly>().Single();
        Rigidbody seat = Part("Seat");
        Collider seatCollider = seat.GetComponent<Collider>();
        Room.Equip("sledgehammer_01");
        Room.StandAndAim(Room.TopOf(seat), 0.8f, Vector3.left); // from the open side: from the other three sides the head meets the backrest (or the pedestal) first
        Room.SwingOnce(1.6f);
        T.Check(Room.Hits.Any(h => h.collider == seatCollider && h.snappedOff), "the sledgehammer lands on the seat and its joints give way");
        T.Check(chair.IntactJoints == 0, "every joint went through the seat, so the chair falls apart");
        T.Near(chair.ConnectedMass(Part("Leg 3")), 0.45f, 0.01f, "each leg is now on its own");
    }

    [Test]
    static void E04_Chair_JointsBrokenByPhysics_AreReported()
    {
        BuildWithChair();
        Assembly chair = Sim.FindAll<Assembly>().Single();
        var detached = new List<Rigidbody>();
        chair.PartDetached += (a, body) => detached.Add(body);
        FixedJoint joint = Part("Leg 2").GetComponent<FixedJoint>();
        FakePhysics.BreakJoint(joint, 2500f); // what Unity does when a fall overloads a joint
        T.Check(detached.Count == 1 && detached[0] == Part("Leg 2"), "the assembly hears about a joint the physics engine broke");
        T.Check(chair.IntactJoints == 4, "and stops counting it");
        T.Near(chair.ConnectedMass(Part("Leg 2")), 0.45f, 0.01f, "the leg is loose");
    }
}
