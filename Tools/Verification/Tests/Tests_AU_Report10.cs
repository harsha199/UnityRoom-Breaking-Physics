using System;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

static class AUR_Report10
{
    /// <summary>A wav's length from its header.</summary>
    static double Seconds(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        T.Check(new string(r.ReadChars(4)) == "RIFF", path + " is not a wav (a Git LFS pointer? run git lfs pull)");
        r.ReadInt32(); r.ReadChars(4);
        int bytesPerSecond = 0;
        while (true)
        {
            string chunk = new string(r.ReadChars(4));
            int size = r.ReadInt32();
            if (chunk == "data") return (double)size / bytesPerSecond;
            byte[] body = r.ReadBytes(size + (size & 1));
            if (chunk == "fmt ") bytesPerSecond = BitConverter.ToInt32(body, 8);
        }
    }

    [Test]
    static void AU01_NoHitSoundIsLongerThan3Seconds()
    {
        // rolling, the calm sounds and the room's hum are meant to go on; everything else is one blow
        var long_ = Directory.GetFiles(Path.Combine(FakeProject.KitRoot, "Assets", "_Project", "Audio"), "*.wav", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).Contains("_roll_") && !Path.GetFileName(f).StartsWith("room_tone") && !Path.GetFileName(f).StartsWith("rope_creak") && !Path.GetFileName(f).Contains("_hiss_") && !Path.GetFileName(f).Contains("_pour_"))
            .Where(f => !Path.GetFileName(f).StartsWith("calm_") && Seconds(f) > 3.0).Select(f => Path.GetFileName(f) + $" {Seconds(f):F0} s").ToArray();
        T.Check(long_.Length == 0, "longer than 3 s: " + string.Join(", ", long_));
    }

    [Test]
    static void AU02_TheSwingsLoudnessDoesNotDependOnWhatLeads()
    {
        // a blade swung edge first was half as loud as its flat, so a full axe swing sounded quieter than a tap
        Room.Build();
        SoftSoundBank bank = SoftSounds.Bank;
        double Power(float speed, float edge)
        {
            float mix = SwingVoice.Brightness(speed, edge) * Mathf.PI * 0.5f, loud = SwingVoice.Loudness(speed);
            return Math.Pow(bank.swingLow.volume * loud * Mathf.Cos(mix), 2) + Math.Pow(bank.swingEdge.volume * loud * Mathf.Sin(mix), 2);
        }
        foreach (float speed in new[] { 8f, 25f, 45f })
            T.Check(Math.Abs(Power(speed, 1f) / Power(speed, 0f) - 1.0) < 0.05, $"at {speed} m/s the edge is {Power(speed, 1f) / Power(speed, 0f):F2} times as loud as the flat");
    }

    [Test]
    static void AU03_ResetRoomPutsThePlayerBack()
    {
        Room.Build();
        var player = Sim.FindAll<PlayerController>().First();
        Sim.Run(0.2f);
        Vector3 start = player.transform.position;
        player.transform.position = start + new Vector3(3f, 0f, -4f);
        RoomReset.Run();
        T.Check(Vector3.Distance(player.transform.position, start) < 0.1f, $"left at {player.transform.position}, started at {start}");
    }

    [Test]
    static void AU04_APlayerWhoFallsOutComesBack()
    {
        Room.Build();
        var player = Sim.FindAll<PlayerController>().First();
        Sim.Run(0.2f);
        Vector3 start = player.transform.position;
        player.transform.position = new Vector3(start.x + 60f, start.y - 8f, start.z);
        Sim.Run(0.2f);
        T.Check(Vector3.Distance(player.transform.position, start) < 0.2f, $"still at {player.transform.position}");
    }
}
