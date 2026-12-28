using RageRoom;

// Walking into a hung bottle: the push once flung it at 9 m/s.
static class Tests_BA_Shove
{
    [Test]
    static void BA01_TheTouchedPointReachesWalkingSpeedNoFaster()
    {
        // a 0.52 kg bottle touched low down moves like 0.15 kg there
        float j = Shove.Impulse(2.8f, 0f, 0.151f, 5f);
        T.Check(System.Math.Abs(j / 0.151f - 2.8f) < 0.001f, "the point leaves at 2.8 m/s, got " + j / 0.151f);
    }

    [Test]
    static void BA02_NothingWhenItAlreadyKeepsAheadOfYouAndNeverMoreThanThePushAllowed()
    {
        T.Check(Shove.Impulse(2.8f, 3f, 0.5f, 5f) == 0f, "already faster");
        T.Check(Shove.Impulse(2.8f, 0f, 9f, 0.4f) == 0.4f, "capped");
    }

    [Test]
    static void BA03_TwoTouchesInOneStepPushOnceEvenWhenTheyAlternate()
    {
        var once = new OncePerStep();
        object a = new object(), b = new object();
        T.Check(once.First(a, 1f) && once.First(b, 1f), "each thing once");
        T.Check(!once.First(a, 1f) && !once.First(b, 1f), "not again in the same step, in any order");
        T.Check(once.First(a, 1.02f), "again in the next step");
    }
}
