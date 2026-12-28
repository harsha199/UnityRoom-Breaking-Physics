using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Bakes the room's light in the background (Unity's own progress bar shows it): the neon lamps are Baked lights,
    /// so the bake gives the room its soft bounce and contact shadows at no cost on the phone. When it finishes the
    /// reflections are taken again (now with the baked light in them) and the room is saved. If it is cancelled or
    /// fails, the lamps become live (Realtime) lights so the room is never left dark, and a warning says how to retry.
    /// </summary>
    public static class RoomBake
    {
        static bool s_completed;

        [MenuItem("Tools/Rage Room/Bake Lighting", false, 21)]
        static void Menu()
        {
            if (!Start()) Debug.LogWarning("Rage Room: a bake is already running, or the room is not open (Tools > Rage Room > 2).");
        }

        /// <summary>Starts a bake of the open room. False if one is running already or there is no room open.</summary>
        public static bool Start()
        {
            if (Lightmapping.isRunning || GameObject.Find("Lights") == null) return false;
            SetLamps(LightmapBakeType.Baked);
            s_completed = false;
            Lightmapping.bakeCompleted -= Completed;
            Lightmapping.bakeCompleted += Completed;
            EditorApplication.update -= Watch;
            if (!Lightmapping.BakeAsync())
            {
                Lightmapping.bakeCompleted -= Completed;
                Failed();
                return false;
            }
            EditorApplication.update += Watch;
            return true;
        }

        static void Completed() => s_completed = true;

        static void Watch()
        {
            if (Lightmapping.isRunning) return;
            EditorApplication.update -= Watch;
            Lightmapping.bakeCompleted -= Completed;
            // Cancelled after an earlier good bake: the earlier lightmaps still light the room, so that counts too.
            if (s_completed || LightmapSettings.lightmaps.Length > 0) Succeeded();
            else Failed();
        }

        static void Succeeded()
        {
            foreach (string name in new[] { NeonRoom.ReflectionProbeName, NeonRoom.GarageProbeName })
            {
                GameObject probe = GameObject.Find(name);
                if (probe != null) NeonRoom.BakeReflections(probe.GetComponent<ReflectionProbe>());
            }
            Save();
        }

        static void Failed()
        {
            SetLamps(LightmapBakeType.Realtime);
            Save();
            Debug.LogWarning("Rage Room: the lighting is not baked yet, so the neon lights the room live (no soft bounce light). " +
                             "To bake it: Tools > Rage Room > Bake Lighting.");
        }

        /// <summary>Baked lamps light their whole area (5.5 m). Live ones keep to 3 m, so no tile is in reach of more than
        /// the 4 lights URP gives an object on a phone (with the work light and the hanging lamp).</summary>
        public const float BakedRange = 5.5f, LiveRange = 3f;

        internal static void SetLamps(LightmapBakeType type)
        {
            GameObject lamps = GameObject.Find("Lights");
            if (lamps == null) return;
            foreach (Light light in lamps.GetComponentsInChildren<Light>(true))
            {
                light.lightmapBakeType = type;
                light.range = type == LightmapBakeType.Baked ? BakedRange : LiveRange;
            }
        }

        static void Save()
        {
            if (GameObject.Find("Lights") != null) EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), TestRoomBuilder.ScenePath);
        }
    }
}
