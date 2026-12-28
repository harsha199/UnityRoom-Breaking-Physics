using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    /// <summary>Test 9: walking among the hanging things, and Reset room with the champagne tower.</summary>
    public class HangingAndStackTests
    {
        [UnityTest]
        public IEnumerator WalkingIntoTheHangingThings_BreaksNothingButBulbs()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);
            var player = Object.FindFirstObjectByType<PlayerController>();
            var capsule = player.GetComponent<CharacterController>();
            var ropes = Object.FindObjectsByType<HangingRope>(FindObjectsSortMode.None);
            var bulbs = ropes.Where(r => r.name.Contains("Bulb")).Select(r => r.load).ToArray();
            Rigidbody chandelier = ropes.First(r => r.name.Contains("Chandelier")).load;
            var broke = new List<string>();
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None))
                b.Broken += (x, i) => { if (x.itemId.IndexOf("bulb", System.StringComparison.OrdinalIgnoreCase) < 0) broke.Add(x.itemId); };

            // a bulb, back, the other bulb, back, then pressed against the chandelier
            Vector3 origin = bulbs[0].worldCenterOfMass + new Vector3(0f, 0f, -1.2f);
            origin.y = player.transform.position.y;
            Transform[] stops = { bulbs[0].transform, null, bulbs[1].transform, null, chandelier.transform };
            float[] until = { 3f, 4f, 7f, 8f, 16f };
            capsule.enabled = false;
            player.transform.position = origin;
            capsule.enabled = true;
            float fastest = 0f;
            for (float t = 0f; t < 40f; t += Time.deltaTime)
            {
                for (int k = 0; k < stops.Length; k++)
                {
                    if (t >= until[k]) continue;
                    Vector3 way = (stops[k] != null ? stops[k].position : origin) - player.transform.position;
                    way.y = 0f;
                    if (way.sqrMagnitude > 0.0025f) capsule.Move(way.normalized * (player.walkSpeed * Time.deltaTime));
                    break;
                }
                yield return null;
                foreach (var r in ropes)
                    if (r.load != null && r.load.gameObject.activeInHierarchy) fastest = Mathf.Max(fastest, r.load.linearVelocity.magnitude);
            }
            Debug.Log($"HANG fastest hung thing {fastest:F1} m/s, broke: {string.Join(", ", broke)}");
            Assert.IsEmpty(broke, "broke: " + string.Join(", ", broke));
            Assert.Less(fastest, 10f, "nothing hung is flung by walking among them");
        }

        [UnityTest]
        public IEnumerator ResetRoom_HoldsTheChampagneTowerAgain()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);
            var holds = Object.FindObjectsByType<StackHold>(FindObjectsSortMode.None);
            var bodies = holds.Select(h => h.GetComponent<Rigidbody>()).ToArray();
            Assert.Greater(holds.Length, 0, "no champagne tower");
            foreach (var stack in holds.Select(h => h.stack).Distinct().ToArray()) StackHold.ReleaseStack(stack);
            yield return new WaitForSeconds(1f);
            RoomReset.Run();
            yield return new WaitForSeconds(3f);
            int held = bodies.Count(b => b.isKinematic);
            Debug.Log($"STACK held {held} of {bodies.Length} after Reset");
            Assert.AreEqual(bodies.Length, held);
        }
    }
}
