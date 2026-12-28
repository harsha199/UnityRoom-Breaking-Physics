using System;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The Wooden Room's own objects, made after the room was: which they are and where they stand is
    /// Assets/_Project/Data/Rooms/WoodenRoom.objects.json. They are lit by the room's light probes, so placing them needs
    /// no light bake. The room's loose paper comes with them.
    /// </summary>
    public static class RoomObjects
    {
        internal const string ObjectsPath = RageRoomSetup.Root + "/Data/Rooms/WoodenRoom.objects.json";
        internal const string LayoutPath = RageRoomSetup.Root + "/Rooms/Wooden/layout.json";
        internal const string GroupName = "Objects", PaperName = "Loose paper";

#pragma warning disable 0649 // filled by JsonUtility
        [Serializable] sealed class Entry { public string id; public float x, y, z, yaw, scale, ahead, back; public bool hung; } // ahead, back: how far a walker goes, m
        [Serializable] sealed class ObjectsFile { public Entry[] objects; }
#pragma warning restore 0649

        /// <summary>
        /// Puts the file's objects into the room, in place of the ones it put there before. 'at' turns the room study's
        /// coordinates (x right, y away from the door, z up) into a point in the scene. Returns how many now stand there.
        /// </summary>
        public static int Place(Transform room, Func<float, float, float, Vector3> at)
        {
            Transform old = room.Find(GroupName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(GroupName).transform;
            group.SetParent(room, false);
            PlacePaper(group);
            LinkRoomPictures();

            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(ObjectsPath);
            ObjectsFile file = text == null ? null : JsonUtility.FromJson<ObjectsFile>(text.text);
            if (file == null || file.objects == null)
            {
                Debug.LogWarning("Rage Room: " + ObjectsPath + " is missing or can't be read, so the room gets none of its new objects.");
                return 0;
            }
            // An object's front faces the door, as the study's things do; its yaw turns it left from there.
            Vector3 front = Vector3.ProjectOnPlane(at(0f, -1f, 0f) - at(0f, 0f, 0f), Vector3.up).normalized;
            Quaternion facing = Quaternion.LookRotation(front);
            int placed = 0;
            foreach (Entry e in file.objects)
            {
                GameObject item = TestRoomBuilder.PlaceItem(e.id, group, at(e.x, e.y, e.z), Quaternion.AngleAxis(-e.yaw, Vector3.up) * facing,
                    e.scale > 0f ? e.scale : 1f, e.hung, out string problem);
                if (problem != null) Debug.LogWarning("Rage Room: " + e.id + " in " + ObjectsPath + ": " + problem);
                if (item != null) placed++;
                if (item != null && item.TryGetComponent(out WheeledWalker walker) && e.ahead + e.back > 0f)
                {
                    walker.ahead = e.ahead;
                    walker.back = e.back;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(walker);
                }
            }
            return placed;
        }

        /// <summary>For the room's recolour, which is outside this assembly.</summary>
        public static void TintGoldSkins() => ItemBuilder.TintGoldSkins();

        /// <summary>Every kind the room was built with: the ones that came in white get their pictures.</summary>
        static void LinkRoomPictures()
        {
            var layout = AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutPath);
            if (layout == null) return;
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(layout.text, "\"id\": *\"(\\w+)\""))
                if (ids.Add(match.Groups[1].Value)) ItemBuilder.LinkBuilt(match.Groups[1].Value);
        }

        /// <summary>The room's one pool of loose sheets (<see cref="PaperSheets"/>). Null if the paper item can't be built.</summary>
        internal static PaperSheets PlacePaper(Transform parent)
        {
            string path = RoomLayout.ManifestPath(ItemBehaviours.Paper);
            string problem = "it is not in the project";
            GameObject sheet = path != null && ItemBuilder.TryLoad(path, out ModelManifest manifest, out problem)
                ? ItemBuilder.EnsureItem(manifest, out _, out problem) : null;
            if (sheet == null)
            {
                Debug.LogWarning("Rage Room: the room gets no loose paper, because the item " + ItemBehaviours.Paper + " can't be made: " + problem);
                return null;
            }
            var paper = new GameObject(PaperName).AddComponent<PaperSheets>();
            paper.transform.SetParent(parent, false);
            paper.sheetPrefab = sheet;
            return paper;
        }
    }
}
