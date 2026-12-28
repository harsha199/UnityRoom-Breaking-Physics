using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>4.2.1 "Fixes": menus own the screen, the tabbed weapon menu, brightness, the calmer look, Photo Tour.</summary>
static partial class AG_Fixes
{
    static void Tap(UnityEngine.InputSystem.Controls.KeyControl key)
    {
        FakeInput.Press(key);
        Sim.Step();
        FakeInput.Release(key);
        Sim.Step();
    }

    static bool Shown(string canvasName)
    {
        Canvas canvas = Sim.FindAll<Canvas>().FirstOrDefault(c => c.gameObject.name == canvasName);
        T.Check(canvas != null, "the room has the " + canvasName + " canvas");
        return canvas.enabled && canvas.gameObject.activeInHierarchy;
    }

    static readonly string[] Hud = { "Tutorial", "Damage Bill", "Touch UI", "HUD Fx" };

    static void HudIs(bool shown, string when)
    {
        foreach (string name in Hud)
            T.Check(Shown(name) == shown, $"{when}: the {name} canvas is {(shown ? "shown" : "hidden")}");
    }

    [Test]
    static void AG01_MenusHideTheHud_AndClosingInAnyOrderBringsItBack()
    {
        Room.Build(tutorial: true);
        Sim.Step();
        HudIs(true, "playing");
        WeaponMenu menu = Sim.FindAll<WeaponMenu>().Single();
        PauseMenu pause = Sim.FindAll<PauseMenu>().Single();

        menu.Open(); Sim.Step();
        HudIs(false, "weapon menu open");
        menu.Close(); Sim.Step();
        HudIs(true, "weapon menu closed");

        pause.Open(); Sim.Step();
        HudIs(false, "pause menu open");
        pause.OpenWeapons(); Sim.Step(); // Weapons on the pause menu: the pause menu gives way to the weapon menu
        HudIs(false, "weapon menu opened from the pause menu");
        menu.Close(); Sim.Step();
        HudIs(true, "weapon menu closed");

        // two menus counted at once (the pause menu refuses to open over the weapon menu, so count them directly)
        MenuState.Push(menu); MenuState.Push(pause); MenuState.Push(pause);
        MenuState.Pop(menu); Sim.Step();
        HudIs(false, "one of two menus closed");
        MenuState.Pop(pause); Sim.Step();
        HudIs(true, "both closed");
        T.Check(!MenuState.AnyOpen, "no menu is counted open");
    }

    [Test]
    static void AG02_TheDebugReadout_DrawsNothingUnderAMenu()
    {
        Room.Build();
        Sim.Step();
        DebugHud hud = Sim.FindAll<DebugHud>().Single();
        Sim.Run(0.5f);
        GUI.s_labels.Clear();
        Messages.SendAll(hud.gameObject, "OnGUI");
        T.Check(GUI.s_labels.Count > 0, "the readout draws while playing");
        Sim.FindAll<WeaponMenu>().Single().Open();
        Sim.Step();
        GUI.s_labels.Clear();
        Messages.SendAll(hud.gameObject, "OnGUI");
        T.Check(GUI.s_labels.Count == 0, "and nothing while the weapon menu is open");
    }
    static WeaponMenu Menu => Sim.FindAll<WeaponMenu>().Single();

    static int[] ShownGroups(WeaponMenu menu) =>
        menu.cards.Where(c => c.gameObject.activeInHierarchy).Select(c => (int)c.def.group).Distinct().ToArray();

    [Test]
    static void AG03_TheWeaponMenu_HasFourTabs_EachShowsOnlyItsGroup_AndOpensOnTheHeldWeaponsTab()
    {
        Room.Build();
        Sim.Step();
        WeaponMenu menu = Menu;
        WeaponPicker picker = menu.picker;
        T.Check(picker.tabs.Length == 4, "four tabs (" + picker.tabs.Length + ")");
        string[] names = picker.tabs.Select(t => t.GetComponentInChildren<UnityEngine.UI.Text>(true).text).ToArray();
        T.Check(names.SequenceEqual(new[] { "SMASH", "CUT", "THROW", "SPRAY" }), "named SMASH, CUT, THROW, SPRAY (" + string.Join(",", names) + ")");
        Room.Equip("antique_katana_01");
        menu.Open();
        Sim.Step();
        T.Check(picker.Group == 1 && ShownGroups(menu).SequenceEqual(new[] { 1 }), "with the katana in hand it opens on CUT, showing only blades");
        T.Check(menu.cards.Count(c => c.gameObject.activeInHierarchy) == 5, "five blades shown");
        for (int g = 0; g < 4; g++)
        {
            picker.ShowGroup(g);
            Sim.Step();
            int count = menu.cards.Count(c => c.def != null && (int)c.def.group == g);
            T.Check(ShownGroups(menu).SequenceEqual(new[] { g }) && menu.cards.Count(c => c.gameObject.activeInHierarchy) == count,
                $"tab {names[g]} shows its {count} weapons and nothing else");
        }
        picker.tabs[2].GetComponent<UiClick>().OnPointerClick(null);
        Sim.Step();
        T.Check(picker.Group == 2, "clicking the THROW tab shows THROW");
        menu.Close();
    }

    [Test]
    static void AG04_QAndE_ChangeTabs_AndCardsAreLargeAndLabelled()
    {
        Room.Build();
        Sim.Step();
        WeaponMenu menu = Menu;
        Room.Equip("baseball_bat");
        menu.Open();
        Sim.Step();
        T.Check(menu.picker.Group == 0, "the bat opens SMASH");
        Tap(Keyboard.current.eKey);
        T.Check(menu.picker.Group == 1, "E moves to the next tab");
        Tap(Keyboard.current.qKey);
        Tap(Keyboard.current.qKey);
        T.Check(menu.picker.Group == 3, "Q from the first tab wraps to the last");
        T.Check(menu.IsOpen && Room.Swing.Current == Room.Hand("baseball_bat"), "changing tabs takes no weapon and keeps the menu open");
        foreach (WeaponCard c in menu.cards)
        {
            var r = (RectTransform)c.transform;
            T.Check(r.sizeDelta.x >= 280f && r.sizeDelta.y >= 190f, $"{c.def.id}'s card is large ({r.sizeDelta})");
            T.Check(c.nameLabel.fontSize >= 28, $"{c.def.id}'s name is at least 28 px ({c.nameLabel.fontSize})");
            T.Check(c.powerValue != null && c.speedValue != null && c.reachValue != null, $"{c.def.id}'s bars show numbers");
        }
        WeaponCard bat = menu.cards.First(c => c.def.id == "baseball_bat");
        T.Check(bat.powerValue.text == Mathf.RoundToInt(bat.def.power01 * 10f).ToString(), "power reads 0-10 (" + bat.powerValue.text + ")");
        menu.Close();
    }
}
