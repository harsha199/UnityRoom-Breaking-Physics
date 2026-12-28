using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>The UI kit (Part 3a, Milestone 1): theme, tweens, focus, screens, buttons.</summary>
static class AA_UiKit
{
    static void Play()
    {
        Sim.Reset();
        FakeProject.Reset();
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
    }

    [Test]
    static void AA01_Easing_StartsAtZero_EndsAtOne_AndNeverGoesBackwardsExceptTheBackOvershoot()
    {
        foreach (UiEase e in new[] { UiEase.Linear, UiEase.OutCubic, UiEase.InOutCubic, UiEase.OutBack })
        {
            T.Near(UiTween.Ease(e, 0f), 0f, 1e-6f, e + " starts at 0");
            T.Near(UiTween.Ease(e, 1f), 1f, 1e-6f, e + " ends at 1");
            T.Near(UiTween.Ease(e, -3f), 0f, 1e-6f, e + " clamps t below 0");
            T.Near(UiTween.Ease(e, 7f), 1f, 1e-6f, e + " clamps t above 1");
        }
        foreach (UiEase e in new[] { UiEase.Linear, UiEase.OutCubic, UiEase.InOutCubic })
        {
            float last = -1f;
            for (int i = 0; i <= 100; i++)
            {
                float v = UiTween.Ease(e, i / 100f);
                T.Check(v >= last - 1e-6f, e + " never goes backwards (at " + i + ")");
                last = v;
            }
        }
        float peak = 0f;
        for (int i = 0; i <= 100; i++) peak = Mathf.Max(peak, UiTween.Ease(UiEase.OutBack, i / 100f));
        T.Check(peak > 1.01f, "OutBack overshoots 1 (peak " + peak + ")");
    }

    [Test]
    static void AA02_ATween_RunsOnUnscaledTime_AndEndsExactlyAtItsFinalValue()
    {
        foreach (float scale in new[] { 0.1f, 0f })
        {
            Play();
            Time.timeScale = scale;
            var values = new List<float>();
            int done = 0;
            float elapsed = 0f;
            UiTweenRunner.Instance.Play(0.2f, UiEase.OutCubic, v => values.Add(v), () => done++);
            for (int i = 0; i < 60 && done == 0; i++) { Sim.Step(1f / 30f); elapsed += 1f / 30f; }
            T.Check(done == 1, "scale " + scale + ": onDone ran once");
            T.Check(elapsed <= 0.2f + 1f / 30f + 1e-4f, "scale " + scale + ": finished within 0.2 s + one frame (took " + elapsed + ")");
            T.Check(values.Count > 0 && values[values.Count - 1] == 1f, "scale " + scale + ": the last value is exactly 1");
            T.Check(values.Count(v => v == 1f) == 1, "scale " + scale + ": 1 is delivered once");
            for (int i = 0; i < 5; i++) Sim.Step(1f / 30f);
            T.Check(done == 1, "scale " + scale + ": onDone never runs twice");
            T.Check(UiTweenRunner.Instance.ActiveCount == 0, "scale " + scale + ": nothing left running");
        }
    }

    static readonly Action<float> s_noValue = v => { };
    static readonly Action s_noDone = () => { };

    [Test]
    static void AA03_Tweens_CreateNoGarbageAfterWarmUp()
    {
        Play();
        UiTweenRunner runner = UiTweenRunner.Instance;
        for (int i = 0; i < 100; i++) runner.Cancel(runner.Play(0.2f, UiEase.OutBack, s_noValue, s_noDone));
        Sim.Step(1f / 60f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) runner.Cancel(runner.Play(0.2f, UiEase.OutBack, s_noValue, s_noDone));
        long after = GC.GetAllocatedBytesForCurrentThread();
        T.Check(after - before == 0, "2,000 plays and cancels allocate 0 bytes (allocated " + (after - before) + ")");
        T.Check(runner.ActiveCount == 0, "all cancelled");
    }

    [Test]
    static void AA03b_APlayCallInsideACallback_AndAFullRunner_NeverStallAScreen()
    {
        Play();
        UiTweenRunner runner = UiTweenRunner.Instance;
        int chained = 0;
        runner.Play(0.05f, UiEase.Linear, s_noValue, () => runner.Play(0.05f, UiEase.Linear, s_noValue, () => chained++));
        for (int i = 0; i < 30 && chained == 0; i++) Sim.Step(1f / 60f);
        T.Check(chained == 1, "a tween started from onDone runs");
        int finished = 0;
        for (int i = 0; i < 400; i++) runner.Play(10f, UiEase.Linear, s_noValue, () => finished++);
        T.Check(finished > 0, "a full runner still finishes the extra tween at once (" + finished + ")");
        runner.Cancel(-1); runner.Cancel(99999); // stale or bad handles are ignored
    }

    [Test]
    static void AA03c_TheDefaultTheme_IsUsable()
    {
        UiTheme t = UiTheme.Default();
        T.Check(t.showSeconds > t.hideSeconds && t.hideSeconds > t.pressSeconds, "show > hide > press");
        T.Check(t.buttonHeight >= 44f, "buttons are at least 44 pt tall");
        T.Check(t.text.a == 1f && t.panel.a > 0f, "text is opaque, the panel has some body");
    }

    // ---- Task 1.2: focus navigation ----

    static UiFocusGraph GridOf(int cols, int rows, Func<int, int, bool> keep = null)
    {
        var g = new UiFocusGraph();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                if (keep == null || keep(c, r)) g.Add(new Rect(c * 120f, -r * 80f, 100f, 60f));
        return g;
    }

    [Test]
    static void AA04_AGrid_OfButtons_IsFullyReachableFromTheFirst_WithNoDeadEnds()
    {
        var shapes = new Dictionary<string, UiFocusGraph>
        {
            { "6x3", GridOf(6, 3) },
            { "column", GridOf(1, 7) },
            { "L", GridOf(4, 4, (c, r) => c == 0 || r == 3) },
            { "lone", GridOf(1, 1) },
        };
        foreach (var kv in shapes)
        {
            T.Check(kv.Value.AllReachable(out int lost), kv.Key + ": every button is reachable (lost " + lost + ")");
            int first = kv.Value.First();
            T.Check(first == 0, kv.Key + ": the first button is the top-left one");
        }
        UiFocusGraph grid = shapes["6x3"];
        T.Check(grid.Move(0, UiDir.Up) == -1 && grid.Move(0, UiDir.Left) == -1, "6x3: nothing above or left of the corner");
        T.Check(grid.Move(0, UiDir.Right) == 1 && grid.Move(0, UiDir.Down) == 6, "6x3: right and down from the corner land beside and below it");
        T.Check(grid.Move(17, UiDir.Down) == -1 && grid.Move(17, UiDir.Right) == -1, "6x3: nothing below or right of the last one");
        T.Check(grid.Move(8, UiDir.Up) == 2 && grid.Move(8, UiDir.Down) == 14, "6x3: up and down from the middle row keep the column");
        T.Check(shapes["lone"].Move(0, UiDir.Up) == -1 && shapes["lone"].Move(0, UiDir.Down) == -1, "a lone button goes nowhere");
        grid.SetEnabled(7, false);
        T.Check(grid.Move(6, UiDir.Right) == 8 || grid.Move(6, UiDir.Right) == -1, "a disabled button is skipped, not stopped at");
        T.Check(grid.Move(6, UiDir.Right) != 7, "a disabled button is never chosen");
        T.Check(grid.AllReachable(out int unreachable), "the rest stay reachable with one disabled (" + unreachable + ")");
        var empty = new UiFocusGraph();
        T.Check(empty.First() == -1 && empty.Move(-1, UiDir.Down) == -1 && empty.AllReachable(out _), "an empty graph is safe");
    }

    static UiFocus FocusScreen(out UiClick[] clicks, out int[] counts)
    {
        Play();
        FakeInput.ConnectGamepad();
        var host = new GameObject("Screen");
        UiFocus focus = host.AddComponent<UiFocus>();
        clicks = new UiClick[4];
        int[] hits = new int[4];
        counts = hits;
        for (int i = 0; i < 4; i++)
        {
            var b = new GameObject("Button " + i);
            clicks[i] = b.AddComponent<UiClick>();
            int k = i;
            clicks[i].Clicked += () => hits[k]++;
            focus.Register(new Rect(0f, -i * 80f, 300f, 60f), b);
        }
        Sim.Step();
        return focus;
    }

    [Test]
    static void AA05_TouchOnlyAndKeyboardOnly_BothReachEveryButton()
    {
        // keyboard only: Tab walks to each, Enter presses it
        UiFocus focus = FocusScreen(out UiClick[] clicks, out int[] counts);
        var back = 0;
        focus.Back += () => back++;
        for (int i = 0; i < 4; i++)
        {
            FakeInput.Press(Keyboard.current.tabKey); Sim.Step();
            T.Check(focus.Current == i, "Tab " + i + " focuses button " + i + " (at " + focus.Current + ")");
            FakeInput.Press(Keyboard.current.enterKey); Sim.Step();
        }
        T.Check(counts.All(c => c == 1), "keyboard alone pressed every button once: " + string.Join(",", counts));
        FakeInput.Press(Keyboard.current.tabKey); Sim.Step();
        T.Check(focus.Current == 0, "Tab wraps round to the first button");
        FakeInput.Press(Keyboard.current.leftShiftKey); FakeInput.Press(Keyboard.current.tabKey); Sim.Step();
        T.Check(focus.Current == 3, "Shift+Tab wraps back to the last");
        FakeInput.Release(Keyboard.current.leftShiftKey);
        FakeInput.Press(Keyboard.current.upArrowKey); Sim.Step();
        T.Check(focus.Current == 2, "Up arrow goes up");
        FakeInput.Press(Keyboard.current.sKey); Sim.Step();
        T.Check(focus.Current == 3, "S goes down while a menu is open");
        FakeInput.Press(Keyboard.current.spaceKey); Sim.Step();
        T.Check(counts[3] == 2, "Space presses the focused button");
        FakeInput.Press(Gamepad.current.dpad.up); Sim.Step();
        T.Check(focus.Current == 2, "the d-pad moves focus");
        FakeInput.Press(Gamepad.current.buttonSouth); Sim.Step();
        T.Check(counts[2] == 2, "gamepad south presses the focused button");
        FakeInput.Press(Keyboard.current.escapeKey); Sim.Step();
        FakeInput.Press(Gamepad.current.buttonEast); Sim.Step();
        T.Check(back == 2, "Esc and gamepad east both ask to go back (" + back + ")");

        // touch only: every button answers a tap, and a tap hides the focus ring
        focus = FocusScreen(out clicks, out counts);
        FakeInput.Press(Keyboard.current.tabKey); Sim.Step();
        T.Check(focus.RingVisible, "keyboard shows the focus ring");
        UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Enable(); // the player (or the home screen) switches touch on
        FakeInput.Touch(1, TouchPhase.Began, new Vector2(10f, 10f), Vector2.zero); Sim.Step();
        T.Check(!focus.RingVisible, "touch hides the focus ring");
        foreach (UiClick c in clicks) ((IPointerClickHandler)c).OnPointerClick(new PointerEventData(null));
        T.Check(counts.All(c => c == 1), "taps alone pressed every button once: " + string.Join(",", counts));
        T.Check(focus.IsReachableByKeyboard(), "every button is also in the keyboard graph");
    }

    // ---- Task 1.3: screens, stack, button, safe area, label fit ----

    static UiScreen NewScreen(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
        UiScreen screen = go.AddComponent<UiScreen>();
        screen.theme = UiTheme.Default();
        return screen;
    }

    static void Settle(float seconds = 0.5f)
    {
        for (float t = 0f; t < seconds; t += 1f / 60f) Sim.Step(1f / 60f);
    }

    static bool VisibleNow(UiScreen s) => s.gameObject.activeSelf && s.GetComponent<CanvasGroup>().alpha > 0f;

    [Test]
    static void AA06_AScreenStack_ShowsOneScreen_AndBackWalksDown_EndingExactly()
    {
        Play();
        Time.timeScale = 0.1f; // the game is slowed; menus must not be
        UiScreen a = NewScreen("A"), b = NewScreen("B"), c = NewScreen("C");
        Sim.Step();
        T.Check(!VisibleNow(a) && !VisibleNow(b) && !VisibleNow(c), "screens start hidden");
        var stack = new UiScreenStack();
        int emptied = 0, aShown = 0, aHidden = 0;
        stack.Emptied += () => emptied++;
        a.Shown += () => aShown++;
        a.Hidden += () => aHidden++;
        stack.Push(a); Settle();
        var group = a.GetComponent<CanvasGroup>();
        T.Check(stack.Top == a && a.IsShown, "A is on top and shown");
        T.Check(group.alpha == 1f && group.interactable && group.blocksRaycasts, "A ends exactly opaque and touchable");
        T.Check(aShown == 1, "A raised Shown once");
        T.Near(a.GetComponent<RectTransform>().anchoredPosition.y, 0f, 1e-5f, "A ends exactly at its home position");
        stack.Push(b); Settle();
        T.Check(!VisibleNow(a) && VisibleNow(b), "pushing B hides A");
        T.Check(group.alpha == 0f && !group.interactable && !group.blocksRaycasts && aHidden == 1, "A ends exactly hidden, once");
        stack.Push(c); Settle();
        T.Check(new[] { a, b, c }.Count(VisibleNow) == 1 && VisibleNow(c), "only one screen is visible after three pushes");
        stack.Back(); Settle();
        T.Check(stack.Top == b && VisibleNow(b) && !VisibleNow(c), "Back returns to B");
        stack.Back(); Settle();
        T.Check(stack.Top == a && VisibleNow(a) && a.GetComponent<CanvasGroup>().alpha == 1f, "Back returns to A, fully shown again");
        T.Check(emptied == 0, "not empty yet");
        stack.Back(); Settle();
        T.Check(stack.Top == null && emptied == 1 && !VisibleNow(a), "the last Back empties the stack once");
        stack.Back();
        T.Check(emptied == 1, "Back on an empty stack does nothing");
        // a quick show then hide ends hidden, not stuck half way
        a.Show(); Sim.Step(1f / 60f); a.Hide(); Settle();
        T.Check(group.alpha == 0f && !a.gameObject.activeSelf && !a.IsShown, "show then hide at once ends hidden");
        a.Hide(); a.Hide(); Settle();
        T.Check(group.alpha == 0f, "hiding twice is harmless");
    }

    static UiButton NewButton(out Image bg, out Text label)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image));
        bg = go.GetComponent<Image>();
        var textObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(go.transform, false);
        label = textObject.GetComponent<Text>();
        UiButton button = go.AddComponent<UiButton>();
        button.theme = UiTheme.Default();
        button.background = bg;
        button.label = label;
        return button;
    }

    [Test]
    static void AA07_AButton_ReportsClicks_OnlyWhileEnabled_AndReturnsToNormalScale()
    {
        Play();
        UiButton button = NewButton(out Image bg, out Text label);
        Sim.Step();
        int clicks = 0;
        button.Clicked += () => clicks++;
        int sounds = UiSounds.ClickCount;
        var click = (IPointerClickHandler)button;
        var down = (IPointerDownHandler)button;
        var up = (IPointerUpHandler)button;
        T.Check(button.State == UiButtonState.Normal, "starts Normal");
        Color normal = bg.color;
        ((IPointerEnterHandler)button).OnPointerEnter(new PointerEventData(null));
        T.Check(button.State == UiButtonState.Focus && bg.color != normal, "hover shows the Focus state");
        ((IPointerExitHandler)button).OnPointerExit(new PointerEventData(null));
        T.Check(button.State == UiButtonState.Normal && bg.color == normal, "leaving returns to Normal");
        down.OnPointerDown(new PointerEventData(null));
        T.Check(button.State == UiButtonState.Pressed, "pressing shows Pressed");
        Settle(0.2f);
        T.Near(button.transform.localScale.x, 0.96f, 1e-4f, "a press squashes to 0.96");
        up.OnPointerUp(new PointerEventData(null));
        click.OnPointerClick(new PointerEventData(null));
        Settle(0.3f);
        T.Check(clicks == 1 && UiSounds.ClickCount == sounds + 1, "a click raises Clicked and plays one click sound");
        T.Check(button.transform.localScale == Vector3.one, "the scale returns to exactly 1");
        button.SetInteractable(false);
        T.Check(button.State == UiButtonState.Disabled, "disabled shows Disabled");
        down.OnPointerDown(new PointerEventData(null));
        click.OnPointerClick(new PointerEventData(null));
        Settle(0.3f);
        T.Check(clicks == 1 && UiSounds.ClickCount == sounds + 1, "a disabled button neither clicks nor sounds");
        T.Check(button.transform.localScale == Vector3.one, "a disabled button never squashes");
        button.SetInteractable(true);
        button.SetFocused(true);
        T.Check(button.State == UiButtonState.Focus, "keyboard focus shows Focus");
        button.SetFocused(false);
        T.Check(button.State == UiButtonState.Normal, "losing focus returns to Normal");
        // a press while the game is slowed squashes in real time
        Time.timeScale = 0f;
        down.OnPointerDown(new PointerEventData(null));
        Settle(0.2f);
        T.Near(button.transform.localScale.x, 0.96f, 1e-4f, "a press still squashes with the game frozen");
        up.OnPointerUp(new PointerEventData(null));
        Settle(0.3f);
        T.Check(button.transform.localScale == Vector3.one, "and comes back");
    }

    [Test]
    static void AA08_SafeArea_AnchorsStayInsideTheNotch_ForThreePhoneShapes()
    {
        var shapes = new[]
        {
            (screen: new Rect(0, 0, 1179, 2556), safe: new Rect(0, 102, 1179, 2352), name: "portrait with a notch and home bar"),
            (screen: new Rect(0, 0, 2556, 1179), safe: new Rect(132, 63, 2292, 1116), name: "landscape with the notch on the side"),
            (screen: new Rect(0, 0, 1080, 1920), safe: new Rect(0, 0, 1080, 1920), name: "a phone with no cutout"),
        };
        foreach (var shape in shapes)
        {
            Rect a = UiSafeArea.Fit(shape.screen, shape.safe);
            T.Check(a.xMin >= 0f && a.yMin >= 0f && a.xMax <= 1f + 1e-6f && a.yMax <= 1f + 1e-6f, shape.name + ": anchors stay in 0..1");
            T.Near(a.xMin * shape.screen.width, shape.safe.xMin, 0.01f, shape.name + ": left edge");
            T.Near(a.xMax * shape.screen.width, shape.safe.xMax, 0.01f, shape.name + ": right edge");
            T.Near(a.yMin * shape.screen.height, shape.safe.yMin, 0.01f, shape.name + ": bottom edge");
            T.Near(a.yMax * shape.screen.height, shape.safe.yMax, 0.01f, shape.name + ": top edge");
        }
        Rect bad = UiSafeArea.Fit(new Rect(0, 0, 1000, 500), new Rect(0, 0, 0, 0));
        T.Check(bad.xMin == 0f && bad.yMin == 0f && bad.xMax == 1f && bad.yMax == 1f, "an empty safe area falls back to the whole screen");
        Rect outside = UiSafeArea.Fit(new Rect(0, 0, 1000, 500), new Rect(-50, -20, 2000, 900));
        T.Check(outside.xMin >= 0f && outside.xMax <= 1f && outside.yMin >= 0f && outside.yMax <= 1f, "a safe area bigger than the screen is clamped");
        // the component applies it to a RectTransform and follows a rotation
        Play();
        Sim.ScreenWidth = 2556; Sim.ScreenHeight = 1179;
        Sim.SafeAreaOverride = shapes[1].safe;
        var go = new GameObject("Fit", typeof(RectTransform));
        go.AddComponent<UiSafeArea>();
        Sim.Step();
        var rt = go.GetComponent<RectTransform>();
        T.Near(rt.anchorMin.x, 132f / 2556f, 1e-5f, "the component sets anchorMin.x");
        T.Near(rt.anchorMax.y, 1179f / 1179f, 1e-5f, "the component sets anchorMax.y");
        Sim.ScreenWidth = 1179; Sim.ScreenHeight = 2556;
        Sim.SafeAreaOverride = shapes[0].safe;
        Sim.Step();
        T.Near(rt.anchorMin.y, 102f / 2556f, 1e-5f, "it follows a rotation to portrait");
        Sim.ScreenWidth = 1920; Sim.ScreenHeight = 1080;
    }

    static readonly string[] s_settingsText =
    {
        "Graphics level", "Frame rate cap", "Master volume", "Effects volume", "Ambience volume", "Interface volume",
        "Look sensitivity", "Invert vertical look", "Left-handed touch layout", "Show damage bill", "Replay the tutorial",
        "Slow motion on big breaks", "Screen shake on impacts", "Visor effects near breaks",
    };

    [Test]
    static void AA09_LabelFit_ShrinksTheLongestSettingsText_ToFitItsBox()
    {
        Font font = ScriptableObject.CreateInstance<UiTheme>().display; // null font: the metric falls back to a fixed advance
        var box = new Rect(0, 0, 300f, 44f);
        int shortest = UiLabel.Fit("Master volume", box, font, 40, 14);
        int longest = UiLabel.Fit("Slow motion on big breaks", box, font, 40, 14);
        T.Check(shortest >= longest, "a longer text gets a size no larger than a shorter one (" + shortest + " vs " + longest + ")");
        foreach (string text in s_settingsText)
        {
            int size = UiLabel.Fit(text, box, font, 40, 14);
            T.Check(size >= 14 && size <= 40, text + ": size " + size + " is within the limits");
            T.Check(size == 14 || UiLabel.Measure(text, font, size) <= box.width + 0.01f, text + ": fits the box width at size " + size);
            T.Check(size * 1.2f <= box.height + 0.01f || size == 14, text + ": fits the box height");
        }
        T.Check(UiLabel.Fit("", box, font, 40, 14) >= 14, "empty text is safe");
        T.Check(UiLabel.Fit("Master volume", new Rect(0, 0, 3000f, 3000f), font, 40, 14) == 40, "a roomy box gets the largest size");
        T.Check(UiLabel.Fit(new string('W', 200), box, font, 40, 14) == 14, "text that cannot fit gets the smallest size");
    }
}
