using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    /// <summary>
    /// Walks the player into a dining chair so that it is shoved against the table, in real PhysX (the sandbox's stand-in
    /// engine has no contacts to speak of). Test 8: the table tipped over in 5 of 7 pushes.
    /// </summary>
    public class ChairAndTableTests
    {
        const float MostTilt = 15f; // degrees: a bump may rock it, never put it over

        [UnityTest]
        public IEnumerator PushingAChairIntoTheTable_DoesNotTipIt(
            [Values("painted_wooden_chair_01", "dining_chair_02")] string chairId,
            [Values(-30f, 0f, 30f)] float angle,
            [Values(0f, 0.15f)] float offCentre)
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);

            Breakable table = Find("wooden_table_02"), chair = Find(chairId);
            var player = Object.FindFirstObjectByType<PlayerController>();
            var capsule = player.GetComponent<CharacterController>();
            Rigidbody tableBody = table.GetComponent<Rigidbody>(), chairBody = chair.GetComponent<Rigidbody>();

            Vector3 way = tableBody.worldCenterOfMass - chairBody.worldCenterOfMass;
            way.y = 0f;
            way = Quaternion.Euler(0f, angle, 0f) * way.normalized;
            Vector3 aside = Vector3.Cross(Vector3.up, way) * offCentre;
            Vector3 start = chairBody.worldCenterOfMass - way * 0.9f + aside;
            start.y = player.transform.position.y;
            capsule.enabled = false;
            player.transform.position = start;
            capsule.enabled = true;
            Physics.SyncTransforms();

            Vector3 up = table.transform.up;
            float tilt = 0f, tableFast = 0f, chairFast = 0f, firstOver = -1f, t = 0f;
            while (t < 4f)
            {
                if (t < 2f && player != null) capsule.Move(way * (player.walkSpeed * Time.deltaTime));
                yield return null;
                t += Time.deltaTime;
                if (table == null || !table.gameObject.activeInHierarchy) break;
                tilt = Mathf.Max(tilt, Vector3.Angle(up, table.transform.up));
                tableFast = Mathf.Max(tableFast, tableBody.linearVelocity.magnitude);
                if (chairBody != null) chairFast = Mathf.Max(chairFast, chairBody.linearVelocity.magnitude);
                if (firstOver < 0f && tilt > MostTilt) firstOver = t;
            }
            Debug.Log($"PUSH {chairId} angle={angle} off={offCentre}: tilt={tilt:F1} tableSpeed={tableFast:F2} chairSpeed={chairFast:F2} " +
                      $"broken={table.IsBroken} overAt={firstOver:F2} player={player.transform.position:F2}");
            Assert.IsFalse(table.IsBroken, "the table broke");
            Assert.Less(tilt, MostTilt, $"the table tilted {tilt:F0} degrees");
        }

        /// <summary>Test 9's easiest repeat: the painted chair, walking from (-5.05, 2.88) facing 210 degrees.</summary>
        [UnityTest]
        public IEnumerator TheTestersPush_DoesNotTipTheTable()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1.5f);
            Breakable table = Find("wooden_table_02");
            var player = Object.FindFirstObjectByType<PlayerController>();
            var capsule = player.GetComponent<CharacterController>();
            capsule.enabled = false;
            player.transform.position = new Vector3(-5.05f, player.transform.position.y, 2.88f);
            capsule.enabled = true;
            Vector3 up = table.transform.up, way = Quaternion.Euler(0f, 210f, 0f) * Vector3.forward;
            float tilt = 0f;
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                if (t < 2f) capsule.Move(way * (player.walkSpeed * Time.deltaTime));
                yield return null;
                tilt = Mathf.Max(tilt, Vector3.Angle(up, table.transform.up));
            }
            Debug.Log($"PUSH tester: tilt={tilt:F1}");
            Assert.Less(tilt, MostTilt, $"the table tilted {tilt:F0} degrees");
        }

        static Breakable Find(string id) =>
            Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None).First(b => b.itemId == id);
    }
}
