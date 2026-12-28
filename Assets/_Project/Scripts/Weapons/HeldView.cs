using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Shows the thing you are about to throw or spray in your hand (spec §6.7: "one sits in your hand"): the stone, the
    /// baseball or football (as the menu says), the bowling ball, the extinguisher. It is only the picture: the real body
    /// is made when you throw. Swung weapons are drawn by their own hands, so nothing is shown for them.
    /// </summary>
    [AddComponentMenu("Rage Room/Held View")]
    [DisallowMultipleComponent]
    public class HeldView : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            public WeaponDef def;
            [Tooltip("One model per variant, in the order of the weapon's variants: the picture of each, with no collision.")]
            public GameObject[] models = new GameObject[0];
            [Tooltip("Per model: where the right hand takes hold of it (a child of the model) and the pose of its fingers.")]
            public Transform[] gripMain = new Transform[0];
            public GripPose[] poseMain = new GripPose[0];
            [Tooltip("Per model: the same for the left hand, or empty when the model is held in one hand.")]
            public Transform[] gripOff = new Transform[0];
            public GripPose[] poseOff = new GripPose[0];
        }

        /// <summary>After a throw the hand stays open this long (s) before the next one is taken.</summary>
        public const float RegrabSeconds = 0.45f;

        public Arsenal arsenal;
        public ThrowController thrower;
        public Entry[] entries = new Entry[0];

        [Tooltip("Your hands: they hold the model, and open when you throw it.")]
        public HeldHands hands;

        float _gapUntil = -1f;
        bool _regrip;

        /// <summary>The model in your hand right now, or null.</summary>
        public GameObject Shown { get; private set; }

        void Awake() => Hide();

        void OnEnable()
        {
            if (thrower != null) thrower.Thrown += OnThrown;
            if (hands != null) hands.Freed += OnFreed;
        }

        void OnDisable()
        {
            if (thrower != null) thrower.Thrown -= OnThrown;
            if (hands != null) hands.Freed -= OnFreed;
        }

        /// <summary>A throw opens the hand; the next one is taken a moment later.</summary>
        void OnThrown(Rigidbody body, WeaponDef def)
        {
            if (hands != null) hands.Release();
            _gapUntil = Time.unscaledTime + RegrabSeconds;
        }

        void OnFreed() => _regrip = true;

        void Update()
        {
            GameObject want = Pick();
            if (want == Shown && !_regrip) return;
            _regrip = false;
            bool changed = want != Shown;
            if (changed)
            {
                if (Shown != null) Shown.SetActive(false);
                Shown = want;
                if (Shown != null) Shown.SetActive(true);
            }
            if (hands == null || hands.HoldsBody) return;
            if (Shown != null) TakeHold(Shown);
            else if (changed && arsenal != null && arsenal.Current != null && ThrowController.Throws(arsenal.Current)) hands.Release(); // nothing left to hold
        }

        void TakeHold(GameObject model)
        {
            foreach (Entry e in entries)
            {
                int v = Array.IndexOf(e.models, model);
                if (v < 0) continue;
                Transform main = v < e.gripMain.Length ? e.gripMain[v] : null;
                GripPose mainPose = v < e.poseMain.Length ? e.poseMain[v] : null;
                if (main == null || mainPose == null) { hands.Hide(); return; }
                Transform off = v < e.gripOff.Length ? e.gripOff[v] : null;
                GripPose offPose = v < e.poseOff.Length ? e.poseOff[v] : null;
                hands.Hold(mainPose, main, offPose, off);
                return;
            }
        }

        void Hide()
        {
            foreach (Entry e in entries)
                foreach (GameObject m in e.models)
                    if (m != null) m.SetActive(false);
            Shown = null;
        }

        GameObject Pick()
        {
            WeaponDef def = arsenal != null ? arsenal.Current : null;
            if (def == null || !ThrowController.Throws(def)) return null;
            if (hands != null && hands.HoldsBody) return null;                    // your hands are on something you picked up
            if (Time.unscaledTime < _gapUntil) return null;                       // the hand is open after a throw
            if (thrower != null && thrower.PouchFor(def).Count <= 0) return null; // all thrown: the hand is empty until one comes back
            foreach (Entry e in entries)
            {
                if (e.def != def || e.models.Length == 0) continue;
                int variant = def.id == "balls" && arsenal.BallIsFootball ? e.models.Length - 1 : 0;
                return e.models[Mathf.Min(variant, e.models.Length - 1)];
            }
            return null;
        }
    }
}
