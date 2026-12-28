using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The champagne tower on the party table (spec §6.10, §6.13): coupes in tiers, each tier standing on the one
    /// below. Bullet settled the tower for each size (Data/Rooms/ChampagneTower_&lt;tiers&gt;.json: 3 tiers is 14 coupes, 4 is
    /// 30, 5 is 55), and the poses are used as they are; the room's builder then lets PhysX settle them once more
    /// (EditorSettle), so they start asleep in poses that stand in the game's own physics.
    /// </summary>
    public static class ChampagneTower
    {
        const string Item = "coupe";

        [Serializable]
        sealed class PoseFile
        {
            public int version;
            public int tiers;
            public PoseEntry[] pieces = new PoseEntry[0];
        }

        [Serializable]
        sealed class PoseEntry
        {
            public int tier;
            public Vector3 position;
            public Quaternion rotation = Quaternion.identity;
        }

        static string PosesPath(int tiers) => $"{RageRoomSetup.Root}/Data/Rooms/ChampagneTower_{tiers}.json";

        /// <summary>
        /// Builds a tower of <paramref name="tiers"/> tiers in the middle of the top of <paramref name="table"/>, as
        /// children of the table's parent, and settles it. Null (with a warning) if the poses or the coupe aren't in the project.
        /// </summary>
        public static List<GameObject> Build(Transform table, int tiers)
        {
            List<GameObject> coupes = Build(table, tiers, out string problem);
            if (coupes == null) Debug.LogWarning($"Smash kit: no champagne tower: {problem}");
            return coupes;
        }

        internal static List<GameObject> Build(Transform table, int tiers, out string problem)
        {
            problem = null;
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(PosesPath(tiers));
            if (text == null) { problem = $"'{PosesPath(tiers)}' was not found"; return null; }
            PoseFile file;
            try { file = JsonUtility.FromJson<PoseFile>(text.text); }
            catch (ArgumentException e) { problem = $"'{PosesPath(tiers)}' isn't valid JSON: {e.Message}"; return null; }
            if (file == null || file.pieces == null || file.pieces.Length == 0) { problem = $"'{PosesPath(tiers)}' has no pieces"; return null; }

            string manifestPath = RoomLayout.ManifestPath(Item);
            if (manifestPath == null) { problem = "the coupe model isn't in the project"; return null; }
            if (!ItemBuilder.TryLoad(manifestPath, out ModelManifest manifest, out string error)) { problem = $"{Item}: {error}"; return null; }
            GameObject prefab = ItemBuilder.EnsureItem(manifest, out _, out string built);
            if (prefab == null) { problem = $"{Item}: {built}"; return null; }

            Renderer[] renderers = table.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) { problem = "the table has nothing to stand on"; return null; }
            float top = renderers.Max(r => r.bounds.max.y);

            // Their own group while they settle, so the settle moves nothing but the tower.
            var group = new GameObject("Champagne tower").transform;
            group.SetParent(table.parent, false);
            var coupes = new List<GameObject>(file.pieces.Length);
            foreach (PoseEntry pose in file.pieces)
            {
                GameObject coupe = TestRoomBuilder.Place(prefab, group, Vector3.zero, 0f);
                coupe.name = manifest.displayName.Length > 0 ? manifest.displayName : manifest.id;
                coupe.transform.position = new Vector3(table.position.x + pose.position.x, top + pose.position.y, table.position.z + pose.position.z);
                coupe.transform.rotation = pose.rotation;
                PrefabUtility.RecordPrefabInstancePropertyModifications(coupe.transform);
                TestRoomBuilder.MakeStacked(coupe);
                coupes.Add(coupe);
            }
            EditorSettle.Settle(group.gameObject);
            // The coupes belong to the zone like everything else on the table; the group was only for the settle.
            foreach (GameObject coupe in coupes) coupe.transform.SetParent(table.parent, true);
            UnityEngine.Object.DestroyImmediate(group.gameObject);
            return coupes;
        }
    }
}
