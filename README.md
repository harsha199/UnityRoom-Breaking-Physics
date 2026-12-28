# Rage Room — Unity Starter Kit (v4.3 "Real Look")

A physics-first starter kit for a rage room smash game. Built for **Unity 6.3 LTS** with the **Universal Render Pipeline (URP)**, targeting **iOS** (test on Android first; see `Docs/ROADMAP.md`). What changed since v1 is in `CHANGELOG.md`. 4.2 is the third part (`Docs/ROADMAP.md` §0).

**What's inside**

- **Real light, real surfaces, water (new in 4.3).** The room's light is baked, its floor, walls and steel are photo-scanned, 38 items were rebuilt with rounded edges and fine surface detail, and a wading pool in the middle floats wood, sinks glass, ripples as you wade through it and splashes when you throw things in. `CHANGELOG.md` lists it all.
- **Menus and hands (new in 4.2).** A home screen, a redone weapon picker, a pause menu, settings that take effect (graphics levels with Auto, volumes, sensitivity, skin tone), a 30-second tutorial and a running damage bill, all in one neon look that animates smoothly and works with keyboard, controller and touch. And your own two hands in skin, holding every weapon and everything you pick up, with the blades reflecting the room. `CHANGELOG.md` lists it all.
- **Soft things you can cut, rip and burst (new in 4.1).** A cloth solver drives curtains that can be slashed and torn, a clothesline with sheets and towels you can cut down, a bed with a duvet and pillows that burst into cotton or feathers, a sofa and ottoman that dent, a punching bag that swings on its chain and pours sand when slit, and a piñata that opens with a bat or a katana and spills candy over the floor. Ropes and chains are drawn, and hung things swing and fall when the rope is cut. `CHANGELOG.md` lists it all.
- **Things weigh what they weigh.** Every one of the 113 items has a real material, a measured mass and balance, and its own friction and bounce against whatever it touches. A bowling ball rolls and slows like one, paper flutters, a glass dropped on tile breaks and a plate on a rubber mat usually doesn't. The numbers were cross-checked in a second physics engine (`Docs/PHYSICS_CHECKS.md`).
- **Things break where they are glued.** A breakable is a set of pieces held by glued faces. A hit loads the glue near it; the weakest bonds go, cracks run along them, and what is no longer attached falls away. Glass webs and shatters, wood splits along its grain, a trash can loses its lid, a TV's screen goes before its casing.
- **Blades that cut.** The katana, saber, machete, axe and chef's knife slice closed meshes along the blade's path, with capped, solid halves that each weigh what their shape weighs.
- **18 weapons.** Nine to smash with (bat, iron rod, crowbar, sledgehammer, mace, war hammer, frying pan, cross-pein hammer, pipe wrench), five that cut, stones and balls to throw, a bowling ball to roll, and a fire extinguisher to spray. A **weapon menu** (Tab, or the phone's button) shows all of them with bars for mass, reach and speed that come from the physics, and a Credits page. Press **E** to pick up anything loose, and let go to throw it.
- **Sound that follows what happened.** 78 recorded sounds (334 takes) are layered by how hard the blow was, pitched by the size of the thing, mixed with the surface it hit, and dulled by distance. Rolling and sliding things make their own sounds.
- **A safety visor.** Shards, chips, juice and powder that fly at you stick to the visor in front of your eyes, bending the view where they sit.
- **A room that looks the part.** The 14 × 10 m neon room has photo-textured concrete, boards and shelves, a kitchen (with a dishwasher whose door really opens), a dining corner, a bedroom, an office with a printer and monitors, a living area, a gallery and a party table with a 30-glass champagne tower. Near-black, lit by neon, with a wet-looking floor. Its contents are one data file (`Assets/_Project/Data/Rooms/NeonRoom.layout.json`).
- **Hits you can feel, the way fighting games do it.** A freeze frame, a camera jolt, a flash in the colour of what was hit, an iPhone tap that matches the material and, rarely, slow motion for a big break. All tunable in one asset, and players can turn each one down or off.
- **Content is data.** An item is an FBX pair and two JSON files. `Tools/ContentGen` builds them in Blender; `Docs/BREAKABLE_MODELS.md` shows how to add one.
- **Tests you can run without Unity.** 492 behaviour tests play the room in a stand-in engine and check the physics, the breaking, the sound, the visor and how the room is built (`Tools/Verification`), plus the Blender pipeline's own tests.

> **Honesty note.** This kit was built in a cloud session without access to Unity. How it was checked:
> - **API names:** every Unity API it uses (1218 of them, URP included) was checked against Unity's own C# source for 6.3 LTS, versions 6000.3.28f1 and 6000.3.30f1.
> - **Behaviour:** its scripts ran in a stand-in engine that copies Unity's rules but has simplified physics (no PhysX solver). All 492 behaviour tests pass there (one timing test is sometimes slow on a busy computer and passes when run alone). The physics numbers were checked in a second engine (Bullet).
> - **Not done before delivery:** running it in Unity. v2 ran in your Unity; the versions since weren't run in Unity before delivery. The tests can't see pixels or hear sound, so the lighting, the visor shader, the effects and the volumes of the sounds are starting points to tune by eye and ear. `START_HERE.txt` in the download has a play-test checklist.
>
> If the Console shows an error on first import, local Claude Code with MCP for Unity (step 4) can read it and fix it quickly.

---

## Quick start (about 30 minutes)

### 1. Install the tools (Windows)
1. **Unity Hub**, then **Unity 6.3 LTS**. Unity 6.7 LTS was still in beta in December 2026, so stay on 6.3. Avoid non-LTS "Update" releases (6.4–6.6) for a first project.
   Add these modules:
   - **Android Build Support**, with OpenJDK and the Android SDK & NDK
   - **iOS Build Support** (it installs on Windows; the final iOS build happens on a Mac or in the cloud)
   - a code editor (Visual Studio Community is offered in the installer)
2. **Git for Windows** from https://git-scm.com. Unity needs it to install packages from git URLs, and you need it for GitHub. It includes Git LFS.

### 2. Create the project and add the kit
1. Unity Hub → **New project** → **Universal 3D** template (this is URP). Name it, e.g. `RageRoom`.
2. Close Unity. Copy **everything in this kit** into the project folder, next to `Assets`, `Packages` and `ProjectSettings`:
   `Assets/_Project`, `Assets/Models`, `Assets/Plugins`, `Docs`, `Tools`, `.github`, `README.md`, `CHANGELOG.md`, `CLAUDE.md`, `.gitignore`, `.gitattributes`.
   Don't miss the three whose names start with a dot: `.github`, `.gitignore` and `.gitattributes`.
3. Reopen the project and wait for the import to finish (the spinner in the bottom-right corner). The first time takes several minutes, while about 100 models and their textures come in.

**Upgrading from 3.2:** it is a clean replace. Close Unity, delete `Assets/_Project` and `Assets/Models`, copy the kit in as above, and reopen. Settings players chose in 3.2 go back to their defaults once. See `CHANGELOG.md`.

### 3. Build the room and smash
1. When the import is done, Unity asks: **Build the test room now?** Click **Build it** and wait a few minutes: it builds about 100 item prefabs the first time. It:
   - sets up the project, as **Tools → Rage Room → 1. Setup Project** does: the layers and collider pre-baking; 14 material presets with their sounds, effects and flash colours; the hit-feel profile; and what the look needs in your URP settings (HDR, Opaque Texture for the visor, reflection-probe box projection, per-pixel lights);
   - makes every item breakable from its data files and places it where `NeonRoom.layout.json` says;
   - builds the room, lets the stacks settle, bakes the floor's reflections and opens the scene.

   A dialog says what it added. Clicked **Not now**, or want a fresh room later? **Tools → Rage Room → 2. Create Test Room Scene** does the same any time. Menu 1 on its own only fills in what's missing, and its dialog lists anything it changed.
2. Press **Play** and click in the Game view. You start by the wall rack, facing into the room.

| Action | Desktop | Touch |
|---|---|---|
| Walk | WASD / arrow keys | drag on the left half (it works like a stick centred where your thumb lands) |
| Look | mouse | drag with the right thumb |
| Wind up → swing (or throw, or spray) | hold → release left mouse button | hold → release the pink button (drag while holding to keep aiming) |
| Aim | the dot in the middle of the screen; the swing reaches for whatever is under it (up to 2 m) | same |
| Choose a weapon | 1–9 and 0, the mouse wheel, **Tab** for the menu, or look at the wall rack and press E | the weapons button, or tap a tool on the rack |
| Pick something up | look at it and press **E** (up to 8 kg); hold the button and let go to throw it, or press E again to put it down | tap it; the drop button puts it down |
| Open a dishwasher door | press E at it, or hit it hard | tap it |
| First or third person | **V**, or *Settings > Controls > View* | the VIEW button |
| Release the mouse | Esc (click to capture it again) | — |
| Show or hide the readout (fps, debris, voices, the last hit) | F1 | — |

**Weapons on the number keys:** 1 baseball bat · 2 iron rod · 3 katana · 4 chef's knife · 5 stones · 6 balls · 7 sledgehammer · 8 axe · 9 frying pan · 0 bowling ball. The rest (crowbar, mace, war hammer, cross-pein hammer, pipe wrench, saber, machete and the fire extinguisher) are on the wheel, the rack and the Tab menu.

**Try these.** Each one is the physics at work, not a scripted effect:
- Throw a stone at a wine glass, then at a dinner plate. Pick each up with **E** and drop it from a metre onto the concrete and onto a rubber mat: how hard each one breaks follows its material and what it lands on.
- Take the katana (3) to the watermelon on the fruit table: it cuts clean through, and each half weighs what it should. Try the bat on another: it cracks or splits it instead of cutting.
- Open the kitchen's dishwasher with **E**: plates, glasses and mugs stand on the racks. Hit the door hard and it swings open on its own.
- Hit the printer in the office: it throws sheets of paper that flutter down. Break a monitor's glass (a hard hit): the screen hisses, flickers and goes dark.
- Crack the water cooler's bottle: it leaks, faster with every crack, and the puddle makes the floor slippery.
- Knock the bottom coupe of the champagne tower at the party table with a bat swing, or throw the bowling ball (0) at it.
- Take the fire extinguisher: hold the button to spray, then throw it. The powder pushes paper and light things, and dusts your visor if you spray a wall up close.
- Smash something right in front of you and watch your visor: shards, chips and juice stick to it for a moment.
- Swing at a chair: a tap shoves it, a full swing snaps parts off. Bring the sledgehammer (7) down on a table and the top splits along the grain.
- Press **Tab** to see all 18 weapons. The bars show each one's mass, reach and swing speed, and the Credits button lists every model and sound.

To test the touch controls inside the Editor, switch the Game view to **Simulator** (the dropdown at the top-left of the Game view).

### 4. Connect Claude Code to Unity (on your PC)
A cloud session can't drive the Unity on your PC, so the hands-on Unity work happens in a Claude Code session that runs on your computer:
1. **Run Claude Code locally** (it needs a paid Claude plan; the free plan doesn't include Claude Code). Either:
   - open the **Claude desktop app** and start a Code session in your Unity project folder, or
   - install the command-line version in PowerShell with `irm https://claude.ai/install.ps1 | iex`, then run `claude` in the project folder. `winget install Anthropic.ClaudeCode` also works, but it doesn't update itself; run `winget upgrade Anthropic.ClaudeCode` now and then.

   Running `claude remote-control` in the project folder also makes that local session available in the Claude app on your phone.
2. **Install MCP for Unity** (free and open source, MIT): https://github.com/CoplayDev/unity-mcp
   - It needs Python 3.10+ through `uv`. In PowerShell: `winget install --id=astral-sh.uv -e`
   - In Unity: Window → Package Manager → **+** → *Add package from git URL* → `https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#main`
   - Then **Window → MCP for Unity → Configure All Detected Clients**.
   - Check from your terminal with `claude mcp list`. If a step has changed, follow the project's README.
3. Ask local Claude Code: *"Read the Unity Console and list any errors."* If it can, you're connected. `CLAUDE.md` in this kit tells it how the project is organised and how to check its own changes.

   Alternative: Unity's own MCP server, part of Unity AI. Check its current terms before relying on it. The in-Editor AI Assistant is a paid add-on and is **not** needed here.

### 5. Put it on GitHub (private)
1. On github.com, create a **new private repository** (no README), e.g. `rage-room`.
   Keeping it under your existing account is simplest, and your Claude GitHub access keeps working. If you want a separate identity (a studio name), create a **free GitHub Organization** instead of a second personal account, and install the Claude GitHub App on it.
2. In the project folder (Git Bash or PowerShell):
   ```
   git init
   git lfs install
   git add .gitattributes .gitignore
   git commit -m "Git LFS and Unity ignore rules"
   git add .
   git commit -m "Unity project + Rage Room starter kit"
   git branch -M main
   git remote add origin https://github.com/<you>/rage-room.git
   git push -u origin main
   ```
   Commit `.gitattributes` **first**, so models, textures and audio go to LFS from the start. GitHub Desktop works too, if you prefer buttons.
3. From then on, every push that changes scripts runs the behaviour tests on GitHub (the **Actions** tab), so a change that breaks the physics is caught before you open Unity. Delete `.github/workflows/verify.yml` if you don't want this.

---

## Tune the feel
Everything about how a hit feels is in **`Assets/_Project/ScriptableObjects/Feel/Feel.asset`**. Select it, press Play, and change numbers while you smash: changes apply immediately (but, like any asset, they're kept after you stop Play mode, so note the old values first).
- **Freeze too long or too short?** *Max Hit Stop* (0.11 s) is the freeze for the heaviest blow. *Hit Stop Threshold* stops taps from freezing at all.
- **Too much or too little shake?** *Trauma Per Hit*, *Kick Degrees* and *Fov Punch*.
- **Slow motion too often?** *Slow Mo Cooldown*, *Slow Mo Min Mass*, or untick *Slow Motion*.
- Each material preset (`Assets/_Project/ScriptableObjects/Materials`) has its own *Impact Flash Color*.

For players, `FeelSettings` holds comfort switches: shake and flash strength, vibration, hit-stop, slow motion, the comic sounds (the frying pan's boing) and the visor effects. They're saved on the device. In 4.0 they have no screen yet: the Settings screen comes in Part 3. Until then, hook them up to toggles of your own (for example `FeelSettings.VisorEffectsEnabled = toggle.isOn;`). `FeelSettings.SettingsVersion` is 4: settings saved by 3.2 go back to the defaults once.

## Tune the look
- **The room's materials, colour grade and lighting setup** are assets in `Assets/_Project/Generated/Room`. Edit them freely: rebuilding the room only creates what's missing. Delete one to get the kit's version back.
  - The colour grade is `RageRoom_PostProcessing`: bloom, tonemapping, split toning, vignette and grain.
  - Neon brightness is each `Room_Neon_*` material's emission.
- **The lights** are in the scene under *Environment → Lights* (one per neon colour, plus the caged work light). Their brightness and positions are starting points: tune them by eye. Keep their ranges short. A floor, wall or ceiling tile reached by more than 4 lights loses one on phones. The offline test L02 tells you if a change does that.
- **Soft bounce light:** Window → Rendering → Lighting → **Generate Lighting** (a few minutes). Run it again after you move lights.
- **More ideas** (decals for cracks, glass that's cheap on a phone, texture sizes) are in the visual-quality section of `Docs/ROADMAP.md`.

## Make it look and sound real
- **Content is data.** Each item is an FBX pair and two JSON files (`<id>.model.json` says what it is, `<id>.break.json` how it breaks). The room reads `NeonRoom.layout.json` and places them. To add or change one, see `Docs/BREAKABLE_MODELS.md` and `Tools/ContentGen/blender/README.md`. For a single model you made yourself, select its whole and fractured FBX in Unity's Project window and run **Tools → Rage Room → 3. Build Breakable From Selection**: it guesses the material and mass from the name, so check the guess in the Inspector. Per-material Blender settings are in `Docs/DESTRUCTION_SYSTEM.md`.
- **Sounds:** the kit's 78 recorded sounds are in `Assets/_Project/Audio/Recorded`. Replace a take with your own under the same file name and everything that uses it picks it up. The recordings are measured, never listened to: adjust volumes by ear. `Docs/AUDIO.md` explains the names, the layers and the licences (the Credits page carries the line CC BY 4.0 requires).
- **Effects:** the kit's particle effects are prefabs in `Assets/_Project/Generated/FX`. Edit them, or assign your own to a material preset's *Break Effect*, *Hit Effect*, *Small Debris Effect* or *Cut Effect*. The kit switches looping off on its pooled copies, so a looping effect can't pile up.

## Check a change without opening Unity
Install the .NET SDK once (`winget install Microsoft.DotNet.SDK.10`), then in the project folder:
```
dotnet run --project Tools/Verification/Tests
```
The whole suite takes about 3 to 4 minutes, including the first build (add part of a test's name to run just some), and print what they measured (for example *"sledgehammer blows: 67, 56 Ns -> broke on blow 2"*). `Tools/Verification/README.md` explains what they cover and what they can't. In particular, the stand-in has no PhysX, so always look at a change in Play mode too.

## What's where
```
Assets/_Project/Scripts/
  Core/         bootstrap, layers, debug readout, graphics levels (LevelBudgets), credits data
  RealPhysics/  real materials, the pair table, mass properties, rolling, drag, wet patches, world settings
  Destruction/  BreakableMaterialProfile, Breakable, BreakGraph + BondSolver (the glue), the blade slicer and cap
                triangulator, DebrisManager, Assembly + AssemblyPart (jointed furniture), SoundSet
  Items/        behaviours: DishwasherDoor, Printer, LeakingBottle + Puddle, ScreenGlow
  Weapons/      the arsenal and its weapon definitions, MeleeWeapon, SwingController, blades, throwing, the pouch,
                the extinguisher, held view
  Player/       PlayerController (desktop + touch), Grabber (pick up and throw), the drop button
  UI/           the weapon menu, its cards and the Credits page
  Audio/        ImpactAudio (voices, distance), LayeredSound, SoundChoice, RollingSounds
  FX/           FxPool, the safety Visor
  Feel/         ImpactFeel, FeelProfile, TimeControl, CameraImpulse, ImpactFlash, Haptics, FeelSettings
  Wood/         logs you can chop: chips, cracks, splitting in two
  Editor/       1. Setup Project, 2. Test Room Builder (the room from its layout file; NeonRoom and RoomLook for the
                look), 3. Breakable Builder, ItemBuilder (item data to prefab), ItemBehaviours, WeaponBuilder,
                EditorSettle, FirstRun, default presets, AudioContent and FxContent
Assets/_Project/Data/      the room's layout (Rooms) and the credits
Assets/_Project/Art/       the kit's textures (room surfaces, visor drops, particles)
Assets/_Project/Audio/     the recorded sounds and the synthesized fall-backs
Assets/_Project/Generated/ made by the tools: effects (FX), the room's look (Room), fractured pieces
Assets/Plugins/iOS/        iPhone vibration (Taptic Engine)
Assets/Models/            the 108 items: PolyHaven (70, CC0) and Modelled (38), each with its two JSON files
Tools/ContentGen/          the Blender, download and audio scripts that make the content
Tools/PhysicsCheck/        the second physics engine (Bullet) cross-check
Tools/Verification/        offline tests and API audit (never move this into Assets)
.github/workflows/         runs the tests on GitHub after each push
Docs/ROADMAP.md            the four-part plan, milestones, iOS from Windows, budgets, risks
Docs/DESTRUCTION_SYSTEM.md how the physics and the glue work, tuning, performance
Docs/PHYSICS_CHECKS.md     the Bullet cross-check's report
Docs/AUDIO.md             the sounds, replacing them, licences
Docs/BREAKABLE_MODELS.md   the items: what one is, how to add one
Docs/specs, Docs/plans     the 4.0 design and its plan
CLAUDE.md                  project notes for Claude Code
CHANGELOG.md               what changed in each version
```

## Troubleshooting
- **"InputSystem could not be found."** Window → Package Manager → install **Input System**. Then Edit → Project Settings → Player → *Active Input Handling* → **Input System Package (New)** or **Both**.
- **Git URL packages fail to install.** Install Git for Windows, then restart Unity Hub and Unity.
- **The player trips over debris, or shards jump apart when they spawn.** Run **Tools → Rage Room → 1. Setup Project** (it adds the `Player`, `Debris` and `DebrisFresh` layers).
- **Nothing breaks.** The Breakable needs a *Profile* and (for Shatter mode) a *Fractured Prefab*; the Console warns if one is missing.
- **The swing hits the wrong thing.** Aim with the dot. The swing goes for the nearest thing under it within 2 m, and chops overhead when you look down steeply (more than 30°). Both are adjustable on the *Swing Controller* (`maxReach`, `chopBelowAngle`, `aimAssistRadius`).
- **Hundreds of Console errors about duplicate `UnityEngine` types.** Something from `Tools/Verification` was copied into `Assets/`. Delete that copy; the tools only work from `Tools/`.
- **`dotnet` isn't recognised.** Install the .NET SDK (`winget install Microsoft.DotNet.SDK.10`) and open a new terminal.
- **The first smash hitches in the Editor.** That's expected: the Editor cooks colliders on demand, while device builds pre-bake them.
- **The room is pink or magenta.** The project isn't using URP, or a shader didn't compile. Create the project from the **Universal 3D** template, then run menus 1 and 2 again.
- **The room looks flat: no glow, no colour grade.** Run **1. Setup Project** (it turns on HDR), and check that the Main Camera's *Post Processing* box is ticked. In the Scene view, post-processing only shows when the *Effects* toggle on its toolbar is on.
- **"Rage Room: room textures are missing".** `Assets/_Project/Art/Room` wasn't copied. Copy it, then run **2. Create Test Room Scene** again. (Or regenerate the textures: `pip install numpy pillow`, then `python Tools/ContentGen/make_textures.py`.)
- **Unity didn't ask to build the room.** It asks once per kit version in each project, after the import. Run **Tools → Rage Room → 2. Create Test Room Scene** instead.
- **The room's dialog lists items as not found.** Each item belongs in its own folder under `Assets/Models/PolyHaven` or `Assets/Models/Modelled` (for example `Assets/Models/Modelled/dinner_plate/dinner_plate.fbx`), with its two JSON files and its `textures` folder next to it. Copy the kit's `Assets/Models` folder again, then run menu 2.
- **An item is plain grey or white.** It finds its textures in the `textures` folder next to it. If you moved an item, move that too, then right-click the model and choose **Reimport**.
- **The room takes a long time to build, or the first Play stutters.** The first build makes about 100 item prefabs and settles the stacks. Later builds reuse them. If Unity looks stuck, look at the progress bar at the bottom of the window before stopping it.
- **Visor drops look like flat sprites, or the view doesn't bend.** The VisorDrop shader needs URP's **Opaque Texture**: run **1. Setup Project** (it turns that on) and check Edit → Project Settings → Graphics → the URP asset. Graphics level Low uses plain sprites on purpose. Turn the visor off with `FeelSettings.VisorEffectsEnabled = false`.
- **The dishwasher door swings the wrong way, or the water cooler's puddle floats.** The door's hinge and the puddle's height are checked only in Unity; tell Claude Code what you see.
- **Something in the room is missing or floating after I edited `NeonRoom.layout.json`.** The file is checked when read: the Console names the entry. Keep each thing inside its zone, and name what it stands on.
- **The floor doesn't reflect anything.** Its reflections are baked when the room is built. Run **2. Create Test Room Scene** again, or select *Reflections (wet floor, glass, steel)* under *Environment* and press **Bake** in its Inspector.
- **Hits freeze the game for a moment.** That's the hit-stop, on purpose. Shorten it in the Feel profile (*Max Hit Stop*), or turn it off with `FeelSettings.HitStopEnabled = false`.
- **No vibration.** On iPhone, check Settings → Sounds & Haptics → System Haptics. Android phones don't vibrate yet (see `CHANGELOG.md`, Known limits). In the Editor, only a gamepad rumbles.
