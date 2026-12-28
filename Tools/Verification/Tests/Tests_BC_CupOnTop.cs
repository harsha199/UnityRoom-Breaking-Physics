using FakeUnity;
using RageRoom;
using UnityEngine;

// Test 16: a sledgehammer that came down on the cup on the desk stopped dead there and left the desk unmarked.
static class BC_CupOnTop
{
    [Test]
    static void BC01_ASledgehammerGoesThroughALooseCupToWhatItStandsOn()
    {
        Room.Build();
        Breakable bust = Room.Get("Marble Bust");
        var cup = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cup.name = "Loose cup";
        cup.transform.localScale = new Vector3(0.09f, 0.1f, 0.09f);
        cup.transform.position = Room.TopOf(bust) + Vector3.up * 0.051f;
        cup.AddComponent<Rigidbody>().mass = 0.25f;
        Sim.Step();
        Room.StandAndAim(Room.TopOf(cup.GetComponent<Collider>()), 0.9f);
        Room.Equip("sledgehammer_01");
        Room.SwingOnce(1.5f);
        T.Check(Room.Hits.Exists(h => h.collider.gameObject == cup), "the hammer reaches the cup");
        T.Check(Room.WasHit(bust), "and goes on to what the cup stands on");
    }
}
