using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The first time Unity opens a project with this version of the kit, it offers to build the test room (with the
    /// free models in it, if they're in the project), so the next thing you do is press Play. It asks once per kit
    /// version in each project. Tools > Rage Room > 2. Create Test Room Scene does the same at any time.
    /// </summary>
    [InitializeOnLoad]
    static class FirstRun
    {
        static FirstRun() => Queue();

        /// <summary>Unity runs this as it loads the kit, often in the middle of importing: wait until the editor is ready.</summary>
        static void Queue()
        {
            if (Application.isBatchMode) return; // started from a build script: there's no one to ask
            EditorApplication.delayCall += Offer;
        }

        // EditorPrefs are kept per computer, so the key names the project.
        static string AskedKey => "RageRoom.RoomOffered:" + Application.dataPath;

        static void Offer()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return; // asked when the scripts next reload
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += Offer; // still importing (the models, say): ask once they're in
                return;
            }
            string before = EditorPrefs.GetString(AskedKey, "");
            if (before == RageRoomSetup.KitVersion) return;
            EditorPrefs.SetString(AskedKey, RageRoomSetup.KitVersion);

            bool freeModels = AssetDatabase.IsValidFolder(TestRoomBuilder.FreeModelsFolder);
            bool build = EditorUtility.DisplayDialog("Rage Room " + RageRoomSetup.KitVersion,
                (before.Length > 0 ? "Rage Room " + RageRoomSetup.KitVersion +
                    " gives the room real light (baked), photo-scanned surfaces, smoother and more detailed models, and a wading pool in the middle you can walk into and throw things in." +
                    (before == "4.2.1" ? ""
                        : before == "4.2" ? " Since 4.2 it also makes the room brighter, adds a Brightness setting, a weapon menu with tabs and big cards, and Photo Tour."
                        : " Since " + before + " it also adds a home screen, a weapon menu with tabs, settings, a Brightness setting and hands holding your weapons." +
                          (before == "4.0" ? " And soft things to break: curtains, a clothesline, a bed with pillows, a punching bag and a pinata." : "")) + "\n\n" : "") +
                "Build the test room now" + (freeModels ? ", with the free models in it" : "") + "? " +
                "The first build bakes the lighting, so it takes a few minutes. Then press Play.\n\n" +
                "This makes " + TestRoomBuilder.ScenePath + ", replacing the one you have, if any. " +
                "You can do the same any time: Tools > Rage Room > 2. Create Test Room Scene.",
                "Build it", "Not now");
            if (build) TestRoomBuilder.CreateTestRoom();
        }
    }
}
