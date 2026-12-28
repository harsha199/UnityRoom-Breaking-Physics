# Sounds: what the kit ships, and how to replace them

## 4.0: the recorded sounds

In 4.0 the sounds players hear most are **recordings**: 78 sounds in 334 takes, in `Assets/_Project/Audio/Recorded` (16-bit, 44.1 kHz, mono except the room tone), described by `sounds.json`. They are made by `Tools/ContentGen/audio/build_sounds.py` from two free packs, each listed in `sounds.json` with its licence:

- **Impact Sounds** by Kenney (kenney.nl), CC0.
- **Oculus Audio Pack 1** by Oculus VR, LLC (Meta Platforms, Inc.), **CC BY 4.0**. The licence needs a credit line, and the weapon menu's **Credits** page prints it (`Credits.MetaCreditLine`): *Sound effects from the Oculus Audio Pack by Meta Platforms, Inc., used under CC BY 4.0 (creativecommons.org/licenses/by/4.0). Sounds were trimmed, layered and processed for this game.* Keep it if you ship the recordings. Test Q14 checks it is there, word for word, and S03 checks that every pack in `sounds.json` is credited.

The script's output is byte-for-byte repeatable (every random choice has a seed). To rebuild: `python -I build_sounds.py --kenney DIR --meta DIR --list sound_list.json --out DIR`, where each DIR is where that pack's files were exported.

**What plays when** (`SoundChoice`, `LayeredSound`, `ImpactAudio`):
- Every material has **light, medium and heavy** takes for hits and breaks (`glass.hit`, `glass.break` and so on). The blow's strength picks the layer and the volume; the object's size sets the pitch (a big thing is lower); the surface it landed on mixes in its own sound. A glass break is a real bottle break plus a spray of real micro-impacts.
- **Rolling and sliding** play loops (`glass.roll`, `ceramic.roll`, `bowling.roll`) whose volume and pitch follow the speed and which stop when the thing stops. A heavy ball landing plays `bowling.thump`.
- **Swings** are live (`SwingVoice`): two loops, the weapon's own (or `Swing_Air_Low` and `Swing_Air_Edge` for a weapon without a voice), whose loudness, pitch and brightness are set every frame from the weapon tip's speed and direction, at the tip. No timing is stored anywhere, so changing a swing's speed, arc or curve needs no sound edit. A blocked blow cuts the whoosh in the frame it lands, the hit freeze is silent, and slow motion is softer and lower. The weapon's own pitch is the middle of its whoosh set's pitch range. A project without the loops plays the old `weapon.whoosh` once per swing.
- **Weapons:** each has its own sounds, see below. Shared: `weapon.scrape`, and `weapon.chop` and `weapon.slice` for a blade without a voice. Monitors hiss and crackle when they fail (`electronics.crackle`; the hiss reuses `extinguisher.hiss`), and the water cooler's leak uses the same hiss as its flow.
- **Distance:** far sounds lose their highs and gain room reverb along curves you can edit in `ImpactAudio`. Each room has a quiet tone and a reverb zone (`RoomSounds.Airs`).
- **Moving things:** a sound made by something that moves (a hit item, a landing piece, a rolling ball) goes with it, and stays where it was once the thing is gone. Breaks stay where they broke.
- **Delay:** Project Settings > Audio > DSP Buffer Size is *Best latency* (256 samples, about 5 ms at 48 kHz; it was 1024, about 21 ms). If a phone crackles, use *Good latency* (512).
- **Voices:** 18 for impacts, the loudest winning (3 of them kept for the biggest pieces of a break, see below), plus 6 for loops, plus 2 for the weapon being swung: 26 of Unity's 32. A screen's hiss is only held within 4 m of you, so a room full of monitors can't use up the loop voices.
- The synthesized sounds below stay as fall-backs: a preset with no recording uses them.

**Measured, not listened to.** The tests check the recordings' loudness, trimming, voice counts and which layer plays; nobody has heard them on a speaker. Expect to adjust volumes by ear: each sound's volume is on its `SoundSet` or `LayeredSound`, and `Feel.asset` has the punch thump.

## Each weapon's own sound

Every one of the 18 weapons has a `WeaponVoice` (`ScriptableObjects/WeaponVoices`, the two balls one each), made by Setup Project from the 198 files and `voices.json` in `Assets/_Project/Audio/Weapons`. `Tools/ContentGen/audio/make_weapon_voices.py` makes those files; it only uses its own synthesis and recordings already in `Audio/Recorded`, so there is nothing new to credit. The owner approved the sounds on the listening page (`make_weapon_page.py` writes `Builds/ListeningPage/weapon_sounds.html`). Don't change a recipe without a new listening.

- **Swing:** two loops of its own (`_air_body`, `_air_bright`), mixed live by `SwingVoice`. Loudness and pitch are measured against that weapon's own full swing (`fullSpeed`). A blade led by its edge is brighter, never louder.
- **Hit:** its own knock in three strengths, three takes each, over the sound of what it hits. When the blow breaks the thing, the knock plays at half volume under the break. Nothing on cloth and foam, which thump by themselves.
- **Slice:** a blade through something, in cloth once a swing.
- **Thrown** (`ThrownVoice`): the release, the air round it as it flies, and each landing by its speed. The first touch ends the flight sound, and only the two newest throws have one. The bowling ball also rolls and thumps.
- **Extinguisher** (`SprayVoice`): the valve, a hiss that gets softer and lower as it empties, a last sputter.

A weapon with no voice plays the shared sounds, as before. Clips you put in a voice yourself are kept by Setup.

**An axe in wood, and wood breaking** (`make_wood_sounds.py`, cut from the same two packs, same credits):
- `weapon.chop` is a real axe in a real log (6 takes); `weapon.nick` is its lighter blows, for the other blades (5 takes).
- `wood.break` is wood giving way: a crack opens (light), a piece splits off (medium), it breaks right through and the pieces drop (heavy). It is never the chop's recording. The blade is heard under it, softer, once a blow.
- Run it after `build_sounds.py`, which would write the older versions: `python3 -I make_wood_sounds.py --kenney DIR --meta DIR --out Assets/_Project/Audio/Recorded`.

## Hits, breaks and falls: every material

A blow is the weapon, plus the material it hits, plus the force. The layers are mixed while playing, so no recording is made per pair.

- **One table** (`MaterialSounds.FamilyOf`) puts all 33 `RealMaterial` values in 13 families. A new material needs a line there; S41 fails without it.
- **The bank** (`Resources/MaterialSounds.asset`, made by Setup Project) has each family's hit, break and landing. An item's preset keeps its own sounds while they are of the right family. The bank steps in where the thing is made of something else: a television's glass screen, a lamp's brass foot, a melon on the Food preset. It is then as loud as the preset would be. Your own clips on a preset are never replaced.
- **Four new families** (`make_material_sounds.py`; 78 files, about 0.7 MB in the app): `wet` (fruit), `sand`, `cloth` (fabric, foam) and `candy`. The knocks are Kenney's (CC0), the rind's tear Meta's (CC BY 4.0). The squelch, the drops, the sand and the air are synthesized. Run it after `make_wood_sounds.py`: `python3 -I make_material_sounds.py --kenney DIR --meta DIR --out Assets/_Project/Audio/Recorded`.
- **Falling pieces** (`PieceGroup`, `MaterialSounds.Land`): one sound of the piece (a clink, or from 1.5 N·s a knock) and at most one of the floor under it. Louder with mass and speed, lower with size, softer on a soft floor. The item's own hit no longer plays on top. Something thrown at a piece still sounds like a hit on the item.
- **The 3 biggest pieces** (`BigPieces`): the three heaviest new parts of each break, and what stays loose on the item itself if it is as heavy, are always heard the first time they fall (0.5 m/s or more). Three voices are kept for them and they skip the clink limit. When those are busy they take the least important ordinary voice. The counts `Promised`, `Heard` and `NeverFell` add up, for the sound log.
- **Floors without an `ImpactSurface`** (the Wooden Room) have a `SoundSurface`: sound only, so nothing breaks, slides or bounces differently. The boards know where the stone patches are. *Rage Room > Give Wooden Room Its Sounds* adds them to the built room without a rebuild or a new light bake; building the room does it too.

**Memory:** one-shots stay ADPCM in memory instead of being unpacked when the room loads. All sounds together are about 13 MB (limit 30).

## Where sounds are: headphones and outputs

Every world sound is 3D: it has a place, and Unity works out its loudness and side each frame from where the camera is. Unity alone only knows left and right. On headphones, **Steam Audio** (Valve, 4.8.1) also filters it the way a head and ears do, so ahead and behind differ.

- **What is placed:** the swing, hits, breaks, loops and big landings (`ImpactAudio.Begin`). Small clinks are not, to save time. The room tone and menus have no place.
- **When:** only on headphones and only in stereo (`OutputWatcher`, `HeadphoneSound`). On a speaker the filter would only colour the sound. Loops change over at once; one-shots under way finish as they are.
- **If the library is missing or fails**, headphones get plain stereo and one warning. A sound sent to a filter that isn't there would be silent, so nothing else may set `AudioSource.spatialize`.
- **What we use of it:** two libraries and `SteamAudioPlugin.cs`, which only starts them. Valve's own scripts, reflections and GPU libraries are left out. Settings: bilinear, volume 0.75 (it is up to 4 dB louder otherwise). Project Settings > Audio > Spatializer Plugin must be *Steam Audio Spatializer*.
- **Cost:** 7.7 µs for each voice in each 256-sample buffer, 0.63 ms of a 16.7 ms frame with all 26 voices, measured on one 2.3 GHz server core. The limit is 2 ms on the phone, still to be measured there. If it is too much, `Interpolation = 0` halves it.
- **Known weakness:** the library's head data has up to 5 dB more bass in the far ear, under about 150 Hz. It is right from there up, where ears place sounds.
- **Licence:** Apache 2.0. The licence and its third-party notices ship in `StreamingAssets/Licences/SteamAudio.txt`, and the Credits page names them (`software` in `credits.json`). Keep both.
- **iPhone:** `Build/Editor/IosLibraries.cs` links zlib, which the library needs. `SteamAudioUnityAppController.mm` registers the plugin. An app can have only one such controller class.

**When the output changes** Unity stops every sound. `ImpactAudio.GoOn`, `AmbienceSource` and `CalmSound` start them again: a one-shot where it would have been by now, with its volume, pitch and place; loops and the room tone too; the swing in its next frame. S52 does this ten times with all 26 voices busy.

**What the output is** is one line in the F1 readout and in the log (`[Sound output]`): the kind of output, channels now and at most (from iOS), what Unity says it can do, sample rate, buffer, and whether iOS adds its own spatial effect. The device's own name is never read: it can hold a person's name. "Surround 5.1" is not built. It needs an output that reports 6 channels, and an iPhone has to show us one first.

**In the editor:** tick *Rage Room > Sound > Headphones In Play Mode* to hear it on a PC. *Check Headphone Sound* in the same menu plays noise from four sides, with and without the filter, and logs the level at each ear. `make_direction_page.py` makes `Builds/ListeningPage/headphone_sounds.html`: ten sounds, ahead, behind, left or right, goal 8 of 10.

**Each room's air** is one entry in `RoomSounds.Airs`: its tone, how loud, and its reverb. A room without one fails S55. The Wooden Room's tone is made by `make_room_tones.py` (synthesized, a 12 second loop, 2.1 MB as WAV).

## The calm sound

Settings > Sound > **Calm sound**: Off, Rain (the default), Deep rumble, Wind and stream, Fire and birds, Ocean waves, Piano, Soft hum, Warm pad, Alpha beat. Its volume is the Ambience slider. It plays in the menus and in every room, goes on through a change of room, and takes the place of the room's own tone while it plays (`AmbienceSource` multiplies by `CalmSound.RoomGain`).

- **It follows the play.** `PlayIntensity` is 0 to 1: the most of the streak (12 is full), things broken per second (2.5 is full) and Overdrive (full). `StreakRunner` sets it; nothing else reads it. Harder play closes a low-pass filter from 16 kHz to the sound's own `deepHz` and takes 4 dB off the volume. It can never get louder than at rest, and speed and pitch never change (S59). The pause menu counts as rest.
- **Slow only.** The filter and volume follow with 95% after 5.2 s and 99% after 7.3 s, however the play jumps (S60). One choice blends into another in 5 s at equal power.
- **Alpha beat** is one tone in each ear, 10 Hz apart. Without headphones it is silent, the room's tone is back, and the menu says "Headphones only". A Bluetooth speaker looks like headphones to iOS, so there it plays.
- **Cost:** one voice, up to three for a few seconds while the choice changes: at most 26 + 3 + the room's tone of 32. One low-pass filter for each. Only the chosen loop is in memory (at most about 1.4 MB, Vorbis, loaded in the background). All nine add about 6 MB to the app.
- **Never in the way:** the loudest tenth of a second of each loop is at least 12 dB (K-weighted) under a medium hit 1.5 m away, with the sliders as they come. The script checks this for the quietest pair of weapon and material, and that the end meets the start. Moving the sliders changes it: that is the player's choice.
- **Words:** the menu and the store only say what a sound is. No claims about sleep, stress, focus or health (S67 has the list).

`Tools/ContentGen/audio/make_calm_sounds.py` makes the loops and `calm.json` in `Audio/Calm`; Setup Project fills `Resources/CalmSounds.asset` from them and keeps numbers you change. The piano plays a piece written in that script, on CC0 samples, so nobody else has rights in the tune. `make_calm_page.py` writes `Builds/ListeningPage/calm_sounds.html` with every choice, calm and hard play, and hits to compare with.

| Used in | Source | Licence |
|---|---|---|
| Piano | [VCSL](https://github.com/sgossner/VCSL), Grand Piano, Steinway B, by Versilian Studios | CC0 |
| Wind and stream | [stream](https://freesound.org/people/gluckose/sounds/333987/) by gluckose | CC0 |
| Fire and birds | [birds](https://freesound.org/people/kvgarlic/sounds/156826/) by kvgarlic | CC0 |
| Ocean waves | [oceanwavescrushing.wav](https://freesound.org/people/Luftrum/sounds/48412/) by Luftrum | CC BY 4.0, credited in the game |
| All others | made by the script | CC0 |

The three nature recordings came through [Blanket](https://github.com/rafaelmardojai/blanket) (commit 88127f2), whose `SOUNDS_LICENSING.md` names authors and licences. Freesound's own pages could not be opened from the sandbox. **Before release, open the two CC0 pages once and check that they still say CC0.**

## The sound log and its check

Development builds and the editor write down every sound next to the swings, hits, breaks, landings, vibration and shake it belongs to, for a tester who can't hear. A release build has none of it: the calls are not compiled (S74).

- **Where:** in the editor `Logs/Sound/sound-<date>.csv` (not in Git), on a phone `SoundLogs` in the app's own folder. One file a play session, the newest 20 are kept. The first lines say what each column means.
- **When:** lines stay in a fixed block of memory (16,384) and are written when the app pauses or quits, when the room changes, or while a menu is open and the memory is half full. Recording a line makes no garbage. If the memory ever runs over, the oldest lines go and the report says how many.
- **The check** (`SoundCheck`) runs when Play stops or the app pauses. The report goes to the Console (`[Sound check]`), next to the log as `.txt`, and in one line to the readout, so a phone needs no cable. *Rage Room > Sound > Check Sound Log* does it at any time.
- **PASS, FAIL or NOT TRIED:** what was not played is never called passed. The last lines list the rooms, weapons and materials of the session.
- **It doesn't believe the code it checks:** tip speed is measured again from the weapon's position, the whoosh is read back from the playing voices, and 5d compares hits and background at the real output. S71 puts 15 faults into a good log and each one is found.
- **It only looks:** the same swings give the same sounds and hits to the last digit with and without it (S74).

| Check | Limit |
|---|---|
| 1a whoosh and top speed | 30 ms, one audio buffer included. The rest of the device's queue delays all sounds alike and is reported, not counted. Swings below 30 fps are left out and counted |
| 1b a blow that stops the weapon | softer in that frame (or under 35% of the swing's loudest), under 10% in the next |
| 3a, 3b a hit, its sound, vibration and shake | the same frame number. A second hit on the same thing within 85 ms may be under the first one's sound. Vibrations that wait for the one before (40 ms limit) are counted |
| 3c the 3 biggest pieces | every one that comes down is heard. Those that never do are listed, not counted as missed |
| 3d voices | 26 for effects |
| 4a to 4c places and outputs | nothing further than 30 m; on headphones all but clinks go through the head filter; 0 sounds silent after a change |
| 5a to 5d calm sound | never louder or brighter with harder play, no fade faster than 4 s, one at a time, 12 dB under the middle one of the solid hits |

A new sound that goes through `ImpactAudio` is in the log by itself. To name its material, call `SoundLog.About` just before it. Never do work inside the arguments of a `SoundLog` call: a release build leaves them out too.

The tester's prompt and the listening list for the iPhone are in `Docs/plans/2026-12-25-sound-test-prompt.md`.

## The synthesized sounds (3.2, kept as fall-backs)

The kit comes with **71 sound effects** in `Assets/_Project/Audio/Generated` (58 from 3.2, 9 water sounds, the 2 swing loops and the clock's tick and tock). They're synthesized by `Tools/ContentGen/make_sfx.py` from simple physics: a struck object rings at a few frequencies that die away, a fracture is a short crack of noise, and a shatter is that crack followed by dozens of tiny shard pings. That means:
- **These contain no third-party audio**, so there's nothing to license or credit for them (the recordings above do need credits).
- They're **good stand-ins for playtesting**. For a shipped game, replace the ones players hear most (glass, porcelain, the steel wall) with real recordings.

## Which sound is used where

Files are named `Name_01.wav`, `Name_02.wav`, and so on. Each time a sound plays, one of its files is picked at random (never the same one twice in a row), with a random pitch change of ±6%.

| Sound (number of files) | Used for |
|---|---|
| `Glass_Break` (4), `Glass_Hit` (2), `Glass_Debris` (5) | The **Glass** preset: bottles, the jar, the mirror |
| `Laminated_Crack` (2) | The **Laminated_Glass** preset (the windshield) cracking. Its hits and pieces use the glass sounds, pitched lower |
| `Ceramic_Break` (3), `Ceramic_Hit` (2), `Ceramic_Debris` (4) | The **Ceramic** preset: plates, the mug. Porcelain and terracotta pieces also land with `Ceramic_Debris`, pitched lower |
| `Porcelain_Break` (2), `Porcelain_Hit` (2) | The **Porcelain_Heavy** preset: the toilet |
| `Terracotta_Break` (2), `Terracotta_Hit` (1) | The **Terracotta** preset: the pots |
| `Wood_Break` (3), `Wood_Hit` (3), `Wood_Debris` (3) | The **Wood_Light** and **Wood_Heavy** presets (heavy is pitched lower). Also the plywood walls and ceiling, the furniture, and the bat's knock |
| `Plastic_Break` (2), `Plastic_Hit` (2), `Plastic_Debris` (3) | The **Electronics** preset: the printer, monitor and keyboard |
| `Floor_Thud` (2) | The rubber-mat floor |
| `Metal_Clang` (3) | The steel throwing wall, and the **Metal** preset (trash cans): hits, and a lower clang when a part comes off |
| `Metal_ToolHit` (3) | The crowbar, golf club, sledgehammer and pipe, each pitched to its size (the golf club higher, the sledgehammer lower), the rack's hooks, and Metal pieces landing |
| `Swing_Air_Low` (1), `Swing_Air_Edge` (1) | The swing of a weapon that has no voice of its own, live (see *Swings* above). Loops, made by `Tools/ContentGen/audio/make_swing_loops.py` |
| `Clock_Tick` (2) | The Wooden Room's grandfather clock, once a second from its dial, on the Effects slider. It uses an ordinary impact voice and gives it up to anything louder. Made by `Tools/ContentGen/audio/make_clock_tick.py` |
| `Whoosh` (3) | The swing when the two loops above are missing |
| `Punch` (2) | The low thump under heavy hits (the *Punch Sounds* in the Feel profile) |

**Who sets them up:**
- **Tools → Rage Room → 1. Setup Project** puts these sounds into the material presets (`Assets/_Project/ScriptableObjects/Materials`) and the Feel profile, but only into empty slots, and only once. A slot you emptied on purpose stays empty, and clips you chose are never replaced.
- **2. Create Test Room Scene** gives the room's walls, floor and tools their sounds each time it builds the room.

## Replacing a sound with a real recording
1. Trim the recording so the sound starts right away: any silence at the start makes hits feel late. Keep breaks under about 2 s and debris clinks under 0.5 s.
2. Save it as WAV under the **same name** as the file it replaces (for example `Glass_Break_01.wav`) and copy it over the old one in `Assets/_Project/Audio/Generated`.
3. That's all. Unity re-imports it, and everything that used the old file now plays the new one.

**More variety.** Add `Glass_Break_05.wav` next to the others:
- The next **Create Test Room Scene** adds it to the room's walls, floor and tools.
- Material presets that already have their clips keep them. To add it there, select the preset and drag the new clip into its sound set's *Clips* list.

**Import settings for phones.** Select the clips in the Project window and set:
- *Force To Mono* on: the game plays them as 3D sounds, which are mono anyway.
- *Compression Format* **ADPCM**, which Unity's manual suggests for noisy sounds that play often, such as impacts. The app stores them 3.5× smaller than raw.
- *Load Type* **Decompress On Load**, so nothing is decoded while you smash. It's for short clips like these: in memory they're raw again, so don't use it for music.

**Don't re-run `make_sfx.py` after you replace sounds.** It rewrites every file in `Audio/Generated`, including yours. To keep your recordings safe, put them in a folder of their own and assign them in the Inspector instead.

## Free sounds you can use in a commercial game
- **Sonniss GDC Game Audio Bundles**: free each year. They're royalty-free, commercial use is allowed, and no attribution is needed. Their licence forbids using them to train AI.
- **Freesound.org**: filter the search for the **Creative Commons 0** licence. CC0 sounds need no credit. Other Freesound licences may require credit or forbid commercial use.
- **Record your own.** Breaking things is the point of a rage room, so a session at a real one is a great place to record (wear eye protection). A phone's voice-memo app is enough for a start.

## Mixing
Route `ImpactAudio.output` to an **AudioMixer group with SFX Reverb** (start from the "Room" preset). That's what makes a plywood room boom. `Docs/DESTRUCTION_SYSTEM.md` §7 explains the voice limit, how volume follows the force of a hit, and the limit on debris clinks.

## Regenerating the stand-ins
```
pip install numpy
python Tools/ContentGen/make_sfx.py
```
The output is the same every run. To experiment, change the recipes in the script. Each sound has its own function, such as `glass_break` or `metal_clang`, which holds its frequencies and how fast each one dies away. The glass and ceramic sounds share their ring, set in the `GLASS` and `CERAMIC` constants.
