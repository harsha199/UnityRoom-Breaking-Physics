using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The test room's contents as data: Assets/_Project/Data/Rooms/NeonRoom.layout.json says which item stands where
    /// (TestRoomBuilder.Layout.cs places them). Edit the file to move things around: nothing here is code.
    ///
    /// Positions are in metres, in the room's space: the floor is y = 0, x runs from -7 to 7 and z from -5 to 5. 'yaw' turns
    /// an item about the vertical axis in degrees; every model faces +Z as made, so 90 turns it to face +X.
    /// 'stand' says what an item rests on: "floor", "on:&lt;item&gt;" (the nearest copy of that item, on its top; "on:&lt;item&gt;#2"
    /// is the top of that item's shelf number 2, from the layout's own 'shelves' table) or "fixed" (hung on a wall, clamped,
    /// or hanging from the ceiling: it keeps the 'y' given, which is where its pivot goes). 'count' copies go in a 'stack':
    /// "pile" (one on top of another) or "row" (side by side), or just one with "none"; "tower" is a champagne tower
    /// of this item (ChampagneTower), on the top of the item it stands on, with as many tiers as the graphics level allows.
    /// 4.1 adds two more stands: "hang" (it hangs from a ceiling hook: 'position' is the hook, 'drop' the rope or chain between the
    /// hook and the item) and "wall" (fixed to a wall at the 'y' given, like "fixed").
    /// </summary>
    [Serializable]
    internal sealed class RoomLayout
    {
        /// <summary>The garage bay east of the room (x 7.2 to 13.2): its things stand outside the 14 x 10 m room.</summary>
        public const string Garage = "Garage";

        public const int CurrentVersion = 1;
        public const string Path = RageRoomSetup.Root + "/Data/Rooms/NeonRoom.layout.json";

        public int version;
        public RoomSpec room = new RoomSpec();
        public StartSpec start = new StartSpec();
        public ZoneSpec[] zones = new ZoneSpec[0];
        public ShelfSpec[] shelves = new ShelfSpec[0];
        public ItemSpec[] items = new ItemSpec[0];

        [Serializable] internal sealed class RoomSpec { public Vector3 size = new Vector3(14f, 3f, 10f); }

        [Serializable] internal sealed class StartSpec { public Vector3 position; public float yaw; }

        /// <summary>A named rectangle of floor (only x and z of 'min' and 'max' count).</summary>
        [Serializable]
        internal sealed class ZoneSpec
        {
            public string name = "";
            public Vector3 min, max;
            public bool Contains(float x, float z) => x >= min.x && x <= max.x && z >= min.z && z <= max.z;
        }

        /// <summary>The heights of an item's shelves (the top of each board), for "on:&lt;item&gt;#n".</summary>
        [Serializable]
        internal sealed class ShelfSpec
        {
            public string item = "";
            public float[] tops = new float[0];
        }

        [Serializable]
        internal sealed class ItemSpec
        {
            public string item = "";
            public string zone = "";
            public Vector3 position;
            public float yaw;
            public string stand = "floor";
            public int count = 1;
            public string stack = "none";
            [Tooltip("hang only: the length of the rope or chain (m), from the hook to the item's hang point.")]
            public float drop;

            // Read from 'stand' by RoomLayout.TryRead.
            [NonSerialized] public StandKind standKind;
            [NonSerialized] public string host = "";
            [NonSerialized] public int shelf = -1;
        }

        internal enum StandKind { Floor, On, Fixed, Hang, Wall }

        /// <summary>Reads and checks a layout. False, with the first thing wrong with it, if it can't be used.</summary>
        internal static bool TryRead(string json, out RoomLayout layout, out string error)
        {
            layout = null;
            RoomLayout read;
            try { read = JsonUtility.FromJson<RoomLayout>(json); }
            catch (ArgumentException e) { error = "it isn't valid JSON: " + e.Message; return false; }
            if (read == null) { error = "it is empty"; return false; }
            error = read.Check();
            if (error != null) return false;
            layout = read;
            return true;
        }

        /// <summary>The kit's layout in the project (Data/Rooms/NeonRoom.layout.json).</summary>
        internal static bool TryLoad(out RoomLayout layout, out string error)
        {
            layout = null;
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(Path);
            if (text == null) { error = $"'{Path}' was not found"; return false; }
            if (!TryRead(text.text, out layout, out error)) { error = $"'{System.IO.Path.GetFileName(Path)}': {error}"; return false; }
            return true;
        }

        /// <summary>The project path of an item's manifest, or null if its folder isn't there: modelled in the kit, or from Poly Haven.</summary>
        internal static string ManifestPath(string id)
        {
            foreach (string root in ManifestRoots)
            {
                string path = $"{root}/{id}/{id}{ItemBuilder.ManifestSuffix}";
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(path) != null) return path;
            }
            return null;
        }

        static readonly string[] ManifestRoots = { "Assets/Models/Modelled", "Assets/Models/PolyHaven" };

        internal ZoneSpec Zone(string name) => zones.FirstOrDefault(z => z.name == name);

        internal float[] ShelfTops(string item) => shelves.FirstOrDefault(s => s.item == item)?.tops;

        string Check()
        {
            if (version != CurrentVersion) return $"its version is {version}, this kit reads version {CurrentVersion}";
            if (room.size.x <= 0f || room.size.y <= 0f || room.size.z <= 0f) return "the room's size must be above zero in x, y and z";
            var names = new HashSet<string>();
            foreach (ZoneSpec zone in zones)
            {
                if (string.IsNullOrEmpty(zone.name)) return "a zone has no name";
                if (!names.Add(zone.name)) return $"the zone '{zone.name}' is listed twice";
                if (zone.min.x >= zone.max.x || zone.min.z >= zone.max.z) return $"the zone '{zone.name}' has its min at or beyond its max";
            }
            float halfX = room.size.x * 0.5f, halfZ = room.size.z * 0.5f;   // the garage bay sits beyond the east wall (its zone bounds it)
            foreach (ShelfSpec shelf in shelves)
                if (string.IsNullOrEmpty(shelf.item) || shelf.tops.Length == 0) return "a 'shelves' entry needs an item and at least one top";

            var seen = new HashSet<string>();
            for (int i = 0; i < items.Length; i++)
            {
                ItemSpec it = items[i];
                string label = $"item #{i + 1} ({(string.IsNullOrEmpty(it.item) ? "no name" : it.item)})";
                if (string.IsNullOrEmpty(it.item)) return $"{label} has no 'item'";
                ZoneSpec zone = Zone(it.zone);
                if (zone == null) return $"{label} is in the zone '{it.zone}', which isn't listed";
                if (!zone.Contains(it.position.x, it.position.z)) return $"{label} is outside its zone '{it.zone}'";
                if ((Mathf.Abs(it.position.x) > halfX || Mathf.Abs(it.position.z) > halfZ) && it.zone != Garage) return $"{label} is outside the room";
                if (it.count < 1) return $"{label} has a count below 1";
                if (it.stack != "none" && it.stack != "pile" && it.stack != "row" && it.stack != "tower") return $"{label} has the stack '{it.stack}': use none, pile, row or tower";
                if (it.stack == "tower" && it.count != 1) return $"{label} is a tower: its size comes from the graphics level, so leave 'count' at 1";
                if (it.count > 1 && it.stack == "none") return $"{label} has {it.count} copies and no stack: use pile or row";

                string stand = it.stand ?? "";
                if (stand == "floor") it.standKind = StandKind.Floor;
                else if (stand == "fixed") it.standKind = StandKind.Fixed;
                else if (stand == "wall") it.standKind = StandKind.Wall;
                else if (stand == "hang")
                {
                    it.standKind = StandKind.Hang;
                    if (!(it.drop > 0f)) return $"{label} hangs, so its 'drop' (the rope's length) must be above zero";
                    if (it.position.y > room.size.y + 1e-4f) return $"{label} hangs from a hook {it.position.y} m up, above the room's {room.size.y} m ceiling";
                    if (it.drop > it.position.y) return $"{label} hangs {it.drop} m from a hook only {it.position.y} m up: it would be under the floor";
                    if (it.count != 1) return $"{label} hangs: one copy to a hook";
                }
                else if (stand.StartsWith("on:", StringComparison.Ordinal))
                {
                    it.standKind = StandKind.On;
                    string target = stand.Substring(3);
                    int hash = target.IndexOf('#');
                    if (hash >= 0)
                    {
                        if (!int.TryParse(target.Substring(hash + 1), out it.shelf) || it.shelf < 0) return $"{label} has the shelf number '{target.Substring(hash + 1)}'";
                        target = target.Substring(0, hash);
                    }
                    it.host = target;
                    if (it.host.Length == 0) return $"{label} stands on nothing: write on:<item>";
                    if (!seen.Contains(it.host)) return $"{label} stands on '{it.host}', which isn't placed before it";
                    if (it.shelf >= 0)
                    {
                        float[] tops = ShelfTops(it.host);
                        if (tops == null) return $"{label} stands on a shelf of '{it.host}', which the 'shelves' table doesn't list";
                        if (it.shelf >= tops.Length) return $"{label} stands on shelf {it.shelf} of '{it.host}', which has {tops.Length}";
                    }
                }
                else return $"{label} has the stand '{stand}': use floor, on:<item>, fixed, wall or hang";
                if (it.stack == "tower" && (it.standKind != StandKind.On || it.shelf >= 0)) return $"{label} is a tower: it stands on the top of an item (on:<item>)";
                seen.Add(it.item);
            }
            return null;
        }
    }
}
