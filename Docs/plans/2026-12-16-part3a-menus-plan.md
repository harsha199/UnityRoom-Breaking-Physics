# Rage Room 4.2 "Menus" (Part 3a) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn 4.1 "Soft" into 4.2 "Menus" and ship it as a copy-over package. 4.2 adds:
- a home screen, a redone weapon picker, a pause menu, settings with graphics levels and Auto, a loading screen, a five-step tutorial, and Free Smash with a damage bill;
- one reusable UI kit (theme, tweens, focus navigation, screens, buttons) that the later 4.2.1 screens are built from;
- two natural skin hands that grip every weapon and every picked-up thing, and bright-metal blades that show reflections.

**Architecture:**
- **The UI is a small kit on uGUI**: logic that can be tested (`UiTween`, `UiFocusGraph`, `UiScreenStack`, `SettingsStore`, `AutoLevel`, `BillTracker`) is plain C# and tested offline; widgets (`UiButton`, `UiScreen`) are thin MonoBehaviours over it. Screens are built by editor tools from the theme, never by hand.
- **Settings are one versioned store** (`SettingsStore`) over PlayerPrefs; `GraphicsApplier` turns the chosen level into render, shadow, physics-step and frame-rate settings and sets `LevelBudgets.Current`; the existing `FeelSettings` stays and the Settings screen edits it.
- **Hands are data-driven**: one Blender-built hand rig, `GripPose` assets (finger curls inside anatomical limits), per-weapon attach points. A Blender script measures every grip (fingertip to surface) before it ships. `HandRig` only blends poses and parents hands to attach points.
- **Nothing touches 4.0/4.1 behaviour**: weapons, breaking and cloth stay as they are. `WeaponMenu` keeps its open/close and time-slow logic.

**Tech Stack:** the same as Parts 1 and 2: Unity 6.3 LTS (6000.3.30f1), URP 17.3.0, C# 9, uGUI with legacy `UnityEngine.UI.Text` (see Ruling 1), new Input System; offline: .NET SDK and the fake-Unity harness (`Tools/Verification`), the Roslyn API audit, Blender 4.0.2, Python 3 run with `-I` (Pillow is available for the UI art).

**Spec:** `Docs/specs/2026-12-16-menus-design.md` (read all of it, with §6.8, §6.11 and §6.12 of `Docs/specs/2026-12-13-realism-upgrade-design.md`). "§x" below means the menus design unless it says "main spec".

## Plan rulings (decided here; the spec says otherwise or is silent)
1. **Legacy `Text`, not TextMeshPro.** The design says TextMeshPro; the whole kit and its stand-in use uGUI `Text`, TMP needs a one-time "Import TMP Essentials" the owner would have to click, and the audit cannot check it. Fonts are TTF assets set on `Text`. Cost if wrong: slightly less crisp text at extreme zoom.
2. **Test group IDs are two letters** (`AA01`...), because the single letters are used up. Filters are substrings, so `-- AA01` finds one test.
3. **Hands before polish:** Milestone 6 (hands) comes after the screens so a long Blender session cannot block the menus; both ship in 4.2.

## Global Constraints
Everything in Parts 1 and 2's Global Constraints still holds (C# 9, one MonoBehaviour per file, namespace `RageRoom` / `RageRoom.EditorTools`, no `?.` `??` on `UnityEngine.Object`, no per-frame allocation, only `TimeControl` writes `Time.timeScale`, a kit `Debug.LogError` fails a test, harness stays out of `Assets/`, licences free and credited, no player-visible text says "rage", no model identifier in shipped files, 4.0/4.1 files never deleted or renamed). Plus:
- **UI cost (§4):** at most 0.5 ms CPU a frame on High with the pause menu open; one canvas per screen; all UI motion on unscaled time; no allocation per frame.
- **Targets (§2):** touch targets at least 44 pt; every screen inside the iPhone safe area; layouts valid at 16:9, 19.5:9 and 4:3.
- **Graphics levels (main spec §6.12):** Low/Medium/High/Ultra rows: render scale 0.7/0.85/1.0/1.0+MSAA4, shadow distance 8/12/18/25 m, cascades 1/1/2/4, physics step 1/50, 1/60, 1/90, 1/120 s, default frame rate 30/60/60/60 (120 where supported). Auto: pick from device on first launch; step down one level at most once per session if the frame time misses target for 10 s; never back up; a manual choice turns Auto off.
- **Settings keys (§2):** graphics level + frame cap (30, 60, 120 on ProMotion); sound master/effects/ambience/interface; look sensitivity, invert Y, left-handed touch; show bill, replay tutorial; the `FeelSettings` switches plus visor effects.
- **Hands (§6.1):** both hands on bat, hammers, axe, sledgehammer, katana, crowbar, pipe wrench, mace; one hand (other free or cradling) for knife, frying pan, stones; both for bowling ball and extinguisher; blend to a grip in 0.12 s; every fingertip pad within 4 mm of the weapon's surface (no gap, no more than 4 mm in); three skin tones.
- **Delivery:** one zip with only files new or changed since 4.1, no `.meta` files, split if over ~400 MB; copy-over install.
- **Owner-facing text** stays short and plain.

## Review Focus
1. **Small and odd screens:** 4:3 iPad, a notched phone in landscape, a 5-inch phone; the longest weapon name and the longest settings label. Nothing overlaps or leaves the safe area; text fits its box. Pinned by AC03 (Task 4.1) and AC12 (Task 4.3).
2. **The menu opened or closed in the middle of something:** mid-swing, mid-throw, holding an object, during a hit-stop, with time already at 10%. Time returns to exactly 1 (or the slowest other holder), nothing is dropped. Pinned by AC06 (Task 4.1), AC09 (Task 4.2).
3. **Corrupt or old saved settings:** a missing key, a version-0 save from 4.1, values out of range, a negative volume. Defaults or clamps, never an exception. Pinned by AB02, AB03 (Task 2.1).
4. **No input device:** touch-only (no keyboard), keyboard-only (no mouse), a controller d-pad. Every screen is reachable and leavable. Pinned by AA05 (Task 1.2) and AC10 (Task 4.2).
5. **Hands on odd weapons:** a weapon swapped mid-grip, a picked-up object of any size (a pea-sized shard to a 10 kg chair), a thrown item leaving the hand, the weapon destroyed while held. Hands never stay frozen in a pose with nothing in them, never clip through the camera. Pinned by AE07, AE09 (Tasks 6.3, 6.4).

---

## Conventions for every task
- **Paths:** `K=/tmp/claude-0/s/958879151111/scratchpad/RageRoomStarterKit`; `S=/tmp/claude-0/s/958879151111/scratchpad`; `W=$S/sdd/2026-12-16-part3a-menus-plan` (ledger `progress.md` and logs); `Scripts/` = `$K/Assets/_Project/Scripts/`; `Tests/` = `$K/Tools/Verification/Tests/`; `Blender/` = `$K/Tools/ContentGen/blender/`.
- **Running tests:** `cd $K && timeout 900 dotnet run --project Tools/Verification/Tests -- <filter> > $W/x.log 2>&1` (one filter per run, case-insensitive substring). Full suite: about 12 minutes, only through a checkpoint.
- **Checkpoint** (replaces a commit; the kit is not a git repo, never `git init`): `cd $S && (W=$W nohup bash plan_tools/checkpoint.sh <task> "<note>" > $W/zz_<task>_ckpt.log 2>&1 &)`, then poll for `LEDGERED|NOT COMPLETE`. Do not build, test or edit the kit while it runs. At each milestone's end run `bash $S/plan_tools/audit.sh urp` and `nourp`, then `tar -czf $S/checkpoints/p3a-<m>.tgz -C $K --exclude='*/bin' --exclude='*/obj' --exclude=Assets/Models .`.
- **Test style:** `[Test] static void <ID>_<Behaviour>()`, `T.Check`, `T.Near`, `T.Note`, `Room.Build()` / `Room.Play()`. New files: `Tests_AA_UiKit.cs`, `Tests_AB_Settings.cs`, `Tests_AC_Screens.cs`, `Tests_AD_Bill.cs`, `Tests_AE_Hands.cs`. Changing a 4.0/4.1 test: a one-line comment with the reason.
- **Stand-in engine:** add any missing Unity member to `Tools/Verification/Engine` or `EditorLib` exactly as Unity defines it; the audit checks it at each milestone's end. Remember: no rigid-body solver, prefab assets are never `activeInHierarchy`, components added in play mode run `Start` after a `Sim.Step()`.
- **Python and Blender:** `python3 -I`; `ulimit -v 9000000; timeout 300 blender -b --factory-startup --python <script> -- <args>`. Downloads: own new directory, User-Agent `rageroom-kit-builder/1.0`, never retry poly.pizza.
- **Ledger:** one line per task (`Task N: complete (...)`), `Ruling:` lines for deviations, `Final:` lines at the end.

## File map
| Area | Create | Modify |
|---|---|---|
| UI kit | `UI/UiTheme`, `UiTween`, `UiTweenRunner`, `UiFocusGraph`, `UiFocus`, `UiScreen`, `UiScreenStack`, `UiButton`, `UiSafeArea`, `UiLabel` | `UI/UiClick` (unchanged API) |
| Settings | `Core/SettingsStore`, `GameSettings`, `GraphicsApplier`, `AutoLevel`, `AutoWatch`, `VolumeBus` | `Core/LevelBudgets` (setter), `Audio/ImpactAudio` (volume), `Player/PlayerController` (sensitivity, invert) |
| Screens | `UI/WeaponPicker`, `PauseMenu`, `SettingsScreen`, `HomeScreen`, `LoadingScreen`, `WorldCard`, `TutorialRunner`, `SceneLoader`, `WorldCatalog`; `Editor/UiScreenBuilder`, `HomeSceneBuilder`, `UiThemeBuilder` | `UI/WeaponMenu`, `UI/WeaponCard`, `UI/CreditsPanel`, `Editor/WeaponMenuBuilder`, `Editor/TestRoomBuilder` |
| Bill | `Game/PriceList`, `BillTracker`, `BillHud`; `Data/Worlds/prices.json` | `Editor/TestRoomBuilder.Layout` (adds the tracker) |
| Hands | `Hands/GripPose`, `HandRig`, `HeldHands`, `GripKind`; `Editor/HandsBuilder`; `Data/Hands/grips.json`, `grip_report.json`; `Blender/make_hand.py`, `grip_check.py`; `Assets/Models/Hands/` | `Weapons/WeaponDef`, `Editor/WeaponBuilder`, `Weapons/HeldView`, `Player/Grabber` |
| Art | `Tools/ContentGen/ui/make_ui_art.py`; `Assets/_Project/Art/UI/*.png`; fonts | `Data/credits.json` |
| Touch | — | `Editor/TestRoomBuilder.cs` (touch UI reads `GameSettings.LeftHanded`), `Input/TouchLayout` if present |
| Docs | — | `README.md`, `CHANGELOG.md`, `CLAUDE.md`, `Docs/ROADMAP.md`, `Tools/Verification/README.md`, `release_draft/START_HERE.txt` |

---

## Milestone 0: Setup

### Task 0.1: Workspace and baseline
**Files:** Create `$W/progress.md`; snapshot `$S/checkpoints/p3a-baseline.tgz`.
- [ ] **Step 1:** `mkdir -p $W`; first ledger line `# SDD ledger — plan: $K/Docs/plans/2026-12-16-part3a-menus-plan.md`; add `Pre-flight:` rows for the interfaces below (1.1→1.3, 2.1→4.2, 2.2→4.2, 4.1→6.3, 5.1→4.3) and rule any conflict.
- [ ] **Step 2:** `tar -czf $S/checkpoints/p3a-baseline.tgz -C $K --exclude='*/bin' --exclude='*/obj' --exclude=Assets/Models .`
- [ ] **Step 3:** Run `-- AA01` and see "0 total" (nothing exists yet). Run the full suite once through checkpoint `0.1`. Expected: `393 passed, 0 failed, 393 total`.

---

## Milestone 1: The UI kit

### Task 1.1: Theme and tweens
**Files:** Create `Scripts/UI/UiTheme.cs`, `UiTween.cs`, `UiTweenRunner.cs`; Test `Tests/Tests_AA_UiKit.cs`.
**Interfaces:**
- Produces: `enum UiEase { Linear, OutCubic, InOutCubic, OutBack }`; `static float UiTween.Ease(UiEase e, float t)` (clamps t to 0..1; 0→0, 1→1); `UiTweenRunner.Instance.Play(float seconds, UiEase ease, System.Action<float> onValue, System.Action onDone = null) : int` returns a handle, `Cancel(int handle)`, `ActiveCount`; all run on `Time.unscaledDeltaTime`. `ScriptableObject UiTheme` with `Color panel, edge, accent, accent2, text, textDim, danger; float corner, edgeWidth, pad, buttonHeight; float showSeconds=0.22f, hideSeconds=0.16f, pressSeconds=0.08f; Font display, body; Sprite panelSprite, glowSprite, noiseSprite`.
- [ ] **Step 1: Failing tests.** `AA01_Easing_StartsAtZero_EndsAtOne_AndNeverGoesBackwardsExceptTheBackOvershoot`: for each ease f(0)=0, f(1)=1; Linear/OutCubic/InOutCubic non-decreasing over 100 samples; OutBack exceeds 1 somewhere and returns to 1. `AA02_ATween_RunsOnUnscaledTime_AndEndsExactlyAtItsFinalValue`: with `Time.timeScale` 0.1 and 0 and unscaled steps of 1/30, a 0.2 s tween calls onValue(1f) exactly once as its last value and onDone once, within 0.2 s + one frame. `AA03_Tweens_CreateNoGarbageAfterWarmUp`: 2,000 plays/cancels after 100 warm-up plays allocate 0 bytes (`GC.GetAllocatedBytesForCurrentThread`).
- [ ] **Step 2:** Run them; expected FAIL (types missing).
- [ ] **Step 3:** Implement. The runner is a hidden MonoBehaviour created on first use (not when quitting: `AppState.Quitting`), with a fixed array of entries; handles are index + generation. `UiTheme` is data only; `Default()` static creates in-memory defaults for tests.
- [ ] **Step 4:** `-- AA0` passes. **Step 5:** checkpoint `1.1`.

### Task 1.2: Focus navigation
**Files:** Create `Scripts/UI/UiFocusGraph.cs`, `UiFocus.cs`; extend `Tests_AA_UiKit.cs`.
**Interfaces:** Produces `UiFocusGraph` (plain C#): `int Add(Rect rect, bool enabled = true)`, `void SetEnabled(int id, bool e)`, `int Move(int from, UiDir dir)` (nearest enabled node whose centre lies in that direction's half-plane, ties by perpendicular distance; −1 if none), `int First()`, `bool AllReachable(out int unreachable)`. `enum UiDir { Up, Down, Left, Right }`. `UiFocus` MonoBehaviour: reads arrows, WASD (only when a menu is open), d-pad, Tab/Shift+Tab, Enter/Space/gamepad south = click, Esc/gamepad east = back; touch pointer input hides the focus ring.
- [ ] **Step 1:** `AA04_AGrid_OfButtons_IsFullyReachableFromTheFirst_WithNoDeadEnds` (grids 6×3, a single column, an L shape, a lone button; `AllReachable` true and `Move` returns −1 only at an edge). `AA05_TouchOnlyAndKeyboardOnly_BothReachEveryButton`: a built `UiFocus` screen is operable by simulated keyboard events alone and its buttons by `IPointerClickHandler` calls alone (Review Focus 4).
- [ ] **Step 2:** FAIL. **Step 3:** implement. **Step 4:** pass. **Step 5:** checkpoint `1.2`.

### Task 1.3: Screens, stack, button, safe area
**Files:** Create `Scripts/UI/UiScreen.cs`, `UiScreenStack.cs`, `UiButton.cs`, `UiSafeArea.cs`, `UiLabel.cs`; extend tests.
**Interfaces:** Produces `UiScreen` (`CanvasGroup`; `Show()`, `Hide()`, `IsShown`, events `Shown`/`Hidden`; slide + fade via `UiTweenRunner` with the theme's seconds; final state exact, `interactable` and `blocksRaycasts` follow it); `UiScreenStack` (`Push(UiScreen)`, `Pop()`, `Back()`; `Top`; Esc/back calls `Back()`; popping the last screen raises `Emptied`); `UiButton : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler` with `event Action Clicked`, `Label`, `SetInteractable(bool)`, states Normal/Focus/Pressed/Disabled driving `Graphic` colours and a scale squash (to 0.96 in `pressSeconds`), and a click sound through `UiSounds.Click()` (plays one of the recorded UI sounds via the interface bus; silent if none); `static Rect UiSafeArea.Fit(Rect screen, Rect safe)` returning anchors (0..1) from `Screen.safeArea`; `UiLabel.Fit(string, Rect box, Font, int maxSize, int minSize) : int` returns the largest size that fits (used by builders and tests).
- [ ] **Step 1:** `AA06_AScreenStack_ShowsOneScreen_AndBackWalksDown_EndingExactly`; `AA07_AButton_ReportsClicks_OnlyWhileEnabled_AndReturnsToNormalScale`; `AA08_SafeArea_AnchorsStayInsideTheNotch_ForThreePhoneShapes`; `AA09_LabelFit_ShrinksTheLongestSettingsText_ToFitItsBox` (longest of the settings strings, at 44 pt height).
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `1.3`. **Milestone end:** audits, snapshot `p3a-m1`, ledger.

---

## Milestone 2: Settings and graphics

### Task 2.1: The settings store
**Files:** Create `Scripts/Core/SettingsStore.cs`, `GameSettings.cs`; Modify `Player/PlayerController.cs` (look sensitivity and invert Y read `GameSettings`); Test `Tests/Tests_AB_Settings.cs`.
**Interfaces:** Produces `static class SettingsStore { const int Version = 1; static void Load(); static void Save(); static void ResetToDefaults(); }` and `static class GameSettings` with: `GraphicsLevel Level`, `bool AutoLevel`, `int FrameCap` (30/60/120), `float MasterVolume, EffectsVolume, AmbienceVolume, InterfaceVolume` (0..1, default 0.8/1/0.7/0.8... exactly: 1, 1, 0.7, 0.8), `float LookSensitivity` (0.2..3, default 1), `bool InvertY`, `bool LeftHanded`, `bool ShowBill` (true), `bool TutorialDone` (false), `int SkinTone` (0..2). Every setter clamps and saves; `Changed` event.
- [ ] **Step 1:** `AB01_Settings_RoundTrip_ThroughPlayerPrefs`; `AB02_ACorruptOrMissingSave_GivesDefaults_NeverThrows` (garbage strings, NaN floats, negative volumes → clamped); `AB03_AVersionZeroSave_IsUpgraded_KeepingTheFeelSwitches` (a 4.1 project with only `FeelSettings` keys: those switches keep their values, the rest default); `AB04_Volumes_AreClamped_AndTheLookSensitivityReachesThePlayer`.
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `2.1`.

### Task 2.2: Graphics levels and Auto
**Files:** Create `Scripts/Core/GraphicsApplier.cs`, `AutoLevel.cs`, `AutoWatch.cs`; Modify `Core/LevelBudgets.cs` (public setter via `GraphicsApplier.Apply` only); extend `Tests_AB_Settings.cs`.
**Interfaces:** Produces `static GraphicsApplier.Apply(GraphicsLevel level, int frameCap)` (sets `LevelBudgets.Current`, `Time.fixedDeltaTime = LevelBudgets.PhysicsStep`, `Application.targetFrameRate`, `QualitySettings.shadowDistance`, `shadowCascades`, the URP asset's `renderScale` and `msaaSampleCount` through `GraphicsSettings.currentRenderPipeline` as `UniversalRenderPipelineAsset`); `static GraphicsApplier.Rows(GraphicsLevel) : LevelRow` (render scale, shadow distance, cascades, msaa, default frame cap, ambient occlusion on) as pure data; `static AutoLevel.Pick(int systemMemoryMB, int graphicsMemoryMB, int cores, string iosGeneration) : GraphicsLevel`: memory < 3000 → Low; < 4500 → Medium; < 7000 → High; else Ultra on PC/iPad Pro/iPhone Pro, High on others; cores < 4 steps one down; `AutoWatch` (MonoBehaviour): `Feed(float frameSeconds, float targetSeconds)` – if frames miss the target for 10 s of unscaled time, calls `GraphicsApplier.Apply(level−1)` once per session, never up.
- [ ] **Step 1:** `AB05_EachLevel_AppliesItsRow` (values from Global Constraints; physics step; `LevelBudgets.Current`); `AB06_Auto_PicksTheLevelForSampleDevices` (a table of 8 devices); `AB07_Auto_StepsDownOnce_AfterTenSecondsOfMissedFrames_NeverUp_AndAManualChoiceTurnsItOff`.
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `2.2`.

### Task 2.3: Volume buses
**Files:** Create `Scripts/Core/VolumeBus.cs`; Modify `Audio/ImpactAudio.cs` (voice volume × bus), `Audio/RollingSounds.cs`, `Audio/SoftSounds.cs`; extend tests.
**Interfaces:** `enum VolumeKind { Effects, Ambience, Interface }`; `static float VolumeBus.Gain(VolumeKind k)` = master × the kind's volume (read live from `GameSettings`).
- [ ] **Step 1:** `AB08_TheEffectsVolume_ScalesEveryImpactVoice_AndZeroSilencesThem`; `AB09_InterfaceSounds_FollowTheirOwnBus`.
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `2.3`. **Milestone end:** audits, snapshot `p3a-m2`.

---

## Milestone 3: The look

### Task 3.1: UI art, fonts and the theme asset
**Files:** Create `Tools/ContentGen/ui/make_ui_art.py`, `Assets/_Project/Art/UI/*.png` (panel 9-slice, glow edge, noise, button, card, focus ring, 24 icons for settings/menu/weapon groups), `Assets/_Project/Art/UI/Fonts/*.ttf` + `OFL.txt` copies, `Scripts/Editor/UiThemeBuilder.cs`; Modify `Data/credits.json`, `Scripts/Editor/RageRoomSetup.cs`; Test `Tests/Tests_AC_Screens.cs`.
**Interfaces:** Produces `UiThemeBuilder.Ensure() : UiTheme` (loads or builds `Assets/_Project/Data/UiTheme.asset`, sprites with borders, fonts assigned); Setup calls it.
- [ ] **Step 1:** Choose two OFL fonts (a condensed display face and a clean body face) from `google/fonts` on GitHub raw, each in its own new directory with its `OFL.txt`; record author and licence in `credits.json` (a `fonts` list added to the file's schema and to `EnsureCredits`). Write `make_ui_art.py` (Pillow, deterministic, 8× supersampled): neon-noir panels, thin bright edge, soft glow, noise, pink and cyan accents from the theme colours.
- [ ] **Step 2:** `AC01_TheThemeAsset_HasEverySpriteAndFont_With9SliceBorders`; `AC02_ThemeColours_MeetContrast_4_5_ForTextOnPanels` (WCAG ratio ≥ 4.5 for `text` and `textDim` on `panel`); `AC03_Credits_ListTheFonts_WithTheirLicence`.
- [ ] **Step 3:** FAIL; run the script, import in `ContentStandIns`, implement the builder. **Step 4:** pass. **Step 5:** checkpoint `3.1`. Render a contact sheet of the art to `$S/content_qa/ui_art.jpg` and look at it.

---

## Milestone 4: Screens

### Task 4.1: The weapon picker
**Files:** Create `Scripts/UI/WeaponPicker.cs`, `Scripts/Editor/UiScreenBuilder.cs` (shared helpers); Modify `UI/WeaponMenu.cs`, `UI/WeaponCard.cs`, `UI/CreditsPanel.cs`, `Editor/WeaponMenuBuilder.cs`; Test `Tests_AC_Screens.cs`.
**Interfaces:** Consumes `UiScreen`, `UiButton`, `UiFocus`, `UiTheme`. Produces `WeaponPicker` (replaces the grid inside `WeaponMenu.panel`): four group rows (Smash 9, Cut 5, Throw 3, Spray 1) of cards; the focused card fills a detail pane (large thumbnail, name, Power/Speed/Reach bars, one line `WeaponDef.credit`-free description from a new `WeaponDef.blurb`); the equipped card shows a bright tick; the Balls card has its baseball/football toggle; Credits is a separate screen pushed on the stack, never drawn over the grid. `WeaponMenu.Choose` and its time-slow logic are unchanged. Number keys 1–0 still equip; arrows move focus; Enter equips.
- [ ] **Step 1:** `AC04_EveryWeapon_IsOnACard_WithAThumbnail_AndABlurb`; `AC05_Keyboard_MovesFocus_AndEnterEquips_AndTheEquippedCardIsMarked`; `AC06_OpeningAndClosingDuringASwing_ReturnsTimeToExactlyOne_AndKeepsTheWeapon` (Review Focus 2); `AC07_CreditsAreTheirOwnScreen_NeverOverlappingThePicker`; `AC08_Layout_NoOverlap_TargetsAtLeast44pt_TextFits_At16x9_19x9_4x3` (rect checks on the built hierarchy; uses `UiLabel.Fit` with each weapon's name). 4.0 `Q` tests that reference old card layout get a comment-marked update.
- [ ] **Steps 2–5:** fail, implement (blurbs for 18 weapons in `WeaponDef` set by `WeaponBuilder` from a table), pass, checkpoint `4.1`.

### Task 4.2: Pause menu, settings screen, reset room
**Files:** Create `UI/PauseMenu.cs`, `UI/SettingsScreen.cs`, `Game/RoomReset.cs`; Modify `Editor/TestRoomBuilder.cs` (builds them, a pause button on touch); extend tests.
**Interfaces:** Consumes `GameSettings` (2.1), `GraphicsApplier` (2.2). Produces `PauseMenu` (Esc / pause button: Resume, Weapons, Reset room, Settings, Home; holds time at 0 through `TimeControl.HoldScale(this, 0f)`), `SettingsScreen` (tabs Graphics, Sound, Controls, Game, Feel; every control writes `GameSettings`/`FeelSettings` immediately), `RoomReset.Run()` (every `Breakable` restored via `ResetToStart`, bodies back to their layout pose, cloths rebuilt, bill cleared) .
- [ ] **Step 1:** `AC09_Pause_FreezesTime_AndResumeRestoresTheSlowestOtherHolder` (with the weapon menu closed, with hit-stop active); `AC10_EveryScreen_IsReachableAndLeavableWithKeyboardAlone`; `AC11_ResetRoom_PutsEveryItemBack_AndTheBillToZero` (smash a few things, reset, compare every `Breakable.IsIntact` and positions within 1 cm of the layout); `AC12_SettingsLabels_FitAtThreeAspectRatios_WithTheLongestText`; `AC18_TheLeftHandedSetting_MirrorsTheTouchControls` (move stick and swing button swap sides; nothing leaves the safe area).
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `4.2`.

### Task 4.3: Home screen, worlds, loading and the tutorial
**Files:** Create `UI/HomeScreen.cs`, `WorldCard.cs`, `LoadingScreen.cs`, `TutorialRunner.cs`, `SceneLoader.cs`, `Game/WorldCatalog.cs`, `Data/Worlds/worlds.json`, `Editor/HomeSceneBuilder.cs`; Modify `Editor/TestRoomBuilder.cs`, `Editor/FirstRun.cs`; extend tests.
**Interfaces:** `WorldCatalog` (JSON: id, display name, scene path, thumbnail path, description; `Load() : World[]`); `SceneLoader.Load(string scene, Action<float> progress)` (async operation, minimum display time 0.4 s so the loading screen is not a flash); `TutorialRunner` steps `Look, SwingBat, ThrowStone, TakeKatana, CutMelon` each completed by a game event (camera moved ≥ 30°, a plate `Broken`, a bottle `Broken` by a thrown item, `Arsenal.Equip("katana")`, a `Breakable.Cut` result), skippable, sets `GameSettings.TutorialDone`; it places its own plate, bottle and watermelon by the start point. Home screen: BREAK HERE title, Free Smash, Settings, Credits, Quit (not on mobile), the world card; the still of the room is rendered by `HomeSceneBuilder` into `Art/UI/room_still.png` (editor camera render) and pans slowly (two-layer parallax on unscaled time).
- [ ] **Step 1:** `AC13_TheWorldCatalog_ListsTheNeonRoom_AndItsSceneExists`; `AC14_BothScenesAreInBuildSettings_MainMenuFirst`; `AC15_FreeSmash_LoadsTheRoomAsync_ThroughTheLoadingScreen_AndComesBackHome`; `AC16_TheTutorial_AdvancesOnlyByDoingEachStep_CanBeSkipped_AndRunsOnce`; `AC17_TheHomeScreen_HasNoQuitOnMobile_AndNoPlayerTextSaysRage`.
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `4.3`. **Milestone end:** audits, snapshot `p3a-m4`. Render layout drawings of every screen at three aspect ratios (HTML to PNG with the built rect data) to `$S/content_qa/ui_screens/`.

---

## Milestone 5: Free Smash and the damage bill

### Task 5.1: Prices and the running total
**Files:** Create `Game/PriceList.cs`, `BillTracker.cs`, `BillHud.cs`, `Data/Worlds/prices.json`; Test `Tests_AD_Bill.cs`; Modify `Editor/TestRoomBuilder.Layout.cs`.
**Interfaces:** `PriceList` (`Load()`, `float PriceOf(string itemId)`; the file maps item id to a plausible retail price in dollars); `BillTracker` (listens to every `Breakable.Broken` in the room; adds an item's price once when it first breaks (a glass breaking into shards counts once; a cut counts as broken); `Total`, `Changed`, `Clear()`); `BillHud` (corner label, count-up on unscaled time, hidden when `GameSettings.ShowBill` is off).
- [ ] **Step 1:** `AD01_EveryBreakableItemInTheLayout_HasAPrice`; `AD02_ABreakingItem_AddsItsPriceOnce_NotPerPiece`; `AD03_TheBillCanBeHidden_AndTheTotalKeepsRunning`; `AD04_ResetRoom_ClearsTheBill`.
- [ ] **Steps 2–5:** fail, implement (prices written by a script from the layout's item ids with category defaults), pass, checkpoint `5.1`. **Milestone end:** audits, snapshot `p3a-m5`.

---

## Milestone 6: Hands, grips and reflections

### Task 6.1: The hand model and rig (Blender)
**Files:** Create `Blender/make_hand.py`, `Blender/tests/test_hand.py`, `Assets/Models/Hands/hand_r.fbx`, `$S/content_qa/hands/*.jpg`.
**Interfaces:** Produces an FBX with an armature `Hand_R` (bones `forearm`, `wrist`, `palm`, `thumb_1..2`, `index_1..3`, `middle_1..3`, `ring_1..3`, `pinky_1..3`; finger bones curl about local X, spread about local Z), a skinned mesh (palm, five fingers, wrist, forearm to a dark cuff), UVs for the skin texture; the left hand is the same mesh mirrored at runtime (`scale.x = -1`) with flipped winding handled by a mirrored material pass. Joint limits (degrees): finger base 0..90 flex, −20..20 spread; middle 0..100; tip 0..80; thumb base 0..60, thumb tip 0..80; wrist −60..60.
- [ ] **Step 1:** Failing Blender test `test_hand.py` (bone names, limits table, watertight mesh per finger, vertex weights sum to 1, mesh height 18 ± 2 cm palm-to-tip). **Step 2:** run, FAIL. **Step 3:** write the generator (sculpt by script from tapered capsules per phalanx joined with metaballs → remesh → skin weights by bone envelope; skin material nodes: albedo from a procedural pore/vein texture, subsurface fake via emission tint). **Step 4:** pass; render palm-up, fist and open-hand QA images and look at them; fix obvious faults (finger thickness, thumb position) until they read as a hand. **Step 5:** checkpoint `6.1` (kit suite unaffected).

### Task 6.2: Grip kinds and the measured grips
**Files:** Create `Blender/grip_check.py`, `Data/Hands/grips.json`, `Data/Hands/grip_report.json`; Modify `Blender/weaponize.py` (writes attach points `GripMain`, `GripOff` into each weapon's manifest); Test `Blender/tests/test_grips.py`.
**Interfaces:** `grips.json`: for each of the 18 weapons and `pickup`: `kind` (power_wrap, bat, hammer, sword_two, knife_pinch, pan, ball_hold, ball_cradle, extinguisher, pickup), `main` {position, rotation in the weapon's model space, fingers: curl[5][3], spread[5]}, `off` (same or null for one-handed). `grip_check.py` poses the rig on the weapon model in Blender and writes per-weapon max fingertip gap and max poke-through (mm) and any joint outside limits.
- [ ] **Step 1:** Failing test: for every weapon and the pickup, gap ≤ 4 mm, poke ≤ 4 mm, no joint outside its limit, `off` present for the two-handed kinds and null for knife, pan and stones. **Step 2:** FAIL. **Step 3:** author `grips.json` by fitting: place the wrap point at each weapon's `grip` handle, solve finger curls by closing each finger until the pad touches the surface (a per-finger bisection in the check script), then hand-adjust thumb placement. **Step 4:** pass; render each grip from three sides to `$S/content_qa/hands/grip_<id>.jpg` and look at them. **Step 5:** checkpoint `6.2`.

### Task 6.3: Runtime hands
**Files:** Create `Scripts/Hands/GripKind.cs`, `GripPose.cs`, `HandRig.cs`, `HeldHands.cs`, `Scripts/Editor/HandsBuilder.cs`; Modify `Weapons/WeaponDef.cs` (`GripKind gripKind; Vector3 gripMainLocal, gripOffLocal; bool twoHanded`), `Editor/WeaponBuilder.cs` (reads grips.json, builds `GripPose` assets, parents hands under each weapon's `Hand Pivot`), `Settings` skin tone; Test `Tests_AE_Hands.cs`.
**Interfaces:** `GripPose : ScriptableObject` (finger curl and spread arrays as in `grips.json`; `Evaluate(float t) : FingerAngles` blends from the empty pose). `HandRig` (`Transform[] bones`; `SetPose(GripPose p, float seconds = 0.12f)`; `Release(float seconds)`; blends on unscaled time; angles clamped to the limits). `HeldHands` (on the player: shows the right hand at the weapon's `gripMain`, the left at `gripOff` or in a relaxed pose when one-handed; follows the weapon's transform every `LateUpdate` with no lag, adds a wrist tilt of at most 8° from the swing's angular velocity; hides both hands when nothing is held or the photo/pause screens ask).
- [ ] **Step 1:** `AE01_EveryWeapon_NamesAGripKind_AndAttachPoints_TwoHandedOnesHaveBoth`; `AE02_ABlend_StartsEmpty_EndsExactlyOnThePose_In0_12Seconds`; `AE03_Poses_StayInsideTheAnatomicalLimits`; `AE04_Hands_FollowTheWeapon_WithNoSlip_AcrossAFullSwing` (hand-to-attach distance < 1 mm every frame); `AE05_OneHandedWeapons_LeaveTheOtherHandRelaxed_AndTwoHandedHoldBoth`; `AE06_ThreeSkinTones_SwitchTheMaterial`; `AE07_ChangingWeaponMidGrip_ReleasesTheOldPose_AndNeverLeavesAFrozenHand` (Review Focus 5).
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `6.3`.

### Task 6.4: Pick-up, throw and spray in hand
**Files:** Modify `Weapons/HeldView.cs`, `Player/Grabber.cs`, `Weapons/ThrowController.cs`, `Weapons/Extinguisher.cs`; extend `Tests_AE_Hands.cs`.
**Interfaces:** Consumes `HeldHands.Hold(GripPose, Transform main, Transform off)` and `Release()`. The `pickup` pose attaches to the nearest surface point of the held object, with a hold distance that keeps the hands from clipping through the camera (near plane 0.03 m).
- [ ] **Step 1:** `AE08_PickingUpAThing_ShowsBothHandsOnIt_AndLettingGoOpensThem`; `AE09_ObjectsFromAPeaToAChair_AreHeldWithoutClippingTheCamera_OrBeingDroppedWhenDestroyed` (a 1 cm shard, a bottle, a 10 kg chair; the held object destroyed while held → hands open); `AE10_AThrow_OpensTheFingersOnRelease`; `AE11_TheExtinguisher_IsHeldInBothHands_AndTheNozzleHandSqueezes`.
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `6.4`.

### Task 6.5: Blade and metal reflections
**Files:** Create `Scripts/Editor/MetalContent.cs`; Modify `Editor/WeaponBuilder.cs`, `Editor/TestRoomBuilder.cs` (reflection probe box covers the start point and the pegboard); extend `Tests_AE_Hands.cs`.
**Interfaces:** `MetalContent.ForBlade(WeaponDef) : Material` (URP Lit, metallic 1, smoothness 0.92 for the chef's knife and katana, 0.85 for the others, a faint blue-grey base colour, `ReflectionProbeUsage.BlendProbesAndSkybox` on the weapon renderers); the knife gets a clear mirror finish (smoothness 0.96). Hands' skin material stays non-metallic.
- [ ] **Step 1:** `AE12_EveryBlade_HasAMetalMaterial_InRange_AndUsesTheProbe`; `AE13_TheProbe_CoversTheStartPointAndThePegboard`; `AE14_TheKnife_IsTheMostPolished`.
- [ ] **Steps 2–5:** fail, implement, pass, checkpoint `6.5`. **Milestone end:** audits, snapshot `p3a-m6`.

---

## Milestone 7: Ship 4.2

### Task 7.1: Docs, credits, version
**Files:** Modify `README.md`, `CHANGELOG.md` (v4.2 section), `CLAUDE.md` (UI kit, settings, hands), `Docs/ROADMAP.md`, `Tools/Verification/README.md` (groups AA–AE), `Editor/RageRoomSetup.cs` (`KitVersion = "4.2"`), `Editor/FirstRun.cs` (4.2 line: "Rage Room 4.2 adds a home screen, a new weapon menu, settings and hands holding your weapons."), `$S/release_draft/START_HERE.txt` (install over 4.1; things to try: home screen, picker with keyboard and touch, pause, graphics levels, tutorial, bill, hands on each weapon, the knife's reflections; a play-test checklist for each); Test `Tests_H_Builder.cs` (H29: a 4.1-stamped project gets the one 4.2 dialog).
- [ ] **Step 1:** H29 failing, bump, pass. **Step 2:** write the docs with the current test and audit counts (take them from the last checkpoint and audits). **Step 3:** `grep -rn` for stale counts. **Step 4:** checkpoint `7.1`; audits; snapshot `p3a-m7`.

### Task 7.2: Package
**Files:** Create `$S/release/RageRoom_v4.2_Menus/`, `RageRoom_v4.2_Menus*.zip`.
- [ ] **Step 1:** Stage `Project/` with only files new or changed against the 4.1 staged tree (by hash), plus `START_HERE.txt` and the screen drawings and hand renders. No `.meta`, no `__pycache__`, no `.pytest_cache`.
- [ ] **Step 2:** `comm -23` of the 4.1 file list against the 4.2 kit prints nothing (no 4.0/4.1 file deleted or renamed).
- [ ] **Step 3:** Zip (one zip under ~400 MB, else split by folder).
- [ ] **Step 4:** Prove: unzip 4.0's three parts, copy 4.1's Project over, then 4.2's over that, run the full suite there. Expected: the same `n passed, 0 failed` as in `$K`. Delete the folder.
- [ ] **Step 5:** Checkpoint `7.2`.

---

## Final review
After Task 7.2's ledger line: build the review package (all new UI, Settings, Hands scripts and tests; every modified 4.1 file with its diff against `$S/checkpoints/p3a-baseline.tgz`; the screen drawings, hand renders and `grip_report.json`), dispatch one fresh reviewer on the most capable model with the package, this plan, the spec, this Review Focus verbatim and the ledger's `Ruling:` lines. Sort findings as `superpowers:executing-plans` says: Critical and Important get one fix pass (each RED→GREEN, then the full suite); Minor goes to the ledger as deferred. Rebuild the package and repeat Task 7.2 Steps 2–4. The final message lists "Rulings I made" and "Deferred minors".
