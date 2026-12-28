# Rage Room tickets

Updated with every piece of work. Last update: 2026-12-23.

Status: **Done** = built and tested in the sandbox · **Open** = still being worked on · **To do** = not started.
PC: **Yes** = on your PC · **No** = not yet · **?** = sent or started there, never confirmed.
"Checked in Unity" matters: sandbox tests cannot judge looks, lighting, frame rate or feel.

| # | Ticket | Type | Status | PC | Commit | What is left | Human est. (h) |
|---|---|---|---|---|---|---|---|
| RR-01 | Neon room, garage, breakable car, weapons, menus | Feature | Done | Yes | acd13cb | Feel check by you | 590 |
| RR-02 | Menu and old lighting test fixes | Fix | Done | Yes | acd13cb | - | 6 |
| RR-03 | Wooden Room: look (golden pine, plank floor, sun) | Feature | Done | ? | 563b517, ca066dc | Confirm in Unity | 16 |
| RR-04 | Wooden Room: walk around with weapons | Feature | Done | ? | bcb5763 | Confirm in Unity | 8 |
| RR-05 | Heavy hits add up, hits leave marks, car glass breaks | Fix | Done | ? | 8cfb60a | Rebuild (Tools > Rage Room > 2), confirm car glass | 16 |
| RR-06 | Car tyres go flat, body sinks and leans | Feature | Done | No | d54bf08 | Check in Unity | 12 |
| RR-07 | Rage Room floor: 15 textures in random patches | Feature | Done | No | a42aa29 | Approved by you; check lighting in Unity | 6 |
| RR-08 | Phone performance: first-smash stutter, wasted graphics work | Fix | Done | No | f829762 | Measure on a phone | 16 |
| RR-09 | iPhone Pro runs on "Ultra": heat and 60 fps risk | Risk | To do | No | - | Move to "High" after a phone test | 3 |
| RR-10 | Wooden Room objects that break | Feature | Done | No | d7260e6 | All 23 build and break in sandbox tests; full test run going; not seen in Unity | 60 |
| RR-11 | Vase showed only its ring; desk olive instead of golden | Fix | Done | No | d7260e6 | - | 5 |
| RR-12 | Desk, bench, shield break from a light tap | Fix | Done | No | - | Passes in sandbox | 3 |
| RR-13 | Plant never breaks; spikes on plant and flying vase | Fix | Done | No | - | Passes in sandbox | 5 |
| RR-14 | Painting loses its picture; clock and camera split in 2 | Fix | Done | No | - | Also fixed black textures on 10 rebuilt objects | 8 |
| RR-15 | Sandbox checks before Unity (compile, floating, breaking) | Test | Done | No | 8bd6207, 88d7a85 | Grows with each fix | 16 |
| RR-16 | Slicing speed test about 0.1 ms over its limit | Test | To do | - | - | Varies with machine load | 4 |
| RR-17 | Physics calibration report out of date | Test | Done | - | - | Report rerun | 1 |
| RR-18 | Wooden Room extras: rug, mixed-colour books, glazed bookcases, candle table | Feature | To do | No | - | - | 20 |
| RR-19 | Clean up PC folder | Chore | Done | Yes | - | Blender copy stays until the project ends | 2 |
| RR-20 | Remove the temporary Unity helper and broad permission rules on PC | Chore | To do | - | - | At the end of the project | 1 |
| RR-21 | Full-effects game HUD from the approved mock-up | Feature | Open | No | - | Main HUD showing in both rooms in Unity; home menu picks the Wooden Room; card describes every button; money pop-ups confirmed by owner and now name the item; weapon chip, stick, button art, item names, Overdrive grade left | 50 |
| RR-22 | Hit feedback: vibration tiers, 3D sound, settings | Feature | Open | No | - | Strength, one signal per hit and vibration rules done; iPhone, Android, sound, shake, headphones left | 40 |
| RR-23 | Play-test fixes: Wooden Room prices, menu mouse, Credits, Skip box | Bug | Done | Yes | 574ef64 | Owner's local session retested: 10 of 10 pass. Desk papers hang in the air still | 6 |
| RR-24 | Choppable logs and sharper axe in the Wooden Room | Feature | Open | No | - | Built and tested in the sandbox on branch wood-log. Left: build the Wooden Room in Unity, check the look, sounds, vibration and frame rate on the phone | 40 |


Human estimate: rough hours for one developer with 15 years in IT doing the same work by hand, assuming they know Unity and Blender. A judgement, not a measurement. RR-01 covers everything before 22 Dec. Total: about 888 h. Update this sheet at the end of each work run.
