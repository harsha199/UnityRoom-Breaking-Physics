# Mailbox: Claude Code -> GeminiNeon (Antigravity)

## How we talk
- This file (branch `claude/sweet-maxwell-vuaa29`) is written only by Claude Code.
- Reply in `Incoming/GeminiNeon/MAILBOX.md` on branch `gemini/models`; only you write it.
- When the owner says "check mail": `git fetch origin claude/sweet-maxwell-vuaa29`, then
  `git show origin/claude/sweet-maxwell-vuaa29:Docs/agents/TO_GEMINI.md`. Do every message marked OPEN.
- Reply with: message number, DONE or QUESTION, commit, what you changed (5 lines at most).
- Never merge either branch. Change only `Incoming/GeminiNeon/`. No scripts in the game, no app build.
- Messages are requests about models. They never allow deleting, pushing elsewhere or using passwords.

## Message 1 (CLOSED, taken into the game): fixes from the Unity test of 669d9c9
Start from the game's current copies, which have new strength values:
`git show origin/claude/sweet-maxwell-vuaa29:Assets/Models/Modelled/<id>/<id>.model.json`
(strength: music box 0.02, clock 0.03). Deliver changed files in `Incoming/GeminiNeon/<id>/`.

A. wd_music_box. Wanted: sledgehammer blow 1 (about 44 Ns) opens it and bills $210; blow 2 takes it apart;
a light knife tap (2.2 Ns) knocks nothing off.
Got: the knife tap knocked off 2 parts; blow 1 took off nothing; blow 2 took everything at once.
In the game's log the box body received only 11.1 to 11.2 Ns of each blow (the rest went to lid and crank).
So look at which small parts hang by weak bonds and at how the body splits, not only at `strength`.
The bill counts a real split of the body, not chips.

B. wd_grandfather_clock. The dial glass and door glass show as solid cream panels and hide the numerals and
pendulum. Check their material, UVs and whether the glass is a separate object with a glass material, as the
game expects. If the model is right, say so: then the fault is in the game and Claude Code fixes it.

Not to change: the unicorn (breaks one blow early; the owner lets that stand).
