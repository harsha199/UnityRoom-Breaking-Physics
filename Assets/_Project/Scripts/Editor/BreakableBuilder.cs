using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Tools > Rage Room > 3. Build Breakable From Selection
    ///
    /// Turns Blender exports into a ready-to-smash prefab.
    ///
    /// In the Project window select BOTH model files for one object:
    ///   - the intact model (one mesh), e.g. WineBottle.fbx
    ///   - its fractured version from Blender's Cell Fracture (many meshes), e.g. WineBottle_Fractured.fbx
    /// and run the menu item. You get:
    ///   - Prefabs/Fractured/WineBottle_Fractured.prefab: every piece with a convex collider, a rigidbody and its
    ///     share of the mass (measured from its volume), ready for the debris pool;
    ///   - Prefabs/Breakables/WineBottle.prefab: the intact object with a collider, a Rigidbody, and a Breakable
    ///     whose material and real-world mass are guessed from the name. Check both guesses in the Inspector.
    ///
    /// Select only the fractured model to build just the fractured prefab. Original models are never modified.
    ///
    /// A model from the kit's content pipeline (Assets/Models) has a manifest beside it, &lt;item&gt;.model.json: then the
    /// item is built from that (ItemBuilder), with its real material, measured mass, shells and glue graph; nothing is guessed.
    /// Export both from the same Blender file without moving either, so they line up exactly.
    /// </summary>
    public static class BreakableBuilder
    {
        public const string FracturedFolder = RageRoomSetup.Root + "/Prefabs/Fractured";
        public const string BreakablesFolder = RageRoomSetup.Root + "/Prefabs/Breakables";

        struct Guess
        {
            public readonly string[] words;
            public readonly string profile;
            public readonly float mass;      // kg, typical real-world value
            public readonly float strength;  // Breakable.strengthMultiplier
            public Guess(string profile, float mass, float strength, params string[] words)
            {
                this.words = words;
                this.profile = profile;
                this.mass = mass;
                this.strength = strength;
            }
        }

        // First match wins, so the more specific words come first. Masses are typical real objects.
        static readonly Guess[] Guesses =
        {
            new Guess(DefaultContent.LaminatedGlass, 13f, 1f, "windshield", "windscreen"),
            new Guess(DefaultContent.PorcelainHeavy, 35f, 1f, "toilet"),
            new Guess(DefaultContent.PorcelainHeavy, 20f, 0.8f, "sink", "basin"),
            new Guess(DefaultContent.Terracotta, 1f, 1f, "terracotta", "flowerpot", "flower_pot", "planter", "pot"),
            new Guess(DefaultContent.Electronics, 10f, 1f, "printer", "copier"),
            new Guess(DefaultContent.Electronics, 0.9f, 0.3f, "keyboard"),
            new Guess(DefaultContent.Electronics, 2.5f, 0.6f, "laptop"),
            new Guess(DefaultContent.Electronics, 18f, 1.2f, "crt"), // old tube TVs and monitors are heavy
            new Guess(DefaultContent.Electronics, 7f, 1f, "monitor", "television", "tv"),
            new Guess(DefaultContent.Electronics, 1f, 0.5f, "phone"),
            new Guess(DefaultContent.Electronics, 0.4f, 0.4f, "clock"),
            new Guess(DefaultContent.Glass, 1.5f, 0.8f, "ceiling", "pendant", "chandelier"), // what breaks is the glass shade
            new Guess(DefaultContent.Electronics, 2f, 0.6f, "lamp"), // before "desk" and "table": a desk lamp is not a desk
            new Guess(DefaultContent.Metal, 5f, 1f, "trash", "garbage", "dustbin", "rubbish"),
            new Guess(DefaultContent.WoodLight, 2.2f, 0.6f, "guitar"),
            new Guess(DefaultContent.WoodLight, 15f, 1.5f, "pallet"),
            new Guess(DefaultContent.WoodLight, 3f, 1f, "crate", "box"),
            new Guess(DefaultContent.WoodHeavy, 3f, 0.6f, "stool"),
            new Guess(DefaultContent.WoodHeavy, 5f, 0.8f, "chair"),
            new Guess(DefaultContent.WoodHeavy, 12f, 0.7f, "door"),
            new Guess(DefaultContent.WoodHeavy, 20f, 1.2f, "desk", "table"),
            new Guess(DefaultContent.Ceramic, 0.6f, 1f, "plate", "dish", "saucer"),
            new Guess(DefaultContent.Ceramic, 0.35f, 1f, "mug"),
            new Guess(DefaultContent.Ceramic, 0.2f, 0.7f, "teacup", "cup"),
            new Guess(DefaultContent.Ceramic, 2f, 1.3f, "gnome"),
            new Guess(DefaultContent.Ceramic, 1f, 1f, "figurine", "statue", "ceramic"),
            new Guess(DefaultContent.Glass, 6f, 1f, "mirror"),
            new Guess(DefaultContent.Glass, 1.5f, 2f, "vase"),
            new Guess(DefaultContent.Glass, 0.8f, 1.5f, "bowl"),
            new Guess(DefaultContent.Glass, 0.5f, 1f, "wine"),
            new Guess(DefaultContent.Glass, 0.3f, 1f, "beer"),
            new Guess(DefaultContent.Glass, 0.45f, 1f, "bottle"),
            new Guess(DefaultContent.Glass, 0.4f, 1f, "jar"),
            new Guess(DefaultContent.Glass, 0.25f, 0.5f, "glass", "tumbler"),
        };

        static readonly Guess Fallback = new Guess(DefaultContent.Ceramic, 1f, 1f);

        [MenuItem("Tools/Rage Room/3. Build Breakable From Selection", false, 3)]
        static void BuildFromSelection()
        {
            // A model from the kit's content pipeline has a manifest beside it: everything comes from that, nothing is guessed.
            foreach (GameObject go in Selection.gameObjects)
            {
                string manifest = ItemBuilder.ManifestFor(go);
                if (manifest == null) continue;
                BuildFromManifest(manifest);
                return;
            }

            GameObject intact = null, fractured = null;
            int intactCount = 0, fracturedCount = 0;
            foreach (GameObject go in Selection.gameObjects)
            {
                int meshes = go.GetComponentsInChildren<MeshFilter>(true).Length;
                if (meshes >= 2) { fractured = go; fracturedCount++; }
                else if (meshes == 1) { intact = go; intactCount++; }
            }

            if (fracturedCount != 1 || intactCount > 1)
            {
                EditorUtility.DisplayDialog("Rage Room",
                    "In the Project window, select the two model files for ONE object:\n\n" +
                    "  - the intact model (a single mesh)\n" +
                    "  - its fractured version from Blender's Cell Fracture (many meshes)\n\n" +
                    "Hold Ctrl to select both, then run this again. " +
                    "(Selecting just the fractured model builds only the fractured prefab.)", "OK");
                return;
            }

            // A project set up by an older kit gets any new presets here, with their sounds and effects.
            if (DefaultContent.EnsureMaterialPresets() > 0) DefaultContent.FillPresetContent();
            fractured = MarkNormalMaps(fractured);
            if (intact != null) intact = MarkNormalMaps(intact);

            GameObject fracturedPrefab = BuildFractured(fractured, out Bounds fracturedBounds);
            if (fracturedPrefab == null) return;

            if (intact == null)
            {
                Finish(fracturedPrefab,
                    "Built the fractured prefab:\n" + AssetDatabase.GetAssetPath(fracturedPrefab) + "\n\n" +
                    "Assign it to a Breakable's 'Fractured Prefab' slot. Tip: select the intact model together with " +
                    "the fractured one next time, and the whole breakable object is built for you.");
                return;
            }

            if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(intact)) || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(fractured)))
            {
                Finish(fracturedPrefab,
                    "Built the fractured prefab, but not the intact one: to build both, select the model FILES in the " +
                    "Project window rather than objects in the scene (so their positions are known to line up).");
                return;
            }

            GameObject breakable = BuildIntact(intact, fracturedPrefab.GetComponent<FragmentSet>(), fracturedBounds, false, out string notes);
            Finish(breakable != null ? breakable : fracturedPrefab, notes);
        }

        static void BuildFromManifest(string manifestPath)
        {
            if (!ItemBuilder.TryLoad(manifestPath, out ModelManifest m, out string error))
            {
                EditorUtility.DisplayDialog("Rage Room", $"Couldn't read the item's manifest: {error}", "OK");
                return;
            }
            GameObject prefab = ItemBuilder.EnsureItem(m, out bool built, out string problem);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog("Rage Room", $"Couldn't build '{m.id}' from its manifest: {problem}", "OK");
                return;
            }
            string path = AssetDatabase.GetAssetPath(prefab);
            var body = prefab.GetComponent<Rigidbody>();
            string text = built
                ? $"Built '{m.displayName}' from its manifest ({m.id}{ItemBuilder.ManifestSuffix}):\n{path}\n\n" +
                  $"Material {m.material} ({m.realMaterial}), {(body != null ? body.mass : 0f):0.###} kg: measured from its meshes, " +
                  $"within its real range of {m.massRange[0]:0.###}-{m.massRange[1]:0.###} kg.\n\nDrag the prefab into your scene to use it."
                : $"'{m.displayName}' was already built from its manifest, and is kept as you left it:\n{path}\n\n" +
                  "To build it again from the manifest, delete that prefab and run this again.";
            if (problem != null) text += "\n\nNote: " + problem;
            Finish(prefab, text);
        }

        [MenuItem("Tools/Rage Room/3. Build Breakable From Selection", true)]
        static bool CanBuildFromSelection() => Selection.activeGameObject != null;

        static void Finish(GameObject asset, string message)
        {
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            EditorUtility.DisplayDialog("Rage Room", message, "OK");
        }

        /// <summary>
        /// The ready-to-smash prefab for a pair of models, for tools that set up many at once (the test room): the one
        /// already in Prefabs/Breakables, used as you left it, or else a new one with its fractured prefab, built without
        /// dialogs. 'problem' says what went wrong (null if nothing did); the prefab is null if it couldn't be built.
        /// </summary>
        internal static GameObject EnsureBreakable(GameObject intact, GameObject fractured, out bool built, out string problem)
        {
            built = false;
            problem = null;
            intact = MarkNormalMaps(intact); // also for a prefab built before the builder did this
            fractured = MarkNormalMaps(fractured);
            var existing = AssetDatabase.LoadAssetAtPath<Breakable>($"{BreakablesFolder}/{intact.name}.prefab");
            if (existing != null) return existing.gameObject;

            GameObject fracturedPrefab = BuildFractured(fractured, out Bounds fracturedBounds, true, out problem);
            if (fracturedPrefab == null) return null;
            GameObject breakable = BuildIntact(intact, fracturedPrefab.GetComponent<FragmentSet>(), fracturedBounds, true, out string notes);
            if (breakable == null)
            {
                problem = notes;
                return null;
            }
            built = true;
            if (notes.Contains("WARNING")) problem = "its whole and fractured models don't line up; see the Console";
            return breakable;
        }

        // ---------------------------------------------------------------------------------- fractured

        /// <summary>
        /// Builds and saves the pool-ready fractured prefab. Returns null (with a message) if the model isn't fractured.
        /// 'bounds' is the size and position of all the pieces together, with the model at the origin.
        /// </summary>
        public static GameObject BuildFractured(GameObject source, out Bounds bounds)
        {
            GameObject prefab = BuildFractured(source, out bounds, false, out string problem);
            if (problem != null) EditorUtility.DisplayDialog("Rage Room", problem, "OK");
            return prefab;
        }

        /// <summary>'replace': save over a prefab of the same name (keeping its links) instead of adding a numbered copy.</summary>
        static GameObject BuildFractured(GameObject source, out Bounds bounds, bool replace, out string problem)
        {
            bounds = default;
            problem = null;
            if (source == null) return null;
            source = MakeReadable(source);

            GameObject copy = InstantiateCopy(source); // a throwaway copy, so the original is never touched
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            MeshFilter[] filters = copy.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length < 2)
            {
                Object.DestroyImmediate(copy);
                problem = $"'{source.name}' has {filters.Length} mesh(es). A fractured model should contain many pieces. " +
                          "In Blender: Object > Quick Effects > Cell Fracture, then export the pieces together as one FBX.";
                return null;
            }

            var root = new GameObject(source.name.EndsWith("_Fractured") ? source.name : source.name + "_Fractured");
            var set = root.AddComponent<FragmentSet>();
            var pieces = new List<Fragment>(filters.Length);
            var volumes = new List<float>(filters.Length);
            var boxes = new List<Bounds>(filters.Length);
            string itemName = source.name.EndsWith("_Fractured") ? source.name.Substring(0, source.name.Length - "_Fractured".Length) : source.name;
            RealMaterial material = DefaultContent.RealMaterialOf(GuessFor(itemName, out _).profile);
            float density = MaterialTable.Density(material);
            bool hasBounds = false;
            float totalVolume = 0f;
            int nonUniform = 0;

            foreach (MeshFilter filter in filters)
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                GameObject piece = filter.gameObject;
                piece.transform.SetParent(root.transform, true);
                if (!IsUniform(piece.transform.lossyScale)) nonUniform++;

                float volume = MeasureVolume(mesh, piece.transform.localToWorldMatrix, out Bounds pieceBounds);
                volumes.Add(volume);
                boxes.Add(pieceBounds);
                totalVolume += volume;
                if (!hasBounds)
                {
                    bounds = pieceBounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(pieceBounds);
                }

                foreach (Collider old in piece.GetComponents<Collider>()) Object.DestroyImmediate(old);
                var collider = piece.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true; // moving physics bodies need convex colliders

                // No Rigidbody: pieces ride on the item's body, or on a pooled group body once they come off.
                var body = piece.GetComponent<Rigidbody>();
                if (body != null) Object.DestroyImmediate(body);

                var fragment = piece.GetComponent<Fragment>();
                if (fragment == null) fragment = piece.AddComponent<Fragment>();
                fragment.PieceIndex = pieces.Count;
                fragment.LocalMass = PieceMass(mesh, piece.transform.lossyScale, density);
                pieces.Add(fragment);
            }

            for (int i = 0; i < pieces.Count; i++)
                pieces[i].VolumeFraction = totalVolume > 0f ? volumes[i] / totalVolume : 1f / pieces.Count;
            Vector3 itemSize = hasBounds ? bounds.size : new Vector3(0.3f, 0.3f, 0.3f);
            set.EditorSetup(pieces.ToArray(), itemSize);

            Object.DestroyImmediate(copy); // only empty leftover nodes remain in it

            RageRoomSetup.EnsureFolder(FracturedFolder);
            string path = $"{FracturedFolder}/{root.name}.prefab";
            if (!replace) path = AssetDatabase.GenerateUniqueAssetPath(path);
            string graphPath = path.Substring(0, path.Length - ".prefab".Length) + "_Graph.asset";
            set.EditorSetGraph(MakeGraph(source, itemName, pieces, boxes, volumes, material, itemSize, graphPath));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);

            if (nonUniform > 0)
            {
                Debug.LogWarning($"Rage Room: {nonUniform} piece(s) of '{source.name}' have non-uniform scale. " +
                                 "Apply scale in Blender (Ctrl+A > Scale) before exporting so colliders match exactly.", prefab);
            }
            if (pieces.Count > 120)
            {
                Debug.LogWarning($"Rage Room: '{source.name}' has {pieces.Count} pieces. That is most of the default debris budget (200) " +
                                 "for one object; 20-80 pieces usually looks just as good.", prefab);
            }
            return prefab;
        }

        /// <summary>
        /// The glue graph: from Blender's <c>&lt;item&gt;.break.json</c> beside the model when there is one and its pieces match
        /// (piece i is the mesh named <c>&lt;item&gt;_piece_&lt;i:000&gt;</c>), else from which pieces touch.
        /// </summary>
        static BreakGraph MakeGraph(GameObject source, string itemName, List<Fragment> pieces, List<Bounds> boxes, List<float> volumes,
            RealMaterial material, Vector3 size, string graphPath)
        {
            string modelPath = AssetDatabase.GetAssetPath(source);
            if (!string.IsNullOrEmpty(modelPath))
            {
                string jsonPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(modelPath) ?? "", itemName + ".break.json").Replace('\\', '/');
                if (System.IO.File.Exists(jsonPath))
                {
                    BreakGraph fromJson = BreakGraphImporter.EnsureGraph(jsonPath, graphPath, out string error);
                    if (fromJson != null && MatchPieces(fromJson, pieces)) return fromJson;
                    Debug.LogWarning(fromJson == null
                        ? $"Rage Room: {error}. Gluing '{itemName}' by which pieces touch instead."
                        : $"Rage Room: the pieces of '{itemName}' don't match the names in {itemName}.break.json. Gluing them by which pieces touch instead.");
                }
            }
            BreakGraph graph = BreakGraphImporter.FromBoxes(boxes, volumes, null, material, size, itemName + "_piece_");
            return BreakGraphImporter.Save(graph, graphPath);
        }

        /// <summary>Gives each fragment the index of its graph piece, by name. False if any piece has no match.</summary>
        static bool MatchPieces(BreakGraph graph, List<Fragment> pieces)
        {
            if (graph.pieces.Length != pieces.Count) return false;
            var index = new Dictionary<string, int>(graph.pieces.Length);
            for (int i = 0; i < graph.pieces.Length; i++) index[graph.pieces[i].name] = i;
            var found = new int[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
                if (!index.TryGetValue(pieces[i].name, out found[i])) return false;
            for (int i = 0; i < pieces.Count; i++) pieces[i].PieceIndex = found[i];
            return true;
        }

        /// <summary>A piece's mass properties in its own frame at real size (its scale applied to the mesh).</summary>
        internal static MassProperties PieceMass(Mesh mesh, Vector3 scale, float density)
        {
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = Vector3.Scale(vertices[i], scale);
            return MassProperties.FromMesh(vertices, mesh.triangles, density);
        }

        // ---------------------------------------------------------------------------------- intact

        static GameObject BuildIntact(GameObject source, FragmentSet fractured, Bounds fracturedBounds, bool replace, out string notes)
        {
            source = MakeReadable(source);

            var root = new GameObject(source.name); // stays at scale (1,1,1); the model underneath keeps its imported transform
            GameObject model = InstantiateCopy(source);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);

            MeshFilter filter = model.GetComponentInChildren<MeshFilter>(true);
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                Object.DestroyImmediate(root);
                notes = $"'{source.name}' has no mesh, so the intact prefab was not built.";
                return null;
            }

            foreach (Collider old in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(old);
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true; // a simple hull around the object; fine for bottles, plates, crates...

            Guess guess = GuessFor(source.name, out string matched);
            BreakableMaterialProfile profile = DefaultContent.Profile(guess.profile);

            var body = root.AddComponent<Rigidbody>();
            body.mass = guess.mass;
            // A lamp hanging from the ceiling stays put (kinematic) until it breaks; then its pieces fall.
            bool hangs = matched == "ceiling" || matched == "pendant" || matched == "chandelier";
            body.isKinematic = hangs;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // thrown objects must not pass through walls

            var breakable = root.AddComponent<Breakable>();
            breakable.profile = profile;
            breakable.massIfNoRigidbody = guess.mass;
            breakable.strengthMultiplier = guess.strength;
            bool crackOnly = profile != null && profile.breakMode == BreakMode.CrackOnly;
            breakable.fracturedPrefab = crackOnly ? null : fractured;
            breakable.graph = crackOnly || fractured == null ? null : fractured.Graph;

            // Do the two models line up? Compare where the intact mesh sits with where the pieces sit.
            MeasureVolume(mesh, filter.transform.localToWorldMatrix, out Bounds intactBounds);
            float size = Mathf.Max(intactBounds.size.magnitude, 1e-4f);
            bool misaligned = (intactBounds.center - fracturedBounds.center).magnitude > 0.1f * size
                              || Mathf.Abs(intactBounds.size.magnitude - fracturedBounds.size.magnitude) > 0.15f * size;

            RageRoomSetup.EnsureFolder(BreakablesFolder);
            string path = $"{BreakablesFolder}/{root.name}.prefab";
            if (!replace) path = AssetDatabase.GenerateUniqueAssetPath(path);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);

            var text = new System.Text.StringBuilder();
            text.AppendLine("Built a ready-to-smash prefab:");
            text.AppendLine(path);
            text.AppendLine();
            if (matched != null)
                text.AppendLine($"Guessed from the name ('{matched}'): material {guess.profile}, mass {guess.mass} kg.");
            else
                text.AppendLine($"Couldn't guess what this is from its name, so it starts as {guess.profile}, {guess.mass} kg.");
            text.AppendLine("Check both on the prefab: Breakable > Profile, and Rigidbody > Mass (real weights are listed in Docs/DESTRUCTION_SYSTEM.md).");
            if (crackOnly)
                text.AppendLine("\nThis material cracks instead of shattering (laminated glass), so no fractured prefab is used.");
            if (matched == "mirror")
                text.AppendLine("\nFor a mirror fixed to a wall, tick 'Is Kinematic' on its Rigidbody.");
            if (hangs)
                text.AppendLine("\nIt hangs from the ceiling, so its Rigidbody is kinematic: it stays up until it breaks, then its pieces fall. " +
                                "If its cable and canopy are a separate model, put that at the same spot.");
            if (misaligned)
                text.AppendLine("\nWARNING: the intact and fractured models don't line up (different position or size). " +
                                "Export both from the same Blender file without moving either, then build again.");
            text.AppendLine("\nDrag the prefab into your scene to use it.");
            notes = text.ToString();
            if (misaligned) Debug.LogWarning($"Rage Room: intact and fractured models for '{source.name}' don't line up.", prefab);
            return prefab;
        }

        static Guess GuessFor(string name, out string matched)
        {
            string lower = name.ToLowerInvariant();
            foreach (Guess guess in Guesses)
                foreach (string word in guess.words)
                    if (lower.Contains(word))
                    {
                        matched = word;
                        return guess;
                    }
            matched = null;
            return Fallback;
        }

        // ---------------------------------------------------------------------------------- shared helpers

        /// <summary>Readable meshes let Unity cook the colliders reliably and let us measure volumes.</summary>
        internal static GameObject MakeReadable(GameObject source)
        {
            string assetPath = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(assetPath)) return source;
            if (AssetImporter.GetAtPath(assetPath) is ModelImporter importer && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                GameObject reloaded = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (reloaded != null) return reloaded;
            }
            return source;
        }

        const string NormalMapProperty = "_BumpMap"; // URP Lit and the built-in Standard shader both use this name

        /// <summary>
        /// Unity's FBX import puts a model's normal map on its material but imports the texture as a plain one, and a
        /// normal map that isn't marked as one shades wrongly (the material Inspector offers "Fix Now"). This marks every
        /// texture the model's materials use as their normal map, and re-imports it so the change takes effect.
        /// Returns the model, loaded again if anything was re-imported.
        /// </summary>
        internal static GameObject MarkNormalMaps(GameObject model)
        {
            if (model == null) return null;
            // Collect first: re-importing a texture can re-import the models that use it, replacing their objects.
            var unmarked = new List<TextureImporter>();
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !material.HasProperty(NormalMapProperty)) continue;
                    Texture texture = material.GetTexture(NormalMapProperty);
                    if (texture == null) continue;
                    string texturePath = AssetDatabase.GetAssetPath(texture);
                    if (string.IsNullOrEmpty(texturePath)) continue;
                    if (AssetImporter.GetAtPath(texturePath) is TextureImporter importer
                        && importer.textureType != TextureImporterType.NormalMap && !unmarked.Contains(importer))
                        unmarked.Add(importer);
                }
            if (unmarked.Count == 0) return model;

            string modelPath = AssetDatabase.GetAssetPath(model);
            foreach (TextureImporter importer in unmarked)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
            GameObject reloaded = string.IsNullOrEmpty(modelPath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            return reloaded != null ? reloaded : model;
        }

        /// <summary>A free-standing copy of a model or scene object, with no link back to the original.</summary>
        internal static GameObject InstantiateCopy(GameObject source)
        {
            bool isAsset = !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(source));
            GameObject copy = isAsset ? PrefabUtility.InstantiatePrefab(source) as GameObject : null;
            if (copy == null) copy = Object.Instantiate(source);
            if (PrefabUtility.IsPartOfPrefabInstance(copy))
                PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            return copy;
        }

        /// <summary>
        /// Volume of a closed mesh (sum of signed tetrahedra), in the space given by 'toWorld'.
        /// Falls back to half the bounding box for open or broken meshes.
        /// </summary>
        internal static float MeasureVolume(Mesh mesh, Matrix4x4 toWorld, out Bounds bounds)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            var world = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++) world[i] = toWorld.MultiplyPoint3x4(vertices[i]);

            bounds = new Bounds(world.Length > 0 ? world[0] : Vector3.zero, Vector3.zero);
            for (int i = 1; i < world.Length; i++) bounds.Encapsulate(world[i]);

            // Measuring relative to a nearby point keeps floating-point error small.
            Vector3 origin = bounds.center;
            double volume = 0;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Vector3 a = world[triangles[t]] - origin;
                Vector3 b = world[triangles[t + 1]] - origin;
                Vector3 c = world[triangles[t + 2]] - origin;
                volume += Vector3.Dot(a, Vector3.Cross(b, c));
            }
            volume = System.Math.Abs(volume) / 6.0;

            float boxVolume = bounds.size.x * bounds.size.y * bounds.size.z;
            if (volume <= 1e-12 || volume > boxVolume * 1.01f) return Mathf.Max(boxVolume * 0.5f, 1e-9f);
            return (float)volume;
        }

        internal static bool IsUniform(Vector3 scale)
        {
            float max = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            float tolerance = 1e-3f * Mathf.Max(max, 1e-6f);
            return Mathf.Abs(Mathf.Abs(scale.x) - Mathf.Abs(scale.y)) < tolerance
                && Mathf.Abs(Mathf.Abs(scale.y) - Mathf.Abs(scale.z)) < tolerance;
        }
    }
}
