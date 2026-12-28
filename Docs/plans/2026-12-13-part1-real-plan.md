# Rage Room 4.0 "Real" (Part 1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the 3.2 kit into 4.0 "Real" and ship it as one playable zip. 4.0 has:
- real models, with glued-piece breaking and blade cuts;
- 18 weapons, with throwing, rolling and picking things up;
- layered recorded sound;
- shards and splats on the safety visor;
- real-world physics values, cross-checked in Bullet;
- a photo-textured Neon Room where HERE replaces RAGE.

**Architecture:**
- **Content is data made offline.**
  - Blender turns each model into FBX files, `<item>.model.json` and `<item>.break.json`.
  - The recordings become WAV files and `sounds.json`.
  - Bullet produces settled poses and impulse tables.
  - The kit's editor tools turn that data into prefabs and the room.
- **At runtime, the core logic is plain C# that takes plain data**, unit-tested in the offline harness: the bond solver, the slicer, sound choice, visor hits, real-world forces and throw physics. Thin MonoBehaviours connect it to PhysX: collision events come in; bodies, forces and queries go out.
- **Every breakable is one glued graph**, and its pieces ride on pooled group bodies. 3.2's separate fragment and assembly paths become one path.

**Tech Stack:**
- Unity 6.3 LTS (6000.3.30f1), URP 17.3.0, kit C# at 9.0, uGUI with legacy `Text`, PhysX with the TGS solver.
- Offline:
  - the .NET 10 SDK and the kit's fake-Unity harness (`Tools/Verification`);
  - the Roslyn API audit;
  - Blender 4.x (`/usr/bin/blender`);
  - Python 3.13, run with `-I`, for downloads and audio;
  - Python 3.11 with pybullet 3.2.7 for the cross-check (MuJoCo if pybullet won't install).

**Spec:** `Docs/specs/2026-12-13-realism-upgrade-design.md`. Part 1's scope is section 6.20, item 1. Read sections 4, 6.1–6.3, 6.5–6.10 and 6.12–6.14, plus 6.20–6.21, before starting. In this plan, "§6.x" means a section of the spec.

## Global Constraints

- **Engine:** Unity 6.3 LTS (6000.3.30f1), URP 17.3, C#. "iOS is the target; the Windows editor is for testing."
- **Kit C#:**
  - stays at C# 9: no file-scoped namespaces and no global usings;
  - one MonoBehaviour or ScriptableObject per file, and the file name matches the class;
  - namespaces are `RageRoom` (runtime) and `RageRoom.EditorTools` (editor).
- **Assemblies:** runtime code (`RageRoom.Runtime`) never references `UnityEditor`; editor tools live in `Assets/_Project/Scripts/Editor`.
- **Units:** "SI units everywhere: 1 unit = 1 m, mass in kg, impulse in N·s". Breakable roots stay at scale (1,1,1).
- **Hot paths:**
  - no `Instantiate` or `Destroy` in gameplay hot paths: go through the pools;
  - `NonAlloc` query buffers grow when a query fills them;
  - no per-frame allocations.
- **Time:** only `TimeControl` writes `Time.timeScale` and `Time.fixedDeltaTime`.
- **Visual-only offsets** are applied in LateUpdate and removed before the next gameplay update.
- **Lights:** at most 4 lights reach any wall, floor or ceiling tile.
- **The harness stays out of the game:** nothing from `Tools/Verification` is copied into `Assets/`.
- **Unity objects:** never use `?.` or `??` on a `UnityEngine.Object`. Avoid `using System;` in files that use `Random` or `Object`.
- **Licences:**
  - Poly Haven: CC0.
  - Kenney *Impact Sounds*: CC0.
  - Meta *Oculus Audio Pack*: "CC BY 4.0, so the game must show a credit line". In Part 1 the credit line is in the weapon menu's Credits.
- **No "rage" the player can see:** "No player-visible text says 'rage'". HERE replaces RAGE, "painted in the same neon style". Internal names stay: the namespace, the folders and the *Tools → Rage Room* menu.
- **Other people's work:** nothing from the John Wick films beyond the neon-noir mood, and nothing from Angry Birds.
- **Budgets at High (§6.12):**
  - ≤ 600k visible triangles, ≤ 300 MB of texture memory on iPhone, ≤ 400 draw calls;
  - ≤ 200 intact breakables;
  - a cut takes ≤ 2 ms;
  - 24 audio voices and ≤ 30 MB of audio;
  - 250 awake rigidbodies, 80 new bodies per frame, 1,000 particles;
  - a physics step of 1/90 s.
- **Model budgets (§6.1):**
  - triangles: small items ≤ 5k, large ≤ 12k, weapons ≤ 5k;
  - collision shell: one convex hull of ≤ 255 polygons, or 2–6 convex parts;
  - textures at 2K, with 1K on iPhone for objects under 30 cm.
- **Delivery:**
  - one zip, split if over ~400 MB, with 3.2's layout and no `.meta` files;
  - the upgrade is a clean replace: delete `Assets/_Project` and `Assets/Models`, copy in the kit, reopen.
- **Physics engine:** Unity's PhysX only. Bullet (or MuJoCo) is a build-time check and never ships in the game. Rapier isn't used anywhere.
- **Downloads are untrusted:**
  - each goes in its own new directory;
  - scripts live elsewhere;
  - Python that reads them runs with `-I`;
  - requests use the User-Agent `rageroom-kit-builder/1.0` and carry no personal details.
- **Model identifiers:** none in any shipped file.

## Review Focus

1. **A scan that isn't watertight, or a cut that would leave a sliver.** The slicer refuses, the object stays whole, the blade does a chop instead, and nothing throws. Pinned by O08, O09 and O15 (Tasks 4.2 and 4.3).
2. **Many breaks in one frame**, such as the champagne tower collapsing or a sledgehammer into a shelf of plates:
   - at most 80 new bodies that frame;
   - the rest become dust;
   - no exceptions;
   - the pool is reused.

   Nothing is instantiated after loading, even when 30 identical coupes break. Pinned by N15 and N23 (Task 3.1) and W10 (Task 11.3).
3. **Opening the weapon menu mid-swing, during a hit-stop or slow motion, or while holding something.** Time drops to 10% and returns exactly, and the swing or hold either resumes or cancels cleanly. Pinned by Q08 (Task 8.5).
4. **Fast throws and lost ammo:**
   - a 24 m/s stone must not pass through a 4 mm pane;
   - stones that land out of reach must not leave the pouch empty for good;
   - thrown objects lying in the room are capped.

   Pinned by R05, R06 and R07 (Task 8.3).
5. **Partial content**, for example an interrupted download or a deleted folder:
   - menu 2 still builds the room and lists what's missing once;
   - missing recordings fall back to 3.2's synthesized sounds.

   Pinned by W05 (Task 11.1) and S15 (Task 9.4).

---

## Conventions for every task

- **Paths:**
  - `K=/tmp/claude-0/s/958879151111/scratchpad/RageRoomStarterKit`, the kit;
  - `S=/tmp/claude-0/s/958879151111/scratchpad`;
  - `Scripts/` means `$K/Assets/_Project/Scripts/`;
  - `Tests/` means `$K/Tools/Verification/Tests/`.
- **Running tests:**
  - one group: `cd $K && dotnet run --project Tools/Verification/Tests -- <ID or prefix>`;
  - the full suite: the same command with no filter.
  - A **checkpoint** means: the full suite prints `<n> passed, 0 failed`. The kit isn't a git repository and nothing is pushed, so checkpoints replace commits.
  - At each milestone's end, also run the API audit (both modes) and take a snapshot: `tar -czf $S/checkpoints/<milestone>.tgz -C $K --exclude='*/bin' --exclude='*/obj' --exclude=Assets/Models .`
- **Test style:** follow `Tests/Framework.cs`:
  - `[Test] static void <ID>_<Behaviour>()`;
  - `T.Check`, `T.Near` and `T.Note`;
  - `Room.Build()` / `Room.Play()` for in-scene tests.
- **Changing a 3.2 test:** put a one-line comment in the test giving the reason (the spec section). Delete a 3.2 test only where its task says so, and give the reason there too.
- **Missing Unity API in the stand-in:** add a minimal member in `Tools/Verification/Engine` or `EditorLib` that behaves as Unity's documentation says. The audit checks it at the milestone's end.
- **Python and Blender:**
  - Python scripts that read downloaded files run with `python3 -I`;
  - Blender scripts run with `blender -b --factory-startup --python <script> -- <args>`.

## File map

| Area | Create | Modify |
|---|---|---|
| Real physics | `Scripts/RealPhysics/` `RealMaterial`, `ContactPair`, `MaterialTable`, `MassProperties`, `RealForces`, `BodyClass`, `BodyAccuracy`, `WorldPhysicsSettings`, `RealBody`, `RealWorldPhysics`, `PairFriction`, `WetPatches`; `Scripts/Core/` `GraphicsLevel`, `LevelBudgets`; `Scripts/Editor/PhysicsProjectSettings.cs` | `Core/GameBootstrap`, `Feel/TimeControl`, `Destruction/ImpactSurface`, `Editor/RageRoomSetup` |
| Glue | `Scripts/Destruction/` `BreakGraph`, `BreakGraphJson`, `GlueParams`, `UnionFind`, `BondSolver`, `PieceGroup`, `BreakEvent`; `Scripts/Editor/BreakGraphImporter.cs` | `Destruction/` `Breakable`, `Fragment`, `FragmentSet`, `DebrisManager`, `ImpactInfo`, `BreakableMaterialProfile`; `Weapons/MeleeWeapon`; `Editor/` `TestRoomBuilder`, `BreakableBuilder`, `DefaultContent` |
| Blades | `Scripts/Weapons/` `BladeEdge`, `Blade`; `Scripts/Destruction/` `SliceMesh`, `MeshSlicer`, `CapTriangulator`, `MeshPool`, `CutRequest` | `Breakable`, `MeleeWeapon`, `SwingController` |
| Content | `Tools/ContentGen/blender/*`, `Tools/ContentGen/fetch/*`, `Assets/Models/{PolyHaven,Modelled}/**`, `Assets/_Project/Data/credits.json`; `Scripts/Editor/` `ModelManifest`, `ItemBuilder` | `Editor/BreakableBuilder` |
| Weapons and UI | `Scripts/Weapons/` `WeaponKind`, `WeaponDef`, `WeaponPhysics`, `Arsenal`, `ThrowPhysics`, `Pouch`, `ThrowController`, `ThrowablePool`, `Extinguisher`; `Scripts/Player/Grabber.cs`; `Scripts/UI/` `WeaponMenu`, `WeaponCard`, `CreditsPanel`; `Scripts/Core/Credits.cs`; `Scripts/Editor/` `WeaponCatalog`, `WeaponBuilder`, `WeaponMenuBuilder` | `Player/PlayerController`, `Weapons/` `SwingController`, `WeaponPickup`, `SwingButton`; `Feel/FeelSettings`; `Editor/TestRoomBuilder` |
| Sound | `Scripts/Audio/` `LayeredSound`, `SoundChoice`, `RollingSounds`; `Tools/ContentGen/audio/*`; `Assets/_Project/Audio/Recorded/**` | `Audio/ImpactAudio`, `Editor/AudioContent`, `Editor/DefaultContent` |
| Visor | `Scripts/FX/` `Visor`, `VisorHits`, `VisorItemKind`; `Assets/_Project/Shaders/VisorDrop.shader`; `Assets/_Project/Art/Visor/*` | `Editor/RoomLook` (opaque texture), `Editor/TestRoomBuilder` (camera rig) |
| Room | `Assets/_Project/Data/Rooms/` `NeonRoom.layout.json`, `ChampagneTower_{3,4,5}.json`; `Scripts/Editor/` `RoomLayout`, `TestRoomBuilder.Layout`, `ChampagneTower`, `EditorSettle`; `Scripts/Items/` `ScreenGlow`, `Printer`, `LeakingBottle`, `Puddle`, `DishwasherDoor` | `Editor/` `TestRoomBuilder`, `NeonRoom`, `RoomLook`; `Tools/ContentGen/make_textures.py`; delete `Editor/TestRoomBuilder.FreeModels.cs` (the layout replaces it) |
| Cross-check | `Tools/PhysicsCheck/*`, `Docs/PHYSICS_CHECKS.md` | — |
| Tests | `Tests/` `Tests_N_Glue`, `Tests_O_Cuts`, `Tests_P_Physics`, `Tests_Q_Weapons`, `Tests_R_Throw`, `Tests_S_Sound`, `Tests_V_Visor`, `Tests_W_Room`, `Tests_X_Calibration`, `Shapes`, `Graphs`, `Fixtures`, `ContentStandIns` (`.cs`) | `Framework.cs`; the 3.2 groups as each task lists; the stand-ins in `Engine/*.cs` and `EditorLib/Editor.cs` |
| Ship | `START_HERE.txt` (zip root) | `README.md`, `CLAUDE.md`, `CHANGELOG.md`, `Docs/` `DESTRUCTION_SYSTEM`, `AUDIO`, `BREAKABLE_MODELS`, `ROADMAP`; `RageRoomSetup.KitVersion` |

The milestones are ordered so that the suite is green at every checkpoint:
- the runtime moves to glued graphs first, while the 3.2 stand-in room is still there;
- the real content arrives next;
- the room switches over last.

---

## Milestone 0: Baseline

### Task 0.1: Baseline, snapshot and audit helper

**Files:**
- Create: `$S/plan_tools/audit.sh` (a scratch helper, not shipped).

- [ ] **Step 1:** Run the full suite. Expected: `109 passed, 0 failed`.
- [ ] **Step 2:** Take the baseline snapshot: `mkdir -p $S/checkpoints && tar -czf $S/checkpoints/m0-baseline-3.2.tgz -C $K --exclude='*/bin' --exclude='*/obj' .`
- [ ] **Step 3:** Write `audit.sh <urp|nourp>`.
  - It runs `dotnet run --project $K/Tools/Verification/ApiAudit -- --stubs $K/Tools/Verification/Engine --stubs $K/Tools/Verification/EditorLib --kit $K/Assets/_Project/Scripts --ref $S/ucsr30 --ref /home/user/unity-technologies/inputsystem/Packages/com.unity.inputsystem --ref /home/user/needle-mirror/com.unity.ugui`.
  - With `urp`, it adds `--define RAGEROOM_URP --ref /home/user/unity-technologies/graphics/Packages/com.unity.render-pipelines.universal --ref /home/user/unity-technologies/graphics/Packages/com.unity.render-pipelines.core`.
- [ ] **Step 4:** Run both modes. Expected: every symbol matched (878 with URP and 811 without, as for 3.2).

---

## Milestone 1: Real-world physics foundation (§6.13)

### Task 1.1: Materials and contact pairs

**Files:**
- Create: `Scripts/RealPhysics/RealMaterial.cs`, `ContactPair.cs`, `MaterialTable.cs`.
- Test: `Tests/Tests_P_Physics.cs`.

**Interfaces:**
- Produces:
  - `public enum RealMaterial { Concrete, Tile, Plywood, Pine, Oak, Glass, Porcelain, Terracotta, Marble, Sandstone, Steel, CastIron, Brass, Aluminium, ABS, HDPE, Polycarbonate, Fruit, Cake, Watermelon, Pumpkin, PapierMache, BowlingResin, Football, Baseball, Cardboard, Paper, Leather, Electronics }`.
  - `public struct ContactPair { public float staticFriction, dynamicFriction, bounce, rollingResistance; }`.
  - `public static class MaterialTable`, with:
    - `float Density(RealMaterial m)`;
    - `float BounceOnConcrete(RealMaterial m)`;
    - `ContactPair Pair(RealMaterial a, RealMaterial b)`;
    - `IReadOnlyList<RealMaterial> All`.

- [ ] **Step 1: Write the failing tests** P01–P03.

```csharp
// P01_Densities_MatchTheRealWorldTable (§6.13)
T.Near(MaterialTable.Density(RealMaterial.Glass), 2500f, 0.5f, "soda-lime glass");
// ... one line each: Porcelain 2400, Terracotta 1900, Marble 2700, Pine 500, Oak 750, Plywood 600, Sandstone 2300,
// Steel 7850, CastIron 7200, Brass 8500, Aluminium 2700, ABS 1050, HDPE 950, Polycarbonate 1200, Fruit 850, Cake 400,
// Watermelon 960, Pumpkin 900, PapierMache 400, BowlingResin 1200, Sand-filled Leather 1600
// P02_PairTable_IsSymmetric_AndInRealRanges
foreach (var a in MaterialTable.All) foreach (var b in MaterialTable.All) {
    var p = MaterialTable.Pair(a, b); var q = MaterialTable.Pair(b, a);
    T.Check(p.Equals(q), $"{a}/{b} symmetric");
    T.Check(p.dynamicFriction > 0f && p.dynamicFriction <= p.staticFriction && p.staticFriction <= 1.2f, $"{a}/{b} friction");
    T.Check(p.bounce >= 0f && p.bounce <= 0.9f && p.rollingResistance >= 0f && p.rollingResistance <= 0.1f, $"{a}/{b} bounce, rolling");
}
// P03_BounceAndRolling_MatchTheSpec
T.Near(MaterialTable.Pair(RealMaterial.Football, RealMaterial.Concrete).bounce, 0.80f, 0.05f, "football on concrete");
T.Near(MaterialTable.Pair(RealMaterial.Baseball, RealMaterial.Concrete).bounce, 0.52f, 0.03f, "baseball");
T.Near(MaterialTable.Pair(RealMaterial.Glass, RealMaterial.Concrete).rollingResistance, 0.005f, 1e-4f, "bottle rolling");
T.Near(MaterialTable.Pair(RealMaterial.BowlingResin, RealMaterial.Oak).rollingResistance, 0.01f, 1e-4f, "bowling on wood");
T.Near(MaterialTable.Pair(RealMaterial.Football, RealMaterial.Concrete).rollingResistance, 0.02f, 1e-4f, "football rolling");
T.Near(MaterialTable.Pair(RealMaterial.Watermelon, RealMaterial.Concrete).rollingResistance, 0.05f, 1e-4f, "fruit rolling");
// plus each §6.13 "bounce on concrete": glass 0.2-0.3, porcelain 0.2, terracotta 0.15, marble 0.3, wood 0.4,
// sandstone 0.3, metals 0.5, plastics 0.4, fruit 0.1, papier-mache 0.2, bowling on wood 0.2, leather bag 0.05
```

- [ ] **Step 2:** Run `-- P0`. Expected: the build fails because `MaterialTable` doesn't exist.
- [ ] **Step 3: Implement.**
  - Store per-material values in static arrays indexed by the enum: density, bounce on concrete (Concrete itself = 1.0), static and dynamic friction against concrete, and a base rolling resistance.
  - Explicit pairs come first. Write them as a static list of `(a, b, ContactPair)`, each with a source comment: Engineering ToolBox "Friction and Friction Coefficients" for dry pairs; sports-ball literature for the balls; §6.13 for the rolling values.
  - Pairs without an entry are combined:
    - friction = √(μa·μb);
    - bounce = min(ea, eb);
    - rolling = max(Crr_a, Crr_b).
- [ ] **Step 4:** Run `-- P0`. Expected: P01–P03 pass.
- [ ] **Step 5:** Checkpoint.

### Task 1.2: Mass, centre of mass and inertia from the mesh

**Files:**
- Create: `Scripts/RealPhysics/MassProperties.cs`, `Tests/Shapes.cs`.
- Test: `Tests_P_Physics.cs`.

**Interfaces:**
- Produces `[System.Serializable] public struct MassProperties`, with:
  - fields `public float mass, volume; public Vector3 centerOfMass, inertiaTensor; public Quaternion inertiaTensorRotation;`;
  - `static MassProperties FromMesh(Vector3[] vertices, int[] triangles, float density)`;
  - `static MassProperties Combine(IReadOnlyList<MassProperties> parts)`;
  - `MassProperties WithMass(float kg)`;
  - `float MomentAbout(Vector3 pivot, Vector3 axis)`;
  - `void ApplyTo(Rigidbody body)`.
- `Shapes`, a test helper: `Mesh Icosphere(float r, int subdivisions)`, `Mesh HollowSphere(float outer, float inner, int subdivisions)`, `Mesh Cylinder(float r, float h, int segments)`, `Mesh Box(Vector3 size)`, `Mesh Torus(float R, float r, int seg, int sides)`.

A design note. §6.13 says Blender computes these values. Here the editor computes them with this C# code when it builds each prefab, from the real meshes, and stores them on the prefab:
- breakables use their pieces, which are the hollowed real geometry, so "a bottle is a glass shell";
- weapons and other unfractured items use per-material mass parts (Task 5.1), so "a hammer's weight sits in its head".

Only cut halves are computed at runtime. The reason for the change: cut halves exist only at runtime and must use the same code as everything else. Blender's QA (Task 5.4) cross-checks the totals.

- [ ] **Step 1: Write the failing tests** P04–P08, at density 1000 unless stated.
  - **P04, solid sphere:** an icosphere with subdivision 4 and r = 0.1. Mass is within 1% of ρ·4/3·π·r³, and each principal moment is within 1.5% of 2/5·m·r².
  - **P05, thin shell:** outer radius 0.1, inner 0.095. Mass is within 1% of ρ·4/3·π·(R³−r³), and each moment is within 2% of 2/5·m·(R⁵−r⁵)/(R³−r³).
  - **P06, rod:** a cylinder 1 m long with r = 0.01, steel at 7850.
    - Mass is 2.466 kg ±1%.
    - `MomentAbout(end, perpendicular)` is m·(L²/3 + r²/4) ±1.5%.
  - **P07, offset rotated box:** 0.2 × 0.4 × 0.1 m, moved 0.3 m along x and rotated 30° about z.
    - The centre of mass is the offset (within 1 mm).
    - The sorted principal moments equal the box's m/12·(b²+c²) values (±1%).
    - The principal axes line up with the box's axes (|dot| ≥ 0.999).
  - **P08, `Combine`:** two touching 0.1 m cubes equal one 0.2 × 0.1 × 0.1 m box, in mass, centre of mass and moments (±1%).
- [ ] **Step 2:** Run `-- P0`. Expected: P04–P08 fail; `MassProperties` doesn't exist.
- [ ] **Step 3: Implement.**
  - Use Eberly's polyhedral mass properties: signed tetrahedra from the origin, the volume integrals, then the tensor about the centre of mass.
  - Diagonalize with Jacobi rotations (at most 32 sweeps, stopping at off-diagonal < 1e-9).
  - `Combine` uses the parallel-axis theorem on the full tensors, then diagonalizes.
  - `ApplyTo` sets `mass`, `centerOfMass`, `inertiaTensor` and `inertiaTensorRotation`.
- [ ] **Step 4:** Run `-- P0`. Expected: P04–P08 pass.
- [ ] **Step 5:** Checkpoint.

### Task 1.3: Air drag, rolling resistance and paper flutter

**Files:**
- Create: `Scripts/RealPhysics/RealForces.cs`.
- Test: `Tests_P_Physics.cs`.

**Interfaces:**
- Produces `public static class RealForces`, with:
  - `const float AirDensity = 1.2f`;
  - `Vector3 QuadraticDrag(Vector3 velocity, float dragCoefficient, float area)`;
  - `Vector3 RollingResistanceTorque(Vector3 angularVelocity, Vector3 contactNormal, float normalForce, float radius, float crr)`;
  - `Vector3 ClampToStop(Vector3 torque, Vector3 angularVelocity, float inertia, float dt)`;
  - `void ThinPlate(Vector3 velocity, Vector3 angularVelocity, Vector3 plateNormal, float area, float chord, out Vector3 force, out Vector3 torque)`.

- [ ] **Step 1: Write the failing tests.** Each test integrates with semi-implicit Euler at dt = 1/90.
  - **P09:**
    - a stone (0.4 kg, C_d 0.47, A 0.005 m²) reaches a terminal speed above 40 m/s;
    - a cardboard box (0.4 kg, C_d 1.05, A 0.16 m²) reaches one below 7 m/s;
    - drag at v = 0 is exactly zero.
  - **P10:** a bowling ball (6.4 kg, r 0.108, I = 0.38·m·r², C_rr 0.01) rolling without slipping at 7 m/s keeps between 97% and 99.5% of its speed after 10 m (§6.13: "loses only a few percent").
  - **P11:** `ClampToStop` never reverses the spin within one step, even when C_rr = 0.1 and ω = 0.01.
  - **P12:** an A4 sheet (0.21 × 0.297 m, 5 g, tilted 10°) released 1 m up:
    - takes more than 1.0 s to land (free fall takes 0.45 s);
    - drifts more than 0.1 m sideways;
    - never moves faster than 1.5 m/s;
    - produces no NaN.
- [ ] **Step 2:** Run `-- P09` through `-- P12`. Expected: fail.
- [ ] **Step 3: Implement.**
  - **Drag:** −½·ρ·C_d·A·|v|·v.
  - **Rolling resistance:** magnitude C_rr·N·r. It opposes the component of ω perpendicular to the contact normal, and `ClampToStop` caps it at I·|ω⊥|/dt.
  - **`ThinPlate`:** the quasi-steady model of Andersen, Pesavento and Wang (2005). Let α be the angle between v and the plate's plane.
    - drag = ½ρA|v|²·(0.1·cos²α + 2.0·sin²α), opposite v;
    - lift = ½ρA|v|²·1.0·sin2α, perpendicular to v, in the plane of v and the normal;
    - the centre of pressure sits 0.25·chord·cosα from the centre, along the chord, toward the leading edge; the torque is r_cp × F;
    - rotational damping is −0.1·ρ·A·chord²·ω.
- [ ] **Step 4:** Run. Expected: P09–P12 pass.
- [ ] **Step 5:** Checkpoint.

### Task 1.4: Accuracy settings, the TGS solver and level budgets

**Files:**
- Create: `Scripts/RealPhysics/BodyClass.cs`, `BodyAccuracy.cs`, `WorldPhysicsSettings.cs`; `Scripts/Core/GraphicsLevel.cs`, `LevelBudgets.cs`; `Scripts/Editor/PhysicsProjectSettings.cs`.
- Modify:
  - `Scripts/Core/GameBootstrap.cs` (call `WorldPhysicsSettings.Apply()`);
  - `Scripts/Feel/TimeControl.cs` (add `SetBaseFixedStep`);
  - `Scripts/Editor/RageRoomSetup.cs` (call `PhysicsProjectSettings.EnsureTemporalGaussSeidel()`).
- Stand-ins:
  - `Rigidbody.solverVelocityIterations` and `sleepThreshold`;
  - `Physics.defaultMaxAngularSpeed`, `bounceThreshold` and `sleepThreshold`;
  - `Collider.contactOffset`;
  - a fake `ProjectSettings/DynamicsManager.asset` object with an int `m_SolverType` that `SerializedObject` can find. Unity's own inspector uses that name (`Modules/PhysicsEditor/PhysicsManagerInspector.cs`, line 554).
- Test: `Tests_P_Physics.cs`.

**Interfaces:**
- Produces:
  - `public enum BodyClass { Default, Stacked, SmallDebris }`;
  - `BodyAccuracy.Apply(Rigidbody body, BodyClass c)`;
  - `BodyAccuracy.ApplyContactOffset(Collider c, float objectSize)`: 5 mm under 0.3 m;
  - `WorldPhysicsSettings`: `const float MaxAngularSpeed = 100f, BounceThreshold = 0.5f, SleepThreshold = 0.001f` and `static void Apply()`;
  - `public enum GraphicsLevel { Low, Medium, High, Ultra }`;
  - `LevelBudgets`: `static GraphicsLevel Current { get; internal set; } = High`, plus properties `AwakeBodies`, `NewBodiesPerFrame`, `Particles`, `ChampagneTiers`, `PhysicsStep`, `EffectsDensity`, `VisorRefraction` and `PooledSetsPerPrefab`. The last isn't in §6.12's table: it's the builder's addition for Task 3.1, at 8/12/16/24;
  - `TimeControl.SetBaseFixedStep(float seconds)`;
  - `PhysicsProjectSettings.EnsureTemporalGaussSeidel()`, which returns `bool changed`.

- [ ] **Step 1: Write the failing tests.**
  - **P13:**
    - `Stacked` gives 12 position and 4 velocity solver iterations; `Default` gives 8/2; `SmallDebris` gives 4/1;
    - `SmallDebris` uses `ContinuousSpeculative` collision detection;
    - every class gets `maxAngularVelocity` 100;
    - a 20 cm item's colliders get `contactOffset` 0.005.
  - **P14:** after `Room.Build(); Room.Play()`:
    - `Physics.defaultMaxAngularSpeed` is 100, `bounceThreshold` 0.5 and `sleepThreshold` 0.001;
    - `TimeControl.BaseFixedDeltaTime` is 1/90 ±1e-6;
    - `LevelBudgets.Current` is High.
  - **P15:** `LevelBudgets` equals the §6.12 table for each level:
    - awake bodies 120/180/250/400;
    - new bodies per frame 40/60/80/120;
    - particles 300/600/1000/2000;
    - champagne tiers 3/4/4/5;
    - physics step 1/50, 1/60, 1/90 and 1/120;
    - effects density 0.5/0.75/1/1;
    - visor refraction off/on/on/on;
    - pooled sets per prefab 8/12/16/24.
  - **P16:**
    - Setup sets `m_SolverType` to 1 and logs a line containing "Temporal Gauss-Seidel";
    - a second run changes nothing and logs nothing;
    - with the property missing, Setup logs one warning (not an error) and carries on.
- [ ] **Step 2:** Run `-- P1`. Expected: fail.
- [ ] **Step 3: Implement** with the values above.
  - `WorldPhysicsSettings.Apply()` runs in `GameBootstrap.Initialize` and calls `TimeControl.SetBaseFixedStep(LevelBudgets.PhysicsStep)`.
- [ ] **Step 4:** Run `-- P1`, then the full suite.
  - If a 3.2 test moves because the step changed from 1/50 to 1/90, change only the tolerance it states, with the reason "§6.12 physics step 1/90".
- [ ] **Step 5:** Checkpoint.

### Task 1.5: Per-pair friction, wet patches, and drag and rolling at runtime

**Files:**
- Create: `Scripts/RealPhysics/RealBody.cs`, `RealWorldPhysics.cs`, `PairFriction.cs`, `WetPatches.cs`.
- Modify: `Scripts/Destruction/ImpactSurface.cs` (add `public RealMaterial material = RealMaterial.Concrete;`).
- Stand-ins:
  - `Physics.ContactModifyEvent` and `Physics.ContactModifyEventCCD` (each an `event System.Action<PhysicsScene, NativeArray<ModifiableContactPair>>`);
  - `PhysicsMaterial` (`staticFriction`, `dynamicFriction`, `bounciness`, `frictionCombine`, `bounceCombine`), if the stand-in lacks any of them;
  - `PhysicsScene`;
  - `Unity.Collections.NativeArray<T>` (indexer, `Length`);
  - `ModifiableContactPair` (`colliderInstanceID`, `otherColliderInstanceID`, `contactCount`, `GetPoint(i)`, `GetNormal(i)`, `SetStaticFriction(i,f)`, `SetDynamicFriction(i,f)`, `SetBounciness(i,f)`);
  - `Collider.hasModifiableContacts`;
  - `Sim.RaiseContactModify(...)`, a test hook.
- Test: `Tests_P_Physics.cs`.

**Interfaces:**
- Produces:
  - `RealBody` (MonoBehaviour), with public fields `RealMaterial material; BodyClass bodyClass; MassProperties massProperties; bool rolls; float rollRadius; float dragCoefficient; float dragArea; bool flutters; float plateChord; bool startAsleep;` and `Rigidbody Body { get; }`. In Awake, a `massProperties` with mass > 0 is applied to the body with `ApplyTo`.
  - `RealWorldPhysics` (an auto-created singleton like `DebrisManager`), with:
    - `static RealWorldPhysics Instance`;
    - `int ActiveCount`;
    - `internal void ReportRollingContact(RealBody b, Vector3 normal, float normalForce, RealMaterial surface)`.
  - `PairFriction` (static), with:
    - `bool Enabled`;
    - `void Register(Collider c, RealMaterial m)` and `void Unregister(Collider c)`;
    - `bool TryGetMaterial(int colliderId, out RealMaterial m)`;
    - `void Modify(ref ModifiableContactPair pair)`;
    - `internal void Install()`, which subscribes to both `ContactModifyEvent` and `ContactModifyEventCCD`, so fast thrown things get pair friction too.
  - `MaterialTable.PhysicsMaterialFor(RealMaterial m)`: a cached runtime `PhysicsMaterial` with the material's friction and bounce against concrete, friction combine `Average` and bounce combine `Minimum`. `RealBody` gives it to each of its colliders in Awake. This is the fallback §6.13 asks for: with contact modification off, the per-material values still apply.
  - `WetPatches` (static), with:
    - `int Add(Vector3 centre, float radius)`;
    - `void SetRadius(int id, float radius)`;
    - `float FrictionScale(Vector3 point)` (`WetScale = 0.35f`);
    - `void Clear()`.

- [ ] **Step 1: Write the failing tests.**
  - **P17:** a glass bottle's collider is registered as Glass, the floor surface is Concrete, and the contact pair is raised. Each contact gets `Pair(Glass, Concrete)`'s friction and bounce.
  - **P18:**
    - two unregistered colliders are left untouched;
    - with `Enabled = false`, no contact is changed, and every `RealBody` collider still carries `PhysicsMaterialFor(material)`;
    - `hasModifiableContacts` is true only on registered (dynamic breakable) colliders;
    - a CCD contact pair raised through `ContactModifyEventCCD` gets the pair values too.
  - **P19:** a contact point inside a wet patch gets 0.35× the friction; one outside gets the normal value. Growing the patch takes in a point it didn't cover before.
  - **P20:**
    - every `RealBody`'s Rigidbody has `linearDamping` 0, because drag comes only from `RealForces` (§6.13: "Everything else has zero linear damping");
    - a body with `dragArea` 0 gets no drag force;
    - a body with `dragArea` > 0 gets `QuadraticDrag`;
    - rolling torque is applied only in a step where `ReportRollingContact` ran for that body.
  - **P21:**
    - a body with `startAsleep` is asleep after Start (`IsSleeping()`);
    - a body whose `massProperties` are set gets exactly that mass, centre of mass and inertia on its Rigidbody.
- [ ] **Step 2:** Run `-- P1` and `-- P2`. Expected: fail.
- [ ] **Step 3: Implement.**
  - `RealBody` registers in OnEnable and unregisters in OnDisable. A body with `rolls` reports contacts from `OnCollisionStay`, using the normal force from `impulse / fixedDeltaTime`.
  - `RealWorldPhysics.FixedUpdate` loops over the registered bodies in a list, with no LINQ and no allocations.
  - **Thread rule for `PairFriction`:** the registry is written only on the main thread, outside `Physics.Simulate`. `Modify` only reads it, because `ContactModifyEvent` may run on worker threads. Write this rule in a comment.
  - `ImpactSurface.material` feeds the static scenery into the registry.
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes. Expected: every new symbol matches (`ContactModifyEvent`, `ModifiableContactPair`, `solverVelocityIterations`, `defaultMaxAngularSpeed`, `bounceThreshold`, `contactOffset` and `hasModifiableContacts`). Snapshot `m1-physics`.

---

## Milestone 2: The glue solver, pure C# (§6.2)

### Task 2.1: `BreakGraph` and its JSON

**Files:**
- Create: `Scripts/Destruction/BreakGraph.cs`, `BreakGraphJson.cs`, `GlueParams.cs`.
- Stand-ins: `UnityEngine.JsonUtility` with `FromJson<T>` and `ToJson`, following Unity's rules (public or `[SerializeField]` fields, `[Serializable]` classes, Vector3 written as `{"x","y","z"}`, arrays, no dictionaries), and `TextAsset`.
- Test: `Tests/Tests_N_Glue.cs`, plus fixtures `Tests/Fixtures/cube8.break.json`, `bad_index.break.json` and `disconnected.break.json`.

**The `<item>.break.json` format (version 1).** It's written by Task 5.1. Coordinates are in Unity axes, in metres, relative to the item's pivot. Piece `i` is the mesh named `<item>_piece_<i:000>` in `<item>_Fractured.fbx`.

```json
{ "version": 1, "name": "wine_bottle_a", "material": "Glass",
  "size": {"x": 0.08, "y": 0.30, "z": 0.08},
  "pieces": [ {"name": "wine_bottle_a_piece_000", "centroid": {"x":0,"y":0.02,"z":0}, "volume": 1.2e-5,
               "chunk": 0, "anchor": false, "material": ""} ],
  "bonds":  [ {"a": 0, "b": 1, "area": 3.1e-5, "centroid": {"x":0,"y":0.03,"z":0.01},
               "normal": {"x":0,"y":1,"z":0}, "between": false} ] }
```

**Interfaces:**
- Produces:
  - `public sealed class BreakGraph : ScriptableObject`, with:
    - `[Serializable] struct Piece { string name; Vector3 centroid; float volume; float massFraction; int chunk; bool anchor; RealMaterial material; bool hasMaterial; }`;
    - `[Serializable] struct Bond { int a, b; float area; Vector3 centroid, normal; bool betweenChunks; }`;
    - `Piece[] pieces; Bond[] bonds; Vector3 size;`;
    - `float TotalVolume`;
    - `internal IReadOnlyList<int> BondsOf(int piece)`, built on first use.
  - `BreakGraphJson`:
    - `static bool TryRead(string json, BreakGraph into, out string error)`;
    - `static string Validate(BreakGraph g)`, which returns null when the graph is fine.
    - Mass fractions are computed when the file is read: volume × density, normalised. A piece's density comes from its own `material` when it has one, and from the item's material otherwise.
  - `public struct GlueParams { float strength, falloff, crackShare, betweenChunkFactor, noEffectFraction, dustVolume, glassBondFactor; static GlueParams From(BreakableMaterialProfile p, float strengthMultiplier = 1f); }`. `strengthMultiplier` is 3.2's per-`Breakable` field, kept: it scales `strength`.

- [ ] **Step 1: Write the failing test** N01.
  - `cube8` (2 × 2 × 2 cells of a 0.2 m cube):
    - reads with 8 pieces and 12 bonds;
    - mass fractions add up to 1 ±1e-4;
    - bond areas are 0.01 m² each;
    - `Validate` returns null.
  - `bad_index` gives an error naming "bond 3: piece 9 out of range".
  - `disconnected` gives an error naming "not connected".
- [ ] **Step 2:** Run `-- N01`. Expected: fail.
- [ ] **Step 3: Implement.**
  - DTO classes nested in `BreakGraphJson`.
  - `Validate` checks:
    - indices are in range;
    - a ≠ b;
    - no pair appears twice;
    - volumes and areas are > 0;
    - mass fractions add up to 1 ±0.02;
    - the graph is connected (union-find).
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 2.2: `BondSolver`: capacity, load, damage and crack growth

**Files:**
- Create: `Scripts/Destruction/UnionFind.cs`, `BondSolver.cs`; `Tests/Graphs.cs`.
- Modify: `Scripts/Destruction/BreakableMaterialProfile.cs`. Add a `[Header("Glue")]` section with:
  - `bondStrength` (N·s per m² of bond area);
  - `loadFalloff` (λ, metres);
  - `crackShare`;
  - `betweenChunkFactor = 0.6f`;
  - `noEffectFraction = 0.1f`;
  - `dustVolume` (m³);
  - `glassBondFactor = 0.3f`.

  Also add `[Header("Blades")] cutResistance`, in J/m², where `float.PositiveInfinity` means it can't be cut (used in Milestone 4).
- Test: `Tests_N_Glue.cs`.

**Interfaces:**
- Produces:
  - `public sealed class UnionFind { UnionFind(int n); int Find(int i); bool Union(int a, int b); void Reset(int n); }`.
  - `public sealed class BondSolver`, with:
    - `BondSolver(BreakGraph g, GlueParams glue)`;
    - `float Capacity(int bond)`, `float Health(int bond)`, `bool IsBroken(int bond)`;
    - `int BrokenBonds`;
    - `float Damage01`, the capacity-weighted share broken;
    - `HitOutcome ApplyHit(Vector3 localPoint, float impulse, float contactRadius)`;
    - `void Reset()`.
  - `public struct HitOutcome { int bondsBroken, groupsBefore, groupsAfter; BreakKind kind; }`.
  - `public enum BreakKind { None, Crack, Chip, Split, Shatter }`.
  - `Graphs` (tests): `BreakGraph Grid(int nx, int ny, int nz, Vector3 size, Vector3Int chunkCells)` with face bonds and chunk ids, and `BreakGraph Pane(float w, float h, float t, int nx, int ny)`.

**The algorithm.** The spec fixes the shape; this pins the formulas.
1. **Capacity:** capacity_b = strength × area_b × (betweenChunks ? 0.6 : 1) × (either piece Glass inside a non-glass item ? glassBondFactor : 1).
2. **Load:** load_b = J · k · exp(−d_b² / (λ² + r_c²)), with k = λ² / (λ² + r_c²). Here d_b is the distance from the hit point to the bond's centroid and r_c is the contact radius. For a point contact this is §6.2's J·exp(−(d/λ)²). A wide contact, such as the frying pan's face, spreads the same impulse lower and wider (§6.5).
3. **The floor:** a load_b below `noEffectFraction` × capacity_b does nothing.
4. **Damage:** health_b −= load_b / capacity_b. The bond breaks at ≤ 0, and the damage stays.
5. **Crack growth:** up to 3 rounds. Each bond broken in the previous round passes `crackShare` × load_b to its unbroken neighbours k (bonds sharing a piece with b).
   - Each neighbour's weight is w_k = 0.1 + max(0, û·v̂)², where û = unit(centroid_b − p) and v̂ = unit(centroid_k − centroid_b).
   - Neighbour k gets crackShare·load_b·w_k/Σw. Steps 3 and 4 apply to it.
6. **Groups:** union-find over the unbroken bonds, recomputed only when a bond broke.

- [ ] **Step 1: Write the failing tests** N03–N09. They use `Graphs` with GlueParams {strength 1e4, λ 0.05, crackShare 0.5}, unless stated.
  - **N03:** a between-chunk bond's capacity is 0.6× a within-chunk bond of the same area.
  - **N04:** the load at d = λ is J·e⁻¹ (±1e-4, read from the health drop).
  - **N05:** 100 hits at 9% of capacity leave every bond's health at exactly 1.
  - **N06:** three hits at 40% of capacity break the bond on the third hit and not before.
  - **N07:** the same J with r_c = 0.05 breaks fewer bonds than with r_c = 0.005.
  - **N08:** on a 20 × 12 pane hit at its centre, glass (crackShare 0.5, λ 0.06) breaks more bonds than wood (0.2, λ 0.03) for the same J. The broken bonds' centroids are longer than they are wide: PCA ratio ≥ 2.
  - **N09:** on a 72-piece graph, 1,000 hits average under 0.5 ms each in the harness. After the first hit, `GC.GetAllocatedBytesForCurrentThread` doesn't grow.
- [ ] **Step 2:** Run `-- N0`. Expected: fail.
- [ ] **Step 3: Implement.** Use preallocated arrays and lists for the frontier, and no LINQ.
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 2.3: Groups, momentum shares, anchors, dust and kinds

**Files:**
- Modify: `Scripts/Destruction/BondSolver.cs`.
- Test: `Tests_N_Glue.cs`.

**Interfaces:**
- Produces on `BondSolver`:
  - `int GroupCount`;
  - `int GroupOf(int piece)`;
  - `void CollectGroups(List<PieceGroupInfo> into)`, sorted heaviest first;
  - `float GroupShare(int group, Vector3 localPoint, float contactRadius)`.
- `public sealed class PieceGroupInfo { int id; List<int> pieces; float massFraction, volume; Vector3 centroid; bool anchored; bool dust; }`, pooled inside the solver.
- How the kind is chosen, checking in this order:
  1. None: no bond broke.
  2. Crack: bonds broke, but the group count didn't change.
  3. Chip: the new groups together hold under 10% of the volume, however many there are. Five tiny chips off a bust are still a chip.
  4. Shatter: 4 or more new groups, or the largest remaining group holds under 50%.
  5. Split: anything else.
- A group's share is Σ over its pieces of f_i·m_i, where f_i = k·exp(−d_i²/(λ²+r_c²)). The shares therefore add up to at most 1 (§6.2.6).
- A group is `dust` when its volume is under `dustVolume`. A group is anchored when it holds any `anchor` piece.

- [ ] **Step 1: Write the failing tests** N10–N14.
  - **N10:** cutting a 4 × 1 × 1 grid between cells 3 and 4 gives 2 groups. The heavier comes first.
  - **N11:** the shares add up to ≤ 1. With equal masses, the group nearer the hit gets the larger share.
  - **N12:** on a wall grid whose back row is anchors, the remaining group is anchored and a broken-off group isn't.
  - **N13:** a group under `dustVolume` is flagged dust.
  - **N14:** each of the five kinds comes from the right outcome. Five chips holding 5% of the volume together count as a Chip, not a Shatter.
- [ ] **Step 2:** Run `-- N1`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint, then snapshot `m2-glue`.

---

## Milestone 3: One runtime path for everything that breaks (§6.2 Rendering)

### Task 3.1: Group bodies, and budgets in `DebrisManager`

**Files:**
- Create: `Scripts/Destruction/PieceGroup.cs`.
- Modify:
  - `Fragment.cs`: drop `[RequireComponent(typeof(Rigidbody))]`. Add `PieceIndex` and `[SerializeField] MassProperties localMass`. `Body` becomes `PieceCollider.attachedRigidbody`.
  - `FragmentSet.cs`: holds the pieces, the `BreakGraph` and each piece's mass properties. Add `internal void ActivateAsPieces(Transform source)` and `internal void ReturnPieces()`.
  - `DebrisManager.cs`.
- Test: `Tests_N_Glue.cs`, and `Tests_D_Debris.cs` updated.

**Interfaces:**
- Produces:
  - `public class PieceGroup : MonoBehaviour` (`RequireComponent(Rigidbody)`), with:
    - `Breakable Owner`, `int GroupId`, `Rigidbody Body`;
    - `internal void Assign(Breakable owner, int groupId, MassProperties props, BodyClass cls)`;
    - `internal void Release()`.
  - On `DebrisManager`:
    - `PieceGroup SpawnGroup(Breakable owner, int groupId, MassProperties props, BodyClass cls)`, which returns null once this frame's cap is reached;
    - `int LiveCount`, the live group bodies;
    - `int NewBodiesThisFrame`;
    - `void Dust(Vector3 point, BreakableMaterialProfile profile, float volume)`;
    - `WakeAround(Bounds)`, kept.
  - The budgets come from `LevelBudgets.AwakeBodies` and `NewBodiesPerFrame`. They replace 3.2's `maxLiveFragments` field, which becomes a read-only property returning `AwakeBodies`.
  - The group body's mass floor is max(profile.minFragmentMass, 0.005 kg). That's about 1:1000 against the 6.4 kg bowling ball, the heaviest thing that regularly rolls over shards (§6.13).
- **Which group keeps the object's own body** (§6.2: "the heaviest keeps the body"):
  - The anchored group keeps it if there is one, and stays kinematic. Otherwise the heaviest group keeps it.
  - Its pieces go under the `Breakable`'s own transform, and its Rigidbody takes the group's mass properties. Joints, `RealBody` and references to `Breakable.Body` stay valid.
  - Every other group gets a pooled `PieceGroup`. Only those count as new bodies.
- **Pools: nothing is instantiated after loading.**
  - Each fractured prefab pools as many sets as it has instances in the scene, up to `LevelBudgets.PooledSetsPerPrefab`. That's 16 at High, so 30 coupes share 16 sets.
  - Sets are prewarmed after load, `prewarmPerFrame` at a time, nearest to the player first.
  - When a prefab's pool is empty at break time, its oldest live set is recycled, and that set's pieces shrink away over 0.2 s.
  - This replaces 3.2's `maxPooledPerPrefab = 6` with its instantiate-when-empty fallback. With 30 identical coupes, that fallback would instantiate a 44-piece prefab in the middle of the tower's collapse.

- [ ] **Step 1: Write the failing tests.**
  - **N15:** break 30 fixture breakables in one frame.
    - At most 80 `PieceGroup` bodies are taken that frame. Groups that keep their object's body don't count.
    - Every group over the cap becomes dust: `Dust` is called with the right volume.
    - No exception is thrown.
    - After the prewarm, the totals of `PieceGroup` and `FragmentSet` objects never change: nothing is created or destroyed.
  - **N16:** the live groups never exceed `AwakeBodies`. The oldest shrink away first.
  - **N23:** 30 breakables share one fractured prefab, and `PooledSetsPerPrefab` is 16.
    - 16 sets are prewarmed.
    - Breaking all 30 over 2 s instantiates nothing.
    - When the 17th breaks, the first set's pieces shrink away.
    - No more than 16 sets are ever live.

  Update D01–D07 to groups, each with the reason "§6.2: pieces ride on group bodies":
  - D01's budget becomes `LevelBudgets.AwakeBodies`;
  - D02 sets a small budget and checks it per group;
  - D03's fresh-to-debris layer handoff applies per group;
  - D04 freezes and thaws groups;
  - D05's lifetimes apply per group;
  - D06 checks momentum: Σ group momenta = the body's momentum + the share of J;
  - D07 runs `WakeAround` over groups.

  Also update I01 (the debug HUD): "debris N/M" counts live `PieceGroup` bodies against `AwakeBodies`.
- [ ] **Step 2:** Run `-- N1`, `-- N23`, `-- D0` and `-- I01`. Expected: fail.
- [ ] **Step 3: Implement.**
  - Groups are pooled: Prewarm creates `PieceGroup` objects under the manager.
  - Pieces are re-parented under their group's body, so their child colliders make a compound collider.
  - The 3.2 rules carry over per group: freezing on static ground and thawing on contact, the `DebrisFresh` → `Debris` handoff, and the oldest-first shrink.
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 3.2: `Breakable` on the glue path, its events and `Breakable.Of`

**Files:**
- Create: `Scripts/Destruction/BreakEvent.cs`.
- Modify: `Breakable.cs`, `ImpactInfo.cs` (add `public float contactRadius;`), `Weapons/MeleeWeapon.cs` (find targets with `Breakable.Of`; `MeleeHit.broke` means a separation).
- Test: `Tests_N_Glue.cs`.

**Interfaces:**
- Consumes: `BondSolver`, `PieceGroup`, `DebrisManager.SpawnGroup`, `MassProperties.Combine`.
- Produces on `Breakable`:
  - `public BreakGraph graph;`
  - `BondSolver Solver { get; }`
  - `event System.Action<Breakable, BreakEvent> Separated;`
  - `static event System.Action<Breakable, BreakEvent> AnySeparated;`
  - `static Breakable Of(Collider c)`: checks the attached body's `PieceGroup.Owner` first, then `GetComponentInParent<Breakable>`.
  - Kept from 3.2: `ApplyImpact`, `Break`, `ResetToStart`, `Damaged`, `Broken`, `Body`, `Mass`, `Threshold`, `Integrity` and `strengthMultiplier`. `Threshold` and `Integrity` keep their 3.2 values, which `ImpactFeel` uses to weigh hits.
  - `Damage01` = `Solver.Damage01`, where a bond counts by how much health it has lost, so repeated taps show. `Damage` = `Damage01 × Integrity`, which keeps 3.2's identity `Damage01 = Damage / Integrity`.
  - `IsBroken` turns true at the first Split or Shatter, or once the body-keeping group holds under 50% of the volume. `Broken` fires at that moment. A Crack or a Chip fires `Damaged` and `Separated` but doesn't count as broken. That's what 3.2's tests mean by broken, and Part 3's bill needs the same line: "25% once on the first crack and the rest on breaking".
- `public struct BreakEvent { Vector3 point; Vector3 impulse; BreakKind kind; int newGroups; float separatedVolume; BreakableMaterialProfile profile; ImpactSource source; List<PieceGroup> newGroupBodies; }`. The list is valid only during the callback.

- [ ] **Step 1: Write the failing tests** N17–N22, on fixture breakables from `Tests/Fixtures.cs` (`MakeGridBreakable(name, size, cells, profile)`).
  - **N17:** at the first separation, each piece's world pose equals its pose in the intact object (≤ 1e-4 m and ≤ 0.01°). The intact renderer and collider are off. The group masses add up to the object's mass ±1%.
  - **N18:**
    - the pieces in one group share one Rigidbody, whose mass and centre of mass equal `Combine` of those pieces;
    - the heaviest group stays on the `Breakable`'s own Rigidbody, or the anchored group when there is one;
    - a chip leaves `IsBroken` false, and a split sets it and fires `Broken` once.
  - **N19:** hitting a group again splits it further, through the owner's solver.
  - **N20:** `ResetToStart`:
    - makes the object whole at its start pose;
    - heals every bond;
    - leaves no live groups;
    - returns the pieces to the pool.
  - **N21:**
    - for a weapon hit, Σ|Δp_g| ≤ |J| and the group nearest the hit gets the largest share;
    - for a collision break, each group keeps the body's velocity at its centroid (v + ω × r), plus `impactSplash` along the surface. That's 3.2's splash, kept so that falls still spray.
  - **N22:** `Breakable.Of` finds the owner from the intact collider, from a piece collider under a group, and from the group body's collider.
- [ ] **Step 2:** Run `-- N1` and `-- N2`. Expected: fail.
- [ ] **Step 3: Implement.**
  - `ApplyImpact` calls `Solver.ApplyHit(local point, |damageImpulse|, contactRadius)`.
  - On the first group change, call `FragmentSet.ActivateAsPieces`. The body-keeping group (Task 3.1) stays on the object's own Rigidbody. Then call `SpawnGroup` once for every other non-dust group, heaviest first.
  - Groups that aren't anchored become dynamic. Anchored groups become kinematic.
  - For weapon hits, Δp_g = J·share at the point nearest the hit. Collision breaks follow N21.
  - Then fire `Separated` and `AnySeparated`.
  - `Damaged` fires whenever a bond takes damage; `Broken` fires once.
  - `PieceGroup.OnCollisionEnter` sends collision impacts to `Owner.ApplyImpact` with `ImpactSource.Environment`, 3.2's value for non-weapon impacts.
  - Laminated glass (`BreakMode.CrackOnly`) keeps 3.2's crack-decal path. A crack in a single-group pane or screen spawns `crackDecalPrefab` at the hit point.
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 3.3: Stand-ins and the builder make glue graphs, and 3.2's behaviour holds

**Files:**
- Create: `Scripts/Editor/BreakGraphImporter.cs`, with `internal static BreakGraph EnsureGraph(string jsonPath, string assetPath, out string error)`.
- Modify:
  - `Editor/TestRoomBuilder.cs`: `GridFracture` also writes a grid `BreakGraph` with face bonds and chunks of 2 × 2 × 2 cells into `Generated/Fractured`;
  - `Editor/BreakableBuilder.cs`: with no JSON, it builds a proximity graph. Pieces whose bounds touch within 2 mm are bonded, with the area of their bounds' shared face;
  - `Editor/DefaultContent.cs`: each preset gets glue values;
  - tests A02, H01 and H03: the built prefab now includes its graph. H08 (the metal bin's handles fly off) and H09 (the ceiling lamp hangs until it breaks) must pass unchanged.
- Test: the whole suite.

**Starting glue values per preset.**

| Preset | λ (m) | crack share |
|---|---|---|
| Glass, Laminated_Glass | 0.06 | 0.5 |
| Ceramic, Porcelain_Heavy, Terracotta | 0.05 | 0.35 |
| Wood_Light, Wood_Heavy | 0.03 | 0.2 |
| Electronics | 0.04 | 0.3 |
| Metal | 0.03 | 0.1 |

`bondStrength` is tuned in Step 3.

- [ ] **Step 1: Update the tests.**
  - **A02:** every fractured prefab has a graph. Its piece count equals the fragment count, and `Validate` returns null.
  - **H tests:** the builder output includes the graph asset (reason: §6.2).
- [ ] **Step 2:** Run the full suite. Expected: the A02 and H changes fail, and several B, C, D and K tests fail until the strengths are tuned.
- [ ] **Step 3: Implement and tune.**
  - Implement the importer and the grid and proximity graphs.
  - Tune each preset's `bondStrength` until 3.2's behaviour tests pass unchanged in meaning:
    - B01: a tap tips the bottle over, and a full swing shatters it;
    - B02: the bat bounces off the toilet without damaging it, and the sledgehammer breaks it in 2–3 blows;
    - B04: the windshield cracks and never shatters;
    - B06: the mirror's pieces come loose;
    - B07: the keyboard's keys fly;
    - B08: a deep pile of debris doesn't hide what you swing at;
    - C01–C06: drops, throws, bumps and crushing;
    - F03: breaking plays the sounds and effects;
    - K07.
  - Write each final value into `DefaultContent` with a one-line comment saying which test sets it.
- [ ] **Step 4:** Run the full suite. Expected: all pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes and snapshot `m3-runtime`.

---

## Milestone 4: Blade cuts (§6.3)

### Task 4.1: The edge test and the energy check

**Files:**
- Create: `Scripts/Weapons/BladeEdge.cs`.
- Modify: `Editor/DefaultContent.cs` (each preset's `cutResistance`).
- Test: `Tests/Tests_O_Cuts.cs`.

**Interfaces:**
- Produces `public static class BladeEdge`, with:
  - `const float MinEdgeSpeed = 6f, MaxEdgeAngle = 35f`;
  - `static bool IsEdgeHit(Vector3 edgeDirection, Vector3 bladeAxis, Vector3 contactVelocity, out float edgeSpeed)`. It removes the velocity along the blade, then tests the angle to the edge direction and the remaining speed;
  - `static bool CutsThrough(float effectiveMass, float speed, float cutResistance, float sectionArea, out float energyLeft)`: E = ½·m_eff·v² ≥ cutResistance × area.
- `cutResistance` in J/m², checked by Task 7.2:

| Material | J/m² |
|---|---|
| Cake | 300 |
| Fruit | 1,500 |
| Watermelon | 2,000 |
| Pumpkin | 6,000 |
| Cardboard | 2,000 |
| Plastic | 10,000 |
| Wood_Light | 60,000 |
| Wood_Heavy | 100,000 |
| Glass, ceramic, stone, metal and electronics casings | ∞ |

- [ ] **Step 1: Write the failing tests** O01–O04.
  - **O01:** the edge leading at 30° and 8 m/s counts; 40° doesn't; 30° at 5 m/s doesn't; speed along the blade is ignored.
  - **O02:** the flat of the blade leading isn't an edge hit.
  - **O03:**
    - a katana with m_eff 0.5 kg at 25 m/s cuts a 0.045 m² watermelon section;
    - a kitchen knife with m_eff 0.1 kg at 15 m/s doesn't cut a 0.002 m² pine plank, but cuts a 0.005 m² apple;
    - an axe with m_eff 1.2 kg at 20 m/s cuts the plank, with energyLeft = E − 120 J.
  - **O04:** an edge hit on glass is a line of 3 hits, each J/3 with r_c 2 mm, spread along the part of the edge inside the object. The broken bonds lie along the blade line (PCA ratio ≥ 2).
- [ ] **Step 2:** Run `-- O0`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 4.2: The closed-mesh slicer

**Files:**
- Create: `Scripts/Destruction/SliceMesh.cs`, `MeshSlicer.cs`, `CapTriangulator.cs`, `MeshPool.cs`.
- Stand-ins: `Mesh.subMeshCount`, `SetTriangles(int[] or List<int>, int submesh)`, `GetTriangles(int)`, `SetVertices`/`SetNormals`/`SetUVs(0, List<Vector2>)`, `Clear()`, and `Physics.BakeMesh(int, bool)` (a no-op).
- Test: `Tests_O_Cuts.cs`.

**Interfaces:**
- Produces:
  - `public sealed class SliceMesh`, with:
    - `List<Vector3> positions, normals; List<Vector2> uvs; List<List<int>> submeshes;`;
    - `void Clear()`;
    - `void FromMesh(Mesh m)` and `void ToMesh(Mesh m)`;
    - `int TriangleCount`;
    - `float Volume()`.
  - `public static class MeshSlicer`, with:
    - `bool Slice(SliceMesh source, Vector3 planePoint, Vector3 planeNormal, int capSubmesh, float capUvTile, SliceMesh above, SliceMesh below, out string reason)`;
    - `float SectionArea(SliceMesh mesh, Vector3 planePoint, Vector3 planeNormal)`;
    - `bool IsClosed(SliceMesh mesh)`;
    - `const float MinVolumeShare = 0.02f`.
  - `public static class CapTriangulator { bool Triangulate(List<List<Vector2>> loops, List<int> triangles); }`. It uses ear clipping, bridging each hole into its outer loop.
  - `public static class MeshPool { Mesh Get(); void Return(Mesh m); }`.

**The slicing algorithm:**
1. Classify each vertex by signed distance, with ε 1e-6.
2. Split the triangles that cross the plane, interpolating positions, normals and UVs.
3. Collect the cut edges and weld their ends (quantized at 1e-5).
4. Chain the edges into loops.
5. Project the loops onto the plane's 2D basis. Positive area means an outer loop, negative a hole. Each hole goes with the smallest outer loop that contains it.
6. Triangulate.
7. Caps get the normal ∓ the plane normal, planar UVs (`capUvTile` metres per UV unit) and the `capSubmesh`.
8. **Refusals:** the slicer refuses and leaves the source untouched when:
   - `IsClosed` is false: welded edges aren't each shared by exactly two triangles;
   - a loop doesn't close;
   - either side has less than `MinVolumeShare` of the volume.

- [ ] **Step 1: Write the failing tests** O05–O11.
  - **O05:** a 0.2 m cube sliced at 30% gives two closed halves with volumes 30% and 70% (±0.5%).
  - **O06:** a torus sliced through its axis plane gives caps with holes. The halves are closed and the volume adds up within 0.5%.
  - **O07:** the caps use `capSubmesh`, their normals oppose the halves, and their UVs are planar (UV distance = world distance / tile).
  - **O08:** a cube with one face removed is refused. The reason contains "not closed", and the source is unchanged.
  - **O09:** a cut leaving 1% is refused, with a reason containing "sliver".
  - **O10:** slicing a convex hull's mesh gives two convex halves: no vertex outside any face plane by more than 1e-5.
  - **O11:** a 2,000-triangle icosphere slices in under 2 ms on average over 200 runs in the harness, with no allocations after warm-up.
- [ ] **Step 2:** Run `-- O0` and `-- O1`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 4.3: The cut in the game

**Files:**
- Create: `Scripts/Weapons/Blade.cs`, `Scripts/Destruction/CutRequest.cs`.
- Modify:
  - `Breakable.cs`: add `Cut`;
  - `BondSolver.cs`: add `int CutBonds(Vector3 localPoint, Vector3 localNormal)`, which removes the bonds whose two pieces' centroids lie on opposite sides of the plane and whose bond centroid lies within the cut's footprint;
  - `MeleeWeapon.cs`: the blade path;
  - `SwingController.cs`: the chop stops the swing.
- Test: `Tests_O_Cuts.cs`.

**Interfaces:**
- Produces:
  - `public class Blade : MonoBehaviour`, with:
    - `Vector3 edgeFrom, edgeTo` (local);
    - `Vector3 edgeDirection` (local, from spine to edge);
    - `int maxThroughPerSwing = 3`.
  - `public struct CutRequest { Vector3 point, planeNormal, bladeVelocity; float effectiveMass; MeleeWeapon weapon; int swingId; }`.
  - `public struct CutResult { bool cut, chopped; float energyLeft; }`.
  - `Breakable.Cut(in CutRequest req, out CutResult res)`, which returns bool.
  - The cut plane passes through the contact point and contains both the blade's axis and its velocity.

**What a cut does:**
- If the object is whole, it switches to its pieces as one group, invisibly.
- Each piece the plane crosses, and its convex collider mesh, goes through `MeshSlicer`. The caps get the piece's last submesh, the interior.
- New pieces get `MassProperties.FromMesh`, scaled by density.
- Bonds across the plane are removed, and the groups are recomputed.
- The two sides are pushed apart at ±0.5 m/s along the plane normal, plus a share of the blade's momentum.

**Limits:**
- one cut per object per `swingId`;
- a cut depth of 3, counted per piece lineage;
- more than 2,000 crossed triangles → a chop;
- a refused slice → a chop.

**A chop:** `ApplyHit` with 1.5·J at r_c 2 mm. The blade sticks (`MeleeHit.blocked = true`), and there's a hit-stop and a thunk: `ImpactFeel.Weight` reaches `FeelProfile.hitStopThreshold`.

**A hit that isn't an edge hit** (the flat, the spine, or too slow) takes 3.2's blunt path with the blade's own effective mass (§6.3, §6.5).

**Collider cooking:** halves' convex meshes are baked with `Physics.BakeMesh(mesh.GetInstanceID(), true)` on the main thread before they're assigned. The 2,000-triangle limit keeps this inside the 2 ms budget. If the owner's Profiler shows a cut hitch, the next step is to move the bake into a job, as §6.3 allows.

**Cut effects** (§6.3):
- a new profile field `cutEffect`, set by Task 6.2: juice for Food, wood chips (`FX_WoodCrumbs`) for wood, paper shreds for Cardboard, and plastic shavings (`FX_PlasticCrumbs`) for Plastic;
- an item can override it with the manifest's optional `cutEffect`: cakes use crumbs;
- the effect plays from `FxPool` at the contact, spread along the cut plane;
- the slice sound per material comes in Task 9.4.

**Through several things:** after a cut, the swing goes on with v' = √(2·energyLeft/m_eff), to at most 3 objects per swing.

- [ ] **Step 1: Write the failing tests** O12–O17. They use fixtures: `MakeFood(name, radius, at)` (a closed sphere mesh, a Food-like profile and a grid graph) and `MakePlank(name, at)`.
  - **O12:** a katana swing at a melon fixture leaves 2 groups split near the plane (each 40–60%). A bat swing breaks no bond into a clean cut: the outcome is Crack or Split, with bonds broken across many planes.
  - **O13:** a katana through three food fixtures in a row cuts all three, and the speed drops after each. A fourth isn't cut.
  - **O14:** an axe into a crate-thick wood fixture chops: no cut, the blade blocked, a hit-stop requested and the thunk played.
  - **O15:**
    - a second cut on the same object in the same swing is ignored;
    - a fourth cut deep is ignored;
    - a slice that is refused (open mesh) gives a chop, and nothing throws.
  - **O16:** cut halves have `FromMesh` mass properties (±1%) and separate at 0.5 ±0.05 m/s along the normal (with the blade share at 0).
  - **O17:**
    - the caps use the piece's interior submesh index;
    - each cut plays its cut effect once, and a melon fixture plays the Food effect;
    - a katana swung flat at the melon makes a blunt hit with the katana's effective mass and cuts nothing.
- [ ] **Step 2:** Run `-- O1`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes (expect `Physics.BakeMesh` and the Mesh members to match) and snapshot `m4-cuts`.

---

## Milestone 5: Content pipeline and every Part 1 model (§6.1, §6.2 Fracture)

### Task 5.1: Pipeline scripts, the bond graph and the JSON export

**Files:**
- Create, in `$K/Tools/ContentGen/blender/`:
  - `breaklib.py`, copied from `$S/bl_scripts`;
  - `fracture2.py`;
  - `bonds.py`;
  - `units.py`;
  - `manifest.py`;
  - `qa_model.py`;
  - `tests/run_tests.py`;
  - `README.md`.

**Interfaces:**
- Produces:
  - `units.to_unity(v) -> (-v.x, v.z, -v.y)`. That's the mapping `breaklib.export_fbx` gives (axis_forward −Z, axis_up Y, bake_space_transform), with Unity flipping X on import.
  - `fracture2.fracture(ob, material, pieces_range, chunks_range=(5,10), per_chunk=(4,8), grain_axis=None, seed=0) -> list[(piece_obj, chunk_id)]`. It's two-level Voronoi: chunk seeds first, then piece seeds inside each chunk. With `grain_axis` set, the cells stretch 3× along the grain.
  - `bonds.find_bonds(pieces, seeds, margin) -> list[dict]`. A bond's area is Σ area of the faces of piece i that lie on the i–j bisector plane, within margin/2 + 1e-4 m, and whose normal faces j (dot ≥ 0.99). Its centroid is area-weighted, its normal is the bisector normal, and it is `between` when the two chunks differ.
  - `manifest.write_break_json(path, name, material, size, pieces, bonds)`, in the Task 2.1 format.
  - `manifest.write_model_json(path, **fields)`, in the `<item>.model.json` format below.
  - `qa_model.check(item_dir) -> list[str]` (empty means pass) and `qa_model.contact_sheet(items, out_png)`.

**The `<item>.model.json` format (version 1):**

```json
{ "version": 1, "id": "wine_bottle_a", "displayName": "Wine Bottle", "source": "polyhaven:wine_bottles_01", "licence": "CC0",
  "kind": "breakable", "material": "Glass", "realMaterial": "Glass", "massKg": 0.5, "massRange": [0.45, 0.9],
  "boundsMin": {"x":-0.04,"y":0,"z":-0.04}, "boundsMax": {"x":0.04,"y":0.30,"z":0.04},
  "bodyClass": "Default", "rolls": true, "rollRadius": 0.037, "dragCd": 0, "dragArea": 0, "flutters": false,
  "shell": ["wine_bottle_a_Shell"], "pieces": "wine_bottle_a_Fractured.fbx", "graph": "wine_bottle_a.break.json",
  "interior": "glass", "anchor": "none", "phoneTextureMax": 1024,
  "weapon": null }
```

- `kind` is one of `breakable`, `weapon`, `fixture` or `throwable`.
- Weapons fill `"weapon": {"group","kind","grip","sweetSpot","edgeFrom","edgeTo","edgeDirection","thumbnail"}`, all in Unity axes.
- Optional `"massParts": [{"name": "sledgehammer_01_Mass_0", "material": "Steel", "boundsMin": {...}, "boundsMax": {...}}]` lists closed, hidden meshes inside `<item>.fbx`, one per material region. Unfractured items that aren't uniform use it, such as the hammers, the bat and the extinguisher, so their weight sits where it really is. The bounds let the harness stand them in.
- Optional `"cutEffect"` overrides the preset's cut effect (Task 4.3).

- [ ] **Step 1: Write the failing Blender tests** in `tests/run_tests.py`. They exit non-zero on failure.
  - **T1:** a 0.2 m cube cut into 2 × 2 × 2 cells has 12 bonds of 0.01 m² (±2%).
  - **T2:** the piece volumes add up to the cube's within 0.5%.
  - **T3:** in a two-level fracture, every piece has a chunk id, and bonds across chunks are flagged `between`.
  - **T4:** with `grain_axis` set, the mean cell aspect along the grain is ≥ 2.
  - **T5:** `to_unity((1,2,3)) == (-1,3,-2)`, and the JSON reads back identically.
  - **T6:** re-importing the exported `_Fractured.fbx` (axis_forward −Z, axis_up Y) gives piece centroids that match the JSON within 2 mm.
- [ ] **Step 2:** Run `blender -b --factory-startup --python $K/Tools/ContentGen/blender/tests/run_tests.py`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run again. Expected: `6 passed`.
- [ ] **Step 5:** Checkpoint: the Blender tests and the C# suite.

### Task 5.2: Downloads

**Files:**
- Create: `$K/Tools/ContentGen/fetch/fetch_polyhaven.py` and `$K/Tools/ContentGen/fetch/assets_part1.json`, the list below.

**Interfaces:**
- `fetch_polyhaven.py --list assets_part1.json --out <new empty dir>`:
  - downloads each model's glTF at 2K, with the textures it includes, and each texture set at 2K;
  - checks every file's size and md5 against `api.polyhaven.com/files/<id>`;
  - resumes and skips files already verified;
  - sends User-Agent `rageroom-kit-builder/1.0`;
  - writes `credits_polyhaven.json` (id, name, authors, licence CC0, URL).

**The Part 1 list, `assets_part1.json`.** Every id below has been checked against the catalogue at `$S/ph_catalog/models.json`.

- **3.2's twelve, re-processed:**
  - `Television_01`
  - `antique_ceramic_vase_01`
  - `ceramic_vase_01`
  - `classic_laptop`
  - `desk_lamp_arm_01`
  - `dining_chair_02`
  - `metal_trash_can`, with its rust variant
  - `modern_ceiling_lamp_01`
  - `ornate_mirror_01`
  - `painted_wooden_chair_01`
  - `wooden_table_02`
- **Weapons:**
  - `baseball_bat`
  - `crowbar_01`
  - `sledgehammer_01`
  - `ornate_medieval_mace`
  - `ornate_war_hammer`
  - `cross_pein_hammer`
  - `pipe_wrench`
  - `antique_katana_01`
  - `wooden_handle_saber`
  - `machete`
  - `wooden_axe`
  - `moon_rock_03`
  - `rock_09`
  - `baseball_01`
  - `football`
  - `korean_fire_extinguisher_01`
- **Kitchen:**
  - `electric_stove`
  - `vintage_electric_kettle`
  - `pot_enamel_01`
  - `wooden_cutting_board`
  - `brass_pan_01`
  - `tea_set_01`
  - `wine_bottles_01`
- **Living:**
  - `boombox`
  - `vintage_radio_transceiver`
  - `coffee_table_round_01`
  - `ceramic_vase_02`
  - `ceramic_vase_03`
- **Office:**
  - `metal_office_desk`
  - `wall_clock`
  - `vintage_stapler`
  - `stationery_supplies`
  - `WetFloorSign_01`
- **Gallery:**
  - `marble_bust_01`
  - `concrete_cat_statue`
  - `horse_statue_01`
- **Rack area:**
  - `wooden_crate_01`
  - `cardboard_box_01`
  - `plastic_bottle_gallon`
  - `food_apple_01`
  - `food_pears_asian_01`
  - `food_pomegranate_01`
  - `bananas`
  - `carrot_cake`
  - `strawberry_chocolate_cake`
- **Party:** `round_wooden_table_01`.
- **Textures:** picked from `$S/ph_textures_dl/textures.json`. §8 leaves the choice to the builder; the list below names the role and the size.
  - concrete floor;
  - painted concrete wall;
  - brick wall;
  - plywood;
  - steel plate;
  - brushed stainless steel (dishwasher, cooler);
  - rusty metal (iron rod);
  - pine and oak (fixtures);
  - black plastic.

- [ ] **Step 1:** Write the fetcher. Dry run: `python3 -I fetch_polyhaven.py --list assets_part1.json --out $S/dl_part1 --dry-run`. Expected: every id resolves, and the total size is printed.
- [ ] **Step 2:** Real run into a new directory. Expected: every file verified, nothing failed.
- [ ] **Step 3:** Checkpoint: the list in the output matches `assets_part1.json`.

### Task 5.3: Modelled items

**Files:**
- Create: `$K/Tools/ContentGen/blender/model_items.py`, one function per item, each building at real size with bevels, Poly Haven textures and an interior material.

**Interfaces:**
- `blender -b --factory-startup --python model_items.py -- <item> --out <dir>` writes the whole mesh and the collision shell(s) as a `.blend`. Task 5.4 fractures and exports it.

**Items and sizes** (§6.1; masses from §6.13 or Appendix A). The iron rod, frying pan, chef's knife and bowling ball are weapons and aren't fractured; Task 8.1 sets their grip and edge.
- **Plates:**
  - dinner, Ø 27 cm;
  - side, Ø 20 cm;
  - bowl, Ø 15 cm;
  - lathe profiles in white glazed porcelain; the dinner plate also comes in a printed-rim variant.
- **Glasses:** tumbler (Ø 8 × 10 cm), wine glass (Ø 8 × 21 cm), pint (Ø 8.5 × 15 cm), coffee mug (Ø 8 × 9.5 cm, ceramic, with a handle).
- **Champagne coupe:** bowl Ø 11.5 cm, total height 13 cm, foot Ø 7 cm, 0.18 kg. The shell is 3 convex parts: bowl, stem and foot.
- **Dishwasher:**
  - 60 × 60 × 85 cm, brushed steel;
  - a control strip;
  - a door on a hinge (a separate chunk with a hinge marker);
  - two wire racks;
  - 40 kg.
- **Chef's knife:** a 20 cm blade, a riveted handle, 0.2 kg.
- **Iron rod:** 1 m × 20 mm, rebar ridges, rust texture, 2.5 kg.
- **Frying pan:** Ø 28 cm, black non-stick aluminium, 1.1 kg.
- **Bowling ball:** Ø 21.6 cm, 6.4 kg, three finger holes, swirled resin.
- **Watermelon:** ellipsoid semi-axes 15 × 10 × 10 cm (6 kg). It has a striped rind, then a white layer, then red flesh with black seeds; these layers are its interior materials.
- **Pumpkin:** Ø 30 × 22 cm, ribbed, hollow (wall 3 cm), with stringy pulp and seeds inside, 5 kg.
- **Office corner:**
  - **laser printer:** 45 × 40 × 30 cm, with a paper tray and 6 loose A4 sheets;
  - **two flat monitors:** a 54 × 32 cm screen on a stand;
  - **keyboard:** 44 × 13 × 3 cm, with keys as their own pieces, grouped in clumps of 3–6;
  - **mouse**;
  - **cordless phone and base**;
  - **water cooler:** a 32 × 32 × 100 cm body, plus a 19 L polycarbonate bottle (Ø 27 × 49 cm).
- **Aquarium:** a 60 × 30 × 36 cm tank of 6 mm glass on a wooden stand, with gravel, 2 plastic plants and a small ceramic castle.
- **Fixtures:**
  - kitchen counter;
  - wall shelving;
  - plinths for the gallery;
  - the weapon rack (18 slots in 3 rows of 6);
  - the fruit table;
  - hook rail.
- **Two TVs:** Poly Haven's `Television_01` holds a single CRT set, so §6.10's "both TVs" is two of that CRT.

- [ ] **Step 1:** For each item, run its function. Expected per item:
  - a `.blend` with `<item>` and `<item>_Shell*` objects;
  - `qa_model.check` passes its size check: bounds within 2% of the sizes above.
- [ ] **Step 2:** Render one QA image per item (`qa_render.py`) and look at each before moving on. Redo any item that looks wrong.
- [ ] **Step 3:** Checkpoint: every item has passed the size check.

### Task 5.4: Fracture, shells, weapons and QA for everything

**Files:**
- Create:
  - `$K/Tools/ContentGen/blender/build_all.py`;
  - outputs in `$K/Assets/Models/PolyHaven/<id>/` and `$K/Assets/Models/Modelled/<id>/`: for each item `<item>.fbx`, `<item>_Fractured.fbx` (breakables), `<item>.break.json`, `<item>.model.json`, textures, and `<item>_thumb.png` (weapons);
  - `$K/Assets/_Project/Data/credits.json`;
  - `$S/content_qa/qa_report.json`;
  - `$S/content_qa/contact_sheet_4.0.jpg`, which ships at the zip root.

**The steps per item (§6.1):**
1. Import, and apply real-world scale against Poly Haven's listed dimensions. The pivot goes at the bottom centre, facing +Z in Unity. One exception: the fire extinguisher is scaled from 66 cm to about 50 cm, the common size holding 2 kg of powder, which weighs 4.5 kg in all (§6.1, §6.13).
2. Split sets into items:
   - `wine_bottles_01` → 3 bottles;
   - `tea_set_01` → teapot, cup, saucer, sugar bowl;
   - rocks → 3 stones of 0.3, 0.45 and 0.6 kg.

   Remove parts that don't belong: the katana's scabbard and stand, trays, and stands.
3. Decimate to the triangle budgets.
4. Make a closed proxy where the scan isn't watertight.
5. Make the shell: a convex hull of ≤ 255 polygons, or 2–6 convex parts.
6. Fracture with `fracture2` using the counts in Appendix A:
   - wood uses `grain_axis`;
   - watermelons and pumpkins use the rind as the chunk boundary;
   - electronics: the casing makes the chunks, and the screen glass and doors are pieces with `"material": "Glass"`;
   - furniture: its natural parts are the chunks.
7. Find the bonds. Mark anchors for things fixed to a wall or the ceiling: the mirror's back, the wall clock, the brass pan's hook, the lamp hanger.
8. Give each piece its interior material.
9. Export, then write both JSON files.
10. Weapons:
    - mark the grip, the sweet spot and, for blades, `edgeFrom`, `edgeTo` and `edgeDirection` in `model.json`;
    - export the mass parts, such as a steel head and a hickory handle, and list them in `massParts`;
    - render a 256 px armory thumbnail.
11. Run `qa_model.check`:
    - the triangle budget;
    - closed pieces;
    - a single connected graph;
    - piece volumes adding up to the whole within 2%;
    - shells ≤ 255 polygons;
    - real size within 2%;
    - mass = volume × density (`MaterialTable` values, exported in Task 7.1) inside `massRange`. If it isn't, `massKg` is set to the nearer end of the range, and the report notes it;
    - the T6 axis check.
12. Write the contact sheet: the whole item, the exploded pieces and one test cut.

An item that still fails QA after getting a closed proxy is dropped from Part 1 and listed in the report as dropped (§9, first risk). The room builds without it (W05).

- [ ] **Step 1:** Run `blender -b --factory-startup --python build_all.py -- --dl $S/dl_part1 --out $K/Assets/Models`. Expected: `qa_report.json` lists every Appendix A item as passing, or as dropped with the reason.
- [ ] **Step 2:** Look over the contact sheet. Rebuild any item whose pieces or textures look wrong.
- [ ] **Step 3:** Merge `credits_polyhaven.json` and the modelled items into `credits.json`. Modelled items are "made for the kit, using CC0 Poly Haven textures".
- [ ] **Step 4:** Checkpoint, and snapshot `m5-content`, this time including `Assets/Models`, to `$S/checkpoints/m5-models.tgz`.

---

## Milestone 6: Content inside the kit

### Task 6.1: Manifests to prefabs, and harness stand-ins from the real files

**Files:**
- Create:
  - `Scripts/Editor/ModelManifest.cs` (the DTO and `static bool TryRead(string json, out ModelManifest m, out string error)`);
  - `Scripts/Editor/ItemBuilder.cs`;
  - `Tests/ContentStandIns.cs`.
- Modify:
  - `Editor/BreakableBuilder.cs`: menu 3 uses `ItemBuilder` when an item has a manifest, and the 3.2 name guesses otherwise;
  - `EditorLib/Editor.cs`: the fake project imports `Assets/Models/**/*.json` as `TextAsset`s;
  - `Tests/Framework.cs`: `Room.Build` calls `ContentStandIns.ImportAll()` before building.
- Test: `Tests_N_Glue.cs` (N02) and `Tests_H_Builder.cs` (H11–H15).

**Interfaces:**
- Produces:
  - `internal static GameObject ItemBuilder.EnsureItem(ModelManifest m, out bool built, out string problem)`. It builds once into `Prefabs/Breakables`, `Prefabs/Fractured`, `Prefabs/Weapons` or `Prefabs/Fixtures`, and keeps a prefab the owner has changed. It sets:
    - `RealBody` (material, body class, rolls, drag, flutters);
    - `RealBody.massProperties`, computed here at build time from the real meshes:
      - for breakables, `Combine` over the pieces, each `FromMesh` at its own density;
      - otherwise `Combine` over `massParts`;
      - otherwise the shell at the item's density.

      The result is scaled with `WithMass` only when it falls outside `massRange`, to the nearer end;
    - convex shell colliders;
    - `Breakable` with its `BreakGraph` (via `BreakGraphImporter`);
    - each piece's `localMass`;
    - `contactOffset` for small items;
    - normal maps marked (as in 3.2);
    - an iPhone `TextureImporterPlatformSettings` max size of `phoneTextureMax` for items under 30 cm;
    - Read/Write on the model's meshes only where its preset's `cutResistance` is finite, because only those meshes are sliced at runtime. Glass, ceramic, stone and metal meshes stay GPU-only, which saves the CPU copy.
  - `ContentStandIns.ImportAll()`. For each manifest under `$K/Assets/Models`, it registers:
    - `<item>.fbx` as a box mesh filling `boundsMin`–`boundsMax`, with a child `<item>_Shell` box and one child box per `massParts` entry, filling that part's bounds;
    - `_Fractured.fbx` as one box per piece at its JSON centroid, with an edge of ∛volume and two submeshes (surface and interior).

- [ ] **Step 1: Write the failing tests.**
  - **N02:** every `*.break.json` under `Assets/Models`:
    - reads and passes `Validate`;
    - has a manifest whose `graph` names it;
    - has exactly as many pieces as the manifest's fractured stand-in.
  - **H11:** a built item:
    - has the manifest's material preset and RealMaterial;
    - has a mass within `massRange`;
    - has a convex shell;
    - has the body class, rolls and drag from its manifest;
    - is Read/Write only if it can be cut.
  - **H12:** items under 30 cm get an iPhone texture maximum of 1024, and larger items keep 2048.
  - **H13:** a manifest whose mass is outside its range is corrected, with one log line and no error.
  - **H14:** a model with no manifest still builds with 3.2's name guesses, so 3.2's H tests stay green. H06 changes to "a manifest's material and mass win over the name guess". Reason: §6.13, real values.
  - **H15:** real weight, balance and hollowness, on test models built from `Shapes`:
    - a model whose pieces form a hollow glass cylinder gets an axial inertia at least 1.5× a solid cylinder's of the same mass and size;
    - a model with `massParts` (a 4 kg steel head on a 0.5 kg wooden handle) gets its centre of mass inside the head.
- [ ] **Step 2:** Run `-- N02` and `-- H1`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run, then the full suite. Expected: all pass. The 3.2 room still uses its stand-ins at this point.
- [ ] **Step 5:** Checkpoint.

### Task 6.2: The new material presets

**Files:**
- Modify:
  - `Editor/DefaultContent.cs`: add the presets `Stone`, `Food`, `Plastic`, `Cardboard` and `Polycarbonate`, with glue and cut values and their flash colours. Their sounds come from the nearest 3.2 preset until Milestone 9 replaces every preset's sounds. Set `ContentVersion = 2`.
  - `Editor/FxContent.cs`: new pooled effects, made the way 3.2's are:
    - `FX_StoneDust` and `FX_StoneChips` (Stone breaks and hits);
    - `FX_JuiceBurst` (Food breaks) and `FX_JuiceSpray` (Food cuts);
    - `FX_CakeCrumbs`;
    - `FX_PaperShreds` (Cardboard);
    - `FX_WaterSplash` (Polycarbonate cracks, and the leak in Task 11.4);
    - `FX_Powder` (the extinguisher, Task 8.4).

    3.2's `FX_Sparks` serves blades glancing off stone and metal.
  - Every preset's new `cutEffect` field (Task 4.3).
  - Tests A02, K01 and K04: the list of 14 presets and the new effects.

The Polycarbonate preset (the cooler bottle):
- `breakMode` = CrackOnly;
- λ 0.05;
- crack share 0.2.

- [ ] **Step 1: Update A02, K01 and K04** to the 14 presets. Every preset needs a break effect, and every preset with a finite `cutResistance` needs a cut effect. K04 checks that the new effects are light one-shot bursts the pool can reuse. Reason: §6.2's material table and §6.3's cut effects. Run: fail.
- [ ] **Step 2: Implement.** Run: pass.
- [ ] **Step 3:** Checkpoint, then the audit in both modes and snapshot `m6-kit-content`.

---

## Milestone 7: Calibration against the real world (§6.13, §6.5)

### Task 7.1: Bullet setup, the shared values and the check scripts

**Files:**
- Create:
  - `$K/Tools/PhysicsCheck/README.md`;
  - `requirements.txt` (`pybullet==3.2.7`, `numpy`);
  - `run_checks.py`, `cases.py`, `tower.py`, `report.py`;
  - `data/` (`materials.json`, `items.json`), written by C#;
  - `out/results.json`;
  - `Assets/_Project/Data/Rooms/ChampagneTower_{3,4,5}.json`.
- Test: `Tests/Tests_X_Calibration.cs` (X01, X02).

**Interfaces:**
- **X01** writes `data/materials.json` (every `MaterialTable` value and pair) and `data/items.json`:
  - each calibration item's mass, inertia and shape;
  - each shape is `cylinder`, `box`, `ellipsoid`, `sphere` or `hull` (an OBJ that Blender exports into `data/meshes/`).

  X01 writes the files when the environment variable `RAGEROOM_WRITE_EXPORTS=1` is set. Otherwise it compares them with what it would write and fails if they differ. That way Bullet always uses the game's numbers.
- `run_checks.py --engine bullet|mujoco --out out/`. Each case records:
  - `peakImpulse` (N·s);
  - `contactPointLocal` (Unity axes);
  - `impactSpeed`;
  - `distance`;
  - `maxDisplacement`;
  - `fell`.
- `tower.py --tiers 3|4|5`:
  - builds a square pyramid of coupes, k × k on tier k: 14, 30 and 55 coupes;
  - settles it for 2 s;
  - checks that no coupe moves more than 1 cm over the next 60 s;
  - sweeps a 17 m/s kinematic bat capsule through a bottom-corner coupe and counts the coupes that fall;
  - writes the settled poses to the room data file.

**The cases (§6.13):**
- **Drops:** a bottle 0.3 m and 1.0 m onto concrete; a tumbler off a 75 cm table onto concrete; a dinner plate flat from 1 m onto tile; a watermelon 1 m and 2 m onto concrete.
- **Throws:**
  - a 0.4 kg stone at 15 and 5 m/s onto a 50 × 30 cm × 4 mm pane;
  - a football at 15 m/s onto the pane, and onto a wine glass.
- **Bounces:** a football and a baseball dropped from 1 m onto concrete. The rebound height should be e²: 0.56–0.72 m for the football and 0.25–0.30 m for the baseball.
- **Rolls:** a bowling ball at 7 m/s over 10 m of oak; a bottle on concrete.
- **Swings:** a bat capsule at 17 m/s through a vase standing on a table.
- **Towers:** 3, 4 and 5 tiers.

- [ ] **Step 1:** `uv venv --python /usr/bin/python3.11 $S/venv-bullet && uv pip install --python $S/venv-bullet -r $K/Tools/PhysicsCheck/requirements.txt`. Expected: pybullet imports.

  If there's no pybullet wheel, use `uv pip install mujoco` and `--engine mujoco` everywhere below.
- [ ] **Step 2:** Write X01 and X02:
  - X02: `out/results.json` exists, has every case, and every number is finite.

  Run `RAGEROOM_WRITE_EXPORTS=1 dotnet run ... -- X01`, then `-- X0`. Expected: X01 passes and X02 fails (no results yet).
- [ ] **Step 3:** Write the scripts, then run `$S/venv-bullet/bin/python -I $K/Tools/PhysicsCheck/run_checks.py --engine bullet --out $K/Tools/PhysicsCheck/out`. Expected:
  - all cases are written;
  - each tower reports max displacement < 0.01 m and fallen ≥ 90% after the bat hit;
  - the tower JSONs are written.
- [ ] **Step 4:** Run `-- X0`. Expected: X01 and X02 pass.
- [ ] **Step 5:** Checkpoint.

### Task 7.2: The §6.13 breaking cases, as tests on the real graphs

**Files:**
- Modify: `Tests_X_Calibration.cs`; `Editor/DefaultContent.cs` (the tuned values).

**Interfaces:**
- Consumes: `results.json`, the real `break.json` and model files, `BondSolver`, `Breakable` and `BladeEdge`.
- The bat's effective mass comes from the bat's manifest (`WeaponPhysics.EffectiveMass` from Task 8.1, or an inline I_grip/r² until then), at 17 m/s. The katana is at 25 m/s.

- [ ] **Step 1: Write the failing tests.** Each feeds the case's peak impulse and contact point into the real graph's solver.
  - **X03:** a wine bottle survives 30 cm onto concrete (no separation) and breaks from 1 m.
  - **X04:** a tumbler knocked off a 75 cm table onto concrete breaks.
  - **X05:** a dinner plate dropped flat from 1 m onto tile breaks.
  - **X06:** a knuckle tap (0.05 kg at 2 m/s) does nothing to any glass or ceramic item: every bond's health stays at 1.
  - **X07:** a full bat swing on a vase shatters it (`BreakKind.Shatter`).
  - **X08:** a 0.4 kg stone breaks the pane at 15 m/s; at 5 m/s it cracks the pane at most.
  - **X09:** a football at 15 m/s doesn't break the pane. It knocks the wine glass over: Bullet shows `fell`.
  - **X10:** a watermelon cracks from a 1 m drop and splits open from 2 m.
  - **X11:** one full bat swing cracks a watermelon open (Split or Crack with ≥ 30% of bonds broken), and a katana edge hit cuts it in half (`Cut` succeeds).
  - **X12:**
    - the bowling ball keeps ≥ 96% of its speed over 10 m of oak in Bullet;
    - in Bullet, the football's and the baseball's rebound heights are in the ranges above.
  - **X13:** each tower stands 60 s (max displacement < 0.01 m), and the bat hit brings ≥ 90% down.
- [ ] **Step 2:** Run `-- X`. Expected: several fail until tuned.
- [ ] **Step 3: Tune** each preset's `bondStrength`, λ and `dustVolume`, plus the cut resistances, until X03–X13 pass and the full suite stays green. Record every final value in `DefaultContent` with the test that fixed it.
- [ ] **Step 4:** Run the full suite. Expected: all pass.
- [ ] **Step 5:** Checkpoint.

### Task 7.3: The reaction matrix (§6.5)

**Files:**
- Modify: `Tests_X_Calibration.cs`.

The matrix is table-driven. §6.21 asks for one test per cell. The harness has no parameterised tests, so each material row is one test with one labelled check per cell, and a failure names its cell, for example "X16 Stone × Blade". Each test hits one representative item three ways:
- blunt: the bat at full swing;
- blade: the katana edge;
- thrown: a 0.4 kg stone at 15 m/s, except the football where a row says so.

It checks the outcome classes §6.5 gives:
- **X14, Glass (wine glass):** blunt shatters; blade cracks or shatters along the line; thrown breaks.
- **X15, Ceramic (dinner plate):** blunt splits or shatters; blade cracks; thrown breaks.
- **X16, Stone (marble bust):**
  - the bat at most chips it, and the sledgehammer breaks it in 2–3 blows, as B02 requires;
  - the blade chips it, glances off with a spark effect, and doesn't cut;
  - thrown chips it at most.
- **X17, Wood (chair):**
  - the bat snaps a between-chunk bond before any within-chunk bond;
  - the axe cuts a leg, and the katana into the seat chops;
  - thrown knocks it over, with no break below 100 J.
- **X18, Metal (trash can):** blunt detaches only between-chunk parts (the lid or a handle); the blade glances with sparks; thrown clangs (a hit sound, no break).
- **X19, Electronics (monitor):** blunt shatters the screen pieces before any casing bond; the blade breaks the screen and glances off the casing; thrown cracks the screen.
- **X20, Food (apple and watermelon):** blunt bursts it into chunks; the blade slices it cleanly; a thrown bowling ball flattens it (Shatter).
- **X21, Water (cooler bottle):** blunt cracks it and `LeakingBottle` starts leaking (in Task 11.4; until then, crack only); the blade slits it; thrown cracks it at 15 m/s.
- **X22, Plastic and cardboard (gallon jug, box):** blunt knocks it over without breaking it; the blade cuts it cleanly; thrown knocks it over.

- [ ] **Step 1:** Write X14–X22 as above. Run: fail where the behaviour is missing. X21's leak waits for Task 11.4; until then it asserts the crack only.
- [ ] **Step 2:** Fix the behaviour or the presets: no special cases per item (§6.5). Run: pass.
- [ ] **Step 3:** Checkpoint.

### Task 7.4: `Docs/PHYSICS_CHECKS.md`

**Files:**
- Create: `$K/Docs/PHYSICS_CHECKS.md`, written by `report.py`.

The report covers:
- the method;
- the engine and its version;
- each case with Bullet's number, the kit's estimate (`ImpactPhysics`) and the verdict;
- the towers;
- the tuned constants.

- [ ] **Step 1:** Run `$S/venv-bullet/bin/python -I report.py --results out/results.json --out $K/Docs/PHYSICS_CHECKS.md`. Expected: every case listed with PASS.
- [ ] **Step 2:** Checkpoint, and snapshot `m7-calibrated`.

---

## Milestone 8: 18 weapons, throwing, rolling, picking up, the extinguisher and the menu (§6.6–6.8)

### Task 8.1: Weapons as data, with physics from the model

**Files:**
- Create: `Scripts/Weapons/WeaponKind.cs`, `WeaponDef.cs`, `WeaponPhysics.cs`.
- Modify: `MeleeWeapon.cs`:
  - add `public float gripInertia; public Transform grip;`;
  - `EffectiveMassAt(Vector3 worldPoint)` replaces the use of `strikeMass` whenever `gripInertia > 0`.
- Test: `Tests/Tests_Q_Weapons.cs`.

**Interfaces:**
- `public enum WeaponKind { Blunt, Blade, Thrown, Rolled, Spray }` and `public enum WeaponGroup { Smash, Cut, Throw, Spray }`.
- `WeaponDef : ScriptableObject`, with:
  - `string id, displayName; WeaponKind kind; WeaponGroup group; GameObject prefab; Texture2D thumbnail;`
  - `float mass, gripInertia; Vector3 grip, sweetSpot;`
  - `float power01, speed01, reach01; string credit;`
- `WeaponPhysics`, with:
  - `static float GripInertia(MassProperties p, Vector3 grip, Vector3 swingAxis)`;
  - `static float EffectiveMass(float gripInertia, float r)`, which is I/r²;
  - `static float SwingDuration(float gripInertia)`, which is the 3.2 bat's swing time × (I/I_bat)^0.35, clamped to [0.6, 2.2]×. The same factor scales the wind-up, because §6.6 says "wind-up and swing time scale with I_grip";
  - `static void MenuStats(IList<WeaponDef> all)`:
    - power is ½·m_eff·v² at the sweet spot, normalised to the strongest;
    - speed is 1/duration, normalised;
    - reach is the sweet-spot distance plus 0.6 m of arm, normalised.

- [ ] **Step 1: Write the failing tests.**
  - **Q01:** each weapon's mass, from its manifest (`MassProperties` over the shell), is within ±15% of §6.6's table:
    - bat 0.9, iron rod 2.5, crowbar 1.5, sledgehammer 4.5, mace 1.8, war hammer 2.0;
    - frying pan 1.1, hammer 0.7, pipe wrench 1.8;
    - katana 1.1, saber 0.9, machete 0.6, axe 1.6, knife 0.2;
    - stones 0.3–0.6, baseball 0.145, football 0.43, bowling ball 6.4, extinguisher 4.5.

    The sledgehammer's, the hammer's and the axe's centres of mass lie in the head end, beyond 80% of the length from the grip, because their mass parts put the steel there.
  - **Q02:** a uniform rod's effective mass at its tip is m/3 (±2%).
  - **Q03:** swing durations order the knife fastest and the sledgehammer slowest, and they rise with I_grip.
  - **Q04:** the bat's swing duration is within 10% of 3.2's.
- [ ] **Step 2:** Run `-- Q0`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 8.2: The arsenal: 18 weapons, the rack and the keys

**Files:**
- Create:
  - `Scripts/Weapons/Arsenal.cs`;
  - `Scripts/Editor/WeaponCatalog.cs` (the 18 entries: id, model path, kind, group, real mass, sounds);
  - `Scripts/Editor/WeaponBuilder.cs`.
- Modify:
  - `PlayerController.cs`: number keys, mouse wheel and E go through `Arsenal`;
  - `WeaponPickup.cs`: holds an arsenal index;
  - `TestRoomBuilder.cs`: removes `MakeBat` / `MakeCrowbar` / `MakeGolfClub` / `MakeSledgehammer` / `MakePipe` and builds from the catalogue; adds the 18-slot rack;
  - tests A02, A03, B03, G01, G02, G04.
- Test: `Tests_Q_Weapons.cs`.

**Interfaces:**
- `Arsenal : MonoBehaviour`, with:
  - `WeaponDef[] weapons;`
  - `int CurrentIndex; WeaponDef Current;`
  - `void Equip(int index); void Cycle(int step);`
  - `bool BallIsFootball;`
  - `event System.Action<WeaponDef> Equipped;`
  - `static readonly string[] NumberKeyOrder = { "baseball_bat", "iron_rod", "antique_katana_01", "chefs_knife", "stones", "balls", "sledgehammer_01", "wooden_axe", "frying_pan", "bowling_ball" }` for keys 1–9 and 0.

  That key order is the builder's call: the owner's own first picks come first.
- Melee weapons equip through `SwingController.Equip`. Thrown and rolled items go through `ThrowController` (Task 8.3), and spray through `Extinguisher` (Task 8.4).
- The test helper `Room.Equip(int index)` becomes `Room.Equip(string weaponId)`, so tests don't depend on key order.
  - It presses the weapon's number key when it has one. Otherwise it scrolls the mouse wheel until the weapon is equipped, the way a player would.
  - The four 3.2 calls change with it: `Room.Equip(3)` (B02, E03 and J16) becomes `Room.Equip("sledgehammer_01")`, and K07's `Room.Equip(1)` becomes `Room.Equip("crowbar_01")`, reached by the wheel.

- [ ] **Step 1: Write the failing tests**, and update the 3.2 ones.
  - **Q05:** all 18 weapons are in the arsenal, each built from its real model (its prefab's mesh comes from `Assets/Models/...`). No procedural weapon builder remains.
  - **Q06:** keys 1–9 and 0 equip `NumberKeyOrder` in order; the mouse wheel cycles through all 18 and wraps.
  - **Q07:** the rack has 18 slots in 3 rows of 6. E near a slot takes that weapon.
  - **A02:** 18 weapons, rack indices 0–17.
  - **A03:** the bat starts in hand.
  - **B03:** all 14 melee weapons hit what you aim at, from the floor to above head height.
  - **G01, G02, G04:** the new keys and the 18-slot rack.

  The reason for the updates is §6.6: the roster grew to 18.
- [ ] **Step 2:** Run `-- Q0`, `-- A0`, `-- B03` and `-- G0`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run, then the full suite. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 8.3: Throwing and rolling

**Files:**
- Create: `Scripts/Weapons/ThrowPhysics.cs`, `Pouch.cs`, `ThrowController.cs`, `ThrowablePool.cs`.
- Test: `Tests/Tests_R_Throw.cs`.

**Interfaces:**
- `ThrowPhysics`, with:
  - `const float ThrowEnergy = 60f, SpeedCap = 24f, MinSpeed = 6f, WindupSeconds = 0.7f, LiftDegrees = 3f, RollLookDown = 25f`;
  - `static float LaunchSpeed(float power01, float maxSpeed)`, which lerps from 6 to maxSpeed. maxSpeed is 24 for stones and the baseball, and 20 for the football;
  - `static float SpeedForEnergy(float mass, float energy, float cap)`;
  - `static Vector3 LaunchVelocity(Vector3 aim, float speed)`, which adds the 3° lift;
  - `static bool IsRoll(float lookDownDegrees)`;
  - `static float RollSpeed(float power01)`, from 2 to 8 m/s;
  - `static float OverhandBowlSpeed(float power01)`, from 1.5 to 4 m/s.
- `Pouch` (plain C#), with:
  - `Pouch(int capacity)`;
  - `int Count`;
  - `bool TryTake()`;
  - `void Return()`;
  - `void Tick(float dt)`: while the pouch is empty, one item comes back every 3 s;
  - `const float RefillSeconds = 3f`.
- `ThrowController : MonoBehaviour`, with:
  - `void BeginWindup(); void Release();`
  - `float Power01;`
  - `Pouch PouchFor(WeaponDef d);`
  - capacities: stones 12, balls 3, bowling ball 1.
- `ThrowablePool : MonoBehaviour`, with:
  - `Rigidbody Spawn(WeaponDef d, Vector3 at, Vector3 velocity, Vector3 spin)`;
  - auto-pickup within 1.2 m;
  - the world cap is 2 × capacity, and the oldest item goes back to the pouch first.
- While a thrown body is above 2 m/s it uses `ContinuousDynamic`, and below that `ContinuousSpeculative`.
- Spin:
  - stones tumble at 5–15 rad/s on a random axis;
  - the baseball gets 20 rad/s of backspin;
  - the football 5 rad/s;
  - a rolled bowling ball gets ω = v/r about the horizontal axis perpendicular to its motion.

- [ ] **Step 1: Write the failing tests.**
  - **R01:** the speed is 6 at power 0 and 24 at power 1 for stones and the baseball, and 20 for the football.
  - **R02:** a 0.5 kg bottle leaves at 15.5 m/s and the 4.5 kg extinguisher at 5.2 m/s; nothing exceeds 24.
  - **R03:** a stone thrown at a crosshair target 8 m away lands within 0.3 m of the target's height-corrected point. That checks the 3° lift and gravity in the stand-in.
  - **R04:**
    - looking down at least 25° rolls the bowling ball from floor height, 0.6 m ahead, at 8 m/s at full power, with ω·r = v;
    - looking down less throws it overhand at 4 m/s at most.
  - **R05:**
    - the pouch holds 12 stones, 3 balls or 1 bowling ball;
    - when empty, it refills one every 3 s;
    - it doesn't refill while it isn't empty;
    - walking within 1.2 m picks a thrown stone back up.
  - **R06:** throwing 40 stones leaves at most 24 in the world. The oldest go back to the pouch, through the pool, with no `Instantiate` after warm-up.
  - **R07:** a stone thrown at 24 m/s uses `ContinuousDynamic` until it drops below 2 m/s. A swept check toward a 4 mm pane fixture registers the hit in the same step.
- [ ] **Step 2:** Run `-- R0`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 8.4: Picking anything up, and the fire extinguisher

**Files:**
- Create: `Scripts/Player/Grabber.cs`, `Scripts/Weapons/Extinguisher.cs`.
- Modify: `PlayerController.cs` (E: grab or drop; hold and release: throw. On touch, tapping an object grabs it, §6.7: "Press E, or tap the object". The tap point is raycast within reach. The throw uses the swing button's hold and release, and the drop uses a drop button that shows while something is held).
- Test: `Tests_R_Throw.cs`.

**Interfaces:**
- `Grabber : MonoBehaviour`, with:
  - `float reach = 2.5f, maxMass = 8f, holdDistance = 0.7f;`
  - `Rigidbody Held;`
  - `bool TryGrab(); void Drop(); void Throw(float power01);`
  - the hold is a PD controller on forces in FixedUpdate: ω0 = 12 rad/s, ζ = 0.9, force capped at 150 N. The held object keeps colliding.
  - The throw uses `ThrowPhysics.SpeedForEnergy(mass, 60, 24)`.
- `Extinguisher : MonoBehaviour`, with:
  - `float sprayCapacitySeconds = 10f, range = 5f, coneHalfAngle = 15f, pushForce = 6f;`
  - `float SprayLeft; bool IsEmpty;`
  - `void BeginSpray(); void EndSpray();`
  - `static Vector3 PushOn(Vector3 nozzle, Vector3 forward, Vector3 target, float mass, float range, float cone, float pushForce)`:
    - force = pushForce × (1 − d/range)² × cos-weight;
    - zero for masses over 1 kg, outside the cone, or beyond the range.
  - When the spray runs out, the hold-and-release action throws it (about 60 J). The spray emits pooled powder particles and leaves powder decals, at most 24.

- [ ] **Step 1: Write the failing tests.**
  - **R08:**
    - E picks up a loose item within 2.5 m that weighs ≤ 8 kg;
    - on touch, a tap on the item's screen position picks it up the same way;
    - it refuses a 9 kg item, a kinematic or anchored item, and anything 3 m away.
  - **R09:** a held bottle swept into the table registers a collision impact on the bottle, through `Breakable`. A hard enough sweep breaks it.
  - **R10:** releasing throws at 60 J, and E drops the item with no added speed.
  - **R11:** 10 s of spray empties it. After that, the action throws it at 5.2 m/s.
  - **R12:**
    - a paper sheet 1 m away is pushed harder than one 4 m away;
    - nothing beyond 5 m or outside the cone is pushed;
    - a wine glass in the cone takes no damage;
    - a 2 kg item isn't moved.
- [ ] **Step 2:** Run `-- R0` and `-- R1`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 8.5: The weapon menu, credits and the time hold

**Files:**
- Create:
  - `Scripts/UI/WeaponMenu.cs`, `WeaponCard.cs`, `CreditsPanel.cs`;
  - `Scripts/Core/Credits.cs`;
  - `Scripts/Editor/WeaponMenuBuilder.cs`.
- Modify:
  - `Feel/TimeControl.cs`: add `HoldScale` and `ReleaseScale`;
  - `Editor/TestRoomBuilder.cs`: the touch weapons button;
  - `Editor/RageRoomSetup.cs`: makes `Credits.asset` from `credits.json`.
- Test: `Tests_Q_Weapons.cs`.

**Interfaces:**
- `TimeControl.HoldScale(object owner, float scale)` and `TimeControl.ReleaseScale(object owner)`. When effects overlap (hit-stop, slow motion, holds), the slowest wins. When all of them end, the time scale returns exactly to 1 and the fixed step to the base step.
- `WeaponMenu : MonoBehaviour`, with:
  - `void Open(); void Close(); bool IsOpen;`
  - `bool available = true;` (Part 3 turns it off in the Challenge Hall);
  - Tab opens it on desktop, and a weapons button on touch;
  - it holds the time at 0.1.
- Each `WeaponCard` shows:
  - the thumbnail;
  - the name;
  - Power, Speed and Reach bars from `WeaponDef`;
  - and, on the Balls card, a baseball/football toggle.
- The grid is 6 × 3, in group order: Smash 9, Cut 5, Throw 3, Spray 1.
- `Credits : ScriptableObject`, with:
  - `[Serializable] struct Entry { string what, author, source, licence; } Entry[] entries;`
  - `const string MetaCreditLine = "Sound effects from the Oculus Audio Pack by Meta Platforms, Inc., used under CC BY 4.0 (creativecommons.org/licenses/by/4.0). Sounds were trimmed, layered and processed for this game.";`
- Text uses uGUI's legacy `Text` with the built-in `LegacyRuntime.ttf` font, so the owner never has to import TextMeshPro.

- [ ] **Step 1: Write the failing tests.**
  - **Q08** (Review Focus 3): open the menu
    - during a swing;
    - during a hit-stop;
    - during slow motion;
    - while holding a bottle.

    Each time:
    - `Time.timeScale` is 0.1 while the menu is open;
    - closing it brings the scale back to exactly 1 (or to the effect still running) and `fixedDeltaTime` to the base step;
    - the swing finishes and the held bottle stays held;
    - nothing logs an error.
  - **Q09:** 18 cards, in groups of 9, 5, 3 and 1, in a 6 × 3 grid.
  - **Q10:** clicking a card equips it and closes the menu. The Balls toggle switches `BallIsFootball`.
  - **Q11:** the bars come from physics: the sledgehammer has the most power, the knife the most speed, and the iron rod or katana the most reach.
  - **Q12:**
    - Credits lists every folder under `Assets/Models` and every recording source;
    - it includes `MetaCreditLine` word for word;
    - no entry has an empty licence.
  - **Q13:** on touch, a weapons button opens the menu.
- [ ] **Step 2:** Run `-- Q`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run, then the full suite (the J tests cover TimeControl's other effects). Expected: pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes. Expect `Font` and `Resources.GetBuiltinResource` to match. Snapshot `m8-weapons`.

---

## Milestone 9: Sound (§6.9)

### Task 9.1: The recordings

**Files:**
- Create:
  - `$K/Tools/ContentGen/audio/build_sounds.py`;
  - `$K/Tools/ContentGen/audio/sound_list.json`, which maps source files to sound ids and layers;
  - `$K/Assets/_Project/Audio/Recorded/**.wav`;
  - `$K/Assets/_Project/Audio/Recorded/sounds.json`.
- Modify: `Editor/AudioContent.cs`:
  - `internal static SoundSet Recorded(string id, SoundChoice.Layer layer)`;
  - importer settings: one-shots ADPCM with Decompress On Load, loops Vorbis.
- Stand-ins: `AudioImporter.defaultSampleSettings` and `AudioImporterSampleSettings { loadType, compressionFormat }`.
- Test: `Tests/Tests_S_Sound.cs`.

**The sources.** Both are blobless clones with no working tree, and both packs are Ogg Vorbis files:
- Kenney's pack: `/home/user/boyquotes/kenney-impact-sounds-for-godot`, with 130 files under `addons/kenney impact sounds/`.
- Meta's pack: `/home/user/facebookincubator/meta-open-sound`, with 508 files under `corpora/oculus-audio-pack/`. Its category lists are in `index/*.json`, and its checksums in `SHA256SUMS`.

Export only the files `sound_list.json` names, into a new empty directory: `git -C <repo> --work-tree=$S/dl_sounds/<pack> checkout HEAD -- <paths>`. That fetches just those blobs from GitHub. Check the Meta files against `SHA256SUMS`. `soundfile` decodes Ogg Vorbis.

**Processing:**
- decode, trim the silence, normalise to −1 dBFS peak;
- mono, 44.1 kHz, 16-bit; the room tone stays stereo.

**The gap sounds for Part 1**, built by layering and processing the recordings:
- shatter variety;
- rolling glass and ceramic loops (strings of real micro-impacts);
- electronics crackle;
- the extinguisher hiss;
- the bowling ball's roll and thump.

`sounds.json` lists, for each sound: `id`, `layer` (light/medium/heavy/any), `kind` (oneshot/loop), `files[]`, `source`, `licence` and `credit`.

- [ ] **Step 1: Write the failing tests.**
  - **S01:** every material preset has light, medium and heavy hit and break recordings, with at least 3 takes each.
  - **S02:**
    - one-shots are ADPCM with Decompress On Load, and loops are Vorbis;
    - the estimated memory is ≤ 30 MB, counting WAV seconds × 44.1 k × 2 bytes ÷ 3.5 for ADPCM and ÷ 10 for Vorbis.
  - **S03:** every recording has a source and a licence, and every CC BY one appears in Credits.
- [ ] **Step 2:** Set up the audio tools: `uv venv $S/venv-audio && uv pip install --python $S/venv-audio numpy soundfile scipy`. Export the listed files as above. Then run `$S/venv-audio/bin/python -I build_sounds.py --kenney $S/dl_sounds/kenney --meta $S/dl_sounds/meta --list sound_list.json --out $K/Assets/_Project/Audio/Recorded`. Expected: every id is written, with a summary of the total seconds.
- [ ] **Step 3:** Implement the `AudioContent` changes. Run `-- S0`. Expected: pass.
- [ ] **Step 4:** Nobody can listen in this container, so check the sounds by measurement instead.
  - Render one spectrogram sheet per material, with the light, medium and heavy takes side by side, into `$S/audio_preview/*.png`, and look at each.
  - Expected: each layer is louder than the one below and carries more low-frequency energy. No take clips (peak ≤ −1 dBFS), and none starts with more than 10 ms of silence.
  - Redo any that fail.
  - The owner's play test is the real listening check, and it's on the Task 12.3 checklist.
- [ ] **Step 5:** Checkpoint.

### Task 9.2: Choosing sounds by physics

**Files:**
- Create: `Scripts/Audio/LayeredSound.cs`, `SoundChoice.cs`.
- Test: `Tests_S_Sound.cs`.

**Interfaces:**
- `[Serializable] public class LayeredSound { SoundSet light, medium, heavy; float mediumAt, heavyAt; SoundSet Pick(float impulse, float random01); }`.
- `SoundChoice` (static), with:
  - `enum Layer { Light, Medium, Heavy }` and `enum ContactMotion { None, Rolling, Sliding }`;
  - `Layer PickLayer(float impulse, float mediumAt, float heavyAt, float random01)`: the bands overlap by ±15% around each threshold, and the layer is drawn at random inside an overlap;
  - `float Volume(float impulse, float loudImpulse)` = clamp01(1 + 0.5·log10(J/J_loud));
  - `float SizePitch(float size, float referenceSize, float random01)`: (ref/size)^0.5, clamped to ±25%, then ±4% random;
  - `bool HeavyThud(float mass)`, true when mass ≥ 5 kg;
  - `void SurfaceMix(float objectHardness, float surfaceHardness, out float objectGain, out float surfaceGain)`: each side's hardness share, scaled so the louder side is 1;
  - `ContactMotion Classify(float slipSpeed, float spinSpeedAtContact)`: Rolling when slip < 0.05 and spin > 0.05; Sliding when slip > 0.2; otherwise None;
  - `float LowPassCutoff(float distance)`: 22,000 Hz at ≤ 1 m down to 5,000 Hz at ≥ 15 m, log-linear in between;
  - `float ReverbMix(float distance)`: 0.1 at 1 m up to 0.8 at 15 m;
  - `bool Audible(float loudness, float distance)`: loudness × (1/distance) ≥ 0.01.

- [ ] **Step 1: Write the failing tests.**
  - **S04:** the layer bands, including both possible layers inside an overlap.
  - **S05:** volume is 1 at J_loud and 0 at J_loud/100.
  - **S06:**
    - a 5 cm shard is pitched higher than a 30 cm bottle;
    - the pitch stays within ±29% including the random part;
    - a heavy thud plays at 5 kg and up.
  - **S07:** steel on rubber gives the steel side more gain.
  - **S08:** rolling, sliding and none each classify correctly.
  - **S09:** the cutoff is 22 kHz at 1 m, 5 kHz at 15 m, and it never rises with distance; the reverb mix only ever rises.
  - **S10:** a 0.05-loud sound 10 m away isn't audible.
- [ ] **Step 2:** Run. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 9.3: `ImpactAudio` v2: voices, loops and the room

**Files:**
- Modify: `Scripts/Audio/ImpactAudio.cs`.
- Create: `Scripts/Audio/RollingSounds.cs`.
- Modify: `Editor/NeonRoom.cs` (adds an `AudioReverbZone` sized to the room, and a 2D room-tone source).
- Stand-ins: `AudioLowPassFilter.customCutoffCurve`, `AudioSource.SetCustomCurve(AudioSourceCurveType, AnimationCurve)`, `AudioReverbZone`, `AudioReverbPreset`.
- Test: `Tests_S_Sound.cs`; F01 updated.

**Interfaces:**
- `ImpactAudio` has 24 voices: 18 one-shots and 6 loops. Each voice has an `AudioLowPassFilter` whose cutoff curve follows `SoundChoice.LowPassCutoff`, and a `ReverbZoneMix` custom curve from `SoundChoice.ReverbMix`.
  - `static void PlayLayered(LayeredSound s, Vector3 p, float impulse, float size, float mass, Object source)`;
  - `static int RequestLoop(object owner, SoundSet set, Vector3 p, float volume, float pitch)`;
  - `static void UpdateLoop(int handle, Vector3 p, float volume, float pitch)`;
  - `static void ReleaseLoop(int handle)` (150 ms fades);
  - `static bool TryClaim(Object source)`: false within 60 ms of the same source's last sound.
  - Priority is loudness at the listener, so the quietest voice is stolen first.
- `RollingSounds` (singleton) gives the 6 loops to the loudest rolling or sliding contacts reported by `RealWorldPhysics`. The bowling ball's loop also plays one thump per turn: when its accumulated angle passes 2π.

- [ ] **Step 1: Write the failing tests.**
  - **S11:**
    - 30 one-shots at once play at most 18, and the loudest at the listener win;
    - loops never take one-shot voices;
    - the voice total is 24. Update A03 and F01 from 20 to 24 voices (reason: §6.9 Mix).
  - **S12:**
    - a bottle rolling at 1 m/s gets a loop whose volume and pitch rise with speed;
    - it fades in over 150 ms (±1 frame) and out over 150 ms when it stops.
  - **S13:** a second sound from the same object within 60 ms is dropped.
  - **S17:** a bowling ball rolling 2 m at r 0.108 thumps 2 m/(2π·0.108) ≈ 2.95 → 2 or 3 times.
  - **S18:** the scene has an `AudioReverbZone` covering the room and a looping 2D room-tone source.
- [ ] **Step 2:** Run. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 9.4: Wiring sounds to breaks, falls, weapons and fallbacks

**Files:**
- Modify:
  - `Breakable.cs`:
    - on `Separated`, the crack, the break body by `BreakKind`, and debris;
    - on collisions, `PlayLayered` for both sides: this object's preset, and the other side's `ImpactSurface` or preset, at the gains from `SurfaceMix`;
    - the thud for 5 kg and up;
  - `PieceGroup.cs`: debris landings, pitched by size and rate-limited;
  - `MeleeWeapon.cs`: whoosh by speed, the weapon's own material layer, slice by material, scrape on glancing hits on hard surfaces, and the chop thunk;
  - `Editor/DefaultContent.cs`: each preset's layered sounds from the recordings, with 3.2's synthesized sounds as the fallback;
  - `Feel/FeelSettings.cs`: `ComicSoundsEnabled`;
  - tests F02, F03, K01–K07.
- Test: `Tests_S_Sound.cs`.

- [ ] **Step 1: Write the failing tests.**
  - **S14:**
    - a Chip plays only the crack;
    - a Split plays the crack and the medium break body;
    - a Shatter plays the crack and the big break body;
    - debris landings are capped at 8 per second per object.
  - **S15** (Review Focus 5): with the recordings folder missing, Setup fills every preset from 3.2's synthesized sounds, logs one warning, and fills in the recordings on the next Setup once they arrive.
  - **S16:**
    - the frying pan's boing plays only on solid hits (impulse ≥ 40% loud) to round targets: a bust, a melon or a pumpkin;
    - it never plays on a plate;
    - `ComicSoundsEnabled = false` stops it;
    - the pan's ring plays every time.

  - **S19:** both sides of a contact sound, and heavy things thud (§6.9 points 2–4):
    - a bottle dropped on the concrete floor plays the Glass hit layer and the floor's concrete layer, with the gains from `SurfaceMix`;
    - a bottle dropped on the rubber mat plays the glass louder than the mat;
    - a 9 kg CRT TV landing adds the thud, and a 0.5 kg bottle doesn't;
    - a sound below `Audible` at the listener isn't played at all.

  Update F02, F03 and K01–K07: the same intent, now against recorded layers. Reason: §6.9.
- [ ] **Step 2:** Run `-- S1`, `-- F0` and `-- K0`. Expected: fail.

  (S19 is in Task 9.4's tests, so `-- S1` covers it.)
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run, then the full suite. Expected: pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes and snapshot `m9-sound`.

---

## Milestone 10: The safety visor (§6.14)

### Task 10.1: What hits the visor, and how it behaves

**Files:**
- Create: `Scripts/FX/VisorItemKind.cs`, `VisorHits.cs`, `Visor.cs`.
- Modify:
  - `Feel/FeelSettings.cs`: `VisorEffectsEnabled`;
  - `Editor/TestRoomBuilder.cs`: puts `Visor` on the camera and pools 24 quads under it.
- Test: `Tests/Tests_V_Visor.cs`.

**Interfaces:**
- `public enum VisorItemKind { GlassShard, Scratch, Chip, DustSmudge, Splinter, Juice, Seed, Powder, WaterDrop, Spark }`.
- `VisorHits` (static), with:
  - `bool PathCrossesCamera(Vector3 p0, Vector3 v, Vector3 camPos, Vector3 camForward, float nearPlane, float window, float radius, out float t, out Vector3 hitPoint)`, with window 0.2 s;
  - `Vector2 ScreenPoint(Camera cam, Vector3 hitPoint)`;
  - `bool InRange(float distance)`: ≤ 3 m;
  - `int PickTowardCamera(IReadOnlyList<Vector3> pieceVelocities, Vector3 breakPoint, Vector3 camPos, float spreadHalfAngle, int max, List<int> picked)`: up to 3 pieces whose redirect toward the camera stays within the break's spread, used for heavy breaks within 2 m;
  - `VisorRule RuleFor(RealMaterial m, out VisorItemKind kind)`, from the table below.
- The rules, with lifetimes:

| What broke | What sticks | Lifetime |
|---|---|---|
| Glass | a shard that slides down, plus a scratch | 1.5 s; the scratch lasts 3 s |
| Ceramic or stone | a chip that bounces off, plus a dust smudge | the chip 0.3 s; the smudge 1.5 s |
| Wood | a splinter, plus dust | 1.5 s |
| Food | juice that runs down; melons and pumpkins also leave a seed or two that stick, then slide | juice 2 s; seeds 2.5 s |
| Powder | a white dusting | 2 s |
| Water | drops that run down | 2 s |
| Electronics | a spark | 0.15 s |

- `Visor : MonoBehaviour`, with:
  - `int ActiveCount`;
  - `void Hit(VisorItemKind kind, Vector2 screenPoint)`;
  - at most 24 items, and the oldest fades first;
  - the centre region has a radius of 12% of the screen height, and nothing stays in it longer than 0.5 s: it slides out or fades;
  - each hit plays a tick, or a soft splat for juice and water;
  - it listens to `Breakable.AnySeparated`.

- [ ] **Step 1: Write the failing tests.**
  - **V01:**
    - a piece fired at the camera from 1.5 m at 8 m/s hits the visor where its path crosses the near plane, within 2 px;
    - its group is released to the pool at that moment, so nothing passes into the camera (§6.14: "Those pieces stop at the visor").
  - **V02:** a break 3.5 m away never reaches the visor.
  - **V03:**
    - a heavy break 1.5 m away sends 1–3 pieces at the visor, each redirected by no more than the spread angle;
    - their target points lie outside the centre region, because §6.14 says they are "mostly toward the edges".
  - **V04:** each material gives its kind and lifetime from the table.
  - **V05:** 30 hits leave 24 items, and the 6 oldest were faded.
  - **V06:** a hit at the screen centre is out of the centre region within 0.5 s.
  - **V07:** `VisorEffectsEnabled = false` stops all visor items.
  - **V08:** each hit plays one tick; juice and water play a splat.
  - **V10:** spraying the extinguisher at a wall within 1 m adds a Powder item.
- [ ] **Step 2:** Run `-- V`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 10.2: The shader that bends the view, and its fallback

**Files:**
- Create:
  - `$K/Assets/_Project/Shaders/VisorDrop.shader`;
  - `$K/Assets/_Project/Art/Visor/*.png`: alpha masks and normal maps for each kind, made by `make_textures.py`.
- Modify:
  - `Editor/RoomLook.cs`: `EnsurePipeline` switches on the URP asset's Opaque Texture;
  - `Visor.cs`: chooses the material;
  - test L13.
- Test: `Tests_V_Visor.cs` (V09).

**Interfaces:**
- `Shader "RageRoom/VisorDrop"`:
  - Tags: `RenderPipeline=UniversalPipeline`, `Queue=Transparent+100`, `RenderType=Transparent`;
  - `ZWrite Off`, `ZTest Always`, `Blend SrcAlpha OneMinusSrcAlpha`;
  - properties `_MainTex` (the alpha mask), `_NormalMap`, `_Refraction` (default 0.02), `_Tint`, `_Highlight`;
  - the fragment reads `SampleSceneColor(screenUV + n.xy * _Refraction)` from `DeclareOpaqueTexture.hlsl`, then adds the highlight.
- Fallback: when `Shader.Find("RageRoom/VisorDrop")` is null, or `!shader.isSupported`, or `!LevelBudgets.VisorRefraction`, use a transparent `Universal Render Pipeline/Unlit` sprite material.

- [ ] **Step 1: Write the failing tests.**
  - **V09:** with the shader missing, with it unsupported, or at Low, the visor uses the sprite material. Otherwise it uses the refraction material.
  - **L13:** the Opaque Texture is on in every quality level, and Setup says so.
- [ ] **Step 2:** Run. Expected: fail.
- [ ] **Step 3: Implement.** Model the shader on URP 17's unlit transparent template.
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes and snapshot `m10-visor`. The shader can only be checked in Unity; it goes on the owner's play-test checklist (Task 12.3).

---

## Milestone 11: The Neon Room (§6.10)

### Task 11.1: The room comes from a layout file, and the stand-in boxes go

**Files:**
- Create:
  - `$K/Assets/_Project/Data/Rooms/NeonRoom.layout.json`;
  - `Scripts/Editor/RoomLayout.cs`, the DTO and loader;
  - `Scripts/Editor/TestRoomBuilder.Layout.cs`, which places items by the layout using `ItemBuilder.EnsureItem`.
- Delete:
  - `Scripts/Editor/TestRoomBuilder.FreeModels.cs`;
  - the 13 stand-in items, plus `MakeChair` and its Assembly, in `TestRoomBuilder.cs`.
- Modify:
  - `NeonRoom.cs`: the room shell is 14 × 10 × 3 m;
  - `Tests/Framework.cs`;
  - the 3.2 tests that use stand-in items, as listed in Step 1: B01–B07, C01–C06, D02–D06, E01–E04, F03, G05, I01, J04, J06, J07, J15, J16, J18, J19, J23, J24, J26, J28, K07 and M01–M12.
- Test: `Tests/Tests_W_Room.cs`.

**Interfaces:**
- The layout format:

```json
{ "version": 1, "room": {"size": {"x":14,"y":3,"z":10}},
  "start": {"position": {"x":0,"y":0,"z":-3.5}, "yaw": 0},
  "zones": [ {"name": "Kitchen", "min": {"x":-7,"z":2}, "max": {"x":-3.5,"z":5}} ],
  "items": [ {"item": "dinner_plate", "zone": "Kitchen", "position": {"x":-6.2,"y":0,"z":4.6}, "yaw": 90,
              "stand": "on:kitchen_shelves#2", "count": 6, "stack": "pile"} ] }
```

  - `stand` is `floor`, `on:<item>[#shelf]` or `fixed`.
  - `stack` is `none`, `pile` or `row`.
- **Zones,** in metres, x from −7 to 7 and z from −5 to 5. The exact positions are the builder's call (§8).

| Zone | x | z | What's in it |
|---|---|---|---|
| Kitchen | −7 to −3.5 | 2 to 5 | counter, dishwasher with plates and glasses, shelves of plates, bowls, glasses and mugs, stove, kettle, pot, cutting board, brass pan on a hook |
| Dining | −7 to −4.5 | −1 to 2 | 3.2's table, 2 chairs and ceiling lamp, a vase |
| Bedroom | −7 to −3.5 | −5 to −1.5 | empty in Part 1; the bed arrives in Part 2 |
| Party table | −1.5 to 1.5 | 2.5 to 4.5 | the round table and the champagne tower, with the steel throwing wall behind it |
| Office | 3.5 to 7 | 2 to 5 | desk, monitors, keyboard and mouse, phone, stapler, stationery, desk lamp, printer on a stand, water cooler, Wet Floor sign, wall clock |
| Gallery | 4.5 to 7 | −1.5 to 2 | bust, cat and horse statues on plinths, the ornate mirror |
| Living | 3.5 to 7 | −5 to −1.5 | 2 CRT TVs, boombox, radio, laptop, the low table with vases and the tea set, the aquarium on its stand |
| Rack area | −3 to 3 | −5 to −3 | the weapon rack on the south wall with a rubber gym mat in front of it, the fruit and cake table with watermelons and pumpkins, crates, a cardboard box, plastic bottles, 2 trash cans |

  The centre (x −3 to 3, z −1.5 to 2) is kept clear for swinging and for Part 2's hanging things.
- Instances are named by `displayName`. That keeps the 3.2 tests' lookups working ("Wine Bottle", "Coffee Mug", "Keyboard").

- [ ] **Step 1: Write the failing tests and re-target the 3.2 ones.**
  - **W01:** each zone holds its items from the table, inside its rectangle.
  - **W02:**
    - no breakable in the room uses a `Mesh.Box` stand-in or `GridFracture` output;
    - the 8 stand-in names with no 4.0 item are gone: Beer Bottle, Mason Jar, Office Printer, Old Monitor, Porcelain Toilet, Terracotta Pot, Car Windshield (laminated) and Wall Mirror;
    - the other 5 of 3.2's 13 stand-in names now belong to real models: Wine Bottle, Keyboard, Coffee Mug, Dinner Plate and Pine Crate.
  - 3.2's whole floor was black rubber gym mats. The 4.0 floor is concrete (§6.10 photo textures, §6.13 calibration), so a glass knocked off a table now breaks, as it would in the real world. The rubber stays only as the gym mat in front of the rack (W04).
  - **W03:** nothing overlaps. Everything stands on the floor or on what the layout names, or is fixed in place.
  - **W04:** the room's surfaces:
    - the floor is Concrete;
    - the steel throwing wall behind the party table is Steel;
    - a rubber gym mat lies in front of the weapon rack, carried over from 3.2 so C01 keeps its meaning.

    Each surface's `ImpactSurface.material` is set.
  - **W05** (Review Focus 5): with 3 items' folders removed, the room still builds and the dialog lists exactly those 3. The 3.2 M07 test becomes this one.
  - **Re-targeted 3.2 tests.** Each gets the reason "§6.10: the stand-in boxes are removed". The names change like this:

    | 3.2 stand-in | 4.0 item | Tests |
    |---|---|---|
    | Porcelain Toilet | Marble Bust | B02, B03, C05, G05, J06, J07, J15, J16, J18, J19, J24, J26, J28 |
    | Mason Jar | Tumbler | C05, D03, D05, L01 |
    | Beer Bottle | the second Wine Bottle, `Room.Get("Wine Bottle", 1)` | B05, C04, D04, L01 |
    | Wall Mirror | Ornate Mirror | B03, B06, G05 |
    | Car Windshield (laminated) | a laminated pane built in the test | B04 |

    These names stay, and now point at real models: Wine Bottle, Pine Crate, Keyboard and Coffee Mug.

    Where a test's meaning changes:
    - **B02:** the bat is blocked by the Marble Bust with a hit-stop. At most it chips it, and `IsBroken` stays false. The sledgehammer breaks it in 2–3 blows.
    - **J06:** "glass crunches, the bust jolts, a tap does nothing".
    - **C01:** a wine bottle dropped from 1 m survives on the rubber mat and breaks on concrete. Dropped from 30 cm, it survives on concrete (§6.13).
    - **B07:** the office Keyboard's keys fly off in clumps.
    - **E01–E04 and J04:** each builds its own jointed chair in the test (`Fixtures.MakeJointedChair`), because the room's chairs are glued graphs now.
  - **M tests:**
    - M03, M04, M05, M06, M09, M10, M11 and M12 are kept, re-targeted to the 4.0 catalogue:
      - M03: the Ornate Mirror and the wall clock hang, and the desk lamp is clamped to the office desk;
      - M04: the dining lamp hangs over the dining table;
      - M05 and M06: rebuilding reuses prefabs and keeps the owner's changes;
      - M09: light counts;
      - M10: the first-run offer;
      - M11 and M12: normal maps.
    - M01 and M02 count "all twelve" free models. W01 and W03 replace them, and they're deleted with that reason.
  - **Retired 3.2 tests:**
    - L12 (the windshield's crack marker): there's no windshield in 4.0.
    - M07: W05 replaces it.
    - M08 (the room without the free models): there are no stand-ins to fall back on, and W05 covers missing items.
- [ ] **Step 2:** Run `-- W0`, `-- B0`, `-- C0`, `-- D0`, `-- E0`, `-- J` and `-- M`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run, then the full suite. Expected: all pass.
- [ ] **Step 5:** Checkpoint.

### Task 11.2: HERE, the photo textures and the lights

**Files:**
- Modify:
  - `$K/Tools/ContentGen/make_textures.py`: add `paint_here()` in the same neon style as RAGE, using its H, E and R glyphs;
  - `RoomLook.cs`: `PaintRage` → `PaintHere = "Room_Paint_Here"`; remove the RAGE glow card; the floor, walls and shelving get Poly Haven photo textures at real size;
  - `NeonRoom.cs`: tubes, lamps and decals for the bigger room. BREAK and SMASH stay; HERE goes where RAGE was;
  - tests L01–L11 and L14.
- Test: `Tests_W_Room.cs`.

- [ ] **Step 1: Write the failing tests.**
  - **W06:**
    - no texture, material, object name or UI string contains "rage" (case-insensitive), apart from the internal names allowed by Global Constraints;
    - a "HERE" decal exists where RAGE was, and no RAGE glow remains.
  - **W07:**
    - the floor, walls and shelving use photo textures at real size;
    - no tile is lit by more than 4 lights (L02);
    - the reflection probe covers the 14 × 10 m floor (L03).

  Update L01–L11 and L14 to the new layout, with the reason "§6.10: bigger room, photo textures, HERE".
- [ ] **Step 2:** Run `-- W0` and `-- L`. Expected: fail.
- [ ] **Step 3: Implement.** Regenerate the textures with `python3 -I $K/Tools/ContentGen/make_textures.py`.
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 11.3: Stacks that stand: the champagne tower, shelves and racks

**Files:**
- Create: `Scripts/Editor/ChampagneTower.cs`, `EditorSettle.cs`.
- Modify: `TestRoomBuilder.Layout.cs`, so that stacked items get `BodyClass.Stacked` and `startAsleep`.
- Stand-ins: `Physics.simulationMode`, `SimulationMode`, `Physics.Simulate(float)` (a no-op without a solver).
- Test: `Tests_W_Room.cs`.

**Interfaces:**
- `ChampagneTower.Build(Transform table, int tiers)` reads `Data/Rooms/ChampagneTower_<tiers>.json` (Bullet's settled poses), with tiers = `LevelBudgets.ChampagneTiers`.
- `EditorSettle.Settle(GameObject root, float seconds = 2f)`:
  - switches `Physics.simulationMode` to `Script`;
  - steps at 1/120 s;
  - restores the mode;
  - writes the poses back;
  - puts the settled bodies to sleep.

  It runs on the tower, the plate shelves and the dishwasher racks when the room is built.

- [ ] **Step 1: Write the failing tests.**
  - **W08:** at High, the tower has 30 coupes in tiers of 16, 9, 4 and 1, at the Bullet poses (±1 mm). No two coupes overlap, and every coupe is asleep at Play.
  - **W09:** the stacked plates, the coupes and the dishwasher's contents use `Stacked` (12/4 iterations) and start asleep.
  - **W10** (Review Focus 2): a full bat swing into the tower's bottom tier breaks or knocks down coupes. If 30 of them break in one frame, at most 80 new bodies appear, the rest are dust, and nothing throws.
- [ ] **Step 2:** Run. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run. Expected: pass.
- [ ] **Step 5:** Checkpoint.

### Task 11.4: Items that do things: screens, the printer, the cooler and the dishwasher door

**Files:**
- Create:
  - `Scripts/Items/ScreenGlow.cs`;
  - `Printer.cs`;
  - `LeakingBottle.cs`;
  - `Puddle.cs`;
  - `DishwasherDoor.cs`.
- Test: `Tests_W_Room.cs`; X21 is finished here.

**Interfaces:**
- `ScreenGlow`:
  - emissive on, with a hiss loop, while whole (§6.2: "Screens glow and hiss until they break");
  - on a separation that includes a Glass piece, it flickers for 0.6 s, sparks, then goes dark and silent.
- `Printer`:
  - when it takes damage with impulse ≥ 30% of loud, it throws 2–5 pooled paper sheets (`RealBody.flutters`, plate chord 0.21 m) out of its tray, 1 m/s upward and forward;
  - at most 6 sheets per printer.
- `LeakingBottle` (on the cooler bottle, Polycarbonate CrackOnly):
  - each damaging hit adds a crack, and each crack leaks 0.05 kg/s;
  - `Rigidbody.mass` drops to the empty bottle's 0.7 kg;
  - it plays a water-flow loop;
  - it feeds a `Puddle`.
- `Puddle`:
  - a decal whose radius grows with the leaked volume (0.002 m of depth);
  - registered as a `WetPatches` patch.
- `DishwasherDoor`:
  - latched (kinematic) until E or an impulse ≥ 15 N·s;
  - then a `HingeJoint` with limits of 0–95°.

- [ ] **Step 1: Write the failing tests.**
  - **W11:** E opens the dishwasher door, and a 20 N·s hit opens it too. A 5 N·s hit doesn't.
  - **W12:** a hard hit on the printer throws 2–5 sheets, and each falls more slowly than free fall.
  - **W13:** a cracked cooler bottle loses mass at 0.05 kg/s per crack, down to 0.7 kg. The puddle grows, and friction inside it is 0.35×.
  - **W14:** a screen glows and hisses until its glass breaks, then flickers, sparks and goes silent.
  - **X21:** blunt cracks the cooler bottle and starts the leak.
  - **W15:** the whole room stays within §6.12's fixed budgets at High, where they can be counted offline:
    - ≤ 200 intact breakables;
    - ≤ 600k triangles across every intact item's LOD0;
    - repeated items share one mesh and one material per surface (coupes, plates, glasses, crates), so the SRP Batcher can batch them. No instance gets its own material copy;
    - ≤ 300 MB of texture memory on iPhone, counting each texture at its iPhone maximum size as ASTC 6×6 (3.56 bits per pixel, plus a third for mipmaps).

    Draw calls and frame time can only be measured in Unity, so they go on the play-test checklist.
- [ ] **Step 2:** Run. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run, then the full suite. Expected: all pass.
- [ ] **Step 5:** Checkpoint, then the audit in both modes and snapshot `m11-room`.

---

## Milestone 12: Ship 4.0

### Task 12.1: The version, settings and documents

**Files:**
- Modify:
  - `RageRoomSetup.KitVersion = "4.0"`;
  - `Feel/FeelSettings.cs`: `SettingsVersion = 4`. On load, a stored version below 4 resets to the defaults, as §6.20 says;
  - `README.md`;
  - `CLAUDE.md`: architecture, rules and budgets for the glue, RealPhysics, blades, the arsenal, sound and the visor;
  - `CHANGELOG.md`: a 4.0 section;
  - `Docs/DESTRUCTION_SYSTEM.md`: the glue model and its tuning;
  - `Docs/AUDIO.md`: recordings, layers and credits;
  - `Docs/BREAKABLE_MODELS.md`: the pipeline and how to add an item;
  - `Docs/ROADMAP.md`: parts 4.1–4.3;
  - `Tools/Verification/README.md`: the new groups.
- Test: `Tests_Q_Weapons.cs` (Q14).

- [ ] **Step 1: Write the failing test.**
  - **Q14:** with 3.2-style feel settings stored, loading resets them to the defaults and stores version 4. A second load keeps them.
- [ ] **Step 2:** Implement it. Run: pass.
- [ ] **Step 3: Update the documents.**
  - Every test group in the Verification README has a line.
  - The README says that in Part 1 the new Feel switches (visor effects, comic sounds) are `FeelSettings` values without a screen yet. The Settings screen comes in Part 3, like 3.2's other Feel settings.
  - The `CLAUDE.md` rules include:
    - the `ContactModifyEvent` thread rule;
    - "the bond solver and slicer allocate nothing per hit";
    - "content is data: add an item with its two JSON files".
- [ ] **Step 4:** Checkpoint.

### Task 12.2: Final verification

- [ ] **Step 1:** Run the full suite. Expected: `<n> passed, 0 failed`, with n ≥ 109 + the new tests.
- [ ] **Step 2:** Run `bash $S/plan_tools/audit.sh urp` and `... nourp`. Expected: all matched, with no `MISSING` or `MISMATCH`.
- [ ] **Step 3:** Run the Blender tests and `qa_model.check` on every item. Expected: everything passes.
- [ ] **Step 4:** Run `run_checks.py` again, then X01–X13. Expected: pass.
- [ ] **Step 5:** Checks on the whole kit:
  - `grep -RniE '\brage\b'` over the player-visible strings (UI text, decals, credits) finds nothing;
  - every folder under `Assets/Models` has a credit;
  - there are no `.meta` files;
  - no file contains a model identifier or the owner's personal details.

### Task 12.3: Package and deliver

**Files:**
- Create:
  - `$S/release/RageRoom_v4.0_Real/START_HERE.txt`;
  - `$S/release/RageRoom_v4.0_Real.zip`, split into `_part1of2` and so on if it's over 400 MB.

- [ ] **Step 1:** Stage `Project/` exactly as 3.2 was (`Assets`, `Tools`, `Docs`, `.github`, `README.md`, `CLAUDE.md`, `CHANGELOG.md`, `.gitignore`, `.gitattributes`). Add `contact_sheet_4.0.jpg` and `START_HERE.txt`.
- [ ] **Step 2:** `START_HERE.txt` covers:
  - **The clean replace:** close Unity, delete `Assets/_Project` and `Assets/Models`, copy in, reopen. The first run builds the room.
  - **Part 1's play-test checklist (§6.21):**
    - each weapon;
    - each material;
    - a fall, a roll, a throw and a cut;
    - near versus far sound;
    - the visor, including the shader's look;
    - the champagne tower;
    - the dishwasher, printer and cooler;
    - the weapon menu and its credits;
    - Profiler and Console checks.
- [ ] **Step 3:** Zip it and print the size. Unzip it into a fresh directory and run the full suite from there. Expected: all pass.
- [ ] **Step 4:** Send the zip and the contact sheet to the owner with `SendUserFile`.

---

## Appendix A: Part 1 item catalogue

Ids are file base names. PH means Poly Haven. Masses are the real-world targets that `massRange` is centred on. "Pieces" is the fracture count. The zone letters are: K kitchen, D dining, P party, O office, G gallery, L living, R rack area.

| Display name | id | Source | Preset | kg | Pieces | Zone |
|---|---|---|---|---|---|---|
| Dinner Plate (and printed-rim variant) | dinner_plate, dinner_plate_rim | modelled | Ceramic | 0.55 | 30–48 | K |
| Side Plate | side_plate | modelled | Ceramic | 0.35 | 30–40 | K |
| Bowl | bowl | modelled | Ceramic | 0.3 | 30–40 | K |
| Tumbler | tumbler | modelled | Glass | 0.25 | 40–56 | K |
| Wine Glass | wine_glass | modelled | Glass | 0.15 | 40–56 | K |
| Pint Glass | pint_glass | modelled | Glass | 0.4 | 40–60 | K |
| Coffee Mug | coffee_mug | modelled | Ceramic | 0.35 | 30–40 | K |
| Champagne Coupe | coupe | modelled | Glass | 0.18 | 40–48 | P |
| Dishwasher | dishwasher | modelled | Metal (door glass) | 40 | 8–12 | K |
| Electric Stove | electric_stove | PH | Electronics | 35 | 12–20 | K |
| Kettle | vintage_electric_kettle | PH | Metal | 1.2 | 6–10 | K |
| Enamel Pot | pot_enamel_01 | PH | Metal | 1.5 | 6–8 | K |
| Cutting Board | wooden_cutting_board | PH | Wood_Light | 1.0 | 16–24 | K |
| Brass Pan (on a hook) | brass_pan_01 | PH | Metal | 1.2 | 6–8 | K |
| Teapot, Teacup, Saucer, Sugar Bowl | tea_set_01_* | PH | Ceramic | 0.8 / 0.2 / 0.15 / 0.3 | 30–40 | L |
| Wine Bottle (3) | wine_bottle_a/b/c | PH wine_bottles_01 | Glass | 0.5 | 48–72 | K, R |
| Kitchen Counter, Kitchen Shelves, Hook Rail | kitchen_counter, kitchen_shelves, hook_rail | modelled | fixture | — | — | K |
| Dining Table, Dining Chair, Painted Chair | wooden_table_02, dining_chair_02, painted_wooden_chair_01 | PH | Wood_Heavy | 20 / 5 / 5 | 16–32 | D |
| Ceiling Lamp | modern_ceiling_lamp_01 | PH | Glass | 1.5 | 40–56 | D |
| Vase (4) | antique_ceramic_vase_01, ceramic_vase_01/02/03 | PH | Ceramic / Terracotta | 1–2 | 30–48 | D, L |
| CRT TV (2) | Television_01_CRT | PH | Electronics | 9 | 16–24 | L |
| Boombox | boombox | PH | Electronics | 3 | 12–16 | L |
| Radio | vintage_radio_transceiver | PH | Electronics | 4 | 12–16 | L |
| Laptop | classic_laptop | PH | Electronics | 2.2 | 12–20 | L |
| Low Table | coffee_table_round_01 | PH | Wood_Heavy | 12 | 16–24 | L |
| Aquarium, Aquarium Stand, Ceramic Castle, Plastic Plant | aquarium, aquarium_stand, aquarium_castle, aquarium_plant | modelled | Glass / Wood_Heavy / Ceramic / Plastic | 12 / 15 / 0.3 / 0.05 | 40–60 / 16–24 / 24–30 / 6–8 | L |
| Office Desk | metal_office_desk | PH | Metal | 45 | 6–10 | O |
| Monitor (2) | monitor | modelled | Electronics (screen glass) | 4 | 16–24 | O |
| Keyboard, Mouse | keyboard, mouse | modelled | Electronics | 0.9 / 0.1 | 30–60 keys in clumps / 6 | O |
| Desk Phone, Phone Base | phone, phone_base | modelled | Electronics | 0.2 / 0.3 | 8–12 | O |
| Stapler | vintage_stapler | PH | Metal | 0.4 | 4–6 | O |
| Stationery | stationery_supplies_* | PH | Plastic / Wood_Light | 0.01–0.05 | 6–8 | O |
| Desk Lamp | desk_lamp_arm_01 | PH | Metal + Glass | 1.5 | 8–12 | O |
| Laser Printer, Printer Stand, Paper Sheet | printer, printer_stand, paper_sheet | modelled | Electronics / Wood_Heavy / — | 9 / 10 / 0.005 | 16–24 / — / — | O |
| Water Cooler, Cooler Bottle | water_cooler, cooler_bottle | modelled | Plastic / Polycarbonate (CrackOnly) | 12 / 20 full | 8–12 / — | O |
| Wet Floor Sign | WetFloorSign_01 | PH | Plastic | 0.9 | 6–8 | O |
| Wall Clock (anchored) | wall_clock | PH | Glass + Plastic | 1.0 | 24–40 | O |
| Round Table | round_wooden_table_01 | PH | Wood_Heavy | 18 | 16–24 | P |
| Marble Bust | marble_bust_01 | PH | Stone | 15 | 24–40 | G |
| Cat Statue | concrete_cat_statue | PH | Stone | 8 | 24–32 | G |
| Horse Statue | horse_statue_01 | PH | Ceramic | 1.5 | 30–40 | G |
| Ornate Mirror (anchored) | ornate_mirror_01 | PH | Glass | 4 | 40–60 | G |
| Plinth (3) | plinth | modelled | fixture | — | — | G |
| Weapon Rack | weapon_rack | modelled | fixture | — | — | R |
| Fruit Table | fruit_table | modelled | Wood_Heavy | 15 | 16–24 | R |
| Apple, Pear, Pomegranate, Banana | food_apple_01, food_pears_asian_01, food_pomegranate_01, bananas | PH | Food | 0.2 / 0.25 / 0.3 / 0.12 | 8–12 | R |
| Carrot Cake, Chocolate Cake | carrot_cake, strawberry_chocolate_cake | PH | Food | 1.5 / 1.8 | 8–12 | R |
| Watermelon (3) | watermelon | modelled | Food | 6 | 10–20 (rind first) | R |
| Pumpkin (2) | pumpkin | modelled | Food | 5 | 10–20 (rind first) | R |
| Pine Crate (4, stacked) | wooden_crate_01 | PH | Wood_Light | 4 | 16–24 | R |
| Cardboard Box | cardboard_box_01 | PH | Cardboard | 0.4 | 6–12 | R |
| Plastic Bottle (3) | plastic_bottle_gallon | PH | Plastic | 0.12 | 6–8 | R |
| Trash Can (2) | metal_trash_can, metal_trash_can_rust | PH | Metal | 6 | 6–8 | R |
| Weapons (18) | see §6.6 and Task 8.2 | PH / modelled | — | §6.6 | — | rack |
