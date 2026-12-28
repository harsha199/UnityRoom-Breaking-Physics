using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Tools > Rage Room > 2. Create Test Room Scene
    ///
    /// Builds a playable rage room: real-size, real-mass stand-ins for wine and beer bottles, a mason jar, plates,
    /// a mug, terracotta pots, pine crates, an office desk with printer, monitor and keyboard, a porcelain toilet,
    /// a wall mirror, a laminated windshield and a jointed wooden chair, plus a bat, crowbar, golf club,
    /// sledgehammer and steel pipe on a wall rack. Stand-ins break into box-shaped pieces; swap in Blender Cell
    /// Fracture models (Tools > Rage Room > 3) for the real look.
    ///
    /// The room is dressed neon noir (NeonRoom builds it, RoomLook makes its assets): black plywood walls, wet black
    /// rubber mats, a battered steel throwing wall, neon as the light (red by the steel wall, blue over the glassware),
    /// a caged work light, spray paint, haze and a colour grade. Its materials, grade and lighting setup are assets in
    /// Assets/_Project/Generated/Room: edit them freely, the builder only makes what's missing.
    /// </summary>
    public static partial class TestRoomBuilder
    {
        const string Generated = RageRoomSetup.Root + "/Generated";
        public const string ScenePath = RageRoomSetup.Root + "/Scenes/RageRoom_Test.unity";

        /// <summary>When true (a tool driving the editor), the closing message goes to the Console instead of a dialog.</summary>
        public static bool Quiet;

        [MenuItem("Tools/Rage Room/2. Create Test Room Scene", false, 2)]
        public static void CreateTestRoom()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            RageRoomSetup.SetupProject(false);
            RageRoomSetup.EnsureFolder(Generated + "/Fractured");
            RageRoomSetup.EnsureFolder(RageRoomSetup.Root + "/Scenes");
            HomeSceneBuilder.Build(); // the main menu first: the room is the scene left open when this ends
            Random.InitState(1234); // the same fracture patterns every time

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- Materials (made once in Assets/_Project/Generated/Room; yours to edit) -------------
            Material plywood = RoomLook.Get(RoomLook.Plywood);
            Material rubber = RoomLook.Get(RoomLook.Rubber);
            Material floorPatches = RoomLook.Get(RoomLook.FloorPatches);
            Material steel = RoomLook.Get(RoomLook.Steel);
            Material stainedWood = RoomLook.Get(RoomLook.StainedWood);
            Material toolSteel = RoomLook.Get(RoomLook.ToolSteel);
            Material lampGlobe = RoomLook.Get(RoomLook.LampGlobe);

            // Glass cracks with a spiderweb where it was hit (plain glass: the glass floor, panes, bottles; laminated:
            // windshields). Markers this kit made before (v2's, and v3's glowing placeholder quad) are swapped for it;
            // a marker of your own is kept.
            GameObject spider = CrackMarker(RoomLook.Get(RoomLook.CrackLines));
            foreach (string name in new[] { DefaultContent.Glass, DefaultContent.TemperedGlass, DefaultContent.LaminatedGlass })
            {
                BreakableMaterialProfile glass = DefaultContent.Profile(name);
                if (glass == null) continue;
                string had = glass.crackDecalPrefab == null ? null : AssetDatabase.GetAssetPath(glass.crackDecalPrefab);
                if (had == null || had == OldCrackMarkerPath || had == PlaceholderCrackMarkerPath)
                {
                    glass.crackDecalPrefab = spider;
                    EditorUtility.SetDirty(glass);
                }
            }

            // What a damaging hit leaves on everything else: a dent in metal, split wood, a scuff (MarkPool).
            SetMarks(MarkMarker("Dent", RoomLook.MarkDent, 0.12f), DefaultContent.Metal, DefaultContent.SheetMetal);
            SetMarks(MarkMarker("Splinter", RoomLook.MarkSplinter, 0.16f), DefaultContent.WoodLight, DefaultContent.WoodHeavy);
            SetMarks(MarkMarker("Scuff", RoomLook.MarkScuff, 0.11f), DefaultContent.Electronics, DefaultContent.Plastic, DefaultContent.Cardboard,
                DefaultContent.Ceramic, DefaultContent.PorcelainHeavy, DefaultContent.Terracotta, DefaultContent.Stone, DefaultContent.Polycarbonate);

            // ---- Room shell: 14 x 10 m, 3 m tall (inside faces at x = +/-7, z = +/-5, y = 0 and 3) ----------------
            // The floor is hard as concrete (it looks like patches of 15 floors: TestRoomBuilder.Floor.cs): what falls on it breaks, as it would in the real world. The only rubber is the gym
            // mat in front of the weapon rack.
            Transform env = new GameObject("Environment").transform;
            GameObject floor = Shell("Floor (concrete)", env, new Vector3(0f, -0.1f, 0f), new Vector3(14.4f, 0.2f, 10.4f), Vector3.up,
                floorPatches, 1f, Sound("Floor_Thud", 0.9f, 1f), 15f, RealMaterial.Concrete);
            floor.GetComponent<Collider>().sharedMaterial =
                DefaultContent.EnsurePhysicsMaterial("Concrete_Floor", 0.7f, 0.1f, PhysicsMaterialCombine.Average);
            LayFloorPatches(floor, FloorSeed);
            GameObject mat = Box("Gym Mat (rubber)", env, GymMatCentre, GymMatSize, rubber, 0.3f, Sound("Floor_Thud", 0.9f, 1f), 15f,
                real: RealMaterial.Leather); // the table has no rubber: a sand-filled, damping material is the nearest
            mat.GetComponent<Collider>().sharedMaterial =
                DefaultContent.EnsurePhysicsMaterial(DefaultContent.RubberMat, 0.9f, 0.02f, PhysicsMaterialCombine.Minimum);
            GameObject throwingWall = Shell("Steel Throwing Wall", env, new Vector3(0f, 1.5f, 4.95f), new Vector3(5f, 3f, 0.1f), Vector3.back,
                steel, 1f, Sound("Metal_Clang", 1f, 1f), 20f, RealMaterial.Steel);
            throwingWall.GetComponent<Collider>().sharedMaterial =
                DefaultContent.EnsurePhysicsMaterial(DefaultContent.Steel, 0.4f, 0.15f, PhysicsMaterialCombine.Average);
            Shell("Plywood Wall North", env, new Vector3(0f, 1.5f, 5.1f), new Vector3(14.4f, 3f, 0.2f), Vector3.back, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood);
            Shell("Plywood Wall South", env, new Vector3(0f, 1.5f, -5.1f), new Vector3(14.4f, 3f, 0.2f), Vector3.forward, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood);
            // The east wall has a 3.5 m opening (z -1.5 to 2, 2.4 m high) into the garage bay, where the SUV is.
            Shell("Plywood Wall East", env, new Vector3(7.1f, 1.5f, 3.6f), new Vector3(0.2f, 3f, 3.2f), Vector3.left, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood);
            Shell("Plywood Wall East (south)", env, new Vector3(7.1f, 1.5f, -3.6f), new Vector3(0.2f, 3f, 3.2f), Vector3.left, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood);
            Shell("Plywood Wall East (over the garage)", env, new Vector3(7.1f, 2.7f, 0f), new Vector3(0.2f, 0.6f, 4f), Vector3.left, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood);
            Garage(env, floorPatches, plywood, steel);
            Shell("Plywood Wall West", env, new Vector3(-7.1f, 1.5f, 0f), new Vector3(0.2f, 3f, 10.4f), Vector3.right, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood);
            Shell("Ceiling", env, new Vector3(0f, 3.1f, 0f), new Vector3(14.4f, 0.2f, 10.4f), Vector3.down, plywood, 0.7f, Sound("Wood_Hit", 0.9f, 0.68f), 15f, RealMaterial.Plywood); // keeps flying debris in the room

            // The wading pool in the middle of the room (4.3).
            WaterBody water = Pool(env, steel);

            // Neon (the room's light), the caged work light, spray paint and dust in the air.
            NeonRoom.Fixtures(env);
            NeonRoom.Acoustics(env);

            // ---- The things in it: the room layout (Assets/_Project/Data/Rooms/NeonRoom.layout.json) --------------
            Transform props = new GameObject("Smash Zone").transform;
            string layoutReport;
            Vector3 startPosition = new Vector3(0f, 0f, -3.5f);
            float startYaw = 0f;
            if (RoomLayout.TryLoad(out RoomLayout layout, out string layoutError))
            {
                layoutReport = PlaceLayout(layout, props, lampGlobe, out _);
                startPosition = layout.start.position;
                startYaw = layout.start.yaw;
            }
            else
            {
                Debug.LogError("Rage Room: the room layout could not be read, so the room is empty: " + layoutError);
                layoutReport = "The room layout could not be read, so the room is empty: " + layoutError + "\n\n";
            }

            // ---- The arsenal, and its rack on the east wall: three rows of six ----------------------------------
            WeaponDef[] arsenalDefs = WeaponBuilder.EnsureAll(out List<string> weaponProblems);
            foreach (string problem in weaponProblems) Debug.LogError("Rage Room: a weapon could not be built: " + problem);
            MakeRack(env, arsenalDefs, stainedWood, toolSteel);

            // ---- Player, weapons, systems and UI (shared with every room) ------------------------------------
            AddPlayerAndUi(startPosition, startYaw, arsenalDefs, water,
                (player, view, arsenal) => BuildTutorial(player, view, arsenal, plywood));

            // Last, once everything is in place: light probes, fog, the colour grade, and the reflections (baked now).
            NeonRoom.FinishLighting(env);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            bool baking = RoomBake.Start(); // 4.3: the room's light is baked now, in the background

            if (Quiet) { Debug.LogWarning("Test room created: " + ScenePath + "\n" + layoutReport); return; }
            EditorUtility.DisplayDialog("Rage Room",
                "Test room created: " + ScenePath + "\n\n" + layoutReport +
                "Press Play, then click in the Game view to capture the mouse.\n" +
                "- WASD to walk, mouse to look\n" +
                "- Aim with the dot. Hold the left mouse button to wind up, release to swing\n" +
                "- 1-5 switch weapons (or look at the wall rack and press E)\n" +
                "- Esc releases the mouse, F1 hides the readout\n\n" +
                "Try: tap a bottle gently (it gets knocked over), then wind up fully (it shatters). " +
                "Hit the toilet with the bat (it bounces off), then with the sledgehammer.\n\n" +
                (baking ? "The lighting is baking now (the bar at the bottom right of Unity, a few minutes). You can play meanwhile; " +
                          "it looks its best once that bar is gone."
                        : "The lighting could not start baking: Tools > Rage Room > Bake Lighting."), "Let's smash");
        }

        /// <summary>
        /// The player, both hands, every weapon, the game systems and all the menus: the same in every room, so a fix
        /// to how the game plays is made once. <paramref name="water"/> is null in a dry room.
        /// </summary>
        static void AddPlayerAndUi(Vector3 startPosition, float startYaw, WeaponDef[] arsenalDefs, WaterBody water,
            System.Action<Transform, Transform, Arsenal> tutorial)
        {
            // ---- Player -------------------------------------------------------------------------
            var player = new GameObject("Player");
            player.transform.position = startPosition + Vector3.up * 0.02f;
            player.transform.rotation = Quaternion.Euler(0f, startYaw, 0f);
            var body = player.AddComponent<CharacterController>();
            body.height = 1.8f;
            body.radius = 0.3f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.stepOffset = 0.3f;
            var controller = player.AddComponent<PlayerController>();
            if (water != null)
            {
                var wading = player.AddComponent<Wading>();
                wading.water = water;
                wading.player = controller;
                wading.stepSounds = Sound("Water_Step", 0.7f, 1f);
                wading.printMaterial = RoomLook.Get(RoomLook.WetPrint);
            }

            Transform pivot = new GameObject("Camera Pivot").transform;
            pivot.SetParent(player.transform, false);
            pivot.localPosition = new Vector3(0f, 1.62f, 0f);
            // Impact jolts go on their own node between the look pivot and the camera, so they never fight the aim.
            Transform shakeNode = new GameObject("Camera Shake").transform;
            shakeNode.SetParent(pivot, false);
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.SetParent(shakeNode, false);
            var cam = cameraObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f; // so the weapon in your hand isn't clipped
            cam.fieldOfView = 70f;
            NeonRoom.SetUpCamera(cam); // HDR, post-processing, smooth edges
            cameraObject.AddComponent<AudioListener>();
            AddVisor(cameraObject, cam);
            var impulse = shakeNode.gameObject.AddComponent<CameraImpulse>();
            impulse.targetCamera = cam;

            Transform hand = new GameObject("Hand Pivot").transform;
            hand.SetParent(cameraObject.transform, false);
            hand.localPosition = new Vector3(0.22f, -0.32f, 0.22f);
            var swing = hand.gameObject.AddComponent<SwingController>();
            swing.aimCamera = cam;
            var arsenal = player.AddComponent<Arsenal>();
            arsenal.swing = swing;
            arsenal.weapons = arsenalDefs;
            arsenal.hands = new MeleeWeapon[arsenalDefs.Length];
            var swung = new List<MeleeWeapon>();
            for (int i = 0; i < arsenalDefs.Length; i++)
            {
                WeaponCatalog.Entry entry = WeaponCatalog.Find(arsenalDefs[i].id);
                if (entry == null || !entry.Swung) continue;
                MeleeWeapon weapon = WeaponBuilder.BuildHand(hand, entry, arsenalDefs[i], out string problem);
                if (weapon == null) { Debug.LogError($"Rage Room: {entry.id} could not be held: {problem}"); continue; }
                arsenal.hands[i] = weapon;
                swung.Add(weapon);
            }
            swing.loadout = swung.ToArray(); // the Arsenal finds each hand's slot with IndexOf
            controller.cameraPivot = pivot;
            controller.viewCamera = cam;
            controller.swing = swing;
            controller.arsenal = arsenal;

            // Stones, balls and the bowling ball are thrown from the same hands: the pool holds them while they fly.
            var thrown = new GameObject("Thrown Things");
            var pool = thrown.AddComponent<ThrowablePool>();
            pool.collector = player.transform;
            var thrower = player.AddComponent<ThrowController>();
            thrower.arsenal = arsenal;
            thrower.pool = pool;
            thrower.viewCamera = cam;

            // Pick up anything loose (E), and the fire extinguisher.
            var grabber = player.AddComponent<Grabber>();
            grabber.viewCamera = cam;
            var extinguisher = player.AddComponent<Extinguisher>();
            extinguisher.arsenal = arsenal;
            extinguisher.viewCamera = cam;
            extinguisher.grabber = grabber;
            extinguisher.pool = pool;
            extinguisher.powderEffect = FxContent.Effect(FxContent.Powder);
            extinguisher.decalPrefab = PowderMark(RoomLook.Get(RoomLook.Porcelain));
            thrower.extinguisher = extinguisher;
            HeldHands hands = HandsBuilder.Build(cameraObject.transform, arsenal, grabber); // your own two hands on whatever you hold
            extinguisher.hands = hands;
            BuildHeldView(player, cameraObject.transform, arsenal, thrower, arsenalDefs, hands);
            thrower.grabber = grabber;
            swing.grabber = grabber;
            controller.grabber = grabber;

            // ---- Systems and UI -------------------------------------------------------------------
            var systems = new GameObject("[Rage Room Systems]");
            systems.AddComponent<TimeControl>();
            systems.AddComponent<DebrisManager>();
            systems.AddComponent<ImpactAudio>();
            systems.AddComponent<FxPool>();
            StuffingContent.SetUp(systems.AddComponent<StuffingPool>()); // loose cotton, feathers and sand (§6.4)
            systems.AddComponent<ImpactFlash>().sparkMaterial = FxContent.GlintMaterial(); // the white hit star
            var feel = systems.AddComponent<ImpactFeel>();
            feel.profile = DefaultContent.EnsureFeelProfile();
            feel.cameraImpulse = impulse;
            feel.swing = swing;
            systems.AddComponent<DebugHud>();
            systems.AddComponent<PhotoKey>();
            WeaponMenu weaponMenu = WeaponMenuBuilder.Build(arsenal, RageRoomSetup.EnsureCredits(out _));
            controller.menu = weaponMenu;
            PauseMenu pauseMenu = PauseMenuBuilder.Build(weaponMenu);
            pauseMenu.sceneLoader = LoadingScreenBuilder.Build();
            pauseMenu.homeScene = HomeSceneBuilder.ScenePath;
            tutorial?.Invoke(player.transform, cam.transform, arsenal);
            MakeTouchUI(swing, controller, weaponMenu, pauseMenu);
            BuildBill(); // after the touch controls: the HUD adds the Overdrive button to them
        }

        /// <summary>
        /// One item of the kit stood in a room built outside this assembly (the Wooden Room). Fixed: hung on a wall or
        /// ceiling. Otherwise it rests asleep where it was modelled until something touches it.
        /// </summary>
        public static GameObject PlaceItem(string id, Transform parent, Vector3 position, Quaternion rotation, float scale,
            bool fixedInPlace, out string problem)
        {
            string path = RoomLayout.ManifestPath(id);
            if (path == null) { problem = id + " is not in the project"; return null; }
            if (!ItemBuilder.TryLoad(path, out ModelManifest manifest, out problem)) return null;
            GameObject prefab = ItemBuilder.EnsureItem(manifest, out _, out problem);
            if (prefab == null) return null;
            GameObject instance = Place(prefab, parent, position, 0f);
            instance.name = manifest.displayName;
            instance.transform.SetPositionAndRotation(position, rotation);
            instance.transform.localScale *= scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            if (fixedInPlace) FixInPlace(instance);
            else
            {
                var body = instance.GetComponent<RealBody>();
                if (body != null) { body.startAsleep = true; PrefabUtility.RecordPrefabInstancePropertyModifications(body); }
            }
            Price(instance, id);
            return instance;
        }

        /// <summary>Makes the open scene playable: for rooms built outside this kit's assembly (the Wooden Room).</summary>
        public static void MakePlayable(Vector3 startPosition, float startYaw, string scenePath)
        {
            WeaponDef[] arsenalDefs = WeaponBuilder.EnsureAll(out List<string> problems);
            foreach (string problem in problems) Debug.LogError("Rage Room: a weapon could not be built: " + problem);
            AddPlayerAndUi(startPosition, startYaw, arsenalDefs, null, null);
            AddToBuildSettings(scenePath);
        }

        /// <summary>Captures what a Custom probe sees into a cubemap at this path (for room builders outside this assembly).</summary>
        public static void BakeReflections(ReflectionProbe probe, string path) => NeonRoom.BakeReflections(probe, path);

        /// <summary>Where v2 kept its crack marker (with a material that v3 no longer makes).</summary>
        const string OldCrackMarkerPath = Generated + "/CrackMarker.prefab";
        /// <summary>v3's stand-in: a faintly glowing square, until the spiderweb crack replaced it.</summary>
        static string PlaceholderCrackMarkerPath => RoomLook.Folder + "/CrackMarker.prefab";

        internal static readonly Vector2 PoolSize = new Vector2(3f, 2f);
        internal const float PoolDepth = 0.18f, PoolRimHeight = 0.2f, PoolRimWidth = 0.1f;

        /// <summary>
        /// A wading basin in the middle of the room: 3 x 2 m of water 18 cm deep in a tiled tray on the concrete, with a
        /// 20 cm steel rim you step over (the player's step is 30 cm). Raised rather than sunk, so the floor's collider and
        /// its baked light stay one piece. The water is a trigger: what falls in floats or sinks by its density.
        /// </summary>
        static WaterBody Pool(Transform env, Material steel)
        {
            var root = new GameObject("Pool").transform;
            root.SetParent(env, false);
            Box("Pool Tiles", root, new Vector3(0f, 0.005f, 0f), new Vector3(PoolSize.x, 0.01f, PoolSize.y), RoomLook.Get(RoomLook.PoolTile), 0.9f,
                Sound("Floor_Thud", 0.9f, 1.1f), 15f, real: RealMaterial.Concrete);
            // Light focused by the rippling surface, dancing on the tiles: a faint glowing web just above them.
            GameObject caustics = GameObject.CreatePrimitive(PrimitiveType.Quad);
            caustics.name = "Pool Caustics";
            Object.DestroyImmediate(caustics.GetComponent<Collider>());
            caustics.transform.SetParent(root, false);
            caustics.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            caustics.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            caustics.transform.localScale = new Vector3(PoolSize.x, PoolSize.y, 1f);
            var causticsRenderer = caustics.GetComponent<Renderer>();
            causticsRenderer.sharedMaterial = RoomLook.Get(RoomLook.PoolCaustics);
            causticsRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float h = PoolRimHeight, w = PoolRimWidth, x = (PoolSize.x + w) * 0.5f, z = (PoolSize.y + w) * 0.5f;
            SoundSet clang = Sound("Metal_Clang", 1f, 1.2f);
            Box("Pool Rim North", root, new Vector3(0f, h * 0.5f, z), new Vector3(PoolSize.x + 2f * w, h, w), steel, 1f, clang, 20f, real: RealMaterial.Steel);
            Box("Pool Rim South", root, new Vector3(0f, h * 0.5f, -z), new Vector3(PoolSize.x + 2f * w, h, w), steel, 1f, clang, 20f, real: RealMaterial.Steel);
            Box("Pool Rim East", root, new Vector3(x, h * 0.5f, 0f), new Vector3(w, h, PoolSize.y), steel, 1f, clang, 20f, real: RealMaterial.Steel);
            Box("Pool Rim West", root, new Vector3(-x, h * 0.5f, 0f), new Vector3(w, h, PoolSize.y), steel, 1f, clang, 20f, real: RealMaterial.Steel);

            var waterObject = new GameObject("Pool Water");
            waterObject.transform.SetParent(root, false);
            var trigger = waterObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(PoolSize.x, PoolDepth + 0.07f, PoolSize.y);
            trigger.center = new Vector3(0f, (PoolDepth + 0.07f) * 0.5f, 0f);
            var water = waterObject.AddComponent<WaterBody>();
            water.Configure(PoolSize, PoolDepth);
            var feedback = waterObject.AddComponent<PoolFeedback>();
            feedback.splashSounds = Sound("Water_Splash", 1f, 1f);
            feedback.plopSounds = Sound("Water_Plop", 0.8f, 1f);
            feedback.splashEffect = FxContent.Effect(FxContent.WaterSplash);

            var surfaceObject = new GameObject("Pool Water Surface");
            surfaceObject.transform.SetParent(waterObject.transform, false);
            surfaceObject.transform.localPosition = new Vector3(0f, PoolDepth, 0f);
            surfaceObject.AddComponent<MeshFilter>().sharedMesh = WaterSurface.Plane(PoolSize);
            var renderer = surfaceObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RoomLook.Get(RoomLook.PoolWater);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            surfaceObject.AddComponent<WaterSurface>().water = water;
            return water;
        }

        /// <summary>
        /// The spiderweb crack a hit leaves in glass: a 0.18 m transparent quad in the crack-lines material, laid on the
        /// surface where it was hit (Breakable.AddCrack sizes it by how hard, and grows it with each hit nearby).
        /// </summary>
        /// <summary>Gives these presets a mark, where they have none of their own.</summary>
        static void SetMarks(GameObject mark, params string[] presets)
        {
            foreach (string name in presets)
            {
                BreakableMaterialProfile profile = DefaultContent.Profile(name);
                if (profile == null || profile.markPrefab != null) continue;
                profile.markPrefab = mark;
                EditorUtility.SetDirty(profile);
            }
        }

        static GameObject MarkMarker(string name, string material, float size)
        {
            string path = RoomLook.Folder + "/Mark" + name + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.localScale = new Vector3(size, size, 1f);
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = RoomLook.Get(material);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(quad, path);
            Object.DestroyImmediate(quad);
            return prefab;
        }

        static GameObject CrackMarker(Material material)
        {
            string path = RoomLook.Folder + "/CrackSpider.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Crack";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.localScale = new Vector3(0.18f, 0.18f, 1f);
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(quad, path);
            Object.DestroyImmediate(quad);
            return prefab;
        }

        /// <summary>Where each thrown thing sits in view (camera space): low and to the right, like a hand holding it.</summary>
        static void HeldPose(string id, out Vector3 position, out Quaternion rotation)
        {
            switch (id)
            {
                case "bowling_ball": position = new Vector3(0.24f, -0.27f, 0.5f); rotation = Quaternion.identity; break;
                case "korean_fire_extinguisher_01": position = new Vector3(0.3f, -0.5f, 0.62f); rotation = Quaternion.Euler(-8f, 12f, 0f); break;
                case "balls": position = new Vector3(0.2f, -0.2f, 0.4f); rotation = Quaternion.Euler(60f, 0f, 20f); break; // the football points forward
                default: position = new Vector3(0.2f, -0.17f, 0.38f); rotation = Quaternion.identity; break;
            }
        }

        /// <summary>The stone, ball, bowling ball and extinguisher as pictures in your hand, from their real models.</summary>
        static void BuildHeldView(GameObject player, Transform camera, Arsenal arsenal, ThrowController thrower, WeaponDef[] defs, HeldHands hands)
        {
            var holder = new GameObject("Held Things").transform;
            holder.SetParent(camera, false);
            var view = player.AddComponent<HeldView>();
            view.arsenal = arsenal;
            view.thrower = thrower;
            view.hands = hands;
            var entries = new List<HeldView.Entry>();
            foreach (WeaponDef def in defs)
            {
                if (!ThrowController.Throws(def)) continue;
                WeaponCatalog.Entry entry = WeaponCatalog.Find(def.id);
                if (entry == null) continue;
                HeldPose(def.id, out Vector3 position, out Quaternion rotation);
                GameObject[] models = def.variants != null && def.variants.Length > 0 ? def.variants : new[] { def.prefab };
                var looks = new GameObject[models.Length];
                var gripMain = new Transform[models.Length];
                var gripOff = new Transform[models.Length];
                var poseMain = new GripPose[models.Length];
                var poseOff = new GripPose[models.Length];
                for (int v = 0; v < models.Length; v++)
                {
                    GameObject look = WeaponBuilder.AddModelLook(holder, models[v]);
                    look.name = "Held " + models[v].name;
                    Vector3 centre = Vector3.zero;
                    if (ItemBuilder.TryLoad(entry.ManifestPath(Mathf.Min(v, entry.models.Length - 1)), out ModelManifest m, out _))
                        centre = (m.boundsMin + m.boundsMax) * 0.5f;
                    look.transform.localRotation = rotation;
                    look.transform.localPosition = position - rotation * centre;
                    look.SetActive(false);
                    looks[v] = look;
                    if (hands != null && !HandsBuilder.AttachHeld(look, entry.ModelId(Mathf.Min(v, entry.models.Length - 1)), out gripMain[v], out poseMain[v], out gripOff[v], out poseOff[v], out string problem))
                        Debug.LogError("Rage Room: " + problem);
                }
                entries.Add(new HeldView.Entry { def = def, models = looks, gripMain = gripMain, poseMain = poseMain, gripOff = gripOff, poseOff = poseOff });
            }
            view.entries = entries.ToArray();
        }

        /// <summary>The mark the extinguisher's powder leaves: a flat white quad (a decal projector can replace it).</summary>
        static GameObject PowderMark(Material material)
        {
            string path = RoomLook.Folder + "/PowderMark.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Powder Mark";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.localScale = new Vector3(0.22f, 0.22f, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = material;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(quad, path);
            Object.DestroyImmediate(quad);
            return prefab;
        }

        // ---- Weapons: built from their models by WeaponBuilder; no colliders, hits come from MeleeWeapon sweeps ------

        // ---- The rack ----------------------------------------------------------------------------------------

        const int RackColumns = 6;
        const float RackZ = -4.94f, RackTopY = 1.85f, RackRowStep = 0.5f, RackColumnStep = 0.38f, RackShownLength = 0.45f;

        /// <summary>Where arsenal slot 'index' hangs: row 0 is the top, columns run along the wall.</summary>
        internal static Vector3 RackSlot(int index)
            => new Vector3((index % RackColumns - (RackColumns - 1) * 0.5f) * RackColumnStep, RackTopY - (index / RackColumns) * RackRowStep, RackZ);

        /// <summary>A pegboard on the south wall with every weapon on show, small, one slot each (the real size is in your hands).</summary>
        static void MakeRack(Transform env, WeaponDef[] defs, Material board, Material metal)
        {
            int rows = (defs.Length + RackColumns - 1) / RackColumns;
            float height = rows * RackRowStep + 0.1f;
            Box("Weapon Rack (pegboard)", env, new Vector3(0f, RackTopY - (rows - 1) * RackRowStep * 0.5f, RackZ - 0.02f),
                new Vector3(RackColumns * RackColumnStep + 0.1f, height, 0.04f), board, 0.7f, Sound("Wood_Hit", 0.85f, 1.1f), grain: true);
            for (int i = 0; i < defs.Length; i++)
            {
                var slot = new GameObject("Rack: " + defs[i].displayName);
                slot.transform.SetParent(env, false);
                slot.transform.localPosition = RackSlot(i);
                slot.AddComponent<BoxCollider>().size = new Vector3(RackColumnStep * 0.9f, RackRowStep * 0.9f, 0.1f);
                Surface(slot, 1f, Sound("Metal_ToolHit", 0.85f, 1.4f), 8f, RealMaterial.Steel);
                slot.AddComponent<WeaponPickup>().weaponIndex = i;

                // The model, hung on its slot at a size that fits it (a small thing, a stone or a knife, at its own).
                Bounds bounds = ModelBounds(defs[i].prefab);
                float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
                float scale = Mathf.Min(1f, RackShownLength / Mathf.Max(longest, 0.01f));
                Transform shown = new GameObject("Shown").transform;
                shown.SetParent(slot.transform, false);
                shown.localScale = Vector3.one * scale;
                shown.localPosition = -bounds.center * scale;
                WeaponBuilder.AddModelLook(shown, defs[i].prefab);
            }
        }

        /// <summary>The bounds of an item's model, in the item's own space.</summary>
        static Bounds ModelBounds(GameObject item)
        {
            Bounds bounds = default;
            bool any = false;
            foreach (MeshFilter filter in item.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Bounds local = filter.sharedMesh.bounds;
                Vector3 min = local.min, max = local.max;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = new Vector3((c & 1) == 0 ? min.x : max.x, (c & 2) == 0 ? min.y : max.y, (c & 4) == 0 ? min.z : max.z);
                    Vector3 p = item.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        /// <summary>
        /// A motion trail centred on the striking part and as long as it: a smear that sells the speed of the swing.
        /// It only emits while the weapon is swinging (MeleeWeapon turns it on and off).
        /// </summary>
        internal static void AddSwingTrail(MeleeWeapon weapon)
        {
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (Transform point in weapon.strikePoints)
            {
                min = Vector3.Min(min, point.localPosition);
                max = Vector3.Max(max, point.localPosition);
            }
            if (weapon.strikePoints.Length == 0) min = max = Vector3.zero;

            var tip = new GameObject("Swing Trail");
            tip.transform.SetParent(weapon.transform, false);
            tip.transform.localPosition = (min + max) * 0.5f;
            var trail = tip.AddComponent<TrailRenderer>();
            trail.time = 0.14f;                 // a short smear: long trails read as a lightsaber
            trail.minVertexDistance = 0.03f;
            trail.widthMultiplier = Mathf.Max(0.12f, (max - min).magnitude + weapon.strikeRadius * 2f);
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.85f, 0.8f), 1f) },
                new[] { new GradientAlphaKey(0.45f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = fade;
            trail.numCapVertices = 2;
            trail.numCornerVertices = 2;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.sharedMaterial = FxContent.TrailMaterial();
            trail.emitting = false;
            weapon.trail = trail;
        }

        /// <summary>The tool's own impact sound (the bat's knock, the pipe's ring) and its whoosh, pitched to its size.</summary>
        internal static void Sounds(MeleeWeapon weapon, string impact, float impactPitch, float swingPitch)
        {
            weapon.impactSounds = Sound(impact, 0.85f, impactPitch);
            weapon.swingSounds = Sound("Whoosh", 0.7f, swingPitch);
        }

        /// <summary>
        /// A weapon's recorded sounds (spec §6.9): the whoosh by swing speed, the hit of its own material by how hard
        /// (wood or metal), the chop thunk, the scrape, a slice for blades; and the frying pan's boing.
        /// </summary>
        /// <summary>The safety visor on the camera (spec §6.14): 24 pooled quads, a tick for shards and a splat for juice.</summary>
        static void AddVisor(GameObject cameraObject, Camera cam)
        {
            var visor = cameraObject.AddComponent<Visor>();
            visor.viewCamera = cam;
            visor.refractionMaterial = FxContent.VisorDropMaterial(); // null if its shader isn't in the project: sprites then
            visor.spriteMaterial = FxContent.VisorMaterial();
            string[] shapes = System.Enum.GetNames(typeof(VisorShape));
            visor.masks = new Texture2D[shapes.Length];
            visor.normals = new Texture2D[shapes.Length];
            for (int i = 0; i < shapes.Length; i++)
            {
                visor.masks[i] = FxContent.VisorTexture(shapes[i], false);
                visor.normals[i] = FxContent.VisorTexture(shapes[i], true);
            }
            // A hard little tick off the plastic of the visor, and a soft splat; the recordings stand in for both.
            SoundSet tick = AudioContent.Recorded("plastic.hit", SoundChoice.Layer.Light);
            if (tick.HasClips) { tick.volume = 0.5f; tick.pitchRange = new Vector2(1.5f, 1.8f); visor.tick = tick; }
            SoundSet splat = AudioContent.Recorded("soft.hit", SoundChoice.Layer.Light);
            if (splat.HasClips) { splat.volume = 0.6f; splat.pitchRange = new Vector2(0.85f, 1.05f); visor.splat = splat; }
        }

        internal static void RecordedSounds(MeleeWeapon weapon, string family, bool blade, bool comic, float pitch)
        {
            if (!AudioContent.RecordedAvailable()) return;
            weapon.whoosh = AudioContent.Layered("weapon.whoosh", 0.85f);
            weapon.whoosh.mediumAt = 0.5f;
            foreach (SoundSet layer in new[] { weapon.whoosh.light, weapon.whoosh.medium, weapon.whoosh.heavy }) layer.pitchRange = AudioContent.Pitch(pitch);
            weapon.ownHit = AudioContent.Layered(family + ".hit", weapon.loudImpulse);
            AudioContent.FillRecorded(ref weapon.chopSounds, "weapon.chop", 0.9f, AudioContent.Pitch(pitch));
            AudioContent.FillRecorded(ref weapon.scrapeSounds, "weapon.scrape", 0.8f, AudioContent.Pitch(pitch));
            if (blade) AudioContent.FillRecorded(ref weapon.sliceSounds, "weapon.slice", 0.8f, AudioContent.Pitch(pitch));
            if (comic) AudioContent.FillRecorded(ref weapon.boingSounds, "plastic.hit", 0.8f, AudioContent.Pitch(1.5f)); // a springy hit, pitched up
        }

        /// <summary>The kit's {name}_01, _02... clips at a volume, with a random pitch of +/- 6% around the given one.</summary>
        static SoundSet Sound(string name, float volume, float pitch) => AudioContent.Set(name, volume, AudioContent.Pitch(pitch));

        internal static void StrikePoints(MeleeWeapon weapon, params Vector3[] localPositions)
        {
            var points = new Transform[localPositions.Length];
            for (int i = 0; i < localPositions.Length; i++)
            {
                Transform point = new GameObject("Strike Point " + (i + 1)).transform;
                point.SetParent(weapon.transform, false);
                point.localPosition = localPositions[i];
                points[i] = point;
            }
            weapon.strikePoints = points;
        }

        /// <summary>A visual-only primitive. Cylinders are turned to lie along the weapon's length (local Z).</summary>
        static void Part(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material, bool alongZ = true)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = alongZ ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        // ---- Environment helpers ----------------------------------------------------------------

        /// <summary>
        /// A wall, the floor or the ceiling: one collider (what you hit, and how it sounds) with its inside face in tiles.
        /// Walls in 2 x 1.5 m tiles, floor and ceiling in 1 m ones: small enough that no tile is lit by more than the 4
        /// extra lights URP gives each object (NeonRoom explains).
        /// </summary>
        static GameObject Shell(string name, Transform parent, Vector3 centre, Vector3 size, Vector3 inward, Material material,
            float hardness, SoundSet sound, float loudImpulse, RealMaterial real)
        {
            bool wall = Mathf.Abs(inward.y) < 0.5f;
            GameObject shell = NeonRoom.Shell(name, parent, centre, size, inward, material, wall ? 2f : 1f, 1.5f);
            Surface(shell, hardness, sound, loudImpulse, real);
            return shell;
        }

        /// <summary>The garage bay east of the room: inside faces x 7.2 to 13.2, z -3.2 to 3.2, 3 m tall; a steel roll-up door at the far end.</summary>
        internal static readonly Vector3 GarageMin = new Vector3(7.2f, 0f, -3.2f), GarageMax = new Vector3(13.2f, 3f, 3.2f);

        static void Garage(Transform env, Material floorPatches, Material plywood, Material steel)
        {
            var g = new GameObject("Garage Bay (walls)").transform;
            g.SetParent(env, false);
            SoundSet wood = Sound("Wood_Hit", 0.9f, 0.68f);
            GameObject floor = Shell("Garage Floor (concrete)", g, new Vector3(10.25f, -0.1f, 0f), new Vector3(6.3f, 0.2f, 6.8f), Vector3.up,
                floorPatches, 1f, Sound("Floor_Thud", 0.9f, 1f), 15f, RealMaterial.Concrete);
            floor.GetComponent<Collider>().sharedMaterial =
                DefaultContent.EnsurePhysicsMaterial("Concrete_Floor", 0.7f, 0.1f, PhysicsMaterialCombine.Average);
            LayFloorPatches(floor, FloorSeed + 1);
            foreach (Transform tile in floor.transform) tile.localPosition += Vector3.down * 0.002f; // under the room's floor where they overlap at the doorway
            Shell("Garage Wall North", g, new Vector3(10.25f, 1.5f, 3.3f), new Vector3(6.3f, 3f, 0.2f), Vector3.back, plywood, 0.7f, wood, 15f, RealMaterial.Plywood);
            Shell("Garage Wall South", g, new Vector3(10.25f, 1.5f, -3.3f), new Vector3(6.3f, 3f, 0.2f), Vector3.forward, plywood, 0.7f, wood, 15f, RealMaterial.Plywood);
            GameObject door = Shell("Garage Roll-up Door", g, new Vector3(13.3f, 1.5f, 0f), new Vector3(0.2f, 3f, 6.8f), Vector3.left,
                steel, 1f, Sound("Metal_Clang", 1f, 1f), 20f, RealMaterial.Steel);
            door.GetComponent<Collider>().sharedMaterial =
                DefaultContent.EnsurePhysicsMaterial(DefaultContent.Steel, 0.4f, 0.15f, PhysicsMaterialCombine.Average);
            Shell("Garage Ceiling", g, new Vector3(10.25f, 3.1f, 0f), new Vector3(6.3f, 0.2f, 6.8f), Vector3.down, plywood, 0.7f, wood, 15f, RealMaterial.Plywood);
        }

        /// <summary>
        /// Furniture: a box collider with a box mesh of the same size, its texture at real size ('grain' runs wood grain
        /// along its length). Static, so Unity batches it and bakes light onto it.
        /// </summary>
        static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material, float hardness,
            SoundSet sound = null, float loudImpulse = 8f, bool grain = false, RealMaterial real = RealMaterial.Oak)
        {
            var box = new GameObject(name);
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.AddComponent<BoxCollider>().size = size;
            NeonRoom.Furnish(box, size, material, grain);
            Surface(box, hardness, sound, loudImpulse, real);
            return box;
        }

        /// <summary>What a solid is made of (ImpactSurface.material, for the real contact pairs) and what lands on it sounds like.</summary>
        static void Surface(GameObject solid, float hardness, SoundSet sound, float loudImpulse, RealMaterial real)
        {
            var surface = solid.AddComponent<ImpactSurface>();
            surface.hardness = hardness;
            surface.material = real;
            if (sound != null) surface.impactSounds = sound;
            surface.loudImpulse = loudImpulse;
            string family = SoundFamilyOf(real);
            if (family != null) surface.hitLayers = AudioContent.Layered(family + ".hit", loudImpulse);
        }

        /// <summary>Which of the kit's recorded materials a room surface of this material sounds like.</summary>
        static string SoundFamilyOf(RealMaterial real)
        {
            switch (real)
            {
                case RealMaterial.Concrete: case RealMaterial.Tile: case RealMaterial.Sandstone: case RealMaterial.Marble: return "stone";
                case RealMaterial.Steel: case RealMaterial.CastIron: case RealMaterial.Brass: case RealMaterial.Aluminium: return "metal";
                case RealMaterial.Plywood: case RealMaterial.Pine: case RealMaterial.Oak: return "wood";
                case RealMaterial.Leather: return "soft";
                default: return null;
            }
        }

        static void MakeTouchUI(SwingController swing, PlayerController player, WeaponMenu weaponMenu, PauseMenu pauseMenu)
        {
            var canvasObject = new GameObject("Touch UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(HideUnderMenus));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var button = new GameObject("Swing Button", typeof(RectTransform), typeof(Image), typeof(SwingButton));
            button.transform.SetParent(canvasObject.transform, false);
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-90f, 90f);
            rect.sizeDelta = new Vector2(240f, 240f);
            var image = button.GetComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            image.color = new Color(1f, 0.25f, 0.45f, 0.55f);
            var swingButton = button.GetComponent<SwingButton>();
            swingButton.swing = swing;
            swingButton.throwing = player.GetComponent<ThrowController>();
            swingButton.grabbing = player.GetComponent<Grabber>();
            swingButton.spraying = player.GetComponent<Extinguisher>();

            // Put down what you hold: only shown while you hold something.
            var drop = new GameObject("Drop Button", typeof(RectTransform), typeof(Image), typeof(DropButton));
            drop.transform.SetParent(canvasObject.transform, false);
            var dropRect = drop.GetComponent<RectTransform>();
            dropRect.anchorMin = new Vector2(1f, 0f);
            dropRect.anchorMax = new Vector2(1f, 0f);
            dropRect.pivot = new Vector2(1f, 0f);
            dropRect.anchoredPosition = new Vector2(-370f, 90f);
            dropRect.sizeDelta = new Vector2(150f, 150f);
            var dropImage = drop.GetComponent<Image>();
            dropImage.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            dropImage.color = new Color(0.3f, 0.75f, 1f, 0.55f);
            var dropButton = drop.GetComponent<DropButton>();
            dropButton.grabber = player.GetComponent<Grabber>();
            dropButton.graphic = dropImage;
            swingButton.player = player; // dragging while holding the button keeps aiming

            WeaponMenuBuilder.BuildTouchButton(canvasObject.transform, weaponMenu); // opens the weapon menu (Tab does it on a keyboard)

            // The pause button, top right (Esc on a keyboard, Start on a pad).
            var pauseObject = new GameObject("Pause Button", typeof(RectTransform), typeof(Image), typeof(PauseButton));
            pauseObject.transform.SetParent(canvasObject.transform, false);
            var pauseRect = pauseObject.GetComponent<RectTransform>();
            pauseRect.anchorMin = pauseRect.anchorMax = new Vector2(1f, 1f);
            pauseRect.pivot = new Vector2(1f, 1f);
            pauseRect.anchoredPosition = new Vector2(-60f, -60f);
            pauseRect.sizeDelta = new Vector2(110f, 110f);
            var pauseImage = pauseObject.GetComponent<Image>();
            pauseImage.color = new Color(0.1f, 0.05f, 0.2f, 0.7f);
            UiTheme theme = UiThemeBuilder.Ensure();
            pauseImage.sprite = theme.Icon("pause");
            var pauseButton = pauseObject.GetComponent<PauseButton>();
            pauseButton.pause = pauseMenu;
            pauseButton.graphic = pauseImage;
            canvasObject.AddComponent<TouchLayout>(); // mirrors every button above for left-handed players

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        static void AddToBuildSettings(string path) => HomeSceneBuilder.AddToBuildSettings(path); // the main menu stays first: it is the scene a device build opens
    }
}
