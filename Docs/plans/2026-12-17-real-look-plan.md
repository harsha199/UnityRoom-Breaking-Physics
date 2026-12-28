# Rage Room 4.2.1 "Fixes" + 4.3 "Real Look": implementation plan

> Executed inline (superpowers:executing-plans), no pauses. Owner asked to keep token use down: short ledger lines,
> one checkpoint per milestone (not per task), self-review at the end instead of a dispatched reviewer (ledgered).

**Goal:** fix what the owner saw in 4.2 (menus over HUD, unreadable weapon menu, dark room), give a one-click way to
send real frames, then make Room 1 look real on an iPhone 12: baked light, photo-textured surfaces, detailed props,
an interactive water pool, with tests that keep it that way.

**Spec:** `Docs/specs/2026-12-17-real-look-design.md` ("§" below).

**Conventions:** as `Docs/plans/2026-12-16-part3a-menus-plan.md` (paths, test style, stand-in rules, Blender and
download rules), except: `W=$S/sdd/2026-12-17-real-look-plan`; test group IDs `AG` (4.2.1), `AH` (lighting and
look), `AI` (props and quality gates), `AJ` (water); snapshots `p43-<m>.tgz`.

## Plan rulings
1. **Old projects get the new look values.** `RoomLook.Lighting()` and `PostProcessing()` return an existing asset
   unchanged today, so an installed project would never see new values. Both assets get a stored look version; an
   older version is rewritten in place. Cost if wrong: an owner's own hand edits to those two assets are replaced.
2. **Weapon menu tabs = the four existing groups** (SMASH 9, CUT 5, THROW 3, SPRAY 1), a 4 x 3 grid of 290 x 200
   cards, not the spec's "6 per tab" (SMASH has 9). Cost: none.
3. **Water surface uses URP Lit, not a custom shader.** A custom HLSL shader cannot be compiled or audited here.
   The wave grid moves a 64 x 64 mesh on the CPU and writes a 128 x 128 normal map each frame. Cost: no true
   refraction; the tiles under the water wobble only through the normal map.
4. **No dispatched final reviewer** (owner's token limit). A structured self-review against the spec, ledgered as such.

## Review Focus
1. A menu opened while the tutorial banner, bill and touch controls show; closing in any order restores exactly what
   was visible. (AG01)
2. A project already built with 4.2 assets: new lighting/post values must apply on rebuild. (AG06, AH02)
3. Bake fails or is cancelled (no GPU, editor closed): the room still plays, lit live, with a warning, no error. (AH03)
4. Many bodies in the pool (debris shower): wave grid and buoyancy stay under budget; extras sink. (AJ05)
5. Brightness at both ends of the slider and with Auto stepping levels: never a black or white screen. (AG05)

---

## Milestone 1: 4.2.1 "Fixes"

### Task 1.1: Menus own the screen
- Create `UI/MenuState.cs` (static: `Push(object)`, `Pop(object)`, `bool AnyOpen`, `event Action Changed`; idempotent
  per owner; cleared by `Room.Build` in the harness and on scene load) and `UI/HideUnderMenus.cs` (on a HUD canvas:
  `Canvas.enabled = !MenuState.AnyOpen` on `Changed` and in `OnEnable`).
- `WeaponMenu.Open/End`, `PauseMenu.Open/Resume`, `CreditsPanel`, `SettingsScreen` push/pop. `PauseMenu.AnyOpen`
  stays (reads its own flag).
- Builders add `HideUnderMenus` to: Tutorial canvas, Damage Bill canvas, the phone weapons/pause buttons' canvas, touch
  controls. `DebugHud` skips drawing while `MenuState.AnyOpen`.
- Tests AG01 (open weapon menu → tutorial, bill, buttons hidden; close → back; pause over it then close both in either
  order → back), AG02 (debug readout hidden under a menu).

### Task 1.2: Tabbed weapon menu
- `WeaponPicker`: `tabs` (4 `UiClick`), `ShowGroup(int)`; cards of other groups inactive; focus registers only the shown
  cards plus tabs; opens on the group of the weapon in hand. Q/E and pad shoulders change tab.
- `WeaponMenuBuilder`: tab row under the title; grid 4 columns x 3 rows, cards 290 x 200 (picture 290 x 120, name 30 px,
  three labelled bars "POWER 8" etc. 18 px); detail pane right (340 wide). Title only once; hint line "Click a weapon to
  take it. Tab or Esc to close." at 24 px.
- `WeaponCard`: bar labels with values (0-10).
- Update AC08 (layout) and any card-count tests for the tabbed layout, comment why. Tests AG03 (four tabs, each shows
  exactly its group; opening shows the held weapon's tab), AG04 (keys Q/E move tabs; layout fits the box at 16:9,
  19.5:9, 4:3 with 44 pt targets).

### Task 1.3: Brightness and calmer post
- `GameSettings.Brightness` (-1..1, default 0, key `Graphics.Brightness`), settings row "Brightness" (slider, Graphics
  page), `GraphicsApplier` sets `ColorAdjustments.postExposure = LookExposure + Brightness` on the scene Volume's
  runtime profile instance (never the asset).
- `RoomLook.PostProcessing()` look version 2 (Ruling 1): exposure 0.9, bloom threshold 1.2 intensity 0.6 scatter 0.5,
  contrast 8, saturation 6, vignette 0.18, grain 0.08, chromatic aberration off. Ambient flat raised to (0.16, 0.15, 0.2).
- `NeonRoom.WorkLight`: no haze shaft quad.
- Tests AG05 (brightness -1/0/+1 changes exposure by exactly that, clamped; saved and reloaded), AG06 (a version-1
  profile asset is rewritten to version 2 values on rebuild), AG07 (no "Light in the haze" object in the room).

### Task 1.4: Photo Tour and F12
- `Data/Rooms/neon_room_tour.json`: 8 named views (position, euler) in Room 1 (§5.1 list).
- `Editor/PhotoTour.cs`: menu `Tools/Rage Room/Photo Tour`: opens the room scene if needed, makes a camera with the
  room's Volume and URP data, renders each view to a 1920 x 1080 RenderTexture (`Camera.Render`), writes
  `PhotoTour/<yyyy-MM-dd_HHmm>/NN_name.png` beside Assets, reveals the folder.
- `Core/PhotoKey.cs` on the player: F12 → `ScreenCapture.CaptureScreenshot` into the same `PhotoTour/` folder.
- Tests AG08 (tour writes 8 PNGs of 1920 x 1080 with the listed names), AG09 (F12 writes one PNG, no allocation per
  frame when not pressed).

### Task 1.5: Ship 4.2.1
- `KitVersion = "4.2.1"`, FirstRun dialog line, CHANGELOG/README/START_HERE (what changed, how to send a Photo Tour).
- Checkpoint (full suite), audits, snapshot `p43-m1`, package `RageRoom_v4.2.1_Fixes.zip` (files changed since 4.2),
  update `INSTALL_ALL.bat` to six zips, zip proof (4.0+4.1+4.2+4.2.1, full suite). Deliver.

## Milestone 2: Lighting (4.3)

### Task 2.1: Lights that light the room
- Neon tubes: emissive meshes (`BakedEmissive`, intensity in HDR so they bounce); per area at most one Mixed point/spot
  light (Shadowmask), intensity and range sized for the area (range 5-6 m). Warm fill practicals (bedside lamp, TV glow,
  kitchen strip) as Baked lights. Work light stays Mixed spot.
- Light probes: 1 m grid at 0.3, 1.2, 2.2 m over walkable floor.
- Tests AH01 (every area has exactly one Mixed light, no area over 4 Mixed lights visible, tubes are GI emitters,
  probe grid covers the floor at three heights).

### Task 2.2: Bake on build
- `RoomLook.Lighting()` version 2: Shadowmask mixed mode, 40 texels/m, max 2048, AO on, compression High.
  Static flags set per §5.2 (small items 0.5 scale in lightmap).
- `Editor/RoomBake.cs`: after the room is built, `Lightmapping.BakeAsync()`; on `bakeCompleted` bake the reflection probe
  and save the scene; progress bar; on failure/cancel a warning "lighting not baked yet: Tools > Rage Room > Bake
  Lighting" and the room still plays. Menu item `Tools/Rage Room/Bake Lighting`.
- Tests AH02 (version-1 lighting asset rewritten), AH03 (build starts a bake; reflection probe bake only after
  completion; a failed bake logs a warning, not an error).

### Task 2.3: Post for real look
- SSAO renderer feature on High/Ultra (if the URP type is not public, ledger a ruling and skip), MSAA 4x High, FXAA Low.
- Test AH04.

## Milestone 3: Surfaces
### Task 3.1: Poly Haven room materials
- Fetch 2K sets (diff, nor_gl, rough, ao; arm where offered) for: floor concrete, wall painted plaster or plywood,
  steel wall, rubber mat, ceiling, pool tiles; pack mask map (R metal, G ao, A smoothness) with Pillow; normal maps
  marked Normal; credits.json. `NeonRoom` uses them; wet patches via a second smoothness mask on the floor.
- Tests AH05 (every room surface material has colour + normal + mask; texel density >= 512 px/m), AH06 (credits list
  every Poly Haven texture).

## Milestone 4: See it (look-dev twin)
### Task 4.1: Room dump
- Harness command `-- --dump-room <file>`: after `Room.Build`, writes every visible renderer (asset path of the mesh's
  FBX or primitive kind, world matrix, material colour and texture paths, smoothness, metallic, emission) and every
  light to JSON. Test AH07 (dump lists the table, plate and every light).
### Task 4.2: Blender twin renders
- `Blender/twin_render.py`: loads the dump, imports FBX/primitives, Principled BSDF from the textures, lights by type,
  renders the 8 tour views (Cycles, 64 samples, denoise, 960 x 540) to `$S/content_qa/twin/`. I review them; issues
  found become fixes in the milestone that owns them (ledgered).

## Milestone 5: Props
### Task 5.1: Quality gates (tests first; they fail on today's room)
- AI01 no primitive mesh visible except listed effect cards; AI02 every prop material has colour + normal; AI03
  hand-sized props >= 2,000 tris and >= 1024 px/m; AI04 no item over 30,000 tris; AI05 Room 1 estimated texture +
  lightmap memory (ASTC 6x6, mips) under 350 MB, printed.
### Task 5.2: Poly Haven swaps
- For each untextured or low-detail item with a good scan (bottles, fruit, crates, boxes, chairs, tables, cabinets,
  pots, kettle, TV), fetch at 1K (2K for the table), run `weaponize.py`/`fracture2.py`, manifests, prices, credits;
  the layout points at the new model. QA render each.
### Task 5.3: Remodel batch A (table-top): plates (dinner, side), bowl, mug, wine glass, tumbler, pint glass, coupe
### Task 5.4: Remodel batch B: watermelon, keyboard, mouse, monitor, light bulb
### Task 5.5: Remodel batch C: kitchen counter, dishwasher + door, water cooler + bottle, plinth, window frame + pane
- Each remodel in `Blender/model_items.py` to the §5.2 bar (bevels, real size, PBR textures made with Pillow/Blender
  bake, inside material for broken faces), then fracture, QA render, AI01-AI05 green for it.

## Milestone 6: Water
### Task 6.1: Wave grid (pure C#)
- `Water/WaveGrid.cs`: N x N height field, damped wave equation at fixed 1/60 s, `Disturb(Vector2 local, float radius,
  float impulse)`, `Height(x,z)`, `Normal(x,z)`, open edges reflect. Tests AJ01 (a disturbance spreads as a ring at the
  set wave speed), AJ02 (energy decays, never grows; flat stays flat), AJ03 (128 x 128 step under 0.3 ms, 0 bytes).
### Task 6.2: Buoyancy
- `Water/Buoyancy.cs` (pure maths: submerged fraction from sample points, force, drag) + `Water/WaterBody.cs`
  (component: trigger volume, tracks bodies, applies forces in FixedUpdate, cap 30, extras sink). Tests AJ04 (wood
  floats at its density ratio, glass sinks, a bottle bobs and settles), AJ05 (60 bodies: 30 float, rest sink, under
  0.5 ms with the grid).
### Task 6.3: The pool in the room
- Basin 3 x 2 x 0.2 m at the room centre (layout moves central props), tiled, steel rim; `WaterSurface` mesh 64 x 64
  + normal map from the grid; player in water: walk speed x0.6, splash per step, wet footprints decals for 4 s.
  Splash particles + recorded splash sounds scaled by impact; anything breaking above the pool drops into it.
- Tests AJ06 (walking in slows you and ripples), AJ07 (a thrown stone splashes, sinks; a wooden item floats), AJ08
  (pool inside walkable area, central props moved, nothing overlaps).

## Milestone 7: Ship 4.3
- Docs, version 4.3, FirstRun ("a few minutes to bake the light"), Photo Tour instructions, twin renders in the
  download as the reference. Full suite, audits, snapshot, package, zip proof, self-review (Ruling 4), deliver.
