using RageRoom;
using UnityEngine;

// Pieces that break again and again must not gather speed until they fly across the room.
static class Tests_AZ_SpeedLimit
{
    [Test]
    static void AZ01_SplashNeverThrowsAPartFasterThanTheBlow()
    {
        Vector3 v = SpeedLimit.Splash(new Vector3(13f, 0f, 0f), new Vector3(8f, 0f, 0f), 17f);
        T.Check(v.magnitude < 17.001f && v.magnitude > 16.9f, "13 m/s plus 8 from a 17 m/s blow stops at 17, got " + v.magnitude);
    }

    [Test]
    static void AZ02_BreakingAgainAndAgainGathersNoSpeed()
    {
        var v = new Vector3(10f, 0f, 0f);
        for (int i = 0; i < 20; i++) v = SpeedLimit.Splash(v, v.normalized * (0.45f * v.magnitude), v.magnitude);
        T.Check(v.magnitude < 10.001f, "twenty re-breaks leave it at 10, got " + v.magnitude);
    }

    [Test]
    static void AZ03_AFasterPartKeepsItsSpeed()
    {
        Vector3 v = SpeedLimit.Splash(new Vector3(20f, 0f, 0f), new Vector3(0f, 2f, 0f), 3f);
        T.Check(v.magnitude > 19.9f && v.magnitude < 20.001f, "a soft bump does not slow it, got " + v.magnitude);
    }

    [Test]
    static void AZ04_NothingLeavesFasterThanTheRoomsLimit()
    {
        T.Check(SpeedLimit.Cap(new Vector3(0f, 0f, 120f)).magnitude < BodyAccuracy.MaxSpeed + 0.001f, "capped");
        T.Check(SpeedLimit.Splash(new Vector3(120f, 0f, 0f), Vector3.right, 200f).magnitude < BodyAccuracy.MaxSpeed + 0.001f, "capped in a splash too");
        T.Check(SpeedLimit.Cap(new Vector3(1f, 2f, 3f)) == new Vector3(1f, 2f, 3f), "slow things are untouched");
    }
}
