# Wooden Room objects

First run: add the plan under this text, then STOP until the user says go. No code yet. The plan has:
- The room's idea in one sentence. Suggestion: the study of an inventor who builds mechanical toys, in late sun.
- A floor plan to scale with walking routes, and pictures from the start point and three corners. Tools/ContentGen/wooden/study.py renders the room.
- Colours and materials. The room is nearly all orange now, so suggest one cool accent, such as bottle green in the books and a rug.
- Your questions, including which 3D printer the user has.

Positions are in metres, as in layout.json: x to the right, y ahead of the start.

## Found in the code on 25 December (confirm)
- Only whole items roll or flutter (ItemBuilder). Pieces that break off never do.
- Adding an object means rebuilding the room and baking its light. export.py also overwrites layout.json.
- The 22 book sets that break are solid blocks, not single books. The other 34 rows are above 2.3 m and were left out as out of reach.
- Bookcases, cabinets and the 42 papers on the floor are part of the shell (wooden_arch.fbx).
- The cup and papers on the desk fall, but don't shatter or flutter.

## One phase at a time. After each: commit, 3-line report with a picture, stop.

1. Base
- Pieces can roll and flutter, set per piece as data.
- One shared pool of paper sheets for the whole room, about 60 at High. The oldest is reused, as in Printer.
- The gear mechanism from your agent file.
- New objects get their own file, Data/Rooms/WoodenRoom.objects.json, like the logs. A menu command places them without baking light, like "Give Wooden Room Its Sounds".
- Start Docs/OBJECTS.md with the 23 kinds already in the room.
- Done when: a loose gear rolls away, a sheet glides down, and a new object stands in the room without a light bake.

2. Winged unicorn, the star
- Request: "Make a winged unicorn that walks and flaps its wings when I push it. Show off the gears, skip the motors, and make sure I can print it on a home 3D printer."
- In the room: about 1.2 m tall, wood with brass gears, one side open. Walk into it and it walks. Push faster and the wings beat faster.
- It comes apart into horn, legs, wing feathers, body boards, axles and gears. The gears roll away.
- Print files: the same design, about 20 cm tall.
- Try this spot first: x 1.5, y 5.4. Move the Big Log that lies there. The spot gets the sun, can be seen from the start over the giant log, and has a free lane of 3.9 x 1.4 m.
- Done when: it walks the lane, stops by itself, and one missing gear stops everything after it.

3. Low bookshelf
- Request: "Design a low bookshelf with two shelves that fits under my window, 48 inches wide and 28 inches tall. I have a saw and a drill, and I want to use wood from the hardware store. Include a shopping list and assembly steps."
- That is 1.22 x 0.71 m. It fits under the first window on the left (1.30 m wide, sill at 0.98 m).
- Real books on it, and the 20 cm unicorn on top.
- Done when: it comes apart at its screws first, then the boards split.

4. The things already there
- Ladder: rolls along its rail when pushed. Comes apart into rails, rungs, hooks and wheels.
- Books, all 56 rows, in mixed colours: a row is one object and its books are its parts. A hit loosens the books near it. Covers open and pages fly.
- Desk: the cup shatters, papers fly, scrolls roll. The 42 papers on the floor become real sheets.
- 3 swords: they hang on hooks. A hit knocks them down, they ring, and E picks them up. Steel doesn't shatter.
- Clock: its gears and spring come out.
- New: a rug in the accent colour (ticket RR-18).
- Done when: hitting a full shelf stays at 60 fps.

5. Bookcases and fitted cabinets
- Cut them out of the shell in Tools/ContentGen/wooden, as the desk and ladder were. One item per bay, so one hit doesn't bring down a whole wall.
- The bookcases get glass doors (ticket RR-18), and the glass goes first. Doors swing, shelves drop, and what stands on them falls.
- One light bake at the end.
- Done when: every bay can be taken apart down to a clean wall.

6. The shell (ask first)
- Floor, ceiling, outer walls and beams stay solid. In test 10 a missing wall let the player fall out of the room.
- Its skin can break: window glass (new), glazing bars, wall panels and trims.

7. Test
- One prompt for the testingpc agent: every object breaks, gears roll, papers fly, Reset brings everything back, and the frame rate while the biggest thing breaks.
- The user judges the looks.

At most 15 MB more app download for all phases. Report the size after each one.

---

# Plan (first run, 25 December 2026)

Waiting for your go. Nothing in the game has changed: this run added only this plan, its pictures and the scripts that draw them.

## The room in one sentence

The study of an inventor who builds mechanical toys, in late sun: the winged unicorn is the finished toy, and the books, papers, clock and desk show how it came about.

So one object is the star. Everything else stays quiet around it, and nothing comes in without a link to the inventor.

## Questions for you

| # | Question | What I recommend |
|---|---|---|
| 1 | Which 3D printer do you have, and which plastic do you print with? | If you don't know yet: I design for a 220 x 220 mm bed, a 0.4 mm nozzle and PLA. That fits most home printers. |
| 2 | May four small brass wheels under the belly carry the unicorn, while the legs step along? | Yes. It then rolls straight, can't fall over by itself, and the wheels are what turns the gears. The same design works in print. |
| 3 | Is bottle green the accent? It goes on about a third of the books, the rug, and the unicorn's mane and tail. | Yes. It is the one cool colour in an orange room. The other books are oxblood, tan, brown and a little cream. |
| 4 | May the giant upright log move from the middle to the left behind the start (x -2.6, y 0)? You can still chop it there. | Yes. It now hides the desk from the start, and the unicorn from the far left corner. Compare the two pictures below. If you say no, the plan still works. |
| 5 | May the books behind the fixed glazing bars wait for phase 5? These are the 12 rows at the far wall and the rows in the last bay on the right. | Yes. The bars belong to the shell, so you can hardly hit those books until the bookcases can break. |
| 6 | May I commit the print files? Git ignores every folder called Builds, so `Builds/<id>/` would stay on one machine only. | Yes, with one exception in .gitignore for these files. |

## Pictures

They are built from the game's own models, positions and colours, with the light set by hand to match. The real game is a little redder and has more contrast. In the game's pictures of 24 December the desk and candle table look chalk white, while their texture is wood, as here. I check why in phase 4.

**From the start, today and with the plan**

![Start today](pictures/wooden-room-objects/start_today.jpg)
![Start with the plan](pictures/wooden-room-objects/start_plan.jpg)

**The same, with the upright log moved (question 4)**

![Start with the upright log moved](pictures/wooden-room-objects/start_plan_log_moved.jpg)

**Three corners:** behind you on the right, far left, far right (2, 3 and 4 on the floor plan)

![Corner behind you on the right](pictures/wooden-room-objects/corner_behind_right.jpg)
![Far left corner](pictures/wooden-room-objects/corner_far_left.jpg)
![Far right corner](pictures/wooden-room-objects/corner_far_right.jpg)

**Low bookshelf under the first window, with the 20 cm unicorn**

![Low bookshelf](pictures/wooden-room-objects/bookshelf.jpg)

## Floor plan

![Floor plan with walking routes](pictures/wooden-room-objects/floor_plan.png)

- **Unicorn:** x 1.5, y 5.4, on the rug, heading back past the start's right side. Its open side faces the windows and the sun. It can walk about 3.5 m: 1.9 m forwards and 1.6 m backwards.
- **Your lane of 3.9 x 1.4 m is right.** I measured 4.1 m at 1.6 m wide straight ahead, and more at a slant.
- **Big Log:** to x -1.7, y 6.75, in front of the desk's left end. Every route stays at least 1.0 m wide by my strictest measurement (rule: 0.9 m).
- **Low bookshelf:** x -4.25 to -3.95, y 2.39 to 3.61.
- **Rug:** 1.75 x 2.60 m, x 0.75 to 2.50, y 4.15 to 6.75.
- The lying giant log is 1.0 m from the start. The rule says 1.5 m, but it is your log and it was there first, so I left it.

## Colours and materials

| Where | Material | Colour |
|---|---|---|
| Room (unchanged) | Oak and walnut, polished planks, stone | Warm orange to brown |
| **Accent** | Book cloth, wool rug, stained wood | Bottle green, #1C4D48 |
| Other books | Leather and cloth, thin gold lines | Oxblood #6B2420, tan #A9743C, brown #4A2C1A, a little cream #D8C49A |
| Unicorn body | Birch boards, walnut in between | Pale honey and dark brown |
| Gears, wheels, pins | Brass, with steel axles | Warm gold |

The green leans to blue on purpose. In this orange light a yellower green turns olive.

## The winged unicorn

![Whole](pictures/wooden-room-objects/unicorn_whole.jpg)
![Taken apart](pictures/wooden-room-objects/unicorn_apart.jpg)
![Two moments of the walk](pictures/wooden-room-objects/unicorn_walk.jpg)
![In the room](pictures/wooden-room-objects/unicorn_in_room.jpg)

- **Size:** 1.2 m to the tip of the horn, 1.2 m long, wings 1.2 m across when level. About 25 kg, calculated from the concept's wood and brass.
- **How it moves:** you push, the wheels roll, and the distance rolled gives every other angle by counting teeth. There is no motor. Wheel gear 20 teeth, two idlers 40 and 38, main gear 44. The main gear drives the front and rear leg gears (32 each) and the wing gear (20). Small gears of 16 run up the neck and to the tail for show.
- **One step cycle** is 0.58 m, and the wings beat 1.6 times in it. I suggest a top speed of 1.2 m/s, about 3 wing beats a second.
- **One missing gear stops what comes after it.** I tested this in the concept's gear maths: without the main gear the wheels and idlers still turn, and the legs, wings, neck and tail stand still.
- **How it comes apart:** horn and ears, feathers, wing arms, mane and tail, legs at their pins, gears and wheels off their axles, then the body boards. The gears roll away.
- **The concept is too fine for the game.** It has 115 parts and about 106,000 triangles. The limits are 80 pieces and 12,000 triangles. So an axle stays with its gear, a pin with its leg, and the teeth get simpler.
- **Print version:** the same design at 1/6, about 20 cm. At that size the gears need fewer, bigger teeth and thicker pins. Nobody has printed it yet.

## Found in the code on 25 December: checked

| Your note | Result |
|---|---|
| Only whole items roll or flutter; broken pieces never do | **Right for objects.** Not for chopped logs: their pieces already roll. Pieces have no roll or flutter setting in their data yet. |
| Adding an object means a rebuild and a light bake | **Right today, but the bake isn't needed.** Breakable objects take their light from probes, and the sun is live. Only the room's reflection picture goes stale, and that is a separate, quick step. The rebuild must learn to read the new objects file, or it drops the new objects. |
| export.py overwrites layout.json | **Right.** It also overwrites materials.json, both room models and the textures, and then moves items that overlap. |
| 22 book sets are solid blocks; 34 rows above 2.3 m were left out | **Right.** The blocks are also heavy: 4,500 triangles and 47 pieces each. One row now sits fully inside the right wall and one about half. Some upper rows run through each other. So I lay all 56 rows out again as single books. |
| Bookcases, cabinets and the 42 floor papers are part of the shell | **Right.** But in the scene the 42 papers are one separate mesh, so they can be switched off without an export or a bake. The same goes for the 3 swords and the 34 upper rows. |
| The desk's cup and papers fall but don't shatter or flutter | **Right.** Also, the scrolls have box shapes, so they can't roll, and Reset room doesn't bring the desk's things back. |

Two more things phase 1 has to solve:
- A moving machine that gets hit would jump back to its rest pose, because pieces start from the pose they were built in. They must start from the current pose.
- Today's push rule would move 25 kg at about 0.2 m/s. The unicorn needs its own "rolls on wheels" rule. Other objects keep theirs.

## Main risk in each phase

"App" is my estimate of the extra download, not a measurement. I report the real size after each phase.

| Phase | Main risk | What I do about it | App |
|---|---|---|---|
| 1. Base | Frame rate: many rolling and fluttering pieces at once | One pool of about 60 sheets, the oldest reused. Only pieces marked in the data roll or flutter | about 0 MB |
| 2. Unicorn | Triangles: 11 gears must share 12,000 with the rest | Simple teeth, a check in qa_model, one 1024 texture | 2 MB |
| 3. Low bookshelf | App size: small, if its books are the same as phase 4's | One set of book textures for the whole room | 1 MB |
| 4. Things already there | Frame rate: a full shelf that breaks (at most 250 moving bodies and 80 new ones per frame at High) | Only the books near the hit wake up. At most 1,500 triangles a row: 84,000 for 56 rows, instead of about 140,000 now | 5 MB |
| 5. Bookcases and cabinets | Light: the walls behind them need a new bake, and the bays lose their baked shadows | One bake at the end, with before and after pictures from the same four spots | 3 MB |
| 6. Shell skin | Light and safety: broken panels show walls that were never lit, and holes let you fall out | A solid, lit wall behind every panel. The outer walls keep their colliders | 2 MB |
| 7. Test | Time: one long test finds everything too late | A short test after each phase, and the full one here | 0 MB |

- **App size:** about 13 of the 15 MB. That is tight, so phase 6 shrinks first if we get close.
- **Light bake:** none for phases 1 to 4, one for phase 5, perhaps one for phase 6.
- **Triangles:** about 443,000 of 600,000 are in use now by my count, before hands and weapons.
- **Swords:** they stay game objects. No print or workshop files for them.

## 3D Builds

The "3D Builds" artifact template is available. I only looked it up and made nothing with it. It fits the unicorn's print files (phase 2) and the low bookshelf's cut list and steps (phase 3). Its own notes say it isn't meant for floor plans or game models, so those stay in the project's Blender pipeline.

## Phase 1: done in the sandbox, not yet played in Unity

![The Gear Model, whole and in pieces](pictures/wooden-room-objects/gear_model.jpg)
![The Gear Model on the counter](pictures/wooden-room-objects/gear_model_in_room.jpg)

Your go came on 25 December, with the recommended answer to all six questions.

| Done when | How it was checked |
|---|---|
| A loose gear rolls away | Offline test AZ02, and AZ19 on the real Gear Model: its six gears come off and roll |
| A sheet glides down | AZ03: from 1.5 m, brass takes 0.56 s and paper 0.98 s. AZ19: the model's drawing glides |
| A new object stands in the room without a light bake | AZ16 runs the menu command twice on a stand-in room. The real room needs it run once in Unity |

- **The new object** is the Gear Model: a small desk model with six brass gears, a crank and a drawing. It shows the gear mechanism before the unicorn needs it. I chose it, so say so if you don't want it in the room: delete its entry in `WoodenRoom.objects.json` and run the menu command again.
- **Its size:** 0.36 x 0.29 x 0.14 m, 3.1 kg, 26 pieces, 4,028 triangles, about 0.2 MB. It stands on the right counter, between the radio and the small television.
- **The paper pool** is ready (60 sheets at High), but nothing throws from it until the desk does in phase 4.
- **Not moved:** the two logs. They move in phase 2, with the unicorn.
- **The test in Unity** is `2026-12-25-wooden-room-objects-phase1-test.md`.

Known limits, for later phases:
- The unicorn's wheels also need little friction forwards and grip sideways. The rule "walking into it moves it at 1.2 m/s" exists, the friction does not yet.
- A hit on a wing or leg that has swung far is felt where that part stood at rest. The pieces do start from where they are.
- A piece that a blade cuts no longer rolls or glides.

Found on the way, and left alone because the repair changes how throwing plays:
- **A stone or ball feels no air on its first throw**, only when it is used again. Pooled things drop off the physics list when they are put away. The new gears and sheets have the repair (`comesAndGoes` in `RealBody.cs`). For everything else it is one line, and test R07 then needs a new number.

## Next

Phase 2, the winged unicorn, after your go.
