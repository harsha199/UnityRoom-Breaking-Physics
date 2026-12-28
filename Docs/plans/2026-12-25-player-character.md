# Player character

Status: **phase 1 (look) is built and previewed in Blender. The pictures in the real rooms still have to be taken in Unity, then the owner decides. Phases 2 and 3 have not been started.** Branch `claude/player-character`. The rooms, the breakables and the hands in the game today are not changed by phase 1.

## Plan in short

**Base mesh.** MakeHuman's base body and its shape targets, read from the MPFB 2 repository at a fixed commit. Licence CC0 1.0: commercial use and changes are allowed, no credit needed (we credit it anyway, in `credits.json`). It is modelled by hand, not a scan of a person. The face is our own mix of its shapes, slightly uneven left and right. Everything else is made by our scripts: skin, eyes, hair, shirt, trousers, shoes.

**Who.** The brief does not say man or woman. I build a woman, 1.75 m, athletic. It is one number in `Tools/ContentGen/character/recipe.py`; the clothes and hair are made again from it.

**Budget (proposal).** Room budget 600,000 triangles.

| | Triangles, third person | Triangles, two first-person arms | Hair cards | Textures |
|---|---|---|---|---|
| High, Ultra (LOD 0) | 40,000 | 12,000 | all | 2K at most |
| Medium (LOD 1) | about 20,000 | 12,000 | about 60% | half size |
| Low (LOD 2) | about 10,000 | about 6,000 | about 35%, wider | half size |

What was built (`Assets/Models/Character/player.json`; tests BB01 and BB02 keep it inside the limits):

| Triangles | Head | Eyes | Hair and lashes | Hands | Shirt | Trousers | Shoes | All |
|---|---|---|---|---|---|---|---|---|
| High | 7,061 | 1,176 | 13,904 | 3,566 | 7,240 | 3,573 | 3,360 | **39,880** |
| Medium | 3,867 | 560 | 5,314 | 1,978 | 3,830 | 1,987 | 2,368 | **19,904** |
| Low | 2,071 | 240 | 2,302 | 1,100 | 1,920 | 1,085 | 1,224 | **9,942** |

Both first-person arms: 11,294 at High and Medium, 5,906 at Low. 568, 330 and 181 hair cards. 16 textures, 22.8 MB on an iPhone (calculated from size and format, not measured).

- Only one of the two is drawn at a time, so the character's share is **40,000, about 7% of the room**. Its shadow draws it once more.
- Seven materials: head skin, hands skin, eyes, hair, shirt, trousers, shoes. The arms use three of them.
- Texture memory limit: 30 MB of the 250 MB (ASTC 6x6 on iPhone).
- The player is always near the camera, so the level follows the graphics setting, not the distance.

**Hands and grips.** The new hand is bent onto the bones in `hand_spec.json`: same names, same rest positions, same limits, same finger thickness on the palm side. So `grips.json`, `GripPose`, `HandRig` and `HeldHands` work unchanged. Every bone matches the file. On the bat, in `grips.json`'s own pose, the closest finger skin is within 1 mm of the surface and nothing sinks in by more than 1 mm; the palm stays about 5 mm off it. Phase 1 does not put the new hand in the game; `HandsBuilder.ModelPath` is one line to change after approval.

**Hair.** Layered cards with our own strand texture, over a dark cap on the scalp. Own URP shader: two highlights that slide along the strands, cut-out edges smoothed by the anti-aliasing (alpha to coverage), no transparent sorting. Bones for phase 2 are planned as chains, not strands.

**Shirt and trousers.** The folds come from a real cloth simulation in Blender, then go into a light mesh plus a normal map. The weave is a small repeating texture.

**Pictures.** Blender previews now. `Editor/CharacterScreens.cs` then opens each room in Unity, puts the character in it without saving, takes all the views and leaves the scene file untouched (it checks the file before and after).

## Bottlenecks to watch

1. **Hair overdraw on iPhone (the largest risk).** In third person the hair covers up to a fifth of the screen, 4 to 6 cards deep, and cut-out pixels cannot be skipped early by Apple's GPU. Already done against it: the solid cap hides what lies under it, outer cards are drawn first, Low has a third of the cards. It must be measured on the phone in phase 2; if it costs more than 2 ms, cards are cut first.
2. **Skinning and shadows.** The body is one more skinned mesh drawn twice (picture and shadow). A second character, or mirrors, would double it.
3. **Texture memory** grows with every outfit or hairstyle: about 8 MB each. Load one at a time.
4. **Triangles in the room.** The character takes 40,000 that new objects can no longer use.

## Phase 1 is done when
- The model, textures, shaders and previews are on the branch, and the checks pass.
- The pictures in both rooms are taken in Unity and the owner approves them.

## The owner's brief

> Use the 3d-object-builder agent (xhigh). This is a separate job from the
> Wooden Room objects. Work on its own branch and don't touch the rooms or breakables.
>
> GOAL
> A realistic, original human player character for Rage Room, seen in first person
> (hands, arms, body) and in third person from behind. The player can switch views.
> Third person should feel like PUBG: over the shoulder, full body, detailed from
> behind. First person should be as crisp and quick as Valorant or CS:GO. Copy the
> feel only: no models, faces, outfits, logos or animations from those games.
>
> READ FIRST
> CLAUDE.md, Hands/HandRig.cs, Hands/HeldHands.cs, GripPose, hand_spec.json,
> Editor/HandsBuilder.cs, Player/PlayerController.cs, Weapons/SwingController.cs,
> Core/CameraQuality.cs and Soft/Cloth*. Reuse them. The present weapon grips must
> keep working.
>
> PHASE 1: LOOK (stop at the end for my approval)
> 1. Body: adult, natural proportions, about 1.75 m, correct shoulders, back, neck,
>    elbows and knees. No mannequin look.
> 2. Hands: five proper fingers, knuckles, nails, creases, tendons and faint veins.
>    Skin with pores, colour variation and soft light through thin parts. They must
>    hold up when they fill a third of the screen.
> 3. Head: natural face, eyes with wet highlights, eyebrows, eyelashes, ears.
> 4. Hair: long, silky, past the shoulder blades. Layered hair cards with fine
>    strands, soft edges, an uneven hairline and a moving silk highlight. No scalp
>    showing, no solid helmet shape, no flickering edges.
> 5. Clothes: plain grey shirt with fabric weave, seams, collar, hem and real folds,
>    dark trousers, simple shoes. No logos.
> 6. The BACK matters most, since that is what the player sees: hair, shirt folds
>    across the shoulder blades, waist, trouser seams, heels.
> 7. Base mesh: make it, or use a source whose licence allows commercial use and
>    changes. Record source and licence in credits.json. No scans of real people.
>
> Render in the real Wooden Room and Neon Room lighting, in Unity, not only Blender:
> front, back, both sides, back three-quarter, face close-up, both hands open and
> gripping the bat, hair close-up from behind, first-person view, third-person view.
> Save to Docs/Screens/character/ and list triangles, materials and texture memory.
> Say plainly what still looks fake. THEN STOP AND WAIT FOR MY APPROVAL.
>
> PHASE 2: MOVEMENT (only after I approve)
> 8. Humanoid rig with twist bones in forearms and upper arms. No collapsed elbows,
>    wrists or shoulders.
> 9. Animation: idle breathing, walk and run in 8 directions, start, stop, turn in
>    place, sideways swing, overhead swing, throw. Feet must not slide. The upper
>    body follows the aim. Swings match SwingController's timing and hit point.
> 10. Hair moves with the player: lags on turns, swings on stops, bounces when
>     running, lifts in fast swings, then settles. It collides with head, neck,
>     shoulders and back and never passes through them. Use bone chains with spring
>     physics, not strand simulation. The shirt hem and sleeves move slightly.
>
> PHASE 3: SWITCHING VIEWS
> 11. A key on PC and an on-screen button on iPhone, plus a setting that is
>     remembered. Blend in about 0.25 s without a jump.
> 12. Third person: over the right shoulder, body off-centre, clear crosshair. The
>     camera pulls in at walls and never shows the inside of the body or the room.
> 13. The crosshair hits the same target in both views. Reach, damage and swing
>     force stay the same.
> 14. First person: head and hair hidden from the camera but still in the shadow.
>     Looking down shows the body.
>
> LIMITS
> - 60 fps on iPhone. The room budget is 600,000 triangles. Propose the character's
>   share, with levels of detail; start from about 40,000 triangles in third person,
>   12,000 for the two first-person arms, and 2K textures at most.
> - Low graphics level: fewer hair cards and bones, but still long, moving hair.
> - URP only. No paid assets without asking me.
>
> DONE WHEN
> - I approved the Phase 1 pictures.
> - Existing tests pass, with new ones for view switching, equal hit point in both
>   views, camera at walls, and hair staying outside the body.
> - F1 frame rate, before and after, is reported for both views on High and Low.
> - A test prompt for my testing agent is in Docs/plans/.
>
> Start with a short plan and Phase 1 only.
