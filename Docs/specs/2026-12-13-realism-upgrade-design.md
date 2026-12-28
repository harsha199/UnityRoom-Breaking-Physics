# Rage Room 4.x: "Make it real" design

Status: draft for the owner's approval · 2026-12-13, revised the same day with the owner's picks (suggestion points 1–7) and their Box2D question · upgrades the Rage Room Starter Kit from 3.2 to 4.x in four parts

## 1. Why

The owner played 3.2 in Unity and isn't satisfied:

- objects and weapons look made-up (13 targets are grey stand-in boxes, and the weapons are built from simple shapes);
- everything breaks the same way however hard it's hit;
- there are only blunt weapons;
- sounds don't follow what objects do;
- there's no game around the room.

They want it to feel like a real place: what you hit looks real and reacts the way it would in the real world, to the weapon you used and how hard and where you hit. It should also be a proper game, with a menu, worlds, and settings so it runs on any phone. The target is iPhone, tested on a Windows PC in Unity 6.3 LTS. The owner is new to Unity and wants a finished product: unzip, open, play.

After a list of suggestions, they asked for all of points 1 to 7: a home screen with three ways to play, a catapult challenge mode, a damage bill with combos and a timed Score Attack, more things to smash, more weapons, dragon extras, and replays with a photo mode. They also asked whether Box2D would give the game a better physics engine. After seeing the trade-offs (section 5, *Physics engine and real-world accuracy*), they chose to stick with Unity's own engine, PhysX, and the original plan.

## 2. What the player gets (goals)

1. **Real-looking things.** Targets and weapons are photo-scanned models with real textures. Where no free scan exists, items are modelled with photo textures and true sizes: plates, glasses, a dishwasher, a chef's knife, an iron rod, a mattress, bedding, curtains, a frying pan, a bowling ball, champagne coupes, watermelons, pumpkins, a piñata, an office corner (printer, monitors, keyboard, phone, water cooler), an aquarium, and the challenge slingshot and tower blocks. No stand-in boxes remain.
2. **Every item reacts by real-world physics to every weapon** (the matrix in 6.5). The weapon's mass and speed, where you hit, and whether you hit with an edge, a blunt face or a thrown object all decide the outcome.
3. **Breaking that follows the hit:**
   - a tap chips or cracks;
   - a solid hit knocks off a chunk or splits;
   - a full swing shatters, and the pieces fly the way you swung.

   Repeated taps weaken things.
4. **Blade cuts.** Sword, knife, machete and axe cut cleanly along the swing through wood, food, plastic and cardboard. They tear cloth into pieces, cut ropes, and slit soft furniture so the stuffing comes out.
5. **Soft and hanging things** (6.4):
   - curtains and hanging sheets tear under a blade, and just swing and billow when hit with a bat or stone;
   - a bed whose mattress dents and springs back, and whose pillows squash and fly;
   - things hanging on ropes;
   - a punching bag.
6. **Throwing.** Stones, balls and a bowling ball you can roll, plus pick up and throw any small object.
7. **18 weapons**, picked from a weapon menu: the first 13 plus a frying pan, a bowling ball, a fire extinguisher (spray, then throw), a hammer and a pipe wrench.
8. **Sound that follows behaviour and distance** (6.9).
9. **A game around it** (6.11):
   - a home screen with three ways to play (Free Smash, Challenges and Score Attack), plus Worlds (the current room is the first world), Settings and Achievements;
   - a results screen after each round, and a 30-second tutorial for new players;
   - Settings covers graphics levels, chosen automatically for the phone, plus sound, controls and feel;
   - a pause menu.
10. **No "rage" anywhere the player sees.** The glowing RAGE painting goes, and HERE takes its place.
11. **Smooth on every supported phone**, through graphics levels and hard budgets (6.12).
12. **Delivered in four playable parts** (6.20). The only manual steps are deleting and copying folders and opening Unity.
13. **Physics as close to the real world as possible** (6.13):
    - real weights, balance and hollowness;
    - friction and bounce for each pair of materials;
    - rolling resistance and air drag;
    - realistic spin;
    - breaking calibrated against real drops and hits.
14. **A safety visor you can see** (6.14), like the one real rage rooms make you wear. Shards from a nearby break hit it and stick for a moment, and the dragon's drool lands on it.
15. **A dragon buddy** (6.15) that looks like the owner's reference picture. It sits on your shoulder; its eyes follow every swing like real eyes and pop out on huge breaks, and it claps with its tongue out, drooling onto your visor. You can pet it, toss it an apple, and dress it in outfits you unlock.
16. **Catapult Challenges** (6.16): launch stones, balls, bottles and bowling balls from a big slingshot at towers of glass, wood and stone with garden gnomes on top. 1–3 stars per level, 20 levels on a level map.
17. **A damage bill and combos** (6.17): every item has its real price, a running total shows what you've destroyed, and quick breaks build a combo. Score Attack gives you 60 seconds and ends with a receipt.
18. **Replays and photos** (6.18): a slow-motion replay of your best smash from a cinematic camera, and a photo mode.
19. **Achievements and saved progress** (6.19). Some achievements unlock dragon outfits.

## 3. Non-goals and anti-goals

**Not in 4.x:**
- a shop, in-app purchases, ads, accounts, or anything online (leaderboards, cloud saves, Game Center);
- multiplayer and VR;
- characters other than the dragon buddy, and gore;
- the dragon flying around, fighting or talking (it reacts from your shoulder);
- denting metal (metal knocks, rolls and loses parts but doesn't deform);
- live re-fracturing of arbitrary shapes;
- saving a broken world (each visit starts fresh; progress such as bests, stars and achievements is saved);
- explosions and fire (the fire extinguisher sprays powder and never bursts);
- background music (room tone plays, and results use short music stingers; a music track can come later);
- anything from the John Wick films beyond the neon-noir mood;
- anything from Angry Birds: its birds, pigs, bird powers, side-on view, look or levels. Catapult Challenges shares only the genre's idea of launching things at towers.

**Failures even if it "works":**
- frame hitches when things break, tear or get cut;
- the same break or sound repeating noticeably;
- behaviour that contradicts the real world (a stone tearing a curtain, a bat slicing fruit cleanly);
- steps that need the owner to configure Unity by hand;
- an asset whose licence forbids this use, or a missing required credit;
- losing what 3.2 does well: hit feel, touch controls, feel settings;
- towers that wobble or fall before the first shot, or a challenge level that can't be cleared with its shots.

## 4. Constraints

- **Engine:** Unity 6.3 LTS (6000.3.30f1), URP 17.3, C#. iOS is the target; the Windows editor is for testing.
- **Where it's built:** a Linux container without Unity. Verification here is:
  - the kit's offline fake-Unity harness (`Tools/Verification`, 109 tests today);
  - the Roslyn API audit against Unity 6.3's API, with and without URP;
  - Blender 4.x.

  The game itself runs on Unity's built-in physics engine (PhysX), on PC and on iPhone. PhysX can't run in this container, so how it behaves there, the frame rate, and how it looks and sounds can only be checked by the owner in Unity. Section 6.13 adds a cross-check in a second physics engine that does run here.
- **Reachable downloads:** Poly Haven models and textures (api.polyhaven.com, dl.polyhaven.org) and public GitHub repositories. Sketchfab and Poly Pizza block automated downloads; Freesound and OpenGameArt aren't reachable.
- **Licences:**
  - Poly Haven: CC0.
  - Kenney *Impact Sounds*: CC0, via github.com/Boyquotes/kenney-impact-sounds-for-godot.
  - Meta *Oculus Audio Pack* (github.com/facebookincubator/meta-open-sound, `corpora/oculus-audio-pack`): **CC BY 4.0, so the game must show a credit line.**
  - NativeGallery and NativeShare (github.com/yasirkula): MIT, credited. They only save photos and receipts to the iPhone's Photos app and open its share sheet.
- **Free scans that don't exist:** a dishwasher, plates, drinking glasses, a mattress, blankets, curtains, a kitchen knife, an iron rod, a frying pan, a bowling ball, champagne coupes, watermelons, pumpkins, a piñata and candy, a printer, flat monitors, a keyboard, a desk phone, a water cooler, an aquarium, a slingshot, tower blocks and the dragon's outfits. These get modelled (6.1).
- **Angry Birds:** the genre (launching things at towers) is free to use; its characters, look and levels aren't.
- **The dragon:** no usable free dragon exists. Poly Haven has none, and free low-poly ones can't make these expressions. It's modelled and rigged in Blender to match the owner's reference picture (6.15). The picture is a reference only: its source and licence are unknown, so it isn't used in the game.
- **Delivery:** one zip per part (split if over ~400 MB), same layout as 3.2 (`Assets/_Project`, `Assets/Models`, `Assets/Plugins`, `Docs`, `Tools`, …). No `.meta` files are shipped.

## 5. Approaches considered

**Breaking**
- **A. Glued pre-cut pieces (chosen).**
  - How it works: each object is pre-cut offline into pieces, and neighbours are joined by glue bonds whose strength comes from the material and the contact area. A hit loads the bonds by force and distance, overloaded bonds break, and connected pieces move as one body.
  - Why: it's cheap and can be tested offline. Big console games do it this way (NVIDIA Blast, Unreal's Chaos).
- B. Live fracture at the hit point. It stutters on phones (tens to hundreds of ms per break) and fails on scans that aren't watertight.
- C. Pre-made light, medium and heavy breaks. They ignore where you hit and repeat.

**Blades**
- **Real cuts (chosen; the owner didn't object to this pick).** Slice the pieces the blade passes through and remove the glue across the cut.
- A heavy blade that splits along its line with jagged edges. It loses the blade's signature moment.

**Cloth and soft things**
- **A. The kit's own particle-and-link solver (chosen).**
  - How it works: XPBD with stretch, shear and bend links, pins, and pressure for closed shapes.
  - Why: links can be cut, so cloth tears and splits into pieces, and pillows can hold air and deflate. It runs within budgets that scale with the graphics level, and it can be tested offline.
- B. Unity's built-in `Cloth` component. It can't tear or split, and it only collides with spheres and capsules, so it can't do the main ask.
- C. Swapping to a pre-torn mesh. It ignores where the blade went and looks the same every time.

**Sound**
- **Real recordings, chosen and layered by physics (chosen).**
- Modal synthesis. Sounds synthetic on complex objects.
- Improving 3.2's synthesized set. That's what the owner already finds unreal.

**Graphics levels**
- **Four presets applied at runtime (chosen).** A runtime copy of the active URP asset, the camera, the post-processing volume and the kit's own budgets are changed at runtime. The project's Quality settings aren't touched, so nothing can break in the owner's project.
- Unity Quality levels with one URP asset each. Standard, but the setup would have to rewrite `ProjectSettings/QualitySettings.asset`, which is riskier in someone else's project.

**Worlds** have one sensible way: one scene per world, listed in a world catalogue asset, loaded asynchronously.

**Physics engine and real-world accuracy** (the owner asked about Box2D and chose to stick with Unity's own engine)
- **PhysX, Unity's built-in 3D engine, with real-world values, what it leaves out, and Box2D's stacking lessons (the owner's choice: "stick with Unity").**
  - Everything Box2D does, PhysX does in 3D: bodies, joints, friction, bounce, fast objects that don't pass through walls, sleeping and stacking. It adds what a 3D room needs: shapes from the scans, friction and bounce per contact, and solver accuracy set per body.
  - Box2D is known for rock-steady stacks because its solver works in small sub-steps. PhysX has the same idea in its Temporal Gauss-Seidel solver. It's used here, with towers that start settled and asleep and extra solver iterations on stacked pieces (6.13).
  - What PhysX leaves out of the real world is added: rolling resistance, air drag, friction per pair of materials, and real mass distribution. PhysX is fast on iPhone and already proven in the kit.
  - The breaking, cutting, cloth, sound, bill and replay code take plain hit and body data, and only a thin adapter talks to PhysX (collision events in; bodies, forces and queries out). Changing engines later would mean replacing that adapter, not the systems.
- Box2D. Excellent, and the engine Angry Birds was built on, but 2D only: everything moves in one flat plane. Unity already uses it for 2D games, and Unity 6.3 added the newer Box2D v3 as a low-level 2D API. That can place a 2D world in 3D space, but objects still only move within their plane, so it can't run a room you walk around in.
- Jolt, an open-source 3D engine used in big console games. Excellent, but there's no official Unity version: it would need a native plugin per platform and every physics call rewritten. Too much risk for no visible gain.
- Unity Physics or Havok. Both need the project rebuilt on Unity's entity system (ECS), and Havok's runtime needs a paid Unity Pro plan.
- Writing the kit's own rigid-body engine. Too much risk for no gain over PhysX.

**Where the dragon lives**
- **On your shoulder, at the edge of the view (chosen).** It's always close enough to see its eyes and expressions, and its drool can plausibly land on the visor.
- On a shelf in the room. You'd lose sight of it while smashing, and drool on the screen wouldn't make sense.
- Flying around you. Costly, distracting, and it would get in the way of swings.

**Visor effects**
- **Quads just in front of the camera with a hand-written shader that bends the view through them (chosen), and plain sprites as a fallback.**
- Screen-overlay sprites only. Simpler, but drops and shards can't bend the view, so they look stuck on rather than wet or glassy.
- A full-screen post-processing pass. Heavier on phones, and harder to make shards stick in place and slide.

**Catapult Challenges**
- **First person, at a big floor-mounted slingshot in its own long hall (chosen).** It uses the 3D breaking and real physics, and it's clearly our own game.
- A side-on 2D view. That's the Angry Birds look, which we must not copy, and it throws away the 3D breaking.
- Inside the Neon Room. It's too short for real slingshot distances, and the towers would clutter Free Smash.

**Replays**
- **Record what happened and play it back (chosen).** The poses of moving things and the events (breaks, cuts, sounds) go into a ring buffer.
- Re-run the simulation from a saved start. PhysX doesn't promise to repeat a run exactly, so the replay would drift from what you saw.
- Record video. Heavy on phones, and it can't show a new camera angle.

**Saving progress**
- **One versioned file, written safely (chosen; 6.19).**
- PlayerPrefs for everything. Fine for settings, poor for structured progress that keeps growing.

## 6. Design

### 6.1 Models and textures (offline, Blender)

**Poly Haven models.** glTF with textures at 2K. On iPhone, objects under 30 cm import at 1K through Unity's per-platform maximum size, so the PC gets the best look and the phone saves memory. Room surfaces are 2K.

**Modelled items.** These are built procedurally in Blender at real sizes, with bevels and Poly Haven textures:
- **Plates:** dinner 27 cm, side 20 cm, bowl 15 cm. Lathe shapes in white glazed porcelain, some with a printed rim.
- **Glasses:** tumbler, wine glass, pint glass, plus a ceramic mug.
- **Dishwasher:** a brushed-steel front with a control strip, a hinged door, and wire racks holding plates and glasses.
- **Chef's knife:** a 20 cm steel blade and a riveted handle.
- **Iron rod:** 1 m long, 20 mm thick, rebar ridges, rust texture, ~2.5 kg.
- **Mattress:** fabric ticking with piping.
- **Soft goods:** pillows, a duvet, curtains, bedsheets and towels, using the cotton, linen, velvet, satin and terry textures.
- **Punching bag:** brown leather.
- **Simple fixtures:** a kitchen counter, shelving, plinths, curtain rods and clothesline posts.
- **Frying pan:** a 28 cm black non-stick aluminium pan, ~1.1 kg.
- **Bowling ball:** 21.6 cm, 6.4 kg (14 lb), three finger holes, swirled resin.
- **Champagne coupes** for the champagne tower.
- **Watermelons and pumpkins:** a striped rind over a white layer and red flesh with black seeds; a ribbed pumpkin, hollow, with stringy pulp and seeds.
- **Piñata** (Part 2): a seven-cone star in papier-mâché with tissue fringes, and wrapped candy in four kinds.
- **Office corner:** a laser printer with a paper tray and loose sheets, two flat monitors, a keyboard and mouse, a cordless desk phone, and a water cooler with a 19 L bottle.
- **Aquarium:** a 60 cm glass tank, empty, with gravel, plastic plants and a small ceramic castle.
- **For Catapult Challenges:** the slingshot (wooden frame, rubber tubing, leather pouch, ratchet winch) and the tower blocks: glass panes, pine planks and sandstone blocks.
- **Dragon outfits** (Part 4): sunglasses, a hard hat, a party hat, a bow tie, a chef's hat and headphones.

**More Poly Haven models** for the new weapons and items: `cross_pein_hammer`, `pipe_wrench`, `korean_fire_extinguisher_01` (scaled from 66 cm to the common 2 kg size, about 50 cm), `metal_office_desk`, `wall_clock`, `vintage_stapler`, `stationery_supplies`, `WetFloorSign_01` (beside the water cooler), `brass_pan_01` (a kitchen prop) and `garden_gnome` (the challenge targets, scaled to 30 cm and decimated).

**Pipeline per rigid model**, extending 3.2's `breaklib.py` and `make_breakable.py`:
1. Import and apply real-world scale, checked against Poly Haven's listed dimensions. Put the pivot at the bottom centre, on Unity's axes.
2. Split sets: `wine_bottles_01` into bottles, `tea_set_01` into pieces, the rocks into separate stones. Remove parts that don't belong, such as a scabbard, a tray or a stand.
3. Decimate: small ≤ 5k triangles, large ≤ 12k, weapons ≤ 5k.
4. Make a closed proxy where the scan isn't watertight (builder's method).
5. Make the collision shell: a convex hull of ≤ 255 polygons, or 2–6 convex parts. This also fixes 3.2's hull warnings.
6. Fracture the model (6.2) and bake its glue graph to `<name>.break.json`.
7. Give it an interior material for its type: glass, porcelain, terracotta, wood, marble, plastic, cardboard, or the food's own flesh (apple, pear, pomegranate, banana, carrot cake, chocolate cake).
8. Export the whole FBX, the pieces FBX and the JSON, plus a QA contact sheet (whole, exploded pieces, a test cut).

Soft goods export their rest shape and their pin and anchor points instead of pieces (6.4). Weapons get armory thumbnails rendered in Blender.

### 6.2 Breaking: glued pieces

**Offline data.** `<name>.break.json` is imported into a `BreakGraph` ScriptableObject:
- **pieces:** centroid, volume, mass fraction and big-chunk id;
- **bonds:** piece a, piece b, contact area, centroid, normal, and level (within a big chunk, or between big chunks).

**Fracture.** Two levels of Voronoi cells: 5–10 big chunks, each split into 4–8 pieces.

| Material | Pieces | Notes |
|---|---|---|
| Glass | 40–72 | |
| Ceramic | 30–48 | |
| Stone | 24–40 | |
| Wood | 16–32 | cells stretched 3× along the grain |
| Food | 8–16 | watermelons and pumpkins 10–20, splitting along the rind first, with juice |
| Papier-mâché (piñata) | 8–14 | tough: each hit cracks it a little, so it takes several |
| Plastic and cardboard | 6–12 | |

Electronics and appliances are one graph: casing chunks with strong glue, plus glass screens and doors with weak glue. A keyboard's keys pop off in clumps, and a printer throws out a few sheets of paper. The water cooler's polycarbonate bottle cracks but never shatters: a crack leaks a stream of water, the bottle gets lighter, and a puddle spreads that makes the floor slippery (6.13). Furniture parts are the big chunks, and the joints between parts are the between-chunk bonds, so legs snap at the joints before parts splinter. This replaces 3.2's separate assembly joints, or wraps them (builder's call).

**Runtime solver** (pure C#, unit-tested):
1. **Capacity.** A bond's capacity is material strength × contact area × level factor: 1.0 within a big chunk, 0.6 between big chunks.
2. **Load.** A hit has a point p, an impulse J and a contact size. Each bond takes load = |J| × exp(−(d/λ)²), where d is the distance from p to the bond and λ is set per material (widest for glass, narrowest for wood). A load under 10% of a bond's capacity does nothing.
3. **Damage.** Each bond starts with health 1. Every load subtracts load ÷ capacity, and the bond breaks at 0 or below. Damage stays.
4. **Crack growth.** A broken bond passes a share of its load to its neighbours: glass 0.5, ceramic 0.35, stone 0.3, wood 0.2. This repeats for up to 3 rounds, so cracks form lines.
5. **Groups,** found with union-find:
   - One group with broken bonds means the object is cracked, and panes and screens show a crack decal.
   - Several groups means the heaviest keeps the body and the others become new bodies.
6. **Momentum.**
   - Weapon hits give each group Δp = J × share. The share is proportional to falloff × mass fraction, the shares add up to at most 1, and Δp is applied at the group's point nearest p.
   - Collisions keep each group's velocity from before the break, because the physics engine has already applied the impulse.
7. **Dust.** Groups below the dust size become a particle puff.
8. **Anchors.** Wall-mounted pieces form a kinematic group. A group that loses all its anchors falls.
9. **Laminated glass** cracks and holds until the damage is extreme.

**Rendering.** An intact object is the whole mesh plus its shell. On the first separation it switches seamlessly to its pieces (renderer and convex collider each), parented under group rigidbodies and pooled per model (extending `FragmentSet` and `DebrisManager`). Screens glow and hiss until they break, then flicker, spark and go silent.

**Kept from 3.2:**
- the public API of `Breakable`: `ApplyImpact`, `Break`, `IsBroken`, `Damage01`, `ResetToStart`;
- collision impulse estimation and hardness factors;
- the `ImpactFeel` events;
- debris freezing.

The 109 tests stay green unless a behaviour changes on purpose; then the test is updated with the reason.

### 6.3 Blade cuts

- **Edge test.** A hit counts as an edge hit when the blade's velocity at the contact is within 35° of its edge direction and at least 6 m/s (velocity measured perpendicular to the blade). Anything else is a blunt hit with the blade's low mass.
- **Energy check.** The blade cuts when ½·m_eff·v² ≥ cutResistance × the cross-section area. If not, it's a chop: nearby bonds take a heavy load, so wood splits part-way, and the blade sticks with a hit-stop and a thunk.
- **Through several things.** After a cut, the blade carries on into the next object with the energy that's left, up to 3 objects per swing.
- **Cut plane.** It passes through the contact point and contains both the blade's axis and its velocity.
- **Slicing.**
  - A cut first switches a whole object to its pieces, invisibly.
  - Every piece the plane crosses is split by a general closed-mesh slicer. Its caps are triangulated by ear clipping, with bridges into any holes, and get the interior material with planar UVs.
  - Convex colliders are sliced too, and stay convex, so they're cheap to cook. Cooking may run off the main thread with `Physics.BakeMesh`.
  - Bonds across the plane are removed.
  - The two groups are pushed apart at ±0.5 m/s, plus a share of the blade's momentum.
- **Limits:**
  - one cut per object per swing, and at most 3 cuts deep;
  - each half must be at least 2% of the volume;
  - a cut takes at most 2 ms on an iPhone 12, so at most 2k triangles are processed.
- **Effects:** juice, crumbs, wood chips and paper shreds, plus a slice sound per material. A cut watermelon or pumpkin shows its flesh and seeds, or its hollow, on the cut faces.
- **Soft things and ropes** use the same edge test but a different action (6.4).

### 6.4 Soft and hanging things

**Solver.** Extended position-based dynamics (XPBD), pure C#, unit-tested:
- **Particles and links:** stretch, shear and bend links. A closed shape adds a pressure (volume) constraint.
- **Pins and anchors:** rings on a curtain rod, pegs on a line, rope ends.
- **Collisions:**
  - room planes (floor, walls);
  - simple shapes standing in for furniture (boxes and capsules, listed per soft object);
  - the weapon's strike capsules and any thrown object's sphere, each frame.
- **Coupling:** a rigid body that hits cloth moves it, and is slowed by the cloth mass it drives (one-way plus drag). A stone hitting a curtain makes it bulge, then slows and drops.
- **Timing:** fixed 50 Hz with 2–4 substeps. Cloth that's still goes to sleep, and pieces that settle on the floor become static meshes.
- **Burst and Jobs** are used if the project has them; a plain C# fallback must also meet the budget.

**Tearing.**
- An edge hit's swept blade surface (from last frame to this one) cuts every link it crosses. The render mesh splits along the cut by duplicating vertices, and frayed threads and a rip sound follow.
- A link stretched past 1.8× its rest length also tears, for example when something heavy yanks the cloth.
- Union-find on the remaining links finds separate pieces. A piece that has lost its pins falls as its own cloth, so a curtain "tears into pieces" if you keep slashing.
- A blunt hit or a thrown object never cuts links. Cloth only moves, bulges, swings and drapes.

**The soft things:**

| Item | Built as | Bat or rod | Blade | Stone or ball |
|---|---|---|---|---|
| Curtains (rod and rings, gathered folds) | open cloth, top pinned | billows and swings | tears along the swing; strips fall | bulges; the stone drops |
| Bedsheets and towels on a clothesline | open cloth pinned by pegs; the line is a rope | swing | tear; cutting the line drops everything | swing |
| Ropes holding bottles, bulbs or a lantern | 1-D links, both ends pinned | the item swings and may smash into others | cut: the item falls and breaks by the usual rules | swing |
| Chandelier on a chain | rigid lamp on a chain of links that can't be cut | swings, glass breaks | sparks, no cut | swings, glass breaks |
| Pillows | closed cloth with pressure | squash, fly, bounce back into shape | slit: cotton or feathers burst out, and it deflates over ~2 s | squash, bounce |
| Duvet | open cloth draped on the mattress | knocked aside or off the bed | tears; a few cotton tufts | pushed |
| Mattress | rigid, heavy, on the bed frame; surface dents | a dent at the hit that springs back over 0.5 s, plus a soft thump | slit decal grows with each cut, stuffing spills from it | dent, the ball bounces |
| Sofa and ottoman | as the mattress, with a glued frame | dent and spring back; hard hits break the frame | slit and stuffing | dent |
| Punching bag (~30 kg, on a chain) | rigid capsule on links | swings with real momentum and swings back | slit: sand pours out and the bag gets lighter | thud, small swing |

- **Stuffing:** pooled particles, cotton tufts or feathers. They're emitted along slits (rate ∝ slit length × pressure), drift with air drag, settle on the floor, and are capped per graphics level.
- **Bed frame:** `GothicBed_01`, wood, glued pieces as in 6.2. The nightstand (`ClassicNightstand_01`) holds an alarm clock and a lamp.

### 6.5 How every item reacts to every weapon

The rule: what happens depends only on physics. That means mass, speed, contact point, contact shape (edge, blunt face, or a thrown object), and the material's strength, cut resistance and softness. No item has special-case weapon rules.

| Material | Blunt (bat, rod, crowbar, hammers, mace, frying pan, pipe wrench) | Blade edge (sword, saber, machete, axe, knife) | Thrown (stone, ball, bowling ball, picked-up objects) |
|---|---|---|---|
| Glass | cracks → shatters by force | concentrated hit: cracks or shatters along the line | breaks by speed × mass: a stone or baseball usually, a football rarely |
| Ceramic | chips → splits → shatters | as glass, but tougher | as glass |
| Stone (statues) | chips; only heavy hammers split it | chips, and the blade bounces with a spark | chips at most |
| Wood | splinters; furniture snaps at its joints | cuts if there's enough energy, otherwise the chop sticks | knocks; splinters only at high energy |
| Metal | clangs; parts knock off (doors, knobs) | sparks, glances off | clang |
| Electronics and appliances | casing cracks, screens and doors shatter, sparks | screens shatter; casing glances | screens crack or shatter |
| Food | bursts into chunks; a watermelon cracks open, a pumpkin caves in | clean slices | squash, burst at speed; a bowling ball flattens fruit |
| Papier-mâché (piñata) | swings; cracks a little per hit and opens after several, and candy pours out | slits it, and the candy pours out at once | swings; cracks at speed |
| Water (the cooler's bottle) | cracks and leaks | slits and leaks fast | cracks at speed |
| Plastic and cardboard | flies, rarely breaks | clean cuts | knocked over |
| Cloth | moves, billows, swings | tears into pieces | moves; never tears |
| Soft furniture and bedding | dents and springs back; pillows fly | slits, stuffing comes out | dent, bounce |
| Ropes | the load swings | cut; the load falls | the load swings |

A blade's flat side counts as blunt with the blade's mass. A thrown knife isn't in scope.

- **The frying pan's wide, flat face** spreads a hit over a large contact, so it cracks glass less than a hammer with the same energy, and it rings.
- **Spray** (fire extinguisher) pushes light things (paper, candy, cloth, stuffing) with a force that fades with distance, coats surfaces with powder, and breaks nothing.

### 6.6 Weapons (18)

| Weapon | Model | Kind | Approx. mass |
|---|---|---|---|
| Baseball bat | `baseball_bat` | blunt | 0.9 kg |
| Iron rod | modelled (6.1) | blunt | 2.5 kg |
| Crowbar | `crowbar_01` | blunt, hooked end | 1.5 kg |
| Sledgehammer | `sledgehammer_01` | blunt, heavy | 4.5 kg |
| Mace | `ornate_medieval_mace` | blunt, spiked | 1.8 kg |
| War hammer | `ornate_war_hammer` | blunt, heavy head | 2.0 kg |
| Frying pan | modelled (6.1) | blunt, wide flat face | 1.1 kg |
| Hammer | `cross_pein_hammer` | blunt, small heavy head | 0.7 kg |
| Pipe wrench | `pipe_wrench` | blunt, toothed jaw | 1.8 kg |
| Katana (the sword) | `antique_katana_01` | blade | 1.1 kg |
| Saber | `wooden_handle_saber` | blade | 0.9 kg |
| Machete | `machete` | blade | 0.6 kg |
| Axe | `wooden_axe` | blade, heavy | 1.6 kg |
| Kitchen knife | modelled chef's knife (6.1) | blade, short reach | 0.2 kg |
| Stones | `moon_rock_03`, `rock_09` (2–3 variants) | thrown | 0.3–0.6 kg |
| Balls | `baseball_01` (hard, 145 g) or `football` (soft, 430 g, bouncy); choose in the menu | thrown | as listed |
| Bowling ball | modelled (6.1) | rolled or thrown | 6.4 kg |
| Fire extinguisher | `korean_fire_extinguisher_01` | spray, then throw | 4.5 kg |

- **Not included:**
  - the golf club and steel pipe (the iron rod replaces the pipe);
  - Poly Haven's long sword (`antique_estoc`), a stabbing sword without a cutting edge;
  - 3.2's procedural weapon builders.
- **Physics from the model:**
  - mass from volume × density, checked against the real weights above;
  - centre of mass and moment of inertia about the grip;
  - effective strike mass at the contact = I_grip ÷ r²;
  - wind-up and swing time scale with I_grip.

  These replace the hand-set `strikeMass`. The swing stays on `SwingController` and `MeleeWeapon`; blades add the edge test and the cut path.
- **Fire extinguisher:** hold to spray dry powder for up to 10 s in a cone reaching ~5 m. It pushes light things (6.5), leaves a white dusting and a cloud that drifts and settles, and dusts the visor if you spray a wall up close. Then throw it like any heavy object (6.7). It never bursts.
- **Frying pan sound:** a real pan ring, with a cartoon boing layered on solid hits to round things (gnomes, busts, melons). Settings → Feel can turn the comic layer off.
- **Selecting a weapon:** number keys for the first ten, the mouse wheel cycles all, the wall rack shows them all (E takes one), and the weapon menu lists every one. Exact keys are the builder's call. No hands or arms are shown, as in 3.2.

### 6.7 Throwing and picking up

- **Stones and balls**
  - One sits in your hand. Hold to wind up, with power rising from 0 to 1 over 0.7 s, and release to throw.
  - Speed is 6 m/s for a tap, up to 24 m/s for a stone or baseball. The football tops out at 20 m/s.
  - The throw is aimed at the crosshair with a slight lift and natural spin. Continuous collision detection runs while an object is fast.
  - The football bounces with real restitution, about 0.75 on concrete.
  - The pouch holds 12 stones, 3 balls or 1 bowling ball. Thrown ones stay where they land and are picked up when you walk near them, and an empty pouch refills one every 3 s.
- **Bowling ball**
  - Aim at the floor and release to roll it, at up to 8 m/s, as a bowler's underarm swing gives (about 200 J). Thrown overhand it only manages about 4 m/s.
  - It rolls with real rolling resistance (about 0.01 on wood), so it carries on across the room, and its finger holes make it thump once per turn.
- **Fire extinguisher:** after spraying, it's thrown with the usual ~60 J, so about 5 m/s.
- **Pick up anything**
  - Press E, or tap the object, when it's within 2.5 m, weighs 8 kg or less and isn't fixed.
  - It's held by a physics spring and still collides, so you can smash a held bottle on a table.
  - The same hold and release throws it. Throw energy is fixed at ~60 J, capped at 24 m/s, so heavier things go slower.
  - E again drops it.

### 6.8 Weapon menu (in game)

- Tab (desktop) or a weapons button (touch) opens it, and the game runs at 10% speed behind it.
- It's a 6 × 3 grid of cards in four groups: Smash (9), Cut (5), Throw (3) and Spray (1). Each card has a thumbnail, the name, and Power, Speed and Reach bars computed from physics. The Balls card has a baseball/football toggle.
- In the Challenge Hall there's only the slingshot, so the menu is off.
- Clicking or tapping a card equips that weapon.
- A Credits button lists every asset and its licence. The CC BY sounds require it.

### 6.9 Sound

**Recordings**
- **Kenney *Impact Sounds* (CC0):** 130 sounds, 5 takes each:
  - glass, plate (ceramic), wood and metal at light, medium and heavy;
  - plank, tin, soft (used for pillows, mattress and cloth hits), punch, bell and generic hits;
  - footsteps on 5 surfaces.
- **Meta *Oculus Audio Pack* (CC BY 4.0):**
  - glass bottle break, window-pane break, bottle drop and ceramic hit;
  - metal hits and drops, plastic drops, a wood drop and drag;
  - sword swing, scrape and clash, an axe cutting wood, a knife scrape;
  - squishes, paper tear and crumple, cloth movement and flaps, whooshes;
  - room tone;
  - for the new parts: menu clicks and alerts, a count-up tick and coins for the bill, rising tones for combos, short victory, loss and level-up music stingers for results and stars, a cartoon boing (the frying pan's comic layer and the dragon's eye pops), water flow (the cooler), machine hum (the printer and cooler), paper handling, and burps (the dragon's, pitched up, after an apple).
- **Gaps:** shatter variety, rolling glass and ceramic, fabric rips, stuffing puffs, electronics crackle, the slingshot's stretch and snap, the extinguisher's hiss, the bowling ball's roll, candy rattles and the receipt printer. These are built offline by layering and processing the real recordings (pitch, EQ, stringing real micro-impacts into rolling loops, and paper tear and cloth flap shaped into rips). If that isn't good enough, another CC0 source needs a network allowance. 3.2's synthesized sounds stay only where nothing better exists.

**Behaviour**
1. **Hit strength picks the recording, not just the volume.** Light, medium or heavy is chosen from speed and impulse, with overlap so the steps can't be heard. Volume follows the impulse on a log scale.
2. **Size sets pitch** (smaller is higher, up to ±25%, plus ±4% random). Heavy objects add a low thud.
3. **Both sides of a contact sound:** the object's material and the surface it hit, mixed by their hardness.
4. **Falls and bounces.** Fall height sets the impact speed, which sets the layer and the loudness. Each bounce is its own, weaker impact, and each object waits at least 60 ms between sounds.
5. **Rolling and sliding.** Objects in contact are classed each step as rolling (contact speed ≈ 0 while spinning) or sliding (above 0.2 m/s). Six looping voices go to the loudest; volume and pitch follow speed, with a 150 ms fade.
6. **Breaking has three layers:**
   - a crack at p;
   - a break body sized to what broke: none for a chip, medium for a split, big for a shatter;
   - debris landings from the real pieces, pitched by size and rate-limited.
7. **Soft things:**
   - soft thumps scaled by force;
   - rips whose length follows the length of the tear;
   - a puff of stuffing;
   - swishes for fast-moving cloth;
   - a creak from rope under load.
8. **Weapons:**
   - whoosh by weapon and speed;
   - the weapon's own material layer on each hit;
   - a slice per material;
   - a scrape on hard surfaces;
   - a thunk when a chop sticks.
9. **Distance and the room.**
   - Sounds keep their 3D position and get quieter with distance.
   - High frequencies drop with distance: a low-pass from ~22 kHz at 1 m to ~5 kHz at 15 m (`AudioLowPassFilter` with a distance curve).
   - A concrete-room reverb zone gives more echo the further away a sound is (the `ReverbZoneMix` curve).
   - Room tone plays underneath.
   - Sounds too quiet to hear at the listener are skipped.
10. **Mix.**
    - 24 voices: 18 one-shots and 6 loops. Priority is loudness at the listener.
    - Short sounds use ADPCM and decompress on load, and loops use Vorbis.
    - Audio memory stays at 30 MB or less.
11. **Dragon:** chirps, giggles (the pack's laughs, pitched up), a gasp and a boing when its eyes pop, tiny claps, a happy pant and a sleepy yawn.
12. **Visor:** a small tick for each shard that hits it, and a soft splat for juice or drool.
13. **Game sounds:** menu clicks, the bill's coin ticks, combo tones that rise a step per combo level, stars, results stingers and the receipt printing. They aren't placed in the room, and they have their own volume slider.

### 6.10 Things to hit, and the room ("Neon Room", world 1)

**Zones**, all in one room. It grows to about 16 × 10 m if needed (builder's call).
- **Kitchen corner:**
  - a counter;
  - a dishwasher holding plates and glasses (E opens the door, or knock it open; smash the racks);
  - shelves of plates, bowls, glasses and mugs;
  - `electric_stove`, `vintage_electric_kettle`, `pot_enamel_01`, `wooden_cutting_board`, and the brass pan on a hook.
- **Bedroom corner:**
  - the bed with its mattress, duvet and pillows;
  - a nightstand with an alarm clock and a lamp;
  - curtains on the window-pane wall.
- **Living corner:**
  - a sofa (`sofa_02`) and an ottoman;
  - both TVs, the boombox, the radio and the laptop;
  - vases and the tea set on a low table;
  - an empty aquarium on a stand.
- **Office corner:**
  - the metal desk with two monitors, a keyboard and mouse, the phone, a stapler and stationery;
  - a printer on a stand that throws out paper when hit (the sheets flutter down like real paper, 6.13);
  - the water cooler, with a Wet Floor sign beside it;
  - a wall clock.
- **Party table:** a champagne tower of coupes on a round table (its size follows the graphics level, 6.12). The piñata hangs above it from Part 2.
- **Gallery:** the marble bust and the cat and horse statues on plinths, plus the ornate mirror.
- **Middle of the room:**
  - a clothesline with sheets and towels;
  - the punching bag;
  - bottles, bulbs and a lantern hanging on ropes;
  - a chandelier on a chain.
- **Near the weapon rack:**
  - a table of fruit and cakes, with watermelons and pumpkins;
  - crates;
  - a cardboard box and plastic bottles;
  - the trash cans.

**Carried over from 3.2:** an old CRT TV, the laptop, the ornate mirror, the desk lamp, the ceiling lamp, two vases, two trash cans, two chairs and a table. All are re-processed into glued pieces.

**Removed:** the 13 stand-in boxes. The printer and keyboard come back as modelled items in the office corner. The toilet, jar and beer bottle have no free model, so the items above replace them.

**Surfaces.** The neon-noir look stays: coloured light, the painted neon words BREAK and SMASH, and graffiti. Floors, walls and shelving get Poly Haven photo textures (concrete, painted concrete or brick, plywood, metal).

**The word "rage".** The glowing pink RAGE painting and its glow are removed. HERE takes its place, painted in the same neon style. The glyphs H, E and R already exist in `make_textures.py`. No player-visible text says "rage". The game's title on the menu is **BREAK HERE**, a proposal the owner can change. Internal names (the code namespace, folders, the editor's *Tools → Rage Room* menu) stay, because renaming them would break upgrades and players never see them.

### 6.11 Home screen, ways to play, worlds and settings

**Scenes.** `MainMenu` (the home screen) comes first in Build Settings, then `ChallengeHall` (6.16) and one scene per world. The kit's setup builds them and registers them in Build Settings.

**Home screen.**

```text
 BREAK HERE                                        ⚙   🏆
                 ( dragon sitting on the logo )
 [ FREE SMASH ]      [ CHALLENGES ]      [ SCORE ATTACK ]
 World: Neon Room ›                     Best bill: $4,382
```

- The title BREAK HERE sits over a still of the Neon Room that pans slowly. The setup renders the still, which is cheaper than loading the room behind the menu.
- **Free Smash:** the chosen world with no timer. The damage bill runs in a corner and can be hidden.
- **Challenges:** the level map (6.16).
- **Score Attack:** 60 seconds in the chosen world (6.17).
- **World:** cards with a thumbnail, name, description and best bill. The Neon Room is the only world in 4.x, and each visit starts fresh.
- **Settings (⚙), Achievements (🏆), Credits,** and **Quit** on desktop only (iPhone apps don't quit).
- **The dragon** sits on the logo from Part 4 (6.15), and a Dragon page sets its outfit.

**Results screen**, after Score Attack and each challenge: the stars, the bill or receipt, the best combo, new bests and achievements earned, with Again, Watch replay, Photo and Home.

**Tutorial.** On the first visit, and from Settings: 30 seconds in five steps, each finished by doing it. Look around; swing the bat at a plate; throw a stone at a bottle; open the weapon menu and take the katana; cut a watermelon in half. It sets out its own plate, bottle and watermelon by the start point, and it can be skipped at any time. From Part 4, the dragon points things out.

**Worlds are data.** A `WorldCatalog` asset lists each world's display name, scene, thumbnail and description. A new world is a new scene plus one catalogue entry, and the docs say how. Loading is asynchronous, with a loading screen.

**Pause menu** (Esc, or a pause button on touch): Resume, Weapons, Reset world (Free Smash: every item back to whole) or Restart (Score Attack and challenges), Photo mode, Settings, Home.

**Settings**, saved in PlayerPrefs and applied at launch:
- **Graphics:**
  - level: Auto (the default), Low, Medium, High or Ultra;
  - frame-rate cap: 30, 60, or 120 on ProMotion devices.
- **Sound:** master, effects, ambience and interface volume.
- **Controls:** look sensitivity, invert Y, and a left-handed touch layout.
- **Game:** show the bill in Free Smash; trajectory dots in Challenges (first levels, always, or off); the camera following each shot; replay the tutorial.
- **Feel:** the existing shake, flash, haptics, hit-stop and slow-motion settings (`FeelSettings`), plus on/off switches for visor effects, the dragon, the dragon's drool, and comic sounds.

**UI.** Built with Unity UI; it scales with the screen and respects the iPhone safe area. It uses touch-sized buttons and the neon style.

### 6.12 Graphics levels and budgets

| | Low | Medium | High | Ultra |
|---|---|---|---|---|
| Typical device | iPhone 8–XR | iPhone 11–13 | iPhone 14–15 | iPhone 15 Pro and newer, iPad Pro, PC |
| Render scale | 0.7 | 0.85 | 1.0 | 1.0 + MSAA 4× |
| Shadows | main light, hard, 1 cascade, 8 m | soft, 1 cascade, 12 m | soft, 2 cascades, 18 m | soft, 4 cascades, 25 m |
| Post-processing | tone mapping | + bloom | + bloom, ambient occlusion | + high-quality ambient occlusion |
| Textures | half resolution | full (1K for small items on phones) | full | full, 2K |
| Awake rigidbodies | 120 | 180 | 250 | 400 |
| New bodies per frame (rest become dust) | 40 | 60 | 80 | 120 |
| Cloth particles (all cloth) | 1,500 | 3,000 | 5,000 | 8,000 |
| Particles (stuffing, dust, juice, powder) | 300 | 600 | 1,000 | 2,000 |
| Champagne tower | 3 tiers (14 coupes) | 4 tiers (30) | 4 tiers (30) | 5 tiers (55) |
| Candy in the piñata | 20 | 40 | 60 | 100 |
| Replay recording | 30 Hz | 30 Hz | 30 Hz | 60 Hz |
| Effects density | 50% | 75% | 100% | 100% |
| Default frame rate | 30 | 60 | 60 | 60 (120 where supported) |
| Physics step | 1/50 s | 1/60 s | 1/90 s | 1/120 s |
| Visor drops and shards | plain sprites | bend the view | bend the view | bend the view |
| Dragon | simpler eye shading | full | full | full |

**Auto level.**
- On first launch, Auto picks a level from the device: memory (`SystemInfo.systemMemorySize`), GPU memory, CPU cores, and on iOS the device generation.
- During play, if the frame time misses the target for 10 s, Auto steps down one level, at most once per session, and never back up mid-session.
- It looks again at the next launch. Choosing a level by hand switches Auto off.

**Fixed budgets** (at High):
- ≤ 600k visible triangles;
- ≤ 300 MB texture memory on iPhone (ASTC);
- ≤ 400 draw calls (SRP Batcher);
- ≤ 200 intact breakables, which are cheap while whole and asleep. Repeated items (coupes, plates, candy) share meshes and materials, so the SRP Batcher keeps draw calls down;
- a cut takes ≤ 2 ms;
- the cloth solver takes ≤ 2.5 ms a frame;
- 24 audio voices and ≤ 30 MB of audio.

**What runs out first** as worlds grow: awake debris bodies, cloth particles, texture memory, and in Challenges the stacked pieces awake at once. Raising them is a deliberate per-level change checked on a device build.

**Content that grows is data with automatic checks.** Levels are JSON files checked in Bullet, achievements are a rules table fed by game events, prices are a list, and the save file has a version with upgrades. Adding more doesn't add code or manual testing.

### 6.13 Real-world physics

Unity's physics engine (PhysX) runs the game on PC and iPhone. On top of it, every item gets real-world values, plus the effects PhysX leaves out.

**Mass, balance and hollowness from the real shape.**
- Mass, centre of mass and the inertia tensor are computed in Blender from each model's actual mesh and its material's density, then set on the rigidbody. A bottle is a glass shell; a hammer's weight sits in its head.
- Pieces get their own values.
- A computed mass outside the real range for that item (table below) is corrected to fit it.

**Materials.** Real densities and typical masses. The builder puts the final table in code, with sources:

| Material | Density (kg/m³) | Bounce on concrete | Typical masses |
|---|---|---|---|
| Soda-lime glass | 2,500 | 0.2–0.3 | wine bottle 0.5 kg, tumbler 0.25 kg, wine glass 0.15 kg, coupe 0.18 kg, 50 × 30 cm × 4 mm pane 1.5 kg |
| Porcelain, stoneware | 2,400 | 0.2 | dinner plate 0.55 kg, mug 0.35 kg, teapot 0.8 kg |
| Terracotta | 1,900 | 0.15 | 15 cm plant pot 0.6 kg |
| Marble | 2,700 | 0.3 | bust 10–25 kg |
| Pine, oak, plywood | 500, 750, 600 | 0.4 | crate 4 kg, chair 5 kg, 100 cm plank 1 kg |
| Sandstone | 2,300 | 0.3 | 20 × 10 × 10 cm block 4.6 kg |
| Steel, cast iron, brass, aluminium | 7,850, 7,200, 8,500, 2,700 | 0.5 | iron rod 2.5 kg, frying pan 1.1 kg, fire extinguisher 4.5 kg (with powder) |
| Plastics (ABS, HDPE, polycarbonate) | 1,050, 950, 1,200 | 0.4 | empty gallon jug 0.12 kg, full 19 L cooler bottle 20 kg |
| Fruit, cake | 850, 400; watermelon 960; pumpkin flesh ~900 around a hollow | 0.1 | apple 0.2 kg, watermelon 6 kg, pumpkin 5 kg |
| Papier-mâché | ~400 | 0.2 | piñata 0.8 kg, plus 1.5 kg of candy |
| Bowling ball (resin shell, dense core) | ~1,200 overall | 0.2 on wood | 6.4 kg (14 lb) |
| Football (inflated) | n/a | 0.75–0.85 | 0.43 kg |
| Baseball | n/a | 0.5–0.55 | 0.145 kg |
| Punching bag (leather, sand) | 1,600 (sand) | 0.05 | 30 kg |
| Appliances | composite | 0.3 | microwave 12 kg, CRT TV 9 kg, dishwasher 40 kg |

**Friction and bounce per pair of materials,** not one value per object: glass on wood, glass on concrete, steel on steel, rubber on concrete, and so on. They're applied per contact through Unity's contact modification (`Physics.ContactModifyEvent`), limited to dynamic breakables. If that's switched off, the per-material values apply. Water from the cooler makes a wet patch with lower friction, so things slide further through it.

**Rolling resistance.** PhysX has none, so round things roll forever. A torque against rolling of C_rr × normal force × radius is applied per material pair: about 0.005 for a glass bottle on concrete, 0.01 for a bowling ball on wood, 0.02 for a football, 0.05 for fruit.

**Air drag.** Quadratic drag (½·ρ·C_d·A·v²) acts on light or large things: cardboard, pillows, balls, cloth pieces, stuffing. Everything else has zero linear damping. A pillow drifts; a stone doesn't. Paper sheets also get lift and a turning force from the air, so they sway and glide down instead of dropping.

**Spin.** Unity caps spin at 7 rad/s by default, so shards and stones turn unnaturally slowly. The cap is raised to 100 rad/s.

**Accuracy settings:**
- the physics step per graphics level (6.12);
- the Temporal Gauss-Seidel solver: PhysX's sub-stepping solver, and the 3D counterpart of what keeps Box2D's stacks steady. The setup sets it once in the project's Physics settings through Unity's own settings API, and logs it;
- solver iterations set per body, so accuracy goes where it's needed: 12 position and 4 velocity for stacked pieces, 8 and 2 by default, 4 and 1 for small debris;
- speculative continuous collision for shards and thrown things;
- a bounce threshold of 0.5 m/s, so small bounces still bounce;
- a 5 mm contact offset for small items, so plates and shards lie flat instead of hovering;
- sleep thresholds low enough that slow rolls don't stop early;
- a minimum mass for shards, so touching bodies stay within a 1:1000 mass ratio.

**Stacks that stand** (challenge towers, the champagne tower, shelves of plates):
- their start poses are settled: in Bullet when levels are designed, and again in PhysX by the setup inside the editor, which saves the settled poses;
- they start asleep, so they cost nothing and can't creep. A sleeping piece still takes a hit's full momentum, because PhysX wakes it on contact;
- in Challenges, towers are also frozen while you aim. A piece frozen at the moment of contact would act like a wall and the shot would bounce off, so pieces are unfrozen ahead of contact: each step, moving bodies sweep ahead along their path, and any frozen piece they could reach in the next step is unfrozen first. When a piece unfreezes, everything it holds up unfreezes too, so a hit at the bottom brings down everything above it;
- they get the extra solver iterations above.

**Breaking calibrated to real tests.** Each line is a test case:
- a wine bottle onto concrete survives 30 cm, and usually breaks from 1 m;
- a glass knocked off a 75 cm table onto concrete breaks;
- a dinner plate dropped flat from 1 m onto tile breaks;
- a knuckle tap does nothing;
- a full bat swing shatters a vase;
- a 0.4 kg stone at 15 m/s breaks a window pane; at 5 m/s it cracks it at most;
- a football at 15 m/s doesn't break a window pane, and knocks a wine glass over (the glass may break when it lands);
- a watermelon dropped onto concrete cracks from 1 m and splits open from 2 m;
- one full bat swing cracks a watermelon open; a katana cuts it in half;
- a piñata takes 4–8 full bat swings to open; a blade slit opens it at once;
- a bowling ball rolled at 7 m/s across 10 m of wood floor loses only a few percent of its speed;
- the champagne tower and every challenge tower stand untouched for 60 s with no piece moving more than 1 cm, and one bat hit to the bottom tier brings the whole champagne tower down;
- a full-draw slingshot stone breaks a glass pane and knocks a plank off; a full-draw baseball doesn't break a sandstone block.

**Cross-check in a second engine: Bullet.**
- The drop, bounce, roll and swing cases also run in this container in Bullet, an open-source physics engine, with the same values. Its wheels stop at Python 3.11, so it runs under a separate Python 3.11, with MuJoCo as the fallback.
- This catches numbers that don't behave like the real world before the owner sees them.
- Bullet also settles and checks every challenge level and the champagne tower (6.16).
- The check scripts ship in `Tools/PhysicsCheck`, and results go in `Docs/PHYSICS_CHECKS.md`.
- Bullet is a build-time tool only. None of it ships inside the game.

### 6.14 Safety visor effects

Real rage rooms make you wear a safety visor. The player wears one too, and whatever hits it shows on screen.

**Shards.**
- When something breaks within ~3 m, any piece whose path crosses the camera within 0.2 s hits the visor at that point on screen.
- On a heavy break within 2 m, up to 3 small pieces are sent toward the camera, inside the break's natural spread, so it happens reliably.
- Those pieces stop at the visor instead of passing into the camera.

**What sticks, by material** (each hit makes a tick sound):
- **glass:** a tiny shard and a small star scratch, which slide down and fade (1–2 s; the scratch lasts 3 s);
- **ceramic and stone:** a chip that bounces off, plus a dust smudge;
- **wood:** a splinter and dust;
- **food:** a juice splat that runs down; watermelon and pumpkin add a seed or two that stick, then slide;
- **powder** (the fire extinguisher): a white dusting that fades in ~2 s;
- **candy:** bounces off;
- **water:** drops that run down;
- **stuffing:** a cotton tuft that clings, then drifts off;
- **electronics:** a spark flash.

**Drool** from the dragon (6.15) lands as wet drops that wobble, slide down leaving a trail, and fade.

**Rendering.** Quads sit on a camera layer just past the near plane and draw after transparent objects. A hand-written URP shader bends the view through each drop or shard (a normal map over the camera's opaque texture) and adds a highlight. On Low, or wherever the shader isn't supported, they fall back to plain transparent sprites.

**Never in the way.**
- At most 24 items at once; the oldest fade first.
- They're small and mostly toward the edges.
- Nothing covers the centre crosshair for more than 0.5 s.
- Settings can switch off visor effects and drool.

### 6.15 Dragon buddy

**The look follows the owner's reference picture,** a cute baby dragon sitting upright:
- **head:** big and round, about 45% of its height, with a short snout;
- **frill:** a crown of green spikes fanning around the face like a mane, two taller horns on top, and some spike tips turning orange-amber;
- **ears:** small spiky fins at the sides of the head;
- **eyes:** very large, round and forward-facing, with amber-orange irises, darker orange rims, big black pupils, dark lid edges and strong wet highlights;
- **nose and mouth:** a small dusky mauve nose with nostrils, and a small smiling mouth with tiny white teeth;
- **skin:** emerald-to-olive green with fine pebble scales, a slightly lighter, ridged belly;
- **limbs:** chunky little legs and small arms, with curved ivory-white claws;
- **back:** small spiky green wings and back spines;
- **tail:** with spines, shading toward teal.

Its materials are realistic: soft, scaly skin and glossy, wet eyes. The picture's warm backlight isn't part of the model.

**Where it sits.** It's about 30 cm long and perches on your left shoulder, since swings come from the right, showing in the lower-left of the screen. It leans in to watch, and climbs forward when it celebrates.

**Model.** Built in Blender to match the picture:
- ≤ 15k triangles;
- separate eyeballs (iris, pupil and cornea), eyelids, a jaw, and a three-bone tongue;
- arms and hands, wings and tail;
- keyframed clips: idle, lean in, clap, tongue out, flinch, cover eyes, yawn and giggle.

The owner gets a preview render beside the reference picture to approve before it's animated.

**Eyes that move like real eyes** (procedural, in C#):
- **What it looks at,** by priority: the weapon tip during the wind-up and swing; the hit point at impact; big flying pieces; a thrown object; your face (the camera) when it's quiet; random points when it's bored.
- **Saccades:** fast jumps of up to ~500°/s, lasting 20–200 ms, between fixations of 200–600 ms, with tiny micro-saccades.
- **Smooth pursuit** of moving targets up to ~30°/s, with catch-up saccades beyond that.
- **Vergence:** each eye aims at the target separately, so a near target makes it go slightly cross-eyed.
- **Head and eyes:** the eyes lead. The head follows a target more than 20° off centre, ~150 ms later, on a damped spring. The eyes turn at most ±35° sideways and ±25° up and down.
- **Lids** follow the eyes' vertical angle. It blinks every 2–6 s, plus a startle blink on big hits.
- **Pupils** widen with excitement and narrow at impact flashes.

**Reactions:**
- **Wind-up:** it locks onto the weapon, tilts its head and leans in.
- **A hit:** it flinches and blinks, scaled by force.
- **A heavy break** (a big shatter, or 3 breaks within 2 s): its eyes pop out on springs with a cartoon boing and wobble, the pupils shrink to dots, then the eyes snap back (~0.6 s).
- **Applause,** after a heavy break or a streak: it claps its little hands 4–8 times with its tongue out, its tail wagging and giggling. Drool drips, and sometimes a drop lands on the visor (at most one every 3 s).
- **Debris flying close:** it covers its eyes with a wing.
- **Quiet for 20 s:** it yawns, looks at you, and puffs a little smoke from its nostrils.
- **Holding or throwing something:** it watches the object, then follows the throw.

**Extras:**
- **On the home screen** it sits on the BREAK HERE logo. Its eyes follow your finger or the mouse (the same gaze system, aimed at the pointer), and it giggles and wiggles when tapped.
- **Pet it:** touch and hold it (on desktop, a pet key; builder's call). It closes its eyes, leans into your touch, purrs and curls its tail. Keep going too long and it giggles and squirms away.
- **Feed it an apple** from the fruit table: hold the apple near your shoulder, or toss it gently up beside it. If it passes within ~40 cm, the dragon lunges, catches it in its mouth, crunches, swallows, and burps a tiny smoke ring. If it misses, it watches the apple fall with sad eyes. After 3 apples it's full for a minute.
- **Outfits:** six, modelled in Blender and fitted to its head, face or neck: sunglasses, a hard hat, a party hat, a bow tie, a chef's hat and headphones. One per slot, chosen on the home screen's Dragon page, and shown on the logo and on your shoulder. Each is unlocked by an achievement (6.19), for example the hard hat for breaking 100 things and the chef's hat for 50 plates.
- **In Challenges** its eyes follow each shot. It cheers and claps when a tower falls, and covers its face with its wings on a miss.
- **In photo mode** it can pose: wave, clap, tongue out, or a cool pose.

Settings can switch the dragon off.

### 6.16 Catapult Challenges

An original take on the launch-at-towers genre: first person, in 3D, with the same breaking and physics as everywhere else.

**The hall.** A long hall of about 30 × 10 m in the Neon Room's style (same materials and lights), in its own scene, `ChallengeHall`. The slingshot stands at one end, and the towers stand 8–25 m away on low platforms. Here you only use the slingshot, so the weapon menu is off.

**The slingshot.**
- A waist-high wooden Y-frame bolted to the floor, with thick rubber tubing, a leather pouch and a ratchet winch, so it stores far more energy than arms could.
- The next projectile drops into the pouch by itself, and the queue of what's left shows at the bottom of the screen.
- **Draw:** hold the action button (the left mouse button, or the throw button on touch) to wind the winch. The draw rises from 0 to 1 over ~1.2 s and holds at full. Aim by looking while you hold, as with throwing, and release to shoot. On touch you can also drag back from the pouch. The tubing stretches and creaks with the draw.
- **Release:** the stored energy is E = 600 J × draw², with the draw from 0 to 1. The launch speed is v = √(2E ÷ (m + 0.6 kg)), where 0.6 kg stands for the rubber and pouch moving with the shot. At full draw a stone (0.3 kg) leaves at ~36 m/s, a baseball at ~40 m/s, a wine bottle at ~33 m/s, and a bowling ball at only ~13 m/s: heavier things fly slower and shorter, but hit harder.
- **Trajectory dots** use the same gravity and air drag as the flight. They're on for levels 1–5, then follow the setting.
- The camera can follow the shot for a moment (a setting), and time slows for a big collapse.

**Projectiles:** stones (all-round), baseballs (light and bouncy), wine bottles (they burst on impact; good on glass, weak on stone) and bowling balls (slow and short-ranged, but they plough through anything). Each level hands out a fixed list, such as three stones and a bowling ball.

**Towers** are built from three kinds of block, plus crates and plinths, and they break by the usual glued-piece rules:
- glass panes, 50 × 30 cm × 4 mm (1.5 kg), which crack and shatter;
- pine planks, 100 or 50 cm × 10 × 2 cm (1 or 0.5 kg), which snap and splinter;
- sandstone blocks, 20 × 10 × 10 cm (4.6 kg), which chip and crack, and split under heavy hits.

**Targets:** garden gnomes (`garden_gnome`, scaled to 30 cm, ceramic, ~1.5 kg) standing on and inside the towers. A gnome is down when it breaks, falls more than 50 cm, or tips past 60°. Down every gnome to clear the level.

**Stars.** Each level gives a number of shots and a par below that. Clearing it earns ★; clearing within par + 1 shots earns ★★; clearing within par earns ★★★. Out of shots with a gnome still up, the level waits up to 5 s for things to settle, then fails and offers Retry and Map. The damage bill and combos (6.17) run too, and the best bill for each level is saved.

**Level map.** 20 levels on a winding path, each showing its stars. Clearing one unlocks the next. The progression:
- 1–3 teach one material each: planks, then glass, then stone;
- 4–7 mix materials;
- 8–11 build taller, with shelters to knock gnomes out of;
- 12–15 bring in bottles and bowling balls;
- 16–20 combine everything into heavier forts.

**Levels are data.** Each level is a JSON file in `Tools/ContentGen/levels/`: its pieces (type, size, pose), gnomes, projectiles, shots and par, and the starting view. The setup imports each as a `ChallengeLevel` asset. A new level is a new file, and the docs say how.

**Fair and steady.**
- Before shipping, every level is settled and checked in Bullet, the second engine (6.13): untouched, it stands for 60 s with no piece moving more than 1 cm, and a recorded reference solution clears it within par.
- The setup settles each level again in PhysX inside the editor and saves the poses, so towers don't creep when loaded.
- Towers start asleep, and stay frozen while you aim until a shot is about to reach them (6.13).

**The dragon** (Part 4) follows each shot with its eyes, cheers and claps when a tower falls, and covers its face with its wings on a miss.

**Not Angry Birds:** no birds, pigs, powers or side-on view. It's a first-person neon hall with a mounted slingshot, real objects and garden gnomes.

### 6.17 Damage bill, combos and Score Attack

**Prices.** Every breakable item has its real retail price in a price list (a data asset). For example: dinner plate $8, wine glass $10, coupe $12, watermelon $6, vase $40, antique vase $300, CRT TV $80, monitor $180, printer $150, water cooler $140, aquarium $120, ornate mirror $250, chandelier $400, laptop $600, dishwasher $700, marble bust $900, glass pane $30, garden gnome $25. The builder completes the list from typical prices. Anything missing from the list falls back to a price by material and size, and a test lists every breakable without its own price.

**The bill.**
- An item adds 25% of its price the first time it cracks, chips or is slit, and the rest when it breaks apart or tears into pieces. Things that only crack (laminated glass, the cooler's bottle) add the rest when they're fully damaged. Pieces breaking further add nothing.
- Weapons, stones, balls, candy and the room itself (walls, floor) don't count.
- The running total counts up in a corner with coin ticks.

**Combos.**
- A break (an item breaking apart, or a cut) within 1.5 s of the last one continues the combo.
- The multiplier steps up with the combo: ×1.5 at 3 breaks, ×2 at 5, ×3 at 8, ×4 at 12, and ×5 at 16, which is the cap.
- The combo shows beside the crosshair with a ring counting down the 1.5 s, and each step plays a rising tone. From Part 4 the dragon claps from ×3.
- The score adds each amount on the bill times the multiplier at that moment.

**Score Attack.**
- 60 seconds in the chosen world, after a 3-2-1 countdown. The world resets first, so every round starts the same.
- At zero, time slows to a stop and the receipt prints:

```text
     BREAK HERE · Neon Room
     Score Attack · 60 s · 13 Dec 2026
     ----------------------------------
     Dinner plate     x9        $72.00
     Wine glass       x6        $60.00
     CRT TV           x1        $80.00
     Ornate mirror    x1       $250.00
     ...
     ----------------------------------
     Subtotal                $1,904.00
     Combo bonus (best x4)     $988.00
     TOTAL                   $2,892.00
     ** NEW BEST **
     Thank you for smashing!
```

- Buttons: Again, Watch replay, Save receipt (to Photos, as in photo mode), and Home.
- The best total for each world is saved.

**Elsewhere.** In Free Smash the bill runs (it can be hidden), and Reset world zeroes it. In Challenges it's shown per level.

### 6.18 Replays and photo mode

**Recording** is always on, and cheap:
- a ring buffer holds the last 10 s: the pose of every moving body at 30 Hz (60 Hz on Ultra), compressed (positions to 1 mm, rotations in 3 × 16 bits);
- plus events: breaks (which item and which pieces), cuts (the plane), new bodies, effects, sounds, and the camera and weapon poses;
- about 1 MB for 250 moving bodies.

**Best smash.** The 4-second window with the biggest gain on the bill (in Free Smash, the biggest break). When a new best happens, its window is copied out of the ring buffer and kept for the session.

**Watching it** (from the results screen or the pause menu):
- The live world pauses. Render-only stand-ins replay the recorded poses at quarter speed, sounds replay pitched down, and effects play again where they happened.
- A cinematic camera cuts between 2–3 shots around the impact (a low orbit, a dolly past, a close-up), keeping the impact in view and the camera out of walls.
- It can be skipped, and afterwards the live world carries on exactly as it was.

**Photo mode** (from the pause menu, or a camera button):
- time freezes and the HUD hides;
- a free camera moves within 3 m of where you stood: drag to look, two fingers to move, pinch to zoom (WASD and the mouse on desktop), and tap to focus;
- looks: natural, warm, cool, black and white, and neon;
- Save puts the picture in the Photos app on iPhone (NativeGallery) or the Pictures folder on PC, and Share opens the iPhone share sheet (NativeShare);
- from Part 4, the dragon can pose.

### 6.19 Achievements and saving progress

**Achievements.** About 24, earned from game events, announced with a small toast and listed on the home screen. Examples:
- First break;
- Plate smasher: 100 plates;
- Champagne cascade: 20 coupes within 5 s;
- Clean cut: a watermelon cut in half;
- Strike: one bowling-ball roll breaks 10 glasses;
- Big bill: $10,000 in one Score Attack;
- Combo ×5;
- Three stars on any level, and all 60 stars;
- Out of office: everything in the office corner broken;
- Piñata party: the piñata emptied (Part 2);
- Dragon's friend: 10 apples fed to the dragon (Part 4).

They're a rules table fed by game events (breaks, cuts, combos, rounds ending, levels cleared), not checks scattered through the code, so a new achievement is one new entry. Some unlock dragon outfits (6.15).

**Saving.** Settings stay in PlayerPrefs. Progress (bests, stars, achievements, outfits, whether the tutorial is done, and counters) is one JSON file in the app's data folder:
- it's written to a temporary file and swapped in, and the previous copy is kept as a backup, so a crash mid-save loses nothing;
- a damaged file falls back to the backup, then to a fresh start, never a crash;
- it has a version number with step-by-step upgrades, so later parts can add to it safely;
- it's written at checkpoints (a round's end, a level cleared, an achievement), never every frame.

### 6.20 Delivery in four parts

Each part is a playable zip with updated docs, a CHANGELOG entry and a START_HERE checklist.

1. **Part 1 (4.0), "Real":**
   - the models and textures, including kitchen items, plates, glasses and the dishwasher;
   - glued-piece breaking and blade cuts;
   - all 18 weapons, throwing, rolling and picking up;
   - the weapon menu with credits;
   - the sound;
   - real-world physics values and the second-engine cross-check (6.13);
   - visor shards and splats (6.14);
   - the photo-textured room, with HERE replacing RAGE;
   - the new items: the champagne tower, watermelons and pumpkins, the office corner and the aquarium;
   - the stacking settings (6.13).

   The upgrade is a clean replace: close Unity, delete `Assets/_Project` and `Assets/Models`, copy in the kit, and reopen. The first run builds the room. Settings changed in 3.2 go back to the defaults.
2. **Part 2 (4.1), "Soft":**
   - the cloth solver;
   - curtains, the clothesline, ropes and hanging items, the chandelier chain and the punching bag;
   - the bed and bedding, the sofa and ottoman;
   - stuffing;
   - the piñata and its candy.

   Copy it over Part 1; no deleting.
3. **Part 3 (4.2), "Game":**
   - the home screen with Free Smash, Challenges and Score Attack, the results screen and the tutorial;
   - the damage bill, combos and the receipt;
   - Catapult Challenges: the hall, the slingshot and 20 levels on a level map;
   - replays and photo mode;
   - achievements and saved progress;
   - worlds, the pause menu and settings;
   - graphics levels with Auto;
   - credits on the menu.

   Copy it over. Part 3 is now the largest. If it runs long, Challenges follow in their own zip (4.2.1) soon after, so the rest isn't held up.
4. **Part 4 (4.3), "Dragon":**
   - the dragon buddy, with its eyes, reactions and sounds;
   - drool on the visor;
   - the dragon on the home screen, petting, apples and outfits;
   - its reactions in Challenges and its photo-mode poses;
   - the dragon switches in Settings.

   Copy it over. The dragon's preview render is approved before animation starts.

**Later, not in this round:** more worlds (point 8 of the suggestions): an Office, a Kitchen, and a Junkyard with a car to smash. Each is a new scene plus a catalogue entry (6.11).

The owner can ask for one combined zip instead.

### 6.21 Testing

- **Test-first in the offline harness**, for everything that doesn't need real physics:
  - the glue solver: load, falloff, damage over hits, crack growth, groups, momentum and anchors;
  - the slicer: the split, caps with holes, a closed result, and bonds;
  - the edge test and the energy check;
  - weapon physics from mass and inertia;
  - throw speed from power and mass, and pickup;
  - the cloth solver: pins hold, links converge, pressure holds volume, no blow-ups over 10k steps, a blade cuts exactly the links it crosses, blunt and thrown hits never cut, pieces separate, sleeping;
  - stuffing emission rules;
  - sound choice: layer, pitch, surface pairing, rolling versus sliding, distance curves, voice priority;
  - the menu flow and the world catalogue, saving and applying settings, and Auto level picking and stepping down;
  - the reaction matrix in 6.5, as one table-driven test per cell;
  - physics: mass, centre of mass and inertia against analytic shapes (solid sphere, thin shell, rod), rolling-resistance and drag formulas, the per-pair friction table, and the breaking calibration cases in 6.13;
  - visor: which pieces hit it, the screen position, the lifetime and the never-covers-the-centre rule;
  - dragon: target priority, saccade and fixation timing, pursuit, vergence, the eye limits, head lag, blink timing, and the triggers and cooldowns for eye pops, applause and drool; petting, the apple catch range, and outfit slots;
  - the bill: prices, 25% once on the first crack and the rest on breaking, pieces adding nothing, combo timing and multiplier steps, Score Attack's timer and reset;
  - challenges: launch speed from draw and mass, trajectory dots matching the flight with drag, frozen pieces unfreezing before a shot arrives (and everything above them with them), the gnome-down rules, stars, failing, unlocking, and level data checks (no overlapping pieces, every piece supported, every gnome reachable at the slingshot's speeds);
  - replays: recording then playing back gives the same poses within the compression limits, the best-smash window, and the live world unchanged afterwards; photo mode restoring time;
  - saving: the safe write, recovery from a damaged or missing file, and upgrades from older versions;
  - achievements, outfit unlocks and the tutorial steps;
  - the piñata's candy release, the extinguisher's push with distance, paper flutter, and the wet floor's friction.
- **Cross-check in Bullet** for drops, bounces, rolls and swings (6.13), plus every challenge level and the champagne tower standing for 60 s, and each level's reference solution clearing it within par. Written up in `Docs/PHYSICS_CHECKS.md`.
- **Blender QA per model:**
  - triangle budget;
  - closed pieces;
  - a single connected glue graph;
  - piece volumes that add up to the whole within 2%;
  - shells of ≤ 255 polygons;
  - real-world size;
  - a contact sheet.
- **API audit** against Unity 6.3, with and without URP.
- **The owner's play test:** a checklist per part (each weapon, each material, a fall, a roll, a throw, a cut, a tear, the bed, near versus far sound, every menu, each graphics level, each way to play, a challenge level, the receipt, a replay, a photo).

## 7. Who decided what

**From the owner:**
- real free models and textures;
- breaking by hit strength;
- more weapons: a swingable sword, throwable stones, a kitchen knife, a ball, an iron rod and a baseball bat;
- a menu to choose them, with high-quality models;
- suggestions of things to hit;
- sound by fall, behaviour and distance;
- curtains and hanging sheets that a sword tears into pieces, but that a stone or bat only moves;
- real-world physics for every item with every weapon;
- a dishwasher, plates, glasses, and bedding that splits with cotton coming out when knifed;
- a game menu with Start, load worlds (the current scene as a world), and settings including graphics intensity for any phone;
- removing the RAGE lighting and the word "rage", with HERE instead;
- shards from breaks hitting the camera view;
- a small, cute dragon whose eyes look in all directions realistically, following the swings. Its eyes pop out comically on heavy breaks, and it applauds with its tongue out, with saliva falling on the screen;
- the dragon must look like the reference picture they sent ("keep this dragon");
- every item reacting as closely as possible to real-world physics;
- all of suggestion points 1–7:
  - a home screen with Free Smash, Challenges and Score Attack, a results screen and a tutorial;
  - Catapult Challenges;
  - a damage bill with combos, and a 60-second Score Attack ending in a receipt;
  - more things to smash: a champagne tower, watermelons and pumpkins, a piñata, an office corner, an aquarium;
  - more weapons: a frying pan, a bowling ball, a fire extinguisher, a hammer, a pipe wrench;
  - dragon extras: petting, apples, outfits unlocked by achievements;
  - a slow-motion replay and a photo mode;
- they asked whether Box2D would make a better engine, then chose to stick with Unity's own physics and the original plan, leaving Rapier out completely;
- iPhone as the target;
- a finished product.

**My calls, which the owner can correct:**
- Their "also …" replies are read as a yes to the plans so far.
- Real blade cuts; the question wasn't answered.
- The saber replaces the long sword. The golf club and steel pipe are dropped; the iron rod covers the pipe's role.
- "Ball" means a baseball or a football, chosen in the weapon menu.
- Modelled items stand in where there's no free scan (dishwasher, plates, glasses, mattress, bedding, curtains, knife, rod).
- HERE goes where RAGE was, in the same neon style, and the menu title is BREAK HERE. Internal names stay.
- Worlds are places, and each visit starts fresh, with no saving of broken state.
- Graphics levels are runtime presets with Auto, as in the table.
- Four parts, in this order, a zip after each. Part 1 needs a clean replace. The dragon comes last unless the owner wants it sooner.
- The dragon sits on the left shoulder, and a preview is approved before animation.
- Screen effects are framed as a safety visor, and Settings can switch off the visor effects, the dragon and the drool.
- Bullet cross-checks the physics, because PhysX can't run here.
- Meta's pack is used, with credits.
- 2K textures, with 1K for small objects on iPhone.
- What keeps Box2D's stacks steady, solving in small sub-steps, comes into the game through PhysX's Temporal Gauss-Seidel solver, with settled starts and accuracy per body (6.13).
- Points 1–7 are taken in full, including the items I hadn't starred. Point 8 (new worlds) stays a later part, and the junkyard car goes with the Junkyard world.
- Challenges are played in first person at a floor-mounted slingshot with a ratchet winch, in their own hall. The 20 levels are JSON data checked in Bullet, and stars come from shots used against a par.
- The bill uses real retail prices: 25% when an item first cracks, the rest when it breaks. Combos multiply the score, and the receipt shows the bonus on its own line.
- Replays are recorded, not re-simulated. Photos save through NativeGallery and NativeShare (MIT).
- No background music in 4.x.
- The fire extinguisher is scaled to the common 2 kg size so it can be thrown; the desk phone is cordless; the piñata comes with the hanging things in Part 2.

## 8. Left to the builder

- which Poly Haven textures the room and fabrics use;
- every tuning constant (strengths, λ, shares, thresholds, link stiffness, pressure);
- piece counts and cloth resolutions within the ranges and budgets;
- sound mix levels;
- UI styling within the neon look;
- exact key bindings;
- module, file and test names;
- whether furniture joints replace or wrap 3.2's assemblies;
- the exact room size and layout within the zones;
- the dragon's exact shapes and shading, within the reference picture;
- exact physical values, within the real-world ranges in 6.13;
- the 20 level designs, within the progression in 6.16;
- the full price list, from typical retail prices;
- achievements beyond the examples, and which outfit each unlocks;
- the outfits' exact shapes;
- the replay camera's shot rules, the receipt's look and the tutorial's wording.

## 9. Risks

- **Scanned meshes that aren't closed** break the cutting. A closed proxy fixes this; a model that still fails QA is dropped.
- **Few shatter, rip and stuffing recordings.** Offline layering fills the gap; another source would need a network allowance.
- **Cloth cost on old phones.** The budgets per level, sleeping and Auto's step-down are the guard rails. Low may simplify curtains to fewer particles.
- **PhysX doesn't run in this container.** Bullet cross-checks the numbers, but the final feel depends on the owner's play tests after each part.
- **A dragon built by script may not match the picture's appeal.** The preview checkpoint catches this before any animation work. More detail can be added by sculpting in Blender if needed.
- **The hand-written visor shader could fail to compile on some device.** It's checked at runtime, with plain sprites as the fallback.
- **Contact modification costs CPU** with many contacts. It's limited to dynamic breakables, and can be switched off per graphics level.
- **Tall stacks in PhysX** may jitter or creep even when Bullet says a level stands. The guard rails are settled starts, sleeping stacks, frozen towers in Challenges, the sub-stepping solver and extra iterations. A level that still creeps on a device is redesigned.
- **Body counts** from candy, coupes and fruit chunks. They're capped per graphics level, and candy freezes once it settles.
- **Part 3 is the largest part.** Challenges can follow in 4.2.1, so the rest isn't held up.
- **The photo plugins add native iPhone code.** If they fail in a build, photos fall back to the app's own folder, shown in the Files app.
- **Looking like Angry Birds.** The first-person view, the hall, the mounted slingshot, the real objects and the gnomes keep it our own. The owner checks the look in Part 3.
- **Zip size** is roughly 400–500 MB for Part 1 with the new models, split if needed. Parts 2 to 4 are smaller.
- **iPhone performance** is unknown until a device build.
