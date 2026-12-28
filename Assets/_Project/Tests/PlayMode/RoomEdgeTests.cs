using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    /// <summary>Test 10: the player could walk out behind the start point and fall for ever.</summary>
    public class RoomEdgeTests
    {
        [UnityTest]
        public IEnumerator WalkingBackwards_EndsAtAWall([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            SceneManager.LoadScene(room);
            yield return new WaitForSeconds(1f);
            var player = Object.FindFirstObjectByType<PlayerController>();
            var walker = player.GetComponent<CharacterController>();
            Vector3 start = player.transform.position, back = -player.transform.forward;
            float floor = start.y;
            for (int i = 0; i < 400; i++) walker.Move(back * 0.05f + Vector3.down * 0.05f); // 20 m of walking
            Assert.Less(Vector3.Distance(start, player.transform.position), 15f, "walked out of the room");
            Assert.Greater(player.transform.position.y, floor - 0.5f, "fell");
        }

        [UnityTest]
        public IEnumerator APlayerBelowTheFloor_ComesBack([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            SceneManager.LoadScene(room);
            yield return new WaitForSeconds(1f);
            var player = Object.FindFirstObjectByType<PlayerController>();
            var walker = player.GetComponent<CharacterController>();
            Vector3 start = player.transform.position;
            walker.enabled = false;
            player.transform.position = start + new Vector3(60f, -10f, 0f);
            walker.enabled = true;
            yield return new WaitForSeconds(0.3f);
            Assert.Less(Vector3.Distance(start, player.transform.position), 0.3f, "did not come back");
        }
    }
}
