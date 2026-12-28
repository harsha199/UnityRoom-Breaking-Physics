using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    public class FlungAndResetTests
    {
        const float FastestPiece = 45f; // m/s: a bat sends vase pieces off at up to 39

        /// <summary>Test 8: a hanging bulb broke and a 0.00 kg piece of it went on to do $3,120 of damage.</summary>
        [UnityTest]
        public IEnumerator ABulbHitByAHeavyThing_ThrowsNoPieceAbsurdlyFast([Values(5f, 30f)] float impulse)
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);
            var bulbs = Object.FindObjectsByType<HangingRope>(FindObjectsSortMode.None)
                .Select(r => r.GetComponent<Breakable>()).Where(b => b != null && b.itemId.Contains("bulb")).ToArray();
            Assert.IsNotEmpty(bulbs, "no hanging bulb in the room");
            float fastest = 0f;
            foreach (Breakable bulb in bulbs)
                bulb.ApplyImpact(new ImpactInfo
                {
                    point = bulb.GetComponentInChildren<Renderer>().bounds.center + Vector3.left * 0.03f, normal = Vector3.left,
                    impulse = Vector3.right * impulse, damageImpulse = impulse,
                });
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                yield return null;
                foreach (Rigidbody body in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
                    if (!body.isKinematic) fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
            }
            Debug.Log($"FLUNG impulse={impulse}: fastest piece {fastest:F0} m/s, bulbs broken {bulbs.Count(b => b.IsBroken)}/{bulbs.Length}");
            Assert.Less(fastest, FastestPiece);
        }

        /// <summary>Test 8: after the sofa broke, Reset room left its cushions loose and they slid off.</summary>
        [UnityTest]
        public IEnumerator AfterReset_TheSofaSeatsAreFixedOnAgain()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);
            var seats = Object.FindObjectsByType<SoftSurface>(FindObjectsSortMode.None).Where(s => s.attachTo != null).ToArray();
            Assert.IsNotEmpty(seats, "no seat riding a frame");
            var was = seats.Select(s => s.GetComponentInParent<Rigidbody>().position).ToArray();
            foreach (SoftSurface seat in seats)
                if (!seat.attachTo.IsBroken)
                    seat.attachTo.Break(new ImpactInfo
                    {
                        point = seat.attachTo.GetComponentInChildren<Renderer>().bounds.center, normal = Vector3.up,
                        impulse = Vector3.down * 5f, damageImpulse = 2000f,
                    });
            yield return new WaitForSeconds(1.5f);
            foreach (SoftSurface seat in seats) Assert.IsTrue(seat.attachTo.IsBroken, "the frame did not break");
            RoomReset.Run();
            yield return new WaitForSeconds(3f);
            for (int i = 0; i < seats.Length; i++)
            {
                Rigidbody body = seats[i].GetComponentInParent<Rigidbody>();
                float moved = Vector3.Distance(body.position, was[i]);
                Debug.Log($"SEAT {seats[i].name}: {moved * 100f:F0} cm from its place, joint={body.GetComponent<FixedJoint>() != null}");
                Assert.IsNotNull(body.GetComponent<FixedJoint>(), "not fixed to the frame");
                Assert.Less(moved, 0.05f, "not where it started");
            }
        }
    }
}
