using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds your hands (spec §6.1): reads the measured grips (Data/Hands/grips.json) into <see cref="GripPose"/> assets and
    /// into each weapon, puts two skinned hands (the right model and its mirror) on the camera, and makes the three skin
    /// materials. Nothing here is drawn by hand: the model comes from the Blender script, the numbers from its measurements.
    /// </summary>
    internal static class HandsBuilder
    {
        internal const string GripsPath = RageRoomSetup.Root + "/Data/Hands/grips.json";
        internal const string SpecPath = RageRoomSetup.Root + "/Data/Hands/hand_spec.json";
        internal const string ModelPath = "Assets/Models/Hands/hand_r.fbx";
        internal const string Folder = RageRoomSetup.Root + "/Generated/Hands";
        const string LitShader = "Universal Render Pipeline/Lit";

        /// <summary>Base colours of the three skin tones (light, medium, dark).</summary>
        static readonly Color[] s_tones =
        {
            new Color(0.87f, 0.69f, 0.58f), new Color(0.66f, 0.46f, 0.34f), new Color(0.36f, 0.24f, 0.18f),
        };

        static readonly string[] s_toneNames = { "Light", "Medium", "Dark" };

        [Serializable] sealed class SpecBone { public string name = ""; }
        [Serializable] sealed class Spec { public SpecBone[] bones = new SpecBone[0]; }
        [Serializable] internal sealed class HandRecord
        {
            public float[] position = new float[3];
            public float[] rotation = new float[4];
            public bool mirrored;
            public float[] curl = new float[FingerAngles.CurlCount];
            public float[] spread = new float[FingerAngles.Fingers];
        }
        [Serializable] internal sealed class GripEntry
        {
            public string id = "", kind = "";
            public bool twoHanded;
            public HandRecord main = new HandRecord();
            public HandRecord off = new HandRecord();
        }
        [Serializable] sealed class GripFile { public GripEntry[] grips = new GripEntry[0]; }

        /// <summary>The measured grip of a model (its id in Assets/Models), or null if the file has none.</summary>
        internal static GripEntry Find(string modelId)
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(GripsPath);
            if (text == null) return null;
            GripFile file;
            try { file = JsonUtility.FromJson<GripFile>(text.text); }
            catch (ArgumentException) { return null; }
            if (file == null || file.grips == null) return null;
            foreach (GripEntry g in file.grips)
                if (g != null && g.id == modelId) return g;
            return null;
        }

        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);
        static Quaternion Q(float[] a) => new Quaternion(a[0], a[1], a[2], a[3]);

        /// <summary>Writes the grip into the weapon's definition: its kind, both wrist points, and whether two hands hold it.</summary>
        internal static bool Fill(WeaponDef def, string modelId, out string problem)
        {
            problem = null;
            GripEntry g = Find(modelId);
            if (g == null)
            {
                problem = $"{modelId} has no measured grip in {GripsPath}";
                def.gripKind = GripKind.None;
                return false;
            }
            def.gripKind = GripKinds.Parse(g.kind);
            def.twoHanded = g.twoHanded;
            def.gripMainLocal = V(g.main.position);
            def.gripOffLocal = g.twoHanded ? V(g.off.position) : Vector3.zero;
            return true;
        }

        /// <summary>The pose asset of one hand of a grip (made once, reused; its numbers follow the file).</summary>
        internal static GripPose EnsurePose(string name, GripKind kind, HandRecord hand)
        {
            RageRoomSetup.EnsureFolder(Folder);
            string path = $"{Folder}/{name}.asset";
            var pose = AssetDatabase.LoadAssetAtPath<GripPose>(path);
            bool created = pose == null;
            if (created) pose = ScriptableObject.CreateInstance<GripPose>();
            pose.kind = kind;
            pose.curl = (float[])hand.curl.Clone();
            pose.spread = (float[])hand.spread.Clone();
            if (created) AssetDatabase.CreateAsset(pose, path);
            else EditorUtility.SetDirty(pose);
            return pose;
        }

        /// <summary>
        /// Gives a swung weapon its grip points (children of the model's holder, so they move with it) and the poses its
        /// fingers close to. 'holder' is the transform the model sits under, in the model's own space.
        /// </summary>
        internal static void Attach(MeleeWeapon weapon, Transform holder, string modelId, string weaponId, out string problem)
        {
            problem = null;
            GripEntry g = Find(modelId);
            if (g == null) { problem = $"{modelId} has no measured grip in {GripsPath}"; return; }
            GripKind kind = GripKinds.Parse(g.kind);
            weapon.gripMain = MakePoint(holder, "Grip Main", g.main);
            weapon.gripPose = EnsurePose($"Grip_{weaponId}_main", kind, g.main);
            if (g.twoHanded)
            {
                weapon.gripOff = MakePoint(holder, "Grip Off", g.off);
                weapon.gripPoseOff = EnsurePose($"Grip_{weaponId}_off", kind, g.off);
            }
        }

        /// <summary>
        /// Gives a thing held in the hand (a stone, the bowling ball, the extinguisher: the picture in your hand) its grip
        /// points as children of its model and the poses its fingers close to. False, with the problem, if there is no grip.
        /// </summary>
        internal static bool AttachHeld(GameObject look, string modelId, out Transform main, out GripPose mainPose, out Transform off, out GripPose offPose, out string problem)
        {
            problem = null;
            main = null; mainPose = null; off = null; offPose = null;
            GripEntry g = Find(modelId);
            if (g == null) { problem = $"{modelId} has no measured grip in {GripsPath}"; return false; }
            GripKind kind = GripKinds.Parse(g.kind);
            main = MakePoint(look.transform, "Grip Main", g.main);
            mainPose = EnsurePose($"Grip_{modelId}_main", kind, g.main);
            if (g.twoHanded)
            {
                off = MakePoint(look.transform, "Grip Off", g.off);
                offPose = EnsurePose($"Grip_{modelId}_off", kind, g.off);
            }
            return true;
        }

        static Transform MakePoint(Transform holder, string name, HandRecord hand)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(holder, false);
            t.localPosition = V(hand.position);
            t.localRotation = Q(hand.rotation);
            return t;
        }

        // ---- The hands themselves ---------------------------------------------------------------------------------------

        /// <summary>The three skin materials (made once). Null if neither the URP nor the built-in shader is found.</summary>
        internal static Material[] EnsureSkins()
        {
            RageRoomSetup.EnsureFolder(Folder);
            var skins = new Material[s_tones.Length];
            for (int i = 0; i < skins.Length; i++)
            {
                string path = $"{Folder}/Skin_{s_toneNames[i]}.mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing != null) { skins[i] = existing; continue; }
                Shader shader = Shader.Find(LitShader);
                bool urp = shader != null;
                if (!urp) shader = Shader.Find("Standard");
                if (shader == null) return null;
                var m = new Material(shader) { name = $"Skin {s_toneNames[i]}" };
                Color c = s_tones[i];
                // a warm tint in the emission fakes light passing through skin at the edges: low, so the hand still takes the room's light
                Color glow = new Color(c.r * 0.9f, c.g * 0.45f, c.b * 0.35f) * 0.06f;
                if (urp)
                {
                    m.SetColor("_BaseColor", c);
                    m.SetFloat("_Smoothness", 0.32f);
                    m.SetFloat("_Metallic", 0f);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", glow);
                }
                else
                {
                    m.color = c;
                    m.SetFloat("_Glossiness", 0.32f);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", glow);
                }
                AssetDatabase.CreateAsset(m, path);
                skins[i] = m;
            }
            return skins;
        }

        /// <summary>Puts your two hands under the camera, ready to hold (the arsenal tells them what). Null, with an error logged, if the hand model is missing.</summary>
        internal static HeldHands Build(Transform camera, Arsenal arsenal, Grabber grabber = null)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var spec = AssetDatabase.LoadAssetAtPath<TextAsset>(SpecPath);
            if (model == null || spec == null)
            {
                Debug.LogError($"Rage Room: your hands could not be built: {(model == null ? ModelPath : SpecPath)} is not in the project (copy the kit's Assets folder over the project).");
                return null;
            }
            Spec names;
            try { names = JsonUtility.FromJson<Spec>(spec.text); }
            catch (ArgumentException) { names = null; }
            if (names == null || names.bones == null || names.bones.Length == 0)
            {
                Debug.LogError($"Rage Room: your hands could not be built: {SpecPath} could not be read.");
                return null;
            }

            var root = new GameObject("Hands");
            root.transform.SetParent(camera, false);
            HandRig rightRig = MakeHand(root.transform, "Right Hand", model, spec, names, false);
            HandRig leftRig = MakeHand(root.transform, "Left Hand", model, spec, names, true);
            if (rightRig == null || leftRig == null)
            {
                Debug.LogError("Rage Room: your hands could not be built: the hand model does not have the bones the spec names.");
                UnityEngine.Object.DestroyImmediate(root);
                return null;
            }

            Transform relaxed = new GameObject("Relaxed Left Hand").transform;
            relaxed.SetParent(camera, false);
            relaxed.localPosition = new Vector3(-0.26f, -0.38f, 0.26f);
            relaxed.localRotation = Quaternion.Euler(18f, 12f, 20f);

            var hands = root.AddComponent<HeldHands>();
            hands.right = rightRig;
            hands.left = leftRig;
            hands.arsenal = arsenal;
            hands.relaxedLeft = relaxed;
            hands.skins = EnsureSkins() ?? new Material[0];
            hands.view = camera;
            hands.grabber = grabber;
            GripEntry pickup = Find("pickup");
            if (pickup == null) Debug.LogError($"Rage Room: the pick-up grip is missing from {GripsPath}, so your hands will not take hold of things you pick up.");
            else hands.pickupPose = EnsurePose("Grip_pickup", GripKind.Pickup, pickup.main);
            return hands;
        }

        /// <summary>One hand from any model that has the spec's bones, ready to pose. Null if the model, the spec or a bone is missing.</summary>
        internal static HandRig MakeHand(Transform parent, string name, string modelPath, bool mirrored)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var spec = AssetDatabase.LoadAssetAtPath<TextAsset>(SpecPath);
            if (model == null || spec == null) return null;
            Spec names;
            try { names = JsonUtility.FromJson<Spec>(spec.text); }
            catch (ArgumentException) { return null; }
            return names == null || names.bones == null || names.bones.Length == 0 ? null : MakeHand(parent, name, model, spec, names, mirrored);
        }

        static HandRig MakeHand(Transform parent, string name, GameObject model, TextAsset spec, Spec names, bool mirrored)
        {
            GameObject hand = UnityEngine.Object.Instantiate(model);
            hand.name = name;
            hand.transform.SetParent(parent, false);
            if (mirrored) hand.transform.localScale = new Vector3(-1f, 1f, 1f);
            var all = new Dictionary<string, Transform>();
            foreach (Transform t in hand.GetComponentsInChildren<Transform>(true)) if (!all.ContainsKey(t.name)) all[t.name] = t;
            var bones = new Transform[names.bones.Length];
            for (int i = 0; i < bones.Length; i++)
                if (!all.TryGetValue(names.bones[i].name, out bones[i])) { UnityEngine.Object.DestroyImmediate(hand); return null; }
            var rig = hand.AddComponent<HandRig>();
            rig.specJson = spec;
            rig.bones = bones;
            return rig;
        }
    }
}
