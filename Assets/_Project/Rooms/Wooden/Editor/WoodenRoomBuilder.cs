using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace RageRoom.WoodenRoom
{
    /// <summary>
    /// Builds Assets/_Project/Rooms/Wooden/WoodenRoom.unity from the exported study (Tools/ContentGen/wooden):
    /// materials from materials.json, the two models, warm late-afternoon light, and a lightmap bake.
    /// Separate from the Rage Room: nothing here touches its scene or settings.
    /// </summary>
    public static class WoodenRoomBuilder
    {
        const string Root = "Assets/_Project/Rooms/Wooden";
        const string ScenePath = Root + "/WoodenRoom.unity";

        [Serializable] class Mat { public string name, albedo, normal, mask; public float[] color; public float metallic, roughness, tiling; public bool cutout; }
        [Serializable] class Manifest { public Mat[] materials; }

        static Vector3 _o, _x, _y;
        /// <summary>A point given in the Blender study's coordinates (x right, y forward, z up), in this scene.</summary>
        static Vector3 P(float x, float y, float z) => _o + x * (_x - _o) + y * (_y - _o) + z * Vector3.up * (_x - _o).magnitude;
        static Vector3 D(float x, float y, float z) => (P(x, y, z) - _o).normalized;

        [MenuItem("Rage Room/Build Wooden Room", priority = 40)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ImportSettings();
            Dictionary<string, Material> materials = Materials();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var env = new GameObject("Wooden Room");
            GameObject arch = Spawn("wooden_arch", env.transform, materials);
            GameObject props = Spawn("wooden_props", env.transform, materials);
            Measure(arch);
            DeskLitter(arch, env.transform); // before the shell is marked static and given colliders
            MarkStatic(arch, ReceiveGI.Lightmaps);
            MarkStatic(props, ReceiveGI.LightProbes); // small and soon breakable: probes, not lightmap space

            Stones(env.transform, arch);
            Lights(env.transform);
            SunShafts(env.transform);
            WindowSky(env.transform);
            BackWall(env.transform, materials);
            _reflections = Probes(env.transform);
            PostProcessing(env.transform);
            Solid(arch);
            DropOverhangingBooks(props);
            Solid(props);
            Breakables(env.transform);
            Unstick(env.transform.Find("Breakables"));
            // The player starts just inside the door end, facing the desk; the camera and listener are the player's.
            Vector3 ahead = D(0, 1, 0);
            EditorTools.TestRoomBuilder.MakePlayable(P(0, 1.2f, 0.02f), Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, ScenePath);
            EditorTools.WoodContent.PlaceLogs(env.transform, (x, y) => P(x, y, 0f)); // the logs to chop
            GiveObjects(env);
            SettleLoose(env.transform);

            PlayerShadow(materials);
            GiveSounds(env);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Bake();
            BakeReflections(); // after the light, so the reflections show it
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[WoodenRoom] built " + ScenePath);
        }

        /// <summary>
        /// Gives the finished room its floor, wall and furniture sounds, its reverb and its room tone without building it again: nothing moves and the baked
        /// light stays. Building the room does the same. Also for -executeMethod, on a project nobody has open.
        /// </summary>
        [MenuItem("Rage Room/Give Wooden Room Its Sounds", priority = 41)]
        public static void GiveSounds()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Wooden Room");
            if (env == null) { Debug.LogError("[WoodenRoom] no \"Wooden Room\" in " + ScenePath + ": build it first"); return; }
            GiveSounds(env);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        /// <summary>
        /// Stands the finished room's new objects (Data/Rooms/WoodenRoom.objects.json), its logs and its loose paper in it
        /// without building it again: nothing else moves and the baked light stays. Doing it again puts them back as the file says.
        /// Building the room does the same. Also for -executeMethod, on a project nobody has open.
        /// </summary>
        [MenuItem("Rage Room/Give Wooden Room Its Objects", priority = 41)]
        public static void GiveObjects()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Wooden Room");
            if (env == null) { Debug.LogError("[WoodenRoom] no \"Wooden Room\" in " + ScenePath + ": build it first"); return; }
            Measure(env);
            EditorTools.WoodContent.PlaceLogs(env.transform, (x, y) => P(x, y, 0f)); // where the logs' own file says: new objects may need their place
            GiveObjects(env);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        static void GiveObjects(GameObject env)
        {
            int n = EditorTools.RoomObjects.Place(env.transform, P);
            Unstick(env.transform.Find("Objects"));
            Debug.Log($"[WoodenRoom] {n} new objects stand in the room");
        }

        /// <summary>Finds where the study's origin and axes are in this scene, from the three markers in the shell.</summary>
        static void Measure(GameObject root)
        {
            _o = Find(root, "marker_origin").position;
            _x = Find(root, "marker_x").position;
            _y = Find(root, "marker_y").position;
        }

        static void GiveSounds(GameObject env)
        {
            Transform stones = env.transform.Find("Stone floor");
            int n = EditorTools.RoomSounds.Give(env, stones != null ? stones.GetComponent<MeshFilter>().sharedMesh : null);
            // The reflections' box is the room itself, wall to wall.
            var box = env.GetComponentInChildren<ReflectionProbe>(true);
            if (box != null) EditorTools.RoomSounds.GiveAir(env.transform, "wooden_room", new Bounds(box.transform.position + box.center, box.size));
            else Debug.LogWarning("[WoodenRoom] no reflection probe, so the room's size is not known: no reverb and no room tone");
            Debug.Log($"[WoodenRoom] {n} parts of the room have their sound" + (stones == null ? ", no stone patches found" : ""));
        }

        // ---- assets -------------------------------------------------------------------------------

        static void ImportSettings()
        {
            AssetDatabase.Refresh();
            foreach (string path in Directory.GetFiles(Root + "/Textures"))
            {
                if (path.EndsWith(".meta")) continue;
                var ti = AssetImporter.GetAtPath(path.Replace('\\', '/')) as TextureImporter;
                if (ti == null) continue;
                bool normal = path.Contains("_nor"), data = path.EndsWith("_ms.png");
                TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType == type && ti.sRGBTexture == !(normal || data) && ti.maxTextureSize == 1024) continue;
                ti.textureType = type;
                ti.sRGBTexture = !(normal || data);
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
            foreach (string model in new[] { "wooden_arch", "wooden_props" })
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath(Root + "/Models/" + model + ".fbx");
                if (mi.generateSecondaryUV) continue;
                mi.generateSecondaryUV = true;
                mi.SaveAndReimport();
            }
        }

        static Texture2D Tex(string file) =>
            string.IsNullOrEmpty(file) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + file);

        static Dictionary<string, Material> Materials()
        {
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Root + "/materials.json"));
            Directory.CreateDirectory(Root + "/Materials");
            var all = new Dictionary<string, Material>();
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (Mat m in manifest.materials)
            {
                string path = Root + "/Materials/" + m.name + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, path); }
                mat.shader = lit;
                mat.enableInstancing = true;
                // The study's numbers are linear; a material colour is given in sRGB.
                Color tint = new Color(m.color[0], m.color[1], m.color[2]).gamma;
                // Golden pine and a polished plank floor, as in the reference video.
                bool floor = m.name.StartsWith("old_wooden_floor");
                string albedo = m.albedo, normalName = m.normal, maskName = m.mask;
                if (floor) { albedo = "walnut_veneer_diff.jpg"; normalName = "walnut_veneer_nor.jpg"; maskName = ""; tint = FloorTint; }
                else if (m.name.Contains("veneer")) tint *= VeneerTint;
                mat.SetColor("_BaseColor", tint);
                mat.SetTexture("_BaseMap", Tex(albedo));
                mat.SetTextureScale("_BaseMap", Vector2.one * m.tiling);
                Texture2D normal = Tex(normalName), mask = Tex(maskName);
                mat.SetTexture("_BumpMap", normal);
                Keyword(mat, "_NORMALMAP", normal != null);
                mat.SetTexture("_MetallicGlossMap", mask);
                Keyword(mat, "_METALLICSPECGLOSSMAP", mask != null);
                mat.SetFloat("_Metallic", m.metallic);
                mat.SetFloat("_Smoothness", floor ? 0.78f : mask != null ? 1f : 1f - m.roughness);
                mat.SetFloat("_AlphaClip", m.cutout ? 1f : 0f);
                mat.SetFloat("_Cull", m.cutout ? 0f : 2f);
                Keyword(mat, "_ALPHATEST_ON", m.cutout);
                EditorUtility.SetDirty(mat);
                all[m.name] = mat;
            }
            AssetDatabase.SaveAssets();
            return all;
        }

        static void Keyword(Material mat, string keyword, bool on)
        {
            if (on) mat.EnableKeyword(keyword);
            else mat.DisableKeyword(keyword);
        }

        static GameObject Spawn(string model, Transform parent, Dictionary<string, Material> materials)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/" + model + ".fbx"));
            go.transform.SetParent(parent, false);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                Material[] slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] != null && materials.TryGetValue(slots[i].name, out Material found)) slots[i] = found;
                r.sharedMaterials = slots;
            }
            return go;
        }

        static Transform Find(GameObject root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>()) if (t.name == name) return t;
            throw new InvalidOperationException("missing " + name + " in " + root.name);
        }

        static void MarkStatic(GameObject root, ReceiveGI gi)
        {
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>())
            {
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic
                    | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                r.receiveGI = gi;
            }
        }

        // ---- light --------------------------------------------------------------------------------

        static readonly float[] WindowY = { 3.0f, 4.75f, 8.35f };

        // Warm comes from the lamp and the sun. The daylight from the windows, the fill and the ambient are near neutral, and the
        // wood is only lightly tinted: stacked warm colours turned every wood and the brass the same orange.
        static readonly Color SunColour = new Color(1f, 0.86f, 0.68f), WindowColour = new Color(0.92f, 0.95f, 1f),
            FillColour = new Color(0.95f, 0.93f, 0.92f), AmbientColour = new Color(0.12f, 0.115f, 0.11f),
            VeneerTint = new Color(1.2f, 1.15f, 1f), FloorTint = new Color(0.92f, 0.84f, 0.74f);

        /// <summary>
        /// Gives the finished room the colours above without building it again, then bakes its light and reflections once.
        /// Nothing moves. Also for -executeMethod, on a project nobody has open.
        /// </summary>
        [MenuItem("Rage Room/Recolour Wooden Room and Bake", priority = 42)]
        public static void Recolour()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Materials();
            EditorTools.RoomObjects.TintGoldSkins();
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Wooden Room");
            if (env == null) { Debug.LogError("[WoodenRoom] no \"Wooden Room\" in " + ScenePath + ": build it first"); return; }
            RecolourLights(env);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Bake();
            _reflections = env.GetComponentInChildren<ReflectionProbe>();
            BakeReflections();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[WoodenRoom] recoloured and baked");
        }

        static void RecolourLights(GameObject env)
        {
            RenderSettings.ambientLight = AmbientColour;
            foreach (Light light in env.GetComponentsInChildren<Light>(true))
            {
                if (light.name == "Sun") light.color = SunColour;
                else if (light.name == "Window glow") light.color = WindowColour;
                else if (light.name == "Room fill") light.color = FillColour;
                else continue; // the chandelier stays warm
                EditorUtility.SetDirty(light);
            }
        }

        static Light NewLight(Transform parent, string name, LightType type, Vector3 at, Color color, float intensity, LightmapBakeType bake)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = at;
            light.type = type;
            light.color = color;
            light.intensity = intensity;
            light.lightmapBakeType = bake;
            return light;
        }

        /// <summary>The way the sunlight travels, in the study's coordinates: down enough to land on the floor.</summary>
        static readonly Vector3 SunWay = new Vector3(1f, 0.40f, -0.45f);

        static void Lights(Transform parent)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientColour;
            RenderSettings.skybox = null;

            Light sun = NewLight(parent, "Sun", LightType.Directional, P(-9, 3, 6), SunColour, 7f, LightmapBakeType.Mixed);
            sun.transform.rotation = Quaternion.LookRotation(D(SunWay.x, SunWay.y, SunWay.z));
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            foreach (float y in WindowY)
            {
                Light window = NewLight(parent, "Window glow", LightType.Rectangle, P(-4.45f, y, 2.2f), WindowColour, 6f, LightmapBakeType.Baked);
                window.areaSize = new Vector2(1.2f, 2.3f);
                window.transform.rotation = Quaternion.LookRotation(D(1, 0, 0));
            }
            Light fill = NewLight(parent, "Room fill", LightType.Rectangle, P(0, -1f, 2.8f), FillColour, 2.2f, LightmapBakeType.Baked);
            fill.areaSize = new Vector2(4f, 2f);
            fill.transform.rotation = Quaternion.LookRotation(D(0, 1, -0.2f));
            Light lamp = NewLight(parent, "Chandelier", LightType.Point, P(0.1f, 7f, 3.05f), new Color(1f, 0.70f, 0.42f), 4f, LightmapBakeType.Mixed);
            lamp.range = 8f;
        }

        /// <summary>Sun shafts as faint additive sheets along the sun's way in: cheap on a phone, unlike real fog.</summary>
        static void SunShafts(Transform parent)
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float across = Mathf.Sin(Mathf.PI * (y + 0.5f) / 64f), along = 1f - (x + 0.5f) / 64f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, across * across * along));
            }
            File.WriteAllBytes(Root + "/shaft.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Root + "/shaft.png");

            string path = Root + "/Materials/SunShaft.mat";
            Shader unlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(unlit); AssetDatabase.CreateAsset(mat, path); }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/shaft.png"));
            mat.SetColor("_BaseColor", new Color(1f, 0.82f, 0.55f, 0.11f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            Vector3 way = D(SunWay.x, SunWay.y, SunWay.z);
            foreach (float y in WindowY)
            for (int k = 0; k < 3; k++)
            {
                float z = 1.4f + k * 0.75f;
                Vector3 a = P(-4.2f, y - 0.55f, z), b = P(-4.2f, y + 0.55f, z);
                Vector3 reach = way * ((a.y - P(0, 0, 0).y) / -way.y); // down to where the light lands on the floor
                var mesh = new Mesh
                {
                    name = "shaft",
                    vertices = new[] { a, b, b + reach, a + reach },
                    uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
                    colors = new[] { Color.white, Color.white, Color.white, Color.white },
                    triangles = new[] { 0, 1, 2, 0, 2, 3 },
                };
                var go = new GameObject("Sun shaft", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        /// <summary>Pixels along a side of the reflections' cube: sharp enough to make out the windows and the desk in the axe, 2 MB compressed. 1024 is 8 MB.</summary>
        const int ReflectionSize = 512;
        static ReflectionProbe _reflections;

        static ReflectionProbe Probes(Transform parent)
        {
            var points = new List<Vector3>();
            for (float x = -3.6f; x <= 3.61f; x += 1.2f)
            for (float y = 0f; y <= 9.6f; y += 1.2f)
            foreach (float z in new[] { 0.3f, 1.4f, 2.6f, 3.6f })
                points.Add(P(x, y, z));
            var group = new GameObject("Light probes").AddComponent<LightProbeGroup>();
            group.transform.SetParent(parent, false);
            group.probePositions = points.ToArray();

            var reflection = new GameObject("Reflection probe").AddComponent<ReflectionProbe>();
            reflection.transform.SetParent(parent, false);
            reflection.transform.position = P(0, 5, 1.8f);
            // A picture of the finished room, furniture and all (a Baked probe leaves out everything that can move or break).
            reflection.mode = ReflectionProbeMode.Custom;
            reflection.renderDynamicObjects = true;
            reflection.resolution = ReflectionSize;
            reflection.hdr = true;
            reflection.clearFlags = ReflectionProbeClearFlags.SolidColor;
            reflection.backgroundColor = Color.black;
            reflection.nearClipPlane = 0.05f;
            reflection.farClipPlane = 25f;
            // 10 cm past the walls, so a surface against one doesn't fade to the (empty) sky.
            Vector3 size = P(4.3f, 11.5f, 4.2f) - P(-4.3f, 0, 0);
            reflection.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) + Vector3.one * 0.2f;
            reflection.center = P(0, 4.25f, 2.05f) - reflection.transform.position;
            reflection.blendDistance = 0.05f;
            reflection.boxProjection = true;
            return reflection;
        }

        static void BakeReflections()
        {
            // You (your hands and what they hold) stand in the room only while playing.
            Camera camera = Camera.main;
            GameObject player = camera == null ? null : camera.transform.root.gameObject;
            if (player != null) player.SetActive(false);
            try { EditorTools.TestRoomBuilder.BakeReflections(_reflections, Root + "/Reflections.exr"); }
            finally { if (player != null) player.SetActive(true); }
        }

        static void PostProcessing(Transform parent)
        {
            string path = Root + "/WoodenRoomPost.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            T Add<T>() where T : VolumeComponent
            {
                T c = profile.Add<T>(true);
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }
            Add<Tonemapping>().mode.value = TonemappingMode.ACES;
            var bloom = Add<Bloom>();
            bloom.threshold.value = 0.95f;
            bloom.intensity.value = 0.55f;
            var colour = Add<ColorAdjustments>();
            colour.postExposure.value = 0.7f;
            colour.contrast.value = 14f;
            colour.saturation.value = 4f;
            Add<WhiteBalance>().temperature.value = 8f;
            Add<Vignette>().intensity.value = 0.25f;
            AssetDatabase.SaveAssets();

            var volume = new GameObject("Post processing").AddComponent<Volume>();
            volume.transform.SetParent(parent, false);
            volume.sharedProfile = profile;
        }

        [System.Serializable] sealed class Pose { public string id; public float x, y, z, yaw, scale; }
        [System.Serializable] sealed class Poses { public Pose[] items; }

        /// <summary>Everything that breaks, each where the Blender study stood it (layout.json).</summary>
        static void Breakables(Transform parent)
        {
            var group = new GameObject("Breakables").transform;
            group.SetParent(parent, false);
            var layout = JsonUtility.FromJson<Poses>("{\"items\":" + File.ReadAllText(Root + "/layout.json") + "}");
            Vector3 front = D(0, -1, 0);
            Quaternion facing = Quaternion.LookRotation(new Vector3(front.x, 0f, front.z).normalized);
            foreach (Pose p in layout.items)
            {
                bool hung = p.id == "wd_painting" || p.id == "wd_shield" || p.id == "wd_sconce" || p.id == "wd_chandelier";
                GameObject item = EditorTools.TestRoomBuilder.PlaceItem(p.id, group, P(p.x, p.y, p.z), Quaternion.AngleAxis(-p.yaw, Vector3.up) * facing,
                    p.scale, hung, out string problem);
                if (problem != null) Debug.LogWarning("[WoodenRoom] " + p.id + ": " + problem);
                if (p.id == "wd_flying_vase" && item != null) StandUpright(item.transform, P(p.x, p.y, p.z));
            }
        }

        /// <summary>The cup, papers and scrolls came baked into the shell: make them things that fall when the desk breaks.</summary>
        /// <summary>A bright sky behind each arched window, so the light is seen to come from somewhere.</summary>
        static void WindowSky(Transform parent)
        {
            var tex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 4; x++)
                tex.SetPixel(x, y, Color.Lerp(new Color(1f, 0.78f, 0.45f), new Color(1f, 0.96f, 0.86f), y / 63f));
            File.WriteAllBytes(Root + "/sky.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Root + "/sky.png");

            string path = Root + "/Materials/WindowSky.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/sky.png"));
            mat.SetColor("_BaseColor", new Color(2.4f, 2.2f, 1.9f, 1f)); // over 1, so it blooms
            mat.SetFloat("_Cull", 0f);

            float[] widths = { 1.3f, 1.35f, 1.3f }; // as the study builds them, from 0.98 up to the top of the arch
            for (int i = 0; i < WindowY.Length; i++)
            {
                float y = WindowY[i], half = widths[i] * 0.5f, top = 2.85f + half;
                var mesh = new Mesh
                {
                    name = "sky",
                    vertices = new[] { P(-4.43f, y - half, 0.98f), P(-4.43f, y - half, top), P(-4.43f, y + half, top), P(-4.43f, y + half, 0.98f) },
                    uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
                    triangles = new[] { 0, 1, 2, 0, 2, 3 },
                };
                var go = new GameObject("Window sky", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off; // or it would shut the sun out
                r.receiveShadows = false;
            }
        }

        /// <summary>The player has no body to see, only hands: this one is never drawn and only throws a shadow.</summary>
        static void PlayerShadow(Dictionary<string, Material> materials)
        {
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            var body = new GameObject("Player shadow body");
            body.transform.SetParent(player.transform, false);
            void Part(PrimitiveType shape, float x, float y, float wide, float tall, float deep)
            {
                GameObject part = GameObject.CreatePrimitive(shape);
                UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
                part.transform.SetParent(body.transform, false);
                part.transform.localPosition = new Vector3(x, y, -0.05f);
                part.transform.localScale = new Vector3(wide, tall, deep);
                var r = part.GetComponent<MeshRenderer>();
                r.sharedMaterial = materials.Values.First();
                r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                r.receiveShadows = false;
            }
            Part(PrimitiveType.Capsule, -0.11f, 0.45f, 0.17f, 0.45f, 0.17f); // legs
            Part(PrimitiveType.Capsule, 0.11f, 0.45f, 0.17f, 0.45f, 0.17f);
            Part(PrimitiveType.Capsule, 0f, 1.17f, 0.42f, 0.36f, 0.26f);     // trunk
            Part(PrimitiveType.Capsule, -0.27f, 1.15f, 0.11f, 0.33f, 0.11f); // arms
            Part(PrimitiveType.Capsule, 0.27f, 1.15f, 0.11f, 0.33f, 0.11f);
            Part(PrimitiveType.Sphere, 0f, 1.66f, 0.23f, 0.25f, 0.23f);      // head
        }

        /// <summary>The study leaves the end behind the camera open, like a stage set; in the game you can turn round.</summary>
        static void BackWall(Transform parent, Dictionary<string, Material> materials)
        {
            Material Pick(string name) => materials.First(m => m.Key.Contains(name)).Value;
            void Box(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material material)
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube); // with its collider: this is what stops you
                box.name = name;
                box.transform.SetParent(parent, false);
                Vector3 a = P(x0, y0, z0), b = P(x1, y1, z1);
                box.transform.position = (a + b) * 0.5f;
                box.transform.rotation = Quaternion.LookRotation(D(0, 1, 0));
                box.transform.localScale = new Vector3((x1 - x0) * (P(1, 0, 0) - P(0, 0, 0)).magnitude,
                    Mathf.Abs(b.y - a.y), (y1 - y0) * (P(0, 1, 0) - P(0, 0, 0)).magnitude);
                box.GetComponent<MeshRenderer>().sharedMaterial = material;
                MarkStatic(box, ReceiveGI.LightProbes);
            }
            Box("Back wall", -4.5f, 4.5f, -1.75f, -1.5f, 0f, 4.1f, Pick("smoked_walnut"));
            Box("Back wall panel", -4.25f, 4.25f, -1.5f, -1.44f, 0.1f, 0.9f, Pick("american_walnut"));
            Box("Back wall rail", -4.25f, 4.25f, -1.5f, -1.41f, 0.95f, 1.05f, Pick("walnut_veneer"));
        }

        static void DeskLitter(GameObject arch, Transform parent)
        {
            var desk = new Bounds(P(-1.22f, 7.54f, 0.82f), Vector3.zero); // the top of the writing desk, in the study's terms
            desk.Encapsulate(P(1.46f, 8.56f, 1.02f));
            var group = new GameObject("Desk litter").transform;
            group.SetParent(parent, false);
            int n = 0;
            foreach (MeshFilter f in arch.GetComponentsInChildren<MeshFilter>())
                n += EditorTools.LooseParts.Split(f.gameObject, desk, group).Count;
            if (n == 0) Debug.LogWarning("[WoodenRoom] nothing found lying on the desk");
            else Debug.Log($"[WoodenRoom] {n} things on the desk can fall");
        }

        /// <summary>Stone patches over part of the floorboards (see StoneFloor).</summary>
        static void Stones(Transform parent, GameObject arch)
        {
            var bounds = new Bounds();
            bool found = false;
            foreach (MeshRenderer r in arch.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("old_wooden_floor")) continue;
                if (found) bounds.Encapsulate(r.bounds); else bounds = r.bounds;
                found = true;
            }
            if (!found) { Debug.LogWarning("[WoodenRoom] no floorboards found: no stone patches"); return; }

            string path = Root + "/Materials/stone_floor.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = lit;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", Tex("stone_atlas_diff.jpg"));
            mat.SetTexture("_BumpMap", Tex("stone_atlas_nor.jpg"));
            Keyword(mat, "_NORMALMAP", true);
            mat.SetTexture("_MetallicGlossMap", Tex("stone_atlas_rough_ms.png"));
            Keyword(mat, "_METALLICSPECGLOSSMAP", true);
            mat.SetFloat("_Smoothness", 0.85f);
            EditorUtility.SetDirty(mat);

            float width = bounds.size.x, length = bounds.size.z;
            var corner = new Vector3(bounds.min.x, bounds.max.y, bounds.min.z);
            var go = new GameObject("Stone floor");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = EditorTools.StoneFloor.Build(EditorTools.StoneFloor.Layout(width, length, 911), corner, width, length);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            MarkStatic(go, ReceiveGI.Lightmaps);
        }

        // The study placed some things a little inside shelves and each other; physics would fling them apart on the
        // first frame. Move each loose item out along the shortest way until nothing overlaps it.
        static void Unstick(Transform group)
        {
            Physics.SyncTransforms();
            foreach (Rigidbody body in group.GetComponentsInChildren<Rigidbody>())
            {
                if (body.isKinematic) continue; // hung on a wall
                if (!EditorTools.Unstuck.Clear(body)) Debug.LogWarning("[WoodenRoom] still overlapping: " + body.name);
            }
        }

        // What still overlaps a shelf or an arch is shoved out the first time something wakes it. So the physics runs
        // once here for what stands on the wall shelves, each is saved where it comes to rest, and what can't stay
        // near its place is left out. Things on the floor and tables are held still and stay as they were.
        const float SettleReach = 0.25f, SettleTilt = 5f, ShelfHeight = 1.4f; // m

        static void SettleLoose(Transform room)
        {
            var loose = new System.Collections.Generic.List<GameObject>();
            var was = new System.Collections.Generic.List<Vector3>();
            var stood = new System.Collections.Generic.List<Quaternion>();
            foreach (Breakable thing in room.GetComponentsInChildren<Breakable>())
            {
                var body = thing.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic || thing.GetComponent<Joint>() != null) continue;
                if (body.worldCenterOfMass.y < ShelfHeight) continue;
                loose.Add(thing.gameObject);
                was.Add(body.worldCenterOfMass);
                stood.Add(body.transform.rotation);
            }
            EditorTools.EditorSettle.Settle(loose, 4f);
            Physics.SyncTransforms();
            for (int i = 0; i < loose.Count; i++)
            {
                float moved = Vector3.Distance(loose[i].GetComponent<Rigidbody>().worldCenterOfMass, was[i]);
                float tipped = Quaternion.Angle(loose[i].transform.rotation, stood[i]);
                if (moved <= SettleReach && tipped <= SettleTilt) continue;
                Debug.LogWarning($"[WoodenRoom] left out, it would not stay: {loose[i].name} at {was[i]:F2} (went {moved:F2} m, tipped {tipped:F0} deg)");
                UnityEngine.Object.DestroyImmediate(loose[i]);
            }
        }

        /// <summary>The study posed the vase falling, tipped 38 degrees (study.py: "the vase mid-air"). It stands on the
        /// desk here: turned upright, its foot where the study put it.</summary>
        static void StandUpright(Transform vase, Vector3 foot)
        {
            const float Tip = 38f * Mathf.Deg2Rad, Turn = 0.3f; // study.py: rz 0.3, tilted 38 degrees
            Vector3 lean = D(Mathf.Cos(Turn) * Mathf.Sin(Tip), Mathf.Sin(Turn) * Mathf.Sin(Tip), Mathf.Cos(Tip));
            vase.rotation = Quaternion.FromToRotation(lean, Vector3.up) * vase.rotation;

            var points = new System.Collections.Generic.List<Vector3>();
            foreach (MeshFilter f in vase.GetComponentsInChildren<MeshFilter>())
            {
                var shown = f.GetComponent<Renderer>();
                if (shown == null || !shown.enabled) continue;
                foreach (Vector3 v in f.sharedMesh.vertices) points.Add(f.transform.TransformPoint(v));
            }
            float low = float.MaxValue;
            foreach (Vector3 v in points) low = Mathf.Min(low, v.y);
            Vector3 sum = Vector3.zero; int count = 0;
            foreach (Vector3 v in points)
                if (v.y < low + 0.01f) { sum += v; count++; }
            Vector3 under = sum / count;
            vase.position += new Vector3(foot.x - under.x, foot.y - low, foot.z - under.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(vase);
        }

        /// <summary>The study lays rows of books of one length, so a row can run past the end of its bookcase and hang in
        /// front of a column with no shelf under it. Those rows are taken out.</summary>
        static void DropOverhangingBooks(GameObject props)
        {
            const float CaseEnd = 1.75f, BackWall = -9f; // m: the back bookcases start 1.8 m either side of the middle
            foreach (MeshRenderer r in props.GetComponentsInChildren<MeshRenderer>())
            {
                Bounds b = r.bounds;
                if (!r.name.StartsWith("book_encyclopedia") || b.center.z > BackWall) continue;
                if (b.min.x < CaseEnd && b.max.x > -CaseEnd) r.gameObject.SetActive(false);
            }
        }

        /// <summary>Walls and furniture you can't walk or swing through. Nothing here breaks yet.</summary>
        static void Solid(GameObject root)
        {
            foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>())
                if (f.GetComponent<Collider>() == null) f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
        }

        static void Bake()
        {
            string path = Root + "/WoodenRoom.lighting";
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (settings == null) { settings = new LightingSettings(); AssetDatabase.CreateAsset(settings, path); }
            settings.bakedGI = true;
            settings.realtimeGI = false;
            settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            settings.mixedBakeMode = MixedLightingMode.IndirectOnly;
            settings.lightmapResolution = 24f;
            settings.lightmapMaxSize = 1024;
            settings.directSampleCount = 64;
            settings.indirectSampleCount = 512;
            settings.ao = true;
            settings.aoMaxDistance = 0.6f;
            Lightmapping.lightingSettings = settings;
            Lightmapping.Bake();
        }

        /// <summary>The study's own viewpoint and shape, for comparing with its render. Kept apart from Build so a
        /// drawing fault can't take the bake down with it.</summary>
        [MenuItem("Rage Room/Photograph Wooden Room", priority = 41)]
        public static void Photo()
        {
            Camera camera = Camera.main;
            var target = new RenderTexture(2000, 608, 24, RenderTextureFormat.ARGB32);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (camera == null || !RenderPipeline.SupportsRenderRequest(camera, request))
            {
                Debug.LogError("[WoodenRoom] open the Wooden Room scene first");
                return;
            }
            float fov = camera.fieldOfView;
            camera.fieldOfView = Camera.HorizontalToVerticalFieldOfView(84f, 2000f / 608f);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(2000, 608, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 2000, 608), 0, 0);
            File.WriteAllBytes("Temp/wooden_room.png", image.EncodeToPNG());
            RenderTexture.active = previous;
            camera.fieldOfView = fov;
            target.Release();
            UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
