using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>A thrown thing and what it hits feel one blow (Newton's third law); each breaks by its own strength.</summary>
static class AL_Throws
{
    /// <summary>One full-power throw (60 J, capped at 24 m/s) of `striker` into `target`: both get the same collision.
    /// Returns how damaged each is afterwards (0..1).</summary>
    internal static (float striker, float target, float speed, string sg, string tg) Throw(string striker, string target)
    {
        Room.Build();
        Breakable s = Room.Get(striker), t = Room.Get(target);
        Rigidbody sb = s.GetComponent<Rigidbody>();
        Rigidbody tb = t.GetComponent<Rigidbody>();
        float speed = ThrowPhysics.SpeedForEnergy(sb.mass, ThrowPhysics.ThrowEnergy, ThrowPhysics.SpeedCap);
        Vector3 dir = Vector3.forward;
        Vector3 point = Room.CenterOf(t) - dir * 0.05f;
        float tm = tb == null || tb.isKinematic ? float.PositiveInfinity : tb.mass;
        float reduced = float.IsPositiveInfinity(tm) ? sb.mass : sb.mass * tm / (sb.mass + tm);
        float j = reduced * speed;
        Collider tc = t.GetComponentsInChildren<Collider>().Where(k => k.enabled).OrderBy(k => (k.bounds.center - point).sqrMagnitude).First();
        // The thrown thing arrives: its leading face is at the contact point.
        Vector3 sCentre = Room.CenterOf(s);
        float half = s.GetComponentsInChildren<Collider>().Where(k => k.enabled).Select(k => k.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; }).extents.z;
        s.transform.position += (point - dir * half) - sCentre;
        Sim.Step();
        Collider sc = s.GetComponentsInChildren<Collider>().Where(k => k.enabled).OrderBy(k => (k.bounds.center - point).sqrMagnitude).First();
        FakePhysics.SendCollisionEnter(tc, sc, point, dir, dir * speed, dir * j);
        FakePhysics.SendCollisionEnter(sc, tc, point, -dir, -dir * speed, -dir * j);
        Sim.Run(0.1f);
        string G(Breakable x) => x.Solver == null ? (x.IsBroken ? "broken" : "whole") : $"{x.Solver.GroupCount}/{x.Solver.PieceCount} parts";
        return (s.Damage01, t.Damage01, speed, G(s), G(t));
    }

    static int PartsAfterDrop(string item, float height)
    {
        Room.Build();
        Breakable b = Room.Get(item);
        FakePhysics.Drop(b.GetComponent<Rigidbody>(), Sim.Find("Floor (concrete)").GetComponent<Collider>(), height);
        Sim.Run(0.1f);
        return b.Solver.GroupCount;
    }

    [Test]
    static void AL01_DroppedCrockery_BreaksIntoAFewBigPiecesFromLow_AndManyOnlyFromHigh()
    {
        // Real life: a plate off a table cracks or breaks in two; thrown down hard it shatters.
        // Breaking a bond spends the energy it took (crack arrest), so pieces grow with the blow, not all at once.
        float[] heights = { 0.3f, 0.6f, 1f, 1.5f, 2.5f, 4f };
        foreach (string item in new[] { "Dinner Plate", "Coffee Mug" })
        {
            int[] parts = heights.Select(h => PartsAfterDrop(item, h)).ToArray();
            Console.WriteLine($"{item}: {string.Join(", ", parts)} parts from {string.Join(", ", heights)} m");
            for (int k = 1; k < parts.Length; k++)
                T.Check(parts[k] >= parts[k - 1], $"{item}: more height never means fewer pieces ({string.Join(",", parts)})");
            T.Check(parts[1] <= 6, $"{item} from 0.6 m: a few pieces at most ({parts[1]})");
            T.Check(parts[5] >= 15, $"{item} from 4 m: shattered ({parts[5]})");
        }
        int plate1m = PartsAfterDrop("Dinner Plate", 1f);
        T.Check(plate1m >= 2 && plate1m <= 12, $"a plate off a 1 m table breaks into a handful of pieces ({plate1m})");
    }
}
