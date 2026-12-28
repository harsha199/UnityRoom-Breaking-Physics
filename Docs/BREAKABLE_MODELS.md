# The items: 108 things to smash, and how to add one

The kit holds **108 items** in `Assets/Models`: **70 free Poly Haven models** (CC0) in `PolyHaven/` and **38 modelled for the kit** in `Modelled/` (tableware, the dishwasher and its door, the office kit, food, a few weapons, the room's fixtures). Everything the game needs to know about an item is **data beside its model**, so adding one means adding files, not code.

Unity can't cut a mesh into believable shards while the game runs, so most pieces are cut ahead of time in Blender. The kit decides at the moment of a hit which of them come away (`Docs/DESTRUCTION_SYSTEM.md` §0), and blades cut the closed mesh live.

## What an item is

Each folder, e.g. `Assets/Models/Modelled/dinner_plate/`, holds:

| File | What it is |
|---|---|
| `dinner_plate.fbx` | the whole item (a closed mesh, real size, pivot at the bottom centre, Y up, scale 1) |
| `dinner_plate_Fractured.fbx` | its pieces: `<item>_piece_<nn>` meshes (items that don't shatter, such as weapons and fixtures, have none) |
| `dinner_plate.model.json` | **what it is**: id and display name, the licence and source, kind (`breakable`, `fixture`, `weapon`, ...), material preset and `RealMaterial`, mass (`massKg` and the believable `massRange`), bounds, body class, rolling and drag numbers, which meshes are collision shells, the interior texture, whether it is anchored, the phone texture size limit |
| `dinner_plate.break.json` | **how it breaks**: the pieces (centroid, volume, chunk, anchor) and the bonds between them (the glued face's area, centroid and normal) |
| `textures/` | its texture maps |

`ItemBuilder` turns these into prefabs: the real material, the mass, centre of mass and inertia from the mesh (clamped to the item's range), convex collision shells, the break graph, textures capped for phones, and read/write access on the mesh only if a blade can cut it. Items with behaviours (a screen's glow, the printer's paper, the water bottle's leak, the dishwasher door) get them in `ItemBehaviours`. The prefabs go in `Assets/_Project/Prefabs/Breakables`, `Fixtures` or `Weapons`, built once and then used as they are: edit one by hand and the kit keeps your edit.

## Where they appear

**2. Create Test Room Scene** reads `Assets/_Project/Data/Rooms/NeonRoom.layout.json` and places things in the zones: kitchen, dining, bedroom, party table, office, gallery, living and the rack area. Each entry names an item, a spot, a yaw, and what it stands on (`on:<other item>`), or `fixed` for things that hang or are clamped (a mirror, a lamp, the dishwasher's door) and stay put until they break. To move or add something, edit the file and run menu 2 again. `Docs/ROADMAP.md` has the plan for more rooms.

**3. Build Breakable From Selection** builds one item on its own: select its `.fbx` and menu 3 finds the manifest beside it and builds from that. For a model you made yourself with no manifest, select the whole and fractured FBX together and menu 3 guesses the material and mass from the name, as in 3.2. Check the guess in the Inspector.

## Add an item

1. **Get a model.** For a free one, add its Poly Haven id to `Tools/ContentGen/fetch/assets_part1.json` and run `fetch_polyhaven.py` (it downloads, checks every file's checksum and records the credit). For one you model yourself, add it to `Tools/ContentGen/blender/model_items.py` (`ITEMS`): a function that builds the closed mesh at real size, plus its entry with material, mass, piece range and zone.
2. **Describe it.** In `build_all.py`'s catalogue (`catalogue.py`), give the item its material, mass range and piece count.
3. **Build it.** From the kit's root:
   ```
   blender -b --factory-startup --python Tools/ContentGen/blender/build_all.py -- --dl <downloads> --out Assets/Models --qa <qa folder> --workers 2 --only my_item --rebuild
   ```
   - **Always give `--qa` the folder you used for the full run.** A new, empty one makes the final step overwrite `credits.json` and the QA report with only the items just rebuilt.
   - The pipeline allows at most 6 convex shells per item.
4. **QA.** `qa_model.check` lists every problem: meshes closed, size within 2%, triangles within budget (5k for small items, 12k for 0.6 m or longer), shells within 255 polygons, piece volumes summing to the whole within 2%, a connected glue graph.
5. **Place it.** Add an entry to `NeonRoom.layout.json` (keep it inside its zone and clear of its neighbours: W01 and W03 check that), then run menu 2.
6. **Check it.** `dotnet run --project Tools/Verification/Tests` (W01 to W15 check the room; X01 builds every calibration item).

`Tools/ContentGen/blender/README.md` has the details of the scripts, the axes, the JSON rules and the Blender tests.

## Parts that roll, glide or turn

All of this is data. In a modelled item's `parts` (`model_items.py`, `Tools/ContentGen/wooden/build_objects.py`):

| Part field | What it does | In the files |
|---|---|---|
| `whole: True` | the part never breaks: metal comes off, falls and rings | one piece |
| `moves: {"rollRadius": 0.036}` | the loose piece rolls, with the friction of its material | `rollRadius` in `break.json` |
| `moves: {"dragCd", "dragArea", "sheetNormal", "sheetChord"}` | the loose piece glides like a sheet; the normal points out of its face, the chord is its shorter side as a direction and a length | the same names in `break.json` |
| `wheel: {"centre", "axis", "teeth", "driven_by", "same_shaft"}` | it turns in the whole item; `driven_by` names the wheel before it, or None for the driving shaft | `machine.wheels` in `model.json`, and its own mesh in the FBX |

The item's `machine` gives `jolt_spin` (degrees a second for each m/s a knock moves it), `slowing` (degrees a second lost every second) and `road_wheel` (the radius of road wheels on the driving shaft, or 0). `wheeled_speed` in its catalogue entry is how fast it rolls when you walk into it.

- Gears that mesh are not glued to each other, so each comes off by itself. Wheels on one shaft are.
- Only 24 pieces at High (12 at Low) can roll or glide at once. When more come loose, the rest fall like any piece.
- Material slots called `Brass_...` and `Steel_...` get their shine from `MetalContent.ForPart`.
- A piece that a blade cuts no longer rolls or glides.

## Limits and costs

- **Budgets** (W15): at most 200 breakables in the room; whole room under 600,000 triangles (it is 335,532 for the 108 items, shells excluded); repeated things share one mesh and one material; texture memory on an iPhone under 300 MB (about 250 MB now; items under 0.5 m are capped at 1024 px, the rest at 2048).
- **Duplicated textures.** Each item folder holds its own copy of a shared texture (the oak, the photo concrete), which costs memory and disk. If it becomes a problem, share them through one folder.
- **Pieces:** the builder warns above about 120 pieces in one item. Aim for 20 to 80.
- **Roughness and metal maps** are not set up: URP's FBX import doesn't read them, so every surface starts with medium shine. Set *Smoothness* and *Metallic* on the materials by hand where it matters.
- **Dropped:** the teapot and the classic laptop did not pass QA and are not in the kit.

## Licence

`Docs/OBJECTS.md` lists the Wooden Room's things.

Poly Haven models are CC0 (public domain): free for any use, commercial included, no credit required. The modelled items are the kit's own. `Assets/_Project/Data/credits.json` lists every one, and the weapon menu's **Credits** page prints the list with the sound licence line.
