# 4.2 "Menus": design

Part 3 of the realism upgrade (`2026-12-13-realism-upgrade-design.md`, §6.8, §6.11, §6.12) is split. This is the first half: the screens and settings around the game. The second half, 4.2.1 "Challenges", has the slingshot and its 20 levels, Score Attack and results, replays and photo mode, achievements and combos. The split was agreed with the owner on 2026-12-16.

## 1. Why
The owner played 4.0 and said the weapon menu "looks like shit": there is no clear way to pick a weapon (the Credits page drew over the grid, cards were grey boxes, nothing showed which card was chosen), and there is no home screen, pause menu or settings at all. They want a smooth, polished neon UI "with the best VFX and graphics the industry has", in the style of John Wick (style only) with Tekken's snap. They are new to Unity, will unzip, copy over 4.1 and play, and cannot be asked to fix things by hand.

## 2. Goals
- **Home screen** (`MainMenu` scene): title BREAK HERE over a slowly panning still of the Neon Room; Free Smash, Settings, Credits, Quit (desktop only); the World card (one world, the Neon Room) as data (`WorldCatalog`).
- **Weapon picker**, redone: 18 cards in four groups with clear selection (hover, keyboard/controller focus, the equipped weapon marked), a detail pane for the focused weapon (large picture, bars, short line), Balls toggle, Credits as its own page that never overlaps. Opens with Tab or the phone button; time slows to 10% as in 4.0.
- **Pause menu** (Esc or a phone button): Resume, Weapons, Reset room (every item back to whole), Settings, Home.
- **Settings**, saved and applied at launch: graphics level (Auto, Low, Medium, High, Ultra) and frame-rate cap; sound (master, effects, ambience, interface); controls (look sensitivity, invert Y, left-handed touch layout); game (show bill, replay tutorial); feel (the existing `FeelSettings` switches plus visor effects).
- **Graphics levels and Auto** (§6.12) really take effect: `LevelBudgets` gets its Low/Medium/High/Ultra rows applied (render scale, shadows, post, budgets, physics step). Auto picks from the device on first launch and steps down once if frames miss target for 10 s.
- **Tutorial**: 30 seconds, five steps, each finished by doing it, skippable, replayable from Settings.
- **Free Smash with the damage bill**: a price list for the room's items; the running total in a corner, hideable. (Combos and the receipt are 4.2.1.)
- **Hands that hold things (added by the owner on approval).** Today a swung weapon floats in front of the camera with no hands. In 4.2 you see your own two hands and forearms in skin, gripping every weapon and every thing you pick up firmly and naturally: both hands on a bat, a hammer, the axe, the sledgehammer, the katana, the crowbar and the pipe wrench; the knife, the frying pan and the stones in one hand with the other free or cradling; the bowling ball and extinguisher in both. Fingers wrap the handle, wrists turn with the swing, hands never let go or slide while swinging. The knife (and every bright-metal blade) shows reflections: the room's neon slides along it as it turns. See §6.1.
- **Loading screen** and async scene loading; every screen fits the iPhone safe area and uses touch-sized (at least 44 pt) targets.
- **Feel of the UI**: every screen animates in and out (slide, fade, a bright edge sweep), buttons glow on hover/focus, press with a small squash and a click sound, and everything runs on unscaled time so it stays smooth while the game is slowed.

## 3. Non-goals and anti-goals
Not in 4.2: challenges, the slingshot, Score Attack, results screen, replays, photo mode, achievements, combos, the dragon. Anti-goals: a UI that costs frame time (budget below), that only works with a mouse, that overlaps itself on any screen size, or that says "rage" anywhere the player can read it.

## 4. Constraints
Unity 6.3 LTS, URP, uGUI (not UI Toolkit: the kit, its tests and the stand-in already use uGUI), TextMeshPro for text, new Input System. C# 9, one MonoBehaviour per file, namespace `RageRoom`. No allocations per frame. UI budget: at most 0.5 ms CPU a frame on High with the pause menu open, and one canvas per screen so a change redraws only that screen. Free and open licences only; every asset credited. The environment has no Unity: everything is built by code and editor tools, and verified by the offline tests plus layout drawings; the look needs the owner's eyes (START_HERE checklist).

## 5. Approaches considered
1. **Polish the existing five scripts.** Cheapest; but there is no home, pause or settings to polish, and the cards' look is the complaint. Rejected.
2. **A small UI kit of our own on uGUI** (theme asset, a few reusable widgets, a screen-stack with transitions, focus navigation), then the screens built from it by editor tools. Recommended: every later screen (4.2.1, the dragon page, new worlds) is a composition of the same parts, the offline tests can cover the logic (focus order, settings, transitions), and the look changes in one place.
3. **UI Toolkit with USS styling.** Best for stylesheets, but nothing in the kit or the stand-in supports it, the API audit can't check it, and the owner is new to Unity. Rejected.
**Chosen: 2.**

## 6. Design
**Look.** One `UiTheme` asset: near-black glass panels, a hot-pink and cyan accent pair (the neon of the room), thin bright edges, large rounded corners, one condensed display font for titles and one clean font for text (open-licensed, credited). Sprites (rounded 9-slice panel, glow edge, noise, icon set for the settings) are generated offline by a script into `Assets/_Project/Art/UI` as PNGs, so nothing depends on hand drawing. Glow is a sprite plus additive blending, not a post effect, so it is cheap on a phone.

**Parts.** `UiTheme` (colours, fonts, spacings, timings); `UiScreen` (a canvas group with show/hide transitions); `UiScreenStack` (push/pop, back key, one screen visible); `UiButton` (states: normal, hover/focus, pressed, disabled; glow, squash, sound); `UiFocus` (a focus graph: arrows, d-pad, Tab; touch ignores it); `UiTween` (unscaled-time easing, pooled, no garbage); `UiSafeArea`. These replace `UiClick`/`MenuButton` over time but keep working.

**Screens** are built by editor tools, never by hand: MainMenu, Weapons, Pause, Settings (tabs), World, Tutorial, Loading, Credits. `Tools > Rage Room > 2. Create Test Room Scene` also builds `MainMenu` and registers both scenes in Build Settings, first-run says Yes as in 4.1.

**Data.** `WorldCatalog` (JSON in `Data/Worlds`), `PriceList` (JSON: item id to price, checked against the room layout: every breakable has a price), `Settings` (PlayerPrefs with a version number and upgrades), `GraphicsLevel` rows (exists).

**What stays untouched.** Everything from 4.0 and 4.1: weapons, breaking, cloth. The weapon menu keeps `WeaponMenu`'s open/close/time-slow logic and `TimeControl`.

### 6.1 Hands and grips
**Hands.** One hand model (right; the left is its mirror) built procedurally in Blender: palm, five fingers of three bones and a two-bone thumb, a wrist and a forearm that ends at the screen edge in a plain dark sleeve cuff. Skin is URP Lit with a hand-painted-by-script albedo (pores and vein tint as a small tiling texture, no photo needed), low smoothness, and a warm rim tint in the shader's emission to fake light passing through skin. Three skin tones, set in Settings. Rigged by script with a standard finger-curl convention, exported as FBX; QA renders from Blender show every grip.

**Grips are data.** `GripPose` assets (one per grip *kind*: power-wrap, hammer, bat, sword two-hand, knife pinch, frying-pan, ball-hold, ball-cradle, extinguisher, pick-up) hold each finger's curl and spread as numbers inside anatomical limits. Each weapon's definition names a grip kind and two attach points on its model, `gripMain` and (for two-handed grips) `gripOff`. At runtime a small `HandRig` blends from the empty pose to the grip pose over 0.12 s (unscaled), parents the hands to the weapon's attach points so they never slide, and adds a little wrist tilt from the swing. Picked-up objects use a pick-up pose with the attach point on the object's nearest surface. Throws open the fingers on release.

**Checked in Blender.** For each of the 18 weapons and the pick-up pose a script poses the rig and measures that every fingertip pad is within 4 mm of the weapon's surface or in front of it (no gaps, no more than 4 mm of poke-through), and that each joint is inside its anatomical limit. The numbers go in a report and the QA sheet shows each grip from three sides.

**Reflections.** Blades and other bright metals get a metal material with high smoothness, reflect the room's baked probe, and pick up each neon light's highlight as a moving streak. The knife blade gets a slightly clearcoated mirror finish; a test checks every blade material's metallic and smoothness values are in range and that the weapon is inside the reflection probe's box. How good it looks is judged by the owner in Unity (START_HERE).

**Honesty.** Natural-looking hands are hard to author without seeing them move. Grips are verified by measurement and by renders; the final judgement of "natural" is the owner's, and the grip numbers are data so they can be adjusted without code.

## 7. Verification
Offline tests (the hands add: every weapon names a grip kind and attach points; pose limits; blending reaches the exact pose; hands follow the weapon with no slip across a full swing; blade materials in range): focus graph (every screen reachable by keyboard, no dead ends, back always works); transitions end at exactly the final state at any frame rate and under slow time; settings round-trip, versioned upgrade, defaults; Auto picks the documented level for sample devices and steps down once; budgets per level; the price list covers every breakable; layout rules for each screen at 16:9, 19.5:9 and 4:3 (nothing overlaps, targets at least 44 pt, text fits its box with the longest string); no per-frame allocation in `UiTween`. Layout drawings (HTML to PNG) of each screen for the owner. In Unity only: the look, the glow, the animation smoothness, font rendering; listed in START_HERE.

## 8. Decided by whom
Owner: split Part 3; the menus come first; the look is neon and smooth. Mine (owner can change): uGUI, the colour pair, fonts, the 0.5 ms budget, the bill in Free Smash only, price list, a tutorial of five steps as the spec says.

## 9. Left to the builder
Exact colours, font choice (OFL), sprite sizes, easing curves, wording of settings, the price numbers (plausible real-world prices), the order of tabs.

## 10. Risks
A procedurally modelled hand may look stylised rather than photoreal; if so, a free CC0 hand model can be swapped in because the poses are data and the rig convention is standard.
Fonts and TextMeshPro assets must be generated into the project on first import (TMP needs its essentials import: the setup handles it or tells the owner one click). Glow looks different on a phone's colour space: tune in Unity. Auto level thresholds are guesses until measured on a device.
