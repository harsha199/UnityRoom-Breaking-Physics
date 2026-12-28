using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    public class Report15Tests
    {
        static Breakable Desk() => Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None).Single(b => b.name.StartsWith("Writing Desk"));

        static void Hit(Breakable desk, float x, float blow, float peak = 0f) => desk.ApplyImpact(new ImpactInfo
        {
            peakFactor = peak,
            point = desk.transform.position + desk.transform.right * x + Vector3.up * 0.82f, normal = Vector3.up,
            impulse = Vector3.down * 10f, damageImpulse = blow, contactRadius = 0.04f, source = ImpactSource.Tool,
        });

        /// <summary>Test 15: a full sledgehammer hit broke the desk left of the cat, but not between the cat and the vase.</summary>
        [UnityTest]
        public IEnumerator OneHardBlowAnywhereBreaksTheDesk_ALightOneDoesNot()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return new WaitForSeconds(1f);
            Breakable desk = Desk();
            foreach (float x in new[] { -1.2f, -0.75f, -0.4f, 0f, 0.4f, 0.8f, 1.2f })
            {
                Hit(desk, x, 22f);
                yield return new WaitForSeconds(0.3f);
                Assert.IsFalse(desk.IsBroken, $"a light blow at {x} broke it");
                RoomReset.Run();
                yield return new WaitForSeconds(0.3f);
                Hit(desk, x, 48f, 2f);
                yield return new WaitForSeconds(0.3f);
                Assert.IsTrue(desk.IsBroken && desk.Solver.GroupCount > 20, $"a hard blow at {x} left {desk.Solver.GroupCount} parts");
                RoomReset.Run();
                yield return new WaitForSeconds(0.3f);
            }
        }

        /// <summary>Test 16: one full bat hit in seven broke the desk. A fast bat counts for two or three times its
        /// blow at the glue (ImpactInfo.peakFactor), which took it for a hard one.</summary>
        [UnityTest]
        public IEnumerator AFullBatHitNeverBreaksTheDeskInOneBlow()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return new WaitForSeconds(1f);
            Breakable desk = Desk();
            foreach (float x in new[] { -1.2f, -0.4f, 0f, 0.4f, 1.2f })
            {
                Hit(desk, x, 27f, 3f);
                yield return new WaitForSeconds(0.3f);
                Assert.IsTrue(!desk.IsBroken || desk.Solver.GroupCount <= 4, $"a bat hit at {x} left {desk.Solver.GroupCount} parts");
                RoomReset.Run();
                yield return new WaitForSeconds(0.3f);
            }
        }

        /// <summary>Test 15: after the desk broke, Reset room left the papers, scrolls and cup on the floor.</summary>
        [UnityTest]
        public IEnumerator ResetAfterTheDeskBroke_PutsWhatLayOnItBack()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return new WaitForSeconds(1f);
            var litter = Object.FindObjectsByType<ReturnsOnReset>(FindObjectsSortMode.None);
            Assert.AreEqual(7, litter.Length, "the cup, four papers and two scrolls");
            var placed = litter.Select(l => l.transform.position).ToArray();
            Hit(Desk(), 0f, 60f);
            yield return new WaitForSeconds(2f);
            Assert.Greater(litter.Where((l, i) => placed[i].y - l.transform.position.y > 0.15f).Count(), 3, "they never fell");
            RoomReset.Run();
            yield return new WaitForSeconds(3f);
            for (int i = 0; i < litter.Length; i++)
                Assert.Less(Vector3.Distance(placed[i], litter[i].transform.position), 0.05f, litter[i].name + " is not back");
        }
    }
}
