using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Stands the room's vehicles on their tyres: each wheel gets a <see cref="VehicleTyre"/> and each frame a
    /// <see cref="VehicleSag"/> holding the parts and wheels that are nearest to it. A new vehicle is one line in
    /// <see cref="Vehicles"/>: its frame, its wheels, and the start of its parts' ids.
    /// </summary>
    internal static class VehicleWiring
    {
        readonly struct Vehicle
        {
            public readonly string prefix, frame;
            public readonly string[] wheels;
            public Vehicle(string prefix, string frame, params string[] wheels) { this.prefix = prefix; this.frame = frame; this.wheels = wheels; }
        }

        static readonly Vehicle[] Vehicles = { new Vehicle("suv_", "suv_frame", "suv_wheel", "suv_wheel_r") };

        /// <summary>Wires up what was placed: (layout item id, the copy in the scene).</summary>
        internal static void Wire(IReadOnlyList<KeyValuePair<string, GameObject>> placed)
        {
            foreach (Vehicle vehicle in Vehicles)
            {
                var frames = new List<GameObject>();
                foreach (var p in placed) if (p.Key == vehicle.frame) frames.Add(p.Value);
                if (frames.Count == 0) continue;

                // the tyre bends a copy of the wheel's mesh, which needs a CPU copy of it
                foreach (string wheel in vehicle.wheels)
                {
                    string path = RoomLayout.ManifestPath(wheel);
                    if (path != null && ItemBuilder.TryLoad(path, out ModelManifest manifest, out _)) ItemBuilder.KeepReadable(manifest);
                }

                var body = new List<Transform>[frames.Count];
                var tyres = new List<VehicleTyre>[frames.Count];
                for (int i = 0; i < frames.Count; i++)
                {
                    body[i] = new List<Transform> { frames[i].transform };
                    tyres[i] = new List<VehicleTyre>();
                }
                foreach (var p in placed)
                {
                    if (p.Key == vehicle.frame || !p.Key.StartsWith(vehicle.prefix) || p.Value == null) continue;
                    int nearest = 0;
                    for (int i = 1; i < frames.Count; i++)
                        if ((frames[i].transform.position - p.Value.transform.position).sqrMagnitude
                            < (frames[nearest].transform.position - p.Value.transform.position).sqrMagnitude) nearest = i;
                    if (System.Array.IndexOf(vehicle.wheels, p.Key) < 0) { body[nearest].Add(p.Value.transform); continue; }
                    VehicleTyre tyre = p.Value.GetComponent<VehicleTyre>();
                    if (tyre == null) tyre = p.Value.AddComponent<VehicleTyre>();
                    AudioContent.FillRecorded(ref tyre.hiss, "extinguisher.hiss", 0.8f, new Vector2(1f, 1f));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(tyre);
                    tyres[nearest].Add(tyre);
                }
                for (int i = 0; i < frames.Count; i++)
                {
                    VehicleSag sag = frames[i].GetComponent<VehicleSag>();
                    if (sag == null) sag = frames[i].AddComponent<VehicleSag>();
                    sag.body = body[i].ToArray();
                    sag.tyres = tyres[i].ToArray();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(sag);
                }
            }
        }
    }
}
