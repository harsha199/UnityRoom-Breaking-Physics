using FakeUnity;
using RageRoom;

static class I_Release
{
    [Test]
    static void I04_EachRelease_RaisesTheLastNumberOfTheVersion()
    {
        T.Check(ReleaseVersion.Next("0.1.0") == "0.1.1", "0.1.0 gives 0.1.1");
        T.Check(ReleaseVersion.Next("0.1.9") == "0.1.10", "it counts past nine");
        T.Check(ReleaseVersion.NextBuild("0") == "1" && ReleaseVersion.NextBuild("") == "1", "the iPhone build number counts too");
    }
}
