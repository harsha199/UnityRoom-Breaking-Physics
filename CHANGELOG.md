# Changelog

## Unreleased: the player character, and third person
- You are now a person: body, hands with nails and creases, face, long hair, grey shirt with rolled sleeves, dark trousers and shoes. In first person her own arms hold the weapons, looking down shows her body, and the shadow on the floor is hers.
- **Third person**, over the right shoulder: V on a keyboard, VIEW on the phone, or *Settings > Controls > View*. The change takes a quarter of a second and is remembered. New players start in first person.
- Nothing about hitting has changed. Aim, reach, damage, swing time and sound still start at her eyes, in both views; third person only adds a camera, and her eyes turn to whatever is under its crosshair.
- The camera is pulled in by walls, floor, ceiling and large fixed things. When there is no room for it at all, you look through her own eyes until there is.
- She walks, jogs, steps sideways and backwards, turns on the spot, breathes, bends and lunges for far targets, throws, and holds every weapon on its real grip. Her feet stay where they stand. All of it is worked out while you play: there are no animation files.
- Hair and shirt hem move on springs and stay outside her body.
- Three levels of detail: 39,989, 19,992 and 10,024 triangles; the two first-person arms 11,294 or 5,906. Graphics level Low has fewer hair cards and hair bones, and the hair is still long and moving.
- About 27 MB more in the app (calculated: 23 MB of textures, 4 MB of meshes; not yet measured in a build).
- *Rage Room > Character > Connect The Player's Character* writes `Resources/PlayerCharacter.asset` again if it is ever lost. Without that file the game is as it was before.
- *Rage Room > Photograph Character (both rooms)* takes her pictures and leaves both scenes as they were.
- The base body is MakeHuman's (CC0 1.0), listed in the credits.
- The fire extinguisher sprays one steady stream from her hand to the crosshair, in both views. What the powder pushes is as before.
- No Setup and no rebuild needed: she is added when a room starts.

## Unreleased: the winged unicorn in the Wooden Room
- A wooden unicorn 1.17 m tall with brass gears and one open side. It walks up and down its lane by itself, legs stepping and wings beating, and turns round at the ends and in front of you. Push it and it goes faster.
- Fixed: it rocked on the spot and never turned round. The lock that keeps pushed furniture upright works along the axes of a thing's inertia, and the unicorn's lean 36 degrees, so the lock also held its turning. It now keeps itself upright without that lock. Its wheels also roll over anything lower than 2 cm.
- Hit it and it comes apart into horn, feathers, legs, boards, axles and gears; the gears roll away. Without its main gear the legs and wings stop. Reset mends it.
- The Big Log and the upright Old Small Log moved to make room.
- Print files for a 20 cm one are in `Builds/wd_unicorn/`. Nobody has printed it yet.
- New on the left counter: an open music box whose crank, drum and gears turn when it is hit. It breaks into 48 pieces.
- Fixed: a blow knocked only about one piece off the music box or the unicorn, too little for the bill. Now a full sledgehammer blow opens the music box and the next solid blow takes it fully apart; the unicorn loses more at each blow and falls apart at the fourth.
- New at the right wall: a grandfather clock 2.10 m tall. Its hands show the real time, its pendulum swings and it ticks softly once a second (Effects slider). Hit it and it stops; three solid blows take it apart into 74 pieces. Reset sets it to the right time.
- New under the first window: a low oak bookshelf, 55 pieces, $240.
- New on the low bookshelf: four rows of old books, $85 each.
- On the PC: run *Rage Room > Give Wooden Room Its Objects* once.

## Unreleased: rolling gears, gliding paper and new objects in the Wooden Room
- Broken-off pieces can roll or glide. Which ones do is set per piece in the object's data. Every other piece moves as before.
- Machines: turn one shaft and every gear follows by its tooth count. A hit turns them, and they run down by themselves. Knock a gear out and every gear after it stops. A moving machine that is hit breaks from where it is.
- New in the Wooden Room: the Gear Model, on the counter at the right, between the radio and the small television. It is walnut with six brass gears, a crank and a paper drawing.
- New objects for the finished Wooden Room are listed in `Data/Rooms/WoodenRoom.objects.json`. *Rage Room > Give Wooden Room Its Objects* places them without building the room again and without a light bake. *Build Wooden Room* reads the same list.
- The room has one shared pool of loose paper: 60 sheets at High, the oldest is used again. Nothing throws from it yet; the desk will.
- Things on wheels can roll along when you walk into them. No object uses this yet.
- `Docs/OBJECTS.md` lists everything in the Wooden Room that breaks.
- About 0.2 MB more in the app (the size of the drawing; the rest is measured with the next build).
- Run *Rage Room > Give Wooden Room Its Objects* once. No Setup, and no room needs a rebuild.

## Unreleased: the sound log (development builds only)
- Development builds and the editor write every sound to a file, with the time, weapon, material, floor, place and loudness, next to the swings, hits, breaks, vibration and shake it belongs to. Sounds left out are listed with the reason.
- When Play stops or the app pauses, the game checks the file and says what passed: in the Console, next to the file, and in the readout on a phone. *Rage Room > Sound > Check Sound Log* does it at any time.
- Nothing you hear or feel has changed, and none of this is in the released game.
- No Setup and no rebuild needed.

## Unreleased: calm sound
- Settings > Sound has a new row, Calm sound: Off, Rain (the default), Deep rumble, Wind and stream, Fire and birds, Ocean waves, Piano, Soft hum, Warm pad and Alpha beat (headphones only). Its volume is the Ambience slider. It plays in the menus too, and takes the place of the room's own tone.
- It follows your play: a streak, many things broken or Overdrive make it deeper and softer, never louder or faster, and it opens up again when you slow down. Every change is a slow fade.
- It stays at least 12 dB under a medium hit with the sliders as they come.
- Rooms built before this get the new row by themselves. About 6 MB more in the app, at most about 1.4 MB in memory (measured with ffmpeg, not yet in a build).
- Run *Tools > Rage Room > 1. Setup Project* once. No room needs a rebuild.

## Unreleased: sounds around you on headphones
- On headphones, a sound behind you now sounds behind you (Steam Audio by Valve, Apache 2.0). The swing, hits, breaks, rolling and big landings are placed; small clinks keep plain left and right. The phone's speaker sounds as before.
- Plugging headphones in or out, or anything else that restarts the audio, no longer loses sounds: each goes on where it would have been.
- The Wooden Room has its own quiet background and a reverb of its size.
- Development builds show where the sound comes out and how many channels iOS allows, in the readout and the log. The "Surround 5.1" switch waits for what an iPhone reports.
- About 6 MB more in the app (an estimate until the first iPhone build), most of it Steam Audio's own head measurements.
- Run *Tools > Rage Room > 1. Setup Project* and *Rage Room > Give Wooden Room Its Sounds* once each. No room needs a rebuild.

## Unreleased: hits, breaks and falls
- Every material has its own sound when you hit it, when it breaks and when its pieces land. Fruit, candy, sand and cloth are new. A television's screen sounds like glass, its case does not.
- Pieces sound of what they are and of the floor they land on: boards and stone patches in the Wooden Room differ. Heavier, faster and bigger pieces sound so.
- The 3 biggest pieces of every break are always heard landing, however much else is playing.
- A landing piece no longer plays two sounds of its own.
- How things break, fall and slide is unchanged. About 0.7 MB more in the app.
- Run *Tools > Rage Room > 1. Setup Project* and *Rage Room > Give Wooden Room Its Sounds* once each. No room needs a rebuild.

## Unreleased: every weapon has its own sound
- All 18 weapons have their own swing, hit, slice, throw, flight, landing or spray sounds, as approved on the listening page. You hear the weapon as well as the thing it hits, and at half volume under a break.
- Thrown things are heard leaving the hand, in the air and landing. The extinguisher hisses, weaker as it empties.
- An axe in wood sounds like a real axe chop. Wood that cracks, splits or breaks through has its own, different sounds.
- How weapons swing, hit and break is unchanged. About 2.5 MB more in the app.
- Run *Tools > Rage Room > 1. Setup Project* once. Rooms need no rebuild.

## Unreleased: sound in sync
- The whoosh now follows the weapon. Its loudness, pitch and brightness come from how fast and which way the tip is moving in every frame, and it sounds from the tip. It is loudest within 15 ms of the tip's top speed at 60 fps for all 14 swung weapons, and stays so when a swing's speed, arc or curve is changed.
- A blow that stops the weapon stops the whoosh in the same frame. The hit freeze is silent and slow motion is softer and lower.
- The sound of a hit item, a landing piece or a rolling ball moves with it.
- Less delay: the audio buffer is 256 samples (about 5 ms) instead of 1024 (about 21 ms).
- New: `SwingVoice`, and two loops made by `Tools/ContentGen/audio/make_swing_loops.py` (about 0.1 MB in the app). Rooms need no rebuild.

## Unreleased: logs to chop
- Two real-looking logs in the Wooden Room, 54 kg and 14 kg. The axe takes a chip out exactly where it lands, the chip drops to the floor, and the log weighs that much less.
- Hit a log near its end and it cracks; hit the crack again and the edge shatters. Chop deep enough and the log falls in two.
- The axe has a mirror-polished edge and darker forged cheeks, and the room shows in it. The Wooden Room's reflections are sharper and include the furniture.
- Two old giants beside them: the big log three times as large (3.6 m, about 1,450 kg) and the small one four times (1.8 m tall, about 880 kg). Weathered bark with dark and bare patches, broken branch stubs and twigs; a twig goes when the wood under it does. They chop, crack and break by the same rules.
- New: run *Rage Room > Build Wooden Room* to place the logs.

## Unreleased: breaking tune
- Heavy blows now add up: furniture, metal, electronics and plastic give way after a few bat swings or 1-2 sledgehammer blows. Light taps and thrown stones still break nothing.
- Damaging hits leave marks (dents, splinters, scuffs), pooled.
- Car side and rear windows burst on one bat hit anywhere. The windscreen spiderwebs, then holes after about 8 bat or 4 sledgehammer blows.
- The aquarium can be broken. The windscreen sits 12 mm further forward, clear of the frame.
- Glue values are version 4: run *Tools > Rage Room > 2* to apply them.

## v4.3 "Real Look" (December 2026)

The look upgrade, from playing 4.2: the room was dark and flat, and the things in it looked blocky. 4.3 relights the room, gives its surfaces real photo textures, rebuilds the weak models, and adds water. It copies over 4.2.1; nothing is deleted or renamed.

### Installing over 4.2.1
Close Unity, copy the contents of the download's `Project` folder over your project folder choosing Replace for every file (or run `INSTALL_43.bat`), open the project, say **Yes** when it offers to rebuild the test room, and press Play. The first rebuild bakes the room's lighting: allow a few minutes.

### Light
- **Baked light.** Building the room now bakes its lighting (bounced light, soft shadows and a shadowmask, at a size an iPhone holds in 5 MB), then re-renders the reflection probe. Moving and breaking things are lit by light probes. A cancelled bake keeps the last good one.
- MSAA 4x on the High graphics level.

### Surfaces
- **Photo-scanned room surfaces** (CC0 sets from Poly Haven, 2K colour and normal, 1K masks): the concrete floor, the walls, the steel plate, the shelves, the rubber mats and the pool tiles. The floor's gloss has wet patches so the neon shows in it. A material you retextured yourself is kept.

### Models
- **38 items rebuilt** in the Blender pipeline: rounded edges (a 1.2 mm fillet on every turned profile, a bevel on boxy parts), at least 64 sides on round things, and at least 2,000 triangles on anything hand-sized; every plain material gets a generated colour and normal map with fine surface detail. A quality gate (`Tools/ContentGen/blender/quality_gate.py`) checks every model's triangles, maps and texel density: 114 items, 0 failures.
- They break exactly as before: the calibrated pieces, masses and glue are kept, the pieces wearing the new materials.
- Nothing in view is a stand-in box or cylinder any more (neon tubes, wires and effect cards excepted).

### Water
- **A wading pool** in the middle of the room: 3 x 2 m of water 18 cm deep in a tiled tray with a 20 cm steel rim you step over.
- **Real floating.** A wave grid (128 cells along the long side) carries ripples that spread, reflect off the rim and die away; what falls in floats or sinks by its density (pine rides 60 % under, glass sinks, a sealed bottle bobs and settles), with water drag and the ripples rocking floating things. Up to 30 things float at once; any more only sink. The water and 60 things in it take under half a millisecond a step in the test harness, with no allocation.
- **Wading.** Walk in and you slow to 60 %; every stride splashes, ripples and sounds; step out and you leave wet footprints that dry in four seconds.
- **Splashes.** A hard entry throws spray and a loud slap, a gentle one a small plop, loudness by momentum. Anything you break above the pool drops into it.
- New: `WaveGrid`, `Buoyancy`, `WaterBody`, `WaterSurface`, `Wading`, `PoolFeedback` (`Assets/_Project/Scripts/Water`); 9 new sounds (`Water_Splash`, `Water_Plop`, `Water_Step`).

## v4.2.1 "Fixes" (December 2026)

A small update over 4.2, from playing it: the room was too dark, the weapon menu was hard to read, and the on-screen buttons stayed on top of the menus. The bigger look upgrade (lighting baked automatically, real surfaces, better models, water) is the next one, 4.3.

### Installing over 4.2
Close Unity, copy the contents of the download's `Project` folder over your project folder choosing Replace for every file (or run `INSTALL_ALL.bat`), open the project, say **Yes** when it offers to rebuild the test room, and press Play.

### Changed
- **Menus own the screen.** While the weapon menu or the pause menu is open, the tutorial banner, the damage bill, the phone buttons and the F1 readout are hidden; they come back when it closes (`MenuState`, `HideUnderMenus`).
- **The weapon menu has tabs:** SMASH, CUT, THROW and SPRAY, one group at a time, in big 290 x 200 cards with large names and Power, Speed and Reach written as numbers 0-10 next to their bars. Click a tab, or press Q / E (controller shoulder buttons). It opens on the tab of the weapon you hold.
- **A brighter, calmer look:** more exposure and fill light, softer bloom, less contrast, a light vignette, barely any grain and no colour fringing. A 4.2 grade still at its old values is updated; one you changed is kept. The see-through haze cards under the work light are gone.
- **Brightness** in Settings > Graphics: -1 to +1 stop on top of the grade, saved.
- The Skip button sits under the tutorial banner and the bill moved to the top right, so nothing overlaps.

### New
- **Photo Tour** (Tools > Rage Room > Photo Tour): eight fixed views of the open room saved as 1920 x 1080 PNGs in `PhotoTour/<date_time>/` next to `Assets`, the same views every time so before and after pictures line up. **F12** in Play saves a screenshot to `PhotoTour/`.

## v4.2 "Menus" (December 2026)

v4.2 is the third part. It is the screens and settings around the game, and your own hands holding everything. It copies over 4.1 (nothing from 4.0 or 4.1 is deleted or renamed). The challenges, the slingshot and scoring that the plan had in this part are the next one, 4.2.1.

### Installing over 4.1
Close Unity, copy the contents of the download's `Project` folder over your project folder choosing Replace for every file, open the project, say **Yes** when it offers to rebuild the test room, and press Play. The first run builds the new screens and hands, so allow a few minutes. Your settings and saves are kept.

### New: a home screen and a UI kit
- **A home screen** (the `MainMenu` scene): the title over a slowly panning still of the Neon Room, Free Smash, Settings, Credits and Quit (desktop only). The world is a card from `WorldCatalog` (one world today; more rooms are a catalogue entry and a scene). Free Smash loads the room through a **loading screen**, asynchronously.
- **A small UI kit** (`UiTheme`, `UiScreen`, `UiScreenStack`, `UiButton`, `UiFocus`, `UiTween`): near-black glass panels, a hot-pink and cyan accent pair, thin bright edges. Every screen slides and fades in and out, buttons glow on hover and focus, squash a little when pressed and click. Everything runs on unscaled time, so it stays smooth in slow motion and pause. Keyboard, controller and touch all reach every button; touch targets are at least 44 pt; screens keep clear of the iPhone's notch and home bar (`UiSafeArea`).
- **The weapon picker, redone:** 18 cards in four groups with a clear selection (hover, keyboard or controller focus, the equipped weapon marked), a detail pane with a large picture, bars and a short line, and the Balls toggle. Tab opens it and slows time as before.
- **A pause menu** (Esc, or the phone button): Resume, Weapons, **Reset room** (every item whole again, the bill back to zero), Settings, Home.
- **A 30-second tutorial** of five steps (look, swing, throw, take the katana, cut the watermelon), each finished by doing it; skippable, runs once, replayable from Settings.
- **A damage bill** in a corner of Free Smash: every item has a price (`Data/Worlds/prices.json`, checked so no breakable is missing one), counted once per item however many pieces it breaks into. It can be hidden; the total keeps running.

### New: settings that take effect
- **Settings** (`GameSettings`, saved with a version number, older saves upgraded): graphics level (Auto, Low, Medium, High, Ultra) and a frame-rate cap; master, effects, ambience and interface volume; look sensitivity, invert Y, a left-handed touch layout; a Feel tab for the switches that were only values in 4.0 (screen shake, flash, haptics, hit-stop, comic sounds); the skin tone of your hands; showing the damage bill; replaying the tutorial.
- **Graphics levels really apply** (`LevelBudgets`): render scale, shadows, post-processing, debris and cloth budgets and the physics step. Auto picks a level for the device on first launch and steps down once, never up, after ten seconds of missed frames; choosing a level yourself turns Auto off.
- **Volume buses:** effects, ambience and interface sounds each follow their own slider.

### New: your hands hold everything
- **Two hands in skin** (three tones) hold every weapon and everything you pick up. The model is built in Blender (`Tools/ContentGen/blender/make_hand.py`): palm, five fingers of three bones and a thumb of two, with anatomical limits (`hand_spec.json`).
- **Grips are measured, not drawn.** For each of the 21 weapon models and for the pick-up pose, `grip_fit.py` searches where the hand sits and how far each finger joint curls so that every fingertip pad touches the surface (or is in front of it), within a millimetre. The results are data (`Data/Hands/grips.json`, with `grip_report.json` listing every gap), and the download has a render of each grip in its `hands` folder. Ten kinds of grip: power-wrap, bat, hammer, two-hand sword, knife pinch, pan, ball-hold, ball-cradle, extinguisher, pick-up. Heavy and long things use both hands, short ones one (the free hand hangs relaxed).
- **They follow the weapon with no slip.** The hands are placed on their grip points every frame after the swing has moved the weapon, with a few degrees of wrist tilt that follow how fast the weapon turns. The fingers close from where they were over 0.12 s (on unscaled time), so changing weapon mid-grip never leaves a frozen hand.
- **Picking things up:** anything you lift with E is taken palm down at the surface point nearest each hand (two hands for a long thing), stays on that spot as it moves, never comes closer to the camera than 0.22 m, and lets go when you drop, throw or smash it. After a throw the fingers open, and the next stone is taken a moment later. The extinguisher is held in both hands and the hand on the handle squeezes while it sprays.
- **Reflections on the blades:** the knife, katana, saber and machete are steel (`MetalContent`): metallic, with a smoothness of 0.96 for the knife (a clear mirror), 0.92 for the katana and 0.85 for the others, and they use the room's reflection probe, so the neon slides along the edge as you turn it. Every weapon uses the probe.

### Changed
- `KitVersion` is 4.2. A project set up with 4.1 is asked once to rebuild the room, with a line saying what is new.
- The weapon menu keeps its open, close and time-slow logic; only its look changed.

### Tests
464 behaviour tests (393 in 4.1), with new groups AA (UI kit), AB (settings), AC (screens), AD (the bill), AE (hands, grips, reflections) and AF (fixes from the final review). The Blender side has its own tests (`Tools/ContentGen/blender/tests`: hand, grips). The API audit covers 1168 Unity symbols with URP and 1096 without, all matched.

### Not verified (look at these first in Unity)
Everything in the 4.2 part of `START_HERE.txt`. Most of all: **do the hands look natural?** The fingers were fitted by measurement against each model and checked in renders, but the hand model's import into Unity (its bones' orientation and its mirror for the left hand) could only be checked against the spec, not seen. The grips are data, so a hand that looks wrong can be refitted without code. Also: how the screens look and move, the feel of the picker with a controller, the blade reflections in the real lights, and the frame rate with the hands on screen.

## v4.1 "Soft" (December 2026)

v4.1 is the second of four parts. It adds things that are soft: they hang, drape, dent, tear and spill. It copies over 4.0 (nothing from 4.0 is deleted or renamed).

### Installing over 4.0
Close Unity, copy the contents of the download's `Project` folder over your project folder choosing Replace for every file, open the project, say **Yes** when it offers to rebuild the test room, and press Play. The first run builds the new soft items, so allow a few minutes. Your settings are kept.

### New: a cloth solver
- **`Soft/ClothSim`** is a position-based cloth and rope solver in plain C# (no Unity physics object per particle): stretch, shear and bend links, air drag, collision against the room's colliders, and tearing where a stretch is held too long. A budget (`ClothSettings`, by graphics level) shares particles between all the cloths in the room, so more cloths never means a slower frame.
- **Cuts and tears.** A blade's swept edge cuts the links it crosses; a heavy blunt blow tears an overstretched sheet; a cut-off piece that falls becomes its own scrap.

### New: soft things in Room 1
- **Curtains** on rods with rings, in front of the windows; the panes behind them still break.
- **A clothesline** between two posts with sheets and towels pegged on it. Cut the line and everything falls.
- **Hung things** swing on ropes and chains: the wine bottles, the light bulb, the chandelier on its chain, the punching bag. Cut a rope and the load falls; a chain only clanks and sparks. Ropes, the clothesline's cord and chains are drawn (`CordTube`).
- **A bed** with a mattress, a duvet and pillows. A blade slits a pillow and cotton or feathers drift out; the duvet rips and lets out a few tufts.
- **A sofa and an ottoman** that dent under a blow (`SoftSurface`, `DentField`) and give up stuffing when the cover is cut.
- **The punching bag** is filled with sand (`SandBag`); a slit lets it run out and pile up.
- **The pinata** hangs from a hook. A bat or hammer cracks the papier-mache; a katana opens it; the candy (`CandyPool`) spills and scatters.
- The room has a new **Middle** zone and a **Bedroom**; it now holds 113 items. Tests W16 to W20 check clearances, that every zone's middle can be walked to, hanging heights and the budgets at every graphics level.

### New: checked against a second engine
- `Docs/PHYSICS_CHECKS.md` gained the punching bag's swing and the candy spill. The kit's bag matches Bullet within 10% on its peak angle and 5% on its period. The candy spread is bracketed, not matched, because the stand-in engine cannot tumble a body (see the play-test checklist).

### Changed
- `KitVersion` is 4.1. A project set up with 4.0 is asked once to rebuild the room, with a line saying what is new.

### Tests
393 behaviour tests (296 in 4.0), with new groups U (pinata), Y (cloth solver) and Z (cloth in the scene), plus W16 to W22 for the room. The API audit covers 1082 Unity symbols with URP and 1016 without, all matched.

### Not verified (look at these first in Unity)
Everything in the 4.1 part of `START_HERE.txt`: curtains, line, bag and pinata by eye; how soft hits sound; how far the candy spreads; frame rate with every cloth moving.

## v4.0 "Real" (December 2026)

v4.0 is the realism version, the first of three parts. Things now weigh what they weigh, break where they are glued, and sound like what happened. There are 18 weapons, the room has grown to 14 × 10 m, and the kit holds 108 items you can smash.

### Upgrading from 3.2 (read this first)
4.0 replaces the room, the models and most of the scripts, so a **clean replace** is safer than copying over the top:
1. **Commit first**, so you have a save point to go back to.
2. Close Unity. In the project folder delete `Assets/_Project` and `Assets/Models`, then copy everything in the download's `Project` folder in (`Assets`, `Tools`, `Docs`, `.github`, `README.md`, `CLAUDE.md`, `CHANGELOG.md`, `.gitignore`, `.gitattributes`).
3. Open Unity and wait for the import. It takes longer than before: there are about 100 models with their textures. When Unity offers to build the room, click **Build it**. The first run builds about 100 item prefabs, so allow several minutes.
4. If you changed `Feel.asset` or the material presets, their values are replaced by the kit's. Players' comfort switches (shake, flash, vibration, hit-stop, slow motion) go back to their defaults once, because 4.0's feel is different (`FeelSettings.SettingsVersion` is now 4).

### New: real-world physics
- **Real materials, masses and shapes.** Every item has a measured mass, centre of mass and inertia from its own mesh, clamped to a believable range for what it is made of. Friction, bounce and rolling resistance come from a table of material *pairs* (rubber on concrete is not glass on steel), applied through PhysX's contact-modify callback. The physics step is 1/90 s. Graphics levels (Low to Ultra) set the physics step and the budgets for awake bodies, particles, the champagne tower's tiers and the pooled sets; Part 1 always runs at High, and Part 3's settings screen will change it (`LevelBudgets`).
- **Calibrated against a second engine.** The kit's numbers were run through Bullet for drops, throws, bounces, rolls, a bat swing and the champagne towers, and each result is judged against a spec line. `Docs/PHYSICS_CHECKS.md` has the report (28 pass, 1 measured, 0 fail).

### New: things break where they are glued
- **The glue model.** A breakable is a set of pieces held together by glued faces. A blow loads the bonds near the contact; a bond that is overloaded breaks, and part of its overload runs on into its neighbours as a crack. Pieces that end up with no bond to the main body come away; the rest stay on. So a hard blow shatters glass in a spray, a soft one leaves a star crack, and wood splits along its grain. `Docs/DESTRUCTION_SYSTEM.md` explains the numbers and how to tune them.
- **Blade cuts.** Katana, saber, machete, axe and chef's knife cut closed meshes for real: the slicer cuts the mesh along the blade's path, caps the cut faces and gives the two halves their own mass. A cut apple falls in two halves, each with its own mass.

### New: 18 weapons
- **Nine to smash with:** baseball bat, iron rod, crowbar, sledgehammer, medieval mace, war hammer, frying pan, cross-pein hammer, pipe wrench. **Five that cut:** katana, saber, machete, axe, chef's knife. **Three to throw:** stones, balls (baseball and football), and a bowling ball you roll. **One to spray:** a fire extinguisher.
- Each weapon's mass, balance and swing time come from its model, so a sledgehammer really is slower and harder-hitting than a bat. The weapon menu (**Tab**, or the phone's weapons button) shows all 18 on cards with bars for mass, reach and swing speed that come from the same physics, a **Balls** toggle for baseball or football, and a **Credits** page.
- **Keys:** 1 bat, 2 iron rod, 3 katana, 4 chef's knife, 5 stones, 6 balls, 7 sledgehammer, 8 axe, 9 frying pan, 0 bowling ball. The mouse wheel, the wall rack and the menu reach the rest.
- **Pick up and throw anything loose:** press **E** (or tap it on a phone) to lift a thing; it floats in front of you on a spring and stays a real body. Hold the button and let go to throw it, or press E again to put it down.

### New: recorded, physics-driven sound
- **78 recorded sounds in 334 takes** replace the synthesized stand-ins. They are made from Kenney's Impact Sounds (CC0) and the Oculus Audio Pack 1 by Meta Platforms, Inc. (CC BY 4.0), trimmed, layered and processed for this game; the Credits page carries the licence line the Meta pack requires.
- Each break, hit and landing plays layers chosen by the blow: light, medium or heavy; pitched by the object's size; mixed by the surface it hit. Rolling and sliding things make a rolling or scraping sound that follows their speed. Distance takes the highs off and adds room reverb. 18 voices for impacts plus 6 for loops.
- The synthesized sounds stay as fall-backs. `Docs/AUDIO.md` has the details.

### New: the safety visor
Shards, chips, juice and powder that hit the camera land on a visor in front of your eyes, as drops and chips that run and fade. The centre of the view stays clear. It uses the new `VisorDrop` shader to bend the view where a drop is, which needs URP's **Opaque Texture** (Setup turns it on). On the lowest graphics level the drops are plain sprites. `FeelSettings.VisorEffectsEnabled` turns it off.

### New: the Neon Room
- **A bigger room, defined by data.** The room is 14 × 10 × 3 m and its contents are in `Assets/_Project/Data/Rooms/NeonRoom.layout.json` (82 entries, 107 things): a kitchen, a dining corner, a bedroom, a party table, an office, a gallery, a living area and the rack area. Add or move things by editing that file; menu 2 builds from it.
- **Real surfaces.** Poly Haven photo textures for the concrete floor, the wall boards and the shelf wood; a HERE marker decal where you start.
- **A champagne tower:** 30 coupes stacked as Bullet settled them. Hit the bottom one and the tower comes down.
- **Things that behave like what they are:** the dishwasher has a hinged door (knock it open with a hard blow, or press E) and plates, glasses and mugs on its racks; a printer throws paper when hit; the water cooler's bottle leaks when cracked, thinner and slower for each crack, and leaves a puddle that wets the floor's friction; monitors glow and hiss when they fail, then flicker and go dark.
- **Settled, not dropped:** the editor steps the physics for a couple of seconds after building the room, so stacks and piles start asleep and at rest.

### New: content is data
Every item is two JSON files and an FBX pair. `Tools/ContentGen/blender` builds them in Blender from `model_items.py` (modelled items) or from downloaded Poly Haven models; `ItemBuilder` turns them into prefabs. `Docs/BREAKABLE_MODELS.md` explains how to add one. There are 108 items: 70 from Poly Haven (CC0) and 38 modelled for the kit. Every item passes the same QA check (closed meshes, size, mass range, triangle budget, a connected glue graph). The whole room stays under 600,000 triangles and about 250 MB of texture memory on an iPhone (W15 checks both).

### Changed
- Materials: 14 presets (5 new: Plastic, Cardboard, Stone, Food, Polycarbonate; Metal, Wood, Electronics and the others re-tuned). 26 effects (8 new, including cut effects such as wood chips).
- The old scatter code is gone: every breakable breaks through one runtime path (the glue solver), whether it came from the Blender importer or a builder menu.
- Hit detection, stops and aiming are unchanged, but the swing's reach and speed now come from each weapon's own mass and balance.
- `FeelSettings` is versioned. The Visor and comic-sound switches are settings values without a screen yet; the Settings screen comes in Part 3, like 3.2's other Feel settings.
- The extinguisher's overlap query grows when it fills, so a big pile of debris can't hide what you spray.

### Tests
296 behaviour tests (109 in 3.2), in these new groups: N glue, O cuts, P physics, Q weapons and the menu, R throwing and holding, S sound, V visor, W room, X calibration. `Tools/Verification/README.md` lists every group. The API audit covers 1044 Unity symbols with URP and 978 without, all matched. The Blender scripts have their own tests (`Tools/ContentGen/blender/tests`).

The final review found and fixed three things before release: thrown stones and balls could not be spawned in the Editor (a `?? AddComponent` on a fake null), their anti-skip size read an empty box from inactive objects, and the safety visor looked at pieces before a weapon's blow had reached them. The powder's top push speed no longer overshoots by one step either.

### Known limits
- **Not run in Unity before delivery.** Everything was checked in the stand-in engine and the audits; PhysX, the renderer, audio playback and the VisorDrop shader have not run. `START_HERE.txt` has a play-test checklist; if the Console shows an error on first import, local Claude Code with MCP for Unity can read it and fix it.
- The recordings were measured, never listened to; expect to adjust volumes by ear.
- Hinge direction of the dishwasher door, how the champagne tower settles and what a thrown bowling ball does to a pile can only be judged in Play mode.
- A cracked-but-still-bonded monitor stays lit, and a printer only throws paper on hits hard enough to mark its glue.
- The Settings screen, more rooms and the store come in Parts 2 and 3 (`Docs/ROADMAP.md`).

## v3.2 (December 2026)

v3.2 is the one-click version: open the project, click **Build it**, press **Play**. The test room now has the 12 free models in it, ready to smash. This download includes them, with their textures, so you don't need the earlier model downloads.

### Upgrading from v3 or v3.1
1. **Commit first**, so you have a save point to go back to.
2. Close Unity. Copy everything in the download's `Project` folder into the project folder and choose **Replace** for every file.
3. Open Unity and wait for the import (a few minutes, while the models come in). When Unity asks to build the test room, click **Build it**. Then press **Play**.

Building the room **replaces** `Assets/_Project/Scenes/RageRoom_Test.unity`. If you changed that scene and want to keep it, duplicate it first (select it, then Ctrl+D).

### New
- **The free models are in the test room.** **2. Create Test Room Scene** finds them in `Assets/Models/PolyHaven`, makes each one breakable (as menu 3 does, all 12 at once) and puts it in the room. You start facing the steel wall:
  - on your left, a dining corner: the table with the TV, the laptop and a vase on it, a chair on either side, and the lamp hanging over it;
  - the antique vase, on a wooden pedestal by the left wall;
  - behind you, the ornate mirror on the wall at eye height, and the two trash cans in the right-hand corner;
  - the desk lamp, clamped to the office desk.

  Things stand on the floor, the table or the pedestal, and settle when you press Play. The mirror and both lamps stay where they are until they break; then their pieces fall.
- **The hanging lamp lights the table.** Its globe glows warm white, with a real light inside that goes out when you smash it.
- **Unity offers to build the room** the first time it opens a project with a new version of the kit. It asks once per version in each project; **Not now** changes nothing.
- Models you already built with menu 3 are used as you left them. Models missing from the project are left out, and the dialog says which.

### Fixed
- **Normal maps on imported models.** Unity's FBX import puts a model's normal map on its material but imports the texture as a plain one, so the surface detail shades wrongly until someone sets the texture to *Normal map* by hand. Menus 2 and 3 now do that for every texture a model uses as its normal map.

### Tests
109 behaviour tests (96 in v3.1). The new ones check, on stand-ins with the models' real measured sizes:
- all 12 models are built and placed, and building the room twice gives the same room;
- everything is inside the room, overlaps nothing, and stands on the floor, the table or the pedestal, or is fixed in place;
- the mirror hangs on the wall at eye height, facing into the room, and the desk lamp is clamped to the desk without touching what's on it;
- smashing the hanging lamp puts its light out, leaves its canopy up and drops the glass;
- a prefab you changed is kept; with models missing, the rest still go in and the dialog says which; without the models, the room is built as before;
- no tile or model is within reach of more than 4 lights;
- Unity offers to build the room once, after the import, and never in batch mode;
- normal maps are imported as normal maps, by menu 3 and by the room, including for models built before.

The API audit covers 878 Unity symbols with URP and 811 without, all matched against Unity's C# source for 6000.3.28f1 and 6000.3.30f1.

### Known limits
- **Not run in Unity before delivery**, and neither was importing the free models. If the Console shows an error, local Claude Code with MCP for Unity can read it and fix it.
- **Roughness and metal maps** aren't set up on the free models: URP's FBX import doesn't read them, so every surface starts with medium shine. See `Docs/BREAKABLE_MODELS.md`.
- The stand-in engine has no PhysX, so how things settle and topple still needs a look in Play mode.

## v3.1 (December 2026)

v3.1 comes with breakable versions of the free Poly Haven models (see `Docs/BREAKABLE_MODELS.md`) and teaches the builder about them.

### Upgrading from v3
1. **Commit first**, so you have a save point to go back to.
2. Close Unity. Copy the update into the project folder and choose **Replace** for every file. Only two editor scripts, the docs and the offline tests changed.
3. Open Unity. You don't need to run Setup again: the builder creates the new Metal preset, with its sounds and sparks, the first time you build something made of metal.

### New
- **Metal preset**, for trash cans. Thin steel doesn't shatter: a hard blow knocks the lid and handles off. Every part stays a solid piece (steel never turns to crumbs), clangs like the steel wall and throws sparks.
- **Hanging lamps:** the builder makes ceiling lamps (names with *ceiling*, *pendant* or *chandelier*) kinematic, so they hang where you put them until they break. Then their pieces fall.
- **More names recognised:** *laptop* (2.5 kg), *crt* (old tube TVs and monitors, 18 kg), *ceiling*/*pendant*/*chandelier* (the glass shade, 1.5 kg), *lamp* (desk lamps, 2 kg; checked before *desk* and *table*, so a desk lamp isn't a 20 kg desk) and *trash*/*garbage*/*dustbin*/*rubbish* (Metal, 5 kg).
- A project set up by an older kit gets any new preset from the builder itself, with its sounds and effects.

### Fixed
- `Docs/DESTRUCTION_SYSTEM.md` §5 said to stretch wood 4× along the grain before fracturing. That gives thin slices across the grain. Squash it to ¼ along the grain instead, fracture, then scale it back up: the cells come out 4× longer along the grain, like splinters.

### Tests
96 behaviour tests (92 in v3). The new ones: the free models' names get the right material and mass; a project set up before the Metal preset gets it from the builder; a metal bin's small handles fly off as solid pieces; a ceiling lamp hangs until it breaks.

## v3 (December 2026)

v3 adds hit feel, sound, effects and the room's look. Every hit now freezes for a moment, jolts the camera, flashes, vibrates and thumps, the way a fighting game sells a blow. The kit also has its own sounds and particle effects, and the test room is a dark neon room with a wet, reflective floor.

### Upgrading from v2
1. **Commit first**, so you have a save point to go back to.
2. Close Unity. Copy the kit into the project folder and choose **Replace** for every file. Include **`Assets/Plugins`**: it's new in v3, and it holds the iPhone vibration code. Copy `Assets/_Project`, `Tools`, `Docs`, `.github`, `README.md`, `CHANGELOG.md` and `CLAUDE.md` too.
3. Open Unity and run **Tools → Rage Room → 1. Setup Project** again. It:
   - builds the particle effects;
   - gives your material presets the kit's sounds, effects and flash colours (empty slots only; clips you assigned yourself are kept);
   - creates the hit-feel profile;
   - turns on HDR, reflection-probe box projection and per-pixel lights in your URP assets.

   The dialog lists what it changed. Your physics numbers aren't touched.
4. Run **2. Create Test Room Scene** again. It **replaces** the test scene with the new room. If you changed that scene and want to keep it, duplicate it first (select it, then Ctrl+D).
5. Optional: **Window → Rendering → Lighting → Generate Lighting** (a few minutes) adds soft bounce light. The room is lit without it.
6. Once the new room works, you can delete `Assets/_Project/Generated/Materials` and `Assets/_Project/Generated/CrackMarker.prefab`. v3 no longer uses them.

### New: hit feel ("it really hit")
- **Hit weight.** Every weapon hit gets a weight from 0 to 1, and everything below scales with it. The weight combines the blow's force with how much the hit slowed the tool. A blow that's stopped dead (the bat on the toilet) weighs the most. A fast swing through glass weighs little, because there the burst of shards and the sound carry the hit. All the numbers are in one asset, `Assets/_Project/ScriptableObjects/Feel/Feel.asset`, and changes to it apply while you play.
- **Hit-stop (the freeze frame).** Game time stops for a few frames. Measured in the tests: a tap 0 ms, glass 43 ms, the bat on the toilet 89 ms, a sledgehammer blow 115 ms (fighting games use about 4–8 frames). The weapon holds where it struck, and what it hit trembles. Sound, camera, flash and sparks keep moving through the freeze. A swing freezes once, unless a later hit in it is 1.5× harder, so a swing through a shelf of glasses never stutters.
- **Time Control** is now the only script that changes `Time.timeScale`. Hit-stop, slow motion and pause go through it, and the slowest request wins, so two effects at once can't leave the game frozen. Freezes are timed in real time, so they last the same at 30 or 120 fps. Slow motion also shrinks the physics step: debris keeps moving smoothly, and the chair's joints stay exactly as strong.
- **Camera:** a shake that grows with the square of the hit (taps barely move it, big hits rock it), a knock in the direction the blow pushes back, and a quick zoom punch. Winding up narrows the view a little, to build tension. All of it is visual only: aiming and hit detection never see the shake.
- **Impact flash:** a split-second burst of light at the contact point, in the colour of what was hit (cool white for glass, amber for wood, electric blue for electronics; *Impact Flash Color* on each material preset). Metal on metal also throws sparks. At most 3 flash lights at once, without shadows.
- **Vibration:** on iPhone, Taptic Engine taps that match the material: a crisp click for glass and porcelain, a deep thud for a blow stopped dead. In the Editor and on desktop, a connected gamepad rumbles. Pulses closer than 40 ms apart merge, so smashing a shelf feels like a crunchy rattle rather than a continuous buzz.
- **Punch:** a low thump layered under heavy hits.
- **Slow motion, kept rare:** when one hard swing breaks something heavy (5 kg or more) or 3 things at once. It runs at quarter speed for 0.35 s, then eases back to full speed, with an 8 s cooldown so it stays special.
- **Swings:** a whoosh that gets louder the more you wind up, a motion trail while swinging, and a knock-back when a blow is stopped dead.
- **Comfort settings** (`FeelSettings`): shake and flash strength, vibration, hit-stop and slow motion, each saved on the device. Wire them to your settings menu. Some players get motion sick from shake, and App Store reviewers look for a way to turn vibration off.
- The **F1 readout** also shows how the last hit was felt: its weight, force and freeze.

### New: sounds and effects
- **58 starter sounds**, synthesized by `Tools/ContentGen/make_sfx.py`, so there's no third-party audio. They cover breaks, hits and debris for every material, plus the floor, the steel wall, tool impacts, whooshes and the punch thump. Swap any file for a real recording with the same name and everything picks it up (`Docs/AUDIO.md`).
- **18 particle effects** (built by Setup into `Assets/_Project/Generated/FX`): glass glints and crumbs, ceramic and terracotta shards and dust, wood splinters, electronics, and sparks. Each one is a single short burst of about 40 particles at most, so a dozen can play at once on a phone.
- Every material preset gets its sounds and effects, and every tool and room surface gets its sounds. Each tool sounds like itself: the bat's knock, the golf club's ring, the sledgehammer's low clang.
- **Content is applied once.** Setup fills only empty slots, once per kit content version. A slot you emptied on purpose stays empty.

### New: the neon room
- **Near-black room, neon light.** Matte black plywood and wet black rubber mats. Red neon by the steel throwing wall and target, blue over the glassware, plus magenta, cyan and blacklight on the other walls. There's a caged work light, spray paint (RAGE, SMASH, BREAK and a bullseye), haze and dust in the air.
- **Real-size textures**, drawn from maths by `Tools/ContentGen/make_textures.py`, so they're yours to use anywhere. A 1.22 × 2.44 m plywood sheet, 1 m rubber mats with standing water, 2 m steel plates with welds and dents, and pine grain that runs along each piece.
- **The wet floor reflects the room** through one reflection probe, baked to a file when the room is built.
- **Colour grade:** bloom, ACES tonemapping, teal shadows and warm highlights, vignette, film grain and a touch of colour fringing. The camera renders in HDR, with SMAA and dithering, so there's no banding in the dark.
- **Built for phones:**
  - 6 live lights, and only the work light casts shadows (a spot light needs one shadow map; a point light would need six).
  - Walls, floor and ceiling are built from tiles, so no tile is lit by more than 4 lights. That's how many URP's Forward renderer gives each object by default.
  - One baked reflection probe, light probes for moving debris, and a light-baking setup sized for a phone.
- **Your edits are kept.** The room's materials, colour grade and lighting setup are assets in `Assets/_Project/Generated/Room`. Rebuilding the room only creates the ones that are missing. Delete one to get the kit's version back.
- Without the room textures (for example if `Assets/_Project/Art` wasn't copied), the room still builds in plain colours, with one warning that says what's missing.

### Tests and checks
- **92 behaviour tests** (v2 had 43):
  - J: 28 feel tests (the freeze, time control, camera, flash, vibration, slow motion and comfort settings);
  - K: 7 content tests (every material sounds and looks like what it is);
  - L: 14 look tests, which check how the room is built: light budget, reflection probe, colour grade, textures at real size, and rebuilds that keep your edits.
- **The GitHub check** also runs when the kit's sounds or textures change. It still doesn't download Git LFS files: the tests read each sound's length from the small pointer file that GitHub leaves in its place.
- **API audit:** 857 Unity symbols, all matched. URP 17.3.0 and Core RP are checked too, against Unity's Graphics source for 6000.3. The audit tool has a new `--define RAGEROOM_URP` option, so it checks the URP code as Unity compiles it.

### Known limits
- **v3 hasn't been run in Unity yet.** The tests can't see rendering, shaders, lighting or sound. The light positions and brightness, the grade, and how the effects look are starting points to tune by eye in Play mode.
- **Flashes and the 4-light limit:** while an impact flash is lit, a tile near it can be within reach of more than 4 lights, and URP's Forward renderer then leaves out the dimmest for those few frames. If you see tiles flicker when you hit things, lower *Max Lights* or *Max Range* on the Impact Flash, or use the Forward+ renderer, which has no such limit.
- **Vibration on Android phones:** none yet. The phone plugin is iPhone-only; Android gets gamepad rumble only. `Haptics.Backend` is the place to plug in an Android vibrator.
- The stand-in engine still has no PhysX solver, so tumbling and stacking need a look in Play mode.

## v2 (December 2026)

### Upgrading from v1
- **Menus were renumbered:** 1. Setup Project, 2. Create Test Room Scene, 3. Build Breakable From Selection. Menu 3 replaces v1's *Build Fractured Prefab From Selection*.
- **`JointBreakFeedback` is gone.** Put an **Assembly** on the root of jointed furniture instead (see `Docs/DESTRUCTION_SYSTEM.md` §6).
- **Setup never overwrites presets you already have**, so a v1 project keeps v1's numbers. To get the v2 values, delete `Glass` and `Porcelain_Heavy` in `Assets/_Project/ScriptableObjects/Materials` (or the whole folder, if you haven't tuned anything) and run menu 1 again.
- Run **2. Create Test Room Scene** again to get the new test room.
- Copy `Tools/` and `.github/` into the project too, and the updated `.gitignore`.

### New: checks you can run without Unity
- **`Tools/Verification`**: a stand-in for `UnityEngine` and `UnityEditor` that runs the kit's real scripts, and **43 behaviour tests** that play the test room. They swing at things, drop and throw things, and check the results against real-world expectations. Run them with `dotnet run --project Tools/Verification/Tests`. The stand-in has exact impulse maths but no PhysX solver, so feel still needs Play mode.
- **API audit**: every Unity API the kit uses (536 symbols) was checked against Unity's own C# source for 6000.3.28f1, plus the Input System and uGUI sources. All matched.
- **GitHub Actions** (`.github/workflows/verify.yml`) runs the tests on every push that changes scripts. `Tools/Verification/run-tests.ps1` runs them on Windows.

### Physics
- **Bracing:** something resting against a fixed surface (a keyboard on a desk, a toilet on the floor) takes the whole blow, as it would on an anvil, instead of only its own mass resisting.
- **Fixed: corner landings.** A bottle that lands on its edge now breaks like one that lands flat. The kit takes the larger of the physics engine's impulse and reduced mass × closing speed.
- **Splash:** falls and throws spray pieces sideways along the surface they hit (*Impact Splash* on each profile: glass 0.45, crate 0.15).
- **Fixed: fast fragments.** Pieces use speculative continuous collision detection and a spin cap, so fast shards can't pass through walls or spin absurdly.
- **Presets retuned** to the measured impulses: Glass integrity 0.5 → 0.3; Porcelain_Heavy threshold 30 → 36 and integrity 40 → 45. The bat bounces off a floor-braced toilet, and the sledgehammer breaks it in 2 blows.
- The docs' reference impulses are now measured, not estimated. A full bat swing on a bottle delivers 4.4 N·s, the bat on the toilet 38 N·s, and the sledgehammer 67 then 56 N·s.

### Swinging and aiming
- **Fixed: reach and aim.** v1's swing didn't reliably hit low targets or the point you aimed at. Now your hands reach up to 2 m and shift to bring the weapon's sweet spot through the aim point, with a small aim assist. 55 test swings (5 weapons × 11 targets from the floor to 1.95 m) all land.
- **Overhead chop:** while you wind up, the kit rehearses a sideways swing and an overhead chop and keeps the one that reaches your target first. Looking down steeply prefers the chop.
- **What stops a swing** is now explicit: walls, fixed furniture and anything at least 2× the tool's strike mass. Debris and light objects never do. The rehearsal and the real swing share one query (`MeleeWeapon.Probe`), so they always agree.
- **Fixed: hit detection at low frame rates.** Swings are checked in 8° slices, so the same swing lands the same at 120 and 15 fps.
- **Fixed: deep debris piles.** Physics queries now grow their buffers when full. Unity silently drops hits that don't fit, so a bottle sitting in a pile of shards could be missed, and part of a big heap could stay frozen in mid-air when what it rested on broke.
- **Fixed: Console errors** when a swing starts already touching a non-convex mesh collider.
- **Steel pipe** added, for 5 weapons in all.

### Furniture and structures
- **Assembly** (replaces `JointBreakFeedback`): parts joined by Fixed Joints are backed by everything still joined to them, and a blow the joints can't pass on (*Joint Strength*, in N·s) snaps the struck part off. Joints left at an infinite break force get one for falls. A part that shatters detaches from the rest. **PartDetached** fires for scoring.
- The test room has a jointed chair, a keyboard whose keys fly, and an old monitor.

### Debris and performance
- **Fixed:** frozen debris thaws when anything moves into it, when what it rests on breaks, or when it's hit.
- **Fixed:** the debris age queue no longer grows without limit when pieces leave through lifetimes or room resets.
- **Fixed:** effects are forced to non-looping, so a looping particle system can't hold a pool slot forever.
- **Debug readout (F1):** fps, live debris / budget (settled), and audio voices.

### Tools and controls
- **3. Build Breakable From Selection:** select the intact and the fractured model together to get the fractured prefab *and* a ready-to-smash breakable. Material and real-world mass are guessed from the file name (26 item names from the brief tested). It warns about misaligned models, non-uniform scale, and models with more than 120 pieces.
- **Touch:** drag while holding the swing button to keep aiming.
- **Walking into things** shoves them like a person would, never faster than walking speed.

### Docs
- README, `CLAUDE.md`, `Docs/DESTRUCTION_SYSTEM.md` and `Docs/ROADMAP.md` rewritten for v2. Time-sensitive facts were re-checked in December 2026: Unity 6.7 LTS is still in beta, and Unity Build Automation includes 100 Mac minutes a month.

### Known limits
- The kit has **not been run in a real Unity Editor yet**. The first time you open it, check the Console (README → Troubleshooting).
- The tests' stand-in has no PhysX solver, so tumbling, stacking and joints under sustained load need a look in Play mode.
- uGUI was checked against its 1.0.0 source; Unity 6 ships 2.0.0. Run the API audit once on your PC (`Tools/Verification/README.md`).

## v1 (November 2026)
- First version: destruction system (real-mass collision maths, material profiles, pooled pre-fractured debris with a live-piece budget), four weapons, desktop and touch controls, pooled audio and effects, Setup and test-room tools, and the roadmap.
