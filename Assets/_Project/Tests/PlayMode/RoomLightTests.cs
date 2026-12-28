using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    /// <summary>The Wooden Room's light has to come from somewhere, and the player has to throw a shadow.</summary>
    public class RoomLightTests
    {
        [UnityTest]
        public IEnumerator TheWindowsAreLit_AndThePlayerThrowsAShadow()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return null;
            var sky = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name == "Window sky").ToArray();
            Assert.AreEqual(3, sky.Length, "a sky behind each arched window");
            Assert.IsTrue(sky.All(r => r.shadowCastingMode == ShadowCastingMode.Off), "the sky must not shut the sun out");
            var player = Object.FindFirstObjectByType<PlayerController>();
            var body = player.GetComponentsInChildren<MeshRenderer>().Where(r => r.shadowCastingMode == ShadowCastingMode.ShadowsOnly).ToArray();
            Assert.AreEqual(6, body.Length, "legs, trunk, arms and head");
            Assert.IsEmpty(body.SelectMany(r => r.GetComponents<Collider>()), "the shadow body must not touch anything");
        }
    }
}
