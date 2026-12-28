using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Your own two hands (spec §6.1): the right hand takes hold of the weapon at its main grip and the left at its second
    /// grip, or hangs relaxed at the side when the weapon is held in one hand. Each hand is put on its grip point every
    /// <c>LateUpdate</c>, after the swing has moved the weapon, so a hand never lags or slides. A little wrist tilt (never
    /// more than <see cref="MaxTiltDegrees"/>) follows how fast the weapon turns. Changing weapon moves the hands straight
    /// onto the new one and closes the fingers on it from wherever they are, so no hand is ever left holding the old grip.
    /// The skin tone follows Settings.
    /// </summary>
    [AddComponentMenu("Rage Room/Held Hands")]
    [DisallowMultipleComponent]
    public class HeldHands : MonoBehaviour
    {
        public const float MaxTiltDegrees = 8f;
        public const float SqueezeDegrees = 10f;
        const float TiltPerDegreePerSecond = MaxTiltDegrees / 900f; // full tilt at 900 degrees per second
        const float TiltRate = 90f;                                 // degrees per second the tilt follows its target
        const float LetGoSeconds = 0.3f;                            // after a release the hands stay a moment, then go

        public HandRig right;
        public HandRig left;
        public Arsenal arsenal;

        [Tooltip("Where the free left hand hangs, relaxed, when the weapon is held in one hand (a child of the camera).")]
        public Transform relaxedLeft;

        [Tooltip("The camera the hands hang from. Leave empty to use this object's parent.")]
        public Transform view;

        [Tooltip("The skin materials, one per tone in Settings (light, medium, dark).")]
        public Material[] skins = new Material[0];

        [Header("Picking things up")]
        [Tooltip("What you pick up with E: the hands take hold of it (set by the room builder).")]
        public Grabber grabber;

        [Tooltip("The fingers' pose on anything picked up (palm down on the nearest surface).")]
        public GripPose pickupPose;

        [Tooltip("Where the wrist sits from the touched surface point, in the hand's own frame (m).")]
        public Vector3 pickupWrist = new Vector3(-0.008f, 0.018f, -0.055f);

        [Tooltip("Things this long (m) or longer are taken in both hands.")]
        [Min(0.05f)] public float twoHandsAbove = 0.28f;

        [Tooltip("The hands are never closer than this to the camera (m); the near plane is 0.03.")]
        [Min(0.05f)] public float minCameraDistance = 0.22f;

        Renderer[] _rightRenderers = new Renderer[0];
        Renderer[] _leftRenderers = new Renderer[0];
        Transform _mainAttach, _offAttach;
        Quaternion _mainPrev = Quaternion.identity, _offPrev = Quaternion.identity;
        float _mainTilt, _offTilt;
        bool _hidden;
        bool _shown;
        float _hideAt = -1f;
        GripPose _mainPose, _squeezed;
        bool _squeezing;
        Rigidbody _body;
        float _restoreAt = -1f;
        Transform _bodyMain, _bodyOff;
        Vector3 _bodyMainPos, _bodyOffPos;
        Quaternion _bodyMainRot = Quaternion.identity, _bodyOffRot = Quaternion.identity;
        static readonly System.Collections.Generic.List<Collider> s_colliders = new System.Collections.Generic.List<Collider>(8);

        /// <summary>The hands are free again (they let go of a picked-up thing and the weapon's grip came back): whatever you hold in them should take hold again.</summary>
        public event System.Action Freed;

        /// <summary>The right hand holds something.</summary>
        public bool RightHolds { get; private set; }

        /// <summary>The left hand holds something (a second grip); false when it hangs relaxed or is hidden.</summary>
        public bool LeftHolds { get; private set; }

        /// <summary>The hands are on screen.</summary>
        public bool Shown => _shown && !_hidden;

        /// <summary>The wrist tilt of each hand right now, in degrees.</summary>
        public float MainTilt => _mainTilt;
        public float OffTilt => _offTilt;

        void Awake()
        {
            if (right != null) _rightRenderers = right.GetComponentsInChildren<Renderer>(true);
            if (left != null) _leftRenderers = left.GetComponentsInChildren<Renderer>(true);
            SetShown(false);
        }

        void OnEnable()
        {
            GameSettings.Changed += ApplySkin;
            if (arsenal != null) arsenal.Equipped += OnEquipped;
            if (grabber != null) { grabber.Grabbed += HoldBody; grabber.Dropped += OnDropped; }
            ApplySkin();
        }

        void OnDisable()
        {
            GameSettings.Changed -= ApplySkin;
            if (arsenal != null) arsenal.Equipped -= OnEquipped;
            if (grabber != null) { grabber.Grabbed -= HoldBody; grabber.Dropped -= OnDropped; }
        }

        void Start()
        {
            if (arsenal != null && arsenal.Current != null) OnEquipped(arsenal.Current);
        }

        void OnEquipped(WeaponDef def)
        {
            if (_body != null) { ShowWeapons(false); return; } // the thing in your hands stays there
            MeleeWeapon weapon = null;
            if (arsenal != null && arsenal.CurrentIndex >= 0 && arsenal.CurrentIndex < arsenal.hands.Length) weapon = arsenal.hands[arsenal.CurrentIndex];
            if (weapon != null && weapon.gripPose != null && weapon.gripMain != null)
            {
                bool two = weapon.gripPoseOff != null && weapon.gripOff != null;
                Hold(weapon.gripPose, weapon.gripMain, two ? weapon.gripPoseOff : null, two ? weapon.gripOff : null);
            }
            else Hide();
        }

        /// <summary>
        /// Take hold: the right hand on 'mainAttach' with the pose 'main'; the left on 'offAttach' with 'off', or relaxed at
        /// the side when there is no second grip. Both start closing from where their fingers are now.
        /// </summary>
        public void Hold(GripPose main, Transform mainAttach, GripPose off = null, Transform offAttach = null)
        {
            DropBody();
            HoldAt(main, mainAttach, off, offAttach);
        }

        void HoldAt(GripPose main, Transform mainAttach, GripPose off, Transform offAttach)
        {
            _hideAt = -1f;
            _mainPose = main;
            _squeezing = false;
            _mainAttach = mainAttach;
            _offAttach = offAttach;
            RightHolds = main != null && mainAttach != null;
            LeftHolds = off != null && offAttach != null;
            if (right != null) right.SetPose(RightHolds ? main : null);
            if (left != null) left.SetPose(LeftHolds ? off : null);
            if (RightHolds) _mainPrev = mainAttach.rotation;
            if (LeftHolds) _offPrev = offAttach.rotation;
            _mainTilt = 0f;
            _offTilt = 0f;
            SetShown(RightHolds);
            PlaceAll(0f);
        }

        /// <summary>You are holding a loose thing picked up with E.</summary>
        public bool HoldsBody => !ReferenceEquals(_body, null) && _body != null;

        /// <summary>
        /// The hands take hold of a loose thing: the right on the point of its surface nearest your right side, palm down, and
        /// the left on the nearest point to your left when the thing is long enough for two hands. The hands stay on those
        /// spots of the thing as it moves, and never come closer to the camera than <see cref="minCameraDistance"/>.
        /// </summary>
        public void HoldBody(Rigidbody body)
        {
            if (body == null || pickupPose == null || right == null) return;
            EnsureAnchors();
            Transform cam = View;
            if (cam == null) return;
            _restoreAt = -1f;
            _body = body;
            ShowWeapons(false); // the weapon you carried is put away while your hands are on something else
            Vector3 rightRef = cam.TransformPoint(new Vector3(0.25f, -0.15f, 0.45f));
            Vector3 leftRef = cam.TransformPoint(new Vector3(-0.25f, -0.15f, 0.45f));
            Aim(body, rightRef, cam, out _bodyMainPos, out _bodyMainRot, out Vector3 mainSurface);
            bool two = false;
            if (left != null && LongestSide(body) >= twoHandsAbove)
            {
                Aim(body, leftRef, cam, out _bodyOffPos, out _bodyOffRot, out Vector3 offSurface);
                two = (offSurface - mainSurface).magnitude > 0.08f;
            }
            FollowBody();
            HoldAt(pickupPose, _bodyMain, two ? pickupPose : null, two ? _bodyOff : null);
        }

        Transform View => view != null ? view : transform.parent;

        void EnsureAnchors()
        {
            if (_bodyMain != null) return;
            _bodyMain = new GameObject("Held Surface Right").transform;
            _bodyMain.SetParent(transform, false);
            _bodyOff = new GameObject("Held Surface Left").transform;
            _bodyOff.SetParent(transform, false);
        }

        static float LongestSide(Rigidbody body)
        {
            body.GetComponentsInChildren(false, s_colliders);
            float longest = 0f;
            for (int i = 0; i < s_colliders.Count; i++)
            {
                Vector3 s = s_colliders[i].bounds.size;
                longest = Mathf.Max(longest, Mathf.Max(s.x, Mathf.Max(s.y, s.z)));
            }
            s_colliders.Clear();
            return longest;
        }

        /// <summary>The wrist spot (in the body's own space) of a hand that takes the body's surface nearest 'reference'.</summary>
        void Aim(Rigidbody body, Vector3 reference, Transform cam, out Vector3 localPosition, out Quaternion localRotation, out Vector3 surface)
        {
            body.GetComponentsInChildren(false, s_colliders);
            surface = body.worldCenterOfMass;
            float best = float.MaxValue;
            for (int i = 0; i < s_colliders.Count; i++)
            {
                Collider c = s_colliders[i];
                if (c.isTrigger) continue;
                var mesh = c as MeshCollider;
                Vector3 p = mesh != null && !mesh.convex ? Clamped(c.bounds, reference) : c.ClosestPoint(reference);
                float d = (p - reference).sqrMagnitude;
                if (d < best) { best = d; surface = p; }
            }
            s_colliders.Clear();
            Vector3 normal = surface - body.worldCenterOfMass;
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : cam.up;
            Vector3 forward = Vector3.ProjectOnPlane(cam.forward, normal);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(cam.up, normal);
            Quaternion rotation = Quaternion.LookRotation(forward.normalized, normal);
            localPosition = body.transform.InverseTransformPoint(surface + rotation * pickupWrist);
            localRotation = Quaternion.Inverse(body.transform.rotation) * rotation;
        }

        static Vector3 Clamped(Bounds b, Vector3 p)
            => new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), Mathf.Clamp(p.y, b.min.y, b.max.y), Mathf.Clamp(p.z, b.min.z, b.max.z));

        void FollowBody()
        {
            Transform cam = View;
            PlaceAnchor(_bodyMain, _bodyMainPos, _bodyMainRot, cam);
            if (LeftHolds) PlaceAnchor(_bodyOff, _bodyOffPos, _bodyOffRot, cam);
        }

        void PlaceAnchor(Transform anchor, Vector3 localPosition, Quaternion localRotation, Transform cam)
        {
            Vector3 p = _body.transform.TransformPoint(localPosition);
            Vector3 away = p - cam.position;
            if (away.magnitude < minCameraDistance)
                p = cam.position + (away.sqrMagnitude > 1e-8f ? away.normalized : cam.forward) * minCameraDistance;
            anchor.SetPositionAndRotation(p, _body.transform.rotation * localRotation);
        }

        void DropBody() { _body = null; _restoreAt = -1f; }

        /// <summary>Draws (or hides) the swung weapons' models; hidden while you carry a loose thing.</summary>
        void ShowWeapons(bool shown)
        {
            if (arsenal == null) return;
            for (int i = 0; i < arsenal.hands.Length; i++)
            {
                if (arsenal.hands[i] == null) continue;
                arsenal.hands[i].GetComponentsInChildren(true, s_renderers);
                for (int r = 0; r < s_renderers.Count; r++) s_renderers[r].enabled = shown;
                s_renderers.Clear();
            }
        }

        static readonly System.Collections.Generic.List<Renderer> s_renderers = new System.Collections.Generic.List<Renderer>(8);

        void OnDropped(Rigidbody body)
        {
            if (!ReferenceEquals(_body, body)) return;
            ReleaseHands();
            _body = null;
            _restoreAt = Time.unscaledTime + LetGoSeconds;
        }

        /// <summary>The picked-up thing is gone: the weapon you were holding is taken up again.</summary>
        void Restore()
        {
            _restoreAt = -1f;
            ShowWeapons(true);
            _hideAt = -1f;
            OnEquipped(arsenal != null ? arsenal.Current : null);
            Freed?.Invoke();
        }

        /// <summary>
        /// The hand on the handle squeezes (the extinguisher's trigger): its fingers close a little further than the grip,
        /// then relax back.
        /// </summary>
        public void Squeeze(bool on)
        {
            if (!RightHolds || _mainPose == null || right == null || on == _squeezing) return;
            _squeezing = on;
            if (!on) { right.SetPose(_mainPose, 0.1f); return; }
            if (_squeezed == null) _squeezed = ScriptableObject.CreateInstance<GripPose>();
            _squeezed.kind = _mainPose.kind;
            for (int i = 0; i < FingerAngles.CurlCount; i++) _squeezed.curl[i] = _mainPose.curl[i];
            for (int i = 0; i < FingerAngles.Fingers; i++) _squeezed.spread[i] = _mainPose.spread[i];
            for (int finger = 1; finger < FingerAngles.Fingers; finger++)
                for (int joint = 0; joint < 2; joint++) _squeezed.curl[finger * FingerAngles.JointsPerFinger + joint] += SqueezeDegrees;
            right.SetPose(_squeezed, 0.07f);
        }

        /// <summary>Let go: the fingers open, and the hands go a moment later (a throw, the end of the spray).</summary>
        public void Release()
        {
            DropBody();
            ReleaseHands();
        }

        void ReleaseHands()
        {
            _squeezing = false;
            RightHolds = false;
            LeftHolds = false;
            _mainAttach = null;
            _offAttach = null;
            if (right != null) right.Release();
            if (left != null) left.Release();
            _hideAt = Time.unscaledTime + LetGoSeconds;
        }

        /// <summary>Nothing held: both hands go.</summary>
        public void Hide()
        {
            DropBody();
            _squeezing = false;
            RightHolds = false;
            LeftHolds = false;
            _mainAttach = null;
            _offAttach = null;
            _hideAt = -1f;
            if (right != null) right.Release(0f);
            if (left != null) left.Release(0f);
            SetShown(false);
        }

        /// <summary>
        /// Puts other hands in the place of these (the character's own arms), holding what these held. The old ones are
        /// destroyed. The new ones come with their own materials, so 'skins' is not used any more.
        /// </summary>
        public void Wear(HandRig newRight, HandRig newLeft)
        {
            if (newRight == null || newLeft == null) return;
            skins = new Material[0];
            Swap(ref right, newRight, ref _rightRenderers);
            Swap(ref left, newLeft, ref _leftRenderers);
            ApplyVisibility();
            if (_shown) PlaceAll(0f);
        }

        static void Swap(ref HandRig hand, HandRig next, ref Renderer[] renderers)
        {
            GripPose pose = hand != null ? hand.Pose : null;
            if (hand != null)
            {
                next.transform.SetPositionAndRotation(hand.transform.position, hand.transform.rotation);
                Destroy(hand.gameObject);
            }
            hand = next;
            renderers = next.GetComponentsInChildren<Renderer>(true);
            next.SetPose(pose, 0f);
        }

        /// <summary>The photo and pause screens hide the hands while they are up.</summary>
        public void SetHidden(bool hidden)
        {
            _hidden = hidden;
            ApplyVisibility();
        }

        void SetShown(bool shown)
        {
            _shown = shown;
            ApplyVisibility();
        }

        void ApplyVisibility()
        {
            bool on = _shown && !_hidden;
            if (right != null) right.gameObject.SetActive(on);
            if (left != null) left.gameObject.SetActive(on);
        }

        void ApplySkin()
        {
            if (skins == null || skins.Length == 0) return;
            Material skin = skins[Mathf.Clamp(GameSettings.SkinTone, 0, skins.Length - 1)];
            if (skin == null) return;
            for (int i = 0; i < _rightRenderers.Length; i++) _rightRenderers[i].sharedMaterial = skin;
            for (int i = 0; i < _leftRenderers.Length; i++) _leftRenderers[i].sharedMaterial = skin;
        }

        void LateUpdate()
        {
            if (!ReferenceEquals(_body, null))
            {
                if (_body == null) { _body = null; ReleaseHands(); _restoreAt = Time.unscaledTime + LetGoSeconds; } // destroyed in your hands
                else FollowBody();
            }
            if (_restoreAt >= 0f && Time.unscaledTime >= _restoreAt) Restore();
            if (_hideAt >= 0f && Time.unscaledTime >= _hideAt) { _hideAt = -1f; SetShown(false); }
            if (!_shown) return;
            PlaceAll(Time.deltaTime);
        }

        void PlaceAll(float dt)
        {
            if ((RightHolds && _mainAttach == null) || (LeftHolds && _offAttach == null)) { Hide(); return; } // a grip point was destroyed with its weapon
            if (RightHolds && right != null) Place(right, _mainAttach, ref _mainPrev, ref _mainTilt, dt);
            if (left == null) return;
            if (LeftHolds) Place(left, _offAttach, ref _offPrev, ref _offTilt, dt);
            else if (relaxedLeft != null) left.transform.SetPositionAndRotation(relaxedLeft.position, relaxedLeft.rotation);
        }

        /// <summary>Puts a hand exactly on its grip point and turns its wrist a little with the weapon's swing.</summary>
        static void Place(HandRig hand, Transform attach, ref Quaternion previous, ref float tilt, float dt)
        {
            Quaternion q = attach.rotation;
            if (dt > 1e-5f)
            {
                // the weapon's angular velocity from how its three axes moved (exact for small steps); the part about the palm's normal
                Vector3 f0 = previous * Vector3.forward, r0 = previous * Vector3.right, u0 = previous * Vector3.up;
                Vector3 f1 = q * Vector3.forward, r1 = q * Vector3.right, u1 = q * Vector3.up;
                Vector3 turn = 0.5f * (Vector3.Cross(f0, f1) + Vector3.Cross(r0, r1) + Vector3.Cross(u0, u1));
                float degreesPerSecond = Vector3.Dot(turn, u1) * Mathf.Rad2Deg / dt;
                float target = Mathf.Clamp(degreesPerSecond * TiltPerDegreePerSecond, -MaxTiltDegrees, MaxTiltDegrees);
                tilt = Mathf.MoveTowards(tilt, target, TiltRate * Mathf.Max(Time.unscaledDeltaTime, dt));
            }
            previous = q;
            hand.transform.SetPositionAndRotation(attach.position, q * Quaternion.AngleAxis(tilt, Vector3.up));
        }
    }
}
