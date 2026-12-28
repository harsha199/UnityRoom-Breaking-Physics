using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace RageRoom.PlayTests
{
    /// <summary>Pictures of each room with its HUD, for before-and-after comparisons. Run by name only.</summary>
    public class HudShots
    {
        [UnityTest, Explicit]
        public IEnumerator PictureOfTheRoom([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            SceneManager.LoadScene(room);
            yield return new WaitForSeconds(2f);
            Camera view = Object.FindFirstObjectByType<PlayerController>().viewCamera;
            // the shape of the screen, so the HUD's own sums about where the edges are still hold
            var target = new RenderTexture(1600, Mathf.RoundToInt(1600f * Screen.height / Screen.width), 24);
            view.targetTexture = target;
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = view;
                    canvas.planeDistance = view.nearClipPlane + 0.02f;
                }
            yield return new WaitForSeconds(0.5f);
            foreach (Graphic g in Object.FindObjectsByType<Graphic>(FindObjectsSortMode.None)) g.SetAllDirty();
            yield return null;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            void Take(string name)
            {
                view.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(Application.dataPath, "../TestReports/shot_" + room + name + ".png"), picture.EncodeToPNG());
            }
            Take("");
            Quaternion ahead = view.transform.rotation;
            view.transform.rotation = Quaternion.Euler(0f, -55f, 0f) * ahead; // towards the windows
            Take("_window");
            view.transform.rotation = Quaternion.LookRotation(new Vector3(0.35f, -1f, 0.6f)); // the floor at your feet
            Take("_down");
            Light sun = RenderSettings.sun;
            if (sun != null && room == "WoodenRoom")
            {
                // somewhere near the start where the sun reaches the player's knees and chest
                var player = Object.FindFirstObjectByType<PlayerController>();
                Vector3 start = player.transform.position, back = -sun.transform.forward;
                bool Lit(Vector3 at) => !Physics.Raycast(at + Vector3.up * 0.5f, back, 30f) && !Physics.Raycast(at + Vector3.up * 1.2f, back, 30f);
                for (float x = -3f; x <= 3f; x += 0.25f)
                for (float z = -3f; z <= 3f; z += 0.25f)
                {
                    Vector3 at = start + new Vector3(x, 0f, z);
                    if (!Lit(at) || Physics.CheckCapsule(at + Vector3.up * 0.4f, at + Vector3.up * 1.6f, 0.3f)) continue;
                    var walker = player.GetComponent<CharacterController>();
                    walker.enabled = false;
                    player.transform.position = at;
                    walker.enabled = true;
                    yield return null;
                    Vector3 away = Vector3.ProjectOnPlane(sun.transform.forward, Vector3.up).normalized;
                    view.transform.rotation = Quaternion.LookRotation(away + Vector3.down * 1.1f);
                    Debug.Log($"SHADOW shot from {at}");
                    Take("_shadow");
                    var body = player.transform.Find("Player shadow body");
                    body.gameObject.SetActive(false);
                    yield return null;
                    view.transform.rotation = Quaternion.LookRotation(away + Vector3.down * 1.1f);
                    Take("_noshadow");
                    yield break;
                }
                Debug.Log("SHADOW no sunlit spot found");
            }
            view.targetTexture = null;
            File.WriteAllBytes(Path.Combine(Application.dataPath, "../TestReports/shot_" + room + ".png"), picture.EncodeToPNG());
        }
    }
}
