using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>One place to play: the Neon Room is the first; later rooms are new entries in worlds.json and new scenes.</summary>
    [Serializable]
    public sealed class World
    {
        public string id = "";
        public string displayName = "";
        public string description = "";
        [Tooltip("The scene's path in the project, as it is listed in Build Settings.")]
        public string scenePath = "";
        [Tooltip("A picture for the home screen's world card.")]
        public string thumbnailPath = "";
    }

    /// <summary>The worlds the home screen lists (Data/Worlds/worlds.json). A damaged file gives an empty list, never an exception.</summary>
    public static class WorldCatalog
    {
        [Serializable]
        sealed class Document
        {
            public World[] worlds = new World[0];
        }

        static readonly World[] None = new World[0];

        /// <summary>The worlds in this JSON. One with no id, name or scene is left out.</summary>
        public static World[] Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return None;
            Document document;
            try { document = JsonUtility.FromJson<Document>(json); }
            catch (ArgumentException) { return None; }
            if (document == null || document.worlds == null) return None;
            var list = new List<World>(document.worlds.Length);
            foreach (World world in document.worlds)
                if (world != null && !string.IsNullOrEmpty(world.id) && !string.IsNullOrEmpty(world.displayName) && !string.IsNullOrEmpty(world.scenePath)) list.Add(world);
            return list.ToArray();
        }

        public static World[] Load(TextAsset asset) => asset == null ? None : Parse(asset.text);
    }
}
