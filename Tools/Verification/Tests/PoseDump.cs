using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Look-dev: plays the game's own code in third person and writes the player's bones at chosen moments, for a picture of the
/// real model in Blender (Tools/ContentGen/character/motion.py).
/// Usage: dotnet run --project Tools/Verification/Tests -- --dump-poses file.json
/// </summary>
static class PoseDump
{
    const float Dt = 1f / 60f;
    static readonly List<string> s_frames = new List<string>();

    public static string Write(string file)
    {
        s_frames.Clear();
        Room.Build(character: true);
        GameSettings.ThirdPerson = true;
        Room.Player.transform.position = new Vector3(-0.6f, 0f, -1.6f);
        Sim.Run(1.2f, Dt);
        Room.Equip("baseball_bat");
        Look(0f, 0f);
        Sim.Run(1f, Dt);
        Shot("idle");
        Walk("walk", 5, 0.10f, Keyboard.current.wKey);
        Walk("left", 3, 0.12f, Keyboard.current.aKey);
        Walk("back", 3, 0.12f, Keyboard.current.sKey);
        Walk("right_forward", 3, 0.12f, Keyboard.current.wKey, Keyboard.current.dKey);
        Room.Controller.walkSpeed = 1.3f;
        Walk("slow", 4, 0.14f, Keyboard.current.wKey);
        Room.Controller.walkSpeed = 2.75f;
        Room.Player.transform.position = new Vector3(-0.6f, 0f, -1.6f);
        Sim.Run(0.6f, Dt);
        Swing("swing", 0f);
        Swing("chop", 50f);
        Reach("reach_bat", "baseball_bat", 2.3f, 0f);
        Reach("reach_high", "baseball_bat", 1.9f, -20f);
        Reach("reach_knife", "chef_knife", 2.3f, 0f);
        Room.Equip("baseball_bat");
        Room.Player.transform.position = new Vector3(-0.6f, 0f, -1.6f);
        Look(0f, 55f);
        Sim.Run(0.6f, Dt);
        Shot("look_down");
        Look(0f, -45f);
        Sim.Run(0.6f, Dt);
        Shot("look_up");
        Look(0f, 0f);
        Sim.Run(0.5f, Dt);
        Turn("turn");
        Room.Equip("stones");
        Sim.Run(0.4f, Dt);
        Shot("stone_idle");
        Throw("throw");
        foreach (string id in Room.Arsenal.weapons.Select(w => w.id).Where(i => i != "stones"))
        {
            Room.Equip(id);
            Sim.Run(0.5f, Dt);
            Shot("hold_" + id);
        }
        GameSettings.ThirdPerson = false;
        Room.Player.transform.position = new Vector3(-0.6f, 0f, -1.6f);
        Room.Equip("baseball_bat");
        Look(0f, 0f);
        Sim.Run(0.8f, Dt);
        Shot("fp_idle");
        Look(0f, 60f);
        Sim.Run(0.8f, Dt);
        Shot("fp_down");
        Look(0f, 80f);
        Sim.Run(0.5f, Dt);
        Shot("fp_floor");
        Look(0f, 55f);
        FakeInput.Press(Keyboard.current.wKey);
        Sim.Run(0.75f, Dt);
        for (int i = 0; i < 3; i++) { Shot("fp_walk" + i); Sim.Run(0.12f, Dt); }
        FakeInput.Release(Keyboard.current.wKey);
        Swing("fp_swing", 15f);
        Swing("fp_chop", 50f);
        File.WriteAllText(file, "[" + string.Join(",\n", s_frames) + "]\n");
        return $"wrote {s_frames.Count} poses to {file}";
    }

    static void Look(float yaw, float pitch)
    {
        Vector3 e = Room.Cam.transform.eulerAngles;
        for (int i = 0; i < 4; i++)
        {
            Transform t = PlayerView.Current.Shown.transform;
            e = t.eulerAngles;
            FakeInput.MouseDelta(new Vector2(Mathf.DeltaAngle(e.y, yaw) / Room.Controller.mouseSensitivity, -Mathf.DeltaAngle(e.x, pitch) / Room.Controller.mouseSensitivity));
            Sim.Step(Dt);
        }
    }

    static void Walk(string name, int shots, float gap, params UnityEngine.InputSystem.Controls.KeyControl[] keys)
    {
        Room.Player.transform.position = new Vector3(-0.6f, 0f, -1.6f);
        Look(0f, 0f);
        Sim.Run(0.5f, Dt);
        foreach (var k in keys) FakeInput.Press(k);
        Sim.Run(0.55f, Dt);
        for (int i = 0; i < shots; i++) { Shot($"{name}{i}"); Sim.Run(gap, Dt); }
        foreach (var k in keys) FakeInput.Release(k);
        Sim.Run(0.1f, Dt);
        Shot(name + "_stop");
        Sim.Run(0.5f, Dt);
    }

    static void Turn(string name)
    {
        for (int i = 0; i < 24; i++)
        {
            FakeInput.MouseDelta(new Vector2(5f / Room.Controller.mouseSensitivity, 0f));
            Sim.Step(Dt);
            if (i % 8 == 7) Shot($"{name}{i / 8}");
        }
        Sim.Run(0.12f, Dt);
        Shot(name + "_after");
        Sim.Run(0.6f, Dt);
    }

    static void Swing(string name, float pitch)
    {
        Look(0f, pitch);
        Sim.Run(0.4f, Dt);
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(Dt);
        Sim.Run(1.0f, Dt);
        Shot(name + "_wound");
        FakeInput.Release(Mouse.current.leftButton);
        int k = 0;
        for (int i = 0; i < 40 && k < 6; i++)
        {
            Sim.Step(Dt);
            if (Room.Swing.IsSwinging || k > 0 && i % 3 == 0) Shot($"{name}{k++}_{Room.Swing.Through01:0.00}");
        }
        Sim.Run(1.2f, Dt);
    }

    /// <summary>A chop at a thing far before her: the weapon goes out to it and she has to go with it.</summary>
    static void Reach(string name, string weapon, float far, float pitch)
    {
        Room.Equip(weapon);
        Room.Player.transform.position = new Vector3(200f, 0f, 0f);
        float below = Room.Swing.chopBelowAngle;
        Room.Swing.chopBelowAngle = -90f;
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.transform.localScale = Vector3.one * 0.25f;
        block.transform.position = Room.Controller.cameraPivot.position + Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward * (far + 0.12f);
        Vector3 to = block.transform.position - PlayerView.Current.Shown.transform.position;
        for (int i = 0; i < 6; i++)
        {
            Look(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg);
            to = block.transform.position - PlayerView.Current.Shown.transform.position;
        }
        Sim.Run(0.4f, Dt);
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(Dt);
        Sim.Run(0.9f, Dt);
        FakeInput.Release(Mouse.current.leftButton);
        int k = 0;
        for (int i = 0; i < 40; i++)
        {
            Sim.Step(Dt);
            if (Room.Swing.IsSwinging && Room.Swing.Through01 > 0.25f * k) Shot($"{name}{k++}");
        }
        Sim.Run(0.8f, Dt);
        Room.Swing.chopBelowAngle = below;
        UnityEngine.Object.Destroy(block);
    }

    static void Throw(string name)
    {
        FakeInput.Press(Mouse.current.leftButton);
        Sim.Step(Dt);
        Sim.Run(0.8f, Dt);
        Shot(name + "_wound");
        FakeInput.Release(Mouse.current.leftButton);
        for (int i = 0; i < 20; i++)
        {
            Sim.Step(Dt);
            if (i % 4 == 1) Shot($"{name}{i / 4}");
        }
        Sim.Run(1f, Dt);
    }

    static string N(float x) => x.ToString("0.#####", CultureInfo.InvariantCulture);
    static string V(Vector3 v) => $"[{N(v.x)},{N(v.y)},{N(v.z)}]";
    static string Q(Quaternion q) => $"[{N(q.x)},{N(q.y)},{N(q.z)},{N(q.w)}]";

    public static void Shot(string name)
    {
        BodyMotion m = PlayerBody.Current.Motion;
        Camera cam = PlayerView.Current.Shown;
        MeleeWeapon weapon = Room.Swing.Current;
        Quaternion back = Quaternion.Inverse(m.RootTurn);
        string held = weapon != null && weapon.gripMain != null
            ? $"\"weapon\":\"{Room.Arsenal.Current.id}\",\"grip\":[{V(back * (weapon.gripMain.position - m.Root))},{Q(back * weapon.gripMain.rotation)}]," : "";
        s_frames.Add($"{{\"name\":\"{name}\",{held}\"camera\":[{V(back * (cam.transform.position - m.Root))},{Q(back * cam.transform.rotation)},{N(cam.fieldOfView)}],"
            + $"\"missing\":{N(m.Missing)},\"at\":[{string.Join(",", m.rig.at.Select(V))}],\"turn\":[{string.Join(",", m.rig.turn.Select(Q))}]}}");
    }
}
