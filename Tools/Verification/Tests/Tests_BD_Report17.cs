using System.Linq;
using System.Reflection;
using FakeUnity;
using RageRoom;
using UnityEngine;

// Test 17: the white Painted Chair took ten full bat hits, and the crosshair could stay a cross.
static class BD_Report17
{
    [Test]
    static void BD01_ThePaintedChairBreaksWithinSixFullBatHits()
    {
        foreach (float height in new[] { 0.25f, 0.5f, 0.8f })
        {
            X_Calibration.Begin();
            Breakable chair = X_Calibration.Place("painted_wooden_chair_01");
            int hits = 0;
            while (!chair.IsBroken && hits < 10)
            {
                hits++;
                var body = chair.GetComponent<Rigidbody>(); // it stands again, as when you step up to it
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                Vector3 at = X_Calibration.Middle(chair);
                at.y = chair.transform.position.y + height;
                X_Calibration.Swing(X_Calibration.Bat, chair, X_Calibration.Facing(chair, at, Vector3.forward), Vector3.forward);
            }
            T.Check(chair.IsBroken && hits <= 6, $"at {height} m up it took {hits} hits (broken {chair.IsBroken})");
        }
    }

    [Test]
    static void BD02_ACrossTheCanvasDrewBetweenTwoFramesIsStillWiped()
    {
        Room.Build();
        var combat = Sim.FindAll<HudCombat>().Single();
        Sim.Run(0.5f);
        // A hit felt after the HUD's Update, in a frame where it was already due to be redrawn, then a slow frame.
        typeof(HudCombat).GetMethod("OnFelt", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(combat, new object[] { new HitSignal() });
        var drawn = new UnityEngine.UI.VertexHelper();
        T.Check(combat.Populate(drawn).currentVertCount > 4, "the cross is on screen");
        Sim.Run(0.5f, 0.5f);
        int asked = combat.DirtyCount;
        Sim.Step();
        T.Check(combat.DirtyCount > asked, "nothing ever asks for the cross to be wiped");
    }
}
