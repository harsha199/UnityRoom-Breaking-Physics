using System.Collections.Generic;
using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>The home screen, worlds, loading and the tutorial (Part 3a, Task 4.3).</summary>
static partial class AC_Screens
{
    static string WorldsFile => Path.Combine(FakeProject.KitRoot, "Assets", "_Project", "Data", "Worlds", "worlds.json");

    static HomeScreen BuildHome(bool mobile = false, bool mouseLocked = false)
    {
        Sim.Reset();
        FakeProject.Reset();
        SettingsStore.Load();
        Sim.Mobile = mobile;
        HomeSceneBuilder.Build();
        if (mouseLocked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; } // as a game leaves it
        Sim.EnterPlayMode(typeof(Breakable).Assembly);
        Sim.Step();
        return Sim.FindAll<HomeScreen>().Single();
    }

    const string WoodenScene = "Assets/_Project/Rooms/Wooden/WoodenRoom.unity";

    [Test]
    static void AC21_TheHomeScreen_LetsThePlayerPickTheWoodenRoom()
    {
        HomeScreen home = BuildHome();
        UiButton wooden = home.mainRoot.GetComponentsInChildren<UiButton>(false).FirstOrDefault(b => b.name == "The Wooden Room");
        T.Check(wooden != null && wooden.label.text == "The Wooden Room", "there is no button for the Wooden Room");
        T.Check(home.FocusedButton == home.freeSmash && home.focus.IsReachableByKeyboard(), "d-pad and keys reach every button");
        Click(wooden);
        Sim.Run(0.8f, 1f / 60f);
        T.Check(SceneManager.LoadedPaths.Count == 1 && SceneManager.LoadedPaths[0] == WoodenScene, "it loaded: " + string.Join(",", SceneManager.LoadedPaths));
    }

    [Test]
    static void AC22_TheCard_ShowsTheRoomWhoseButtonIsHighlighted()
    {
        HomeScreen home = BuildHome();
        UiButton wooden = home.mainRoot.GetComponentsInChildren<UiButton>(false).First(b => b.name == "The Wooden Room");
        Sprite neon = home.worldCard.picture.sprite;
        ((IPointerEnterHandler)wooden).OnPointerEnter(new PointerEventData(null));
        T.Check(home.worldCard.nameText.text == "The Wooden Room", "hovering the Wooden Room shows " + home.worldCard.nameText.text);
        T.Check(home.worldCard.picture.sprite != null && home.worldCard.picture.sprite != neon, "with its own picture");
        ((IPointerEnterHandler)home.freeSmash).OnPointerEnter(new PointerEventData(null));
        T.Check(home.worldCard.nameText.text == "The Neon Room" && home.worldCard.picture.sprite == neon, "and back again");
        Tap(Keyboard.current.downArrowKey);
        T.Check(home.worldCard.nameText.text == "The Wooden Room", "keys and d-pad do the same: " + home.worldCard.nameText.text);
    }

    [Test]
    static void AC23_TheCard_AlsoDescribesSettingsCreditsAndQuit()
    {
        HomeScreen home = BuildHome();
        var seen = new HashSet<Sprite> { home.worldCard.picture.sprite };
        foreach (var (button, name) in new[] { (home.settingsButton, "Settings"), (home.creditsButton, "Credits"), (home.quitButton, "Quit") })
        {
            ((IPointerEnterHandler)button).OnPointerEnter(new PointerEventData(null));
            string about = home.worldCard.descriptionText.text;
            T.Check(home.worldCard.nameText.text == name && about.Length > 20 && about.Length < 120 && !about.ToLowerInvariant().Contains("rage"), name + " shows '" + home.worldCard.nameText.text + "': " + about);
            T.Check(home.worldCard.picture.sprite != null && seen.Add(home.worldCard.picture.sprite), name + " has its own picture");
        }
        ((IPointerEnterHandler)home.freeSmash).OnPointerEnter(new PointerEventData(null));
        T.Check(home.worldCard.nameText.text == "The Neon Room" && seen.Count == 4, "and the room comes back");
    }

    static void Press(UiClick button) => ((IPointerClickHandler)button).OnPointerClick(new PointerEventData(null));
    static void Click(UiButton button) => ((IPointerClickHandler)button).OnPointerClick(new PointerEventData(null));

    [Test]
    static void AC13_TheWorldCatalog_ListsTheNeonRoom_AndItsSceneExists()
    {
        T.Check(File.Exists(WorldsFile), "Data/Worlds/worlds.json ships with the kit");
        World[] worlds = WorldCatalog.Parse(File.ReadAllText(WorldsFile));
        T.Check(worlds.Length == 2, "two rooms: " + worlds.Length);
        foreach (World w in worlds) T.Check(File.Exists(Path.Combine(FakeProject.KitRoot, w.scenePath)) || w.scenePath == TestRoomBuilder.ScenePath, w.id + ": its scene exists: " + w.scenePath);
        World room = worlds.FirstOrDefault(w => w.id == "neon_room");
        T.Check(room != null, "the Neon Room is listed");
        if (room == null) return;
        T.Check(room.displayName == "The Neon Room" && room.description.Length > 20 && room.description.Length < 160, "a name and a short description");
        T.Check(room.scenePath == TestRoomBuilder.ScenePath, "it names the room scene: " + room.scenePath);
        T.Check(File.Exists(Path.Combine(FakeProject.KitRoot, room.thumbnailPath)), "its thumbnail exists: " + room.thumbnailPath);

        Room.Build(play: false);
        T.Check(FakeProject.SavedScenes.Contains(room.scenePath), "building the kit makes that scene");

        // a damaged file is no reason to crash the home screen
        T.Check(WorldCatalog.Parse("").Length == 0 && WorldCatalog.Parse("{not json").Length == 0 && WorldCatalog.Parse("{\"worlds\":[]}").Length == 0, "empty and broken files give no worlds");
        T.Check(WorldCatalog.Parse("{\"worlds\":[{\"id\":\"\",\"scenePath\":\"x\"},{\"id\":\"a\",\"displayName\":\"A\",\"scenePath\":\"\"},{\"id\":\"b\",\"displayName\":\"B\",\"scenePath\":\"s.unity\"}]}").Length == 1, "a world with no id or no scene is dropped");
        T.Check(WorldCatalog.Parse(null).Length == 0, "null gives no worlds");
    }

    [Test]
    static void AC14_BothScenesAreInBuildSettings_MainMenuFirst()
    {
        Room.Build(play: false);
        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        T.Check(scenes.Length == 3, "menu and two rooms: " + scenes.Length);
        if (scenes.Length != 3) return;
        T.Check(scenes[0].path == HomeSceneBuilder.ScenePath && scenes[0].enabled, "the main menu is first: " + scenes[0].path);
        T.Check(scenes.Any(x => x.path == TestRoomBuilder.ScenePath && x.enabled) && scenes.Any(x => x.path == WoodenScene && x.enabled), "then both rooms");
        T.Check(FakeProject.SavedScenes.Contains(HomeSceneBuilder.ScenePath), "the main menu scene was saved");
        T.Check(Sim.FindAll<PlayerController>().Count == 1 && Sim.FindAll<HomeScreen>().Count == 0, "the room is the scene left open");

        TestRoomBuilder.CreateTestRoom();
        T.Check(EditorBuildSettings.scenes.Length == 3, "building again does not list them twice");

        // a project that has only the room (4.1): the main menu goes in front of it
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(TestRoomBuilder.ScenePath, true) };
        HomeSceneBuilder.Build();
        scenes = EditorBuildSettings.scenes;
        T.Check(scenes.Length == 3 && scenes[0].path == HomeSceneBuilder.ScenePath && scenes[1].path == TestRoomBuilder.ScenePath, "an old project gets the menu in front of its room");
    }

    [Test]
    static void AC15_FreeSmash_LoadsTheRoomAsync_ThroughTheLoadingScreen_AndComesBackHome()
    {
        HomeScreen home = BuildHome();
        SceneLoader loader = home.loader;
        T.Check(loader != null && loader.loadingScreen != null, "the home screen has a loader and a loading screen");
        if (loader == null || loader.loadingScreen == null) return;
        T.Check(!loader.IsLoading && !loader.loadingScreen.IsShown, "idle to begin with");
        T.Check(home.FocusedButton == home.freeSmash, "Free Smash has focus when the home screen opens");

        Tap(Keyboard.current.enterKey);
        T.Check(loader.IsLoading && loader.loadingScreen.IsShown, "Enter on Free Smash starts the load and shows the loading screen");
        T.Check(SceneManager.LoadedPaths.Count == 0, "the room is not on yet");
        float last = -1f;
        bool monotone = true;
        for (float t = 0f; t < 0.3f; t += 1f / 60f)
        {
            Sim.Step();
            monotone &= loader.loadingScreen.Progress >= last;
            last = loader.loadingScreen.Progress;
        }
        T.Check(monotone, "progress only goes up");
        T.Check(loader.IsLoading && SceneManager.LoadedPaths.Count == 0, "the scene is ready in a few frames, but the loading screen stays at least 0.4 s so it is not a flash");
        Sim.Run(0.4f, 1f / 60f);
        T.Check(!loader.IsLoading, "then the load finishes");
        T.Check(SceneManager.LoadedPaths.Count == 1 && SceneManager.LoadedPaths[0] == TestRoomBuilder.ScenePath, "the room scene was loaded: " + string.Join(",", SceneManager.LoadedPaths));
        T.Check(loader.loadingScreen.Progress == 1f, "the bar shows full");

        // and back: Pause > Home
        Room.Build();
        PauseMenu pause = Pause;
        pause.Open();
        Sim.Step();
        Click(pause.home);
        T.Check(!pause.IsOpen && Time.timeScale == 1f, "Home closes the pause menu and gives time back before loading (" + Time.timeScale + ")");
        T.Check(pause.sceneLoader != null && pause.sceneLoader.IsLoading, "Home starts the load");
        Sim.Run(0.8f, 1f / 60f);
        T.Check(SceneManager.LoadedPaths.Count == 1 && SceneManager.LoadedPaths[0] == HomeSceneBuilder.ScenePath, "the main menu was loaded: " + string.Join(",", SceneManager.LoadedPaths));
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    /// <summary>The tutorial's standing prop of this name (a broken one stays in the scene, so it is not "the" prop).</summary>
    static Breakable Prop(string name) => Sim.FindAll<Breakable>().Single(b => b.name == name && !b.IsBroken && b.gameObject.activeInHierarchy);

    static ImpactInfo Blow(ImpactSource source, float approach) => new ImpactInfo
    {
        point = Vector3.zero, normal = Vector3.up, damageImpulse = 500f, peakFactor = 1f, source = source, approachSpeed = approach
    };

    [Test]
    static void AC16_TheTutorial_AdvancesOnlyByDoingEachStep_CanBeSkipped_AndRunsOnce()
    {
        Room.Build(tutorial: true);
        TutorialRunner tutorial = Sim.FindAll<TutorialRunner>().Single();
        T.Check(tutorial.IsActive && tutorial.Step == TutorialStep.Look, "the tutorial starts on the first step");
        T.Check(tutorial.Hint.Length > 10 && tutorial.Hint.Length < 90, "with a short hint: " + tutorial.Hint);
        Breakable plate = Prop("Tutorial Plate"), bottle = Prop("Tutorial Bottle"), melon = Prop("Tutorial Melon");
        float start = Vector3.Distance(plate.transform.position, Room.Player.transform.position);
        T.Check(start < 4f && Vector3.Distance(bottle.transform.position, Room.Player.transform.position) < 4f && Vector3.Distance(melon.transform.position, Room.Player.transform.position) < 4f,
            "its plate, bottle and watermelon stand by the start point (" + start + " m)");

        Sim.Run(3f, 1f / 60f);
        T.Check(tutorial.Step == TutorialStep.Look, "waiting does not advance it");
        // out of order does nothing: the bottle breaks early
        bottle.Break(Blow(ImpactSource.Tool, 0f));
        T.Check(tutorial.Step == TutorialStep.Look, "breaking the bottle too soon does not count");

        // Look: turn the view 30 degrees or more
        Room.AimAt(Room.Eye + Quaternion.Euler(0f, 70f, 0f) * Room.Player.transform.forward * 5f);
        Sim.Step();
        T.Check(tutorial.Step == TutorialStep.SwingBat, "looking around moves it on to the swing: " + tutorial.Step);

        // SwingBat: the plate breaks from a swing (a fall would not count)
        plate.Break(Blow(ImpactSource.Environment, 3f));
        T.Check(tutorial.Step == TutorialStep.SwingBat, "a plate that falls is not a swing");
        Breakable plate2 = Prop("Tutorial Plate"); // the tutorial puts a new one up
        plate2.Break(Blow(ImpactSource.Tool, 0f));
        T.Check(tutorial.Step == TutorialStep.ThrowStone, "a swung bat breaks the plate: " + tutorial.Step);

        // ThrowStone: the bottle breaks from a thrown item
        Breakable bottle2 = Prop("Tutorial Bottle");
        bottle2.Break(Blow(ImpactSource.Tool, 0f));
        T.Check(tutorial.Step == TutorialStep.ThrowStone, "a swing is not a throw");
        Breakable bottle3 = Prop("Tutorial Bottle");
        bottle3.Break(Blow(ImpactSource.Environment, 8f));
        T.Check(tutorial.Step == TutorialStep.TakeKatana, "a thrown stone breaks the bottle: " + tutorial.Step);

        // TakeKatana: only the katana counts
        Room.Arsenal.Equip("stones");
        T.Check(tutorial.Step == TutorialStep.TakeKatana, "another weapon does not count");
        Room.Arsenal.Equip("antique_katana_01");
        T.Check(tutorial.Step == TutorialStep.CutMelon, "taking the katana does: " + tutorial.Step);

        // CutMelon: a real cut
        Breakable whole = Prop("Tutorial Melon");
        Vector3 middle = whole.transform.position;
        var cut = new CutRequest { point = middle, planeNormal = Vector3.right, bladeVelocity = Vector3.down * 25f, effectiveMass = 0.5f, swingId = 7 };
        bool did = whole.Cut(cut, out CutResult res) && res.cut;
        T.Check(did, "the katana cuts the melon");
        T.Check(tutorial.Step == TutorialStep.Done && !tutorial.IsActive, "the last step finishes the tutorial: " + tutorial.Step);
        T.Check(GameSettings.TutorialDone, "and it is remembered");

        // runs once: a new room, with the flag now set, shows no tutorial
        Room.Build(play: false);
        GameSettings.TutorialDone = true;
        Room.Play();
        T.Check(!Sim.FindAll<TutorialRunner>().Single().IsActive && Sim.FindAll<Breakable>().All(b => !b.name.StartsWith("Tutorial")), "it does not run again, and puts nothing in the room");
        T.Check(!Sim.FindAll<TutorialRunner>().Single().skipButton.gameObject.activeInHierarchy, "no tutorial, so no Skip box");

        // skippable: any time, and counts as done
        Room.Build(tutorial: true);
        TutorialRunner again = Sim.FindAll<TutorialRunner>().Single();
        T.Check(again.IsActive && again.skipButton != null && again.skipButton.gameObject.activeInHierarchy, "a new player gets it, with a Skip button");
        Click(again.skipButton);
        T.Check(!again.IsActive && GameSettings.TutorialDone, "Skip ends it and remembers");
        T.Check(!again.skipButton.gameObject.activeInHierarchy, "the Skip box stays on screen after the tutorial");
        Sim.Step(); // Destroy takes effect at the end of the frame
        T.Check(Sim.FindAll<Breakable>().All(b => !b.name.StartsWith("Tutorial") || !b.gameObject.activeSelf), "its props are cleared away");

        // replay: from Settings
        SettingsBindings.ReplayTutorial();
        Sim.Step();
        T.Check(again.IsActive && again.Step == TutorialStep.Look && !GameSettings.TutorialDone, "Replay tutorial starts it again from the first step");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    [Test]
    static void AC17_TheHomeScreen_HasNoQuitOnMobile_AndNoPlayerTextSaysRage()
    {
        HomeScreen mobile = BuildHome(mobile: true);
        T.Check(mobile.quitButton == null || !mobile.quitButton.gameObject.activeSelf, "no Quit on a phone");
        T.Check(mobile.focus.IsReachableByKeyboard(), "everything left on the phone's home screen can be reached with a d-pad");
        T.Check(mobile.FocusedButton == mobile.freeSmash, "and Free Smash is still the first focus, with no gap where Quit was");

        HomeScreen desktop = BuildHome();
        T.Check(desktop.quitButton != null && desktop.quitButton.gameObject.activeSelf, "Quit is on the desktop home screen");
        bool quit = false;
        Application.quitting += () => quit = true;
        Click(desktop.quitButton);
        T.Check(quit, "and it quits");

        // no word anywhere a player can read it
        var words = new List<string>();
        foreach (Text t in Sim.FindAll<Text>()) words.Add(t.text);
        words.AddRange(LoadingScreen.Tips);
        foreach (World w in WorldCatalog.Parse(File.ReadAllText(WorldsFile))) { words.Add(w.displayName); words.Add(w.description); }
        words.Add(TutorialRunner.HintFor(TutorialStep.Look, false)); words.Add(TutorialRunner.HintFor(TutorialStep.Look, true));
        foreach (TutorialStep s in new[] { TutorialStep.SwingBat, TutorialStep.ThrowStone, TutorialStep.TakeKatana, TutorialStep.CutMelon })
        { words.Add(TutorialRunner.HintFor(s, false)); words.Add(TutorialRunner.HintFor(s, true)); }
        T.Check(words.Count > 12, "found the player-visible text (" + words.Count + " strings)");
        foreach (string text in words) T.Check(!text.ToLowerInvariant().Contains("rage"), "no 'rage' in: " + text);
        T.Check(desktop.titleText.text == "BREAK HERE", "the title: " + desktop.titleText.text);
    }

    [Test]
    static void AC20_TheHomeScreen_FitsAtThreeAspectRatios_ReadsClearly_AndEveryButtonIsBigEnough()
    {
        HomeScreen home = BuildHome();
        foreach (var (w, h, side, vert) in new[] { (1920f, 1080f, 0f, 0f), (2340f, 1080f, 130f, 40f), (1440f, 1080f, 0f, 20f) })
        {
            float scale = Mathf.Sqrt(w / 1920f * (h / 1080f));
            T.Check((w - 2f * side) / scale >= WeaponPicker.DesignWidth && (h - vert) / scale >= WeaponPicker.DesignHeight, $"the {w}x{h} screen holds the design box");
        }
        Rect box = new Rect(-WeaponPicker.DesignWidth * 0.5f, -WeaponPicker.DesignHeight * 0.5f, WeaponPicker.DesignWidth, WeaponPicker.DesignHeight);
        foreach (UiButton b in home.mainRoot.GetComponentsInChildren<UiButton>(false))
        {
            Rect r = UiRects.InCanvas((RectTransform)b.transform);
            T.Check(r.xMin >= box.xMin && r.yMin >= box.yMin && r.xMax <= box.xMax && r.yMax <= box.yMax, b.name + " is inside the design box");
            T.Check(Mathf.Min(r.width, r.height) >= UiTheme.MinTouchTarget, b.name + " is big enough to tap");
            T.Check(b.label == null || UiLabel.Measure(b.label.text, b.label.font, b.label.fontSize) <= r.width - 16f, b.name + ": the label fits");
        }
        T.Check(home.titleText != null && UiLabel.Measure(home.titleText.text, home.titleText.font, home.titleText.fontSize) <= ((RectTransform)home.titleText.transform).sizeDelta.x, "the title fits its box");
        T.Check(home.worldCard != null && home.worldCard.nameText.text == "The Neon Room", "the world card shows the room: " + (home.worldCard != null ? home.worldCard.nameText.text : "none"));

        // text over the picture reads: a dark scrim behind the title and the card, and the label colours pass 4.5:1 on the button fill
        UiTheme theme = home.freeSmash.theme;
        Color fill = Over(theme.panel, new Color(0.02f, 0.01f, 0.05f, 1f));
        T.Check(Contrast(theme.text, fill) >= 4.5f, "button text on the button: " + Contrast(theme.text, fill));
        T.Check(home.scrim != null && home.scrim.color.a >= 0.35f, "a scrim keeps the title readable over the room picture");
        T.Check(home.backLayer != null && home.frontLayer != null, "two picture layers for the slow pan");
        Vector2 a = ((RectTransform)home.backLayer.transform).anchoredPosition, b2 = ((RectTransform)home.frontLayer.transform).anchoredPosition;
        Sim.Run(2f, 1f / 60f);
        Vector2 a2 = ((RectTransform)home.backLayer.transform).anchoredPosition, b3 = ((RectTransform)home.frontLayer.transform).anchoredPosition;
        T.Check(a2 != a && b3 != b2 && Mathf.Abs(b3.x - b2.x) > Mathf.Abs(a2.x - a.x), "the layers pan, the near one faster");
        Time.timeScale = 0f;
        Vector2 p0 = ((RectTransform)home.frontLayer.transform).anchoredPosition;
        Sim.Run(0.5f, 1f / 60f);
        T.Check(((RectTransform)home.frontLayer.transform).anchoredPosition != p0, "the pan runs on unscaled time");
        Time.timeScale = 1f;
    }

    [Test]
    static void AC24_TheHomeScreen_FreesTheMouse_AfterAGame()
    {
        BuildHome(mouseLocked: true);
        T.Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "the menu's buttons cannot be clicked with a locked mouse");
    }

    [Test]
    static void AC25_Credits_FromTheHomeScreen_CanBePagedAndClosed()
    {
        HomeScreen home = BuildHome();
        CreditsPanel credits = home.credits;
        Click(home.creditsButton);
        T.Check(credits.root.activeSelf && credits.Page == 0, "Credits opens");
        Press(credits.nextButton);
        T.Check(credits.Page == Mathf.Min(1, credits.PageCount - 1), "the next arrow turns the page: " + credits.Page);
        Press(credits.closeButton);
        T.Check(!credits.root.activeSelf && home.mainRoot.activeSelf, "Back closes it and shows the menu");
        Click(home.creditsButton);
        FakeInput.Press(Keyboard.current.escapeKey); Sim.Step();
        T.Check(!credits.root.activeSelf && home.mainRoot.activeSelf, "Esc closes it too");
    }
}
