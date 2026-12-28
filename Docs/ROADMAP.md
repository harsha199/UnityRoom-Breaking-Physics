# Rage Room: Game Plan and Roadmap

*Revised December 2026 for kit v3. Time-sensitive facts were re-checked this month where the sources could be reached; the list at the end says which.*

## 0. The 4.x plan: four playable parts

4.2 is Part 3 of four. Each part is a playable zip with updated docs, a CHANGELOG entry and a play-test checklist (`START_HERE.txt`). The design is `Docs/specs/2026-12-13-realism-upgrade-design.md` (§6.20); Part 1's plan is `Docs/plans/2026-12-13-part1-real-plan.md`.

| Part | Version | Name | What it adds | How to install |
|---|---|---|---|---|
| 1 | 4.0 | Real | The photo-textured 14 × 10 m room with 108 items, glued-piece breaking and blade cuts, 18 weapons with throwing, rolling and picking up, the weapon menu with credits, recorded physics-driven sound, real-world physics checked against a second engine, the safety visor, the champagne tower, the dishwasher, printer, cooler and screens | Clean replace: close Unity, delete `Assets/_Project` and `Assets/Models`, copy in, reopen |
| 2 | 4.1 | Soft | A cloth solver; curtains, the clothesline, ropes and hanging things, the chandelier chain, the punching bag; the bed and bedding, the sofa and ottoman; stuffing; the piñata and its candy | Copy over Part 1 |
| 3a | **4.2** | **Menus** (this one) | The home screen, the redone weapon picker, the pause menu, Settings and graphics levels with Auto, the 30-second tutorial, the damage bill, loading, your own hands holding every weapon and pick-up, reflections on the blades | Copy over Part 2 |
| 3b | 4.2.1 | Challenges | Home screen with Free Smash, Challenges and Score Attack; results and tutorial; the damage bill, combos and receipt; Catapult Challenges (the hall, the slingshot, 20 levels); replays and photo mode; achievements and saved progress; the pause menu and Settings (including the Feel and visor switches that exist only as `FeelSettings` values in 4.0); graphics levels with Auto (`LevelBudgets`; 4.0 always runs at High) | Copy over. Challenges may follow in their own zip (4.2.1) |
| 4 | 4.3 | Dragon | The dragon buddy: eyes, reactions, sounds, drool on the visor, the home screen, petting, apples, outfits, photo-mode poses | Copy over |

**Later, not in this round:** more worlds (an Office, a Kitchen and a Junkyard with a car to smash). Each is a new scene plus a catalogue entry.

**Unverified until you play it** (so the first Unity session should look at these, in this order; `START_HERE.txt` has the checklist): the VisorDrop shader and URP's Opaque Texture; the editor's physics settle of the room and the champagne tower; a stone through a pane of glass; the bowling ball's roll; the dishwasher door's hinge direction; draw calls and frame time on a phone; the recorded sounds' volumes.

## 1. The situation and the decisions it forces

| Fact | What it means for the plan |
|---|---|
| You develop on **Windows** | Everything except the final iOS build happens on your PC. Apple only allows iOS apps to be built with Xcode, which runs on macOS (see §5). |
| You're **new to Unity and C#** | Milestones are small, each with a test you can see. Tuning happens in the Inspector, not in code. The kit ships the hard systems already written, with offline tests that catch a broken change before you open Unity. |
| **Free budget** | Engine, tools, art, audio and fracturing are all free. iOS has one cost you can't avoid: the Apple Developer Program at **US$99/year**. A free cloud-build tier (§5) handles the Mac part. |
| **"Best visuals on iOS"** | Use **URP**. HDRP doesn't run on mobile GPUs. One enclosed room is the ideal case for a phone: the whole GPU budget goes into a single space. |
| **Physics must feel like the real world** | Real sizes and masses, real collision maths, per-material behaviour, and audio driven by impact strength. See `DESTRUCTION_SYSTEM.md`. |

**Scope, honestly.** "Best visuals in the market" plus "real-world destruction" is the work of experienced teams over many months. The way to get there solo is a **vertical slice**: one room that looks great, a handful of objects that break convincingly, and a swing that feels heavy. Every milestone below leaves you with something playable, so you can stop, ship or keep going at any point.

**Test on Android first.** Android builds straight from Windows, at no cost and with no Mac. Make the game fun on an Android phone, then add iOS as the last step.

## 2. Tool choices (all free)

| Need | Choice | Why |
|---|---|---|
| Engine | **Unity 6.3 LTS** | The current LTS, supported until December 2027. 6.0 LTS support ended in October 2026. **6.7 LTS is still in beta** (December 2026): move to it once it's released and the kit's tests pass on it. Avoid non-LTS "Update" releases for a first project. |
| Render pipeline | **URP** (Universal 3D template) | Runs on iPhone and Android. |
| AI assistance | **Claude Code on your PC + MCP for Unity** (CoplayDev, MIT) | Lets Claude read the Console and scenes and edit inside the Editor. Claude Code itself needs a paid Claude plan (Pro or above). |
| Fracturing | **Blender + Cell Fracture extension** | Free. Pre-fractured meshes are far cheaper on a phone than fracturing at runtime. |
| Sound | **Sonniss GDC bundles**, **Freesound (CC0)** | Royalty-free; commercial use is fine. |
| Version control | **GitHub private repo + Git LFS** | 10 GiB of LFS storage and 10 GiB/month of LFS bandwidth free. |
| Automatic checks | **GitHub Actions** (`.github/workflows/verify.yml`) | Runs the kit's offline tests whenever scripts change. |
| iOS build from Windows | **Unity Build Automation** free tier | 100 Mac build minutes a month. |

## 3. One-time setup
Follow `README.md`: install Unity and Git, create the project from the URP template, copy in the kit, run **Tools → Rage Room → 1. Setup Project**, connect Claude Code with MCP for Unity, and create the private repo with LFS.

**About "a separate GitHub account":** a new **private repo** under your current account gives the same privacy with no extra logins, and Claude's GitHub access keeps working. If you want a separate identity (a studio name), use a **free GitHub Organization**. A second personal account means juggling logins on Windows and reconnecting Claude's GitHub link.

## 4. Milestones (each ends with a test you can see)

| # | Milestone | Done when… |
|---|---|---|
| **M0** | Setup: Unity 6.3 LTS + URP project, kit copied in, Setup run, Claude Code ↔ Unity connected, private repo with LFS | Local Claude Code can read your Unity Console. `dotnet run --project Tools/Verification/Tests` passes on your PC. A fresh clone of the repo opens and compiles, and the **Verify scripts** check is green on GitHub. |
| **M1** | Walk and swing: **2. Create Test Room Scene**, then learn the controls | You can walk, wind up, swing, and switch between the weapons (4.0 has 18: keys 1 to 0, the wheel, the rack or the Tab menu). Shots at the floor and at head height both land. |
| **M2** | Feel the physics: play with the stand-ins, tune the material profiles, then tune the hit feel (`Feel.asset`: freeze, shake, flash, slow motion) | A tap tips a bottle over and a full swing shatters it; the bat bounces off the toilet and the sledgehammer breaks it in 2 blows; the windshield only cracks; a full swing snaps the chair's backrest off. Heavy blows *feel* heavy (a short freeze and a jolt), and taps never stutter. (The offline tests check the same things; see `Tools/Verification/README.md`.) |
| **M3** | Sound: 4.0's recorded sounds are already wired in (`Docs/AUDIO.md`). Adjust their volumes by ear, and add an AudioMixer with **SFX Reverb** if you want one | Glass rings and tinkles, porcelain booms, wood snaps. Hard hits sound louder than soft ones. |
| **M4** | Real objects: model or download (CC0) a wine bottle, plate and crate; fracture them in Blender; build them with **3. Build Breakable From Selection** | Real-looking shards replace the boxes, the builder shows no warnings, and the frame rate holds while you smash. |
| **M5** | The room: the test room already has the look (black plywood, wet rubber mats, the steel throwing wall, neon, blacklight, a caged work light, spray paint, haze, the colour grade). Tune its lights by eye, replace its boxes with real models (desk, pegboard rack, pedestals, an anvil), and run **Generate Lighting** | Screenshots look like a real rage room (see §6), and the F1 readout still shows 60 fps on a phone. |
| **M6** | Game loop: menu, session timer, score from destroyed mass and impulse (hook `Breakable.Broken` and `Assembly.PartDetached`), combo, "reset room" (`Breakable.ResetToStart` + `DebrisManager.ClearAll`) | Start → smash → score → restart works. |
| **M7** | Android on a real phone: Build Profiles → Android → Build And Run (USB debugging on) | A steady 60 fps for 10 minutes of smashing, with no overheating slowdown. Check with the Profiler and the F1 readout. (Android phones don't vibrate yet: the kit's vibration is iPhone-only. Plug an Android vibrator into `Haptics.Backend` if you want it while testing.) |
| **M8** | Throwing: pick up mugs and plates and throw them at the steel wall (thrown objects already break correctly) | Thrown mugs shatter on the wall; on the rubber mats they often survive. |
| **M9** | iOS: Apple Developer Program, then Unity Build Automation (or a Mac), then TestFlight | It runs on an iPhone from TestFlight. |

After any change to the scripts, run the offline tests (`Tools/Verification`) before opening Unity, and add a test when you add behaviour. They take about a minute and catch most physics regressions, but they can't judge feel: always play the change too.

## 5. iOS from Windows: the realistic path
1. Make the game **fun on Android** first (M7). It costs nothing.
2. Join the **Apple Developer Program** (US$99/year). It's required for TestFlight and the App Store, and there's no free way around it.
3. **Unity Build Automation** (Unity Cloud → DevOps) builds iOS without you owning a Mac. Its free tier includes **100 Mac build minutes a month**, renewed monthly. If you go over without a payment method on file, building is blocked until the next month. You'll upload a signing certificate and a provisioning profile from your Apple account; borrowing a Mac once makes creating those easiest.
4. Other routes: borrow a Mac for build days, rent a cloud Mac by the hour, or later buy a used Apple Silicon Mac mini.
5. Install the build on your iPhone through **TestFlight**.

⚠️ **Budget bottleneck:** an iOS cloud build takes many minutes, so 100 free minutes is only a handful of builds a month. Debug on Android, and only build iOS when a milestone is ready.

## 6. "Best visuals" on a phone: the URP recipe
The test room (menu 2) already follows this recipe. Use it as the reference when you build your own rooms.
- **Bake the lighting** for the static room (Lightmapping, Mixed lights) so it costs almost nothing at runtime. Add **Light Probes** so moving shards are lit to match the room, plus one **box-projected Reflection Probe** for glass, metal and a wet floor. Make the probe's box a little bigger than the room: with probe blending on, URP fades a probe out towards its box's edges, so a floor right on the edge would reflect nothing.
- **Few realtime lights, short ranges.** URP's Forward renderer lights each object with at most 4 extra lights by default and drops the rest, so split big floors and walls into tiles and keep each light's range short (the test room: 6 lights, at most 4 per tile). One shadowed light at most, and make it a spot (one shadow map; a point light needs six).
- **Post-processing** (turn on *Post Processing* on the camera and add a Global Volume): Bloom for the neon and UV glow, Tonemapping (ACES or Neutral), Color Adjustments and a subtle Vignette. Prefer baked AO over realtime SSAO on mobile.
- **Anti-aliasing:** the test room's camera uses SMAA, which smooths edges without the smearing TAA leaves on fast swings. On iPhone, MSAA 4x in the URP asset is cheaper still, because Apple's GPUs resolve it on chip. Compare both in the Profiler on a device, and use one, not both.
- **Emissive materials + Bloom** give you the brief's neon graffiti, bullseyes and blacklight look. The test room's neon tubes and spray paint do exactly this.
- **Glass:** a few large transparent pieces look great. A cloud of small transparent shards causes heavy overdraw, the classic mobile frame-rate killer. Make small shards opaque and dark with strong specular glints, plus a sparkle particle effect: it reads as glitter and costs far less.
- **Mirrors:** use a reflection probe, not a realtime mirror camera, which renders the room twice.
- **Crack decals:** URP Decal Projector, with the renderer's Decal feature set to the *Screen Space* technique on mobile.
- **Textures:** ASTC compression on iOS, mipmaps on, and sensible sizes (1–2K for hero props, 512 for small debris).

## 7. Bottlenecks to watch as the game grows

| Risk | Why it bites | Built-in mitigation | Your check |
|---|---|---|---|
| Too many live debris bodies | Physics cost grows with awake bodies and contacts | `DebrisManager` budget, freezing when settled, tiny shards as particles | Profiler: physics time stays low while you smash everything; F1 debris count stays at or under budget |
| Big fractured models | Every piece wakes on the same frame | Builder warns above 120 pieces | No hitch when the biggest object breaks |
| Many different breakable models | Pooled copies use memory: up to 6 copies × pieces, per model | *Max Pooled Per Prefab*, *Prewarm* | Memory Profiler as the item list grows; lower the pool size for rare items |
| Deep debris piles | Physics queries must see every piece, or swings miss and heaps stay frozen | Query buffers double when they fill up | Covered by offline tests B08 and D07 (40- and 150-piece piles) |
| Instantiate/Destroy mid-smash | Garbage-collector spikes and stutter | Everything pooled; query buffers reused | No GC spikes in the Profiler while smashing |
| Collider cooking at runtime | A 10–100 ms hitch on the first break | Prebake Collision Meshes on; scale 1; prewarmed pools | The first smash on a device is smooth |
| Transparent overdraw (glass) | Phones run out of GPU fill rate | Opaque small shards; capped particle effects | GPU frame time when the screen is full of shards |
| Realtime lights | Forward lights each object with at most 4 extra lights and drops the rest, so a light vanishes from part of a wall | Room tiles; short ranges; offline test L02 | Seams between tiles after you add or move a light |
| Impact flashes | Up to 3 extra realtime lights for a few frames | *Max Lights* on the Impact Flash; no shadows | Tiles flickering when you hit things (lower *Max Lights*, or use Forward+) |
| Audio voice explosion | CPU cost and a muddy mix | 20-voice cap, voice stealing, debris clink limit | Audio stays clear when a shelf of glass breaks |
| Pooled sets grow with distinct breakables (4.0) | Each item prepares pooled broken copies (`LevelBudgets.PooledSetsPerPrefab`, 8 to 24 by graphics level), so memory and prewarm time grow with the number of different items, not with how many are on screen | Pools are per prefab and prewarmed a couple per frame; the W15 budget test caps breakables at 200 and the room at 600,000 triangles | Memory Profiler and load time as the item list grows; lower the pool size for rare items, or prewarm on demand per room |
| Sleeping-body wake and editor settle (4.0) | Waking everything resting on a broken thing, and the editor's settle after building the room, grow with how much is stacked in the room | Stacks are built asleep (`Stacked`); the settle runs in the editor, once, in fixed 1/120 s steps | The Profiler when the champagne tower or a shelf of stock falls; the time **Create Test Room Scene** takes as the layout grows |
| Loop voices are few (4.0) | Only 6 loop voices serve rolling, sliding, hissing screens and the leaking bottle | A screen's hiss is held only within 4 m; rolling things share what is left | No missing roll sounds when many monitors fail at once |
| Duplicated textures (4.0) | Each item folder has its own copy of a shared texture (about 250 MB on an iPhone with the room's 108 items) | Items under 0.5 m are capped at 1024 px on phones (W15 checks 300 MB) | App size and texture memory as the item list grows; share the common ones through one folder |
| Query buffers (4.0) | The extinguisher's and the swing's overlap buffers can fill in a deep pile and silently drop hits | They grow when full, up to 1024 for the extinguisher | A spray that misses paper behind a champagne tower (regression test R12) |
| Thermal throttling | Phones slow down after a few minutes | 60 fps cap (not 120) | Run 10+ minutes on a device and watch the frame rate |
| App size | Large downloads lose players | Ship only the clips you use; compress audio (Vorbis) | The build size report |
| Git LFS quota | 10 GiB free storage and bandwidth | Don't commit raw sound libraries; the CI check doesn't download LFS files | GitHub → Settings → Billing → LFS usage |
| GitHub Actions minutes | Private repos get a monthly allowance (about 2,000 Linux minutes on GitHub Free) | The check runs only when scripts or the harness change, and takes a few minutes | GitHub → Settings → Billing → Actions usage |
| Free cloud build minutes | 100 Mac minutes a month go quickly | Develop on Android | Unity Cloud dashboard |

## Sources
Checked in December 2026:
- Unity 6.7 LTS still in beta: [Unity Discussions: 6.7 LTS beta](https://discussions.unity.com/t/6-7-lts-beta-sweepstakes-your-chance-to-win-a-gpu-switch-or-unity-swag/1736728) · [Which Unity version to use (makaka.org)](https://makaka.org/unity-tutorials/best-version) · [Unity (game engine), Wikipedia](https://en.wikipedia.org/wiki/Unity_(game_engine))
- Unity 6.0 LTS end of support: [Lightning Studio blog](https://lightning-studio.org/blog/unity-6-0-lts-end-of-support-upgrade-path/)
- Unity Build Automation free tier and Mac minutes: [Unity docs: pricing and usage](https://docs.unity.com/en-us/build-automation/pricing-and-usage) · [Understanding Unity DevOps charges](https://support.unity.com/hc/en-us/articles/34748492914964-Understanding-Unity-DevOps-charges) · [Unity pricing updates](https://unity.com/en/products/pricing-updates) · [Unity Discussions: 100 free Mac minutes every month](https://discussions.unity.com/t/is-mac-build-100-free-minutes-for-unity-build-after-q1-of-2026-every-month-or-only-once/1696004)
- GitHub LFS free quota: [GitHub docs: Git LFS billing](https://docs.github.com/en/billing/concepts/product-billing/git-lfs)
- GitHub Actions allowance: [GitHub docs: how Actions use is measured](https://docs.github.com/en/billing/concepts/product-billing/github-actions) · [GitHub changelog: Actions pricing update](https://github.blog/changelog/2025-12-16-coming-soon-simpler-pricing-and-a-better-experience-for-github-actions/). Third-party posts say the Free allowance became a dollar amount (about the same 2,000 Linux minutes) in late 2026; check your billing page.
- MCP for Unity: [CoplayDev/unity-mcp](https://github.com/CoplayDev/unity-mcp) · [install guide](https://coplaydev.github.io/unity-mcp/getting-started/install)
- Claude Code on Windows: [Claude Code setup](https://code.claude.com/docs/en/setup)
- uv (needed by MCP for Unity): [uv installation](https://docs.astral.sh/uv/getting-started/installation/)
- .NET SDK for the offline tests: [.NET 10 download](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- Blender Cell Fracture extension (compatibility 4.2 LTS and newer, offered as-is): [extensions.blender.org](https://extensions.blender.org/add-ons/cell-fracture/)

Checked in November 2026 (some unity.com pages couldn't be reached again from the build environment this month):
- Unity 6.3 LTS support window: https://unity.com/releases/unity-6/support · https://unity.com/blog/unity-6-3-lts-is-now-available
- Building for iOS requires macOS/Xcode or Unity Build Automation: https://docs.unity.com/en-us/engine/6000.5/manual/platform-specific/iphone/getting-started/ios-environment-setup
- URP as the focus of Unity's fidelity work: https://discussions.unity.com/t/render-pipelines-strategy-for-2026/1710004/388
- Sonniss GDC 2026 bundle: https://rekkerd.org/sonniss-releases-gdc-2026-game-audio-bundle/
