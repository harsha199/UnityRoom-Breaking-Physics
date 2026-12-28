using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Sound-dev: swings every weapon with the kit's own code and writes how its tip moved, 60 frames a second, for
/// Tools/ContentGen/audio/make_weapon_page.py. Usage: dotnet run --project Tools/Verification/Tests -- --dump-swings file.json
/// Per weapon a tap and a full swing in empty air, from the frame the button is let go: [tip speed m/s, SwingVoice's share
/// for the phase (1 striking, less in recovery), how far the edge leads 0..1].
/// </summary>
static class SwingDump
{
    const float Dt = 1f / 60f;

    public static string Write(string file)
    {
        Room.Build();
        Room.StandAndAim(new Vector3(-0.6f, 1.4f, -1.6f), 1.5f);
        var weapons = new List<string>();
        foreach (string id in Room.Arsenal.weapons.Where((w, i) => i < Room.Arsenal.hands.Length && Room.Arsenal.hands[i] != null).Select(w => w.id).ToArray())
        {
            Room.Equip(id);
            string tap = Swing(0f);
            Sim.Run(0.5f);
            string full = Swing(1.6f);
            Sim.Run(0.5f);
            weapons.Add($"\"{id}\":{{\"tap\":{tap},\n\"full\":{full}}}");
        }
        File.WriteAllText(file, "{" + string.Join(",\n", weapons) + "}\n");
        return $"wrote {weapons.Count} weapons to {file}";
    }

    static string Swing(float charge)
    {
        MeleeWeapon weapon = Room.Swing.Current;
        Blade blade = weapon.GetComponent<Blade>();
        Vector3 Hand() => weapon.grip != null ? weapon.grip.position : weapon.transform.position;
        Transform far = weapon.strikePoints.Where(p => p != null).OrderByDescending(p => (p.position - Hand()).sqrMagnitude).First();
        Vector3 Edge() => blade != null ? blade.WorldEdge : Vector3.zero;

        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(Dt);
        if (charge > 0f) Sim.Run(charge, Dt);
        FakeInput.Release(Mouse.current.leftButton);
        var frames = new List<string>();
        Vector3 tip = far.position, shaft = (tip - Hand()).normalized, edge = Edge();
        do
        {
            Sim.Step(Dt);
            Vector3 newTip = far.position, newShaft = (newTip - Hand()).normalized, newEdge = Edge();
            Vector3 velocity = (newTip - tip) / Dt, along = (newShaft + shaft).normalized;
            Vector3 across = velocity - along * Vector3.Dot(velocity, along);
            float led = Mathf.Abs(Vector3.Dot(across.normalized, (newEdge + edge).normalized));
            float share = weapon.IsStriking ? 1f : Room.Swing.IsCharging ? SwingVoice.WindUpShare : SwingVoice.RecoverShare;
            frames.Add(string.Format(CultureInfo.InvariantCulture, "[{0:F2},{1:F1},{2:F2}]", velocity.magnitude, share, led));
            (tip, shaft, edge) = (newTip, newShaft, newEdge);
        } while (Room.Swing.IsBusy && frames.Count < 300);
        return "[" + string.Join(",", frames) + "]";
    }
}
