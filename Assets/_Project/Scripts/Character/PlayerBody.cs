using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RageRoom
{
    /// <summary>
    /// The player's body in the game. Every frame, after the weapon and the hands are where they belong, it reads how the
    /// player moves, looks and holds, lets <see cref="BodyMotion"/> work out a pose, and shows the right parts: from outside
    /// the whole of her; from her own eyes the body below, the arms on what she holds, and head, hair and the body's own
    /// arms only as shadow.
    /// </summary>
    [AddComponentMenu("Rage Room/Player Body")]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)] // its LateUpdate comes after HeldHands has put the hands on their grips
    public sealed class PlayerBody : MonoBehaviour
    {
        const float FloorSeconds = 0.06f;   // stepping up or down is smoothed this much
        const float MostStep = 0.45f;       // m: how far the floor is looked for above and below the feet
        const string PlainShadow = "Player shadow body"; // what the Wooden Room gives a player without a body
        const float JumpAt = 0.6f;          // m in one frame: she was put somewhere else
        const float ShadowLift = 0.12f;     // m: the arms you see look past the body's own arms, which lie in the same place, for their shadow

        /// <summary>The character of the one player in the room, or null.</summary>
        public static PlayerBody Current { get; private set; }

        public BodyMotion Motion { get; private set; }

        /// <summary>The model, a child of nothing: it stands where the player stands.</summary>
        public GameObject Model { get; private set; }

        /// <summary>The graphics level its meshes are for: "High", "Medium" or "Low".</summary>
        public string Detail { get; private set; } = "";

        enum Part { Body, Arms, Head, Hair }

        struct Piece { public Renderer renderer; public Part part; public string detail; public string[] slots; }

        PlayerLook _look;
        PlayerView _view;
        PlayerController _player;
        HeldHands _hands;
        CharacterController _capsule;
        Piece[] _pieces = new Piece[0], _arms = new Piece[0];
        readonly List<Material> _copies = new List<Material>();
        Quaternion[] _turns = new Quaternion[BodyMotion.HandBones.Length];
        int[] _which;
        Vector3 _was;
        float _floor;
        bool _placed, _outside, _shown;
        BodyFrame _frame;
        Vector3 _threwFrom;
        Quaternion _threwTurn = Quaternion.identity;
        static RaycastHit[] s_hits = new RaycastHit[16]; // grows when a query fills it

        /// <summary>
        /// Gives this player a body and a second view, if the project has a character. Called as the player wakes up; does
        /// nothing the second time.
        /// </summary>
        public static bool Attach(PlayerController player)
        {
            if (player.GetComponent<PlayerBody>() != null) return true;
            PlayerLook look = PlayerLook.Load();
            if (look == null) return false;
            var body = player.gameObject.AddComponent<PlayerBody>();
            if (body.Make(player, look)) return true;
            Destroy(body);
            return false;
        }

        bool Make(PlayerController player, PlayerLook look)
        {
            BodyFacts facts = BodyFacts.Read(look.facts.text);
            if (facts == null || player.viewCamera == null || player.cameraPivot == null) return false;
            _look = look;
            _player = player;
            _capsule = player.GetComponent<CharacterController>();
            _hands = player.GetComponentInChildren<HeldHands>(true);
            Model = Instantiate(look.body, player.transform);
            Model.transform.SetParent(null, false); // by way of the player, so that it is in the player's scene whichever is active
            Model.name = "Player Character";
            Model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            StopAnimators(Model);
            BodyRig rig = BodyRig.Read(Model.transform, facts);
            if (rig == null)
            {
                Debug.LogError("Player character: the player's model lacks a bone that player.json lists, so there is no third person. Re-import Assets/Models/Character/player.fbx.");
                Destroy(Model);
                return false;
            }
            Motion = new BodyMotion(rig, facts);
            _pieces = Sort(Model);
            LightAsOne(_pieces);
            Dress();
            WearArms();
            _view = player.gameObject.AddComponent<PlayerView>();
            _view.Set(player);
            Transform blocks = player.transform.Find(PlainShadow);
            if (blocks != null) foreach (Renderer r in blocks.GetComponentsInChildren<Renderer>(true)) r.enabled = false; // or she would throw two shadows
            Show(true);
            return true;
        }

        static void StopAnimators(GameObject model)
        {
            foreach (Animator a in model.GetComponentsInChildren<Animator>(true)) Destroy(a); // the file brings one; the bones are moved here
        }

        Piece[] Sort(GameObject model)
        {
            Renderer[] all = model.GetComponentsInChildren<Renderer>(true);
            var pieces = new List<Piece>();
            foreach (Renderer r in all)
            {
                int cut = r.name.IndexOf('_');
                if (cut < 0) continue;
                string part = r.name.Substring(0, cut);
                Material[] worn = r.sharedMaterials;
                var slots = new string[worn.Length];
                for (int i = 0; i < slots.Length; i++) slots[i] = worn[i] != null ? worn[i].name : ""; // as the model file has them
                pieces.Add(new Piece
                {
                    renderer = r, detail = r.name.Substring(cut + 1), slots = slots,
                    part = part == "Head" ? Part.Head : part == "Hair" ? Part.Hair : part == "Body" ? Part.Body : Part.Arms,
                });
                if (r is SkinnedMeshRenderer skin)
                {
                    skin.updateWhenOffscreen = false;
                    skin.quality = SkinQuality.Bone4; // the phone's quality level says 2, which pinches her elbows and shoulders
                    skin.skinnedMotionVectors = false;
                    Bounds b = skin.localBounds;
                    b.Expand(1.2f); // a lunge or raised arms go past the resting box
                    skin.localBounds = b;
                }
            }
            return pieces.ToArray();
        }

        /// <summary>
        /// The room's own light is read once for each mesh, in the middle of it. Near a lamp that made her sleeves brighter than
        /// her shirt, with a jagged line between them; so all of her reads it in her chest.
        /// </summary>
        void LightAsOne(Piece[] pieces)
        {
            Transform chest = Motion.rig.BoneOf(Motion.rig.Index("UpperChest"));
            foreach (Piece p in pieces) p.renderer.probeAnchor = chest;
        }

        /// <summary>The character's own arms take the place of the plain hands in first person.</summary>
        void WearArms()
        {
            if (_hands == null || _hands.right == null || _hands.left == null) return;
            Transform parent = _hands.right.transform.parent;
            HandRig right = MakeArm(parent, "Right Hand", false), left = MakeArm(parent, "Left Hand", true);
            if (right == null || left == null)
            {
                Debug.LogError("Player character: the character's arm lacks a bone of hand_spec.json; the plain hands stay. Re-import Assets/Models/Character/player_arm_r.fbx.");
                if (right != null) Destroy(right.gameObject);
                if (left != null) Destroy(left.gameObject);
                return;
            }
            var pieces = new List<Piece>(Sort(right.gameObject));
            pieces.AddRange(Sort(left.gameObject));
            _arms = pieces.ToArray();
            LightAsOne(_arms);
            Dress(_arms, true);
            Tint();
            foreach (Piece p in _arms) p.renderer.shadowCastingMode = ShadowCastingMode.Off; // the body's arms cast it
            _hands.Wear(right, left);
        }

        HandRig MakeArm(Transform parent, string name, bool mirrored)
        {
            GameObject model = Instantiate(_look.arm, parent);
            model.name = name;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = mirrored ? new Vector3(-1f, 1f, 1f) : Vector3.one;
            StopAnimators(model);
            var found = new Dictionary<string, Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (!found.ContainsKey(t.name)) found[t.name] = t;
            string[] names = SpecBones(_look.handSpec.text);
            var bones = new Transform[names.Length];
            for (int i = 0; i < names.Length; i++)
                if (!found.TryGetValue(names[i], out bones[i])) { Destroy(model); return null; }
            HandRig rig = model.AddComponent<HandRig>();
            rig.specJson = _look.handSpec;
            rig.bones = bones;
            if (rig.Prepare()) return rig;
            Destroy(model);
            return null;
        }

        [Serializable] sealed class SpecBone { public string name = ""; }
        [Serializable] sealed class Spec { public SpecBone[] bones = new SpecBone[0]; }

        static string[] SpecBones(string json)
        {
            Spec spec = JsonUtility.FromJson<Spec>(json);
            var names = new string[spec.bones.Length];
            for (int i = 0; i < names.Length; i++) names[i] = spec.bones[i].name;
            return names;
        }

        // ---- what it wears ------------------------------------------------------------------------------------------------

        bool Light => LevelBudgets.Current == GraphicsLevel.Low;

        /// <summary>Picks the meshes and materials for the graphics level, and the skin tone from Settings.</summary>
        void Dress()
        {
            GraphicsLevel level = LevelBudgets.Current;
            Detail = level == GraphicsLevel.Low ? "Low" : level == GraphicsLevel.Medium ? "Medium" : "High";
            Dress(_pieces, false);
            Dress(_arms, true);
            Tint();
            _shown = false; // the parts on show have changed
        }

        void Dress(Piece[] pieces, bool ownEyes)
        {
            foreach (Piece p in pieces)
            {
                Material[] slots = p.renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    Material m = _look.For(p.slots[i], Light);
                    if (m != null) slots[i] = Worn(m, ownEyes);
                }
                p.renderer.sharedMaterials = slots;
            }
        }

        /// <summary>
        /// Skin, and all that is on the arms you see in first person, has its own copy in the running game, so that a skin tone
        /// and those arms' shadow never change the project's materials.
        /// </summary>
        Material Worn(Material m, bool ownEyes)
        {
            if (!ownEyes && !IsSkin(m)) return m;
            string name = m.name + (ownEyes ? " (own eyes)" : " (tone)");
            foreach (Material s in _copies) if (s != null && s.name == name) return s;
            var own = new Material(m) { name = name };
            if (ownEyes) own.SetFloat("_ShadowLift", ShadowLift);
            _copies.Add(own);
            return own;
        }

        static bool IsSkin(Material m) => m.name.StartsWith("skin", StringComparison.Ordinal);

        void Tint()
        {
            Color tone = PlayerLook.Tones[Mathf.Clamp(GameSettings.SkinTone, 0, PlayerLook.Tones.Length - 1)];
            foreach (Material s in _copies) if (s != null && IsSkin(s)) s.SetColor("_BaseColor", tone);
        }

        void OnEnable()
        {
            Current = this;
            GameSettings.Changed += OnSettings;
            if (Model != null) Model.SetActive(true);
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            GameSettings.Changed -= OnSettings;
            if (Model != null) Model.SetActive(false);
        }

        void OnDestroy()
        {
            if (Model != null) Destroy(Model);
            foreach (Material s in _copies) if (s != null) Destroy(s);
        }

        void OnSettings()
        {
            string detail = Detail;
            Dress();
            if (Detail != detail) Motion.chains.Settle();
        }

        /// <summary>Shows her from outside or from her own eyes. Only the meshes of the present level are ever drawn.</summary>
        void Show(bool force = false)
        {
            bool outside = _view != null && _view.SeenFromOutside;
            if (!force && _shown && outside == _outside) return;
            _shown = true;
            _outside = outside;
            foreach (Piece p in _pieces)
            {
                p.renderer.enabled = p.detail == Detail;
                p.renderer.shadowCastingMode = outside || p.part == Part.Body ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            }
            string arm = Detail == "Low" ? "Low" : "High";
            foreach (Piece p in _arms) p.renderer.enabled = !outside && p.detail == arm;
        }

        // ---- every frame --------------------------------------------------------------------------------------------------

        void LateUpdate()
        {
            if (Motion == null || _view == null) return;
            if (LevelDetail() != Detail) Dress(); // the level was changed without a setting (Auto steps down)
            Show();
            if (PauseMenu.AnyOpen && _placed) return;

            float dt = Time.deltaTime;
            Vector3 at = transform.position;
            bool jumped = !_placed || (at - _was).sqrMagnitude > JumpAt * JumpAt;
            float floor = FloorUnder(at);
            if (jumped)
            {
                Motion.Settle();
                _floor = floor;
                _placed = true;
                _was = at;
            }
            else _floor = Mathf.Lerp(_floor, floor, 1f - Mathf.Exp(-dt / FloorSeconds));
            if (dt > 1e-5f)
            {
                Vector3 v = (at - _was) / dt;
                v.y = 0f;
                _frame.velocity = v;
                _was = at;
            }
            HeldSway sway = _view.Sway;
            _frame.dt = dt;
            _frame.hairDt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _frame.ground = new Vector3(at.x, _floor, at.z);
            _frame.yaw = _view.BodyYaw;
            _frame.pitch = _view.Pitch;
            _frame.twist = sway.Twist;
            _frame.arch = sway.Arch;
            _frame.windup = sway.Windup;
            _frame.armed = _player.swing != null && _player.swing.Current != null || sway.Windup > 0f;
            _frame.ownEyes = 1f - _view.Share;
            _frame.lowHair = Light;
            ReadHands(sway);
            Motion.Step(_frame);
            Model.transform.SetPositionAndRotation(Motion.Root, Motion.RootTurn);
            Motion.rig.Apply();
        }

        static string LevelDetail()
        {
            GraphicsLevel level = LevelBudgets.Current;
            return level == GraphicsLevel.Low ? "Low" : level == GraphicsLevel.Medium ? "Medium" : "High";
        }

        void ReadHands(HeldSway sway)
        {
            bool on = _hands != null && _hands.Shown && _hands.right != null && _hands.left != null;
            _frame.rightHolds = on && _hands.RightHolds;
            _frame.leftHolds = on && _hands.LeftHolds;
            if (_hands == null || _hands.right == null || _hands.left == null) return;
            if (_which == null)
            {
                _which = new int[BodyMotion.HandBones.Length];
                for (int i = 0; i < _which.Length; i++) _which[i] = _hands.right.IndexOf(BodyMotion.HandBones[i]);
            }
            Transform right = _hands.right.transform, left = _hands.left.transform;
            if (_frame.rightHolds) { _frame.rightAt = right.position; _frame.rightTurn = right.rotation; }
            if (_frame.leftHolds) { _frame.leftAt = left.position; _frame.leftTurn = left.rotation; }
            _hands.right.ReadTurns(_which, _turns);
            Motion.SetFingers(false, _turns);
            _hands.left.ReadTurns(_which, _turns);
            Motion.SetFingers(true, _turns);
            Throwing(sway);
        }

        /// <summary>After a throw the arm swings on through where the thing left it, then comes down.</summary>
        void Throwing(HeldSway sway)
        {
            if (sway.Thrown <= 0f)
            {
                _threwFrom = _frame.rightAt;
                _threwTurn = _frame.rightTurn;
                return;
            }
            float t = 1f - sway.Thrown, swing = Mathf.Clamp01(t / 0.45f), down = Mathf.Clamp01((t - 0.45f) / 0.55f);
            swing = swing * swing * (3f - 2f * swing);
            Quaternion flat = Quaternion.Euler(0f, _view.BodyYaw, 0f);
            Vector3 eye = _view.Eye.transform.position, front = eye + flat * new Vector3(0.10f, -0.02f, 0.58f), low = eye + flat * new Vector3(-0.02f, -0.55f, 0.36f);
            Vector3 hand = Vector3.Lerp(Vector3.Lerp(_threwFrom, front, swing), low, down);
            Quaternion turn = flat * Quaternion.Euler(Mathf.Lerp(-10f, 55f, down), -10f, 0f);
            _frame.rightHolds = true;
            _frame.rightAt = hand;
            _frame.rightTurn = Quaternion.Slerp(_threwTurn, turn, swing);
            if (!sway.ThrownWithBoth) return;
            _frame.leftHolds = true;
            _frame.leftAt = hand + flat * new Vector3(-0.24f, 0f, 0f);
            _frame.leftTurn = _frame.rightTurn;
        }

        /// <summary>
        /// The height of the floor under her. A character controller hovers a little (its skin), so the floor is looked for;
        /// loose things and debris she stands on don't count.
        /// </summary>
        float FloorUnder(Vector3 at)
        {
            int mask = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask & ~RageRoomLayers.DebrisMask;
            int n;
            while ((n = Physics.RaycastNonAlloc(at + Vector3.up * MostStep, Vector3.down, s_hits, 2f * MostStep, mask, QueryTriggerInteraction.Ignore)) == s_hits.Length) s_hits = new RaycastHit[n * 2];
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (s_hits[i].normal.y < 0.5f || s_hits[i].point.y <= best || s_hits[i].collider.transform.root == transform.root) continue;
                Rigidbody body = s_hits[i].collider.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;
                best = s_hits[i].point.y;
            }
            return float.IsNegativeInfinity(best) ? at.y - (_capsule != null ? _capsule.skinWidth : 0f) : best;
        }
    }
}
