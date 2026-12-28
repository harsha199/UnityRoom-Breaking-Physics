using System.IO;
using System.Linq;
using FakeUnity;
using UnityEngine;

/// <summary>4.3 look-dev twin: the room dump that Blender renders holds the room as the bake will see it.</summary>
static class AH_Twin
{
    [Test]
    static void AH07_TheRoomDump_ListsTheTables_APlate_EveryLight_AndNotThePlayersHands()
    {
        string file = Path.Combine(Path.GetTempPath(), "rageroom_dump_" + System.Guid.NewGuid().ToString("N") + ".json");
        try
        {
            RoomDump.Write(file);
            string json = File.ReadAllText(file);
            T.Check(json.Contains("\"name\":\"wooden_table_02\""), "the dining table is in the dump");
            T.Check(json.Contains("\"mesh\":\"dinner_plate\""), "a plate is in the dump");
            foreach (Light light in Sim.FindAll<Light>().Where(l => l.enabled && l.gameObject.activeInHierarchy))
                T.Check(json.Contains("\"name\":\"" + light.name.Replace("\"", "\\\"") + "\""), light.name + ": in the dump");
            T.Check(!json.Contains("\"name\":\"Hand_R\""), "the player's hands stay with the player, not in the room renders");
            T.Check(json.Contains("\"geometry\": ["), "generated meshes carry their vertices");
        }
        finally { File.Delete(file); }
    }
}
