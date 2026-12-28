using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Tools > Rage Room > Photo Tour: eight fixed views of the open room, each saved as a 1920 x 1080 PNG in
    /// PhotoTour/&lt;date_time&gt;/ next to the Assets folder. The same views every time, so before and after pictures of a
    /// change line up. Uses the scene's main camera (so the grade and the lights are what you play with) and puts it back.
    /// </summary>
    public static class PhotoTour
    {
        public const int Width = 1920, Height = 1080;

        public readonly struct View
        {
            public readonly string name;
            public readonly Vector3 position, lookAt;
            public View(string name, Vector3 position, Vector3 lookAt) { this.name = name; this.position = position; this.lookAt = lookAt; }
        }

        /// <summary>The Neon Room: walls at x +-7, z -5 and 4.9, ceiling 3 m.</summary>
        public static readonly View[] Views =
        {
            new View("01_entrance", new Vector3(0f, 1.6f, -4.5f), new Vector3(0f, 1.2f, 2f)),
            new View("02_far_end", new Vector3(0f, 1.6f, 4.3f), new Vector3(0f, 1.2f, -2f)),
            new View("03_corner_left_front", new Vector3(-6.3f, 1.7f, -4.3f), new Vector3(0f, 1f, 0f)),
            new View("04_corner_right_front", new Vector3(6.3f, 1.7f, -4.3f), new Vector3(0f, 1f, 0f)),
            new View("05_corner_left_back", new Vector3(-6.3f, 1.7f, 4.2f), new Vector3(0f, 1f, 0f)),
            new View("06_corner_right_back", new Vector3(6.3f, 1.7f, 4.2f), new Vector3(0f, 1f, 0f)),
            new View("07_low_floor", new Vector3(0f, 0.35f, -3f), new Vector3(0f, 0.5f, 3f)),
            new View("08_high_overview", new Vector3(0f, 2.6f, -4.6f), new Vector3(0f, 0f, 1.5f)),
        };

        [MenuItem("Tools/Rage Room/Photo Tour (8 pictures of the open room)", false, 20)]
        static void Menu()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                Debug.LogWarning("Photo Tour: open the room first (Tools > Rage Room > 2), it needs the room's camera.");
                return;
            }
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PhotoTour", DateTime.Now.ToString("yyyy-MM-dd_HHmm"));
            Directory.CreateDirectory(folder);
            int count = Shoot(cam, (name, png) => File.WriteAllBytes(Path.Combine(folder, name), png));
            Debug.Log($"Photo Tour: {count} pictures saved in {folder}");
            EditorUtility.RevealInFinder(folder);
        }

        /// <summary>Draws every view with <paramref name="cam"/> and hands each PNG to <paramref name="save"/>. Returns how many.</summary>
        public static int Shoot(Camera cam, Action<string, byte[]> save)
        {
            Vector3 position = cam.transform.position;
            Quaternion rotation = cam.transform.rotation;
            RenderTexture target = cam.targetTexture, active = RenderTexture.active;
            var picture = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            int count = 0;
            try
            {
                cam.targetTexture = picture;
                foreach (View view in Views)
                {
                    cam.transform.position = view.position;
                    cam.transform.rotation = Quaternion.LookRotation(view.lookAt - view.position, Vector3.up);
                    cam.Render();
                    RenderTexture.active = picture;
                    pixels.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
                    pixels.Apply();
                    save(view.name + ".png", pixels.EncodeToPNG());
                    count++;
                }
            }
            finally
            {
                cam.transform.position = position;
                cam.transform.rotation = rotation;
                cam.targetTexture = target;
                RenderTexture.active = active;
                picture.Release();
                UnityEngine.Object.DestroyImmediate(picture);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
            return count;
        }
    }
}
