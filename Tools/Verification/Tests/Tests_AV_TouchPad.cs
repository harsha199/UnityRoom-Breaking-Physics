using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.InputSystem;

static class AVT_TouchPad
{
    static RectTransform Find(string name) => Sim.FindAll<RectTransform>().FirstOrDefault(r => r.name == name);

    [Test]
    static void AV01_ThePhoneShowsAStickOnTheLeftAndAClusterOnTheRight()
    {
        Room.Build(mobile: true);
        Sim.Step();
        foreach (string name in new[] { "Move Stick", "Swing Button", "Drop Button", "Weapons Button", "Next Button" })
            T.Check(Find(name) != null, "no " + name);
        T.Check(Find("Move Stick").anchorMin.x == 0f, "the stick is on the left");
        foreach (string name in new[] { "Drop Button", "Weapons Button", "Next Button" })
            T.Check(Find(name).anchorMin.x == 1f && Find(name).anchorMin.y == 0f, name + " sits round the hit button");
        string[] round = { "Swing Button", "Drop Button", "Weapons Button", "Next Button", "Overdrive Button" };
        for (int i = 0; i < round.Length; i++)
            for (int j = i + 1; j < round.Length; j++)
            {
                RectTransform a = Find(round[i]), b = Find(round[j]);
                Vector2 Mid(RectTransform r) => r.anchoredPosition + new Vector2((0.5f - r.pivot.x) * r.sizeDelta.x, (0.5f - r.pivot.y) * r.sizeDelta.y);
                T.Check((Mid(a) - Mid(b)).magnitude >= (a.sizeDelta.x + b.sizeDelta.x) * 0.5f, round[i] + " overlaps " + round[j]);
            }
    }

    [Test]
    static void AV02_TheStickFollowsTheThumbAndGoesBack()
    {
        Room.Build(mobile: true);
        Sim.Step();
        RectTransform stick = Find("Move Stick");
        Vector2 rest = stick.anchoredPosition;
        FakeInput.Touch(1, UnityEngine.InputSystem.TouchPhase.Began, new Vector2(500f, 400f), Vector2.zero);
        Sim.Step();
        FakeInput.Touch(1, UnityEngine.InputSystem.TouchPhase.Moved, new Vector2(500f, 900f), Vector2.zero);
        Sim.Step();
        Sim.Step();
        var pad = stick.GetComponent<TouchStick>();
        T.Check(pad.Knob.y > 50f && Mathf.Abs(pad.Knob.x) < 1f, "the knob did not go up: " + pad.Knob);
        T.Check(((Vector2)stick.position - new Vector2(500f, 400f)).magnitude < 1f, "the stick is not under the thumb: " + stick.position);
        FakeInput.Touch(1, UnityEngine.InputSystem.TouchPhase.Ended, new Vector2(500f, 900f), Vector2.zero);
        Sim.Step();
        Sim.Step();
        T.Check(pad.Knob == Vector2.zero && (stick.anchoredPosition - rest).magnitude < 1f, "did not go back to rest");
    }
}
