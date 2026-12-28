using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RageRoom.PlayTests
{
    public class Report14Tests
    {
        /// <summary>Test 14: the vase was posed falling, and tipped over the moment anything touched the desk.</summary>
        [UnityTest]
        public IEnumerator TheFlowerVase_StandsUprightAndStaysWhenWoken()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return new WaitForSeconds(1f);
            Breakable vase = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None).Single(b => b.name.Contains("Flower Vase"));
            Quaternion stood = vase.transform.rotation;
            Vector3 at = vase.transform.position;
            vase.Body.WakeUp();
            yield return new WaitForSeconds(4f);
            Assert.IsFalse(vase.IsBroken);
            Assert.Less(Quaternion.Angle(stood, vase.transform.rotation), 5f, "it tipped over");
            Assert.Less(Vector3.Distance(at, vase.transform.position), 0.05f, "it moved");
        }

        /// <summary>Test 14: one row of books hung in front of a column, another stood tilted inside a shelf post.</summary>
        [UnityTest]
        public IEnumerator BookRows_HaveAShelfAndStandLevel()
        {
            SceneManager.LoadScene("WoodenRoom");
            yield return null;
            var hanging = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.name.StartsWith("book_encyclopedia") && r.bounds.center.z < -9f && Mathf.Abs(r.bounds.center.x) < 1.75f)
                .Select(r => $"{r.name} at {r.bounds.center:F2}").ToArray();
            Assert.IsEmpty(hanging, "books in front of the columns: " + string.Join("; ", hanging));
            var crooked = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None)
                .Where(b => b.name.StartsWith("Encyclopedia") && Vector3.Angle(b.transform.up, Vector3.up) > 5f)
                .Select(b => $"{b.name} at {b.transform.position:F2}").ToArray();
            Assert.IsEmpty(crooked, "crooked rows: " + string.Join("; ", crooked));
        }

        /// <summary>Test 14: the mouse and four pens fell through the office desk after Reset room.</summary>
        [UnityTest]
        public IEnumerator SmallThingsOnTheOfficeDesk_StayOnItAfterReset()
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSeconds(1f);
            RoomReset.Run();
            yield return new WaitForSeconds(4f);
            var names = new[] { "Mouse", "Fountain Pen", "Red Pen", "Blue Pen", "Pencil" };
            var fallen = Object.FindObjectsByType<Breakable>(FindObjectsSortMode.None)
                .Where(b => names.Contains(b.name) && b.transform.position.y < 0.7f)
                .Select(b => $"{b.name} at {b.transform.position:F2}").ToArray();
            Assert.IsEmpty(fallen, "fell off the desk: " + string.Join("; ", fallen));
        }
    }
}
