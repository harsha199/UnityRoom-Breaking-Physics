using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// One screen of the menus: a canvas group that slides and fades in and out on real time. The end state is
    /// exact (opaque and touchable, or hidden and switched off), whatever was interrupted on the way. A hidden screen is
    /// inactive, so it costs nothing, and only one screen of a <see cref="UiScreenStack"/> is ever visible.
    /// </summary>
    [AddComponentMenu("Rage Room/UI Screen")]
    public sealed class UiScreen : MonoBehaviour
    {
        [Tooltip("Colours and timings. Empty uses the built-in defaults.")]
        public UiTheme theme;

        [Tooltip("How far the screen slides (reference pixels) while it fades; it slides in from here and out towards it.")]
        public Vector2 slide = new Vector2(0f, -36f);

        [Tooltip("Begin shown instead of hidden.")]
        public bool startShown;

        /// <summary>Raised when the show animation has finished.</summary>
        public event Action Shown;

        /// <summary>Raised when the hide animation has finished and the screen is off.</summary>
        public event Action Hidden;

        CanvasGroup _group;
        RectTransform _rect;
        Vector2 _home;
        int _handle = -1;
        float _from;
        bool _shown, _touched, _ready;
        Action<float> _onShowStep, _onHideStep;
        Action _onShowDone, _onHideDone;

        /// <summary>True from Show until Hide (the target state, not the animation).</summary>
        public bool IsShown => _shown;

        UiTheme Theme => theme != null ? theme : (theme = UiTheme.Default());

        void Ready()
        {
            if (_ready) return;
            _ready = true;
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            _rect = GetComponent<RectTransform>();
            _home = _rect != null ? _rect.anchoredPosition : Vector2.zero;
            _onShowStep = v => Apply(Mathf.Lerp(_from, 1f, v));
            _onHideStep = v => Apply(Mathf.Lerp(_from, 0f, v));
            _onShowDone = FinishShow;
            _onHideDone = FinishHide;
        }

        void Awake()
        {
            Ready();
            if (_touched) return; // Show or Hide woke us and has the say
            if (startShown) { _shown = true; Apply(1f); Touchable(true); }
            else { Apply(0f); Touchable(false); gameObject.SetActive(false); }
        }

        void OnDestroy()
        {
            Stop();
        }

        void Touchable(bool on)
        {
            _group.interactable = on;
            _group.blocksRaycasts = on;
        }

        void Apply(float alpha)
        {
            _group.alpha = alpha;
            if (_rect != null) _rect.anchoredPosition = _home + slide * (1f - alpha);
        }

        void Stop()
        {
            if (_handle < 0) return;
            UiTweenRunner runner = UiTweenRunner.Existing;
            if (runner != null) runner.Cancel(_handle);
            _handle = -1;
        }

        /// <summary>Switch on and slide/fade in. Starts from wherever an interrupted animation had got to.</summary>
        public void Show()
        {
            Ready();
            _touched = true;
            _shown = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Stop();
            Touchable(true);
            _from = _group.alpha;
            UiTweenRunner runner = UiTweenRunner.Instance;
            if (runner == null) { FinishShow(); return; }
            _handle = runner.Play(Theme.showSeconds, UiEase.OutCubic, _onShowStep, _onShowDone);
        }

        /// <summary>Slide/fade out, then switch off. Does nothing to a screen that is already hidden.</summary>
        public void Hide()
        {
            Ready();
            _touched = true;
            _shown = false;
            Touchable(false);
            if (!gameObject.activeSelf) return;
            Stop();
            _from = _group.alpha;
            UiTweenRunner runner = UiTweenRunner.Instance;
            if (runner == null) { FinishHide(); return; }
            _handle = runner.Play(Theme.hideSeconds, UiEase.OutCubic, _onHideStep, _onHideDone);
        }

        void FinishShow()
        {
            _handle = -1;
            Apply(1f);
            Touchable(true);
            Shown?.Invoke();
        }

        void FinishHide()
        {
            _handle = -1;
            Apply(0f);
            Touchable(false);
            gameObject.SetActive(false);
            Hidden?.Invoke();
        }
    }
}
