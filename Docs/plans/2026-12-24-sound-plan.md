# Sound plan (RR-22 and the six sound phases)

Status: phases 1 to 3 are built and approved. Phase 4 is built except "Surround 5.1", which waits for what an iPhone reports. Phase 5 is built with one recording and a filter for each choice instead of two recordings, and with two more choices, Ocean waves and Piano; the owner approved it. Phase 6 is built: the log, the checker and the test prompt (`Docs/plans/2026-12-25-sound-test-prompt.md`); it is done when the check passes on a real run in both rooms and the owner has listened on the iPhone. What each phase does now is in `Docs/AUDIO.md`. One phase at a time, when the owner says go; after each phase: commit, 3-line report, stop. The rest of this file is as it was written before any code.

Paths are under `Assets/_Project/Scripts/` unless they start with another folder. Line numbers are from 24 December 2026; other work goes on in this folder, so they may shift.

How sure each statement is: "Confirmed" was read in the code. Web facts name their source. Anything marked "to measure" needs a test run or the iPhone. Nothing was run for this plan: no tests, no Unity, no build.

## 1. The known gaps, checked

| Gap in the brief | Verdict | Evidence |
|---|---|---|
| The whoosh plays once at the start, from wind-up power | **Confirmed** | `Weapons/SwingController.cs:306` calls `BeginStrike(power)`; `Weapons/MeleeWeapon.cs:320-325` plays one layered shot with `Lerp(0.15, 1, power)`. The position is set once (`Audio/ImpactAudio.cs:312`). Ending the swing (`SwingController.cs:460`) does not touch the sound. |
| 14 swung weapons share the whoosh; 13 metal ones share the hits | **Confirmed, one nuance** | `Editor/TestRoomBuilder.cs:632` gives all of them `weapon.whoosh`. `Editor/WeaponBuilder.cs:206` picks "wood" for oak, else "metal". The nuance: each weapon has its own pitch, from its effective mass (`WeaponBuilder.cs:204`). |
| Throws and the extinguisher's spray are silent | **Confirmed** for the throw, the flight and the spray | No sound call in `Weapons/ThrowController.cs`, `ThrowablePool.cs`, `ThrownHit.cs` or `Extinguisher.cs`. If a thrown thing hits a breakable, that item's own hit sound still plays (`Destruction/Breakable.cs:201-302`). A ball or stone landing on the floor is silent: things that don't break get an `ImpactSurface` and no `Breakable` (`Editor/ItemBuilder.cs:348-357`). |
| Falling pieces use only their own material | **Partly right** | The landing clink uses only the piece's material (`Destruction/PieceGroup.cs:184-193`). But the same contact is also passed to the broken item (`PieceGroup.cs:174`), which can play its hit mixed with the floor's (`Breakable.cs:1244-1256`), at most once per 80 ms for the whole item (`Breakable.cs:1233`). So the floor is heard now and then, not per piece, and some landings sound twice. |
| The Wooden Room has no background sound or reverb | **Confirmed** | Only the Neon Room gets them (`Editor/NeonRoom.cs:303-327`). `Assets/_Project/Rooms/Wooden/Editor/WoodenRoomBuilder.cs` adds none, and the scene has no reverb zone or audio source. |
| The buffer is 1024 samples, 21 ms at 48 kHz | **Partly confirmed** | `ProjectSettings/AudioManager.asset` has 1024, but the requested size is 0 ("Default"), so 1024 is what the editor chose. The iPhone's real value is unknown until logged. Several buffers are queued, so the true delay is longer than one buffer. |

### New gaps found

1. **Rolling is silent in the game.** `RealPhysics/RealBody.cs:33,36` has the slots, `Audio/RollingSounds.cs:78` skips empty ones, and nothing outside the tests fills them (`Prefabs/Weapons/bowling_ball.prefab` has `clips: []`). The recordings exist and `Docs/AUDIO.md:14` says they play.
2. **Every weapon sounds the same when it breaks something.** `Weapons/MeleeWeapon.cs:623` skips the weapon's own hit sound if the item broke. That is most hits in this game, so phase 2 cannot pass without changing it.
3. **The Wooden Room's floor, walls and fixed furniture have no sound material.** The scene has 0 `ImpactSurface` components; the Neon scene has 40. Nothing landing there can hear the floor. The stone patches are only a picture on the boards (`WoodenRoomBuilder.cs:407-410`, no collider).
4. **Blade slice sounds are never played.** `MeleeWeapon.cs:127` is filled at `TestRoomBuilder.cs:638` and never used.
5. **Menu buttons are silent.** `UI/UiSounds.cs:12` says the builder fills the click; no code outside the tests does, and there is no click recording in `Tools/ContentGen/audio/sound_list.json`.
6. **Memory is probably undercounted.** The 30 MB test (`Tools/Verification/Tests/Tests_S_Sound.cs:71`) counts one-shots at their compressed size, but they are imported "decompress on load" (`Editor/AudioContent.cs:132-133`), so in memory they should take about 3.5 times that. Real use is likely near 30 MB already. To measure in Unity's profiler.
7. **Unplugging or connecting headphones may stop loops.** Unity resets audio when the output changes, and no code listens for it. To test on the phone.

## 2. Shared rules

- `ImpactAudio` stays the one player and is extended: it gets reserved voices, moving voices, spatializer settings and the log.
- Sound reads the game; it never changes it. Hooks are read-only properties or events. Existing swing, hit and break tests must pass unchanged.
- Weapon and material sounds are **data**: one entry per weapon and per material family, filled by the editor tools as today. No weapon names in the player code.
- No allocation per frame. Fix two today: `ImpactAudio.cs:169` (new list when pruning) and the fallback path of `Audio/LayeredSound.cs:40`.
- Every phase bumps `RageRoomSetup.KitVersion`, adds a CHANGELOG entry and updates `Docs/AUDIO.md`. Because rooms and prefabs are made by editor tools, new sounds reach the scenes only after Setup and the room builders are run again in Unity.

### Voice budget (32 in total)

| Use | Today | Planned |
|---|---|---|
| One-shots: hits, breaks, landings | 18 | 18, of which 3 are kept for the biggest pieces |
| Loops: rolling, sliding, ball flight, spray | 6 | 6 |
| Swing: air and tone | 0 | 2 |
| Calm sound: bright and deep versions of the same loop | 0 | 2 |
| Room tone | 1 | 1 |
| Menu click | 1 | 1 |
| Spare | 6 | 2 |

The brief's "24 for effects" becomes 26 with the swing. Test S11 checks 24 today and will be updated.

## 3. Phases

### Phase 1: Sync base

**Design**
- New `Audio/SwingVoice.cs`. After the swing has moved (LateUpdate), it reads the held weapon's real strike point: speed from the last position, direction against the view, and position. Two reserved loops, air and tone, follow it: louder and higher with speed, brighter when an edge or narrow side leads, moved to the weapon every frame.
- The phase (wind-up, swing, recover) comes from one read-only property on `SwingController`. No timers, so changing swing speed, angle or curve needs no sound edits.
- **Hit stop:** `SwingController.Update` returns early while time is frozen (line 220), so the sound must not wait for it. `SwingVoice` runs on real time: a blocked hit or a freeze pulls the swing sound down within about 15 ms, and it comes back only if the weapon moves again. In slow motion the slower tip lowers volume and pitch by itself.
- The loops' normal 150 ms fade is too slow for a swing of about 0.09-0.35 s, so swing voices get their own short fade.
- One-shots can follow a moving object (optional `Transform`); used for hits on things that fly off.
- **Delay:** set the DSP buffer to Best Latency (256 samples) through Setup and log the iPhone's real sizes. If it crackles, use 512.

**Files:** new `Audio/SwingVoice.cs`; `Audio/ImpactAudio.cs`; `Weapons/MeleeWeapon.cs` (remove the one-shot whoosh, expose the live strike point); `Weapons/SwingController.cs` (one property); `Editor/TestRoomBuilder.cs`; `Editor/RageRoomSetup`; `ProjectSettings/AudioManager.asset`.

**Tests:** the stand-in engine records only volume at `Play()` (`Tools/Verification/Engine/Media.cs`), so add a per-frame trace of volume, pitch and position. Cases: light, middle and heavy weapon; SwingSpeed 0.8, 1.25 and 2; short and full arcs; 30 and 60 fps; blocked hit; freeze; slow motion; weapon switched mid-swing; no allocations. Update S20, which expects the one-shot whoosh.

**Done when:** in every case, time of loudest frame minus time of top tip speed is at most 30 ms. The sandbox proves the frame part. The buffer part comes from the phone log, and the sum must stay within 30 ms. **Limit:** Bluetooth headphones add their own delay, often over 100 ms, which the game cannot remove; the 30 ms holds for the phone speaker and wired headphones.

### Phase 2: All 18 weapons

**Design**
- One `WeaponVoice` data entry per weapon: air loop, tone loop, own hit (light, medium, heavy), pitch range, and for blades an edge sound.
- Swing character from physics, made by our script (`Tools/ContentGen/audio/`): air rushing past a rod makes a tone that rises with speed and falls with thickness. A published model covers swords, bats and golf clubs (Selfridge, Moffat, Reiss, Applied Sciences 2017), so there is a tested method to follow.

| Group | Swing | Own hit |
|---|---|---|
| Baseball Bat | broad soft "whoomp" | hollow wood knock |
| Iron Rod | thin whistle | long clear ring |
| Sledgehammer, War Hammer | very low, slow air | deep thud with a short steel body; War Hammer sharper |
| Cross-Pein Hammer | small, quick | high tight "tink" |
| Frying Pan | wide flat flutter | the bell-like pan ring |
| Crowbar, Pipe Wrench | mid air; wrench with a loose jaw rattle | bar ring; wrench dull clank |
| Medieval Mace | rough, uneven air from the flanges | crunch with a heavy ring |
| Katana, Saber | clean, high, narrow; Saber a little lower | thin blade ring |
| Chef's Knife | very short, light | small blade tick |
| Machete, Axe | flat wide blade; Axe heavy with a low body | slap; Axe thunk |
| Stones, Balls, Bowling Ball | release, flight past the air, landing, roll, by mass and skin | leather, rubber-like, hard resin |
| Fire Extinguisher | valve click, hiss, stop | none |

- **The weapon is heard on breaks too** (gap 2): its hit plays under the break, a little lower. Wire up the unused slice sounds (gap 4).
- **Throws:** `ThrowController.Thrown` starts the release and a flight loop that follows the ball and its speed; landing uses its material, the floor and the force. Fill the empty roll and thump slots (gap 1).
- **Extinguisher:** hiss volume and pitch follow `SprayLeft`, with a sputter in the last 1.5 s, and stop on release or empty.

**Files:** new `Audio/WeaponVoice.cs`, `Audio/ThrownVoice.cs`, `Audio/SprayVoice.cs`; `Weapons/MeleeWeapon.cs:623`; `Weapons/ThrownHit.cs`; `Editor/WeaponBuilder.cs`, `ItemBuilder.cs`, `AudioContent.cs`; the sound scripts, `sound_list.json` and credits.

**Tests:** all 18 have a complete entry; no two share a swing or hit recording; the weapon is heard on hits and on breaks; the hiss never rises as it empties; flight stops on contact; a rolling ball sounds and stops. An offline script compares every pair of weapons by brightness, pitch and length and lists the pairs that are too close.

**Done when:** you name the weapon with eyes closed. A blind test (random weapon, you say which) in a development build; target 16 of 18, with every group right. The offline comparison only warns early; your ear decides.

### Phase 3: Hits, breaks and falls

**Design**
- A hit is up to three layers: weapon, struck item, and floor for falls, each chosen by force. Layers are combined while playing, so 18 weapons and 33 materials do **not** need 594 recordings.
- One table maps all 33 `RealMaterial` values to a sound family. Today there are 9 families and names the switch does not know get none (`AudioContent.cs:55`). Add about four: wet fruit, sand, cloth and foam, hard candy.
- Order: hit first, break in the same frame. Pieces: family, floor, size and speed on every landing, replacing the double sound from the table above.
- **The 3 biggest pieces:** at each break (`Breakable.Separated`), mark the 3 heaviest new groups. Their first landing skips the clink limit (25 a second) and uses the 3 reserved voices. If several breaks overlap and those are busy, it takes the quietest ordinary voice, never another big landing.
- **Wooden Room floor:** a new sound-only `SoundSurface` (material, plus the stone patch areas from `StoneFloor.Layout`). Not `ImpactSurface`, because that also changes hardness and friction, which would change how things break.
- Sound, vibration and shake already happen in one frame (sound in Update, the rest in `Feel/ImpactFeel.cs` LateUpdate). The test locks that in.

**Files:** new `Audio/SoundSurface.cs`, `Audio/MaterialSounds.cs`; `ImpactAudio.cs`; `Destruction/PieceGroup.cs`, `Breakable.cs`; `Editor/AudioContent.cs`, `StoneFloor.cs`; `WoodenRoomBuilder.cs`.

**Tests:** every material has a family; every hit starts its sound in the hit's frame, together with vibration and shake; with all voices busy, 5 breaks at once still give 15 of 15 big landings; a glass on boards differs from a glass on stone; break results are identical with sound on and off.

**Done when:** those tests pass and the phone log shows the same frame number for hit and sound, and "landed 3 of 3" for each break. A big piece that never lands (it stays on a shelf, or is turned to dust by the piece limit) is logged as such, not counted as a miss.

### Phase 4: Position, headphones and 5.1

**Design**
- World sounds are 3D already (`ImpactAudio.cs:227`), but Unity's own panning only moves sound left and right. Front and back need a spatializer (section 4).
- The spatializer runs on the swing, hits, breaks, loops and big landings. Small clinks keep plain panning to save processor time.
- **First step: logging, before any 5.1 code.** For each output (speaker, wired, AirPods, AirPlay, HDMI or USB-C): `AudioSettings.driverCapabilities`, speaker mode, sample rate, buffer size, and iOS's own maximum channel count (tiny plugin).
- **Risk:** the iPhone speaker and headphones are stereo. 5.1 needs an outside receiver or TV, and I found no source showing that Unity reports 5.1 on iPhone at all. If the log says stereo everywhere, the switch would never appear, and I will say so before building more.
- **Switching** uses `AudioSettings.Reset`, which stops all sounds. So: save every playing sound (clip, position in it, volume, pitch), reset, start them again. Expect a very short gap. The same code handles headphones being connected (gap 7). In 5.1 the spatializer is off, since it is made for headphones.
- "Shown only when supported" needs a small addition to the settings screen, which can only grey rows out today.

**Files:** new `Audio/OutputWatcher.cs`, `Audio/AudioRestart.cs`, `Assets/Plugins/iOS/` route plugin; `ImpactAudio.cs`; `Core/GameSettings.cs`, `Core/SettingsStore.cs`; `UI/SettingsBindings.cs`, `UI/SettingsScreen.cs` and its builder.

**Tests:** the row appears and hides as the pretend output changes; a reset with 24 sounds playing restores all 24 at the right place; loops move as the player turns.

**Done when:** in a development build with 5.1 equipment, 10 switches during a break lose 0 sounds in the log. For front and back: you point to 10 random sounds on headphones, target 8 of 10.

### Phase 5: Calm background

**Design**
- New row Settings > Sound > "Calm sound" with the eight choices, on the existing Ambience slider.
- Every choice has two recordings of equal length that play together: open and deep. Play intensity from 0 to 1 (streak, Overdrive, breaks in the last seconds) moves the mix from open to deep and lowers it a little. Speed and pitch never change, and it can never get louder than its resting level. Every move takes 4-8 s. Changing the choice fades out, then in.
- All are made by our scripts, so there is nothing to license. Low sounds (Deep rumble, Soft hum) get quiet higher harmonics so a phone speaker can play them.
- Warm pad: one is chosen, 432 or 528 Hz (question 6). Alpha beat: two tones 10 Hz apart, one per ear, and only with headphones; iOS must tell us what is connected (the plugin from phase 4).
- Menu text only describes the sound ("Rain", "Soft hum"). No words such as sleep, stress, focus, healing or therapy, there or in the store.

**Files:** new `Audio/CalmSound.cs`, `Audio/CalmBank.cs`, `Game/PlayIntensity.cs`; `Core/GameSettings.cs`, `SettingsStore.cs`; `UI/SettingsBindings.cs`; `Editor/AudioContent.cs`; `Tools/ContentGen/audio/build_calm.py` and `check_sounds.py`.

**Tests:** louder play never raises volume or pitch; each fade is 4-8 s, also when intensity jumps every frame; it survives a room change; Alpha beat stops when headphones are removed; words from a banned list are not in the menu.

**Done when:** the script measures every loop at its loudest setting at least 12 dB under a **medium** hit at default sliders, and the loop join is no larger a step than the sound itself. You can break this by raising Ambience and lowering Effects; that is your choice as player. You also listen to each loop for two rounds.

### Phase 6: Test

**Design**
- `Audio/SoundLog.cs`, development builds only: time, frame, name, weapon, material, floor, position, loudness, voice, and for dropped sounds the reason. Swings (time of top speed), hits, breaks, landings, vibration and shake go in the same list.
- A fixed memory buffer, written out on pause or quit, so logging does not disturb what it measures.
- A checker reads the log and prints pass or fail for phases 1, 3, 4 and 5.
- The test prompt for the testingpc agent goes in the plan's follow-up, in the usual form (report in `TestReports/`, ends with `TESTING DONE`, changes no files).

It is worth building the log **in phase 1**, since every "done when" uses it; phase 6 then adds the checker and prompt.

**Done when:** the checker passes on a full run in both rooms and you finish the listening list on the iPhone.

## 4. Spatializers compared

Checked online on 24 December 2026. `docs.unity3d.com` and `atmoky.com` were blocked here, so items marked * come from search summaries, not the page itself.

| Option | iOS | Licence and cost | For | Against |
|---|---|---|---|---|
| **Steam Audio** (Valve) | Yes, since 4.5.0; iOS 11+, arm64 | Apache 2.0, free | Real Unity spatializer; still updated (4.8.1, 11 February) | Size and processor use on iPhone unknown: measure. Its newest notes don't mention iOS |
| Apple PHASE plug-in | iOS 15.6+ | Apache 2.0, free | Apple's own | We target iOS 15.0. Must be built on a Mac. It appears to be its own engine beside Unity's*, so `ImpactAudio` would have to be replaced, which the brief forbids |
| Resonance Audio (Google) | Listed for iOS* | Apache 2.0*, free | Light, made for phones | Archived 19 December 2022, no more fixes. Unity 6 not confirmed |
| atmoky trueSpatial | Yes* | Paid once per game: about 400 EUR under a 200,000 EUR budget, 1,000 EUR above* | Supported product, free trial* | Cost; price to confirm |
| Our own | Yes | Free | Tiny | Weak front and back, which is the goal |

Unity itself ships none, and its "Audio Spatial Experience" setting is for visionOS only*.

**Recommendation:** Steam Audio, with only its headphone positioning switched on (no reflections or baking). Try it early in phase 4 on your iPhone, with a limit: at most 2 ms of extra processor time in each 16.7 ms frame. If it fails, spatialize only the 8 loudest sounds, then consider atmoky's trial. On the phone speaker it is switched off. If AirPods' own "Spatialize Stereo" is on, both effects stack; the listening list asks you to turn it off.

## 5. Added app size (estimate)

From one-shots at about 25 KB a second and compressed loops at about 9 KB a second (mono); the exact figure is reported after each phase.

| Part | About |
|---|---|
| Swing loops, 14 weapons | 1.1 MB |
| Own hits, 14 weapons, and blade edges | 2 MB |
| Throws and extinguisher | 0.7 MB |
| New material families | 1.2 MB |
| Calm sounds, 7 choices with 2 versions | 5 MB |
| Steam Audio library | not known, measure at the first build |
| **Total without the library** | **about 10 MB** |

The 30 MB test should still pass on its own (compressed) count, but see gap 6: real memory could rise from about 30 to about 45-50 MB. Fix in phase 2: keep one-shots compressed in memory, which should bring the whole set under about 20 MB for a little processor time, and correct the test so it counts real memory.

## 6. What will become a bottleneck as content grows

1. **Memory:** all recordings load with the scene. Past about 30 weapons or 5 rooms, load per weapon held and per room.
2. **Recordings per weapon:** keep layers (weapon + material + floor). Never record pairs.
3. **Landing voices:** up to 400 moving pieces (`Core/LevelBudgets.cs:13`) compete for 18 voices. The limit is right; the three reserved ones protect what matters.
4. **Spatializer cost** grows with each voice, on top of today's filter per voice. Hence the cheap path for small clinks.
5. **Materials by name:** the switch in `AudioContent.cs:41-57` silently gives new presets no sound. The phase 3 table and its test turn that into a failed test.
6. **Rooms by hand:** the Wooden Room was missed because sound is set up per builder. Phase 3 and 4 put reverb, tone and floor materials in one data entry per room, required for every room in `Data/Worlds/worlds.json`.
7. **Searches on contact:** the floor lookup climbs the object tree at every hit (`Breakable.cs:1261`). Store it per collider.

## 7. Open questions for the owner

1. **Weapon sound on breaks:** may I let the weapon be heard when something breaks? Today only the item is heard. I need this for "eyes closed".
2. **Steam Audio:** may I add it (free, Apache 2.0)? It adds an unknown size, which I report from the first build.
3. **5.1:** what would you play through: a TV or receiver by HDMI/USB-C, or AirPlay? If none, shall I only log in phase 4 and leave the switch out?
4. **First iPhone build:** may I ask for one small logging build at the end of phase 1? The real buffer delay and the output report can only come from your phone.
5. **Calm sound and room tone:** should Calm sound replace the Neon Room's quiet hum while it is on (my choice), or play over it? And should it also play in the menus (my choice: yes)?
6. **Warm pad:** 432 or 528 Hz? My choice is 432, because it is lower and softer. Or do you want both as separate choices?
7. **Alpha beat without headphones:** hide the choice, or show it greyed out with "Headphones only" (my choice)?
8. **Wooden Room:** I will add sound materials, a wood-room reverb and a quiet tone. Its floor also counts as hard as concrete for breaking. That is not sound, so I leave it. Do you want a separate ticket?
9. **Menu clicks** are silent today. Add a soft click in phase 2?
10. **Log first:** may I build the sound log in phase 1 instead of phase 6?

## Sources

- [Steam Audio releases](https://github.com/ValveSoftware/steam-audio/releases), [licence](https://raw.githubusercontent.com/ValveSoftware/steam-audio/master/LICENSE.md)
- [Apple Unity plug-ins](https://github.com/apple/unityplugins)
- [Resonance Audio for Unity](https://github.com/resonance-audio/resonance-audio-unity-sdk)
- [atmoky pricing](https://atmoky.com/pricing/) (search summary only)
- [Unity Audio Spatial Experience](https://docs.unity3d.com/ScriptReference/AudioSpatialExperience.html), [Unity spatializer list](https://docs.unity3d.com/6000.1/Documentation/Manual/VRAudioSpatializer.html), [Unity on 5.1 and spatializers](https://docs.unity.com/en-us/engine/6000.7/manual/audio/mixer-native-audio-plugin/spatializer-sdk), [driverCapabilities](https://docs.unity3d.com/ScriptReference/AudioSettings-driverCapabilities.html) (search summaries only)
- [AudioSettings.Reset stops sounds, Unity forum](https://discussions.unity.com/t/audiosettings-reset-keep-music-playing/663985) (search summary only)
- [Sound Synthesis of Objects Swinging through Air](https://napier-repository.worktribe.com/output/3025510/sound-synthesis-of-objects-swinging-through-air-using-physical-models)
