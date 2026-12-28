using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    public class Report17Tests
    {
        /// <summary>Test 17: the white Painted Chair in the Neon Room took ten full bat hits.</summary>
        [UnityTest]
        public IEnumerator FiveSolidBlowsBreakThePaintedChair_TapsDoNot()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1f);
            Breakable chair = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None).First(b => b.name.StartsWith("Painted Chair") || b.name.StartsWith("painted_wooden_chair"));
            for (int i = 0; i < 8; i++) yield return Blow(chair, 5f);
            Assert.IsFalse(chair.IsBroken, "taps broke it");
            for (int i = 0; i < 5; i++) yield return Blow(chair, 12f);
            Assert.IsTrue(chair.IsBroken, $"five solid blows left {chair.Solver.GroupCount} parts");
        }

        static IEnumerator Blow(Breakable chair, float blow)
        {
            chair.ApplyImpact(new ImpactInfo
            {
                point = chair.transform.position + Vector3.up * 0.45f, normal = Vector3.up,
                impulse = Vector3.down * 2f, damageImpulse = blow, contactRadius = 0.04f, source = ImpactSource.Tool,
            });
            yield return new WaitForSeconds(0.2f);
        }
    }
}
