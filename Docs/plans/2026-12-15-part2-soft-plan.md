# Rage Room 4.1 "Soft" (Part 2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn 4.0 "Real" into 4.1 "Soft" and ship it as a copy-over package. 4.1 adds to Room 1 (the Neon Room):
- a cloth solver, so curtains, sheets, towels and a duvet billow under a bat and tear under a blade;
- a clothesline, ropes holding bottles, bulbs and a lantern, a chandelier on a chain and a 30 kg punching bag that pours sand when slit;
- a bed with mattress, duvet and pillows, a nightstand, a sofa and an ottoman that dent, slit and spill stuffing;
- a piñata over the party table that opens after several bat swings, or at once to a blade, and pours candy;
- the three weapon-menu faults the owner found in 4.0 (Credits over the grid, grey cards, the hint under the buttons).

**Architecture:**
- **The cloth is plain C# that takes plain data**, tested in the offline harness like Part 1's glue solver: `ClothSim` (XPBD particles and links, pins, pressure, collisions, tearing, sleep) knows nothing about Unity objects.
- **One `ClothWorld` per scene** runs every cloth at a fixed 50 Hz with 2–4 substeps. Each frame it collects the colliders (room planes, furniture stand-ins, striking weapons, thrown objects), steps the awake cloths, applies the cloth's push-back to thrown bodies, and hands out the particle budget.
- **Heavy hanging things are PhysX bodies.** The punching bag, the chandelier, the piñata and the rope-hung bottles, bulbs and lantern hang from a `ConfigurableJoint` whose linear limit is the rope or chain length, so their swing is real rigid-body physics. The XPBD rope or chain beside it is what you see and what a blade cuts; cutting it frees the joint.
- **Cloth meshes are built at runtime** from a few numbers (size, resolution, fabric). Their resolution follows the graphics level, so Blender exports only the rigid parts (rods, rings, posts, pegs, mattress, bag, piñata, candy, bulb, window frame).
- **Soft furniture is rigid** (PhysX) with a `SoftSurface` that dents, springs back, takes slits and emits stuffing. The bed and sofa frames are ordinary glued breakables from Part 1.
- **Nothing in Milestones 1–5 is tied to Room 1.** Every soft thing is a component on a prefab, so the later rooms in Part 3's `WorldCatalog` ("worlds are data") reuse them; only Task 6.1's layout is Room 1's.

**Tech Stack:** the same as Part 1:
- Unity 6.3 LTS (6000.3.30f1), URP 17.3.0, kit C# at 9.0, uGUI with legacy `Text`, PhysX with the TGS solver.
- Offline: the .NET SDK and the kit's fake-Unity harness (`Tools/Verification`), the Roslyn API audit, Blender 4.x, Python 3.13 run with `-I`, Python 3.11 with pybullet for the cross-checks.
- No Burst or Jobs package is added: the plain C# path must meet the budget (§6.4 "a plain C# fallback must also meet the budget"). The solver's data layout (flat arrays per cloth) is chosen so a later Burst job per cloth is a drop-in.

**Spec:** `Docs/specs/2026-12-13-realism-upgrade-design.md`. Part 2's scope is §6.20 item 2. Read §4, §6.1 (soft goods, punching bag, fixtures, piñata), §6.4, §6.5 (papier-mâché, cloth, soft furniture, ropes rows), §6.9 item 7, §6.10 (bedroom, living, middle, party table), §6.12, §6.13, §6.14 and §6.21 before starting. "§6.x" means a section of the spec. Part 1's plan (`Docs/plans/2026-12-13-part1-real-plan.md`) is the source of every 4.0 interface named here.

## Global Constraints

Every constraint in Part 1's Global Constraints still holds: Unity and URP versions, C# 9, one MonoBehaviour per file, namespaces `RageRoom` and `RageRoom.EditorTools`, SI units, no `Instantiate`/`Destroy` in gameplay hot paths, no per-frame allocations, only `TimeControl` writes time, at most 4 lights per tile, the harness stays out of `Assets/`, no `?.`/`??` on a `UnityEngine.Object`, licences and credits, no player-visible "rage", nothing from the John Wick films beyond the mood, PhysX only (Rapier isn't used anywhere), untrusted downloads, no model identifiers in shipped files. In addition:

- **Cloth timing (§6.4):** "fixed 50 Hz with 2–4 substeps". Substeps per level: Low 2, Medium 3, High 3, Ultra 4.
- **Cloth cost (§6.12):** "cloth solver ≤ 2.5 ms a frame" at High on the target.
- **Budgets (§6.12):**

| | Low | Medium | High | Ultra |
|---|---|---|---|---|
| Cloth particles (all cloth) | 1,500 | 3,000 | 5,000 | 8,000 |
| Particles (stuffing, dust, juice, powder) | 300 | 600 | 1,000 | 2,000 |
| Candy in the piñata | 20 | 40 | 60 | 100 |

- **Tearing (§6.4):** a blade's swept edge cuts every link it crosses; "a link stretched past 1.8× its rest length also tears"; "a blunt hit or a thrown object never cuts links".
- **Real values (§6.13):** papier-mâché ~400 kg/m³, bounce 0.2, "piñata 0.8 kg, plus 1.5 kg of candy"; punching bag 30 kg, sand 1,600 kg/m³, bounce 0.05; "a piñata takes 4–8 full bat swings to open; a blade slit opens it at once". Air drag on pillows, cloth pieces and stuffing.
- **New `RealMaterial` values are appended at the end** of the enum, so every serialized 4.0 value keeps its number.
- **Delivery (§4 and the owner):** one zip, split if over ~400 MB, no `.meta` files. 4.1 is "copy it over Part 1; no deleting": the zip holds only files that are new or changed since 4.0, and **no 4.0 file is deleted or renamed** in 4.1 (an obsolete file stays, as a harmless stub if it must).
- **Owner-facing text** (START_HERE, dialogs) stays short and plain.

## Review Focus

1. **Violent input into cloth:** a 24 m/s stone, the bowling ball, or a sledgehammer pinning a curtain against the wall, and tiny steps during slow motion (time at 10%). The cloth stays finite and in the room, particle speed is clamped, nothing tunnels through the floor, and no exception is thrown. Pinned by Y10 (Task 1.2).
2. **Slashing the same cloth hundreds of times.** Each cut duplicates vertices, so the mesh must not grow without bound: splits draw from a fixed headroom, tiny scraps become thread effects and leave the solver, and nothing allocates after warm-up. Pinned by Y19 (Task 1.4).
3. **Opening the weapon menu (time at 10%) or slow motion while cloth swings, sand pours and stuffing drifts.** All three slow with the world and resume exactly; nothing jumps when time returns. Pinned by Z05 (Task 2.1).
4. **Low graphics level on an old phone.** Every soft item still gets a usable resolution inside 1,500 cloth particles, whatever order the items register in; the room builds with every item. Pinned by Z04 (Task 2.1).
5. **Partial content:** a missing fabric texture, a deleted `Assets/Models/Soft` folder or an interrupted Poly Haven download. Menu 2 still builds the room, lists what's missing once, and soft items fall back to a plain fabric colour. Pinned by W19 (Task 6.1).

---

## Conventions for every task

- **Paths:**
  - `K=/tmp/claude-0/s/958879151111/scratchpad/RageRoomStarterKit`, the kit;
  - `S=/tmp/claude-0/s/958879151111/scratchpad`;
  - `W=$S/sdd/2026-12-15-part2-soft-plan`, this plan's ledger (`progress.md`) and logs;
  - `Scripts/` means `$K/Assets/_Project/Scripts/`; `Tests/` means `$K/Tools/Verification/Tests/`; `Blender/` means `$K/Tools/ContentGen/blender/`.
- **Running tests:** one group: `cd $K && dotnet run --project Tools/Verification/Tests -- <ID or prefix>` (one case-insensitive token, no underscores). The full suite (296 tests at 4.0, about 4 minutes) runs in the background with its log in `$W`.
- **Checkpoint** (replaces a commit; the kit isn't a git repository): `cd $S && W=$W bash plan_tools/checkpoint.sh <task> "<note>"`. It runs the full suite and ledgers the task only on `<n> passed, 0 failed`. At each milestone's end, also run `bash $S/plan_tools/audit.sh urp` and `nourp` and snapshot: `tar -czf $S/checkpoints/p2-<milestone>.tgz -C $K --exclude='*/bin' --exclude='*/obj' --exclude=Assets/Models .`
- **Test style:** `Tests/Framework.cs`: `[Test] static void <ID>_<Behaviour>()`, `T.Check`, `T.Near`, `T.Note`, `Room.Build()` / `Room.Play()`. New groups: `Tests_Y_Cloth.cs` (solver), `Tests_Z_Soft.cs` (soft items in the scene), `Tests_U_Pinata.cs` (piñata and candy). New tests in existing groups take the next numbers (P22, Q17, S21, V13, W16, X24, H20, K09). If an ID is already taken, use the next free one and ledger it.
- **Stand-in engine:** add any missing Unity member to `Tools/Verification/Engine` or `EditorLib` as Unity's documentation describes it; the audit checks it at the milestone's end. The stand-in's fake null, deferred `AddForce` and empty inactive bounds (added in 4.0's final fix pass) stay on.
- **Python and Blender:** `python3 -I`; `blender -b --factory-startup --python <script> -- <args>`; `build_all.py --only <ids> --qa $S/content_qa`.
- **Changing a 4.0 test:** a one-line comment in the test giving the reason. No 4.0 test is deleted.

## File map

| Area | Create | Modify |
|---|---|---|
| Menu fixes | — | `UI/CreditsPanel`, `UI/WeaponCard`, `Editor/WeaponMenuBuilder`, `Editor/WeaponBuilder`, `Blender/weaponize.py` |
| Cloth core (pure C#) | `Scripts/Soft/` `ClothSim`, `ClothLink`, `ClothSettings`, `ClothColliders`, `ClothShapes`, `ClothCut`, `ClothPieces`, `ClothMeshWriter`, `ClothTearEvent` | — |
| Cloth in the scene | `Scripts/Soft/` `ClothWorld`, `SoftCloth`, `SoftCollider`, `ClothAttachment`, `ClothThreads` | `Core/LevelBudgets`, `Core/DebugHud`, `Weapons/MeleeWeapon`, `Weapons/ThrowablePool`, `Weapons/Extinguisher` |
| Hanging things | `Scripts/Soft/` `HangingRope`, `SandFlow`, `SandBag` | — |
| Stuffing and soft furniture | `Scripts/Soft/` `StuffingSim`, `StuffingPool`, `DentField`, `SlitSet`, `SoftSurface` | `FX/VisorItemKind`, `FX/VisorHits`, `FX/Visor` |
| Piñata and candy | `Scripts/Soft/` `Pinata`, `CandyPool` | `RealPhysics/RealMaterial`, `RealPhysics/MaterialTable`, `Editor/DefaultContent` |
| Sound | `Audio/SoftSounds` | `Tools/ContentGen/make_sfx.py`, `Tools/ContentGen/audio/*`, `Editor/AudioContent` |
| Content | `Blender/soft_items.py`, `Blender/tests/test_soft_items.py`, `Tools/ContentGen/fetch/fabrics.py`, `Editor/SoftBuilder`, `Editor/FabricContent` | `Blender/catalogue.py`, `Blender/build_all.py`, `Blender/manifest.py`, `Editor/ModelManifest`, `Editor/ItemBuilder`, `Editor/RageRoomSetup` |
| Room 1 | — | `Data/Rooms/NeonRoom.layout.json`, `Editor/RoomLayout`, `Editor/NeonRoom`, `Editor/TestRoomBuilder.Layout` |
| Calibration | — | `Tools/PhysicsCheck/cases.py`, `Tools/PhysicsCheck/calibration.json`, `Tests/Tests_X_Calibration.cs` |
| Ship | — | `README.md`, `CHANGELOG.md`, `Tools/Verification/README.md`, `Core/Credits` data, `Editor/RageRoomSetup.KitVersion`, `$S/release_draft/START_HERE.txt` |

---

## Milestone 0: Setup and the 4.0 menu faults

### Task 0.1: Workspace, and the three weapon-menu faults

The owner played 4.0 and found: the Credits page draws on top of the weapon grid; the weapon cards look like grey boxes; the hint line sits under the buttons; the stat bars look the same on every card. Cause of the grey cards, found while planning: the 18 thumbnails exist and are loaded, but `weaponize.thumbnail` reuses the QA renderer, which paints an opaque grey background and shows the weapon front-on, so a knife or rod is a thin sliver in a grey square.

**Files:**
- Modify: `$S/plan_tools/checkpoint.sh` (take `W` from the environment, defaulting to Part 1's), `UI/CreditsPanel.cs`, `UI/WeaponCard.cs`, `Editor/WeaponMenuBuilder.cs`, `Editor/WeaponBuilder.cs`, `Blender/weaponize.py`, the 18 `*_thumb.png` files (re-rendered).
- Test: `Tests/Tests_Q_Weapons.cs`, `Blender/tests/test_thumbnails.py`.

**Interfaces:**
- Produces:
  - `CreditsPanel.hideWhileOpen` (`GameObject[]`): `Show()` deactivates each, `Hide()` reactivates each. `WeaponMenuBuilder` puts the grid and the menu's own buttons in it.
  - `internal static void WeaponStats.Normalise(IList<WeaponDef> defs)` in `Editor/WeaponBuilder.cs`: rescales `power01`, `speed01` and `reach01` min–max across the arsenal into 0.15–1.
  - `weaponize.thumbnail(objs, path, size=256, samples=24)` renders with a transparent background, a three-quarter view, long weapons laid on the square's diagonal, and the weapon filling 80–90% of the square.
  - `WeaponBuilder` sets the thumbnail importer's `alphaIsTransparency = true` and `mipmapEnabled = false` before loading it.

- [ ] **Step 1: Set up.** `mkdir -p $W` and start `$W/progress.md` with `# SDD ledger — plan: $K/Docs/plans/2026-12-15-part2-soft-plan.md`. Edit `checkpoint.sh` to `W=${W:-$S/sdd/2026-12-13-part1-real-plan}`. Snapshot `p2-baseline.tgz`. Run the full suite. Expected: `296 passed, 0 failed`.
- [ ] **Step 2: Write the failing tests.**
  - **Q17:** after `credits.Show()`, the grid and the menu's buttons are inactive; after `Hide()`, they're active again, and the menu's own close (Tab) also restores them.
  - **Q18:** in the built menu at the 1920×1080 reference size, the Hint's rectangle overlaps no button's rectangle and no card.
  - **Q19:** after `WeaponStats.Normalise` on the 18 weapons, each stat has a minimum ≤ 0.2, a maximum of 1, and at least 6 distinct values to 0.05; the bar fill colours are opaque (alpha ≥ 0.9).
  - **Q20:** `WeaponBuilder` marks each thumbnail importer `alphaIsTransparency` and loads a non-null `def.thumbnail` for all 18 weapons.
  - **test_thumbnails.py:** each re-rendered PNG has transparent corners (alpha 0 in a 16 px square at each corner) and a subject whose bounding box spans ≥ 70% of the square on its longer side.
- [ ] **Step 3:** Run `-- Q1` and `Q2`, and `python3 -I -m pytest Blender/tests/test_thumbnails.py`. Expected: Q17–Q20 and the thumbnail test fail.
- [ ] **Step 4: Implement.** Re-render the 18 thumbnails with `build_all.py --only <the 18 weapon ids> --qa $S/content_qa --thumbnails-only` (add the flag: it skips everything except the thumbnail). Move the Hint into the title row. The card draws the thumbnail over a dark radial gradient image, so the transparent background reads as a lit card.
- [ ] **Step 5:** Run the same tests. Expected: pass. Look at `$S/content_qa/thumbnails.jpg` (a contact sheet of the 18): every weapon is recognisable.
- [ ] **Step 6:** Checkpoint `0.1`.

---

## Milestone 1: The cloth solver (pure C#)

All of Milestone 1 lives in `Scripts/Soft/` and touches no Unity object beyond `Vector3`, `Quaternion`, `Matrix4x4` and `Mathf`. Every array is sized once at build time; nothing allocates during a step.

### Task 1.1: Particles, links, pins, forces and the XPBD step

**Files:**
- Create: `Scripts/Soft/ClothSim.cs`, `ClothLink.cs`, `ClothSettings.cs`, `ClothShapes.cs`.
- Test: `Tests/Tests_Y_Cloth.cs`.

**Interfaces:**
- Produces:
  - `public enum LinkKind { Stretch, Shear, Bend, Peg }`.
  - `public struct ClothLink { public int a, b, mid; public float rest, compliance; public LinkKind kind; public bool cuttable, alive; }`. `mid` is the particle a bend link skips over (−1 otherwise).
  - `public sealed class ClothSettings`, with these defaults: `gravity (0,-9.81,0)`, `substeps 3`, `damping 0.02` (fraction of velocity lost per second), `thickness 0.01` m, `friction 0.4`, `airDensity 1.2` kg/m³, `dragCoefficient 1.0`, `liftCoefficient 0.4`, `maxSpeed 30` m/s, `tearStretch 1.8`, `sleepSpeed 0.01` m/s, `sleepTime 1` s, `stretchCompliance 1e-7`, `shearCompliance 1e-6`, `bendCompliance 1e-4` (m/N).
  - `public sealed class ClothSim`:
    - constructor `ClothSim(int particleCapacity, int linkCapacity, int triangleCapacity, ClothSettings settings)`;
    - flat arrays `Vector3[] Position, Previous, Velocity; Vector2[] Uv; float[] InvMass; ClothLink[] Links; int[] Triangles` (3 per triangle) with counts `ParticleCount, LinkCount, TriangleCount`;
    - `int AddParticle(Vector3 position, float mass, Vector2 uv)`, `int AddLink(int a, int b, LinkKind kind, int mid = -1, bool cuttable = true)` (rest length from current positions, compliance from settings by kind), `void AddTriangle(int a, int b, int c)`;
    - `void Pin(int i, Vector3 target)`, `void SetPinTarget(int i, Vector3 target)`, `void Unpin(int i)`, `bool IsPinned(int i)`; a pinned particle has inverse mass 0 and moves to its target at the start of each substep;
    - `void Step(float dt, ClothColliders colliders)`: `settings.substeps` substeps of: forces (gravity, air drag and lift per triangle, damping) → predict → solve links (XPBD, λ reset each substep) → collisions → velocity update → speed clamp. `colliders` may be null.
  - `public static class ClothShapes`:
    - `ClothGridInfo Grid(ClothSim sim, Vector3 origin, Vector3 right, Vector3 down, float width, float height, int cols, int rows, float kgPerSquareMetre)`: particles on a cols×rows lattice, stretch links on lattice edges, shear links on both diagonals, bend links two apart (with `mid`), two triangles per cell, UVs 0–1;
    - `public struct ClothGridInfo { public int first, cols, rows; public int Index(int col, int row); }`;
    - `int Rope(ClothSim sim, Vector3 from, Vector3 to, int segments, float kgPerMetre, float slack, bool cuttable)`: returns the first particle; rest length per segment is `|to − from| × (1 + slack) / segments`.
- Air drag per triangle (§6.13): F = ½ ρ C_d A (v_rel·n)² along −n·sign, split evenly over its three particles; lift is C_l times the same magnitude along the in-plane component of −v_rel. `v_rel` is the triangle's mean velocity minus the wind (zero in Part 2).

- [ ] **Step 1: Write the failing tests** Y01–Y06.
  - **Y01:** a pinned particle under gravity stays exactly at its pin after 1,000 steps of 1/50 s; after `SetPinTarget` it is at the new target on the next step.
  - **Y02:** a 20-segment rope pinned at one end hangs straight down; after 3 s every link is within 1% of its rest length and the free end is within 2 cm of the pin minus the rope's rest length.
  - **Y03:** a rope pinned at both ends, 2 m apart with 5% slack and uniform mass, sags to the analytic catenary within 3 cm at its midpoint after 5 s.
  - **Y04:** a 1 m × 1 m grid (20×20) pinned along its top row, released from horizontal, swings and settles: total kinetic energy after 10 s is below 1% of its peak, and it never exceeds the potential energy released (no energy gain).
  - **Y05:** stability: the Y04 grid runs 10,000 steps; every position is finite, every link is within 1.8× rest, and the bounding box stays inside 1.5 m of the rod.
  - **Y06:** air drag: a free 0.5 m × 0.5 m sheet of 0.15 kg/m² falling face-down reaches a terminal speed of 0.6–1.6 m/s, while the same mass as a single particle (no triangles) falls freely (≥ 9 m/s after 1 s).
- [ ] **Step 2:** Run `-- Y0`. Expected: fail (no `ClothSim`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `-- Y0`. Expected: pass.
- [ ] **Step 5:** Checkpoint `1.1`.

### Task 1.2: Collisions and coupling

**Files:**
- Create: `Scripts/Soft/ClothColliders.cs`.
- Modify: `ClothSim.cs`.
- Test: `Tests_Y_Cloth.cs`.

**Interfaces:**
- Produces `public sealed class ClothColliders` (capacity grows by doubling at registration time only, never during a step):
  - `void Clear()`;
  - `int AddPlane(Vector3 normal, float offset)` (points with `dot(n,p) < offset + thickness` are pushed out);
  - `int AddSphere(Vector3 centre, float radius, Vector3 velocity, bool coupled)`;
  - `int AddCapsule(Vector3 a, Vector3 b, float radius, Vector3 velocity, bool coupled)`;
  - `int AddBox(Vector3 centre, Quaternion rotation, Vector3 halfExtents, Vector3 velocity)`;
  - `int Count`, `Vector3 Pushed(int index)`: the momentum (N·s) the cloth received from collider `index` during the last `Step`, summed as m_i·Δv_i over the particles it moved. Only `coupled` colliders record it.
- Collision response: project the particle to the surface plus `thickness`, then apply Coulomb friction relative to the collider's velocity using `settings.friction`. Colliders move linearly within a step (centre + velocity × t), so a fast stone sweeps through the substeps rather than teleporting.
- Coupling (§6.4 "is slowed by the cloth mass it drives"): the caller applies −`Pushed(i)` to the body behind collider `i` (Task 2.2).

- [ ] **Step 1: Write the failing tests** Y07–Y10.
  - **Y07:** a grid dropped onto the floor plane comes to rest with every particle at height ≥ thickness − 1 mm, and slides less than 5 cm after landing (friction).
  - **Y08:** a grid dropped onto a 0.4 m sphere drapes: no particle inside the sphere by more than 2 mm; the cloth's centre stays on top.
  - **Y09:** a coupled 0.3 kg sphere of 0.03 m radius at 15 m/s into a hanging 1 m × 1 m curtain grid (0.3 kg/m²): `Pushed` over the first 0.1 s, applied back to the sphere's velocity, removes 15–60% of its speed; the curtain bulges by ≥ 10 cm; no link is cut.
  - **Y10 (Review Focus 1):** a 24 m/s sphere through a curtain, a box pinning a grid against a wall plane at 5 m/s, and a step of 1/500 s (slow motion) for 1,000 steps: every position finite, every speed ≤ `maxSpeed`, no particle below the floor.
- [ ] **Step 2:** Run `-- Y`. Expected: Y07–Y10 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `-- Y`. Expected: pass.
- [ ] **Step 5:** Checkpoint `1.2`.

### Task 1.3: Closed shapes with pressure

**Files:**
- Modify: `ClothSim.cs`, `ClothShapes.cs`.
- Test: `Tests_Y_Cloth.cs`.

**Interfaces:**
- Produces:
  - on `ClothSim`: `bool HasPressure`, `float RestVolume`, `float PressureScale` (1 = full), `float Volume()` (signed volume of the closed triangle set), `void StartDeflating(float seconds)` (PressureScale falls linearly to 0 over `seconds`);
  - the pressure constraint is one XPBD volume constraint C = V − PressureScale × RestVolume, with compliance `settings.pressureCompliance` (this task adds it to `ClothSettings`, default 1e-6);
  - `ClothShapes.Pillow(ClothSim sim, Vector3 centre, Quaternion rotation, Vector3 size, int resolution, float shellKg, float fillKg)`: a subdivided box with `resolution` cells along its longest side, pushed outward to a rounded pillow, stretch and shear links on the surface, pressure on; the fill mass is spread over the surface particles.

- [ ] **Step 1: Write the failing tests** Y11–Y13.
  - **Y11:** a 0.5 × 0.7 × 0.15 m pillow resting on the floor keeps its volume within 5% of rest for 5 s; with a 1 kg box laid on it, within 15%.
  - **Y12:** a 0.3 m sphere pressed into the pillow and withdrawn: the volume dips, then returns within 5% of rest in ≤ 1 s (bounces back into shape).
  - **Y13:** after `StartDeflating(2)` the volume is ≤ 25% of rest at 2.5 s and the pillow lies flat (height ≤ 4 cm).
- [ ] **Step 2:** Run `-- Y1`. Expected: Y11–Y13 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `-- Y1`. Expected: pass.
- [ ] **Step 5:** Checkpoint `1.3`.

### Task 1.4: Tearing, splitting the mesh, and pieces

**Files:**
- Create: `Scripts/Soft/ClothCut.cs`, `ClothPieces.cs`, `ClothTearEvent.cs`.
- Modify: `ClothSim.cs`.
- Test: `Tests_Y_Cloth.cs`.

**Interfaces:**
- Produces:
  - `public struct ClothTearEvent { public Vector3 point; public float length; public bool byBlade; public int links; }`;
  - on `ClothSim`: `event System.Action<ClothTearEvent> Torn`, `int SplitHeadroom` (particles left for splits; set by the owner, Task 2.1);
  - `public static class ClothCut`:
    - `int Cut(ClothSim sim, Vector3 edgeFromBefore, Vector3 edgeToBefore, Vector3 edgeFromNow, Vector3 edgeToNow, List<int> cutLinks)`: the blade edge's swept quad (two triangles) cuts every alive, cuttable link whose segment crosses it; returns the count and fills `cutLinks`;
    - `int TearOverstretched(ClothSim sim)`: tears every link longer than `tearStretch × rest` (called by `Step` after the last substep);
  - `public sealed class ClothPieces` (wraps Part 1's `Destruction/UnionFind`): `void Rebuild(ClothSim sim)`, `int Count`, `int PieceOf(int particle)`, `bool IsPinned(int piece)`, `int TrianglesIn(int piece)`.
- A bend link stays alive only while both its halves (`a`–`mid` and `mid`–`b`) are alive and share the same copy of `mid`.
- **Splitting the render mesh (§6.4 "by duplicating vertices").** After links are cut, for each particle p touched by a cut link:
  1. Group p's triangles into fans: two of p's triangles are in the same fan if they share an edge (p, q) whose stretch or shear link is alive.
  2. If there is more than one fan, keep p for the largest fan and give each other fan a copy of p (same position, velocity, UV; p's mass is shared out by triangle count). Re-point those triangles, and every alive link from p whose other end appears only in that fan's triangles, to the copy.
  3. If `SplitHeadroom` is 0, don't copy: delete the triangles of the smaller fans instead (the cut still separates the cloth; it shows a one-cell gap).
- After any cut or tear: `ClothPieces.Rebuild`; a piece with fewer than 4 triangles is removed from the solver and reported (`Torn` with `links = 0`) so the scene can turn it into thread effects.

- [ ] **Step 1: Write the failing tests** Y14–Y19.
  - **Y14:** a vertical swept quad across a 20×20 grid cuts exactly the links whose segments cross it (checked against a brute-force segment–triangle test) and no other; the event's `length` equals the cut's length across the cloth within one cell.
  - **Y15:** a capsule moving through the grid at 20 m/s (a bat) and a sphere at 24 m/s (a stone) cut no links (§6.4 "never cuts").
  - **Y16:** a full-width horizontal cut of a top-pinned curtain gives 2 pieces; the lower piece has no pins and, after 2 s, lies on the floor while the upper piece still hangs.
  - **Y17:** after a cut, no triangle on one side shares a particle with a triangle on the other side; the particle count grew by the number of particles on the cut line that had fans on both sides.
  - **Y18:** a grid pinned at its top row with a 5 kg particle hung from its bottom centre tears links past 1.8× rest within 1 s, and `Torn` reports `byBlade = false`.
  - **Y19 (Review Focus 2):** 200 random slashes across one curtain: no exception; particles ≤ initial + `SplitHeadroom`; every remaining piece has ≥ 4 triangles; no array is reallocated after the first slash (capacity unchanged).
- [ ] **Step 2:** Run `-- Y1`. Expected: Y14–Y19 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `-- Y1`. Expected: pass.
- [ ] **Step 5:** Checkpoint `1.4`.

### Task 1.5: Sleep, settling, and the cost check

**Files:**
- Create: `Scripts/Soft/ClothMeshWriter.cs`.
- Modify: `ClothSim.cs`.
- Test: `Tests_Y_Cloth.cs`.

**Interfaces:**
- Produces:
  - on `ClothSim`: `bool Asleep`, `void Wake()`, `bool Overlaps(ClothColliders colliders)` (a cheap bounds test used to wake), `int ActiveParticles` (particles in pieces that are neither asleep nor settled);
  - a piece is **settled** when every particle has rested on the floor plane below `sleepSpeed` for `sleepTime`; settled pieces are skipped by `Step` and don't count in `ActiveParticles` (§6.4 "pieces that settle on the floor become static meshes");
  - a cloth falls **asleep** when every particle has moved below `sleepSpeed` for `sleepTime`; `Step` on a sleeping cloth returns at once until `Wake()`;
  - `public static class ClothMeshWriter { void Write(ClothSim sim, Mesh mesh, List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> triangles); }`: positions, area-weighted normals, UVs and triangles, using the caller's reused lists; the triangle list is rewritten only when the topology changed (a `TopologyVersion` counter on `ClothSim`).

- [ ] **Step 1: Write the failing tests** Y20–Y23.
  - **Y20:** the Y04 curtain is asleep 1–3 s after it stops swinging; a sphere moved into it wakes it on the next step.
  - **Y21:** a cut-off strip lying on the floor is settled after `sleepTime`; `ActiveParticles` drops by its particle count; the rest of the curtain still simulates.
  - **Y22:** `ClothMeshWriter.Write` called twice with no cut rewrites no triangles the second time; after a cut it does.
  - **Y23 (cost):** 5,000 awake particles in 4 grids, 3 substeps, with 6 colliders: the median of 200 steps on this machine is ≤ 0.8 ms (a phone core is taken as about 3× slower, so this keeps 2.5 ms on the target), and a step allocates nothing (`GC.GetAllocatedBytesForCurrentThread` unchanged). The time is written to the log with `T.Note`.
- [ ] **Step 2:** Run `-- Y2`. Expected: Y20–Y23 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `-- Y2`. Expected: pass. If Y23's time misses, profile and fix before going on; don't loosen the number without a ledgered ruling.
- [ ] **Step 5:** Checkpoint `1.5`. Milestone end: audits and the `p2-m1` snapshot.

---

## Milestone 2: Cloth in the scene

### Task 2.1: ClothWorld, SoftCloth and the particle budget

**Files:**
- Create: `Scripts/Soft/ClothWorld.cs`, `SoftCloth.cs`, `SoftCollider.cs`, `ClothAttachment.cs`.
- Modify: `Core/LevelBudgets.cs`, `Core/DebugHud.cs`.
- Test: `Tests/Tests_Z_Soft.cs`.

**Interfaces:**
- Consumes: `ClothSim`, `ClothColliders`, `ClothShapes`, `ClothMeshWriter` (Milestone 1).
- Produces:
  - on `LevelBudgets`: `ClothParticles => Pick(1500, 3000, 5000, 8000)`, `ClothSubsteps => Pick(2, 3, 3, 4)`, `Stuffing => Pick(150, 300, 500, 1000)` (half of `Particles`; dust, juice and powder keep the other half), `Candy => Pick(20, 40, 60, 100)`.
  - `public enum ClothShapeKind { Grid, Rope, Pillow }`.
  - `public class SoftCloth : MonoBehaviour`, with serialized `shape`, `size` (Vector3, metres), `highResolution` (cells along the longest side at High), `minResolution`, `kgPerSquareMetre` (or kg per metre for a rope), `pins` (`ClothPins { None, TopRow, Ends, Pegs }`), `fabric` (`Material`), `cuttable` (bool), and at runtime `ClothSim Sim`, `int Granted`. It builds its sim in `OnEnable` from the resolution `ClothWorld` grants and writes its `Mesh` in `LateUpdate`.
  - `public class ClothWorld : MonoBehaviour` (one per scene, created by `GameBootstrap` if missing):
    - `static ClothWorld Instance`;
    - `int Grant(SoftCloth cloth)`: the particle count it may use. Grants are proportional: every cloth gets `highParticles × level budget × 0.8 / total high particles registered`, but never below its `minResolution`; the remaining 20% is split headroom (`ClothSim.SplitHeadroom`). Granting is recomputed for all cloths whenever one registers, so order doesn't matter;
    - a fixed 50 Hz accumulator driven by `Time.deltaTime` (scaled), so cloth slows with `TimeControl`; at most 4 ticks per frame;
    - each tick: rebuild `ClothColliders` (room planes from the layout's size, every enabled `SoftCollider`, Task 2.2's weapons and throws), wake cloths whose bounds the colliders overlap, `Step` each awake cloth with `LevelBudgets.ClothSubsteps`;
    - `float LastFrameMs` (shown by `DebugHud` as "cloth ms") and `int ActiveParticles`.
  - `public class SoftCollider : MonoBehaviour`: `SoftColliderShape shape` (Box, Capsule, Sphere), using its transform and a size; furniture stand-ins listed per soft item (§6.4).
  - `public class ClothAttachment : MonoBehaviour`: pins a list of particle indices of a `SoftCloth` to points on its own transform (curtain rings, pegs, rope ends on a hanging item), moving the pin targets every tick.

- [ ] **Step 1: Write the failing tests** Z01–Z05.
  - **Z01:** a `SoftCloth` grid with `pins = TopRow` and a `ClothAttachment` on a rod hangs under the rod after `Room.Play(2)`; its mesh vertex count equals its particle count and its bounds follow the cloth.
  - **Z02:** a cloth resting against a `SoftCollider` box drapes over it (no particle inside the box by more than 2 mm).
  - **Z03:** `DebugHud` shows a "cloth ms" line; `ClothWorld.ActiveParticles` is 0 once every cloth sleeps.
  - **Z04 (Review Focus 4):** register Room 1's full soft set (2 curtain panels, 2 sheets, 2 towels, a duvet, 2 pillows, 6 ropes, the clothesline and the piñata rope) in two different orders at each level: the granted totals are equal for both orders, ≤ 80% of `ClothParticles`, and every cloth gets at least its `minResolution`.
  - **Z05 (Review Focus 3):** a swinging curtain, with `TimeControl` set to 10% for 2 s and then back to 100%: cloth ticks drop to a tenth while slowed, no tick runs with a step other than 1/50 s, and the cloth's position just after time returns is continuous with just before (no particle moves more than its speed × 1/50 s).
- [ ] **Step 2:** Run `-- Z0`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `-- Z0`. Expected: pass.
- [ ] **Step 5:** Checkpoint `2.1`.

### Task 2.2: Weapons, throws and spray against cloth

**Files:**
- Create: `Scripts/Soft/ClothThreads.cs`.
- Modify: `ClothWorld.cs`, `Weapons/MeleeWeapon.cs`, `Weapons/ThrowablePool.cs`, `Weapons/Extinguisher.cs`.
- Test: `Tests_Z_Soft.cs`.

**Interfaces:**
- Consumes: `BladeEdge.IsEdgeHit` (Part 1 Task 4.1), `Blade.edgeFrom/edgeTo/WorldEdge`, `MeleeWeapon.IsStriking`, `Throwable.Radius`, `Throwable.Body`.
- Produces:
  - `MeleeWeapon.StrikeCapsule(out Vector3 a, out Vector3 b, out float radius)`: the weapon's strike volume in world space this frame: the segment from the grip to the farthest point of its colliders along the weapon's long axis, with the largest collider half-thickness as radius;
  - `ThrowablePool.InFlight(List<Throwable> into)`: thrown items that are active and not held;
  - in `ClothWorld`'s tick: every striking weapon adds a capsule collider (not coupled: the swing is driven by the player); every thrown item adds a coupled sphere, and −`Pushed` is applied to its body as an impulse after the tick; a weapon with a `Blade` whose edge passes `BladeEdge.IsEdgeHit` this tick calls `ClothCut.Cut` with last tick's and this tick's world edge;
  - `Extinguisher` adds a push to cloth particles in its cone, with the same distance fade it uses for bodies (Part 1 R16's clamp applies to particle speed too);
  - `public class ClothThreads : MonoBehaviour`: pooled short line segments (frayed threads, 0.5 s life) at cut points and for removed scraps; raises `static event System.Action<Vector3, float> Ripped` (point, tear length) for every blade tear, which Task 3.3 connects to the rip sound.

- [ ] **Step 1: Write the failing tests** Z06–Z10.
  - **Z06:** a katana swing at 15 m/s through a hanging curtain cuts it along the swing: ≥ 80% of the links crossed by the edge's sweep are cut, a `Torn` event with `byBlade` fires, threads appear, and `ClothThreads.Ripped` fires with the tear's length.
  - **Z07:** the same swing with the flat of the blade leading (no edge hit) and a bat swing cut nothing; the curtain swings (peak particle speed ≥ 1 m/s).
  - **Z08:** a thrown stone at 20 m/s into the curtain: the curtain bulges, the stone loses ≥ 15% of its speed within 0.1 s and lands within 1.2 m beyond the curtain; nothing is cut.
  - **Z09:** keep slashing one curtain 6 times: it ends in ≥ 3 pieces, unpinned pieces lie on the floor, and pinned ones still hang (§6.4 "tears into pieces").
  - **Z10:** the extinguisher aimed at a curtain from 1 m moves it (peak particle speed ≥ 0.5 m/s) and from 5 m moves it less than half as much.
- [ ] **Step 2:** Run `-- Z0` and `-- Z1`. Expected: Z06–Z10 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass; Z01–Z05 still pass.
- [ ] **Step 5:** Checkpoint `2.2`. Milestone end: audits and the `p2-m2` snapshot.

---

## Milestone 3: Soft content made offline

### Task 3.1: Fabrics, the new real materials and the soft manifest

**Files:**
- Create: `Tools/ContentGen/fetch/fabrics.py`, `Editor/FabricContent.cs`.
- Modify: `RealPhysics/RealMaterial.cs`, `RealPhysics/MaterialTable.cs`, `Editor/ModelManifest.cs`, `Blender/manifest.py`, `Editor/DefaultContent.cs`.
- Test: `Tests/Tests_P_Physics.cs`, `Tests/Tests_H_Builder.cs`, `Blender/tests/test_soft_items.py`.

**Interfaces:**
- Produces:
  - `RealMaterial` gains, at the end: `Fabric, Foam, Sand, Candy`. `MaterialTable` rows (density kg/m³, bounce, μs, μd, rolling): Fabric 1,500 (fibre), 0.05, 0.6, 0.5, 0.05; Foam 35, 0.3, 0.8, 0.7, 0.05; Sand 1,600, 0.05, 0.7, 0.6, 0.1; Candy 1,500, 0.3, 0.4, 0.3, 0.01.
  - Cloth uses areal density (kg/m²), not the table's density: curtains 0.3, sheets 0.15, towels 0.4, duvet 0.4 (with filling), pillow shell 0.2 plus 0.45 kg fill, rope 0.05 kg/m, chain 0.6 kg/m.
  - `ModelManifest.Soft` block (and the same keys in `manifest.py`): `string kind` (`cloth`, `pillow`, `rope`, `surface`, `hang`), `Vector3 size`, `float kgPerSquareMetre`, `string fabric`, `string stuffing` (`cotton`, `feathers`, `sand`, `none`), `Vector3 hangPoint` (local, for items held by a rope or chain), `string surfaceMesh` (the mesh name that dents and slits, for `surface`).
  - `fabrics.py` fetches from Poly Haven's API (`api.polyhaven.com`, files from `dl.polyhaven.org`) one texture set each for cotton, linen, velvet, satin, terry and brown leather, chosen from the `fabric` category (and `leather`, if the API lists one) by name, at 1K and 2K, into its own download folder, then copies them to `Assets/Textures/Fabric/<name>/`. The chosen asset ids go in the ledger and the credits.
  - `FabricContent.Ensure()` makes one double-sided URP Lit material per fabric (`Render Face: Both`), falling back to a plain colour when a texture is missing (Review Focus 5).

- [ ] **Step 1: Write the failing tests.**
  - **P22:** the four new materials exist after `Electronics`, every 4.0 value keeps its number, and their table rows and pair entries with Concrete and Oak are as above.
  - **H20:** `ModelManifest.TryRead` reads a `soft` block and keeps every field; a 4.0 manifest without one reads as before.
  - **H21:** `FabricContent.Ensure` with no fabric textures present makes six plain materials and reports the missing textures once.
  - **test_soft_items.py::test_manifest_soft_block:** `manifest.py` writes and validates the `soft` block (rejects an unknown `kind` or `stuffing`).
- [ ] **Step 2:** Run `-- P22`, `-- H2`, and the pytest. Expected: fail.
- [ ] **Step 3: Implement**, then run `fabrics.py`.
- [ ] **Step 4:** Run. Expected: pass. Six fabric folders exist with albedo, normal and roughness maps.
- [ ] **Step 5:** Checkpoint `3.1`.

### Task 3.2: Modelled soft goods and the Poly Haven furniture

**Files:**
- Create: `Blender/soft_items.py`.
- Modify: `Blender/catalogue.py`, `Blender/build_all.py`, `Editor/ItemBuilder.cs`, `Editor/RageRoomSetup.cs`, `Editor/BreakableBuilder.cs` (only if a new preset needs it).
- Create: `Editor/SoftBuilder.cs`.
- Test: `Blender/tests/test_soft_items.py`, `Tests/Tests_K_Content.cs`, `Tests_H_Builder.cs`.

**Interfaces:**
- Produces, in `soft_items.py` (same `_item(...)` shape as `model_items.ITEMS`, all with photo textures and true sizes):

| id | what | kind | real | kg | pieces |
|---|---|---|---|---|---|
| `curtain_rod` | 1.4 m steel rod with 16 rings and end caps | fixture | Steel | 1.2 | — |
| `window_frame` | painted wooden frame for a 2 × 3 grid of 4.0's `window_pane` | fixture | Pine | 8 | — |
| `clothesline_post` | 1.9 m steel post with a T-bar | fixture | Steel | 6 | — |
| `clothes_peg` | wooden peg | fixture (visual) | Pine | 0.005 | — |
| `ceiling_hook` | steel hook plate | fixture | Steel | 0.3 | — |
| `chain_link` | one steel link, instanced along chains | visual | Steel | 0.02 | — |
| `mattress` | 1.4 × 2.0 × 0.22 m ticking with piping | surface | Foam | 25 | — |
| `punching_bag` | brown leather capsule, 0.35 m × 1.2 m, top straps | hang | Leather | 30 | — |
| `light_bulb` | glass bulb with a brass cap | breakable | Glass | 0.03 | 24–40 |
| `pinata` | seven-cone star, papier-mâché, tissue fringes | breakable | PapierMache | 0.8 | 8–14 |
| `candy_wrapped`, `candy_toffee`, `candy_lollipop`, `candy_foil` | wrapped candy, four kinds | throwable | Candy | 0.007, 0.009, 0.014, 0.020 | — |

  - Poly Haven entries in `catalogue.py`: `GothicBed_01` (bedroom, Wood_Heavy, Oak, glued pieces as in §6.2), `ClassicNightstand_01` (bedroom, Oak, glued), `sofa_02` (living; frame glued, upholstery as a `surface`).
  - The alarm clock, a bedside lamp, a lantern, a chandelier and an ottoman: Step 1 looks each up in Poly Haven's model list (`api.polyhaven.com/assets?t=models`) by name and category; any that has no free model is modelled in `soft_items.py` instead (alarm clock: ABS case with a glass face; bedside lamp: ceramic base and fabric shade; lantern: steel frame and glass; chandelier: brass arms and 6 glass shades; ottoman: 0.6 × 0.6 × 0.42 m upholstered box on four feet, `surface`). The picks are ledgered.
  - `SoftBuilder` builds prefabs for the `cloth`, `pillow` and `rope` kinds (a `SoftCloth` with its fabric) and for the new fixtures; the Poly Haven frames go through Part 1's `ItemBuilder` as glued breakables. Task 4.2 adds the `hang` kind and Task 4.3 the `surface` kind, when their components exist.

- [ ] **Step 1: Look up** the five optional models; ledger the picks.
- [ ] **Step 2: Write the failing tests.**
  - **test_soft_items.py:** each new item builds, is within its size ±5% and its triangle budget (small ≤ 5k, large ≤ 12k), the piñata yields 8–14 watertight pieces, and every `hang` item has a `hangPoint` on its top surface.
  - **K09:** every new catalogue id has a manifest and a credit line; Poly Haven items say CC0.
  - **H22:** `SoftBuilder` makes a `SoftCloth` with the right fabric and size from a `cloth` manifest, and the bed frame and nightstand come out as glued `Breakable`s.
- [ ] **Step 3:** Run them. Expected: fail.
- [ ] **Step 4: Implement**, then `build_all.py --only <new ids> --qa $S/content_qa`.
- [ ] **Step 5:** Run. Expected: pass. Look at the QA contact sheet: true sizes, textures on, the piñata's exploded pieces read as papier-mâché with fringes.
- [ ] **Step 6:** Checkpoint `3.2`.

### Task 3.3: Soft sounds

**Files:**
- Create: `Audio/SoftSounds.cs`.
- Modify: `Tools/ContentGen/make_sfx.py`, `Tools/ContentGen/audio/` (the build list), `Editor/AudioContent.cs`.
- Test: `Tests/Tests_S_Sound.cs`.

**Interfaces:**
- Consumes: `LayeredSound`, `ImpactAudio.PlayLayered`, `ImpactAudio.RequestLoop/UpdateLoop/ReleaseLoop` (Part 1 Milestone 9); `ClothThreads.Ripped` and `ClothWorld` (Task 2.2).
- Produces:
  - recordings built offline by layering CC0 Kenney recordings with synthesized parts (§6.9 "built offline"): `fabric_rip_short/medium/long`, `soft_thump` (×3), `stuffing_puff` (×3), `cloth_swish` (×3), `rope_creak` (×2), `chain_clank` (×3), `candy_rattle` (×3), `sand_pour` (loop), `papier_crack` (×3);
  - `public static class SoftSounds`: `void Rip(Vector3 at, float tearLength)` (short < 0.15 m ≤ medium < 0.5 m ≤ long), `void Thump(Vector3 at, float impulse, float mass)`, `void Puff(Vector3 at, float amount01)`, `void Swish(Vector3 at, float speed)`, `int CreakLoop(object owner, Vector3 at)`, `void Clank(Vector3 at, float impulse)`, `void Rattle(Vector3 at, int count)`, `int PourLoop(object owner, Vector3 at, float kgPerSecond)`, `void Crack(Vector3 at, float impulse)`;
  - wiring: `SoftSounds` subscribes `Rip` to `ClothThreads.Ripped`; `ClothWorld` plays `Swish` when an awake cloth's peak particle speed rises past 3 m/s (at most once per 0.5 s per cloth). Later tasks call the other sounds where their items are built.

- [ ] **Step 1: Write the failing tests** S21–S24.
  - **S21:** every soft sound set exists in `sounds.json` with its variant count, under 30 MB total for all audio.
  - **S22:** `Rip` picks short/medium/long by tear length at the stated cut-offs; louder for longer tears.
  - **S23:** `PourLoop` volume follows the flow (0 kg/s silent; the loop is released when the flow stops).
  - **S24:** Z06's katana tear plays one `Rip` sized by the tear; a bat swing through the curtain plays a `Swish`.
- [ ] **Step 2:** Run `-- S2`. Expected: S21–S24 fail.
- [ ] **Step 3: Implement**, then run `make_sfx.py` for the new sets.
- [ ] **Step 4:** Run. Expected: pass. Listen check: write `$S/content_qa/soft_sounds.wav` (every set back to back) for the final review.
- [ ] **Step 5:** Checkpoint `3.3`. Milestone end: audits and the `p2-m3` snapshot.

---

## Milestone 4: The soft things in the game

### Task 4.1: Stuffing, sand grains, and two new visor kinds

**Files:**
- Create: `Scripts/Soft/StuffingSim.cs`, `StuffingPool.cs`.
- Modify: `FX/VisorItemKind.cs`, `FX/VisorHits.cs`, `FX/Visor.cs`, `Weapons/Extinguisher.cs`.
- Test: `Tests_Z_Soft.cs`, `Tests/Tests_V_Visor.cs`.

**Interfaces:**
- Produces:
  - `public enum StuffingKind { None, Cotton, Feathers, Sand }`;
  - `public sealed class StuffingSim` (pure C#; capacity `LevelBudgets.Stuffing`, flat arrays): `int Emit(StuffingKind kind, Vector3 at, Vector3 velocity, int count, float spread)`, `void Step(float dt, float floorY)`, `int Alive`, `int Settled`. Air drag is quadratic with each kind's terminal speed: Cotton 0.5 m/s, Feathers 0.3 m/s, Sand none. A particle on the floor below 0.02 m/s is settled. When full, `Emit` recycles the oldest settled particle, then the oldest airborne one;
  - `public static float StuffingSim.EmitRate(float slitLength, float pressure01, float perMetrePerSecond)`: tufts per second = k × length × pressure (§6.4 "rate ∝ slit length × pressure");
  - `public class StuffingPool : MonoBehaviour` (one per scene): owns the sim, steps it in `FixedUpdate`, plays `SoftSounds.Puff` when one emit releases ≥ 10 tufts, draws each kind with one `Graphics.RenderMeshInstanced` call per frame (tuft, feather and grain meshes made by `FxContent`), and exposes `static StuffingPool Instance`;
  - `Extinguisher` pushes airborne stuffing in its cone (same fade as bodies);
  - `VisorItemKind` gains `Candy` and `Stuffing` at the end. `VisorHits`: a candy reaching the visor at ≥ 2 m/s shows a `Candy` item that bounces off within 0.3 s; a stuffing tuft that drifts within 0.15 m of the camera shows a `Stuffing` item that clings 1.5–3 s, then drifts off over 1 s (§6.14).

- [ ] **Step 1: Write the failing tests** Z11–Z14, V13–V14.
  - **Z11:** cotton released at 2 m height falls at 0.45–0.55 m/s after 1 s; feathers at 0.25–0.35 m/s; sand reaches the floor in under 0.7 s.
  - **Z12:** `EmitRate` doubles with twice the slit length and halves at half the pressure; a 0.1 m slit at pressure 1 with k 400 emits 40 ± 4 tufts over 1 s of `FixedUpdate`s.
  - **Z13:** emitting 3× `LevelBudgets.Stuffing` tufts keeps `Alive` at the cap, recycles settled tufts first, and allocates nothing after the first emit.
  - **Z14:** the extinguisher moves airborne tufts away from the nozzle; settled tufts within 1 m lift off.
  - **V13:** a candy at 3 m/s into the camera shows one `Candy` item, gone within 0.3 s.
  - **V14:** a cotton tuft drifting into the camera shows a `Stuffing` item that is still there at 1.4 s and gone by 4.1 s.
- [ ] **Step 2:** Run `-- Z1` and `-- V1`. Expected: Z11–Z14, V13–V14 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass; V01–V12 still pass.
- [ ] **Step 5:** Checkpoint `4.1`.

### Task 4.2: Ropes, the chain, the chandelier and the punching bag

**Files:**
- Create: `Scripts/Soft/HangingRope.cs`, `SandFlow.cs`, `SandBag.cs`.
- Modify: `Editor/SoftBuilder.cs` (the `hang` kind).
- Test: `Tests_Z_Soft.cs`, `Tests_H_Builder.cs`.

**Interfaces:**
- Consumes: `SoftCloth` rope shape, `ClothAttachment`, `ClothSim.Torn`, `StuffingPool`, `SoftSounds`, Part 1's spark effect in `FxPool`.
- Produces:
  - `public class HangingRope : MonoBehaviour`: serialized `Rigidbody load`, `Vector3 loadHangPoint` (local), `Transform hook`, `float length`, `bool cuttable`, `bool chain` (draws `chain_link` instances instead of a rope tube). It adds a `ConfigurableJoint` on `load` with its connected anchor at the hook, `x/y/zMotion = Limited`, angular motion free and `linearLimit.limit = length`; and a `SoftCloth` rope (or chain) from hook to hang point, both ends pinned by `ClothAttachment`.
  - A blade cut of the rope's sim frees the load: the joint's motions become `Free` (no `Destroy`), the lower rope end stays on the load and the upper end on the hook, and `event System.Action Released` fires. An uncuttable chain never cuts: a blade edge hit plays `SoftSounds.Clank` and sparks.
  - If the load breaks (Part 1 `Breakable` broke) the rope's lower pin is released, so the rope dangles.
  - `public static class SandFlow`: `float SlotFlow(float slitLength, float slitWidth = 0.02f, float density = 1600f)` = 0.58 × ρ × √g × L × w^1.5 kg/s (Beverloo's law for a slot: granular flow doesn't depend on the fill height); `float PourableAbove(float sandKg, float fillHeight, float slitHeight)` = sandKg × max(0, 1 − slitHeight / fillHeight).
  - `public class SandBag : MonoBehaviour` (on the punching bag): `float sandKg = 25f`, `float shellKg = 5f`; each `FixedUpdate` it pours from every slit (slits come from the bag's `SoftSurface`, Task 4.3, or from `SandBag.AddSlit(float height, float length)` before that task exists), lowers `body.mass` and moves `body.centerOfMass` down with the sand, emits Sand particles at the slit, and runs `SoftSounds.PourLoop`.
  - `SoftBuilder` builds `hang` items with a `HangingRope` (rope or chain from their catalogue entry).

- [ ] **Step 1: Write the failing tests** Z15–Z19, H23.
  - **Z15:** a wine bottle on a 0.6 m rope swings when hit with a bat (peak swing angle ≥ 20°) and comes back toward rest; the rope stays attached.
  - **Z16:** a katana cut through the bottle's rope frees it: it falls, hits the floor and breaks by Part 1's rules; the two rope ends dangle from the hook and the falling bottle.
  - **Z17:** a katana edge hit on the chandelier's chain cuts nothing, plays a clank and shows sparks; a bat hit on the chandelier swings it and breaks a glass shade at ≥ 15 m/s.
  - **Z18:** the punching bag hit by a full bat swing (Part 1's calibration swing) swings out and back past its rest point within one pendulum period ± 10% of 2π√(I/(m g d)) for the bag as hung.
  - **Z19:** `SlotFlow(0.1)` = 0.82 ± 0.05 kg/s. A 10 cm slit at mid height pours 12.5 ± 0.5 kg in 13–18 s, then stops; the bag then weighs 17.5 ± 0.5 kg and its centre of mass is lower; sand grains land under the slit; the pour loop plays while sand flows and stops after.
  - **H23:** `SoftBuilder` builds the punching bag with a chain `HangingRope` and the bulb with a cuttable rope.
- [ ] **Step 2:** Run `-- Z1` and `-- H23`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint `4.2`.

### Task 4.3: Mattress, sofa and ottoman (dents, slits, stuffing)

**Files:**
- Create: `Scripts/Soft/DentField.cs`, `SlitSet.cs`, `SoftSurface.cs`.
- Modify: `Editor/SoftBuilder.cs` (the `surface` kind), `Weapons/MeleeWeapon.cs` (send edge hits on a `SoftSurface` to it), `Scripts/Soft/SandBag.cs` (slits from its surface).
- Test: `Tests_Z_Soft.cs`, `Tests_H_Builder.cs`.

**Interfaces:**
- Produces:
  - `public sealed class DentField` (pure C#, at most 8 live dents, the oldest replaced): `void Press(Vector3 localPoint, Vector3 localNormal, float impulse, float stiffness, float maxDepth, float time)` with depth = min(impulse / stiffness, maxDepth) and radius = max(0.04, 0.12 × √(depth / maxDepth)) m; `float DepthAt(Vector3 localPoint, float time)`; recovery depth(t) = d₀·e^(−t/τ) with τ = 0.5/3 s, so 95% has sprung back at 0.5 s (§6.4); `void Apply(Vector3[] rest, Vector3[] restNormals, Vector3[] output, float time)`.
  - Mattress values: stiffness 300 N·s/m, maxDepth 0.08 m (a full bat swing of ~12 N·s dents 4 cm). Sofa and ottoman: 400 N·s/m, 0.06 m.
  - `public sealed class SlitSet` (pure C#): `int AddCut(Vector3 localFrom, Vector3 localTo)` joins the cut to an existing slit when they're within 3 cm and within 20° (so "the slit decal grows with each cut") and otherwise starts a new one; `float TotalLength`; `int Count`; `void Segments(List<Vector3> into)`.
  - `public class SoftSurface : MonoBehaviour` on a rigid body: serialized `stiffness`, `maxDepth`, `StuffingKind stuffing`, `float stuffingPerMetrePerSecond` (60 for mattress, sofa and ottoman), `MeshFilter surface`. Collisions and blunt `MeleeHit`s press dents and play `SoftSounds.Thump`; a blade edge hit adds a slit along the edge's path across the surface, redraws the slit decal (a dark frayed strip mesh) and emits stuffing at `EmitRate(TotalLength, 1, k)` while there are slits, up to 30 s per slit.
  - The sofa: Blender splits `sofa_02` by material name (`fabric`, `cushion`, `cloth` or `upholster`) into a glued `Breakable` frame (Wood_Heavy) and a cushion body with `SoftSurface`, held to the frame's main piece by a `FixedJoint` that is freed when that piece separates. If the model has no separable upholstery, the whole sofa keeps its glued frame and the upholstery faces become the `surface` mesh; the split found is ledgered.

- [ ] **Step 1: Write the failing tests** Z20–Z24, H24.
  - **Z20:** a 12 N·s blunt hit on the mattress dents it 4 ± 0.5 cm at the hit; at 0.5 s ≤ 5% of the dent remains; a soft thump plays.
  - **Z21:** a baseball dropped from 1.5 m onto the mattress bounces (rebound ≥ 0.1 m).
  - **Z22:** three katana cuts in the same place on the mattress make one slit whose length grows each time; a cut 20 cm away starts a second slit; cotton spills at 60 × length tufts/s.
  - **Z23:** a full sledgehammer swing on the sofa's frame breaks it into glued pieces; a full bat swing only dents.
  - **Z24:** a katana slit on the punching bag's `SoftSurface` starts its sand pour (Task 4.2's flow).
  - **H24:** `SoftBuilder` gives the mattress, the sofa's cushion and the ottoman a `SoftSurface` with the values above.
- [ ] **Step 2:** Run `-- Z2` and `-- H24`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint `4.3`.

### Task 4.4: Curtains and the clothesline

**Files:**
- Modify: `Scripts/Soft/SoftCloth.cs`, `ClothShapes.cs`, `Editor/SoftBuilder.cs`.
- Test: `Tests_Z_Soft.cs`.

**Interfaces:**
- Produces:
  - `ClothShapes.Pleats(ClothSim sim, ClothGridInfo grid, Vector3 outward, float amplitude, float wavelength)`: offsets the grid's columns into gathered folds before links are made, so the folds are the rest shape. Curtains: amplitude 0.04 m, wavelength 0.15 m.
  - Curtains: two panels, each 1.0 m wide × 2.0 m tall, cotton velvet at 0.3 kg/m², `pins = TopRow`, rings on `curtain_rod` every 0.0625 m (16 per panel).
  - `ClothShapeKind.ClothesLine` with a `ClothesLineSpec` (`postDistance` 2.2 m, `lineHeight` 1.8 m, `slack` 0.03, and a list of hung grids, each with width, height, fabric, kg/m² and peg positions): the line and everything on it share one `ClothSim` (pegs are `Peg` links of rest length 0 between a grid's top-row particle and the nearest line particle), drawn as one mesh with a submesh per fabric. Room 1's line holds two cotton sheets (1.4 × 1.1 m, 0.15 kg/m², 3 pegs each) and two terry towels (0.7 × 0.6 m, 0.4 kg/m², 2 pegs each).

- [ ] **Step 1: Write the failing tests** Z25–Z28.
  - **Z25:** at rest the curtains keep their folds (the depth of each fold is ≥ 60% of its built amplitude after 3 s) and hang to 0.3 ± 0.05 m above the floor.
  - **Z26:** a bat swing through a curtain billows it (≥ 25% of its particles move ≥ 0.3 m/s) and nothing is cut; a katana swing tears it along the swing and strips fall (Z06's rule, on the real curtain).
  - **Z27:** a katana cut of the line midway: within 2 s every sheet and towel touches the floor, and each half of the line still hangs from its post (§6.4 "cutting the line drops everything").
  - **Z28:** a katana cut through one sheet below its pegs drops only the part below the cut; the line and the other items keep hanging.
- [ ] **Step 2:** Run `-- Z2`. Expected: Z25–Z28 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint `4.4`.

### Task 4.5: Pillows and the duvet

**Files:**
- Modify: `Scripts/Soft/SoftCloth.cs`, `Editor/SoftBuilder.cs`.
- Test: `Tests_Z_Soft.cs`.

**Interfaces:**
- Produces:
  - `SoftCloth` gains `StuffingKind stuffing` (Task 4.1's enum).
  - Pillows: `ClothShapeKind.Pillow`, 0.5 × 0.7 × 0.15 m, cotton shell 0.2 kg/m² plus 0.45 kg fill. One is filled with cotton, one with feathers. A blade cut calls `StartDeflating(2)` and emits stuffing at `EmitRate(cutLength, PressureScale, 400)` until the pillow is flat.
  - Duvet: a 2.0 × 2.0 m satin grid at 0.4 kg/m², `pins = None`, built draped: dropped from 0.3 m above the mattress and settled in the editor (Part 1's `EditorSettle` pattern), with `SoftCollider` boxes for the mattress and the bed frame. A blade cut emits min(10, 30 × length) cotton tufts ("a few cotton tufts").

- [ ] **Step 1: Write the failing tests** Z29–Z32.
  - **Z29:** a bat swing at a pillow sends it flying; it lands and returns to within 10% of its rest volume.
  - **Z30:** a katana slit in the cotton pillow: tufts burst at ~400 × length per second at first, the rate falls with the pressure, and the pillow is flat (volume ≤ 25%) by 2.5 s. The feather pillow emits feathers.
  - **Z31:** a bat swing knocks the duvet aside or off the bed (its centre moves ≥ 0.3 m) without cutting; a thrown stone only pushes it.
  - **Z32:** a katana cut tears the duvet and emits 1–10 tufts.
- [ ] **Step 2:** Run `-- Z29`, then `-- Z3`. Expected: Z29–Z32 fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint `4.5`. Milestone end: audits and the `p2-m4` snapshot.

---

## Milestone 5: The piñata and its candy

### Task 5.1: The piñata

**Files:**
- Create: `Scripts/Soft/Pinata.cs`, `CandyPool.cs`.
- Modify: `Editor/DefaultContent.cs` (a `PapierMache` preset), `Editor/SoftBuilder.cs`, `Weapons/Extinguisher.cs` (wakes frozen candy).
- Test: `Tests/Tests_U_Pinata.cs`, `Tests_V_Visor.cs` (V13 already covers candy on the visor).

**Interfaces:**
- Consumes: Part 1's `Breakable`, `BondSolver` events and `BladeEdge.IsEdgeHit`; `HangingRope`; `LevelBudgets.Candy`; `SoftSounds.Crack` and `Rattle`.
- Produces:
  - `DefaultContent` preset `PapierMache`: material `RealMaterial.PapierMache`, `cut` 1,500 J/m², restitution 0.2; its `strength` is set in Step 3 so Step 1's U02 holds.
  - `public class Pinata : MonoBehaviour` on the piñata's `Breakable`: `bool IsOpen`, `event System.Action Opened`. It opens on the first separation of a piece group (a hole), or at once on any blade edge hit (§6.13 "a blade slit opens it at once"). Opening happens once: it releases candy, drops the body's mass from 2.3 kg to 0.8 kg (the 1.5 kg of candy leaves it), and plays a papier-mâché crack.
  - `public class CandyPool : MonoBehaviour` (one per scene): pre-warms `LevelBudgets.Candy` candies across the four kinds (equal shares) at load; `int Release(Vector3 centre, Vector3 velocity, Bounds inside)` places them inside `inside` with the piñata's velocity plus 0.5–1.5 m/s outward; a candy below 0.05 m/s for 1 s is frozen (`isKinematic = true`, so it doesn't count as awake); a frozen candy wakes when a weapon strikes it, a dynamic body hits it at ≥ 1 m/s, or the extinguisher's cone covers it. `SoftSounds.Rattle` plays when 5 or more candies land within 0.2 s.
  - The piñata hangs from a cuttable `HangingRope` (0.3 m) above the party table.

- [ ] **Step 1: Write the failing tests** U01–U08.
  - **U01:** the piñata weighs 2.3 kg before opening; its pieces are papier-mâché (~400 kg/m³, bounce 0.2).
  - **U02:** full bat swings (Part 1's calibration swing) at 5 seeded hit points: each run opens it after n swings with 4 ≤ n ≤ 8; earlier swings crack it (bonds break) without a hole.
  - **U03:** one katana edge hit opens it at once.
  - **U04:** a stone at 20 m/s swings it and may crack it, but doesn't open it.
  - **U05:** on opening, exactly `LevelBudgets.Candy` candies come out at each level, once; hitting the open piñata again releases none.
  - **U06:** after 4 s the candies have landed and are frozen; frozen candies don't count as awake bodies; a bat strike on a frozen candy wakes it.
  - **U07:** the extinguisher from 1 m pushes candy on the floor (frozen candy wakes and moves).
  - **U08:** cutting the piñata's rope drops it on the party table; it opens if the fall or the coupes break it, and otherwise rests whole.
- [ ] **Step 2:** Run `-- U0`. Expected: fail.
- [ ] **Step 3: Implement.** Tune the preset's `strength` against U02 and ledger the value.
- [ ] **Step 4:** Run `-- U0`. Expected: pass.
- [ ] **Step 5:** Checkpoint `5.1`. Milestone end: audits and the `p2-m5` snapshot.

---

## Milestone 6: Room 1

### Task 6.1: The bedroom, the living corner, the middle and the party table

**Files:**
- Modify: `Data/Rooms/NeonRoom.layout.json`, `Editor/RoomLayout.cs`, `Editor/NeonRoom.cs`, `Editor/TestRoomBuilder.Layout.cs`, `Tests/Tests_R_Throw.cs` (R06's landing spot).
- Test: `Tests/Tests_W_Room.cs`.

**Interfaces:**
- Consumes: every soft prefab from Milestones 3–5.
- Produces:
  - a `Middle` zone, `min (−3, −1.5)`, `max (3, 2.3)`;
  - stand kinds `hang` (the item hangs from a ceiling hook at its position; the layout gives `drop`, the rope or chain length) and `wall` (fixed to the nearest wall at the given height);
  - layout entries, as starting positions that W16–W18 must accept (move an item, never remove one, if they fail):

| Zone | Item | Position (x, y, z) | Yaw | Stand |
|---|---|---|---|---|
| Bedroom | `GothicBed_01` | (−6.0, 0, −3.4) | 90 | floor |
| Bedroom | `mattress` | on the bed | 90 | `on:GothicBed_01` |
| Bedroom | duvet, 2 pillows | on the mattress | 90 | `on:mattress` |
| Bedroom | `ClassicNightstand_01` | (−6.75, 0, −1.95) | 90 | floor |
| Bedroom | alarm clock, bedside lamp | on the nightstand | 90 | `on:ClassicNightstand_01` |
| Bedroom | `window_frame` with 6 `window_pane`s | (−4.6, 0.9, −5.0) | 0 | wall |
| Bedroom | `curtain_rod` and 2 curtain panels | (−4.6, 2.35, −4.9) | 0 | wall |
| Living | `sofa_02` | (6.5, 0, −3.6) | 270 | floor |
| Living | ottoman | (4.1, 0, −2.1) | 0 | floor |
| Middle | 2 `clothesline_post`s and the line | (−2.6, 0, 0.6) to (−0.4, 0, 0.6) | 0 | floor |
| Middle | `punching_bag` on a chain | hook (1.8, 3, −0.4), drop 0.6 | 0 | hang |
| Middle | 2 wine bottles, 2 `light_bulb`s, the lantern on ropes | hooks at z 1.6, x −0.2 to 1.4 every 0.4, drops 0.9–1.3 | 0 | hang |
| Middle | chandelier on a chain | hook (0.6, 3, 0.5), drop 0.6 | 0 | hang |
| Party table | `pinata` on a rope | hook (0, 3, 3.5), drop 0.3 | 0 | hang |

- [ ] **Step 1: Write the failing tests** W16–W20, and move R06's point.
  - **W16:** every new item is inside its zone and on its stand; no two floor footprints overlap (0.1 m clearance); every hung item's lowest point is between 0.4 m and 2.2 m above the floor, and the piñata's is above the champagne tower's top at the High tower.
  - **W17:** from the start position, a 0.6 m wide floor path reaches the centre of every zone, with floor footprints and hung items lower than 1.9 m counted as obstacles.
  - **W18:** the window wall's panes are behind the curtains (each pane is covered by a curtain panel when seen from the room centre), and the curtains clear the bed by ≥ 0.2 m.
  - **W19 (Review Focus 5):** with `Assets/Models/Soft` missing and one fabric texture missing, menu 2 builds the room without throwing, places every 4.0 item, and lists the missing items once.
  - **W20:** the whole room at each graphics level stays inside its budgets: cloth particles (Z04's rule), candy, no awake bodies once everything rests, and a triangle total (Part 1's `item_triangles.json` counts plus the cloth meshes at that level) ≤ 600k.
  - **R06:** its "far" landing spot moves from the bedroom (now furnished) to an open floor spot in the middle zone; the comment says why (§6.10 furnishes the bedroom in Part 2).
- [ ] **Step 2:** Run `-- W1`, `-- W2` and `-- R06`. Expected: W16–W20 fail; R06 passes before and after its move.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass; W01–W15 still pass.
- [ ] **Step 5:** Checkpoint `6.1`. Render a contact sheet of the room (the 4.0 `contact_sheet` script) into `$S/content_qa/room1_soft.jpg` and look at it.

### Task 6.2: Cross-checks against Bullet

**Files:**
- Modify: `Tools/PhysicsCheck/cases.py`, `Tools/PhysicsCheck/calibration.json`, `Tests/Tests_X_Calibration.cs`.

**Interfaces:**
- Consumes: Part 1's PhysicsCheck runner (`run_checks.py`, Python 3.11 + pybullet).
- Produces two new cases in `calibration.json`:
  - `punching_bag_swing`: the 30 kg capsule on a 0.6 m limited joint from the hook, hit with Part 1's calibrated bat impulse; Bullet's peak angle and period;
  - `candy_spill`: 60 candies released from 2.0 m with the piñata's opening velocities onto a wooden table and floor; Bullet's spread radius (90th percentile) and settle time.

- [ ] **Step 1: Write the failing tests** X24–X25.
  - **X24:** the kit's punching bag (Z18's set-up) matches Bullet's peak angle within 10% and period within 5%.
  - **X25:** the kit's candy spill matches Bullet's spread radius within 25% and its settle time within 1 s.
- [ ] **Step 2:** Run `-- X2`. Expected: X24–X25 fail (no case data).
- [ ] **Step 3: Run Bullet**: `python3.11 Tools/PhysicsCheck/run_checks.py --only punching_bag_swing,candy_spill`, which writes the cases into `calibration.json`.
- [ ] **Step 4:** Run `-- X2`. Expected: pass. A miss is a finding about the kit's values (joint, mass, drag, friction), fixed there, not in the tolerance.
- [ ] **Step 5:** Checkpoint `6.2`. Milestone end: audits and the `p2-m6` snapshot.

---

## Milestone 7: Ship 4.1

### Task 7.1: Docs, credits, version

**Files:**
- Modify: `Editor/RageRoomSetup.cs` (`KitVersion = "4.1"`), the credits data, `README.md`, `CHANGELOG.md`, `Tools/Verification/README.md`, `Docs/` play-test checklist, `$S/release_draft/START_HERE.txt`.
- Test: `Tests_H_Builder.cs`.

**Interfaces:**
- Produces: the credits list every new Poly Haven model and texture (CC0) and the soft sounds' sources; the README's "What's new in 4.1"; the test count and audit counts updated everywhere they appear.

- [ ] **Step 1: Write the failing test H25:** a project stamped 4.0 shows the first-run dialog once on opening as 4.1 and, on Yes, rebuilds prefabs, weapon cards (with the new thumbnails) and the room; a project stamped 4.1 shows nothing.
- [ ] **Step 2:** Run `-- H25`. Expected: fail.
- [ ] **Step 3: Implement**, and write the docs. START_HERE, in plain words: close Unity; copy the contents of the 4.1 `Project` folder over `RageRoomUnity`, choosing "Replace" for every file; open the project in Unity Hub; say Yes when asked to rebuild; press Play. Then a short checklist of what to try: slash a curtain, cut the clothesline, slit the punching bag, burst a pillow, open the piñata with the bat and with the katana.
- [ ] **Step 4:** Run `-- H25`. Expected: pass. `grep -rn "296\|1046\|980" README.md Tools/Verification/README.md CHANGELOG.md` shows no stale counts.
- [ ] **Step 5:** Checkpoint `7.1`.

### Task 7.2: Package

**Files:**
- Create: `$S/release/RageRoom_v4.1_Soft/` (staged), `$S/release/RageRoom_v4.1_Soft*.zip`.

- [ ] **Step 1: Stage** `Project/` with only the files that are new or changed against the 4.0 staged tree `$S/release/RageRoom_v4.0_Real/Project` (by content hash), plus `START_HERE.txt` and the room contact sheet. No `.meta` files.
- [ ] **Step 2: Check** that every 4.0 path still exists in the 4.1 kit (no file deleted or renamed): `comm -23 <(cd 4.0/Project && find . -type f | sort) <(cd $K && find . -type f | sort)` prints nothing.
- [ ] **Step 3: Zip.** One zip if under ~400 MB; otherwise split by folder into parts under ~400 MB, each file in exactly one part.
- [ ] **Step 4: Prove it:** unzip 4.0's three parts into an empty folder, copy 4.1's `Project` over it, and run the full suite there. Expected: `<n> passed, 0 failed`, the same `n` as in `$K`. Delete that folder afterwards.
- [ ] **Step 5:** Checkpoint `7.2`.

---

## Final review

After Task 7.2's ledger line:
- Build the review package (the whole of `Scripts/Soft/`, every modified 4.0 file with its diff against `$S/checkpoints/p2-baseline.tgz`, the new tests, the content QA sheets and `soft_sounds.wav`).
- Dispatch one fresh reviewer on the most capable model with the package, this plan, the spec, this plan's Review Focus verbatim, and the ledger's `Ruling:` lines.
- Sort its findings as `superpowers:executing-plans` says: Critical and Important get one fix pass (each RED→GREEN, then the full suite); Minor goes to the ledger as deferred.
- Rebuild the package after the fix pass and repeat Task 7.2 Steps 2–4.
