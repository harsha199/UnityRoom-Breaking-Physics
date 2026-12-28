using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    public class SettledAndShardTests
    {
        /// <summary>Test 13: two book rows were built inside the clock and an arch, and burst apart once woken.</summary>
        [UnityTest]
        public IEnumerator WakingEverythingInTheWoodenRoomOnLow_BreaksNothing()
        {
            GraphicsApplier.Apply(GraphicsLevel.Low, 60);
            SceneManager.LoadScene("WoodenRoom");
            yield return new WaitForSeconds(1.5f);
            RoomReset.Run();
            yield return new WaitForFixedUpdate();
            foreach (var thing in Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None))
                if (thing.Body != null && !thing.Body.isKinematic) thing.Body.WakeUp();
            var loose = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None)
                .Where(b => b.Body != null && !b.Body.isKinematic).Select(b => (thing: b, was: b.transform.position)).ToArray();
            yield return new WaitForSeconds(5f);
            var moved = loose.Where(l => !l.thing.IsBroken && l.was.y > 1.4f && Vector3.Distance(l.thing.transform.position, l.was) > 0.2f)
                .Select(l => $"{l.thing.name} from {l.was:F2} to {l.thing.transform.position:F2}").ToArray();
            var broken = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None)
                .Where(b => b.IsBroken).Select(b => $"{b.name} at {b.transform.position:F2}").ToArray();
            GraphicsApplier.Apply(GraphicsLevel.High, 60);
            Assert.IsEmpty(broken, "broke by itself: " + string.Join("; ", broken));
            Assert.IsEmpty(moved, "went off by itself: " + string.Join("; ", moved));
        }

        /// <summary>Test 13: shards forgot their speed limit when switched on, and crossed the room.</summary>
        [UnityTest]
        public IEnumerator ShardsOfAHardHitBottle_KeepToTheSpeedLimit()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);
            var bottles = Object.FindObjectsByType<HangingRope>(FindObjectsSortMode.None)
                .Select(r => r.GetComponent<Breakable>()).Where(b => b != null && b.itemId.Contains("bottle")).ToArray();
            Assert.IsNotEmpty(bottles, "no hanging bottle in the room");
            foreach (Breakable bottle in bottles)
            {
                var bounds = bottle.GetComponentInChildren<Renderer>().bounds;
                bottle.ApplyImpact(new ImpactInfo
                {
                    point = bounds.center + Vector3.left * bounds.extents.x, normal = Vector3.left,
                    impulse = Vector3.right * 25f, damageImpulse = 75f,
                });
            }
            float fastest = 0f;
            int unlimited = 0, pieces = 0;
            for (int step = 0; step < 100; step++)
            {
                yield return new WaitForFixedUpdate();
                foreach (var group in Object.FindObjectsByType<PieceGroup>(FindObjectsSortMode.None))
                {
                    var body = group.GetComponent<Rigidbody>();
                    if (body.isKinematic) continue;
                    pieces++;
                    if (body.maxLinearVelocity > BodyAccuracy.MaxSpeed + 1f) unlimited++;
                    fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
                }
            }
            Debug.Log($"SHARDS fastest {fastest:F0} m/s, unlimited {unlimited}/{pieces}");
            Assert.Greater(pieces, 0, "nothing broke off");
            Assert.AreEqual(0, unlimited, "shards with no speed limit");
            Assert.Less(fastest, BodyAccuracy.MaxSpeed + 5f);
        }
    }
}
