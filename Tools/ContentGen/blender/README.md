# Rage Room content pipeline (Blender)

These scripts turn a model into what the kit loads for a breakable, a weapon or a prop. They run headless in
Blender 4.0 or later. You don't need them to play the game: the finished files are already in `Assets/Models`.
They're here so the content can be rebuilt or extended.

| Script | What it does |
|---|---|
| `breaklib.py` | Scene helpers, cells, the exact boolean and FBX export, carried over from 3.2 |
| `fracture2.py` | Two-level Voronoi fracture: 5–10 big chunks, each cut into 4–8 pieces; wood cells run 3× longer along the grain |
| `bonds.py` | Finds the glued faces between pieces: contact area, centroid, normal, and whether the bond is within a chunk or between two |
| `units.py` | Converts Blender axes to Unity axes: `(x, y, z) → (-x, z, -y)` |
| `manifest.py` | Writes and validates `<item>.break.json` and `<item>.model.json` |
| `qa_model.py` | `check(item_dir)` lists every problem with an exported item; `contact_sheet(...)` renders whole, exploded and cut views |

## Run the tests

```bash
blender -b --factory-startup --python Tools/ContentGen/blender/tests/run_tests.py
```

Run this from the kit's root. It prints `10 passed, 0 failed`. Add `-- T3` to run only the tests whose names contain `T3`.

Test T5 also rewrites `Tools/Verification/Tests/Fixtures/pipeline_cube8.break.json`. The C# suite's N27 reads that
file, which checks that both sides agree on the JSON.

## Using it from a build script

```python
import fracture2, bonds, manifest, breaklib as bl

res = fracture2.fracture(proxy, "Glass", (40, 72), seed=1)       # [(piece, chunk id)]
res = fracture2.name_pieces(res, "wine_bottle_a")                 # <item>_piece_000 ... in JSON order
graph = bonds.find_bonds([p for p, _ in res], **fracture2.bond_inputs(res))
manifest.write_break_json(out + "/wine_bottle_a.break.json", "wine_bottle_a", "Glass", size,
                          manifest.piece_records(res), graph)
bl.export_fbx([p for p, _ in res], out + "/wine_bottle_a_Fractured.fbx")
```

## Rules the files follow

- **Axes:**
  - JSON is in Unity axes, in metres, relative to the item's pivot (its bottom centre).
  - Piece `i` in the JSON is the mesh `<item>_piece_<i:000>` in `<item>_Fractured.fbx`.
- **Materials:** the item's `material` in `break.json` is a `RealMaterial` name (see
  `Assets/_Project/Scripts/RealPhysics/RealMaterial.cs`). The lists in `manifest.py` must match that enum.
- **Gaps:**
  - Each cell stops 0.1 mm short of its neighbour's, so pieces sit 0.2 mm apart and their convex colliders never overlap.
  - A bond's area is the glued face's area.
- **Numbers:** floats are written in plain decimal (`0.0000123`, never `1.23e-05`), so any JSON reader accepts them.
- **QA limits** (`qa_model.py`):
  - triangles: 5k for small items and weapons, 12k for items 0.6 m or longer;
  - shells: at most 255 polygons each, 1–6 convex parts;
  - pieces must be closed and the graph a single connected piece;
  - piece volumes must add up to the whole within 2%;
  - size must be within 2%;
  - piece centroids in the FBX must match the JSON within 2 mm.

## Modelled items (`model_items.py`, `shapes.py`, `qa_render.py`)

Some items have no good free scan, so they are modelled here at real size: tableware, the dishwasher, the office kit,
the aquarium set, food, a few weapons and the room's fixtures (36 in all, listed in `model_items.ITEMS`).

```
blender -b --factory-startup --python model_items.py -- <item|all> --out <dir> [--dl <Poly Haven download>]
blender -b --factory-startup --python qa_render.py -- <dir> --out <dir>/qa_grid.png [--cols 3]
```

- **Output:** each item gets `<dir>/<item>/`, holding:
  - `<item>.blend`, with the closed mesh `<item>` and its convex shells `<item>_Shell` / `<item>_Shell_<n>`;
  - `<item>.meta.json`: kind, preset, RealMaterial, kg, piece range, size, interior material, parts, clumps;
  - `textures/`;
  - after `qa_render.py`, also `<item>.qa.png` (the item whole, beside a red-capped cut through its middle).
- **Axes:**
  - Blender axes: Z up, the front faces −Y (Unity +Z), the pivot is the bottom centre.
  - Weapons stand upright, grip down; a blade's edge faces −Y.
- **Parts** that break away as their own chunk (a door, a screen, table legs, keyboard keys, aquarium gravel):
  - each is a separate closed island 0.2 mm from its neighbours;
  - each sits in vertex group `part_<name>`; keys are also in `key_<nnn>`.
- **Parts that move** (`moves`, `wheel`, `whole` on a part, `machine` on the item): see "Parts that roll, glide or turn" in
  `Docs/BREAKABLE_MODELS.md`. `manifest.py` checks them; `tests/test_build_all.py -- b39` tests them.
- **Shading:**
  - faces are smooth;
  - edges where faces meet at more than 35° are marked sharp, so the FBX carries split normals: round things render round and creases stay crisp.
- **Textures:**
  - Poly Haven CC0 maps come from the folder `fetch_polyhaven.py` downloaded (`--dl`);
  - without one, flat colours are used.
  - Patterns no scan provides (watermelon rind, pumpkin skin, bowling-ball swirl, circuit board, gravel) are generated as PNGs.
- **Tests:**
  - `tests/test_model_items.py` (every item: closed, sized, shaded, shells, budget, weight from geometry);
  - `tests/test_qa_render.py`.
