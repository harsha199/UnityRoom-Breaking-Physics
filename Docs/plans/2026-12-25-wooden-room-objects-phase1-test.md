# Wooden Room objects, phase 1: the test in Unity

Follow-up to `2026-12-25-wooden-room-objects.md`. Phase 1 is done when this passes on the PC.

## Before the test (coding session, on the PC, with nobody else using the room)

1. Pull. Let Unity import, and check that the Console has no errors.
2. Run *Rage Room > Give Wooden Room Its Objects* once. The Console should say "1 new objects stand in the room". It must not start a light bake.
3. Commit the new `.meta` files, the changed `WoodenRoom.unity`, and what Unity made for the Gear Model (its prefabs, `Part_Brass.mat`, `Part_Steel.mat`).

## Prompt for the testingpc agent (paste everything in the box)

```
Test of the new objects in the Wooden Room of Rage Room, in Unity, with real clicks.

Don't change or commit files, and don't save scenes. Take a screenshot at every step marked [picture].

Setup
A. Open Assets/_Project/Scenes/MainMenu.unity. Clear the Console. Press Play. Settings: graphics level High.
B. Free Smash > The Wooden Room. Press F1 for the readout.

The Gear Model (on the counter at the right-hand wall, between the radio and the small television)
1. Before you touch anything: does it stand still for 10 seconds, flat on the counter, touching neither the radio nor the
   television? Do the gears look like brass and the crank like steel, not black and not pink? [picture]
2. Tap it lightly, or knock the counter near it. If the gears turn: do neighbours turn in opposite directions, do teeth stay
   between teeth, does the crank turn with the first gear, and does it all slow down and stop by itself? [picture]
3. Hit it once with the Baseball Bat. If only some parts come off: do the gears before the missing one still turn on the next
   tap, and do those after it stand still?
4. Hit it until nothing is left on the counter. Does at least one gear roll away on its edge? Do the gears ring like metal when
   they land? Does the paper drawing sway down slower than the rest? Does any gear or the drawing vanish at once? [picture]
5. Pause > Reset room. Is it whole again, in the same place, with all six gears, the crank and the drawing? [picture]
6. Do steps 4 and 5 twice more, once with the Sledgehammer and once with a thrown Ball.
7. Hit it with the Katana. Does anything look wrong: a hole in a piece, or a gear that hangs in the air?

The rest of the room: nothing else may have changed
8. Break five other things (books, a chair, a television, the chandelier, a vase). Do they break, fall and sound as usual?
9. Push the armchair and the desk chair by walking into them. As heavy as before?
10. Compare the light and shadows on the floor and walls with the last pictures of this room. Any difference?
11. Lowest and usual frames per second in the readout: standing still, and while the Gear Model breaks. Repeat the second
    one with the graphics level Low.

Results
12. A table: step, passed or failed, what you saw. Then every red error and new yellow warning from the Console, word for word,
    with the step it came at. Then the pictures. Say which steps you could not do, and why.
```
