# Sound phase 2: every weapon gets its own voice

Status: PLAN ONLY. No game code, sounds or commits yet. Work starts when the owner says go.

It replaces the "Phase 2" section of `2026-12-24-sound-plan.md`. The owner's addition: all 18 weapons need their own **swing** sound as well as their own hit sound, shaped by weight, length and edge.

Paths are under `Assets/_Project/Scripts/` unless they start with another folder. "Measured" means run on 25 December 2026 at commit `aba4030` in the sandbox engine. "Starting value" means a number I will tune by the tests and the owner's ear.

## 1. Where we are

Phase 1 made the whoosh follow the weapon: loudest within 15 ms of the tip's top speed. But all 14 swung weapons still play the same two loops, and only the pitch differs.

- **13 of the 14 pitches lie between 1.02 and 1.30** (worked out from `Editor/WeaponBuilder.cs`; the sledgehammer is 0.71). Bat 1.13, mace 1.12, katana, pan and wrench all 1.10.
- **A swing is very short.** Above half its top speed, the knife lasts 52 ms and the sledgehammer 225 ms. So the difference has to be there at once, in the colour of the sound. Slow effects such as a flutter below about 40 Hz are never heard.
- **All 13 metal weapons share the same 15 hit recordings**, and the weapon is silent when the item breaks (`Weapons/MeleeWeapon.cs`, end of the strike: `if (!broke && soft == null) PlayHitSounds(...)`).
- Throws, flight, landing, rolling and the extinguisher's spray are silent. The recordings for the hiss, the bowling roll and the bowling thump are already in the project.

**A quick check that it can work.** In a throwaway script I made 14 rough swings from the values in section 2, played each at its real speed and length, cut the bass as a phone speaker does, and let a simple comparison name the weapon from one swing.

| | Closest two weapons differ by | One swing named right |
|---|---|---|
| Today | 0.3 dB (pan and wrench) | 77% |
| Proposed | 5.0 dB (sledgehammer and axe) | 100% |

This is a computer comparing clean sounds, not an ear. It shows the values are far enough apart to start with, nothing more.

## 2. The swing sounds

### How a weapon shapes its air

| What | What it does to the sound |
|---|---|
| **Thickness** facing the air | Thick is low, thin is high. Air shed by a rod makes a tone near 0.2 x speed / thickness |
| **Shape** | A smooth rod or a blade gives a clean, narrow tone. A flat pan or a flanged mace gives rough, broad air |
| **Weight and length** | They set how fast and how long it swings. That already comes live from the game |
| **Edge** | A blade led by its edge moves the mix to its bright loop: thinner, not louder |

The tone rule gives the **order**, not the final pitch. For the bat it gives about 85 Hz and for the sledgehammer's head about 35 Hz, which a phone speaker cannot play. So every weapon is moved up into the range a phone can play (question 3).

### The 14 swung weapons (measured speeds, starting values for the sound)

| Weapon | Tip speed, full swing | Heard for* | Body loop | Bright loop | Character |
|---|---|---|---|---|---|
| Sledgehammer | 15 m/s | 225 ms | 190 Hz, very broad | 700 Hz, little | huge slow "whummm" |
| Axe | 19 | 102 ms | 270 Hz | 1.1 kHz, narrow | heavy push with a dull hiss on the edge |
| War Hammer | 25 | 90 ms | 250 Hz | 2.2 kHz | low, with a sharp spike on top |
| Medieval Mace | 23 | 81 ms | 240 Hz, rough | 2.0 kHz, rough | torn, growling air from the flanges |
| Baseball Bat | 27 | 102 ms | 360 Hz, smooth | 1.4 kHz, little | round, soft "whoomp" |
| Pipe Wrench | 19 | 58 ms | 420 Hz | 3.2 kHz | short, with a loose jaw rattle |
| Crowbar | 26 | 69 ms | 480 Hz, narrow | 1.9 kHz, narrow | two thin tones, from bar and hook |
| Frying Pan | 21 | 58 ms | 560 Hz, fluttering | 1.0 kHz | wide flat "wuff" |
| Iron Rod | 25 | 125 ms | 620 Hz, very narrow | 1.25 kHz, very narrow | clear whistle |
| Cross-Pein Hammer | 16 | 54 ms | 800 Hz | 2.6 kHz, little | small quick flick |
| Machete | 28 | 65 ms | 900 Hz, broad | 3.0 kHz | flapping flat steel |
| Katana | 24 | 100 ms | 1.1 kHz, narrow | 4.2 kHz | clean singing cut |
| Saber | 42 | 75 ms | 1.7 kHz, narrow | 5.6 kHz | higher, thinner, faster than the katana |
| Chef's Knife | 16 | 52 ms | 2.6 kHz | 7 kHz | tiny light "tss" |

*Time above half its top speed.

### The four that are not swung

Their "swing" is the arm's throw, or the spray.

| Weapon | Swing | On its way | Arrival |
|---|---|---|---|
| Stones | short rough flick | faint flutter from tumbling | hard dry knock |
| Balls: baseball | quick snap | thin hiss | leather "tock" |
| Balls: football | soft hollow "foomp" | low spiral flutter | rubbery bounce |
| Bowling Ball | slow heavy heave, or the ball set down on the floor | the existing roll loop, by speed | the existing thump, by force |
| Fire Extinguisher | valve click, then hiss; low and slow when thrown empty | hiss drops in volume and pitch as it empties, sputters in the last 1.5 s | click when released, hollow tank clank when thrown |

A throw's release follows its power. The flight sound follows the thing and its speed.

### Rules for the live sound

- Each weapon has two loops (body and bright), 1 second each. `SwingVoice` still sets everything each frame. No timing is stored.
- **Brighten by colour, never by level.** Our script makes both loops equally loud to the ear, and the mix keeps the total the same. Each weapon has one level for both. The test AU02 is widened to all 14 weapons.
- **Pitch and loudness are set against the weapon's own top speed**, so a full hammer swing is as complete as a full saber swing, and a tap is clearly softer in both. Today one fixed speed (12 m/s) serves all, which favours the fast ones. Faster is still always louder, so the phase 1 timing stays.
- Each swing starts at a random place in the loop, so swings do not repeat.

## 3. The hit sounds

A hit is **weapon + item**. No recordings of pairs: 18 weapons with 33 materials would need 594.

| Weapon | Own hit |
|---|---|
| Baseball Bat | hollow wooden "tock" |
| Iron Rod | long clear ring |
| Crowbar | two-tone bar ring, shorter |
| Sledgehammer | deep thud, very short steel |
| War Hammer | hard crack, short steel |
| Medieval Mace | crunch, thick ring |
| Frying Pan | bell-like "gong" (question 4) |
| Cross-Pein Hammer | high tight "tink" |
| Pipe Wrench | dull clank with a rattle |
| Katana / Saber | thin long blade ring / higher and shorter |
| Machete | flat slap with a buzz |
| Axe | thunk, almost no ring |
| Chef's Knife | tiny tick |
| Stones, balls, bowling ball, extinguisher | see "Arrival" above |

- **Made by our script.** A struck bar or plate rings at pitches given by its length, thickness and metal, taken from the model files. The hand on the grip shortens the ring. The start of each hit gets a real click from the CC0 hits we already have.
- Three strengths, three takes each. All under 1 second (a test already fails any blow over 3).
- **On breaks** the weapon plays under the break at about half volume, in the same frame (question 1).
- **Soft things** (cushions, mattress, cloth) keep only the soft thump: steel does not ring in a pillow.
- **Blades** get their own slice sound. Today `sliceSounds` is filled and never played. A cut plays the blade's slice plus the item's cut. The axe's chop in wood keeps the new single 0.8 s chops.
- The frying pan's comic boing and its setting stay as they are.

## 4. How it is built

- **New `Audio/WeaponVoice.cs`**: a data file per weapon with its two loops, level, full speed, hits, slices and throw sounds. The balls have two, one for each ball. No weapon names in the player code.
- **`WeaponDef` gets one new field, `voice`.** The rooms already point to the `WeaponDef` files, so **no room needs a rebuild**. Weapons without a voice fall back to today's sounds.
- **`Audio/SwingVoice.cs`** reads the voice of the weapon in hand instead of the shared bank.
- **`Weapons/MeleeWeapon.cs`**: the own hit comes from the voice; also played on a break; slice on a cut.
- **New `Audio/ThrownVoice.cs`**: listens to the existing `ThrowController.Thrown` event for release and flight, and to contacts for landing. Fills the empty roll and thump slots of the bowling ball.
- **New `Audio/SprayVoice.cs`**: reads `IsSpraying` and `SprayLeft` of `Extinguisher`. Changes nothing in it.
- **`Editor/AudioContent.cs`, `WeaponBuilder.cs`**: Setup makes and fills the voices.
- **New `Tools/ContentGen/audio/make_weapon_voices.py`** makes all sounds, the same every run. **`compare_weapons.py`** checks them. No downloads, nothing new to credit.

### Voices and speed

| Use | Now | Phase 2 |
|---|---|---|
| One-shots | 18 | 18 |
| Loops: roll, slide, **flight, spray** | 6 | 6 |
| Swing | 2 | 2 |
| Room tone, menu click | 2 | 2 |
| **Total of 32** | **28** | **28** |

Only the two newest thrown things have a flight sound, so a handful of stones cannot take every loop. A break uses one more one-shot than today. No allocations per frame; all clips are loaded with the scene, so changing weapon causes no hitch.

### Size

| Part | App size, estimate |
|---|---|
| 28 swing loops | 0.7 MB |
| Own hits, 14 weapons | 1.8 MB |
| Blade slices | 0.1 MB |
| Throws and extinguisher | 0.7 MB |
| **Total** | **about 3.3 MB** |

The real figure goes in the report.

**Memory needs a fix first.** The test reports 7.4 MB for the recordings, but it counts one-shots at their compressed size while the game unpacks them on loading. From the files, the real total is about 24 MB, close to the 30 MB limit. The new hits would add about 6 MB unpacked, and the calm sounds of phase 5 come on top. So one-shots will stay compressed in memory (they are cheap to decode), which brings all of it to about 10 MB, and the test will count real memory.

## 5. Order of work

1. **Listening page.** The script makes all 18 weapons. I put them on one web page with a button for each swing (tap and full) and hit, and a blind test: it plays a random weapon and you say which. It opens on your iPhone, so you hear the real phone speaker **without an iPhone build**. No game code yet. You tell me which to change (question 2).
2. **Swings** in the game, then **hits, breaks and slices**, then **throws and extinguisher**.
3. Docs, changelog, full sandbox tests, one commit, 3-line report, stop. The coordinator then runs Setup and checks in Unity.

## 6. Tests

- Phase 1's timing test (S25) for all 14 weapons with their new loops: still within 30 ms.
- All 18 weapons have a complete voice; no two share a swing or own-hit recording.
- Equal loudness edge first and flat first, for every blade, by ear-weighted level, not only by the volume number.
- A full swing is louder and higher than a tap for every weapon.
- `compare_weapons.py`: every pair of swings, and every pair of hits, differs by at least 4 dB through a phone speaker. It lists the closest five.
- The weapon is heard on a hit and on a break, in the frame of the blow; not on soft things; once per item.
- Break results are the same with sound on and off.
- Flight sound follows and stops on contact; the ball rolls and stops; ten stones at once never take more than 2 loops.
- The hiss never gets louder as it empties, and stops on release, when empty and on changing weapon.
- No allocations in 1,000 frames of swing, flight and spray. At most 32 voices with everything going.
- No blow over 3 seconds; real audio memory under 30 MB.

**Done when** those pass and you name at least **16 of 18** weapons with your eyes closed on the page, on the iPhone's speaker.

## 7. Risks

- **Steps in the pitch.** The game sets the pitch once per frame, so the knife's swing has only 3 to 5 steps. On a pure whistle (rod, katana, saber) that could sound like a zip. If so I widen the tone a little.
- **Similar pairs.** Sledgehammer and axe, bat and pan, saber and knife are the closest. The hit helps to tell them apart; the page will show it.
- **The floor** is not heard yet when a ball lands in the Wooden Room. That is phase 3.
- **Headphones** show the low weapons better than the phone speaker. Tune on the speaker first.

## 8. Questions for the owner

1. **Should the weapon also be heard when something breaks?** Today you only hear the item. My advice: yes, at about half volume. Most hits in this game break something, so without it the weapons mostly sound alike.
2. **Do you want to hear all 18 on a page first**, before I put them in the game? My advice: yes. Changing a sound there takes minutes.
3. **Real or a little larger than life?** A real sledgehammer's or bat's air is too low for a phone speaker. My advice: larger than life, so you hear the weight on the phone.
4. **Frying pan:** the menu says cast iron, but the model has the weight of aluminium. My advice: the sound follows the menu, with a clear iron "gong". The weight stays as it is.

Still open from the first plan, but not needed for this phase: soft menu clicks (question 9 there). I leave them out unless you say yes.
