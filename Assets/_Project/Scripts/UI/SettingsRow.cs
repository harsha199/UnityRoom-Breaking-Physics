using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// One row of the settings screen. A toggle is one wide button that shows On / Off; a slider is a "-" button, a bar
    /// with its value, and a "+" button (tap to step: no dragging needed); a choice is the same with the options in turn.
    /// Every change is written to the setting at once.
    /// </summary>
    [AddComponentMenu("Rage Room/Settings Row (UI)")]
    public sealed class SettingsRow : MonoBehaviour
    {
        public SettingsTab tab;
        [Tooltip("Which setting this row is (see SettingsBindings); the screen binds it when the game starts.")]
        public string rowId = "";
        public Text label, valueLabel;
        [Tooltip("A slider's fill: its length is the value's share of the range.")]
        public Image fill;
        [Tooltip("The step-down button of a slider or choice. Null for a toggle or an action.")]
        public UiButton minus;
        [Tooltip("The step-up button; for a toggle or action, the one wide button.")]
        public UiButton plus;

        public RowSpec spec;

        /// <summary>Raised after the row changed its setting (the screen refreshes the rows that depend on it).</summary>
        public event Action Changed;

        public string id => spec != null ? spec.id : rowId;
        public RowKind kind => spec != null ? spec.kind : RowKind.Toggle;
        public bool Interactable => spec == null || spec.enabled == null || spec.enabled();
        public string ValueText => valueLabel != null ? valueLabel.text : "";

        public void Bind(RowSpec rowSpec)
        {
            spec = rowSpec;
            if (minus != null) minus.Clicked += () => Step(-1);
            if (plus != null) plus.Clicked += () => Step(1);
            Refresh();
        }

        /// <summary>Move the setting one step: a slider by its step (stopping at the ends), a choice to the next option (wrapping), a toggle flips, an action runs.</summary>
        public void Step(int direction)
        {
            if (spec == null || !Interactable) return;
            switch (spec.kind)
            {
                case RowKind.Action:
                    spec.action?.Invoke();
                    break;
                case RowKind.Toggle:
                    spec.set(spec.get() > 0.5f ? 0f : 1f);
                    break;
                case RowKind.Choice:
                {
                    int count = Mathf.RoundToInt(spec.max) + 1;
                    int next = ((Mathf.RoundToInt(spec.get()) + (direction < 0 ? -1 : 1)) % count + count) % count;
                    spec.set(next);
                    break;
                }
                default:
                {
                    float value = Mathf.Round((spec.get() + (direction < 0 ? -spec.step : spec.step)) / spec.step) * spec.step;
                    spec.set(Mathf.Clamp(value, spec.min, spec.max));
                    break;
                }
            }
            Refresh();
            Changed?.Invoke();
        }

        /// <summary>Show the setting as it is now.</summary>
        public void Refresh()
        {
            if (spec == null || spec.kind == RowKind.Action) return;
            float value = spec.get();
            if (valueLabel != null) valueLabel.text = spec.format(value);
            if (fill != null)
            {
                var rect = fill.GetComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = new Vector2(spec.max > spec.min ? Mathf.Clamp01((value - spec.min) / (spec.max - spec.min)) : 0f, 1f);
            }
            bool enabled = Interactable;
            if (minus != null) minus.SetInteractable(enabled);
            if (plus != null) plus.SetInteractable(enabled);
        }

        /// <summary>Every text the value can show (for checking they fit).</summary>
        public IEnumerable<string> AllValueTexts()
        {
            if (spec == null) yield break;
            if (spec.allValues != null) { foreach (string v in spec.allValues) yield return v; yield break; }
            if (spec.options != null) { foreach (string v in spec.options) yield return v; yield break; }
            yield return spec.format(spec.min);
            yield return spec.format(spec.max);
        }
    }
}
