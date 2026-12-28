using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds an item's prefab from what the Blender content pipeline (Tools/ContentGen) writes into its folder:
    ///   - &lt;item&gt;.model.json, the manifest: what it is, what it's made of, its real mass range, drag and body class;
    ///   - &lt;item&gt;.fbx: the visible model, its convex collision shells (&lt;item&gt;_Shell...) and, for weapons with a
    ///     head and a handle, one mass part per material (&lt;item&gt;_Mass_...);
    ///   - for breakables, &lt;item&gt;_Fractured.fbx (one mesh per piece) and &lt;item&gt;.break.json (the glue graph).
    /// Everything physical comes from the manifest and the meshes, never from the name. The mass, centre of mass and
    /// inertia are measured from the real meshes at each part's density, so a hollow vase spins like a tube and a
    /// sledgehammer balances in its head; a measurement outside the manifest's real range is moved to the nearer end.
    /// </summary>
    internal static class ItemBuilder
    {
        internal const string WeaponsFolder = RageRoomSetup.Root + "/Prefabs/Weapons";
        internal const string FixturesFolder = RageRoomSetup.Root + "/Prefabs/Fixtures";
        internal const string ManifestSuffix = ".model.json";

        /// <summary>Unity's name for the iOS platform in texture import settings.</summary>
        internal const string PhonePlatform = "iPhone";

        static readonly string[] TextureProperties =
        {
            "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap", "_EmissionMap", "_ParallaxMap",
            "_DetailAlbedoMap", "_DetailNormalMap",
        };

        /// <summary>Reads the manifest at a project path (a TextAsset) and remembers its folder. False, with the reason, if it can't.</summary>
        internal static bool TryLoad(string manifestPath, out ModelManifest m, out string error)
        {
            m = null;
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(manifestPath);
            if (text == null)
            {
                error = $"'{manifestPath}' was not found";
                return false;
            }
            if (!ModelManifest.TryRead(text.text, out m, out error))
            {
                error = $"'{Path.GetFileName(manifestPath)}': {error}";
                return false;
            }
            m.folder = manifestPath.Substring(0, Mathf.Max(0, manifestPath.LastIndexOf('/')));
            return true;
        }

        /// <summary>The manifest beside a model file (&lt;item&gt;.fbx or &lt;item&gt;_Fractured.fbx), or null if it has none.</summary>
        internal static string ManifestFor(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            if (string.IsNullOrEmpty(path)) return null;
            int slash = path.LastIndexOf('/');
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith("_Fractured")) name = name.Substring(0, name.Length - "_Fractured".Length);
            string manifest = (slash >= 0 ? path.Substring(0, slash + 1) : "") + name + ManifestSuffix;
            return AssetDatabase.LoadAssetAtPath<TextAsset>(manifest) != null ? manifest : null;
        }

        /// <summary>Where the item's prefab goes: Prefabs/Breakables, Prefabs/Fixtures, or Prefabs/Weapons (weapons and throwables).</summary>
        internal static string PrefabPath(ModelManifest m)
        {
            string folder = m.kind == ModelManifest.Breakable ? BreakableBuilder.BreakablesFolder
                          : m.kind == ModelManifest.Fixture ? FixturesFolder
                          : WeaponsFolder;
            return $"{folder}/{m.id}.prefab";
        }

        /// <summary>
        /// The item's prefab: the one already built, kept as the owner left it, or a new one. 'built' says which;
        /// 'problem' says what went wrong (null if nothing did). The prefab is null only if it couldn't be built.
        /// </summary>
        /// <summary>Built before its material gave way (the crack-only windscreen): it has no pieces to break into.</summary>
        static bool LacksItsPieces(GameObject prefab, ModelManifest m)
        {
            var breakable = prefab.GetComponent<Breakable>();
            return breakable != null && breakable.profile != null && breakable.profile.GivesWay
                   && breakable.fracturedPrefab == null && !string.IsNullOrEmpty(m.pieces);
        }

        /// <summary>
        /// A prefab built before its manifest said when it gives way whole, or how strong its glue is, gets those numbers,
        /// in place. A strength somebody changed by hand stays.
        /// </summary>
        static void SyncBreakRules(GameObject prefab, ModelManifest m)
        {
            var breakable = prefab.GetComponent<Breakable>();
            if (breakable == null) return;
            float wanted = Mathf.Max(0f, m.breaksWholeAt);
            int blows = Mathf.Max(0, m.breaksAfterBlows);
            float strength = m.strength > 0f && breakable.strengthMultiplier == 1f ? m.strength : breakable.strengthMultiplier;
            if (Mathf.Approximately(breakable.breaksWholeAt, wanted) && breakable.breaksAfterBlows == blows && breakable.strengthMultiplier == strength) return;
            breakable.breaksWholeAt = wanted;
            breakable.breaksAfterBlows = blows;
            breakable.strengthMultiplier = strength;
            EditorUtility.SetDirty(prefab);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Puts the pictures on an item that is already built, whole and in pieces. Builds nothing: the room's older
        /// things are not in the objects file, so placing the objects never comes past <see cref="EnsureItem"/> for them.
        /// </summary>
        internal static void LinkBuilt(string id)
        {
            string path = RoomLayout.ManifestPath(id);
            if (path == null || !TryLoad(path, out ModelManifest m, out _)) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(m));
            if (prefab == null) return;
            if (m.breaksAfterBlows > 0) SyncBreakRules(prefab, m); // the book rows got theirs after they were built
            LinkPictures(prefab, m);
            var breakable = prefab.GetComponent<Breakable>();
            if (breakable != null && breakable.fracturedPrefab != null) LinkPictures(breakable.fracturedPrefab.gameObject, m);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The "gold" veneer pictures are orange already: in the warm room their slot takes a cooler tint.</summary>
        static Color SkinColour(Texture picture) => picture.name.Contains("gold") ? new Color(0.8f, 0.86f, 1f) : Color.white;

        /// <summary>Skins made before they had that tint.</summary>
        internal static void TintGoldSkins()
        {
            if (!System.IO.Directory.Exists(SkinFolder)) return;
            foreach (string file in System.IO.Directory.GetFiles(SkinFolder, "*.mat"))
            {
                var skin = AssetDatabase.LoadAssetAtPath<Material>(file.Replace('\\', '/'));
                Texture picture = skin == null ? null : skin.GetTexture("_BaseMap");
                if (picture == null) continue;
                skin.SetColor("_BaseColor", SkinColour(picture));
                EditorUtility.SetDirty(skin);
            }
            AssetDatabase.SaveAssets();
        }

        const string SkinFolder = RageRoomSetup.Root + "/Generated/Skins";

        /// <summary>
        /// Some FBX files name their materials without linking the colour picture that lies beside them, and the object
        /// comes in white. Such a slot gets a copy of its material with the picture on it.
        /// </summary>
        static void LinkPictures(GameObject root, ModelManifest m)
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    Material skin = slots[i] == null ? null : Skin(slots[i], m);
                    if (skin == null) continue;
                    slots[i] = skin;
                    changed = true;
                }
                if (!changed) continue;
                renderer.sharedMaterials = slots;
                EditorUtility.SetDirty(renderer);
            }
        }

        /// <summary>The material with its picture, or null if it has one already or there is none for its name.</summary>
        internal static Material Skin(Material slot, ModelManifest m)
        {
            if (!slot.HasProperty("_BaseMap") || slot.GetTexture("_BaseMap") != null) return null;
            string name = slot.name.Split('.')[0]; // Blender numbers a second copy: oak_veneer_02.001
            Texture2D picture = null;
            foreach (string end in new[] { "gold_diff_1k.jpg", "_diff_1k.jpg" })
                if (picture == null) picture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{m.folder}/textures/{name}{end}");
            if (picture == null) return null;
            string path = $"{SkinFolder}/{m.id}_{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var skin = new Material(slot) { name = $"{m.id}_{name}" };
            skin.SetTexture("_BaseMap", picture);
            skin.SetColor("_BaseColor", SkinColour(picture));
            RageRoomSetup.EnsureFolder(SkinFolder);
            AssetDatabase.CreateAsset(skin, path);
            return skin;
        }

        /// <summary>Built before its manifest had its wheels, or with another number of them.</summary>
        static bool LacksItsMachine(GameObject prefab, ModelManifest m)
        {
            if (!m.IsMachine) return false;
            var train = prefab.GetComponent<GearTrain>();
            return train == null || train.wheels.Length != m.machine.wheels.Length || train.swings.Length != m.machine.swings.Length
                   || StandsOnWheels(m) != (prefab.GetComponent<WheeledWalker>() != null) || m.IsClock != (prefab.GetComponent<RealClock>() != null);
        }

        static bool StandsOnWheels(ModelManifest m) => System.Array.Exists(m.machine.wheels, w => w.onFloor);

        internal static GameObject EnsureItem(ModelManifest m, out bool built, out string problem)
        {
            built = false;
            problem = null;
            if (m == null)
            {
                problem = "there is no manifest";
                return null;
            }
            if (SoftBuilder.Builds(m)) return SoftBuilder.EnsureSoft(m, out built, out problem); // 4.1: cloth, pillow, rope
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(m));
            if (existing != null && (ItemBehaviours.IsMissingFrom(existing, m) || LacksItsPieces(existing, m) || LacksItsMachine(existing, m)))
            {
                // Built before this kit gave it something to do (the 3.2 monitor): rebuild it, so its behaviour comes with it.
                AssetDatabase.DeleteAsset(PrefabPath(m));
                existing = null;
            }
            if (existing != null)
            {
                // A prefab built before (by an older kit, or before its normal map was marked) still gets its normal maps fixed.
                BreakableBuilder.MarkNormalMaps(AssetDatabase.LoadAssetAtPath<GameObject>($"{m.folder}/{m.id}.fbx"));
                if (m.Breaks) BreakableBuilder.MarkNormalMaps(AssetDatabase.LoadAssetAtPath<GameObject>($"{m.folder}/{m.pieces}"));
                SyncBreakRules(existing, m);
                LinkPictures(existing, m);
                var broken = existing.GetComponent<Breakable>();
                if (broken != null && broken.fracturedPrefab != null) LinkPictures(broken.fracturedPrefab.gameObject, m);
                AssetDatabase.SaveAssets(); // the prefabs that got a picture
                return existing;
            }

            if (DefaultContent.EnsureMaterialPresets() > 0) DefaultContent.FillPresetContent();
            BreakableMaterialProfile profile = DefaultContent.Profile(m.material);

            GameObject whole = AssetDatabase.LoadAssetAtPath<GameObject>($"{m.folder}/{m.id}.fbx");
            if (whole == null)
            {
                problem = $"its model {m.id}.fbx is not in {m.folder}";
                return null;
            }
            GameObject piecesModel = null;
            if (m.Breaks)
            {
                piecesModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{m.folder}/{m.pieces}");
                if (piecesModel == null)
                {
                    problem = $"its pieces {m.pieces} are not in {m.folder}";
                    return null;
                }
            }

            // Meshes are read here to measure them; afterwards only what a blade can slice keeps a CPU copy.
            whole = BreakableBuilder.MarkNormalMaps(BreakableBuilder.MakeReadable(whole));
            if (piecesModel != null) piecesModel = BreakableBuilder.MarkNormalMaps(BreakableBuilder.MakeReadable(piecesModel));

            var masses = new List<MassProperties>();
            FragmentSet pieces = null;
            if (m.Breaks)
            {
                pieces = BuildPieces(m, piecesModel, masses, out problem);
                if (pieces == null) return null;
            }

            GameObject prefab = BuildWhole(m, whole, profile, pieces, masses, out problem);
            if (prefab == null) return null;

            SetPhoneTextureMax(m.phoneTextureMax, whole, piecesModel);
            float cut = profile != null ? profile.cutResistance : DefaultContent.CutResistanceOf(m.material);
            bool sliced = m.Breaks && !float.IsPositiveInfinity(cut); // only breakables are cut at runtime
            SetReadable(whole, sliced);
            SetReadable(piecesModel, sliced);
            built = true;
            if (m.Breaks && profile == null)
                problem = $"this project has no '{m.material}' material preset yet, so it can't break: run Tools > Rage Room > 1. Set Up Project";
            return prefab;
        }

        // ---------------------------------------------------------------------------------- pieces

        /// <summary>
        /// The pool-ready fractured prefab: each piece of the model, matched by name to its graph piece, with a convex
        /// collider and its own mass properties at its own material's density. Adds each piece's mass properties in the
        /// item's frame to <paramref name="inItem"/>.
        /// </summary>
        static FragmentSet BuildPieces(ModelManifest m, GameObject model, List<MassProperties> inItem, out string problem)
        {
            problem = null;
            var graphText = AssetDatabase.LoadAssetAtPath<TextAsset>($"{m.folder}/{m.graph}");
            if (graphText == null)
            {
                problem = $"its break graph {m.graph} is not in {m.folder}";
                return null;
            }
            RageRoomSetup.EnsureFolder(BreakableBuilder.FracturedFolder);
            string name = m.id + "_Fractured";
            BreakGraph graph = BreakGraphImporter.EnsureGraphFromText(graphText.text, m.graph,
                $"{BreakableBuilder.FracturedFolder}/{name}_Graph.asset", out problem);
            if (graph == null) return null;

            var index = new Dictionary<string, int>(graph.pieces.Length);
            for (int i = 0; i < graph.pieces.Length; i++) index[graph.pieces[i].name] = i;

            GameObject copy = BreakableBuilder.InstantiateCopy(model);
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var root = new GameObject(name);
            var fragments = new Fragment[graph.pieces.Length];
            var masses = new MassProperties[graph.pieces.Length];
            var volumes = new float[graph.pieces.Length];
            float total = 0f;
            MeshFilter[] filters = copy.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length != graph.pieces.Length)
                problem = $"{m.pieces} has {filters.Length} meshes but {m.graph} lists {graph.pieces.Length} pieces";

            for (int f = 0; f < filters.Length && problem == null; f++)
            {
                MeshFilter filter = filters[f];
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !index.TryGetValue(filter.name, out int i) || fragments[i] != null)
                {
                    problem = $"the piece '{filter.name}' in {m.pieces} is not a piece of {m.graph}, or is there twice";
                    break;
                }
                GameObject piece = filter.gameObject;
                piece.transform.SetParent(root.transform, true);
                float density = MaterialTable.Density(graph.pieces[i].material);
                masses[i] = MassOf(mesh, piece.transform.localToWorldMatrix, density);
                volumes[i] = masses[i].volume > 0f ? masses[i].volume : BreakableBuilder.MeasureVolume(mesh, piece.transform.localToWorldMatrix, out _);
                total += volumes[i];

                foreach (Collider old in piece.GetComponents<Collider>()) Object.DestroyImmediate(old);
                var hull = piece.AddComponent<MeshCollider>();
                hull.sharedMesh = mesh;
                hull.convex = true;
                var body = piece.GetComponent<Rigidbody>();
                if (body != null) Object.DestroyImmediate(body); // pieces ride on the item's body, then on pooled group bodies

                Fragment fragment = piece.GetComponent<Fragment>();
                if (fragment == null) fragment = piece.AddComponent<Fragment>();
                fragment.PieceIndex = i;
                fragment.LocalMass = BreakableBuilder.PieceMass(mesh, piece.transform.lossyScale, density);
                fragments[i] = fragment;
            }
            Object.DestroyImmediate(copy);
            if (problem != null)
            {
                Object.DestroyImmediate(root);
                return null;
            }

            for (int i = 0; i < fragments.Length; i++) fragments[i].VolumeFraction = total > 0f ? volumes[i] / total : 1f / fragments.Length;
            var set = root.AddComponent<FragmentSet>();
            set.EditorSetup(fragments, m.Size);
            set.EditorSetGraph(graph);
            if (m.IsMachine) MetalContent.ShineParts(root);
            LinkPictures(root, m);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{BreakableBuilder.FracturedFolder}/{name}.prefab");
            Object.DestroyImmediate(root);
            inItem.AddRange(masses);
            return prefab.GetComponent<FragmentSet>();
        }

        // ---------------------------------------------------------------------------------- the whole item

        static GameObject BuildWhole(ModelManifest m, GameObject source, BreakableMaterialProfile profile, FragmentSet pieces,
            List<MassProperties> pieceMasses, out string problem)
        {
            problem = null;
            var shellNames = new HashSet<string>(m.shell ?? new string[0]);
            var partMaterial = new Dictionary<string, RealMaterial>();
            if (m.massParts != null)
                foreach (ModelManifest.MassPart part in m.massParts)
                    partMaterial[part.name] = System.Enum.TryParse(part.material, false, out RealMaterial r) ? r : m.Real;

            var root = new GameObject(m.id); // stays at scale 1; the model underneath keeps its imported transform
            GameObject model = BreakableBuilder.InstantiateCopy(source);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);

            var shells = new List<Collider>();
            var shellMasses = new List<MassProperties>();
            var partMasses = new List<MassProperties>();
            var visualMasses = new List<MassProperties>();
            bool visualClosed = true;
            var foundParts = new HashSet<string>();
            float density = MaterialTable.Density(m.Real);
            foreach (Collider old in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(old);
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 toItem = filter.transform.localToWorldMatrix; // the new root sits at the origin: world is the item's frame
                if (partMaterial.TryGetValue(filter.name, out RealMaterial material))
                {
                    partMasses.Add(MassOf(mesh, toItem, MaterialTable.Density(material)));
                    foundParts.Add(filter.name);
                    Object.DestroyImmediate(filter.gameObject); // a mass part only weighs: the visible model draws the weapon
                }
                else if (shellNames.Contains(filter.name))
                {
                    var renderer = filter.GetComponent<Renderer>();
                    if (renderer != null) Object.DestroyImmediate(renderer);
                    var hull = filter.gameObject.AddComponent<MeshCollider>();
                    hull.sharedMesh = mesh;
                    hull.convex = true; // moving bodies need convex colliders; the pipeline made each shell convex
                    shells.Add(hull);
                    shellMasses.Add(MassOf(mesh, toItem, density));
                }
                else
                {
                    visualMasses.Add(MassOf(mesh, toItem, density));
                    visualClosed &= IsClosed(mesh);
                }
            }
            if (shells.Count == 0) // no shells in the model: a convex hull around each visible mesh
                foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null) continue;
                    var hull = filter.gameObject.AddComponent<MeshCollider>();
                    hull.sharedMesh = filter.sharedMesh;
                    hull.convex = true;
                    shells.Add(hull);
                }
            if (m.massParts != null)
                foreach (ModelManifest.MassPart part in m.massParts) // a part missing from the model: its box, from the manifest
                    if (!foundParts.Contains(part.name))
                    {
                        MassProperties box = MassProperties.FromBox(part.boundsMax - part.boundsMin, MaterialTable.Density(partMaterial[part.name]));
                        box.centerOfMass = (part.boundsMin + part.boundsMax) * 0.5f;
                        partMasses.Add(box);
                    }

            // Real mass: the pieces at their own densities; else the mass parts; else the visible model at its density, as the
            // pipeline measured it, when its mesh is closed; else the shells (a convex hull holds more than a concave shape).
            bool useVisual = visualMasses.Count > 0 && (visualClosed || shellMasses.Count == 0);
            MassProperties measured = MassProperties.Combine(pieceMasses.Count > 0 ? pieceMasses
                                                              : partMasses.Count > 0 ? partMasses
                                                              : useVisual ? visualMasses : shellMasses);
            MassProperties mass = InRange(m, measured);

            var body = root.AddComponent<Rigidbody>();
            mass.ApplyTo(body);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // thrown things must not pass through walls
            // Fixtures stand where they're put, and anchored items (a ceiling lamp, a wall mirror) hang there until they break.
            body.isKinematic = m.kind == ModelManifest.Fixture || (!string.IsNullOrEmpty(m.anchor) && m.anchor != "none");

            var real = root.AddComponent<RealBody>();
            real.material = m.Real;
            real.bodyClass = m.Class;
            real.massProperties = mass;
            real.rolls = m.rolls;
            real.rollRadius = m.rollRadius;
            real.dragCoefficient = m.dragCd;
            real.dragArea = m.dragArea;
            real.flutters = m.flutters;
            real.plateChord = m.flutters ? m.Size.x : 0f;
            real.wheeledSpeed = m.wheeledSpeed;

            float size = Mathf.Max(m.Size.x, Mathf.Max(m.Size.y, m.Size.z));
            // A round thing that rolls (a ball) gets a true sphere: a faceted hull bumps along and bleeds speed (Bullet
            // cross-check, spec §6.13: a hulled bowling ball kept 82% of its speed over 10 m instead of ~98%).
            if (m.rolls && IsRound(m))
            {
                foreach (Collider hull in shells) Object.DestroyImmediate(hull);
                shells.Clear();
                var sphere = root.AddComponent<SphereCollider>();
                sphere.center = (m.boundsMin + m.boundsMax) * 0.5f;
                sphere.radius = m.rollRadius;
                shells.Add(sphere);
            }
            foreach (Collider hull in shells) BodyAccuracy.ApplyContactOffset(hull, size);

            if (!m.Breaks)
            {
                // What a breakable it hits reads (ImpactSurface.HardnessOf): without it, a thrown football hits like steel.
                var surface = root.AddComponent<ImpactSurface>();
                surface.material = m.Real;
                surface.hardness = MaterialTable.Hardness(m.Real);
            }
            if (m.Breaks)
            {
                var breakable = root.AddComponent<Breakable>();
                breakable.profile = profile;
                breakable.massIfNoRigidbody = Mathf.Max(mass.mass, 0.01f);
                breakable.strengthMultiplier = m.strength > 0f ? m.strength : 1f;
                breakable.crackArrest = Mathf.Clamp01(m.crackArrest);
                breakable.breaksWholeAt = Mathf.Max(0f, m.breaksWholeAt);
                breakable.breaksAfterBlows = Mathf.Max(0, m.breaksAfterBlows);
                // Laminated glass that gives way in the end keeps its pieces for then.
                bool crackOnly = profile != null && profile.breakMode == BreakMode.CrackOnly && !profile.GivesWay;
                breakable.fracturedPrefab = crackOnly ? null : pieces;
                breakable.graph = crackOnly || pieces == null ? null : pieces.Graph;
                // A cake shares the Food preset (and its cut value) but crumbles where fruit sprays juice (spec §6.3).
                // A round thing boings when a frying pan rings off it (spec §6.18): the manifest's rolling sphere is the tell.
                breakable.round = m.rolls && IsRound(m);
                if (m.Real == RealMaterial.Cake) breakable.cutEffectOverride = FxContent.Effect(FxContent.CakeCrumbs);
            }

            if (m.IsMachine && !AttachMachine(root, model, m, pieces, out problem))
            {
                Object.DestroyImmediate(root);
                return null;
            }
            ItemBehaviours.Attach(root, m); // what it does when hit or left alone: screens, the printer, the cooler, the door

            string path = PrefabPath(m);
            RageRoomSetup.EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
            LinkPictures(root, m);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Gives a machine its gear train: every wheel of the manifest, with its object in the model and its piece.</summary>
        static bool AttachMachine(GameObject root, GameObject model, ModelManifest m, FragmentSet pieces, out string problem)
        {
            problem = null;
            var train = root.AddComponent<GearTrain>();
            train.joltSpin = m.machine.joltSpin;
            if (m.machine.slowing > 0f) train.slowing = m.machine.slowing;
            train.roadWheelRadius = m.machine.roadWheelRadius;
            train.wheels = new GearTrain.Wheel[m.machine.wheels.Length];
            Transform[] parts = model.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < train.wheels.Length; i++)
            {
                ModelManifest.Wheel w = m.machine.wheels[i];
                Transform part = System.Array.Find(parts, t => t.name == w.part);
                if (part == null) problem = $"its wheel {w.part} is not an object in {m.id}.fbx";
                else if (pieces == null || pieces.PieceAt(w.piece) == null) problem = $"its wheel {w.part} is said to be piece {w.piece}, which {m.graph} doesn't have";
                if (problem != null) return false;
                train.wheels[i] = new GearTrain.Wheel
                {
                    part = part, piece = w.piece, centre = w.centre, axis = w.axis.normalized, teeth = w.teeth, drivenBy = w.drivenBy, sameShaft = w.sameShaft, onFloor = w.onFloor,
                };
            }
            train.swings = new GearTrain.Swing[m.machine.swings.Length];
            for (int i = 0; i < train.swings.Length; i++)
            {
                ModelManifest.Swing s = m.machine.swings[i];
                Transform part = System.Array.Find(parts, t => t.name == s.part);
                if (part == null) problem = $"its swinging part {s.part} is not an object in {m.id}.fbx";
                else if (pieces == null || System.Array.Exists(s.pieces, p => pieces.PieceAt(p) == null)) problem = $"its swinging part {s.part} names a piece that {m.graph} doesn't have";
                if (problem != null) return false;
                train.swings[i] = new GearTrain.Swing
                {
                    part = part, pieces = s.pieces, centre = s.centre, axis = s.axis.normalized, drivenBy = s.drivenBy, carriedBy = s.carriedBy, angles = s.angles,
                };
            }
            if (StandsOnWheels(m))
            {
                var walker = root.AddComponent<WheeledWalker>();
                walker.pace = m.machine.walkSpeed;
                walker.nose = m.boundsMax.z;
                walker.height = m.Size.y;
            }
            if (m.IsClock)
            {
                ModelManifest.Clock c = m.machine.clock;
                var clock = root.AddComponent<RealClock>();
                clock.hour = c.hour; clock.minute = c.minute; clock.second = c.second; clock.pendulum = c.pendulum;
                clock.hourAt = c.hourAt; clock.minuteAt = c.minuteAt; clock.secondAt = c.secondAt;
                clock.swing = c.swing;
                clock.tick = AudioContent.Set("Clock_Tick", 0.35f, new Vector2(1f, 1f));
            }
            MetalContent.ShineParts(model);
            return true;
        }

        /// <summary>
        /// The measured mass properties, scaled to the nearer end of the manifest's real range if they fall outside it
        /// (a convex shell around a hollow appliance would weigh far too much). One log line says so.
        /// </summary>
        static MassProperties InRange(ModelManifest m, MassProperties measured)
        {
            float lo = m.massRange[0], hi = m.massRange[1];
            if (measured.mass <= 0f)
            {
                Debug.Log($"Rage Room: {m.id} has no measurable volume, so it gets {lo:0.###} kg, the light end of its real range.");
                MassProperties box = MassProperties.FromBox(m.Size, 1f).WithMass(lo);
                box.centerOfMass = (m.boundsMin + m.boundsMax) * 0.5f;
                return box;
            }
            if (measured.mass >= lo && measured.mass <= hi) return measured;
            float kg = measured.mass < lo ? lo : hi;
            Debug.Log($"Rage Room: {m.id} measures {measured.mass:0.###} kg from its meshes, outside its real range " +
                      $"{lo:0.###}-{hi:0.###} kg, so it weighs {kg:0.###} kg (same balance and shape).");
            return measured.WithMass(kg);
        }

        /// <summary>Mass properties of a closed mesh placed by <paramref name="toItem"/>, in the item's frame.</summary>
        /// <summary>Round: a roll radius, and bounds within 5% of a cube (a ball, not a bottle or a melon).</summary>
        static bool IsRound(ModelManifest m)
        {
            Vector3 s = m.Size;
            float lo = Mathf.Min(s.x, Mathf.Min(s.y, s.z)), hi = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            return m.rollRadius > 0f && lo > 0f && hi <= lo * 1.05f;
        }

        /// <summary>True when every edge is shared by exactly two triangles (welded by position): the mesh encloses a volume.</summary>
        internal static bool IsClosed(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            if (t.Length == 0) return false;
            var weld = new Dictionary<Vector3, int>();
            var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                if (!weld.TryGetValue(v[i], out int w)) weld[v[i]] = w = weld.Count;
                id[i] = w;
            }
            var edges = new Dictionary<long, int>();
            for (int k = 0; k < t.Length; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = id[t[k + e]], b = id[t[k + (e + 1) % 3]];
                    if (a == b) continue;
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    edges.TryGetValue(key, out int n);
                    edges[key] = n + 1;
                }
            foreach (int n in edges.Values) if (n != 2) return false;
            return true;
        }

        static MassProperties MassOf(Mesh mesh, Matrix4x4 toItem, float density)
        {
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = toItem.MultiplyPoint3x4(vertices[i]);
            return MassProperties.FromMesh(vertices, mesh.triangles, density);
        }

        // ---------------------------------------------------------------------------------- import settings

        /// <summary>
        /// Caps the iPhone size of every texture the models use at <paramref name="max"/> (1024 for items under 30 cm,
        /// where 2048 adds nothing on a phone screen). A texture another, larger item already set higher keeps its size.
        /// </summary>
        static void SetPhoneTextureMax(int max, params GameObject[] models)
        {
            if (max <= 0) return;
            var seen = new HashSet<string>();
            foreach (GameObject model in models)
            {
                if (model == null) continue;
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (material == null) continue;
                        foreach (string property in TextureProperties)
                        {
                            if (!material.HasProperty(property)) continue;
                            Texture texture = material.GetTexture(property);
                            string path = texture != null ? AssetDatabase.GetAssetPath(texture) : null;
                            if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;
                            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
                            TextureImporterPlatformSettings phone = importer.GetPlatformTextureSettings(PhonePlatform);
                            if (phone.overridden && phone.maxTextureSize >= max) continue;
                            phone.overridden = true;
                            phone.maxTextureSize = max;
                            importer.SetPlatformTextureSettings(phone);
                            importer.SaveAndReimport();
                        }
                    }
            }
        }

        /// <summary>
        /// Gives the item's whole model a CPU copy of its meshes (Read/Write on). A soft surface (a mattress, a sofa seat, an
        /// ottoman, the punching bag) dents a copy of its mesh at runtime, and Unity refuses to read a mesh that has none.
        /// </summary>
        internal static void KeepReadable(ModelManifest m)
        {
            if (m == null) return;
            SetReadable(AssetDatabase.LoadAssetAtPath<GameObject>($"{m.folder}/{m.id}.fbx"), true);
        }

        /// <summary>Read/Write only for meshes a blade slices at runtime; the rest stay on the GPU, saving their CPU copy.</summary>
        static void SetReadable(GameObject model, bool readable)
        {
            if (model == null) return;
            string path = AssetDatabase.GetAssetPath(model);
            if (string.IsNullOrEmpty(path) || !(AssetImporter.GetAtPath(path) is ModelImporter importer) || importer.isReadable == readable) return;
            importer.isReadable = readable;
            importer.SaveAndReimport();
        }
    }
}
