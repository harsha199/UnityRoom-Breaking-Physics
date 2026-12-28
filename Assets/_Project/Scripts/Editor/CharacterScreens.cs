using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if RAGEROOM_URP
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Rage Room > Photograph Character: puts the player's character where you start in the Wooden Room and in the Neon Room,
    /// takes the same views in each room's own light, and saves them in Docs/Screens/character/. The rooms are opened, looked at
    /// and closed again: nothing is ever saved into them, and the scene files are compared before and after to prove it.
    /// From a command line: -batchmode -quit -executeMethod RageRoom.EditorTools.CharacterScreens.Batch (without -nographics).
    /// </summary>
    public static class CharacterScreens
    {
        internal const string OutFolder = "Docs/Screens/character";

        internal static readonly (string room, string scene)[] Rooms =
        {
            ("wooden", RageRoomSetup.Root + "/Rooms/Wooden/WoodenRoom.unity"),
            ("neon", RageRoomSetup.Root + "/Scenes/RageRoom_Test.unity"),
        };

        /// <summary>A view of the standing character, in its own axes: it stands at the origin facing +Z.</summary>
        internal readonly struct View
        {
            public readonly string name, pose, level;
            public readonly Vector3 from, at;
            public readonly float fov;
            public readonly int width, height;
            public View(string name, string pose, Vector3 from, Vector3 at, float fov, int width, int height, string level = "High")
            {
                this.name = name; this.pose = pose; this.from = from; this.at = at; this.fov = fov; this.width = width; this.height = height; this.level = level;
            }
        }

        internal static readonly View[] Views =
        {
            new View("front", "relaxed", new Vector3(0f, 1.25f, 4.2f), new Vector3(0f, 0.9f, 0f), 26f, 900, 1300),
            new View("back", "relaxed", new Vector3(0f, 1.35f, -4.2f), new Vector3(0f, 0.9f, 0f), 26f, 900, 1300),
            new View("left", "relaxed", new Vector3(-4.2f, 1.25f, 0f), new Vector3(0f, 0.9f, 0f), 26f, 900, 1300),
            new View("right", "relaxed", new Vector3(4.2f, 1.25f, 0f), new Vector3(0f, 0.9f, 0f), 26f, 900, 1300),
            new View("back_three_quarter", "relaxed", new Vector3(2.6f, 1.75f, -3f), new Vector3(0f, 0.92f, 0f), 28f, 900, 1300),
            new View("face", "relaxed", new Vector3(-0.22f, 1.655f, 1.05f), new Vector3(0f, 1.635f, 0.05f), 17.5f, 1000, 1200),
            new View("hair_behind", "relaxed", new Vector3(0.35f, 1.7f, -1.35f), new Vector3(0f, 1.48f, -0.02f), 26f, 1000, 1200),
            new View("hands_open", "open", new Vector3(0f, 1.47f, 1.12f), new Vector3(0f, 1.47f, 0.3f), 27f, 1500, 900),
            new View("hands_bat", "bat", new Vector3(0.42f, 1.42f, 0.86f), new Vector3(0.08f, 1.12f, 0.38f), 30f, 1200, 1000),
            new View("third_person", "bat", new Vector3(0.55f, 1.72f, -1.95f), new Vector3(0.48f, 1.3f, 3f), 55f, 1600, 900),
            new View("third_person_low", "bat", new Vector3(0.55f, 1.72f, -1.95f), new Vector3(0.48f, 1.3f, 3f), 55f, 1600, 900, "Low"),
        };

        [MenuItem("Rage Room/Photograph Character (both rooms)", priority = 42)]
        static void Menu()
        {
            string problem = TakeAll(out int count);
            if (problem != null) EditorUtility.DisplayDialog("Photograph Character", problem, "OK");
            else Debug.Log($"[Character] {count} pictures saved in {OutFolder}");
        }

        /// <summary>For a command line: throws (exit code 1) if anything goes wrong.</summary>
        public static void Batch()
        {
            string problem = TakeAll(out int count);
            if (problem != null) throw new InvalidOperationException(problem);
            Debug.Log($"[Character] {count} pictures saved in {OutFolder}");
        }

        /// <summary>Takes every view in both rooms. Returns what went wrong, or null.</summary>
        internal static string TakeAll(out int count)
        {
            count = 0;
            if (Application.isPlaying) return "Stop Play first.";
            if (SceneManager.GetActiveScene().isDirty) return "The open scene has unsaved changes. Save it or reload it first: this tool opens other scenes and must not lose your work.";
            CharacterBuilder.Facts facts = CharacterBuilder.ReadFacts();
            if (facts == null) return CharacterBuilder.FactsPath + " is missing or cannot be read.";
            CharacterBuilder.EnsureImports();
            Dictionary<string, Material> high = CharacterBuilder.EnsureMaterials(false), low = CharacterBuilder.EnsureMaterials(true);
            if (high == null || low == null) return "A character shader is missing (RageRoom/Skin, RageRoom/Hair, RageRoom/Cloth).";
            AssetDatabase.SaveAssets();

            string before = SceneManager.GetActiveScene().path;
            var notes = new StringBuilder();
            // a picture taken while a shader is still being compiled comes out with it missing or black
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                foreach ((string room, string scene) in Rooms)
                {
                    string mark = Fingerprint(scene);
                    if (mark == null) return scene + " is missing.";
                    EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
                    string problem;
                    try { problem = TakeRoom(room, facts, high, low, ref count, notes); }
                    finally { EditorSceneManager.OpenScene(scene, OpenSceneMode.Single); } // drops everything we did to it
                    if (problem != null) return room + ": " + problem;
                    if (Fingerprint(scene) != mark) return scene + " was changed on disk while the pictures were taken. Restore it from git.";
                }
            }
            finally { ShaderUtil.allowAsyncCompilation = async; }
            if (!string.IsNullOrEmpty(before)) EditorSceneManager.OpenScene(before, OpenSceneMode.Single);
            Debug.Log("[Character] " + notes);
            return null;
        }

        /// <summary>A fingerprint of a file's contents, or null if there is no such file.</summary>
        internal static string Fingerprint(string path)
        {
            path = OnDisk(path);
            if (!File.Exists(path)) return null;
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path)));
        }

        /// <summary>The full path of something in the project folder.</summary>
        static string OnDisk(string path) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", path));

        static string TakeRoom(string room, CharacterBuilder.Facts facts, Dictionary<string, Material> high, Dictionary<string, Material> low, ref int count, StringBuilder notes)
        {
            Camera camera = Camera.main;
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            if (camera == null || player == null) return "it has no camera or no player.";
            Physics.SyncTransforms();

            // where you start, facing the way you face; your own things (hands, weapons, the shadow body) out of the picture
            Vector3 start = player.transform.position;
            Quaternion facing = Quaternion.Euler(0f, camera.transform.eulerAngles.y, 0f);
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            Directory.CreateDirectory(OnDisk(OutFolder));
            string stem = OnDisk(OutFolder) + "/unity_" + room + "_";

            string problem = FirstPerson(camera, player, high, stem + "first_person.jpg", ref count, notes);
            if (problem != null) return problem;

            float startFov = camera.fieldOfView;
            foreach ((string mark, Quaternion way) in Sets(room, facing))
            {
                // she stands where you start, or the nearest place from which the whole of her can be seen
                Quaternion turned = way;
                Vector3 feet = ClearSpot(start, ref turned, player.transform, notes, (room + " " + mark).TrimEnd(' ', '_'), mark.Length == 0);
                GameObject body = null, bat = null;
                string pose = null, level = null;
                foreach (View v in Views)
                {
                    if (mark.Length > 0 && v.pose != "relaxed") continue;
                    if (v.pose != pose || v.level != level)
                    {
                        if (body != null) UnityEngine.Object.DestroyImmediate(body);
                        if (bat != null) UnityEngine.Object.DestroyImmediate(bat);
                        body = CharacterBuilder.Make(null, v.level, v.level == "Low" ? low : high);
                        if (body == null) return CharacterBuilder.ModelPath + " is missing.";
                        body.transform.SetPositionAndRotation(feet, turned);
                        if (!CharacterBuilder.SetPose(body, CharacterBuilder.FindPose(facts, v.pose))) return $"the skeleton does not have every bone of the pose '{v.pose}'.";
                        if (v.pose == "bat")
                        {
                            bat = Bat();
                            if (bat == null) return "the bat's model is missing.";
                            float[] p = facts.bat.position, q = facts.bat.rotation;
                            bat.transform.SetPositionAndRotation(feet + turned * new Vector3(p[0], p[1], p[2]), turned * new Quaternion(q[0], q[1], q[2], q[3]));
                        }
                        pose = v.pose;
                        level = v.level;
                    }
                    Vector3 at = feet + turned * v.at, from = feet + turned * v.from;
                    float fov = v.fov;
                    PullIn(at, player.transform, ref from, ref fov, notes, room + " " + mark + v.name);
                    camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
                    camera.fieldOfView = fov;
                    var hidden = new List<Renderer>();
                    if (v.pose == "relaxed" && v.width < v.height && v.name != "face" && v.name != "hair_behind")
                    {
                        // where no spot shows all of her, what is left in the way is taken out of this one picture
                        hidden = InTheWay(feet, turned, v, from, player.transform);
                        foreach (Renderer r in hidden) r.enabled = false;
                        if (hidden.Count > 0) notes.Append($"{room} {mark}{v.name}: left out of the picture: {string.Join(", ", hidden.ConvertAll(r => r.name).ToArray())}. ");
                    }
                    problem = Save(camera, v.width, v.height, stem + mark + v.name + ".jpg", notes);
                    foreach (Renderer r in hidden) r.enabled = true;
                    if (problem != null) return problem;
                    count++;
                }
                if (body != null) UnityEngine.Object.DestroyImmediate(body);
                if (bat != null) UnityEngine.Object.DestroyImmediate(bat);
            }
            camera.fieldOfView = startFov;
            return null;
        }

        /// <summary>
        /// The sets of pictures a room gets: her facing the way you face, and in the Wooden Room also turned a quarter, so the
        /// light comes from behind her as it will when she turns in the game. Each set looks for its own clear spot.
        /// </summary>
        internal static List<(string mark, Quaternion facing)> Sets(string room, Quaternion start)
        {
            var sets = new List<(string, Quaternion)> { ("", start) };
            if (room == "wooden") sets.Add(("turned90_", start * Quaternion.Euler(0f, 90f, 0f)));
            return sets;
        }

        /// <summary>
        /// A pixel of the pure magenta in a picture (0 to 1, from the bottom left), Unity's sign of a broken material; null if
        /// there is none. It is the one nearest their middle: the middle itself can lie on what covers part of the thing.
        /// </summary>
        internal static Vector2? MagentaAt(Color32[] pixels, int width, int height)
        {
            var found = new List<Vector2>();
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].r < 250 || pixels[i].g > 5 || pixels[i].b < 250) continue;
                found.Add(new Vector2(i % width, i / width));
                sum += found[found.Count - 1];
            }
            if (found.Count < 20) return null;
            Vector2 middle = sum / found.Count, best = found[0];
            foreach (Vector2 p in found)
                if ((p - middle).sqrMagnitude < (best - middle).sqrMagnitude) best = p;
            return new Vector2((best.x + 0.5f) / width, (best.y + 0.5f) / height);
        }

        /// <summary>The drawn things a ray goes through, nearest first, with their materials and shaders, to name what a pixel shows.</summary>
        internal static string WhatIsAlong(Ray ray)
        {
            var found = new List<(float far, Renderer r)>();
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!r.bounds.IntersectRay(ray, out float far)) continue;
                Shape shape = r is MeshRenderer mesh ? ShapeOf(mesh) : null;
                if (shape != null) far = FirstSeen(ray.origin, ray.direction, 100f, new List<Shape> { shape });
                if (far < 100f) found.Add((far, r));
            }
            found.Sort((a, b) => a.far.CompareTo(b.far));
            var said = new StringBuilder();
            foreach ((float far, Renderer r) in found.GetRange(0, Mathf.Min(12, found.Count)))
            {
                string path = r.name;
                for (Transform t = r.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                said.Append($"[{far:0.0} m {r.GetType().Name} {path}:");
                foreach (Material m in r.sharedMaterials)
                    said.Append(m == null ? " no material" : $" {m.name} ({(m.shader == null ? "no shader" : m.shader.name + (m.shader.isSupported ? "" : ", not supported"))})");
                said.Append(']');
            }
            return said.ToString();
        }

        /// <summary>Your own view with the game's own bat at rest, held by the new arms through the present grips.</summary>
        static string FirstPerson(Camera camera, PlayerController player, Dictionary<string, Material> materials, string file, ref int count, StringBuilder notes)
        {
            MeleeWeapon bat = null;
            foreach (MeleeWeapon w in player.GetComponentsInChildren<MeleeWeapon>(true))
                if (w.gripMain != null && w.gripOff != null && w.name.IndexOf("bat", StringComparison.OrdinalIgnoreCase) >= 0) { bat = w; break; }
            if (bat == null) return "no two-handed bat with grips was found on the player.";
            for (Transform t = bat.transform; t != null && t != player.transform; t = t.parent) t.gameObject.SetActive(true);
            foreach (Renderer r in bat.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            bat.transform.localRotation = Quaternion.Euler(bat.idlePose);
            foreach ((Transform point, GripPose grip, bool left) in new[] { (bat.gripMain, bat.gripPose, false), (bat.gripOff, bat.gripPoseOff, true) })
            {
                HandRig hand = HandsBuilder.MakeHand(camera.transform, left ? "New Left Arm" : "New Right Arm", CharacterBuilder.ArmPath, left);
                if (hand == null) return CharacterBuilder.ArmPath + " is missing or lacks a bone of the hand's spec.";
                CharacterBuilder.Dress(hand.gameObject, materials);
                CharacterBuilder.ShowLevel(hand.gameObject, "High");
                if (!hand.Prepare()) return "the new arm's skeleton could not be read.";
                if (hand.RestError > 0.002f) return $"the new arm's bones are {hand.RestError * 1000f:0.0} mm away from the hand's spec.";
                hand.transform.SetPositionAndRotation(point.position, point.rotation);
                hand.SetPose(grip, 0f);
                notes.Append($"{hand.name}: bones within {hand.RestError * 1000f:0.00} mm of the spec. ");
            }
            string problem = Save(camera, 1600, 900, file, notes);
            if (problem == null) count++;
            foreach (HandRig hand in camera.GetComponentsInChildren<HandRig>(true))
                if (hand.name.StartsWith("New ", StringComparison.Ordinal)) UnityEngine.Object.DestroyImmediate(hand.gameObject);
            foreach (Renderer r in bat.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            return problem;
        }

        static GameObject Bat()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/PolyHaven/baseball_bat/baseball_bat.fbx");
            if (model == null) return null;
            GameObject bat = UnityEngine.Object.Instantiate(model);
            bat.name = "Character's Bat";
            // the model file also carries its broken pieces and its collision shapes: only the whole bat is wanted
            foreach (Renderer r in bat.GetComponentsInChildren<Renderer>(true)) r.enabled = r.name == "baseball_bat" || r.transform == bat.transform;
            return bat;
        }

        /// <summary>
        /// The nearest place to <paramref name="start"/>, on the same floor, where the room hides none of her. If there is
        /// none facing the way you face, she is turned a quarter at a time, but only to a spot that shows all of her: a turn
        /// changes how the light falls on her. With <paramref name="mayTurn"/> false she keeps the direction she is given.
        /// </summary>
        internal static Vector3 ClearSpot(Vector3 start, ref Quaternion facing, Transform ignore, StringBuilder notes, string room, bool mayTurn = true)
        {
            List<Shape> seen = Shapes(start, ignore);
            const float step = 0.35f;
            const int reach = 10;
            var offsets = new List<Vector3>();
            for (int x = -reach; x <= reach; x++)
                for (int z = -reach; z <= reach; z++)
                {
                    var o = new Vector3(x * step, 0f, z * step);
                    if (o.magnitude <= reach * step) offsets.Add(o);
                }
            offsets.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            Vector3 best = start;
            Quaternion bestFacing = facing;
            int fewest = Hidden(start, facing, ignore, seen, int.MaxValue);
            foreach (float turn in mayTurn ? new[] { 0f, 90f, -90f, 180f } : new[] { 0f })
            {
                Quaternion turned = facing * Quaternion.Euler(0f, turn, 0f);
                foreach (Vector3 o in offsets)
                {
                    if (fewest == 0) break;
                    Vector3 spot = start + o;
                    if (!OnTheSameFloor(spot, ignore, seen)) continue;
                    int hidden = Hidden(spot, turned, ignore, seen, turn == 0f ? fewest : 1);
                    if (hidden < fewest && (turn == 0f || hidden == 0)) { fewest = hidden; best = spot; bestFacing = turned; }
                }
            }
            float by = Quaternion.Angle(facing, bestFacing);
            if (best != start || by > 0.1f)
                notes.Append($"{room}: she stands {(best - start).magnitude:0.0} m from the start{(by > 0.1f ? $", turned {by:0} degrees," : "")} so that all of her shows. ");
            if (fewest > 0) notes.Append($"{room}: {fewest} sight lines to her are still cut. ");
            facing = bestFacing;
            return best;
        }

        /// <summary>
        /// How much of her the room hides at this spot: sight lines from the head-to-foot views to both edges and the middle
        /// of her, feet to head, that something cuts; views with too little room to frame all of her; and sides from which
        /// something stands inside the room her body needs.
        /// </summary>
        internal static int Hidden(Vector3 feet, Quaternion facing, Transform ignore) =>
            Hidden(feet, facing, ignore, Shapes(feet, ignore), int.MaxValue);

        static int Hidden(Vector3 feet, Quaternion facing, Transform ignore, List<Shape> seen, int enough)
        {
            int hidden = 0;
            var unused = new StringBuilder();
            foreach (View v in Views)
            {
                if (v.pose != "relaxed" || v.width >= v.height || v.name == "face" || v.name == "hair_behind") continue;
                Vector3 at = feet + facing * v.at, from = feet + facing * v.from;
                float fov = v.fov, planned = (from - at).magnitude;
                PullIn(at, ignore, ref from, ref fov, unused, v.name);
                // squeezed in close and widened, the picture distorts her and cuts her head off
                if ((from - at).magnitude < planned * 0.7f || !Framed(feet, from, at, fov)) hidden += s_heights.Length * s_across.Length;
                foreach (Vector3 p in SightPoints(feet, facing, from - at))
                    if (Cut(p, from, ignore, seen, feet.y)) hidden++;
                if (hidden >= enough) return hidden;
            }
            foreach (Vector3 side in s_sides)
                foreach (float height in s_body)
                    if (Cut(feet + side * 0.45f + Vector3.up * height, feet + Vector3.up * height, ignore, seen, feet.y)) hidden++;
            return hidden;
        }

        static readonly float[] s_heights = { 0.015f, 0.45f, 1f, 1.72f };
        static readonly float[] s_across = { -0.17f, 0f, 0.17f };
        static readonly float[] s_body = { 0.15f, 0.45f, 1f, 1.65f };
        static readonly Vector3[] s_sides = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        /// <summary>The places on her that a head-to-foot picture must show: both edges and the middle, and her heels and toes.</summary>
        static IEnumerable<Vector3> SightPoints(Vector3 feet, Quaternion facing, Vector3 toCamera)
        {
            Vector3 side = Vector3.Cross(Vector3.up, toCamera).normalized;
            foreach (float height in s_heights)
                foreach (float across in s_across)
                    yield return feet + Vector3.up * height + side * across;
            yield return feet + facing * new Vector3(0f, 0.015f, 0.17f);
            yield return feet + facing * new Vector3(0f, 0.015f, -0.1f);
        }

        /// <summary>
        /// What still stands between a camera at <paramref name="from"/> and her: whole things (a log with its branches), and
        /// never the floor, a wall or anything else too big to take out of a picture.
        /// </summary>
        internal static List<Renderer> InTheWay(Vector3 feet, Quaternion facing, View v, Vector3 from, Transform ignore) =>
            InTheWay(feet, facing, v, from, Shapes(feet, ignore));

        static List<Renderer> InTheWay(Vector3 feet, Quaternion facing, View v, Vector3 from, List<Shape> seen)
        {
            var way = new List<Renderer>();
            foreach (Shape s in seen)
            {
                Vector3 size = s.box.size;
                if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 5f || s.box.max.y < feet.y + 0.04f) continue;
                var one = new List<Shape> { s };
                foreach (Vector3 p in SightPoints(feet, facing, from - (feet + facing * v.at)))
                {
                    Vector3 to = from - p;
                    if (FirstSeen(p, to.normalized, to.magnitude, one) >= to.magnitude) continue;
                    Component whole = s.renderer.GetComponentInParent<WoodLog>();
                    if (whole == null) whole = s.renderer.GetComponentInParent<Breakable>();
                    foreach (Renderer r in whole != null ? whole.GetComponentsInChildren<Renderer>() : new[] { s.renderer })
                        if (r.enabled && !way.Contains(r)) way.Add(r);
                    break;
                }
            }
            return way;
        }

        static bool Framed(Vector3 feet, Vector3 from, Vector3 at, float fov)
        {
            Quaternion toCamera = Quaternion.Inverse(Quaternion.LookRotation(at - from, Vector3.up));
            float most = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            foreach (float height in new[] { 0f, 1.8f })
            {
                Vector3 p = toCamera * (feet + Vector3.up * height - from);
                if (p.z <= 0f || Mathf.Abs(p.y) > p.z * most) return false;
            }
            return true;
        }

        /// <summary>
        /// A drawn, solid thing as the camera sees it. Colliders are not enough: the logs and other things build theirs only
        /// when the game plays, so in the editor a ray goes through them.
        /// </summary>
        sealed class Shape
        {
            public Bounds box;
            public Vector3[] points;
            public int[] triangles;
            public Renderer renderer;
            public Bounds[] parts; // one box for each run of Run triangles, so a ray skips most of a big mesh
        }

        const int Run = 32;

        static List<Shape> Shapes(Vector3 near, Transform ignore)
        {
            var shapes = new List<Shape>();
            foreach (MeshRenderer r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(ignore)) continue;
                if (r.sharedMaterial != null && r.sharedMaterial.renderQueue >= 3000) continue; // light shafts, glass: seen through
                if ((r.bounds.ClosestPoint(near) - near).sqrMagnitude > 9f * 9f) continue;
                Shape shape = ShapeOf(r);
                if (shape != null) shapes.Add(shape);
            }
            return shapes;
        }

        static Shape ShapeOf(MeshRenderer r)
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return null;
            Vector3[] points = filter.sharedMesh.vertices;
            for (int i = 0; i < points.Length; i++) points[i] = r.transform.TransformPoint(points[i]);
            int[] triangles = filter.sharedMesh.triangles;
            var parts = new Bounds[(triangles.Length / 3 + Run - 1) / Run];
            for (int k = 0; k < parts.Length; k++)
            {
                parts[k] = new Bounds(points[triangles[k * Run * 3]], Vector3.zero);
                for (int i = k * Run * 3; i < Mathf.Min((k + 1) * Run * 3, triangles.Length); i++) parts[k].Encapsulate(points[triangles[i]]);
            }
            return new Shape { renderer = r, box = r.bounds, points = points, triangles = triangles, parts = parts };
        }

        /// <summary>How far along the ray the first drawn triangle is, or infinity.</summary>
        static float FirstSeen(Vector3 from, Vector3 direction, float length, List<Shape> seen, float over = float.NegativeInfinity)
        {
            float first = float.PositiveInfinity;
            var ray = new Ray(from, direction);
            foreach (Shape s in seen)
            {
                if (s.box.max.y < over) continue; // the floor and what lies flat on it
                if (!s.box.Contains(from) && (!s.box.IntersectRay(ray, out float enters) || enters > Mathf.Min(length, first))) continue;
                for (int k = 0; k < s.parts.Length; k++)
                {
                    Bounds part = s.parts[k];
                    if (!part.Contains(from) && (!part.IntersectRay(ray, out float near) || near > Mathf.Min(length, first))) continue;
                    for (int i = k * Run * 3; i < Mathf.Min((k + 1) * Run * 3, s.triangles.Length); i += 3)
                    {
                        Vector3 a = s.points[s.triangles[i]], ab = s.points[s.triangles[i + 1]] - a, ac = s.points[s.triangles[i + 2]] - a;
                        Vector3 p = Vector3.Cross(direction, ac);
                        float det = Vector3.Dot(ab, p);
                        if (det > -1e-9f && det < 1e-9f) continue;
                        Vector3 o = from - a;
                        float u = Vector3.Dot(o, p) / det;
                        if (u < 0f || u > 1f) continue;
                        Vector3 q = Vector3.Cross(o, ab);
                        float w = Vector3.Dot(direction, q) / det;
                        if (w < 0f || u + w > 1f) continue;
                        float d = Vector3.Dot(ac, q) / det;
                        if (d > 0f && d < length && d < first) first = d;
                    }
                }
            }
            return first;
        }

        static bool Cut(Vector3 from, Vector3 to, Transform ignore, List<Shape> seen, float floor)
        {
            Vector3 way = to - from;
            float length = way.magnitude;
            int n = Physics.RaycastNonAlloc(from, way / length, s_hits, length, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!s_hits[i].collider.transform.IsChildOf(ignore)) return true;
            return FirstSeen(from, way / length, length, seen, floor + 0.04f) < length;
        }

        static bool OnTheSameFloor(Vector3 spot, Transform ignore, List<Shape> seen)
        {
            int n = Physics.RaycastNonAlloc(spot + Vector3.up * 0.5f, Vector3.down, s_hits, 0.8f, ~0, QueryTriggerInteraction.Ignore);
            float top = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
                if (!s_hits[i].collider.transform.IsChildOf(ignore)) top = Mathf.Max(top, s_hits[i].point.y);
            float drawn = FirstSeen(spot + Vector3.up * 0.5f, Vector3.down, 0.8f, seen);
            if (drawn < 0.8f) top = Mathf.Max(top, spot.y + 0.5f - drawn);
            return Mathf.Abs(top - spot.y) < 0.08f;
        }

        /// <summary>If something of the room stands between the camera and what it looks at, comes closer and looks wider, so the picture frames the same.</summary>
        internal static void PullIn(Vector3 at, Transform ignore, ref Vector3 from, ref float fov, StringBuilder notes, string name)
        {
            Vector3 way = from - at;
            float wanted = way.magnitude, free = wanted;
            int n = Physics.RaycastNonAlloc(at, way / wanted, s_hits, wanted + 0.15f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!s_hits[i].collider.transform.IsChildOf(ignore)) free = Mathf.Min(free, s_hits[i].distance - 0.15f);
            free = Mathf.Max(free, 0.45f);
            if (free >= wanted) return;
            from = at + way / wanted * free;
            fov = Mathf.Min(100f, 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * wanted / free));
            notes.Append($"{name}: taken from {free:0.0} m instead of {wanted:0.0} m (a wall or a thing is in the way). ");
        }

        static readonly RaycastHit[] s_hits = new RaycastHit[64];

        static string Save(Camera camera, int width, int height, string file, StringBuilder notes)
        {
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture active = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                // Drawn twice, the first thrown away: the first drawing of something new can come out unlit (black hair).
                for (int draw = 0; draw < 2; draw++)
                {
#if RAGEROOM_URP
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                    if (!RenderPipeline.SupportsRenderRequest(camera, request)) return "the camera cannot take pictures here (was Unity started with -nographics?).";
                    RenderPipeline.SubmitRenderRequest(camera, request);
#else
                    camera.targetTexture = target;
                    camera.Render();
                    camera.targetTexture = null;
#endif
                }
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(file, pixels.EncodeToJPG(92));
                Vector2? magenta = MagentaAt(pixels.GetPixels32(), width, height);
                if (magenta != null)
                {
                    float tall = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    var way = new Vector3((2f * magenta.Value.x - 1f) * tall * width / height, (2f * magenta.Value.y - 1f) * tall, 1f);
                    var ray = new Ray(camera.transform.position, (camera.transform.rotation * way).normalized);
                    notes.Append($"{Path.GetFileName(file)}: a magenta patch {magenta.Value.x * width:0} from the left, {(1f - magenta.Value.y) * height:0} from the top, along that line: {WhatIsAlong(ray)}. ");
                }
                return null;
            }
            finally
            {
                RenderTexture.active = active;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
