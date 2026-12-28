using System.Collections.Generic;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// What an item does besides break (spec §6.2, §6.10): the screens that glow, the printer that throws paper, the
    /// cooler bottle that leaks and the dishwasher door that opens. They are components added to the item's prefab when it is
    /// built, keyed by the manifest's id: the model files stay plain data.
    /// </summary>
    internal static class ItemBehaviours
    {
        internal const string Monitor = "monitor", Printer = "printer", Cooler = "cooler_bottle", Door = "dishwasher_door",
            Dishwasher = "dishwasher", Paper = "paper_sheet", ScreenMaterial = "Glass_Screen";

        /// <summary>Adds the item's behaviour to the prefab being built, if it has any.</summary>
        internal static void Attach(GameObject root, ModelManifest m)
        {
            switch (m.id)
            {
                case Monitor: AttachScreen(root); break;
                case Printer: AttachPrinter(root, m); break;
                case Cooler: AttachCooler(root); break;
                case Door: root.AddComponent<DishwasherDoor>(); break;
            }
        }

        /// <summary>Has behaviour, but the prefab on disk was built without it.</summary>
        internal static bool IsMissingFrom(GameObject prefab, ModelManifest m)
        {
            switch (m.id)
            {
                case Monitor: return prefab.GetComponent<ScreenGlow>() == null;
                case Printer: return prefab.GetComponent<global::RageRoom.Printer>() == null;
                case Cooler: return prefab.GetComponent<LeakingBottle>() == null;
                case Door: return prefab.GetComponent<DishwasherDoor>() == null;
                default: return false;
            }
        }

        static void AttachScreen(GameObject root)
        {
            var glow = root.AddComponent<ScreenGlow>();
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] != null && slots[i].name.StartsWith(ScreenMaterial))
                    {
                        glow.screenRenderer = renderer;
                        glow.screenSlot = i;
                        glow.darkMaterial = slots[i];
                    }
            }
            glow.litMaterial = RoomLook.Get(RoomLook.ScreenLit);
            // A screen's hiss: the recorded one at a high pitch, quiet; the crackle when it gives out.
            AudioContent.FillRecorded(ref glow.hiss, "extinguisher.hiss", 0.5f, new Vector2(1f, 1f));
            AudioContent.FillRecorded(ref glow.crackle, "electronics.crackle", 0.9f, new Vector2(0.95f, 1.05f));
            glow.sparks = FxContent.Effect(FxContent.Sparks);
        }

        static void AttachPrinter(GameObject root, ModelManifest m)
        {
            var printer = root.AddComponent<global::RageRoom.Printer>();
            // The out tray is on top, a little behind the middle of the printer, and its front is the item's +Z.
            Vector3 size = m.boundsMax - m.boundsMin;
            printer.trayPosition = new Vector3((m.boundsMin.x + m.boundsMax.x) * 0.5f, m.boundsMin.y + size.y * 0.85f,
                (m.boundsMin.z + m.boundsMax.z) * 0.5f + size.z * 0.05f);
            string path = RoomLayout.ManifestPath(Paper);
            if (path != null && ItemBuilder.TryLoad(path, out ModelManifest sheet, out _))
                printer.sheetPrefab = ItemBuilder.EnsureItem(sheet, out _, out _);
        }

        static void AttachCooler(GameObject root)
        {
            var bottle = root.AddComponent<LeakingBottle>();
            bottle.waterMaterial = RoomLook.Get(RoomLook.Water);
            AudioContent.FillRecorded(ref bottle.flow, "extinguisher.hiss", 0.6f, new Vector2(1f, 1f));
        }

        /// <summary>Hangs each placed door on the dishwasher nearest to it.</summary>
        internal static void Wire(IEnumerable<GameObject> doors, IEnumerable<GameObject> dishwashers)
        {
            foreach (GameObject door in doors)
            {
                var component = door.GetComponent<DishwasherDoor>();
                if (component == null) continue;
                Rigidbody best = null;
                float bestDistance = float.MaxValue;
                foreach (GameObject washer in dishwashers)
                {
                    float d = (washer.transform.position - door.transform.position).sqrMagnitude;
                    if (d < bestDistance) { bestDistance = d; best = washer.GetComponent<Rigidbody>(); }
                }
                component.body = best;
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }
        }
    }
}
