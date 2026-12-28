using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RageRoom
{
    public enum TutorialStep { Look, SwingBat, ThrowStone, TakeKatana, CutMelon, Done }

    /// <summary>
    /// The thirty-second tutorial: five steps, each finished by doing it (look around, break a plate with a swing, break a bottle with a
    /// thrown item, take the katana, cut the watermelon). It puts its own plate, bottle and watermelon on a stand by the start point,
    /// can be skipped, runs once (<see cref="GameSettings.TutorialDone"/>) and can be replayed from Settings.
    /// </summary>
    [AddComponentMenu("Rage Room/Tutorial Runner")]
    public sealed class TutorialRunner : MonoBehaviour
    {
        public const string KatanaId = "antique_katana_01";
        public const float LookDegrees = 30f;
        const float ThrownSpeed = 2f; // m/s: below this a hit is a fall or a nudge, not a throw

        public Arsenal arsenal;
        public Transform player, lookCamera;
        [Tooltip("Inactive copies of the room's plate, bottle and watermelon, and a low table to put them on.")]
        public GameObject standTemplate, plateTemplate, bottleTemplate, melonTemplate;
        public GameObject hintRoot;
        public Text hintText, stepText;
        public UiButton skipButton;

        public TutorialStep Step { get; private set; } = TutorialStep.Done;
        public bool IsActive { get; private set; }
        public string Hint => Step == TutorialStep.Done ? "" : HintFor(Step, Application.isMobilePlatform);

        static event Action s_replay;
        readonly List<GameObject> _spawned = new List<GameObject>();
        readonly List<Breakable> _watched = new List<Breakable>();
        Quaternion _lookStart;
        Vector3 _standTop, _across;
        Breakable _plate, _bottle, _melon;
        bool _subscribed, _melonBroken;

        /// <summary>What the player is told at each step. Short and plain; the phone's wording has no keys in it.</summary>
        public static string HintFor(TutorialStep step, bool touch)
        {
            switch (step)
            {
                case TutorialStep.Look: return touch ? "Look around: drag with one finger." : "Look around: move the mouse.";
                case TutorialStep.SwingBat: return touch ? "Hold to wind up, let go to swing. Break the plate." : "Hold the left mouse button, let go to swing. Break the plate.";
                case TutorialStep.ThrowStone: return touch ? "Open the weapons, take the stones and throw one at the bottle." : "Press Tab, take the stones and throw one at the bottle.";
                case TutorialStep.TakeKatana: return touch ? "Open the weapons and take the katana." : "Press Tab and take the katana.";
                case TutorialStep.CutMelon: return "Swing the katana through the watermelon.";
                default: return "";
            }
        }

        /// <summary>Settings > Replay tutorial: every runner in the room starts again from the first step.</summary>
        internal static void RequestReplay() => s_replay?.Invoke();

        void OnEnable() => s_replay += Begin;

        void OnDisable()
        {
            s_replay -= Begin;
            Unwatch();
        }

        void Awake()
        {
            ShowPanel(false);
            if (skipButton != null) skipButton.Clicked += Skip;
        }

        void Start()
        {
            if (!GameSettings.TutorialDone) Begin();
        }

        public void Begin()
        {
            if (!isActiveAndEnabled) return;
            Clear();
            if (plateTemplate == null || bottleTemplate == null || melonTemplate == null || player == null) return;
            GameSettings.TutorialDone = false;
            IsActive = true;
            Step = TutorialStep.Look;
            _lookStart = lookCamera != null ? lookCamera.rotation : Quaternion.identity;
            Subscribe();
            Vector3 forward = player.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            _across = Vector3.Cross(Vector3.up, forward);
            Vector3 centre = player.position + forward * 2.2f;
            GameObject stand = Spawn(standTemplate, "Tutorial Stand", centre + Vector3.up * 0.4f);
            _standTop = centre + Vector3.up * 0.84f;
            if (stand != null) stand.transform.rotation = Quaternion.LookRotation(forward);
            _plate = Prop(plateTemplate, "Tutorial Plate", -0.45f);
            _bottle = Prop(bottleTemplate, "Tutorial Bottle", 0f);
            _melon = Prop(melonTemplate, "Tutorial Melon", 0.45f);
            ShowHint();
        }

        /// <summary>Leave the tutorial now. It counts as done, and its things are taken away.</summary>
        public void Skip()
        {
            if (!IsActive) return;
            Clear();
            Finish();
        }

        void Update()
        {
            if (!IsActive) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tKey.wasPressedThisFrame) { Skip(); return; }
            if (_melonBroken)
            {
                _melonBroken = false;
                if (Step <= TutorialStep.CutMelon) _melon = Prop(melonTemplate, "Tutorial Melon", 0.45f); // smashed, not cut: a new one goes up
            }
            if (Step == TutorialStep.Look && lookCamera != null && Quaternion.Angle(_lookStart, lookCamera.rotation) >= LookDegrees) Advance(TutorialStep.Look);
        }

        // ---- the steps ---------------------------------------------------------------------------------

        void OnBroken(Breakable b, ImpactInfo info)
        {
            if (!IsActive) return;
            bool swung = info.source == ImpactSource.Tool;
            bool thrown = info.source == ImpactSource.Environment && info.approachSpeed >= ThrownSpeed;
            if (b == _plate)
            {
                if (Step == TutorialStep.SwingBat && swung) Advance(TutorialStep.SwingBat);
                else _plate = Prop(plateTemplate, "Tutorial Plate", -0.45f); // broken some other way: a new one goes up
            }
            else if (b == _bottle)
            {
                if (Step == TutorialStep.ThrowStone && thrown) Advance(TutorialStep.ThrowStone);
                else _bottle = Prop(bottleTemplate, "Tutorial Bottle", 0f);
            }
            else if (b == _melon) _melonBroken = true; // a cut breaks it too, and tells us a moment later: look again next frame

        }

        void OnEquipped(WeaponDef def)
        {
            if (IsActive && Step == TutorialStep.TakeKatana && def != null && def.id == KatanaId) Advance(TutorialStep.TakeKatana);
        }

        void OnCut(Breakable b, CutResult result)
        {
            if (IsActive && Step == TutorialStep.CutMelon && b == _melon && result.cut) Advance(TutorialStep.CutMelon);
        }

        void Advance(TutorialStep from)
        {
            if (!IsActive || Step != from) return;
            Step = from + 1;
            if (Step == TutorialStep.Done) { Finish(); return; }
            ShowHint();
        }

        void Finish()
        {
            Step = TutorialStep.Done;
            IsActive = false;
            Unwatch();
            ShowPanel(false);
            GameSettings.TutorialDone = true;
        }

        // The Skip button sits outside the panel, so it is shown and hidden with it.
        void ShowPanel(bool show)
        {
            if (hintRoot != null) hintRoot.SetActive(show);
            if (skipButton != null) skipButton.gameObject.SetActive(show);
        }

        void ShowHint()
        {
            ShowPanel(true);
            if (hintText != null) hintText.text = Hint;
            if (stepText != null) stepText.text = ((int)Step + 1) + " / 5";
        }

        // ---- its things --------------------------------------------------------------------------------

        Breakable Prop(GameObject template, string name, float across)
        {
            GameObject go = Spawn(template, name, _standTop + _across * across + Vector3.up * 0.03f);
            if (go == null) return null;
            Breakable breakable = go.GetComponent<Breakable>();
            if (breakable != null)
            {
                breakable.Broken += OnBroken;
                _watched.Add(breakable);
            }
            return breakable;
        }

        GameObject Spawn(GameObject template, string name, Vector3 position)
        {
            if (template == null) return null;
            GameObject go = Instantiate(template, position, template.transform.rotation);
            go.name = name;
            go.SetActive(true);
            _spawned.Add(go);
            return go;
        }

        void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            if (arsenal != null) arsenal.Equipped += OnEquipped;
            Breakable.AnyCut += OnCut;
        }

        void Unwatch()
        {
            foreach (Breakable b in _watched)
                if (b != null) b.Broken -= OnBroken;
            _watched.Clear();
            if (!_subscribed) return;
            _subscribed = false;
            if (arsenal != null) arsenal.Equipped -= OnEquipped;
            Breakable.AnyCut -= OnCut;
        }

        void Clear()
        {
            Unwatch();
            foreach (GameObject go in _spawned)
                if (go != null) Destroy(go);
            _spawned.Clear();
            _plate = _bottle = _melon = null;
            _melonBroken = false;
            IsActive = false;
            ShowPanel(false);
        }
    }
}
