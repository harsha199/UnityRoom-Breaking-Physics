using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace RageRoom.PlayTests
{
    /// <summary>The player's character with Unity's own physics and meshes, in both rooms and both views.</summary>
    public class PlayerCharacterTests
    {
        const float Beside = 0.05f; // m of free space there must be round the camera

        /// <summary>Runs last in a frame, when everything stands where it will be drawn.</summary>
        sealed class Last : MonoBehaviour
        {
            internal System.Action look;
            void LateUpdate() { if (look != null) look(); }
        }

        bool _thirdBefore;
        GraphicsLevel _levelBefore;
        PlayerController _player;
        PlayerView _view;
        PlayerBody _body;
        Last _last;
        static readonly Collider[] s_touching = new Collider[32];
        static readonly RaycastHit[] s_between = new RaycastHit[32];

        [SetUp]
        public void Remember()
        {
            _thirdBefore = GameSettings.ThirdPerson;
            _levelBefore = GameSettings.Level;
        }

        [TearDown]
        public void PutBack()
        {
            GameSettings.ThirdPerson = _thirdBefore;
            if (GameSettings.Level != _levelBefore) Use(_levelBefore);
        }

        static void Use(GraphicsLevel level)
        {
            GameSettings.Level = level;
            SettingsBindings.ApplyGraphics();
        }

        IEnumerator Open(string room, bool third)
        {
            GameSettings.ThirdPerson = third;
            SceneManager.LoadScene(room);
            yield return new WaitForSeconds(1.5f);
            _player = Object.FindFirstObjectByType<PlayerController>();
            _view = PlayerView.Current;
            _body = PlayerBody.Current;
            Assert.IsTrue(_view != null && _body != null, "she is not in the room: is Resources/PlayerCharacter.asset loaded, with all its fields filled?");
            _last = new GameObject("Last").AddComponent<Last>();
        }

        // ---- the tests -----------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator SheIsInTheRoom_InBothViews([Values("RageRoom_Test", "WoodenRoom")] string room, [Values(false, true)] bool third)
        {
            yield return Open(room, third);
            Assert.AreEqual(third ? 1f : 0f, _view.Share, 1e-3f, "the room opens in the view you left it in");
            Assert.AreEqual(third, _view.SeenFromOutside);
            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length, "one pair of ears");
            Camera[] drawing = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Where(c => c.CompareTag("MainCamera") && c.enabled).ToArray();
            Assert.AreEqual(1, drawing.Length, "one camera draws the room");
            Assert.AreEqual(_view.Shown, drawing[0]);

            Renderer[] seen = _body.Model.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            Assert.Greater(seen.Length, 1, "parts of her are drawn");
            foreach (Renderer r in seen)
                foreach (Material m in r.sharedMaterials)
                    Assert.IsTrue(m != null && m.shader != null && m.shader.isSupported && !m.shader.name.Contains("Error"), r.name + " has a material that would be pink");
            if (!third)
                foreach (Renderer r in seen.Where(r => r.name.StartsWith("Head") || r.name.StartsWith("Hair")))
                    Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, r.shadowCastingMode, r.name + " is before your own eyes");
            float triangles = seen.OfType<SkinnedMeshRenderer>().Sum(r => Enumerable.Range(0, r.sharedMesh.subMeshCount).Sum(i => (float)r.sharedMesh.GetIndexCount(i))) / 3f;
            Debug.Log($"[Character] {room}, {(third ? "third" : "first")} person: {seen.Length} parts, {triangles:0} triangles, meshes for {_body.Detail}");
        }

        /// <summary>A walk through the room with turns and looks up and down, checked in every frame.</summary>
        [UnityTest]
        public IEnumerator WalkingAbout_TheCameraStaysInTheRoom_AndHasHerInView([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            yield return Open(room, true);
            var walker = _player.GetComponent<CharacterController>();
            var luck = new System.Random(5);
            int frames = 0, near = 0;
            float shortest = 99f;
            var wrong = new List<string>();
            _last.look = () =>
            {
                frames++;
                Vector3 eye = _view.Eye.transform.parent != null ? _player.cameraPivot.position : _view.Eye.transform.position, cam = _view.Shown.transform.position;
                if (!_view.SeenFromOutside) near++;
                shortest = Mathf.Min(shortest, (cam - eye).magnitude);
                string stuck = Blocked(eye, cam);
                if (stuck != null && wrong.Count < 12) wrong.Add($"{stuck} (camera {cam}, she {_player.transform.position})");
                Vector3 there = _view.Shown.WorldToViewportPoint(eye);
                if (_view.SeenFromOutside && (there.z < 0f || there.x < 0f || there.x > 1f || there.y < 0f || there.y > 1f) && wrong.Count < 12)
                    wrong.Add($"she is out of the picture at {there}");
            };
            for (int leg = 0; leg < 45; leg++)
            {
                Vector3 way = Quaternion.Euler(0f, (float)luck.NextDouble() * 360f, 0f) * Vector3.forward;
                Vector2 turn = new Vector2((float)luck.NextDouble() * 2f - 1f, (float)luck.NextDouble() * 1.2f - 0.6f) * 900f; // pixels/s
                for (float t = 0f; t < 0.8f; t += Time.deltaTime)
                {
                    walker.Move((way * _player.walkSpeed + Vector3.down * 2f) * Time.deltaTime);
                    _player.AddLook(turn * Time.deltaTime);
                    yield return null;
                }
            }
            _last.look = null;
            Debug.Log($"[Character] {room}: {frames} frames walked, {near} drawn from her own eyes for want of room, camera at least {shortest:0.00} m from her eye, {wrong.Count} wrong");
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        /// <summary>Straight back until she touches a wall and away again, looking level: the bat never hangs in the air by itself.</summary>
        [UnityTest]
        public IEnumerator BackingIntoAWall_TheWeaponIsNeverAlone([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            yield return Open(room, true);
            var walker = _player.GetComponent<CharacterController>();
            HeldHands hands = Object.FindFirstObjectByType<HeldHands>();
            float alone = 0f, leap = 0f, before = 0f;
            int near = 0, frames = 0;
            string where = "";
            Vector3 was = Vector3.zero;
            _last.look = () =>
            {
                Camera cam = _view.Shown;
                Transform grip = _player.swing.Current.gripMain;
                Vector3 eye = cam.WorldToViewportPoint(_player.cameraPivot.position), tip = cam.WorldToViewportPoint(grip.position + grip.up * 0.45f);
                Vector3 hand = cam.WorldToViewportPoint(hands.right.bones[hands.right.IndexOf("wrist")].position), at = cam.transform.InverseTransformPoint(grip.position);
                bool herself = _view.SeenFromOutside && Inside(eye, 0f), held = !_view.SeenFromOutside && Inside(hand, 0.12f);
                if (Inside(tip, 0f) && !herself && !held) { alone += Time.unscaledDeltaTime; where = $"hand at {hand}, share {_view.Share:0.00}"; }
                if (frames++ > 0) leap = Mathf.Max(leap, (at - was).magnitude / Mathf.Max(1f, Time.unscaledDeltaTime * 60f));
                if (!_view.SeenFromOutside) near++;
                was = at;
            };
            foreach (float way in new[] { -1f, 1f })
                for (before = 0f; before < 2.5f; before += Time.deltaTime)
                {
                    walker.Move((_player.transform.forward * (way * _player.walkSpeed) + Vector3.down * 2f) * Time.deltaTime);
                    yield return null;
                }
            _last.look = null;
            Debug.Log($"[Character] {room}, back to a wall and away: {frames} frames, {near} from her own eyes, the bat alone for {alone:0.00} s, it moves at most {leap * 100f:0} cm in a 60th of a second. {where}");
            Assert.Less(alone, 0.05f, where);
        }

        static bool Inside(Vector3 v, float slack) => v.z > 0f && v.x > -slack && v.x < 1f + slack && v.y > -slack && v.y < 1f + slack;

        [UnityTest]
        public IEnumerator TheViewChangesInAQuarterSecond_WithoutAJump([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            yield return Open(room, false);
            float started = 0f, took = 0f, jump = 0f, longest = 0f;
            Vector3 was = _view.Shown.transform.position;
            _last.look = () =>
            {
                Vector3 now = _view.Shown.transform.position;
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                jump = Mathf.Max(jump, (now - was).magnitude / Mathf.Max(Time.unscaledDeltaTime, 1f / 60f) / 60f); // m in a 60th of a second
                was = now;
            };
            for (int way = 0; way < 2; way++)
            {
                started = Time.unscaledTime;
                longest = 0f;
                PlayerView.Toggle();
                float goal = way == 0 ? 1f : 0f;
                while (_view.Share != goal && Time.unscaledTime - started < 3f) yield return null;
                took = Time.unscaledTime - started;
                Debug.Log($"[Character] {room}, to {(way == 0 ? "third" : "first")} person: {took:0.00} s, the slowest picture {longest:0.000} s, at most {jump * 100f:0} cm in a 60th of a second");
                Assert.AreEqual(goal, _view.Share, "the change ends");
                Assert.Less(took, PlayerView.SwitchSeconds + 0.03f + 2f * longest, "a quarter of a second, and the pictures it begins and ends in");
                yield return new WaitForSeconds(0.3f);
            }
            Assert.Less(jump, 0.4f, "the camera glides");
        }

        /// <summary>The same blow at the same block from the same place, seen from her eyes and over her shoulder.</summary>
        [UnityTest]
        public IEnumerator TheSameBlow_HitsTheSamePlace_InBothViews()
        {
            var points = new List<Vector3>();
            var blows = new List<float>();
            foreach (bool third in new[] { false, true })
            {
                yield return Open("RageRoom_Test", third);
                Vector3 ahead = Vector3.ProjectOnPlane(_player.transform.forward, Vector3.up).normalized, eye = _player.cameraPivot.position;
                GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.transform.SetPositionAndRotation(eye + ahead * 1.35f + Vector3.down * 0.3f, Quaternion.LookRotation(ahead));
                block.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);
                Vector3 mark = block.transform.position - ahead * 0.2f; // the middle of the side that faces her
                for (int i = 0; i < 90; i++) { TurnTo(mark); yield return null; }
                var struck = new List<MeleeHit>();
                System.Action<MeleeHit> note = h => { if (h.collider != null && h.collider.gameObject == block) struck.Add(h); };
                MeleeWeapon weapon = _player.swing.Current;
                weapon.Struck += note;
                _player.swing.BeginCharge();
                yield return new WaitForSeconds(0.9f);
                _player.swing.Release();
                yield return new WaitForSeconds(1f);
                weapon.Struck -= note;
                Assert.IsNotEmpty(struck, (third ? "third" : "first") + " person: the block was missed");
                points.Add(struck[0].point);
                blows.Add(struck[0].impulse);
            }
            Debug.Log($"[Character] the same blow: {(points[0] - points[1]).magnitude * 100f:0.0} cm apart, {blows[0]:0.0} and {blows[1]:0.0} N·s");
            Assert.Less((points[0] - points[1]).magnitude, 0.06f, "the same place");
            Assert.AreEqual(blows[0], blows[1], blows[0] * 0.12f, "just as hard");
        }

        // ---- run by name ---------------------------------------------------------------------------------------------------

        /// <summary>Pictures for TestReports: her in both rooms, on High and on Low, standing, walking, swinging, at a wall.</summary>
        [UnityTest, Explicit]
        public IEnumerator PicturesOfHer([Values("RageRoom_Test", "WoodenRoom")] string room, [Values(GraphicsLevel.High, GraphicsLevel.Low)] GraphicsLevel level)
        {
            TouchControls.ForceShow = true;
            yield return Open(room, true);
            TouchControls.ForceShow = false;
            Use(level);
            yield return new WaitForSeconds(0.5f);
            string stem = room + "_" + level + "_";
            var walker = _player.GetComponent<CharacterController>();
            foreach (SkinnedMeshRenderer r in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) r.forceMatrixRecalculationPerRender = true;

            yield return Take(stem + "1_standing_with_hud", true);
            yield return Take(stem + "2_standing");
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) { walker.Move((_player.transform.forward * _player.walkSpeed + Vector3.down) * Time.deltaTime); yield return null; }
            yield return TakeWhile(stem + "3_walking", _player.transform.forward * _player.walkSpeed);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { walker.Move((-_player.transform.right * _player.walkSpeed + Vector3.down) * Time.deltaTime); yield return null; }
            yield return TakeWhile(stem + "4_sideways", -_player.transform.right * _player.walkSpeed);
            yield return new WaitForSeconds(0.5f);
            _player.swing.BeginCharge();
            yield return new WaitForSeconds(0.8f);
            yield return Take(stem + "5_wound_up");
            _player.swing.Release();
            while (_player.swing.IsSwinging && _player.swing.Through01 < 0.45f) yield return null;
            yield return Take(stem + "6_swinging");
            yield return new WaitForSeconds(1f);
            for (float t = 0f; t < 0.35f; t += Time.deltaTime) { _player.AddLook(new Vector2(2600f * Time.deltaTime, 0f)); yield return null; }
            yield return Take(stem + "7_turning");
            yield return new WaitForSeconds(0.6f);
            for (int i = 0; i < 160; i++) { walker.Move((-_player.transform.forward * _player.walkSpeed + Vector3.down) * 0.02f); if (i % 8 == 0) yield return null; }
            yield return new WaitForSeconds(0.3f);
            yield return Take(stem + "8_back_to_a_wall");
            _player.ReturnToStart();
            GameSettings.ThirdPerson = false;
            yield return new WaitForSeconds(0.6f);
            yield return Take(stem + "9_her_own_eyes");
            for (int i = 0; i < 60; i++) { _player.AddLook(new Vector2(0f, -40f)); yield return null; }
            yield return Take(stem + "10_looking_down_at_herself");

            // an overhead blow at something out of arm's reach, at four moments: her head has to stay in sight
            GameSettings.ThirdPerson = true;
            _player.ReturnToStart();
            yield return new WaitForSeconds(0.6f);
            Vector3 ahead = Vector3.ProjectOnPlane(_player.transform.forward, Vector3.up).normalized;
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.localScale = Vector3.one * 0.25f;
            block.transform.position = _player.cameraPivot.position + ahead * 2.4f;
            float below = _player.swing.chopBelowAngle;
            _player.swing.chopBelowAngle = -90f;
            foreach (float moment in new[] { 0.1f, 0.35f, 0.6f, 0.85f })
            {
                for (int i = 0; i < 40; i++) { TurnTo(block.transform.position); yield return null; }
                _player.swing.BeginCharge();
                yield return new WaitForSeconds(0.9f);
                _player.swing.Release();
                float through = 0f;
                for (float t = 0f; t < 0.5f && (!_player.swing.IsSwinging || _player.swing.Through01 < moment); t += Time.unscaledDeltaTime) { through = _player.swing.Through01; yield return null; }
                yield return Take(stem + "11_blow_from_above_at_" + (int)(moment * 100f));
                Debug.Log($"[Character] {stem}11: asked for {moment:0.00} of the swing, had {through:0.00}, now {_player.swing.Through01:0.00}");
                yield return new WaitForSeconds(1.2f);
            }
            _player.swing.chopBelowAngle = below;
            Object.Destroy(block);

            // the extinguisher after a second of spraying, both views
            var arsenal = Object.FindFirstObjectByType<Arsenal>();
            var spray = Object.FindFirstObjectByType<Extinguisher>();
            int bat = arsenal.CurrentIndex;
            foreach (bool third in new[] { true, false })
            {
                GameSettings.ThirdPerson = third;
                _player.ReturnToStart();
                arsenal.Equip(System.Array.FindIndex(arsenal.weapons, w => w.kind == WeaponKind.Spray));
                yield return new WaitForSeconds(1f);
                spray.BeginSpray();
                yield return new WaitForSeconds(1.2f);
                yield return Take(stem + (third ? "12_spraying_from_outside" : "13_spraying_her_own_eyes"));
                spray.EndSpray();
                yield return new WaitForSeconds(1.2f);
            }
            arsenal.Equip(bat);

            // her shadow: one, and joined to her shoes. Under the lamp in the Neon Room, in the sun in the Wooden Room
            GameSettings.ThirdPerson = true;
            if (!Lit(out Vector3 spot, out float yaw)) { Debug.Log($"[Character] {stem}14, 15: no lit spot found"); yield break; }
            walker.enabled = false;
            _player.transform.position = spot;
            walker.enabled = true;
            yield return new WaitForSeconds(0.3f);
            for (int i = 0; i < 60; i++) { TurnTo(_player.cameraPivot.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 5f); yield return null; }
            yield return new WaitForSeconds(0.5f);
            _sample = _player.cameraPivot.position + Vector3.down * 0.15f;
            yield return Take(stem + "14_hair_in_the_light");
            _sample = Vector3.zero;
            for (int i = 0; i < 60; i++) { TurnTo(_player.cameraPivot.position + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, -1.6f, 1.6f)); yield return null; }
            yield return new WaitForSeconds(0.3f);
            yield return Take(stem + "15_feet_and_shadow");
        }

        Vector3 _sample; // the picture's colour at this place is written to the log

        /// <summary>A free spot on the floor that the room's live light reaches, and which way to face so that it falls on her back.</summary>
        bool Lit(out Vector3 spot, out float yaw)
        {
            spot = Vector3.zero;
            yaw = 0f;
            Light best = null;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.enabled && l.shadows != LightShadows.None && l.bakingOutput.lightmapBakeType != LightmapBakeType.Baked && (best == null || l.type == LightType.Directional)) best = l;
            if (best == null) return false;
            float nearest = float.MaxValue;
            Vector3 home = _player.transform.position;
            for (float x = -4f; x <= 4f; x += 0.25f)
                for (float z = -4f; z <= 4f; z += 0.25f)
                {
                    Vector3 at = home + new Vector3(x, 0f, z);
                    if (Physics.CheckCapsule(at + Vector3.up * 0.4f, at + Vector3.up * 1.5f, 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, 0.6f)) continue;
                    if (!Reached(best, at + Vector3.up * 1.5f) || !Reached(best, at + Vector3.up * 1.2f)) continue;
                    float off = (at - home).sqrMagnitude;
                    if (off >= nearest) continue;
                    nearest = off;
                    spot = at;
                }
            if (nearest == float.MaxValue) return false;
            Vector3 way = best.type == LightType.Directional ? best.transform.forward : Vector3.forward;
            yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            Debug.Log($"[Character] lit spot {spot}, by {best.name}");
            return true;
        }

        /// <summary>Nothing that casts a shadow stands between the light and this point.</summary>
        static bool Reached(Light light, Vector3 point)
        {
            Vector3 way = light.type == LightType.Directional ? -light.transform.forward * 40f : light.transform.position - point;
            if (light.type != LightType.Directional && (way.magnitude > light.range * 0.8f || Vector3.Angle(light.transform.forward, -way) > light.spotAngle * 0.35f)) return false;
            foreach (RaycastHit hit in Physics.RaycastAll(point, way.normalized, way.magnitude - 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Renderer r = hit.collider.GetComponentInParent<Renderer>();
                if (r == null || r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) return false;
            }
            return true;
        }

        /// <summary>
        /// Milliseconds a frame, with her and without her, in both views on High and Low. Written to the log. Each room is loaded
        /// once and the three ways take turns, in many short rounds, so that whatever else the PC does falls on all of them alike;
        /// the middle one of all pictures is not moved by single slow ones.
        /// </summary>
        [UnityTest, Explicit]
        public IEnumerator FrameTimes([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            const int Rounds = 6;
            string[] ways = { "without her body", "first person", "third person" };
            yield return Open(room, false);
            yield return new WaitForSeconds(3f);
            int sync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            foreach (GraphicsLevel level in new[] { GraphicsLevel.High, GraphicsLevel.Low })
            {
                Use(level);
                yield return new WaitForSeconds(2f);
                var times = new List<float>[ways.Length];
                var middles = new List<float>[ways.Length];
                for (int w = 0; w < ways.Length; w++) { times[w] = new List<float>(4000); middles[w] = new List<float>(Rounds); }
                for (int round = 0; round < Rounds; round++)
                    for (int k = 0; k < ways.Length; k++)
                    {
                        int w = round % 2 == 0 ? k : ways.Length - 1 - k; // there and back, so that a drift cancels out
                        _body.enabled = w > 0;                            // the hands stay: something has to hold the weapon
                        GameSettings.ThirdPerson = w == 2;
                        yield return new WaitForSecondsRealtime(0.6f);
                        System.GC.Collect();
                        yield return null;
                        yield return null;
                        int from = times[w].Count;
                        for (float until = Time.realtimeSinceStartup + 1.2f; Time.realtimeSinceStartup < until;) { yield return null; times[w].Add(Time.unscaledDeltaTime * 1000f); }
                        middles[w].Add(Middle(times[w].Skip(from)));
                    }
                float without = 0f;
                for (int w = 0; w < ways.Length; w++)
                {
                    float middle = Middle(times[w]);
                    if (w == 0) without = middle;
                    times[w].Sort();
                    Debug.Log($"[Character] {room}, {level}, {ways[w]}: {middle:0.00} ms a frame in the middle ({(w == 0 ? "" : $"{middle - without:+0.00;-0.00} ms with her; ")}rounds from {middles[w].Min():0.00} to {middles[w].Max():0.00}), 95 of 100 under {times[w][times[w].Count * 95 / 100]:0.0} ms, {times[w].Count} pictures");
                }
            }
            _body.enabled = true;
            QualitySettings.vSyncCount = sync;
            Application.targetFrameRate = cap;
        }

        static float Middle(IEnumerable<float> values)
        {
            List<float> all = values.OrderBy(v => v).ToList();
            return all.Count == 0 ? 0f : all[all.Count / 2];
        }

        // ---- help ----------------------------------------------------------------------------------------------------------

        /// <summary>Turns the view so that the crosshair moves onto this point.</summary>
        void TurnTo(Vector3 point)
        {
            Transform cam = _view.Share > 0f ? _view.Shown.transform : _player.cameraPivot;
            Vector3 way = (point - cam.position).normalized, have = cam.forward;
            float yaw = Mathf.DeltaAngle(Mathf.Atan2(have.x, have.z) * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
            float up = (Mathf.Asin(way.y) - Mathf.Asin(have.y)) * Mathf.Rad2Deg;
            float degrees = _player.touchSensitivity * 1080f / Mathf.Max(1f, Screen.height) * GameSettings.LookSensitivity; // for each pixel
            _player.AddLook(new Vector2(yaw, GameSettings.InvertY ? -up : up) * (0.4f / degrees));
        }

        /// <summary>What the camera is inside of, or what stands between it and her; null if nothing. Small loose things don't count.</summary>
        string Blocked(Vector3 eye, Vector3 cam)
        {
            int mask = Physics.DefaultRaycastLayers;
            int n = Physics.OverlapSphereNonAlloc(cam, Beside, s_touching, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Fixed(s_touching[i])) return "the camera is in " + Path(s_touching[i].transform);
            Vector3 way = cam - eye;
            if (way.magnitude < 0.02f) return null;
            n = Physics.RaycastNonAlloc(eye, way.normalized, s_between, way.magnitude, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Fixed(s_between[i].collider)) return "between her and the camera is " + Path(s_between[i].collider.transform);
            return null;
        }

        bool Fixed(Collider c)
        {
            if (c.transform.root == _player.transform) return false;
            Rigidbody body = c.attachedRigidbody;
            return body == null || body.isKinematic;
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

        IEnumerator TakeWhile(string name, Vector3 speed)
        {
            _player.GetComponent<CharacterController>().Move((speed + Vector3.down) * Time.deltaTime);
            yield return Take(name);
        }

        /// <summary>Draws the picture at the end of this frame and saves it as TestReports/r26_[name].jpg.</summary>
        IEnumerator Take(string name, bool hud = false)
        {
            Camera camera = _view.Shown;
            var target = new RenderTexture(1600, 740, 24); // an iPhone's shape
            var hung = new List<Canvas>();
            if (hud)
            {
                foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera;
                        canvas.planeDistance = camera.nearClipPlane + 0.02f;
                        hung.Add(canvas);
                    }
                camera.targetTexture = target;
                yield return new WaitForSeconds(0.3f);
                foreach (Graphic g in Object.FindObjectsByType<Graphic>(FindObjectsSortMode.None)) g.SetAllDirty();
                yield return null;
            }
            bool taken = false;
            _last.look = () =>
            {
                if (taken) return;
                taken = true;
                camera = _view.Shown;
                RenderTexture before = camera.targetTexture;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                if (_sample != Vector3.zero)
                {
                    Vector3 v = camera.WorldToViewportPoint(_sample);
                    Color sum = Color.black;
                    for (int y = -8; y <= 8; y++) for (int x = -8; x <= 8; x++) sum += picture.GetPixel((int)(v.x * target.width) + x, (int)(v.y * target.height) + y);
                    Debug.Log($"[Character] {name}: her hair is {sum.r / 289f * 255f:0}, {sum.g / 289f * 255f:0}, {sum.b / 289f * 255f:0}");
                }
                camera.targetTexture = before == target ? null : before;
                string folder = System.IO.Path.Combine(Application.dataPath, "../TestReports");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(System.IO.Path.Combine(folder, "r26_" + name + ".jpg"), picture.EncodeToJPG(90));
                Object.Destroy(picture);
            };
            while (!taken) yield return null;
            _last.look = null;
            foreach (Canvas canvas in hung) if (canvas != null) canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Object.Destroy(target);
        }
    }
}
