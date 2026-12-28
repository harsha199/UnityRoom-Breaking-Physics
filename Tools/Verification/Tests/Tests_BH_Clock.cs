using System;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

// The grandfather clock: its hands show the time, its pendulum swings, it ticks once a second, and it stops when it breaks.
static class BH_Clock
{
    static DateTime s_start;
    static double s_from;

    /// <summary>The clock on a floor, showing <paramref name="time"/> from now on.</summary>
    static RealClock Clock(string time)
    {
        Room.Build(play: false);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.5f, 2f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);
        GameObject item = TestRoomBuilder.PlaceItem("wd_grandfather_clock", null, new Vector3(0f, 0f, 2f), Quaternion.Euler(0f, 130f, 0f), 1f, false, out string problem);
        T.Check(item != null && problem == null, problem);
        item.GetComponent<Rigidbody>().useGravity = false; // the stand-in has no floor contact
        Room.Play();
        SetTo(time);
        Sim.Run(0.1f);
        return Sim.FindAll<RealClock>().Single();
    }

    static void SetTo(string time)
    {
        s_start = DateTime.Parse("2026-12-27 " + time);
        s_from = Time.unscaledTime;
        RealClock.Now = () => s_start.AddSeconds(Time.unscaledTime - s_from);
    }

    [Test] static void BH_ItsGlassIsSeeThrough()
    {
        Room.Build(play: false);
        Material glass = MetalContent.ForPart("Glass_Clear"); // the slot name in the clock's FBX
        T.Check(glass != null && glass.name == "Part_Glass" && glass.GetColor("_BaseColor").a < 0.05f, "the clock's glass wears " + (glass == null ? "its own import" : glass.name));
    }

    [Test] static void BH_ItsBluedHandsStayDark()
    {
        Room.Build(play: false);
        Material hands = MetalContent.ForPart("Steel_Blued"), gears = MetalContent.ForPart("Steel_Polished");
        T.Check(hands != null && hands != gears && hands.GetColor("_BaseColor").maxColorComponent < 0.2f, "blued steel is bright");
    }

    /// <summary>Where a hand points, in degrees clockwise from 12 for somebody in front of the clock, from where its piece has gone.</summary>
    static float Points(RealClock c, int wheel)
    {
        var b = c.GetComponent<Breakable>();
        GearTrain.Wheel w = c.GetComponent<GearTrain>().wheels[wheel];
        Vector3 was = b.graph.pieces[w.piece].centroid, now;
        Fragment piece = Sim.FindAll<Fragment>().FirstOrDefault(f => f.PieceIndex == w.piece && f.isActiveAndEnabled);
        if (piece != null) now = piece.transform.TransformPoint(Quaternion.Inverse(piece.AuthoredRotation) * (was - piece.AuthoredPosition));
        else now = w.part.TransformPoint(InPart(w.part, was));
        Vector3 hand = c.transform.InverseTransformPoint(now) - w.centre;
        return Mathf.Repeat(Mathf.Atan2(-hand.x, hand.y) * Mathf.Rad2Deg, 360f);
    }

    /// <summary>A point of the item as it was modelled, seen from one of its parts: from the prefab, whose hands stand as modelled.</summary>
    static Vector3 InPart(Transform part, Vector3 point)
    {
        ItemBuilder.TryLoad(RealMeshes.ManifestPath("wd_grandfather_clock"), out ModelManifest m, out _);
        GameObject prefab = ItemBuilder.EnsureItem(m, out _, out _);
        Transform same = prefab.GetComponentsInChildren<Transform>(true).Single(t => t.name == part.name);
        return same.InverseTransformPoint(prefab.transform.TransformPoint(point));
    }

    static int Ticks() => FakeMedia.Sounds.Count(s => s.clip.name.StartsWith("Clock_Tick"));

    static void Shows(RealClock c, float hour, float minute, float second, string when)
    {
        T.Near(Mathf.DeltaAngle(hour, Points(c, c.hour)), 0f, 0.3f, when + ": the hour hand");
        T.Near(Mathf.DeltaAngle(minute, Points(c, c.minute)), 0f, 0.3f, when + ": the minute hand");
        T.Near(Mathf.DeltaAngle(second, Points(c, c.second)), 0f, 0.3f, when + ": the second hand");
    }

    [Test]
    static void BH01_ItsHandsShowTheTime_AndItTicksAsItsPendulumPassesTheMiddle()
    {
        RealClock c = Clock("15:20:40.5");
        var train = c.GetComponent<GearTrain>();
        FakeMedia.Sounds.Clear();
        Shows(c, 100.34f, 124.06f, 240f, "20 past 3");
        float left = 0f, right = 0f, atTick = 9f;
        int heard = 0;
        for (int i = 0; i < 600; i++)
        {
            Sim.Run(1f / 60f);
            if (Ticks() > heard) { heard = Ticks(); atTick = Mathf.Max(atTick == 9f ? 0f : atTick, Mathf.Abs(train.BendOf(c.pendulum))); }
            left = Mathf.Min(left, train.BendOf(c.pendulum));
            right = Mathf.Max(right, train.BendOf(c.pendulum));
        }
        T.Check(heard == 10, $"ten ticks in ten seconds: {heard}");
        T.Check(left < -7.3f && right > 7.3f && atTick < 0.9f, $"its pendulum swings from {left:0.0} to {right:0.0} degrees and is at {atTick:0.0} when it ticks");
        Shows(c, 100.42f, 125.06f, 300f, "ten seconds later");
        var at = FakeMedia.Sounds.Last(s => s.clip.name.StartsWith("Clock_Tick")).position;
        T.Check((at - c.transform.position).magnitude < 2f && at.y > 1.5f, "the tick comes from its dial: " + at);
        TimeControl.Paused = true;
        Sim.Run(3f);
        T.Check(Ticks() == heard, "it is quiet behind a menu");
        TimeControl.Paused = false;
    }

    [Test]
    static void BH02_Broken_ItStopsWhereItWas_AndResetSetsItRight()
    {
        RealClock c = Clock("09:05:12.2");
        var b = c.GetComponent<Breakable>();
        Sim.Run(3f);
        float hour = Points(c, c.hour), minute = Points(c, c.minute), second = Points(c, c.second), bend = c.GetComponent<GearTrain>().BendOf(c.pendulum);
        T.Near(second, 90f, 0.3f, "15 seconds");
        FakeMedia.Sounds.Clear();
        b.ApplyImpact(new ImpactInfo { point = c.transform.TransformPoint(new Vector3(0f, 0.3f, 0.15f)), normal = Vector3.up, damageImpulse = 60f, peakFactor = 1f, contactRadius = 0.05f, source = ImpactSource.Tool });
        T.Check(b.Solver != null && b.Solver.GroupCount > 1 && !c.Going, "a blow to its foot knocks something off, and it stops");
        Shows(c, hour, minute, second, "in pieces");
        T.Near(c.GetComponent<GearTrain>().BendOf(c.pendulum), bend, 0.01f, "its pendulum hangs where it was");
        Sim.Run(3f);
        Shows(c, hour, minute, second, "three seconds on");
        T.Check(Ticks() == 0, "and it is quiet");

        SetTo("21:45:30.5");
        b.ResetToStart();
        Sim.Run(0.1f);
        Shows(c, 292.75f, 273.05f, 180f, "reset");
        Sim.Run(3f);
        T.Check(c.Going && Ticks() == 3, "it goes again: " + Ticks());
    }
}
