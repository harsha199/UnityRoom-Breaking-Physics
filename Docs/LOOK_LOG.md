# Look log (what was changed to make the rooms look better, and why)

- 2026-12-27, batch 1 (unverified in Unity): desk, bench, ladder and TV looked white because their FBX materials link no
  colour picture. The game now gives such a slot the picture beside the model (ItemBuilder.LinkPictures). Ladder and
  bench pictures capped at 512 px. Later: the same veneers lie in several model folders; one shared copy would save memory.
- 2026-12-27, batch 1 in Unity (PC): FAIL at first, the menu only touched the four objects of the objects file, so the
  desk, bench, ladder and TV stayed white. "Give Wooden Room Its Objects" now also links pictures on every built prefab
  of the room. Retest on PC (5ae3f81): PASS, nothing white. Left: the desk top, ladder and bench are a flat strong
  orange (their "gold" pictures on top of the warm light); goes into the colour batch.
- 2026-12-27, batch 2 (orange cast, unverified): sun, window, fill and ambient colours and the veneer and floor tints made
  less warm; "gold" furniture pictures get a cooler tint; the lamp and the grading are unchanged. Menu: "Recolour Wooden
  Room and Bake" (one bake, which also refreshes the old reflections).
- 2026-12-27, batch 2 on PC: look PASS (much less orange, woods and brass tell apart), committed 84ff3cb. Left: stair-step sun streak, flat desk top.
- 2026-12-27, owner's choice: a book row gives way at the fifth solid blow, still $45.
- 2026-12-27, batch 3 (wood grain, unverified): four of the five wall woods had sideways grain. The room now uses turned
  copies (*_up_*; the furniture still uses the old bump textures) and one tile is 1 m, was 1.43 m. No bake.
- 2026-12-27, batch 3 retry: in Unity the turned pictures fixed beams and broke upright strips. The room model's import now turns the mapping piece by piece (WoodGrain): walls upright, boards along their length. Unverified.
- 2026-12-27, release 0.1.3 on the iPhone: the owner played it, "It went good". No frame rate or heat numbers.
- 2026-12-27, Neon batch 1 (walls and ceiling, unverified): the wall picture averages 25/255, darker than real black
  paint, so its colour is now 2 (about 4.6 times the light back). No bake: the room's bounce light is as before.
- 2026-12-27, Neon batch 1 passed on the PC (near-black pixels: ceiling view 66% to 18%, north 19% to 3%). Left: the panel behind the target sign is still almost black; white scratches are bright near the cyan and blue tubes. Not on the phone.
