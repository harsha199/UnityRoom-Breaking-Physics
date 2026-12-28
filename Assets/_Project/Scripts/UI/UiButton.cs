using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RageRoom
{
    public enum UiButtonState { Normal, Focus, Pressed, Disabled }

    /// <summary>
    /// A menu button: reports clicks while enabled, shows four states (hover and keyboard focus look the same), squashes
    /// to 0.96 when pressed and comes back to exactly 1, and plays a click. Everything runs on real time. It works for
    /// the mouse, a finger, and a <see cref="UiFocus"/> that calls it for the keyboard or controller.
    /// </summary>
    [AddComponentMenu("Rage Room/UI Button")]
    public sealed class UiButton : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        public const float PressedScale = 0.96f;

        public UiTheme theme;
        public Graphic background;
        public Text label;

        /// <summary>Raised when the button is pressed and released (or activated from the keyboard), while enabled.</summary>
        public event Action Clicked;

        /// <summary>Raised when the pointer comes over it or keyboard or controller focus lands on it.</summary>
        public event Action Highlighted;

        bool _interactable = true, _hover, _focused, _down;
        int _handle = -1;
        float _scaleFrom = 1f, _scaleTo = 1f;
        Action<float> _onScale;

        public bool Interactable => _interactable;

        public UiButtonState State => !_interactable ? UiButtonState.Disabled
            : _down ? UiButtonState.Pressed
            : (_hover || _focused) ? UiButtonState.Focus
            : UiButtonState.Normal;

        UiTheme Theme => theme != null ? theme : (theme = UiTheme.Default());

        void Awake()
        {
            _onScale = v => SetScale(Mathf.LerpUnclamped(_scaleFrom, _scaleTo, v));
            Refresh();
        }

        void Start()
        {
            Refresh(); // the background and label may have been assigned after Awake
        }

        void OnEnable()
        {
            _hover = false; _down = false;
            SetScale(1f);
            Refresh();
        }

        void OnDisable()
        {
            StopScale();
        }

        public void SetInteractable(bool value)
        {
            _interactable = value;
            if (!value) { _down = false; StopScale(); SetScale(1f); }
            Refresh();
        }

        /// <summary>Called by <see cref="UiFocus"/> when keyboard or controller focus arrives or leaves.</summary>
        public void SetFocused(bool value)
        {
            _focused = value;
            Refresh();
            if (value) Highlighted?.Invoke();
        }

        public void OnPointerEnter(PointerEventData eventData) { _hover = true; Refresh(); Highlighted?.Invoke(); }
        public void OnPointerExit(PointerEventData eventData) { _hover = false; Refresh(); }
        public void OnSelect(BaseEventData eventData) => SetFocused(true);
        public void OnDeselect(BaseEventData eventData) => SetFocused(false);

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!_interactable) return;
            _down = true;
            Refresh();
            ScaleTo(PressedScale, Theme.pressSeconds);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_down) return;
            _down = false;
            Refresh();
            ScaleTo(1f, Theme.pressSeconds);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!_interactable) return;
            if (_down) { _down = false; Refresh(); }
            ScaleTo(1f, Theme.pressSeconds); // a keyboard press has no down/up, so settle here as well
            UiSounds.Click();
            Clicked?.Invoke();
        }

        void ScaleTo(float target, float seconds)
        {
            StopScale();
            UiTweenRunner runner = UiTweenRunner.Instance;
            _scaleFrom = transform.localScale.x;
            _scaleTo = target;
            if (runner == null) { SetScale(target); return; }
            _handle = runner.Play(seconds, UiEase.OutCubic, _onScale);
        }

        void StopScale()
        {
            if (_handle < 0) return;
            UiTweenRunner runner = UiTweenRunner.Existing;
            if (runner != null) runner.Cancel(_handle);
            _handle = -1;
        }

        void SetScale(float s) => transform.localScale = new Vector3(s, s, 1f);

        void Refresh()
        {
            UiTheme t = Theme;
            Color color;
            switch (State)
            {
                case UiButtonState.Focus: color = Color.Lerp(t.panel, t.accent2, 0.35f); color.a = Mathf.Max(color.a, 0.95f); break;
                case UiButtonState.Pressed: color = Color.Lerp(t.panel, t.accent, 0.55f); color.a = Mathf.Max(color.a, 0.95f); break;
                case UiButtonState.Disabled: color = new Color(t.panel.r, t.panel.g, t.panel.b, t.panel.a * 0.55f); break;
                default: color = t.panel; break;
            }
            if (background != null) background.color = color;
            if (label != null) label.color = _interactable ? t.text : t.textDim;
        }
    }
}
