using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using NUnit.Framework;

namespace RageRoom.PlayTests
{
    /// <summary>Pictures of the phone's controls, as they were and as they are. Run by name.</summary>
    public class TouchShots
    {
        [UnityTest, Explicit]
        public IEnumerator PictureOfTheControls([Values(false, true)] bool cluster)
        {
            TouchControls.ForceShow = cluster;
            SceneManager.LoadScene("WoodenRoom");
            yield return new WaitForSeconds(2f);
            TouchControls.ForceShow = false;
            foreach (SwingButton b in Object.FindObjectsByType<SwingButton>(FindObjectsInactive.Include, FindObjectsSortMode.None)) b.gameObject.SetActive(true);
            foreach (MenuButton b in Object.FindObjectsByType<MenuButton>(FindObjectsSortMode.None)) b.mobileOnly = false;
            Camera view = Object.FindFirstObjectByType<PlayerController>().viewCamera;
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
            view.Render();
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Application.dataPath, "../TestReports/touch_" + (cluster ? "after" : "before") + ".png"), picture.EncodeToPNG());
        }
    }
}
