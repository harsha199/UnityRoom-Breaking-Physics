# Room downloads: ship the Wooden Room, download the Neon Room

Status: PLAN ONLY. No code, settings, hosting or accounts yet. Work starts when the owner says go.

**In short.** The idea is right, and it saves a lot. The Neon Room alone is **288 of the app's 455 MB**. Without it the app is about **166 MB**. One thing comes first: the Neon Room carries the same pictures many times over. Removing those copies saves 87 MB with no change to how anything looks.

## 1. What the app weighs

### How it was measured

I read the iPhone export behind the last full build (`ios.zip` on the `ios-export` release, 24 December, 20:19 UTC) and opened every file inside it. Unity stores a list of what each room needs, so shared and room-only content can be told apart exactly. File sizes alone would mislead: Unity puts everything both rooms use into the first room's file.

- **Installed** = the space it takes on the phone. **Download** = compressed, as in the `.ipa`. 1 MB = 1,000,000 bytes.
- The PC's own logs were not read (access to those folders was refused). They are not needed for this.

### Who owns what

| Part | Installed | Download | Share of download |
|---|---|---|---|
| **Neon Room only** | 423 MB | 288 MB | 63% |
| **Wooden Room only** | 79 MB | 50 MB | 11% |
| **Used by both rooms** (weapons, hands, sounds, effects, shaders) | 83 MB | 61 MB | 13% |
| Menu, and what Unity always packs | 20 MB | 6 MB | 1% |
| Engine, game code, Unity's own data | 16 MB + code | about 50 MB | 11% |
| **Whole app** | 622 MB + code | **455 MB** | 100% |

The first four rows are measured. The 50 MB is the `.ipa` minus the rest; the menu-only trial build (60 MB) agrees with it. Installed code is my estimate: 100 to 150 MB. To get it exactly, list the `.ipa` contents at the end of `ios.yml` (phase 1 adds this).

| By kind | Installed | Download |
|---|---|---|
| Pictures (textures) | 479 MB | 339 MB |
| Meshes | 91 MB | 48 MB |
| Shaders | 10 MB | 7 MB |
| Sound | 7 MB | 6 MB |

**Sound is not the problem.** Sound phases 3 and 4 came after this build. They add an estimated 1 to 3 MB of sound, and Steam Audio's iPhone library is 7.4 MB before Unity trims it.

### What each step would save

| Step | App download | App installed (without code) | Loses quality? |
|---|---|---|---|
| Today | 455 MB | 622 MB | |
| Share the 61 repeated pictures | 368 MB | 500 MB | No, they are identical files |
| **Neon Room as a download** | **166 MB** | **198 MB** | No |
| Both | about 162 MB | about 193 MB | No |
| Both, and the largest pictures (2048) halved to 1024 | about 130 MB | about 150 MB | A little, close up |

The first two savings are measured. The rows with "about" are estimates.

- **The repeats:** the oak wood picture is in the app 10 times, black paint 9 times. Each item folder has its own copy. 115 of the 122 MB sits in the Neon Room.
- **Halving the 2048 pictures** also takes about 95 MB off the Neon Room's download (estimate). Stronger compression (ASTC 8x8 instead of today's 6x6) gives about the same. Don't do both.
- **Mesh compression:** perhaps 15 to 25 MB of download (estimate). It moves corners slightly, so it needs a look at the cracks between glued pieces. Not in this plan.
- **Someone who downloads both rooms** still fetches about 380 MB in total. For them only the shared and smaller pictures help.
- **A bonus from packs (section 3):** they stay compressed on the phone. The app would take about 135 MB instead of 193 MB, and its download grows by about 8 MB (estimate).

After the repeats are gone, the Neon Room's download is about **217 MB** (measured by compressing its real content the way Unity would, without the container).

## 2. Ways to deliver a room

| | Unity Addressables, our own host | Apple On-Demand Resources | Apple Background Assets |
|---|---|---|---|
| Status, December 2026 | Current. 2.x is released for Unity 6.3 | **Deprecated from iOS 27.** From early 2027 Apple refuses it in new apps | Current, Apple's replacement |
| Works with a free Apple ID and Sideloadly | **Yes**, it is a normal HTTPS download | No | Apple's hosting: no. Own hosting: unconfirmed, it needs an app extension and an App Group |
| Needs the US$99 account | No | Yes | Yes for Apple's hosting |
| Oldest iPhone system | Our current one, iOS 15 | Any | Apple hosting: iOS 26 |
| Hosting | We find it | Apple | Apple, 200 GB included |
| Continues while the app is closed | No | Yes | Yes |
| Android later | Yes | No | No |

On-Demand Resources is out. Background Assets is good, but it can't be tested the way you install today. Apple has a free Unity plug-in for it (needs Xcode 27), so it stays open for later.

## 3. Recommendation

**Unity Addressables packs the rooms. A small downloader of our own fetches the files. The host is a setting.** If you join Apple's program later, only the place the files come from changes, not the rooms or the menus.

Why our own downloader: Addressables can download by itself, but I found no documented way to cancel or to continue a half-finished file, and a developer reports a stuck download that could not be stopped. Ours is small and can be tested in the sandbox against a pretend server.

### The packs

- **Base** (in the app): weapons, hands, sounds, effects, shaders.
- **Wooden Room** (in the app) and **Neon Room** (download). Each uses Base, so nothing is stored twice.
- Base and the Wooden Room must be packs too, even though they ship inside. Content built the ordinary way can't be shared with a pack: the Neon Room would bring its own copy of everything shared, 64 MB more.
- A room is split into files of 10 to 25 MB, so a bad file costs little. Each file's name contains a fingerprint of its contents.
- A new room later is a new pack and a new entry in `worlds.json`.

### Versions

- **Each app version carries the exact list of files it needs**: name, size and SHA-256. An app can never load a room made for another version, so code and room always match.
- Files on the host are **never changed or replaced**, only added. Old app versions keep working.
- After an app update the phone keeps every file whose fingerprint is unchanged and offers the rest as an update, with its size.
- **The cost:** fixing a room needs a new app version. That is fine for now, because new rooms usually bring new code too, and Apple does not allow downloading code.
- **Bottleneck:** a new Unity version, or a change to a widely used script, can change every file, so everyone downloads the room again. Group such changes into one release.

### When things go wrong

| Case | What happens |
|---|---|
| No network | The card says "No connection". Rooms already on the phone still work |
| Connection drops | Three retries, then paused. "Continue" picks up inside the file |
| App goes to the background | The download pauses and continues on return. The screen stays awake while downloading |
| Not enough space | Checked before starting: size + 200 MB. "Free up 310 MB first" |
| Cancel | Stops at once and deletes the partial files |
| Damaged file | The SHA-256 doesn't match: fetched once more, then an error. It is never opened |
| App closed mid-way | Finished files stay. The room counts as installed only when all are checked |
| Delete a room | From its card or Settings, after a question. Base and the Wooden Room can't be deleted |
| Host gone | The app knows a second address and tries it |

Files live in the app's own folder, marked "don't back up", so they don't fill the player's iCloud.

### Technical traps

- **Unity removes code it thinks is unused.** With the Neon Room outside the app, scripts only it uses could be dropped and it would fail only on the phone. Rooms are built first, then the app, in one step, with the keep-list Addressables makes. Phase 2 proves it on an iPhone.
- **Shaders:** lightmap and fog options are now picked automatically from the scenes in the app (`GraphicsSettings.asset`). The Neon Room's kind must be switched on by hand, or its baked light may be wrong.
- **`Resources` folder:** `MaterialSounds` and `SoftSounds` live there and are packed separately from Base. They move into Base, or their sounds are stored twice.
- **Tests** load rooms by scene name. Both rooms stay in Unity's scene list; only the export leaves the Neon Room out.

### What the player sees

Red HUD style, in the home screen's existing card. No text contains the forbidden word (test W06).

- **First launch:** the Wooden Room is first and starts straight away. No download, no question.
- **Neon Room card:** its picture, a small arrow and "Download, 217 MB". A tap asks "Download the Neon Room? 217 MB. Wi-Fi is best." with **Download** and **Not now**.
- **During:** a red bar, "84 of 217 MB", **Cancel**. Other menus and the Wooden Room keep working.
- **After:** the button plays the room. The card has **Delete, frees 217 MB**.
- **The 30-second tutorial exists only in the Neon Room.** New players would never see it, so the Wooden Room needs its own.

### Apple's rules

- 2.5.2: no downloaded code. Packs hold only pictures, meshes, sounds and settings.
- 4.2.3: show the size and ask before a download needed at first launch. We need none, and ask anyway.
- 3.1.1: if a room is ever sold, it must be through Apple's in-app purchase.
- The free-space check must be declared in the app's privacy file (reason E174.1).

## 4. Hosting

The code repository is private, so its files can't be downloaded without a key, and a key must never be put in the app. **The room files must be public.** That adds little risk, since anyone can already take them out of the app. The models are CC0. Scripts, tests and source art stay private.

| Host | Free | Limits | Cost of 10,000 Neon downloads (2.2 TB) |
|---|---|---|---|
| **GitHub Releases, separate public repository** | Yes, no card | 2 GB per file, no stated limit on traffic. Not meant as a game host, so GitHub could object if it gets big | $0 |
| **Cloudflare R2** | 10 GB stored, 10 million reads a month, traffic free | The free test address is slowed down. Real use needs a web address of your own, roughly $10 a year | $0 plus the address |
| Unity Cloud Content Delivery | 50 GB a month, **about 230 downloads** | $0.08 per GB after that; a card on file | about $170 |
| Apple | 200 GB with the $99 account | iOS 26 and newer | $0 |

**Bottleneck:** with GitHub the first real limit is their goodwill, not a number. Move to R2 before a public launch.

## 5. Phases

Each phase stands alone and can be the last. Every "sandbox" test joins the offline tests.

**Phase 1. Shrink without a visible change.** Point the items at one shared copy of each repeated picture. Add the measuring script and a size report to the iPhone build.
- Sandbox: a test fails if two identical pictures over 100 KB go into the app.
- PC: before and after pictures of both rooms are the same.
- **Done when** the `.ipa` is under 375 MB (plus what sound phases 3 and 4 added).
- Files: `Scripts/Editor/ItemBuilder.cs`, `Editor/WeaponBuilder.cs`, materials in `Assets/Models`, new `Tools/AppSize/`, `.github/workflows/ios.yml`.

**Phase 2. Packs, still all inside the app.** Add Addressables 2.x. Make Base, Wooden and Neon packs. Nothing downloads yet, so a problem here is a packing problem.
- Sandbox: every room in `worlds.json` belongs to a pack; no picture is in two packs.
- PC: Unity's duplicate check finds nothing over 1 MB; the full test suite passes.
- iPhone: both rooms look, sound and break as before, including the baked light.
- **Done when** both rooms play from packs on the iPhone.
- **Also check:** change one sound in Base, rebuild, and the Neon Room's file names stay the same. If they don't, every update costs players the whole room.
- Files: `Packages/manifest.json`, `Assets/AddressableAssetsData/`, `Build/Editor/IosExport.cs`, new `Build/Editor/RoomPacks.cs`, `UI/SceneLoader.cs`, `Audio/MaterialSounds.cs`, `Audio/SoftSounds.cs`, `ProjectSettings/GraphicsSettings.asset`, `ios.yml` (it checks for three levels).

**Phase 3. The downloader.** Plain C# with no screen.
- Sandbox, against a pretend server: a full download; a drop at 50% continues from there; cancel leaves nothing; one wrong byte is caught; a full disk stops it before it starts; an app update fetches only changed files; delete frees everything; two taps start one download.
- PC: a download from a small web server on the same PC.
- **Done when** all of these pass.
- Files: new `Scripts/Rooms/` (`RoomManifest`, `RoomStore`, `RoomDownloader`), new `Plugins/iOS/RageRoomDisk.mm` (free space), new `Tests_AY_RoomDownloads.cs`.

**Phase 4. The menus and the first launch.** Wooden first, the Neon card's states, delete in Settings, a tutorial in the Wooden Room.
- Sandbox: every state shows the right text and buttons; W06 passes; a fresh install never touches the network.
- PC: pictures of every state for you to approve.
- **Done when** you approve the pictures and a new player gets the tutorial.
- Files: `UI/HomeScreen.cs`, `UI/WorldCard.cs`, `UI/SettingsScreen.cs`, `Game/WorldCatalog.cs`, `Editor/HomeSceneBuilder.cs`, `Data/Worlds/worlds.json`, `Rooms/Wooden/Editor/WoodenRoomBuilder.cs`, tests AC.

**Phase 5. Go live.** Create the public repository, publish the Neon Room, and take it out of the app. The publish script only adds files, then downloads each one back and checks it.
- iPhone: install, play Wooden in flight mode, download Neon, cancel once, switch flight mode on half way, continue, play, delete, download again. Then install a newer app version over it: only changed files are fetched.
- **Done when** all of that works and the `.ipa` is under 180 MB.
- Files: new `Tools/Rooms/publish.ps1`, `IosExport.cs`, `ios.yml`, `Docs/ROADMAP.md`, `CHANGELOG.md`.

**Later, before the App Store:** move to R2 or Apple's hosting, add the privacy file entry, and allow new room files without an app update if you need it.

## 6. Your decisions

1. **Go ahead, starting with phase 1?** I recommend yes. It makes the app 87 MB smaller for everyone and the Neon download 28% smaller.
2. **Halve the largest pictures on iPhone?** I recommend yes for Neon Room items, no for weapons, which you see up close. You would compare pictures before it stays.
3. **Where to host?** I recommend a public GitHub repository now, then Cloudflare R2 before a public launch. Create it under a free GitHub organisation: the address contains the account's name, and yours would otherwise be visible.
4. **Is it fine that a room fix needs a new app version?** I recommend yes for now. It rules out a whole class of crashes.

## 7. What is still uncertain

- Whether a free Apple ID can use App Groups (only matters for Background Assets with our own host).
- The exact Addressables version. Unity's list for 6.3 showed 2.9.1 on one page and 2.10.3 on another. Phase 2 takes the newest 2.x that Unity's Package Manager offers.
- Unity's, Cloudflare's and GitHub's pages could only be read through search results from here. Prices need one direct look before an account is made.
- The code-removal, shader and pack-sharing points come from how Unity generally works. Phase 2 tests each one.

## Sources

Checked 25 December 2026.
- Apple: [On-Demand Resources limits and end date](https://developer.apple.com/help/app-store-connect/reference/on-demand-resources-size-limits/), [Background Assets and Apple hosting](https://developer.apple.com/videos/play/wwdc2025/325), [Background Assets in Unity](https://developer.apple.com/videos/play/wwdc2026/378), [Apple's Unity plug-ins](https://github.com/apple/unityplugins), [App Review Guidelines](https://developer.apple.com/app-store/review/guidelines/), [free and paid accounts](https://developer.apple.com/support/compare-memberships/)
- Unity: [Addressables for 6.3](https://docs.unity3d.com/6000.3/Documentation/Manual/com.unity.addressables.html), [avoiding duplicated content](https://docs.unity.com/en-us/engine/6000.5/manual/assets-and-media/assets-managing-runtime/assets-avoid-duplication), [report of a stuck download](https://discussions.unity.com/t/addressables-1-21-21-download-gets-stuck-randomly/1573822), [privacy file and AssetBundles](https://docs.unity3d.com/Manual/apple-privacy-manifest-policy.html), [Content Delivery prices](https://unity.com/products/gaming-services/pricing)
- Hosting: [R2 prices](https://developers.cloudflare.com/r2/pricing/), [R2 public addresses](https://developers.cloudflare.com/r2/buckets/public-buckets/), [GitHub Releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)
