using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    /// <summary>The cup, papers and scrolls on the writing desk used to stay in the air when it broke.</summary>
    public class DeskLitterTests
    {
        [UnityTest]
        public IEnumerator WhatLiesOnTheDesk_StaysThereAndFallsWhenItBreaks()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return null;
            var litter = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Where(b => b.name.StartsWith("Loose ")).ToArray();
            Breakable desk = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None).Single(b => b.name.StartsWith("Writing Desk"));
            Assert.AreEqual(7, litter.Length, "the cup, four papers and two scrolls");
            var placed = litter.Select(b => b.position).ToArray();
            Vector3 deskAt = desk.transform.position;
            yield return new WaitForSeconds(3f);
            for (int i = 0; i < litter.Length; i++)
                Assert.Less(Vector3.Distance(placed[i], litter[i].position), 0.05f, litter[i].name + " moved by itself");
            Assert.Less(Vector3.Distance(deskAt, desk.transform.position), 0.02f, "the desk moved by itself");
            Assert.IsFalse(desk.IsBroken);

            var heights = litter.Select(b => b.position.y).ToArray();
            var rose = new float[litter.Length];
            var fastest = new float[litter.Length];
            void Watch()
            {
                for (int i = 0; i < litter.Length; i++)
                {
                    rose[i] = Mathf.Max(rose[i], litter[i].position.y - heights[i]);
                    fastest[i] = Mathf.Max(fastest[i], litter[i].linearVelocity.magnitude);
                }
            }
            // sledgehammer blows, as a player gives them: one each half second along the top
            for (int blow = 0; blow < 6; blow++)
            {
                desk.ApplyImpact(new ImpactInfo
                {
                    point = deskAt + Vector3.up * 0.8f + desk.transform.right * (0.3f * (blow % 5 - 2)), normal = Vector3.up,
                    impulse = Vector3.down * 40f, damageImpulse = 43f,
                });
                for (float t = 0f; t < 0.5f; t += Time.deltaTime) { Watch(); yield return null; }
            }
            Assert.IsTrue(desk.Solver.GroupCount > 1, "the blows did not break the desk");
            for (float t = 0f; t < 2f; t += Time.deltaTime) { Watch(); yield return null; }
            Debug.Log("LITTER rose (cm), top speed: " + string.Join(", ",
                litter.Select((b, i) => $"{b.name} {b.mass * 1000f:F0} g {rose[i] * 100f:F0} {fastest[i]:F1} m/s")));
            Assert.Less(rose.Max(), 1.5f, "one was fired into the air"); // a knocked cup may bounce about a metre
            var fell = litter.Select((b, i) => heights[i] - b.position.y).ToArray();
            Debug.Log("LITTER fell (cm): " + string.Join(", ", litter.Select((b, i) => $"{b.name} {fell[i] * 100f:F0}")));
            Assert.GreaterOrEqual(fell.Count(f => f > 0.15f), 6, "they stayed in the air"); // one may land on a big piece of desk
            Assert.IsTrue(litter.All(b => b.position.y > -0.1f), "one went through the floor");
        }
    }
}
