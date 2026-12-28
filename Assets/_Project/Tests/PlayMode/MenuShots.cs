using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using NUnit.Framework;

namespace RageRoom.PlayTests
{
    /// <summary>Pictures of the pause menu, the Armory and the loading bar. Run by name.</summary>
    public class MenuShots
    {
        [UnityTest, Explicit]
        public IEnumerator PictureOfAMenu([Values("pause", "armory", "loading", "game")] string menu)
        {
            SceneManager.LoadScene("RageRoom_Test");
            yield return new WaitForSecondsRealtime(2f);
            if (menu == "pause") Object.FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include).Open();
            else if (menu == "armory") Object.FindFirstObjectByType<WeaponMenu>(FindObjectsInactive.Include).Open();
            else if (menu == "loading")
            {
                var loading = Object.FindFirstObjectByType<LoadingScreen>(FindObjectsInactive.Include);
                loading.Show();
                loading.SetProgress(0.6f);
            }
            yield return new WaitForSecondsRealtime(1f);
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
            yield return new WaitForSecondsRealtime(0.5f);
            foreach (Graphic g in Object.FindObjectsByType<Graphic>(FindObjectsSortMode.None)) g.SetAllDirty();
            yield return null;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            view.Render();
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Application.dataPath, "../TestReports/menu_" + menu + ".png"), picture.EncodeToPNG());
            Time.timeScale = 1f;
        }
    }
}
