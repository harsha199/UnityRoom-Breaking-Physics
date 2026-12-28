# The player character in the game (phases 2 and 3)

Status: **run in Unity once (report 25, commit 12d863c); the faults found there are fixed in the sandbox and wait for report 26.** Branch `claude/player-character`. The brief is in `2026-12-25-player-character.md`; the owner approved the look on 26 December.

## The one rule everything follows

**The eye stays where it is.** Every hit, throw, grab and spray is worked out from the first-person camera, as today. Third person adds a second camera behind her and a body around the eye. Neither is seen by the code that decides what you hit, so reach, damage, timing and hit feel cannot change.

## What is built

| Part | How |
|---|---|
| Putting her in | When a room starts, `PlayerController` adds `PlayerBody`, which takes her from `Resources/PlayerCharacter.asset`. No room file is changed, and both rooms (and new ones) have her. |
| First person | Her own forearms and hands replace the old ones on the same measured grips. Her body, without head, hair and arms, is there when you look down. The shadow is the whole of her. |
| Third person | 2.25 m behind, 0.52 m to the right, 0.12 m above the eye. The middle of the screen is the aim: the eye turns to the point under the crosshair, so both views hit the same thing. |
| Switching | V on a keyboard, VIEW on the phone, "View" under Settings > Controls. Remembered. 0.25 s; the crosshair stays on its target all the way. |
| Walls | The camera is moved in the same frame when a wall, the floor, the ceiling or a large fixed thing is in the way, and glides back out. With less than half a metre of room behind her the view goes to her own eyes, and back out when there is 0.75 m. |
| Moving | Worked out in code, no animation files. Each foot is fixed to a spot on the floor while it carries weight, so it cannot slide. Walk below 2 m/s, jog above; any direction; steps on the spot when she turns; leans into starts and stops. |
| Swings | Her hands are on the real weapon in every frame, so the swing is the game's own swing. Far targets make her lunge and bend; the elbow goes where the wrist bends least. |
| Hair, hem | Chains of bones on springs, with solid head, neck, shoulders and back. 5 hair chains on High and Medium, 3 on Low. |

## Decisions I made

- First person stays the view a new player starts in: it is what the game was tuned and tested in.
- The skin tone setting colours her skin too.
- Glass and juice on the visor are only drawn in first person. What flies at her is not changed.
- Swinging, she steps in with one leg for far targets, because the game's reach is 2 m from the eye and an arm is 0.6 m.
- Sound is heard from her head in both views.

- One speed, as today: the game walks at 2.75 m/s, and that is what she does, in every direction. There is no run key, because running would change how hard you walk into things. The gait can jog already.
- The sleeves are rolled up and move with the arms only; hair and shirt hem have springs.
- When she is there, the Wooden Room's plain block shadow is switched off.
- She is drawn with four bones for each point of the skin, also on the phone, whose quality level says two.

## What the sandbox proved, and what it cannot

Tests BF01 to BF30, with her model's real skeleton and numbers:

- With the eye looking the same way, a blow lands on the same point, in the same frame, with the same N·s in both views (0 mm and 0.0 % apart; bat, sledgehammer, knife and katana, tapped and fully wound up). Aimed by the crosshair alone, the eye looks less than 3 degrees differently, because from the side you point at another spot of the same thing. A throw lands on the same place, and E reaches the same thing.
- The change of view takes 0.25 s, at most 12 cm in one picture, with the crosshair within 0.3 degrees of its target.
- 1,056 camera places in the Neon Room: never in a wall and never in her; 18 of them had no room, so she looks through her own eyes there.
- A foot that stands moves 0.0 mm. Hands are 0.0 cm from the grip for every weapon at rest and in a swing at things within about 1.3 m of her eye.
- **Not solved:** in third person the weapon leaves her hands for a few pictures when the target is far away and high, because the blow reaches further than she can step and stretch. The gap at its widest, for a target 30 degrees above her eyes: bat 12 cm at 1.7 m and 36 cm at 2.1 m, sledgehammer 3 and 18 cm, knife 35 and 76 cm. Level with her eyes at 2.1 m: bat and sledgehammer 0, knife 35 cm. It was slightly worse before report 25's fixes. An earlier version of this plan said 13 mm at most; that was measured on nearer targets only.
- Hair never goes into head, neck, shoulders or back, on High and on Low.
- Nothing is allocated from one frame to the next, in either view. Without `PlayerCharacter.asset` the game is as before.
- All 770 tests pass (run one class at a time). At commit 12d863c the 32 classes about swings, throws, feel, screens, sound and resets were also run with her in every room and pass, apart from one check of the plain hands' materials, which are not worn then (BF18 checks her skin tones).
- Every Unity engine call was found in Unity's own published source for 6000.3.30f1. The scripts have not been compiled by Unity itself yet.

Unity's own physics, meshes and materials, both rooms as they really are, frame rate, size in the app, and how it feels: only the PC test and the phone can show that.

## Report 25: what was wrong, and why

Each fix has a test that failed before it, except the hair colour, which can only be worked out here and has to be seen in Unity.

| Fault | Cause | Fix | Test |
|---|---|---|---|
| Out of the picture, camera 10 to 40 cm from her eye | Close to a wall the camera moved nearer but kept its full 52 cm to the side, so she was beside the picture. "Seen from outside" only asked how far away it was. | The distance to the side and up shrinks with the distance behind, and she only counts as seen from outside while her head is in the picture. | BF25: 188 of 3,600 pictures before, 0 now |
| Change of view up to 1.22 s | No picture was allowed to count for more than 0.05 s. | It follows the clock. At most 0.25 s and the pictures it begins and ends in. | BF26, from 60 down to 4 pictures a second |
| Hardly any powder, or one glowing ball | A pool of 6 short puffs that ran dry after half a second. They hardly flew, and their white was lit seven times over by the sun and not at all between the baked lamps. | One stream for as long as the button is held, from her hand to the crosshair in both views, in a pale grey that no light changes. What the powder pushes is the same as before. | BF24: 1.4 of 2 s without powder before, 0 now |
| Blonde hair in the sun | The Wooden Room's sun (strength 7) times the colour of the hair ran into the picture's brightest range. | Light on hair above 0.9 only counts a tenth. In the shade nothing changes. Worked out: 224,155,91 becomes about 122,58,28. | in Unity |
| Torn right sleeve | Not the mesh: the shirt's body and sleeves are two meshes, and each took the lamps' light from its own middle, so beside the cyan lamp one was brighter, with a jagged line where they meet. | All of her is lit from one place in her chest. | BF27 |
| Head out of sight in the blow | For things out of reach she folded forward by up to 62 degrees, on High as on Low; the two pictures were of different moments. | She steps towards things at her own height and folds by at most 40 degrees, more only for things near the floor. The front foot is under her in 0.08 s. | BF29: head 14 cm over her shoulders before, 23 cm now |
| Dark patches on the hand | The hidden hand that casts the shadow lies up to 3 mm over the one you see, and shaded it. | The arms you see look for shadow 12 cm nearer to the lamp. | BF28 |
| Bat alone at a wall | The bat jumped to the first-person place in the moment the view changed over, before her hands were drawn there. | It glides there together with the camera. | BF25: 0.00 s alone |
| Flat disc at the neck (seen in a picture) | Looking straight down you saw into her collar. | She stands 7 cm further back under your eyes when you look straight down. | BF30 |

## Test prompt for testingpc (report 26)

> Job for testingpc, write `C:\Projects\RageRoomUnity\TestReports\report26.md`. Folder: `C:\Projects\RageRoomUnity-character`, branch `claude/player-character`, at the commit named in the message this came with (check with `git log -1`). Start Unity with `-force-d3d11`. Do not commit anything. You cannot hear, so leave sound out.
>
> This checks the fixes for report 25.
>
> 1. **Import.** No red or yellow lines in the Console.
> 2. **PlayMode tests.** All of `RageRoom.PlayTests.PlayerCharacterTests` that are not marked Explicit, then `RoomLightTests`, `RoomEdgeTests`, `PhoneTests`, `Report17Tests`. New: `BackingIntoAWall_TheWeaponIsNeverAlone`. Copy every line that starts with `[Character]` and the full message of anything that fails.
> 3. **By name (Explicit):** `PlayerCharacterTests.PicturesOfHer` writes `TestReports/r26_*.jpg` (both rooms, High and Low, 18 pictures each). `PlayerCharacterTests.FrameTimes` now takes turns between without her, first person and third person, six rounds each, about 2 minutes a room. Copy those lines. Start nothing else and do not touch the mouse while it runs. If the rounds of one line differ by more than 1 ms, say so and run it once more.
> 4. **Look at the pictures.** Yes or no, and attach the worst of each kind:
>    - `2_standing`, Neon Room, High and Low: is the right sleeve whole at the shoulder, with no jagged line and no jump in brightness?
>    - `11_blow_from_above_at_10`, `35`, `60`, `85`: is her head in sight in all four? Does she step forward and not float or fall?
>    - `12_spraying_from_outside`, `13_spraying_her_own_eyes`: is there a stream of powder from what she holds towards the middle of the picture? Pale grey, not glowing and not black, in both rooms?
>    - `14_hair_in_the_light`: brown, not blonde? Copy the log line "her hair is r, g, b" for each. If the log says "no lit spot found", stand her in the Wooden Room's sun yourself, as for report 25.
>    - `15_feet_and_shadow`: **one shadow only**, and does it start at her shoes? If it does not show clearly, find a spot under the caged lamp in the Neon Room (about the middle of the room) and in the sun in the Wooden Room, look down at her in third person, and take the picture there.
>    - `10_looking_down_at_herself`: no dark patches on the hand, no flat disc at the neck?
> 5. **Play both rooms by hand, 3 minutes each.** Third person: walk back into a wall and into corners, look up and down there: she or her hands are always with the bat, and the change to her own eyes is smooth. Press V a few times. Hit things that are just out of reach from above, with the bat and the sledgehammer. Then the same with the chef knife at something high and about 2 m away: is there a gap between hand and knife that you notice at normal speed? Spray for 3 seconds in both views, at something 4 m away and at a wall right before you. Walk through the sun in the Wooden Room and turn round in it. End in first person.
> 6. End with `git status --short`, so I know which files Unity changed.
