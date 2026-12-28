# PhysicsCheck: the game's physics, cross-checked in Bullet

Unity's physics engine (PhysX) can't run outside Unity. To check that the kit's real-world numbers behave like the
real world, the same numbers are run through a second engine, Bullet, in the cases from spec §6.13: drops, throws,
bounces, rolls, a bat swing, and the champagne towers. Tests X01–X13 (`Tools/Verification`) read the results.

You don't need any of this to play the game. It's for anyone changing materials, masses or models.

## The data flow

1. `export_meshes.py` (Blender) writes the real meshes of the items in `calibration.json` to `data/meshes/` as OBJ
   files in Unity axes:
   ```
   blender -b --factory-startup --python export_meshes.py -- --models ../../Assets/Models --out data/meshes
   ```
2. Test X01 builds each item from those meshes with the kit's own `ItemBuilder`, exactly as the game does, and writes
   `data/materials.json` (every `MaterialTable` value and pair) and `data/items.json` (each item's mass, centre of
   mass, inertia and collider). Without the variable it only checks the files are current:
   ```
   RAGEROOM_WRITE_EXPORTS=1 dotnet run --project ../Verification/Tests -- X01
   ```
3. `run_checks.py` runs every case in Bullet and writes `out/results.json`, plus the settled tower poses to
   `Assets/_Project/Data/Rooms/ChampagneTower_{3,4,5}.json`:
   ```
   python3.11 -m venv venv && venv/bin/pip install -r requirements.txt
   venv/bin/python -I run_checks.py --engine bullet --out out
   ```
   `--only case,case` re-runs some cases and keeps the others' last results.
4. `dotnet run --project ../Verification/Tests -- X` checks the results. Each check records what the kit made of its
   case, and the tuned glue values, in `out/kit.json`.
5. `report.py` writes `Docs/PHYSICS_CHECKS.md` from `out/results.json` and `out/kit.json`, with a fingerprint of both:
   ```
   venv/bin/python -I report.py --results out/results.json --out ../../Docs/PHYSICS_CHECKS.md
   ```
   Then run the tests once more: X23 checks the report lists every case, nothing fails, and it's up to date.

## How the cases are set up

- **Axes.** Unity is left-handed and Y-up; Bullet is right-handed and Z-up. A Unity point (x, y, z) is Bullet's
  (x, z, y), and a rotation (x, y, z, w) becomes (−x, −z, −y, w). `cases.py` converts both ways.
- **Bodies.** Each item is its game collider (convex hulls, or a sphere for balls), with the game's mass, centre of
  mass and inertia. Bullet's AABB of a compound of hulls is unreliable, so heights are taken from the hull vertices.
- **Materials.** Bullet multiplies the two bodies' friction and restitution. The floor gets 1 for both, so an item
  on it gets the game's pair value exactly; a thrown thing gets the pair value divided by its target's own value.
  Rolling resistance is C_rr × roll radius (Bullet's rolling friction is a length).
- **Impacts.** A case's `peakImpulse` is the most impulse (N·s) one contact carried in its first 20 ms, so resting
  weight doesn't count. `contactPointLocal` is where, in the hit item's own frame (Unity axes).
- **The pane** is fixed, like a window in its frame. **The bat** in the vase swing is a capsule with the bat's effective
  mass at its sweet spot (I about the grip ÷ r²), held level at 17 m/s.
- **The towers** are k × k coupes on tier k, rim to rim. They settle for 2 s, then must stand 60 s with no coupe moving
  more than 1 cm. Bodies at rest sleep, as in PhysX. Then a bat barrel (100 kg, held at 17 m/s) is driven into the
  bottom-corner coupe and on along the diagonal; a coupe has fallen if it dropped 2 cm or tipped 30°.

## Files

| File | What it is |
|---|---|
| `calibration.json` | the items and the case ids, shared by all the steps |
| `export_meshes.py` | Blender: real meshes to OBJ |
| `cases.py` | the world, the bodies and every case but the towers |
| `tower.py` | the champagne towers |
| `run_checks.py` | runs the cases, writes `out/results.json` and the tower room files |
| `report.py` | writes `Docs/PHYSICS_CHECKS.md` from the results |
| `out/kit.json` | written by the kit's tests: each check's verdict and the tuned glue values |
