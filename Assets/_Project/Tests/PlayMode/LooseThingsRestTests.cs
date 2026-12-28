using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    /// <summary>Nothing loose may hang in the air: asleep it stays up there, and falls through the room later.</summary>
    public class LooseThingsRestTests
    {
        [UnityTest]
        public IEnumerator EveryLooseThingInTheWoodenRoom_RestsOnSomething()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return null;
            var floating = new List<string>();
            foreach (var thing in Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None))
            {
                var body = thing.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic) continue;
                if (!Resting.OnSomething(thing.transform)) floating.Add($"{thing.name} at {thing.transform.position:F2}");
            }
            Assert.IsEmpty(floating, "nothing under: " + string.Join("; ", floating));
        }
    }
}
