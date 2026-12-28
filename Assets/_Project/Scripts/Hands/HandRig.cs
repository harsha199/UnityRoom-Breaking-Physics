using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// One hand's skeleton: bends the finger joints to a <see cref="GripPose"/> and eases between poses (spec §6.1). Bone
    /// names, rest positions and joint limits come from the hand's own data (Data/Hands/hand_spec.json). The axes each joint
    /// turns about are given in the hand's frame, so they are turned into each bone's local axes from its rest orientation:
    /// the rig works whatever way the model's bones happen to be oriented. Blending runs on unscaled time, so slow motion and
    /// hit-stop never freeze a hand. Angles are clamped to the limits.
    /// </summary>
    [AddComponentMenu("Rage Room/Hand Rig")]
    [DisallowMultipleComponent]
    public class HandRig : MonoBehaviour
    {
        public const float DefaultBlendSeconds = 0.12f;

        [Serializable]
        sealed class SpecBone
        {
            public string name = "";
            public string parent = "";
            public float[] head = new float[3];
            public float[] flexAxis = new float[3];
            public float[] spreadAxis = new float[3];
            public float flexMin, flexMax, spreadMin, spreadMax;
        }

        [Serializable]
        sealed class Spec { public SpecBone[] bones = new SpecBone[0]; }

        [Tooltip("Data/Hands/hand_spec.json: the bones, their axes and limits.")]
        public TextAsset specJson;

        [Tooltip("The bones, in the order of the spec file (set by the hands builder).")]
        public Transform[] bones = new Transform[0];

        Quaternion[] _restLocal;
        Vector3[] _flexAxis;      // in the parent bone's rest frame
        Vector3[] _spreadAxis;
        Vector3[] _flexInHand, _spreadInHand; // the same axes in the hand's frame, as the spec has them
        float[] _flexMin, _flexMax, _spreadMin, _spreadMax;
        int[] _curlSlot;          // index into FingerAngles.curl, or -1
        int[] _spreadSlot;        // index into FingerAngles.spread, or -1
        bool _ready;

        readonly FingerAngles _now = new FingerAngles();
        readonly FingerAngles _from = new FingerAngles();
        float[] _toCurl = new float[FingerAngles.CurlCount];
        float[] _toSpread = new float[FingerAngles.Fingers];
        float _elapsed;
        float _seconds;
        bool _blending;
        GripPose _pose;

        /// <summary>The grip being held (the target of the blend), or null for the relaxed hand.</summary>
        public GripPose Pose => _pose;

        /// <summary>The finger curls right now, in degrees (thumb, index, middle, ring, pinky; three joints each).</summary>
        public float[] Curl => _now.curl;

        /// <summary>The finger spreads right now, in degrees.</summary>
        public float[] Spread => _now.spread;

        /// <summary>True while a blend is under way.</summary>
        public bool IsBlending => _blending;

        /// <summary>The hand's frame: bone positions and axes are in this transform's local space.</summary>
        public Transform Root => transform;

        /// <summary>How far (metres) the model's bones are from the positions the spec says; large means the wrong model.</summary>
        public float RestError { get; private set; }

        void Awake() => Prepare();

        /// <summary>Reads the spec and the bones' rest orientations. Safe to call twice.</summary>
        public bool Prepare()
        {
            if (_ready) return true;
            if (specJson == null || bones == null || bones.Length == 0) return false;
            Spec spec;
            try { spec = JsonUtility.FromJson<Spec>(specJson.text); }
            catch (ArgumentException) { return false; }
            if (spec == null || spec.bones == null || spec.bones.Length != bones.Length) return false;
            int n = bones.Length;
            _restLocal = new Quaternion[n];
            _flexAxis = new Vector3[n];
            _spreadAxis = new Vector3[n];
            _flexInHand = new Vector3[n];
            _spreadInHand = new Vector3[n];
            _flexMin = new float[n];
            _flexMax = new float[n];
            _spreadMin = new float[n];
            _spreadMax = new float[n];
            _curlSlot = new int[n];
            _spreadSlot = new int[n];
            var restHand = new Quaternion[n];     // each bone's rest orientation in the hand's frame
            for (int i = 0; i < n; i++)
            {
                if (bones[i] == null) return false;
                restHand[i] = RestRelativeToRoot(bones[i]);
            }
            float worst = 0f;
            for (int i = 0; i < n; i++)
            {
                SpecBone b = spec.bones[i];
                if (bones[i].name != b.name) return false;
                Quaternion parentRest = ParentRest(spec, restHand, i);
                _restLocal[i] = bones[i].localRotation;
                _flexInHand[i] = ToVector(b.flexAxis);
                _spreadInHand[i] = ToVector(b.spreadAxis);
                _flexAxis[i] = Quaternion.Inverse(parentRest) * ToVector(b.flexAxis);
                _spreadAxis[i] = Quaternion.Inverse(parentRest) * ToVector(b.spreadAxis);
                _flexMin[i] = b.flexMin;
                _flexMax[i] = b.flexMax;
                _spreadMin[i] = b.spreadMin;
                _spreadMax[i] = b.spreadMax;
                Slots(b.name, out _curlSlot[i], out _spreadSlot[i]);
                float d = (transform.InverseTransformPoint(bones[i].position) - ToVector(b.head)).magnitude;
                if (d > worst) worst = d;
            }
            RestError = worst;
            if (worst > 0.01f)
                Debug.LogWarning($"The hand model's bones are up to {worst * 1000f:0} mm from where hand_spec.json puts them, so the fingers may bend the wrong way. Re-import Assets/Models/Hands/hand_r.fbx, or ask for help.");
            _now.SetRelaxed();
            _from.SetRelaxed();
            _ready = true;
            Apply();
            return true;
        }

        static Quaternion ParentRest(Spec spec, Quaternion[] restHand, int i)
        {
            string parent = spec.bones[i].parent;
            if (string.IsNullOrEmpty(parent)) return Quaternion.identity;
            for (int j = 0; j < i; j++)
                if (spec.bones[j].name == parent) return restHand[j];
            return Quaternion.identity;
        }

        Quaternion RestRelativeToRoot(Transform bone)
        {
            Quaternion q = Quaternion.identity;
            for (Transform t = bone; t != null && t != transform; t = t.parent) q = t.localRotation * q;
            return q;
        }

        static Vector3 ToVector(float[] v) => new Vector3(v[0], v[1], v[2]);

        static void Slots(string boneName, out int curl, out int spread)
        {
            curl = -1;
            spread = -1;
            int us = boneName.LastIndexOf('_');
            if (us < 0 || us == boneName.Length - 1) return;
            int joint = boneName[us + 1] - '1';
            if (joint < 0 || joint > 2) return;
            string finger = boneName.Substring(0, us);
            int f = finger == "thumb" ? 0 : finger == "index" ? 1 : finger == "middle" ? 2 : finger == "ring" ? 3 : finger == "pinky" ? 4 : -1;
            if (f < 0) return;
            curl = f * FingerAngles.JointsPerFinger + joint;
            if (joint == 0) spread = f;
        }

        /// <summary>
        /// Close the fingers onto a grip over 'seconds' (unscaled), from wherever they are now. The pose is clamped to the
        /// hand's limits. A null pose relaxes the hand.
        /// </summary>
        public void SetPose(GripPose pose, float seconds = DefaultBlendSeconds)
        {
            Prepare();
            _pose = pose;
            _from.CopyFrom(_now);
            if (pose != null && pose.IsWellFormed)
            {
                Array.Copy(pose.curl, _toCurl, FingerAngles.CurlCount);
                Array.Copy(pose.spread, _toSpread, FingerAngles.Fingers);
            }
            else
            {
                Array.Copy(GripPose.Relaxed.curl, _toCurl, FingerAngles.CurlCount);
                Array.Copy(GripPose.Relaxed.spread, _toSpread, FingerAngles.Fingers);
                _pose = null;
            }
            ClampTargets();
            _elapsed = 0f;
            _seconds = Mathf.Max(0f, seconds);
            _blending = true;
            if (_seconds <= 0f) Advance(0f);
        }

        /// <summary>Open the fingers back to the relaxed hand (a throw lets go).</summary>
        public void Release(float seconds = DefaultBlendSeconds) => SetPose(null, seconds);

        void Update()
        {
            if (_blending) Advance(Time.unscaledDeltaTime);
        }

        void Advance(float dt)
        {
            _elapsed += dt;
            float t = _seconds <= 0f ? 1f : _elapsed / _seconds;
            FingerAngles.Blend(_from, _toCurl, _toSpread, t, _now);
            if (t >= 1f) _blending = false;
            Apply();
        }

        void ClampTargets()
        {
            if (!_ready) return;
            for (int i = 0; i < bones.Length; i++)
            {
                if (_curlSlot[i] >= 0) _toCurl[_curlSlot[i]] = Mathf.Clamp(_toCurl[_curlSlot[i]], _flexMin[i], _flexMax[i]);
                if (_spreadSlot[i] >= 0) _toSpread[_spreadSlot[i]] = Mathf.Clamp(_toSpread[_spreadSlot[i]], _spreadMin[i], _spreadMax[i]);
            }
        }

        void Apply()
        {
            if (!_ready) return;
            for (int i = 0; i < bones.Length; i++)
            {
                if (_curlSlot[i] < 0) continue;
                float flex = Mathf.Clamp(_now.curl[_curlSlot[i]], _flexMin[i], _flexMax[i]);
                float spread = _spreadSlot[i] >= 0 ? Mathf.Clamp(_now.spread[_spreadSlot[i]], _spreadMin[i], _spreadMax[i]) : 0f;
                // as the spec's kinematics: the base joint spreads, then everything flexes about its (unturned) axis
                Quaternion q = Quaternion.AngleAxis(flex, _flexAxis[i]);
                if (_spreadSlot[i] >= 0 && Mathf.Abs(spread) > 1e-6f) q = q * Quaternion.AngleAxis(spread, _spreadAxis[i]);
                bones[i].localRotation = q * _restLocal[i];
            }
        }

        /// <summary>
        /// How each finger bone is turned right now, in the hand's own frame, for another model of the same hand: 'which'
        /// lists bones of the spec by number (see <see cref="IndexOf"/>), 'into' gets their turns.
        /// </summary>
        public void ReadTurns(int[] which, Quaternion[] into)
        {
            for (int k = 0; k < which.Length; k++)
            {
                int i = which[k];
                into[k] = Quaternion.identity;
                if (!_ready || i < 0 || _curlSlot[i] < 0) continue;
                into[k] = Quaternion.AngleAxis(Mathf.Clamp(_now.curl[_curlSlot[i]], _flexMin[i], _flexMax[i]), _flexInHand[i]);
                if (_spreadSlot[i] >= 0) into[k] *= Quaternion.AngleAxis(Mathf.Clamp(_now.spread[_spreadSlot[i]], _spreadMin[i], _spreadMax[i]), _spreadInHand[i]);
            }
        }

        /// <summary>A bone's number in the spec, or -1.</summary>
        public int IndexOf(string boneName)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == boneName) return i;
            return -1;
        }

        /// <summary>The curl of one bone (by its name in the spec, "index_2"), in degrees; 0 for a bone that does not bend.</summary>
        public float CurlOf(string boneName)
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && bones[i].name == boneName && _curlSlot != null && _curlSlot[i] >= 0) return _now.curl[_curlSlot[i]];
            return 0f;
        }

        /// <summary>Limits of the bone that bends as curl slot 'slot' (0..14): (min, max) in degrees. False when no bone has that slot.</summary>
        public bool TryLimits(int slot, out float min, out float max)
        {
            min = max = 0f;
            if (_curlSlot == null) return false;
            for (int i = 0; i < _curlSlot.Length; i++)
                if (_curlSlot[i] == slot) { min = _flexMin[i]; max = _flexMax[i]; return true; }
            return false;
        }
    }
}
