# Rage Room 4.2.1 "Fixes" and 4.3 "Real Look": design

Status: draft for the owner's approval. Date 2026-12-17.

## 1. Intent

The owner played 4.2 in Unity for the first time and said it looks fake: "Minecraft looks better", items are low
quality, the room is too dark, the weapon menu is cluttered and hard to read, and there are visible cubes.

The goal is that Room 1 reads as a real place on an iPhone: when you walk up to the table you see a glazed plate,
a glass bottle with a label, a watermelon with a waxy rind, wood grain on the table, scuffed concrete under your feet,
and neon light spilling across all of it and reflecting off glossy surfaces. The John Wick *style* (dark club,
saturated neon, wet reflective surfaces) stays, but every surface must be readable, not crushed to black.

**Quality target: iPhone** (owner's choice). PC gets the same assets; it does not get a separate higher tier.

## 2. Why it looks fake today (findings, in order of impact)

1. **No bounce light, ever.** The kit sets up baked lighting but never runs the bake. Unless the owner opens
   Window > Rendering > Lighting > Generate Lighting (only mentioned in README), the room has only eight small point
   lights (intensity about 2, range 3 m) and a flat ambient of 0.09. Most of the screen is black. The reflection probe
   is baked before any lightmap exists, so reflections show an unlit room too.
2. **Room surfaces are generated noise.** Walls, floor, steel and shelves use 1K textures the kit draws from value
   noise. They read as noise, not as concrete, plywood or steel.
3. **Props.** Of 53 items modelled by the kit's Blender scripts, 24 have no texture at all (flat colour: plates,
   glasses, mug, bowls, knife, pan, keyboard, mouse, bulb, window pane, dishwasher, plinth, ...) and 31 are under 1,000
   triangles. The 78 Poly Haven scans are fine.
4. **Post-processing hides detail.** Bloom 1.4 with wide scatter, film grain 0.25, vignette 0.32 and chromatic
   aberration all blur and darken the image. The haze shaft under the work light is a hard-edged quad.
5. **UI (4.2).** The weapon menu draws over the HUD (tutorial banner, WEAPONS button, Skip, damage bill), the two
   "WEAPONS" titles collide, cards are small with unlabelled bars.
6. **Process.** Every look decision so far was made without seeing a frame. Any plan that keeps doing that fails again.

## 3. Goals, non-goals, anti-goals

Goals
- Room 1 looks like a photographed real room at arm's length on an iPhone 12 or newer, at 60 fps on High.
- Every object the player can walk up to has real surface detail (colour, bumps, roughness), no flat colour.
- Lighting is baked automatically when the room is built; nobody has to find a menu.
- I can see what I build before the owner does (Blender look-dev twin), and the owner can send me real Unity frames
  with one click (Photo Tour).
- Quality is enforced by tests so later rooms cannot regress.

Non-goals
- No new gameplay. Challenges / slingshot / scoring stay in their own later release.
- No HDRP, no paid assets, no ray tracing.
- PC does not get a separate higher-quality tier in this release.

Anti-goals (failure even if it "works")
- A brighter room that looks washed out or loses the neon mood.
- Detail that costs the frame rate on an iPhone 12 (below 60 fps on High) or runs it out of memory.
- Anything that needs the owner to do manual Unity steps beyond "click Yes to rebuild".

## 4. Approaches considered

- A. Swap models and textures only. Cheap, but lighting is the biggest cause; it would still look fake. Rejected.
- **B. Lighting first, then surfaces, props, post, with a see-it loop and quality tests. Chosen by the owner.**
- C. HDRP or paid asset packs. HDRP does not run on iPhone; paid packs break the free budget. Rejected.

## 5. Design

### 5.1 Release 4.2.1 "Fixes" (small, ships first)
- **Menus own the screen.** While the weapon menu, pause menu or settings is open, the HUD (WEAPONS button, Skip,
  tutorial banner, damage bill, debug readout) is hidden; it returns on close. One title per screen.
- **Weapon menu redesign.** Four groups as tabs (Blunt, Blades, Thrown, Tools) instead of one wall of 18. Each tab shows
  at most 6 cards in a 3 x 2 grid, cards about 300 x 220 reference px with the weapon picture large, the name at 34 px,
  and the three bars labelled POWER / SPEED / REACH with a number. The detail pane stays on the right. Fits the
  1600 x 900 design box; tested at 16:9, 19.5:9 and 4:3.
- **Brightness.** Settings > Graphics > Brightness slider (exposure -1 to +1 stop, default 0), saved like other settings.
  Default exposure raised so the unbaked room is readable even before 4.3.
- **Remove the haze shaft quad.** **Calmer post:** bloom 0.6 scatter 0.5, grain 0.08, vignette 0.18, no chromatic
  aberration.
- **Photo Tour.** Menu item Tools > Rage Room > Photo Tour: renders 8 fixed views of Room 1 (entrance, table close-up,
  weapon rack, kitchen, glass shelf, floor close-up, neon wall, menu open) at 1920 x 1080 to
  `PhotoTour/<date>/NN_name.png` in the project folder, and opens that folder. In play mode F12 saves the Game view
  the same way. The owner zips the folder and sends it to me.

### 5.2 Release 4.3 "Real Look"

**Lighting (first, biggest).**
- The room build ends by baking lighting automatically (Lightmapping.BakeAsync), then bakes the reflection probe
  after the lightmaps so reflections show the lit room. A progress bar says so; the FirstRun dialog says it takes a
  few minutes.
- Lights in physical terms: the neon tubes become emissive meshes that contribute to the bake (light from the whole
  tube, not a point), plus a small number of Mixed lights in Shadowmask mode (at most 4 visible at once) so moving
  things, swings and debris still catch the neon live. Ceiling work light and a few dim warm practicals (lamp, TV
  glow) fill the dark corners.
- Lightmaps: 40 texels/m on walls/floor/ceiling and furniture, 20 on small static items, max 2048 atlas, at most two
  atlases for Room 1, directional off, ASTC compressed. Light probes on a 1 m grid at three heights where the player
  and debris go, so moving objects match the baked room.
- Exposure target: the darkest area the player looks at reads as a dark grey with visible texture, not black.
  Neutral tonemapping (ACES kept, contrast lowered), saturation from the lights, not from the grade.

**Room surfaces.**
- Replace the generated noise textures with Poly Haven 2K CC0 material sets (colour, normal, roughness, ambient
  occlusion): concrete floor, painted plywood walls, brushed steel, rubber mat, ceiling. Floor roughness low in
  patches (wet look) so it reflects neon through the box-projected reflection probe. Packed into one mask map per
  material (metal / AO / smoothness) to save memory.

**Props.**
- Swap with Poly Haven scans where a good match exists (522 models checked): fruit, wine bottles, crates, cardboard
  boxes, chairs, tables, cabinets, TV, kettle, pots. Each swap goes through the existing pipeline: weaponize /
  fracture in Blender to whole + broken FBX, break manifest, prices.
- Remodel in Blender, to a written quality bar, what Poly Haven lacks: ceramic dinner and side plate, bowl, mug,
  wine glass, tumbler, pint glass, coupe, watermelon, keyboard, mouse, monitor, kitchen counter, dishwasher, water
  cooler, plinth, window. Bar: real-world dimensions, bevelled edges (no hard CG corners), at least 2,000 triangles
  for hand-sized items, every surface PBR-textured (glaze, printed labels, keycap legends, rind stripes and wax
  speckle), and a separate inside material for the broken faces (ceramic body, melon flesh, glass edge).
- Texture budget per item on iPhone: 1K for hand-sized props, 2K only for room surfaces and the table. ASTC 6x6.

**Water: a shallow pool in the middle of the room (owner's request, my pick of form).**
- About 3 x 2 m, 20 cm deep, set into the floor at the room's centre; central props move to keep walking space clear.
  Tiled basin (Poly Haven tiles), a steel rim, the player can walk through it (slower, splashing).
- Ripples: a height-field wave grid (128 x 128 over the pool, fixed 60 Hz step) driven by footsteps, swings that
  enter the water, thrown items, debris and shards. The surface mesh reads it for shape and normals, so neon
  reflections (box-projected probe) and the tiles beneath (refraction by normal offset) wobble with it.
- Floating: any rigidbody that enters gets buoyancy from its submerged fraction (sampled points per collider), water
  drag and angular drag; light items float and bob on the waves, heavy items and glass sink and settle.
- Splashes: particle splash and droplets scaled by impact speed and mass, a ring of foam, recorded splash/plop sounds
  scaled the same way, wet footprints on the floor for a few seconds after leaving the pool.
- Budget: the wave grid and buoyancy under 0.5 ms per frame on an iPhone 12 with 30 floating bodies; bodies beyond
  that sink immediately. No flowing or spilling water (too costly on a phone).

**Post.** Bloom only on true emissive (threshold 1.2), SSAO on High and up, no grain or chromatic aberration by
default, 4x MSAA on High (FXAA on Low).

### 5.3 Seeing before shipping
- **Look-dev twin (Blender).** The test harness already builds Room 1 in .NET; a new dump writes every renderer
  (mesh source, transform, material textures) and light to `roomdump.json`. A Blender script assembles the same room
  and renders the 8 Photo Tour views with Eevee/Cycles. I review these renders before packaging; they ship in the
  download as the "this is what it should look like" reference. Limit: Blender's light is not Unity's light, so
  the twin judges assets, texture detail, layout and colour, not the exact bake.
- **Photo Tour (Unity)** from 4.2.1 is the ground truth from the owner's machine.

### 5.4 Quality gates (tests; they protect future rooms)
- No primitive cube / quad mesh is visible in a built room except listed effect cards.
- Every visible material has a colour map and a normal map; props within reach also have a roughness source.
- Texel density: room surfaces >= 512 px/m, props in reach >= 1024 px/m measured on their UVs.
- Triangle floor per size class (hand-sized >= 2,000) and ceiling (no item > 30,000).
- iPhone budget: estimated texture + lightmap memory for Room 1 under 350 MB with ASTC; the test prints the total.
- The room build bakes: the built scene has LightingSettings with the resolutions above and the probe bake follows
  the lightmap bake.

## 6. Constraints
- Unity 6.3 LTS, URP 17.3, iOS first. Free / CC0 content only (Poly Haven); credits.json updated.
- All existing rules: kit not a git repo, harness out of Assets, no player text says "rage", no model identifiers,
  C# 9, no coroutines, 4.0/4.1/4.2 files never deleted or renamed, every release installs by copying over the last.
- Downloads are untrusted: own directory, `python3 -I`.

## 7. Scaling risks (flagged)
- **Memory per room.** 2K PBR sets cost about 7 MB each on iPhone (3 maps, ASTC 6x6, mips). Room 1 must stay under
  its budget; future rooms load one at a time (scene per room), never all together.
- **Bake time.** Grows with lightmap texels; per-room scenes keep each bake to minutes, not hours.
- **Draw calls from broken pieces.** New props keep one or two shared materials so the SRP Batcher holds.
- **Asset pipeline throughput.** Each new prop needs modelling, fracture, manifest and price; the quality tests make
  that repeatable instead of hand-checked.

## 8. Left to the builder (my calls, owner may override)
- Exact Poly Haven picks per prop, and which items are remodelled vs swapped.
- Minimum device iPhone 12 (A14) for 60 fps on High; older phones get Low/Medium via Auto.
- Weapon menu tab names and grouping.
- Photo Tour camera positions.

## 9. Risks the owner should know
- The bake runs on the owner's PC and takes minutes; I cannot run Unity here, so the first real bake is the owner's.
- The twin narrows but does not close the gap; Photo Tour frames from the owner are still needed once per release.
- Remodelling ~17 items to the bar is the largest single piece of work; it is done in order of what the player sees
  first (table, plates, glasses, watermelon, counter).
