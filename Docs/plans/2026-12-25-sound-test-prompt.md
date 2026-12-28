# Sound phase 6: the test prompt and the listening list

Follow-up to `2026-12-24-sound-plan.md`. Phase 6 is done when the sound check passes on a full run in both rooms, and the owner has gone through the listening list on the iPhone.

## Before the test (coding session, on the PC)

Pull, let Unity import, check that the Console has no errors, and commit the new `.meta` files. No Setup and no room needs a rebuild: nothing but scripts changed.

## Prompt for the testingpc agent (paste everything in the box)

```
Sound test of Rage Room in Unity, with real clicks. You can't hear, so the game writes down every sound itself and checks
the list when Play stops. Your job is to play enough of everything and copy the results.

Don't change or commit files, and don't save scenes. The logs the game writes itself (Logs/Sound, not in Git) and your
report are the only new files.

Setup
A. Open Assets/_Project/Scenes/MainMenu.unity. In the Game view the "Mute Audio" button must be OFF, otherwise nothing can
   be measured. Clear the Console.
B. Press Play. In Settings > Sound use "Restore defaults", then close Settings.
C. If the game runs below 30 frames a second, close other programs first: slow swings are left out of the check.

Part 1: The Neon Room, one Play session with part 2 (don't stop Play in between)
1. Free Smash > The Neon Room. Stand still for 10 seconds, at least 4 m from any lit screen, all menus closed.
   (This measures the background alone.)
2. With each of the 14 swung weapons (Tab opens the weapon menu): one swing at empty air, one short tap and two fully
   wound-up swings at different things. Include something of glass, wood, metal and stone, and one thing too heavy to break
   (the blow stops the weapon). Weapons: Baseball Bat, Iron Rod, Sledgehammer, Frying Pan, Crowbar, Medieval Mace,
   War Hammer, Cross-Pein Hammer, Pipe Wrench, Katana, Chef's Knife, Axe, Saber, Machete.
3. Throw Stones, Balls and the Bowling Ball at a wall and at something that breaks, three times each. Spray the Fire
   Extinguisher until it is empty.
4. Smash ten or more things from shelves and tables quickly, one after another, without a pause (at least 15 seconds). Then
   stand still for 15 seconds, so that everything has landed and the background opens up again.
5. While things are falling, switch the Unity menu Rage Room > Sound > Headphones In Play Mode on, hit five more things,
   and switch it off again.
6. Settings > Sound > Calm sound: change Rain to Piano, wait 10 seconds with the menu closed, change it back to Rain, wait
   10 seconds.

Part 2: The Wooden Room, same Play session
7. Pause > Home > Free Smash > The Wooden Room. Repeat steps 1, 2 (six weapons are enough: Baseball Bat, Sledgehammer,
   Frying Pan, Katana, Axe, Pipe Wrench), 3 (one throw of each), 4 and 5. If there is a log of wood, hit it with the Axe
   and with the Baseball Bat.

Results
8. Stop Play. The Console now has one message starting with "[Sound check]". It names a file sound-....csv in Logs/Sound; the
   report is next to it as .txt. If the message is missing, use the menu Rage Room > Sound > Check Sound Log.
9. Note every line that says FAIL or NOT TRIED. For NOT TRIED, play what is missing in a new session and check again.
10. Do the whole run a second time only if something failed, to see whether it fails again.
11. Copy any red errors from the Console, with the step they came at.
12. Run the PlayMode and EditMode tests in Test Runner. Known: the hanging-chandelier walk test fails now and then; run it
    again alone before you report it.

Report: TestReports/reportN.md with the next free number N. In it:
- the full text of each .txt report, unchanged, and the names of the .csv files;
- a list of steps 1 to 12: done, or what happened instead;
- frames per second while smashing (readout at the top left, F1);
- errors, and the test results.
End the file with the line TESTING DONE
```

### Reading the result

| Line | What it proves | Not tried means |
|---|---|---|
| 1a, 1b | The whoosh peaks within 30 ms of the tip's top speed, and a blow that stops the weapon cuts it | no swings, or all below 30 fps |
| 3a, 3b | Every hit sounds in its own frame, with vibration and shake | no solid hits |
| 3c, 3d | The 3 biggest pieces of every break are heard landing; never more than 26 effect voices | nothing broke high up |
| 4a, 4b, 4c | Every world sound has a place; headphone placing; nothing lost at a change of output | step 5 left out |
| 5a to 5d | Calm sound: softer with hard play, slow, one at a time, 12 dB under the hits | steps 1, 4 or 6 left out, or Unity is muted |

What it can't prove: whether it sounds good, real vibration, the iPhone's own delay, and real 5.1. On a PC "vibration" means that the game asked for it in that frame.

## The owner's listening list (iPhone)

It needs a development build, and that needs your yes first. Afterwards:

1. **Weapons, eyes closed.** Someone else picks 10 weapons, one after another; you name them. Good: 8 of 10.
2. **Swing and hit.** Slow and full swings: the whoosh is loudest when the weapon is fastest, and stops when it hits something heavy.
3. **Breaks.** Glass, wood, metal, stone, a television. You hear the hit, the break, then the big pieces landing, in both rooms, on boards and on stone.
4. **Touch and ear.** Sound, vibration and shake feel like one thing. Use the phone's speaker or a cable: Bluetooth adds its own delay.
5. **Headphones.** Turn AirPods' "Spatialize Stereo" off. Break something behind you, then turn round: front and back differ.
6. **Unplug and plug in** headphones while things are falling. Nothing goes silent.
7. **Calm sound.** Each choice for two rounds, no click where it starts again. Then smash hard for 20 seconds: it gets deeper and softer. Stop: it opens up again.
8. **Phone speaker.** Deep rumble and Soft hum are still audible.
9. **The phone's own check.** Go to the iPhone's home screen and back into the game. The readout at the top left now has a line "sound check: ... passed, ... failed". Send a screenshot of it.
