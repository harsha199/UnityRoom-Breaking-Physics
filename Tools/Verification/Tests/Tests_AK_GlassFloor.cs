using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

// The walk-on glass floor panel: 1 x 1 m of 10 mm glass on a steel ring. What lands on it hard enough cracks it
// where it landed; more hits grow and add cracks; enough of them bring it down into the frame.
static class AK_GlassFloor
{
    static Breakable Panel() => Room.Get("Glass Floor");

    static Rigidbody Drop(string weapon, Vector3 at, float height, float downSpeed)
    {
        ThrowablePool pool = Sim.FindAll<ThrowablePool>().Single();
        WeaponDef def = Room.Arsenal.weapons[Room.Arsenal.IndexOf(weapon)];
        return pool.Spawn(def, at + Vector3.up * height, new Vector3(0f, -downSpeed, 0f), Vector3.zero);
    }

    /// <summary>What the physics engine reports when `r` lands on the panel at `point` at `speed` and stops.</summary>
    internal static void Land(Breakable panel, Rigidbody r, Vector3 point, float speed)
    {
        Collider target = panel.GetComponentsInChildren<Collider>().Where(k => k.enabled)
            .OrderBy(k => (k.bounds.center - point).sqrMagnitude).First();
        Collider striker = r.GetComponentInChildren<Collider>();
        FakePhysics.SendCollisionEnter(target, striker, point, Vector3.down, Vector3.down * speed, Vector3.down * (r.mass * speed));
        r.linearVelocity = Vector3.zero;
    }

    [Test]
    static void AK01_AStoneChipsTheGlassFloor_ABowlingBallCracksIt_WhereItLands_AndAFewHeavyHitsBreakIt()
    {
        Room.Build();
        Breakable panel = Panel();
        Vector3 c = Room.CenterOf(panel);
        Sim.Run(1f);
        T.Check(!panel.IsBroken && panel.CrackCount == 0, "standing there, it holds without a mark");

        // A stone thrown at 15 m/s: a small crack right where it landed, and the panel holds.
        Vector3 spot = c + new Vector3(0.25f, 0.005f, -0.2f);
        Rigidbody stone = Drop("stones", spot, 0.3f, 15f);
        Land(panel, stone, spot, 15.2f);
        Sim.Run(0.3f);
        T.Check(!panel.IsBroken, "a thrown stone doesn't break it");
        T.Check(panel.CrackCount == 1, $"but leaves a crack ({panel.CrackCount})");
        Transform crack = panel.GetComponentsInChildren<Transform>().First(t => t.name.StartsWith("Crack"));
        T.Check(Vector3.Distance(crack.position, spot) < 0.03f, $"exactly where it landed ({Vector3.Distance(crack.position, spot) * 100f:F1} cm off)");
        float small = crack.localScale.x;
        stone.gameObject.SetActive(false);

        // A bowling ball heaved onto it (6.3 m/s): a bigger crack where it lands; it still holds.
        Vector3 there = c + new Vector3(-0.1f, 0.005f, 0.1f);
        Rigidbody ball = Drop("bowling_ball", there, 1.2f, 4f);
        Land(panel, ball, there, 6.3f);
        Sim.Run(0.3f);
        T.Check(!panel.IsBroken, "one heaved bowling ball cracks it but it holds");
        T.Check(panel.CrackCount == 2, $"a second crack, where the ball landed ({panel.CrackCount})");
        Transform big = panel.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Crack")).OrderBy(t => Vector3.Distance(t.position, there)).First();
        T.Check(Vector3.Distance(big.position, there) < 0.03f, "at the ball's landing spot");
        T.Check(big.localScale.x > small, $"bigger than the stone's ({big.localScale.x:F3} vs {small:F3})");

        // More heavy hits on that spot: the crack grows, and within a few the glass gives way.
        int hits = 1;
        float grown = big.localScale.x;
        while (!panel.IsBroken && hits < 6)
        {
            Land(panel, ball, there + new Vector3(0.01f, 0f, 0f), 6.3f);
            Sim.Run(0.3f);
            hits++;
            if (!panel.IsBroken) { T.Check(big.localScale.x >= grown, "the crack grows with each hit"); grown = big.localScale.x; }
        }
        T.Check(panel.IsBroken, $"it gives way after a few heavy hits ({hits})");
        T.Check(hits >= 2 && hits <= 4, $"not the first, but within four ({hits})");
        T.Check(panel.CrackCount == 0, "and the crack marks go with the intact glass");
    }
}
