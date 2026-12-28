using System.IO;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The sound log in the editor: its files go to Logs/Sound in the project (not in Git), where a test agent can read them.
    /// Stopping Play writes and checks by itself; the menu does it while playing, or for the newest file.
    /// </summary>
    public static class SoundLogMenu
    {
        const string Check = "Rage Room/Sound/Check Sound Log", Show = "Rage Room/Sound/Show Sound Logs";

        internal static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Sound"));

        [InitializeOnLoadMethod]
        static void Remember() => SoundLog.Folder = Folder;

        [MenuItem(Check, priority = 90)]
        internal static void CheckNow()
        {
            if (Application.isPlaying) { SoundLog.SaveAndCheck(); return; }
            string newest = Newest();
            if (newest == null) Debug.LogWarning("[Sound check] No sound log yet: play first. They go to " + Folder);
            else SoundLog.CheckFile(newest);
        }

        [MenuItem(Show, priority = 91)]
        static void ShowFolder()
        {
            Directory.CreateDirectory(Folder);
            EditorUtility.RevealInFinder(Folder);
        }

        internal static string Newest()
        {
            if (!Directory.Exists(Folder)) return null;
            string[] files = Directory.GetFiles(Folder, "sound-*.csv");
            System.Array.Sort(files, System.StringComparer.Ordinal); // the date is in the name
            return files.Length > 0 ? files[files.Length - 1] : null;
        }
    }
}
