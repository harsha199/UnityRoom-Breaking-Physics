# How the Destruction System Works (and how to tune it)

The goal: when something breaks, it should behave the way that material does in the real world. That comes from three things: **real units, real collision physics, and per-material behaviour.** Unity's physics engine (PhysX) moves things; this kit decides *when* they break and *how* the pieces move.

> **Where the numbers come from.** Values marked *measured* come from the offline tests in `Tools/Verification`. They play the test room in a stand-in engine that has exact impulse maths but no PhysX solver. Treat them as good starting points: confirm them by feel in Play mode, and tune in the Inspector.

## 0. What 4.0 changed (read this first)

3.2 broke an object by swapping it for a pre-cut set of pieces and scattering them. 4.0 keeps the pre-cut pieces but decides *which* of them come away by how they are **glued** together. The full design, with every formula, is `Docs/specs/2026-12-13-realism-upgrade-design.md` (§6.2 is the glue). The short version:

1. **One runtime path.** Every breakable has a *break graph* (`BreakGraph`, read from its `.break.json`): the pieces, each with its volume, centroid, mass share and anchor flag, and the **bonds** between touching pieces, each with the area of the glued face and its normal. The Blender importer, the builder menus and the room all produce the same thing, and `Breakable` uses it for every hit, fall and cut.
2. **A hit loads the bonds near it.** The hit's impulse (scaled by how hard the striker is against the target, `HardnessFactor`) spreads over the bonds around the contact point, falling off with distance (`loadFalloff`, about a third at that many metres). A bond's capacity is `bondStrength` × its face area (× `strengthMultiplier`; bonds between chunks are `betweenChunkFactor` weaker). Loads under `noEffectFraction` of a bond's capacity do nothing, so a tap tips and a blow breaks.
3. **Cracks run.** When a bond breaks, `crackShare` of its overload passes on to its neighbours (up to 3 rounds), preferring bonds on the same plane. Glass has a high `crackShare`, wood a low one, so glass cracks across and wood stays local.
4. **Union-find says what is still together.** `BondSolver` keeps the pieces connected through unbroken bonds; the groups that are no longer connected to the anchored or biggest group leave as bodies of their own, with their own mass from their volume share. The solver reports what happened as a `BreakKind`: `Crack` (bonds broke, one piece), `Chip` (bits under 10% of the volume), `Split` (a few big parts) or `Shatter` (4 or more new groups, or the biggest part left is under half).
5. **Dust.** A group under `dustVolume` becomes particles, not a body.
6. **Nothing allocates per hit.** The solver, the slicer and the mesh pool work in buffers reserved when the item is created (a cut adds pieces into room reserved up front). This is a rule: see `CLAUDE.md`.
7. **Cuts.** A blade (`BladeEdge`, `Blade`) can cut a piece if the edge is sharp enough, the cut energy is at least the material's `cutResistance` times the cut area, and the material can be cut at all (infinity means a chop or a bounce). `MeshSlicer` cuts the closed mesh along the blade's plane, `CapTriangulator` fills the cut faces (holes included), and the halves become new pieces in the solver, with the bonds across the cut split between them. Slices come from `MeshPool`, so a cut doesn't allocate either.

### Heavy blows, marks and car glass

- **Wear.** A blow's stress fades within a few centimetres on wood and metal, so on big items it never reached the bonds. A swung blow of at least `wearImpulse` now also wears every bond of the piece it strikes: blows adding up to `wearBreakImpulse` N·s knock it free (bat about 12, sledgehammer about 43). Bonds inside a part take `wearInner` of it, so joints give first. Thrown and falling things never wear. `wearBreakImpulse` 0 (glass, ceramics) switches it off.
- **Marks.** A damaging hit that breaks nothing leaves the profile's crack or `markPrefab` (dent, splinter, scuff), from `MarkPool` (48 of each, made once).
- **Tempered glass** (`burstImpulse`): any blow that hard, anywhere on the pane, bursts all of it.
- **Laminated glass** (`givesWayAfter`, `heavyBlow`, `holeRadius`): a spiderweb at each blow; after `givesWayAfter` blows (a heavy one counts twice) a hole gives way, and later blows knock out more.
- Blow counts are pinned by `Tests_AN_Breaking`.

### Tuning the glue

Everything is in the material profile (`Assets/_Project/ScriptableObjects/Materials`) and each item's *Strength Multiplier*:

| Want | Change |
|---|---|
| Harder to break, same pattern | `bondStrength` up, or the item's *Strength Multiplier* up |
| A bigger hole around the hit | `loadFalloff` up |
| Longer cracks (glass that webs) | `crackShare` up; down for a clean local break |
| Chunks that come off whole before they shatter | `betweenChunkFactor` down |
| Less dust, more tiny pieces | `dustVolume` down |
| A TV screen that breaks before its casing | `glassBondFactor` down |
| Blades that cut it | `cutResistance` down (a number, not infinity) |

`Docs/PHYSICS_CHECKS.md` shows how the numbers were checked against Bullet. To change a material's feel, rerun that check (`Tools/PhysicsCheck/README.md`) so a change that breaks a spec line shows up.

### 4.0's other physics (`Scripts/RealPhysics`)

- **Real materials** (`RealMaterial`, `MaterialTable`): each item has a real material (oak, steel, glass, porcelain, rubber...) with a density, friction and bounce; its mass, centre of mass and inertia come from its own mesh (`MassProperties`), clamped to the range of masses that kind of thing really has.
- **Pairs.** Friction and bounce are looked up for the *pair* of materials that touch (`ContactPair`, `PairFriction`). `PairFriction` hooks PhysX's `ContactModifyEvent`, which can run on worker threads: **it only reads data copied out beforehand and never calls Unity's API.** `RollingContact` adds rolling resistance (a bowling ball slows on a carpet faster than on tile), `WetPatches` lowers friction under a puddle.
- **The step** is 1/90 s at the default graphics level (`LevelBudgets.PhysicsStep`); `BodyAccuracy` sets the solver iterations and continuous detection a body class needs (`BodyClass`: a small fast shard needs more than a wardrobe).

## 1. Real units (the most important rule)
Unity's physics assumes **1 unit = 1 metre**, mass in **kg** and gravity of 9.81 m/s². If a bottle is modelled 10× too big, it falls in slow motion and every number below stops making sense.

- Model at real size in Blender. **Apply scale** (Ctrl+A → Scale) before exporting. Keep each Breakable's own scale at (1,1,1).
- Give every Rigidbody its real mass. **Build Breakable From Selection** (menu 3, §5) guesses the mass from the file name (the *Guess* column below). Check its guess in the Inspector.

| Object | Typical mass | Guess | Object | Typical mass | Guess |
|---|---|---|---|---|---|
| Wine bottle (empty) | 0.5 kg | 0.5 | Office laser printer | 8–25 kg | 10 |
| Beer bottle | 0.2–0.35 kg | 0.3 | Keyboard | 0.7–1.2 kg | 0.9 |
| Mason jar | 0.35–0.45 kg | 0.4 | Monitor or TV shell | 5–10 kg | 7 |
| Drinking glass | 0.2–0.3 kg | 0.25 | Desk phone | ~1 kg | 1 |
| Glass vase | 0.5–3 kg | 1.5 | Wall clock | 0.3–1 kg | 0.4 |
| Dinner plate | 0.5–0.7 kg | 0.6 | Pine crate | 2–5 kg | 3 |
| Mug | 0.3–0.4 kg | 0.35 | Wooden pallet | 15–25 kg | 15 |
| Garden gnome (ceramic) | 1–3 kg | 2 | Wooden chair | 4–7 kg | 5 |
| Terracotta pot (20 cm) | 0.8–1.2 kg | 1 | Stool | 2–4 kg | 3 |
| Porcelain toilet | 30–55 kg | 35 | Hollow-core door | 10–15 kg | 12 |
| Porcelain sink | 15–25 kg | 20 | Desk | 15–40 kg | 20 |
| Wall mirror (60×90 cm) | 5–8 kg | 6 | Acoustic guitar | 2–2.5 kg | 2.2 |
| Car windshield | 12–15 kg | 13 | Laptop (1990s, 30 cm) | 2–3.5 kg | 2.5 |
| Pendant lamp's glass globe | 1–3 kg | 1.5 | CRT TV or monitor | 10–25 kg | 18 |
| Steel trash can with lid | 4–7 kg | 5 | Desk lamp (arm type) | 1.5–3 kg | 2 |

**Weapons.** *Strike mass* is the tool plus the share of your arm that moves with it. These are the test room's settings, on each weapon's **Melee Weapon** component:

| Weapon | Strike mass | Hardness | Bounce | Swing time | In play |
|---|---|---|---|---|---|
| Golf club | 0.6 kg | 1.0 (steel) | 0.5 | ×0.8 | Fast and springy. Great on glass, hopeless on porcelain |
| Baseball bat | 1.5 kg | 0.75 (wood) | 0.3 | ×1.0 | The all-rounder |
| Crowbar | 2 kg | 1.0 | 0.2 | ×1.1 | |
| Steel pipe | 2.5 kg | 1.0 | 0.2 | ×1.2 | |
| Sledgehammer | 5.5 kg | 1.0 | 0.1 | ×2.0 | Slow. The tool for toilets and sinks |

## 2. The physics of a hit
A weapon in your hand is moved by you, not by physics, so the physics engine treats it as infinitely heavy. A golf club would then bulldoze a toilet. Instead, `ImpactPhysics` uses the real two-body collision formula:

```
reduced mass   mu = 1 / (1/m_tool + 1/m_target_effective)
impulse        J  = (1 + e) * mu * v_approach                 (newton-seconds, N·s)
```

- A **light target** (bottle, 0.5 kg) takes a modest impulse and flies off.
- A **heavy target** (toilet, 35 kg) caps the impulse near the tool's own momentum, so light tools bounce off. That's why you need the sledgehammer, with no "tool tier" rules.
- **Off-centre hits** count the target's rotational inertia, so objects spin rather than fly.
- **Glancing blows** add Coulomb friction, so a sideways swipe drags things sideways.

**Bracing: what's behind it matters.** A bottle standing in the open gets knocked away, so only its own 0.5 kg resists. A keyboard lying on a desk, a plate on a pedestal hit from above, or a toilet on the floor *can't* move away, so it takes the whole blow, like metal on an anvil. The kit looks straight through what you hit. If something fixed is within 3 cm behind it, the hit is worked out as if the target couldn't move. If a loose object is behind it, both masses resist. Bracing decides how hard the target is hit; how it then moves still follows from its own mass. (*Measured:* the bat delivers 38 N·s to the floor-braced toilet.)

**Joined parts are backed by the whole structure.** A chair leg isn't 0.4 kg on its own: everything still joined to it resists too (§6).

**Hit detection doesn't depend on the frame rate.** Each swing is checked in 8° slices by sweeping spheres along the striking part (bat barrel, hammer head), so a 30 m/s swing can't skip through a thin pane. *Measured:* the same swing delivers 3.10, 3.10, 3.10 and 3.17 N·s at 120, 60, 30 and 15 fps. Every hit in a slice is kept, so a bottle sitting in a pile of shards is still hit (*measured:* a jar behind 40 loose shards).

**The swing slows as it hits things** (Δv = J / m_tool). Breaking glass barely slows the bat (*Break Momentum Absorption* 0.15); breaking porcelain uses up most of the swing (0.7). If a hit leaves the tool with 20% of its speed or less, the swing stops dead and recoils.

**What stops a swing:** walls, fixed furniture, and anything weighing at least twice the tool's strike mass. Debris and light loose objects never do; the swing ploughs through them.

**Aiming and reach.** The swing goes for whatever is under the crosshair, or the nearest thing within 10 cm of it (*Aim Assist Radius*; raise it for touch screens). Your hands shift up to 60 cm and reach up to 2 m from your eyes, so you can hit the floor in front of you. While you wind up, the kit rehearses both a sideways swing and an overhead chop, and keeps the one that reaches your target before anything that would stop it. Looking down more than 30° prefers the chop. *Measured:* 55 swings (5 weapons × 11 targets from the floor to 1.95 m) all hit what they were aimed at.

**Falls, throws and flying debris** use what the physics engine reports, with one fix: the kit takes the larger of the solver's impulse and *reduced mass × closing speed*. The solver spreads a corner landing over several physics steps, which would let a bottle survive a fall that breaks a real one.

**Hardness.** A softer surface stretches the impact over a longer time, so the peak force is lower. Damage is scaled by `striker hardness ÷ target hardness`, capped at 1. Walls, floors and furniture get their hardness from an **Impact Surface** component; anything without one counts as 1 (hard).

| Surface or tool | Hardness |
|---|---|
| Steel throwing wall, steel tools | 1.0 |
| Porcelain | 0.95 |
| Glass, laminated glass | 0.9 |
| Ceramic | 0.85 |
| Baseball bat | 0.75 |
| Plywood walls, pedestals, desk | 0.7 |
| Electronics | 0.7 |
| Wood and terracotta presets | 0.6–0.65 |
| The player's body | 0.35 |
| Black rubber gym mats | 0.3 |

*Measured:*
- A wine bottle survives a 2 m drop onto the mats and shatters from 1 m onto a hard floor.
- A mug survives a 4 m/s toss and a 12 m/s throw at the mats, and shatters when thrown at the steel wall at 12 m/s.
- The bat (0.75) on porcelain (0.95): 38 N·s × 0.79 ≈ 30 N·s, under the toilet's 36 N·s threshold, so the bat bounces off.

## 3. Damage → break (3.2's numbers; 4.0's glue is §0)
The threshold, integrity and hardness below still gate what a hit does, and the table is the 3.2-era tuning. In 4.0 the **glue** (§0) decides which pieces come away, and the presets (now 14: Plastic, Cardboard, Stone, Food and Polycarbonate are new) carry glue numbers as well. Read this table for the relative toughness of materials, not as exact current values.

Each material profile has:
- **Damage Threshold (N·s):** hits below this (after hardness) do nothing except push.
- **Integrity (N·s):** the total of (impulse − threshold) over all hits that breaks it.

On each object, the Breakable's **Strength Multiplier** scales both. For example, 2 makes it twice as strong (a thick vase vs. a thin wine glass).

**Tools → Rage Room → 1. Setup Project** creates these presets in `Assets/_Project/ScriptableObjects/Materials`. Running it again never overwrites them, so your tuning is safe.

| Preset | Threshold | Integrity | Hardness | Splash | Real-world behaviour it produces |
|---|---|---|---|---|---|
| Glass | 1.5 | 0.3 | 0.9 | 0.45 | A tap tips a bottle over; half a wind-up shatters it *(measured)* |
| Ceramic | 2.5 | 1 | 0.85 | 0.4 | Plates and mugs break in one good hit. A mug survives a toss but not the steel wall *(measured)* |
| Porcelain_Heavy | 36 | 45 | 0.95 | 0.2 | The bat bounces off; the sledgehammer breaks a toilet on the 2nd blow *(measured)* |
| Wood_Light | 8 | 12 | 0.6 | 0.15 | A crate snaps into boards in 1–2 hits |
| Wood_Heavy | 14 | 30 | 0.65 | 0.1 | Chairs and desks take full-body effort |
| Electronics | 6 | 25 | 0.7 | 0.2 | Printers take a few hits. Keyboards use Strength 0.3, so keys fly *(measured: all 44 pieces)* |
| Terracotta | 2 | 1 | 0.6 | 0.35 | Crumbles easily |
| Laminated_Glass | 4 | 40 | 0.9 | 0 | **Crack only:** spiderwebs and never falls apart, like a real windshield *(measured: 6 swings, 6 cracks, still in one piece)* |
| Metal | 6 | 12 | 0.95 | 0.1 | Thin steel: a hard blow knocks a bin's lid and handles off. Even small parts fly as solid pieces, never crumbs *(measured)*. Estimated, not measured: 2–3 full bat swings or one sledgehammer blow on a 5 kg bin. Clangs and sparks like the steel wall |

No test checks the rows without *(measured)* yet, so tune those by hand first.

**Reference impulses** (*measured* in the test room unless marked):

| Situation | Impulse | Result |
|---|---|---|
| Quick tap with the bat on a wine bottle | 1.1 N·s | Tips over |
| Half a wind-up on the bottle | 2.3 N·s | Shatters |
| Full bat swing on the bottle | 4.4 N·s | 54 shards, the fastest at 15.4 m/s |
| Textbook check: 1.5 kg bat at 17 m/s, square on a free 0.5 kg bottle | 7.0 N·s | Bottle leaves at 14 m/s |
| The same bat into a wall | 28 N·s | |
| 0.5 kg bottle landing after a 1 m fall (calculated) | ~2.2 N·s | Shatters on a hard floor; on the mats it counts as a third of that |
| Bat on the toilet (braced by the floor) | 38 N·s, ~30 after hardness | Bounces off |
| Sledgehammer on the toilet | 67, then 56 N·s | Breaks on the 2nd blow |
| Tap on the wooden chair | 6.5 N·s | The chair shifts and stays in one piece |

## 4. When it breaks: how the pieces move
1. Each piece gets **mass in proportion to its volume** (measured by the builder), but never less than *Min Fragment Mass* (2 g).
2. Each piece keeps the **object's own motion**, spin included: a falling bottle's shards keep falling, and a spinning mug's shards keep spinning.
3. The strike's momentum (× *Impulse Transfer*) is shared out **by mass, weighted by distance from the hit** (*Impulse Spread*). Pieces near the contact fly along the swing; far pieces mostly drop. Momentum is conserved, and tiny shards don't rocket away. *Measured:* momentum is conserved to 0.0000002 N·s; the nearest piece leaves at 8.0 m/s and the furthest at 3.2 m/s.
4. A modest outward **scatter** and some **tumble** go on top. Keep both small.
5. **Splash** (falls and throws only): part of the landing speed sprays sideways along the surface hit. A glass dropped on concrete sprays wide (0.45); a crate barely does (0.1–0.15). *Measured:* a bottle dropped 1 m sprays shards at about 1.6 m/s; a mug thrown at the wall at 12 m/s sprays pieces at 3.2 m/s.
6. Pieces start on the `DebrisFresh` layer and **ignore each other for 0.15 s**, with gentle de-penetration, so pieces that spawn touching don't explode apart. They use continuous collision detection, so fast shards can't pass through walls.
7. Pieces smaller than *Small Fragment Fraction* of the volume become **particles**, if the profile has a *Small Debris Effect*. Metal has neither: steel doesn't crumble, so a bin's handle or a rivet stays a solid piece.
8. Anything resting on the broken object **wakes up and falls**, however big the heap (*measured:* 150 of 150 pieces).

## 5. Real objects: Blender → Unity

### Fracture in Blender (free)
Install the Cell Fracture extension: Blender → Edit → Preferences → **Get Extensions** → search "Cell Fracture" → Install. It is listed as compatible with Blender 4.2 LTS and newer, but it's offered as-is with limited support (last updated March 2025). If it misbehaves in the newest Blender, do your fracturing in Blender 4.5 LTS.

Duplicate the object, then fracture the copy: Object → Quick Effects → **Cell Fracture**.

| Material | Cell Fracture settings | Notes |
|---|---|---|
| Bottles, jars, glasses | Source *Own Verts*, **Source Limit 40–80**, Noise ~0.5; Recursion 1 with pattern **Cursor Close** (put the 3D cursor where it'll be hit) | Glass breaks finest near the impact. Make 2–3 variants for variety. |
| Plates, mugs, figurines | 10–25 pieces, a little noise | Sharp, clean chunks. |
| Toilet, sink | 15–30 large pieces | Heavy chunks; *Small Fragment Fraction* hides the crumbs. |
| Wood (crates, chairs) | **Squash the object to ¼ along the grain → fracture → scale it back up** | Scaling back up stretches the cells 4× along the grain, into long splinters. (Stretching *before* fracturing does the opposite: thin slices across the grain.) For crates and furniture, joints work even better (§6). |
| Terracotta | 15–30 pieces, plus a dust particle effect | |
| Mirror | Thin slab, 20–40 pieces | Make the intact mirror kinematic (bolted to the wall); its pieces drop when it breaks. |
| Hanging lamp | Fracture only the glass shade. Export the canopy, cable and fitting as a separate model with the same pivot | The shade shatters; the fitting stays on its cable. The builder makes ceiling lamps kinematic. |
| Metal bin | **Don't fracture it.** Split it into its real parts: body, lid, handles | Steel bends, it doesn't shatter: parts come off. Use the Metal preset. |
| Windshield | Use the Laminated_Glass profile with a spiderweb crack decal, and fracture it so it can give way after many blows | It cracks first and holes later. |

Settings that matter for physics: **Margin 0.001–0.002** (tiny gaps between pieces) and **applied scale**.

Known issues: Cell Fracture sometimes leaves gaps or offset pieces on complex meshes; simple, closed (watertight) meshes fracture best. Users also report that the inside faces don't always get the interior material. If that happens, assign it by hand in Edit Mode.

### Build it in Unity (menu 3)
1. Keep the intact object and its fractured copy in the same Blender file, and don't move either. Export each as FBX: the intact one (one mesh), e.g. `WineBottle.fbx`, and all the pieces together, e.g. `WineBottle_Fractured.fbx`.
2. Put both in your Unity project, e.g. `Assets/_Project/Models`. In the **Project** window, select both (Ctrl+click).
3. Run **Tools → Rage Room → 3. Build Breakable From Selection**. You get:
   - `Prefabs/Fractured/WineBottle_Fractured.prefab`: every piece with a convex collider, a Rigidbody and its share of the volume;
   - `Prefabs/Breakables/WineBottle.prefab`: the intact object with a collider, a Rigidbody at the guessed mass, and a Breakable with the guessed material, linked to the fractured prefab.
4. Read the dialog. It says what it guessed from the name, and it warns you if:
   - the two models don't line up (re-export both from the same file without moving either, then build again);
   - a piece has non-uniform scale (apply scale in Blender);
   - the model has more than 120 pieces, which is most of the 200-piece debris budget for one object (20–80 pieces usually looks just as good).
5. Check *Breakable → Profile* and *Rigidbody → Mass* on the new prefab, then drag it into your scene.

Good to know:
- Select only the fractured model to build just the fractured prefab.
- Windshields (Laminated_Glass) crack in place; with fractured pieces and `givesWayAfter` above 0 they give way in the end.
- For a mirror fixed to a wall, tick *Is Kinematic* on its Rigidbody (the dialog reminds you).
- Ceiling lamps (names with *ceiling*, *pendant* or *chandelier*) come out kinematic: they hang where you put them until they break, then their pieces fall.
- A project set up before a preset existed (Metal, in v3.1) gets it, with its sounds and effects, the first time the builder needs it.
- The builder turns on *Read/Write* in the models' import settings, because it needs the mesh data to measure volumes. The model files themselves are never changed.
- Words it recognises in names: windshield, toilet, sink, pot/planter, printer, keyboard, laptop, crt (old tube TVs and monitors), monitor/TV, phone, clock, ceiling/pendant/chandelier (glass, hanging), lamp (a desk or table lamp), trash/garbage/dustbin/rubbish (Metal), guitar, pallet, crate/box, stool, chair, door, desk/table, plate/dish, mug, cup, gnome, figurine/statue, mirror, vase, bowl, wine, beer, bottle, jar, glass/tumbler. The first match wins, so *desk lamp* is a lamp, not a desk. Anything else starts as Ceramic at 1 kg.

## 6. Structural breaks: chairs, crates, printers
Real furniture fails at its **joints** before its wood does. Build it from parts and let the **Assembly** component handle the joints.

**Setup**
1. Put an **Assembly** component on the root object.
2. Make each part (leg, seat, backrest, tray) a child with its own Rigidbody at its real mass, and a **Fixed Joint** whose *Connected Body* is the part it's fixed to. That's all. When the game starts, the Assembly finds the joints and adds an *Assembly Part* to each jointed part.
3. Set **Joint Strength** (N·s): the biggest blow a part's joints can pass on to the rest before they snap. Starting points: glued chair leg ~15, nailed crate plank ~25, plastic printer tray ~5.
4. Optional: give a part its own Breakable (a leg made of Wood_Heavy), so a hard enough blow breaks the part itself. A part that shatters detaches from the rest.

**How it behaves**
- A part is backed by everything still joined to it. If the structure is fixed in place, it can't move at all. A tap on a chair leg moves the whole chair.
- The joints must pass on J × (1 − m_part ÷ m_joined) of a blow, where m_joined is everything still joined to the part. If that's more than Joint Strength, the part **snaps off** with a crack and splinters: the rest of the chair gets a shove of at most Joint Strength, and the part flies away as a free object.
- *Measured:* a 6.5 N·s tap leaves the test chair in one piece; a full bat swing snaps the backrest off at 13.3 m/s; a sledgehammer on the seat brings the whole chair down.
- **Falls, and things landing on it:** joints whose *Break Force* you leave at Infinity get a physics break force of Joint Strength × *Fall Toughness* (2) ÷ the physics time step. With Unity's default 50 Hz physics, a chair leg (15) holds 1,500 N. When the physics engine breaks a joint, you get the same snap sound.
- **Slow motion** shrinks the physics step, and the same blow over a shorter step is a bigger force. The Assembly rescales every joint's limit whenever the step changes, so joints are exactly as strong in slow motion. *Measured:* 30 N·s per step at full speed and in slow motion.
- **Assembly.PartDetached** fires whenever a part comes off, for scoring.

## 7. Sound design
- Every material has three sound sets: **Break**, **Hit** (didn't break) and **Debris** (pieces landing). The debris clinks are what sell glass. Each weapon also has its own sound for hitting things it doesn't break, and a whoosh that follows its tip as it swings (`SwingVoice`: louder and higher the faster it moves).
- The kit ships synthesized stand-ins for all of them, and Setup puts them in the presets' empty slots. `Docs/AUDIO.md` explains the file names and how to swap in real recordings.
- Volume follows impulse (*Loud Impulse* plays at full volume). Pitch varies slightly (±6%), and the same clip never plays twice in a row.
- `ImpactAudio` plays at most **20 sounds** at once. When all are busy, a louder new sound takes over the quietest one (or one that's nearly finished); debris clinks count as half as loud, so they never drown out a break. Clinks are limited to about **25 per second**, after a short burst. (*Measured:* of 3,000 clinks asked for in one second, a burst of 6 and then 24 played.) Sounds more than 30 m away aren't played.
- Route `ImpactAudio.output` to an **AudioMixer group with SFX Reverb** (a "Room" preset). That produces the brief's "thunderous echoing boom" in a plywood room.

## 8. Performance, budgets and bottlenecks
The kit is built to hold 60 fps on a phone while you smash. These are the dials, on the **Debris Manager** (one is created automatically; add one to the scene to tune it):

- **Max Live Fragments** (200) is the main dial. Start at 150–250 on recent iPhones. On a device, smash everything and watch *Physics* in the Profiler. *Measured:* 419 pieces from 19 objects with a budget of 60 peaked at exactly 60, and one object with more pieces than the whole budget still kept to it.
- Pieces lying still on solid ground **freeze** after *Freeze After Sleep* (2 s) and **thaw** when touched. Pieces resting on other pieces stay simulated, so nothing is left floating. *Measured:* 18 of 54 shards froze (the ones on the pedestal). They thawed when something moved into them, when what they rested on broke, and when the bat hit them.
- At the budget, the **oldest** pieces shrink away (0.35 s), and anything resting on them is woken first.
- Fractured prefabs are **pooled**. Each Breakable prepares *Prewarm* copies (default 1) at the start, a couple per frame, and the pool keeps up to *Max Pooled Per Prefab* (6) copies of each. *Measured:* a second round of smashing reused all 19 pooled sets.
- Keep **Prebake Collision Meshes** on (Setup does this), and avoid non-uniform scale on pieces, so colliders are never built in the middle of a smash.
- Press **F1** in play for the readout: fps, live debris / budget (settled), and voices.

**What grows as you add content:**

| What grows | Cost | What bounds it | Watch for |
|---|---|---|---|
| Live debris pieces | Physics time | *Max Live Fragments*, freezing, tiny pieces as particles | *Physics* in the Profiler; the F1 debris count |
| Pieces in one model | A spike on the frame it breaks, when all its pieces wake at once | The builder warns above 120; aim for 20–80 | A hitch when a big object breaks |
| Number of different breakable models | Memory: pooled copies × pieces, per model | *Max Pooled Per Prefab* (6), *Prewarm* per object | 30 models × 6 copies × 60 pieces = 10,800 inactive pieces. With many models, lower *Max Pooled Per Prefab* and set *Prewarm* to 0 on rare items |
| Debris piles where you swing | Physics queries per swing | The query buffers double when they fill up (16 → 32 → …), allocating only the first time a pile gets that deep | One small allocation the first time; none after |
| Swing planning while winding up | Up to 2 rehearsals × 24 steps × 2–3 strike points sphere casts, every 0.15 s | Fixed constants in `SwingController` | Negligible, and only while charging |
| Crack decals | One object per crack (not pooled) | *Max Cracks* (12) per object | Many fully cracked windshields at once |
| Sounds | CPU, and a muddy mix | 20 voices; the clink limit | Audio stays clear when a shelf of glass breaks |
| Particle effects | GPU overdraw | *Max Per Effect* (6) copies; looping forced off; the kit's effects stay under 40 particles each | GPU time with the screen full of dust |
| Impact flashes | Each is a realtime light | *Max Lights* (3) on the Impact Flash; no shadows; 0.1 s fade | With URP's Forward renderer, tiles near a flash can briefly lose their dimmest light (see `CHANGELOG.md`, Known limits) |
| Slow motion | More physics steps per second of game time | The step shrinks with the game speed only down to *Min Physics Scale* (0.1) on Time Control | Physics time during slow motion on a device |

## 9. How a hit feels
Whether something breaks (above) and how the hit *feels* are separate. The feel system reads the same impulses, and **Impact Feel** turns each weapon hit into a weight from 0 to 1:

```
weight = sqrt(J / Reference Impulse) x (1 - Resistance Share + Resistance Share x resistance)   (+ Break Bonus if it broke)
```

Here *resistance* is how much of the tool's speed the hit took away (1 = stopped dead). A blow that's stopped dead weighs the most. A swing that goes straight through glass weighs little: the bat barely notices the glass, so the shards and the sound carry that hit instead. The weight sets the freeze (hit-stop), the camera jolt, the flash, the vibration and the punch thump. *Measured* freezes: a tap 0 ms, glass 43 ms, the bat on the toilet 89 ms, the sledgehammer 115 ms.

All the numbers are in `Assets/_Project/ScriptableObjects/Feel/Feel.asset`, and each one has a tooltip. Change them while playing. Two rules keep it feeling good:
- **A swing freezes once.** A later hit in the same swing only freezes again if it is *Upgrade Ratio* (1.5×) heavier, so a swing through a shelf of glasses never stutters.
- **Everything visual runs in real time:** sound, camera, flash and sparks keep moving through the freeze, and the shake never moves your aim.
