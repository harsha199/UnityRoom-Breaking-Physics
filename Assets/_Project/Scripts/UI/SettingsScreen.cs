using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The settings screen: five tabs (Graphics, Sound, Controls, Game, Feel) down the left and the active tab's rows
    /// on the right. Keys, pad and touch all work: tabs and row buttons are focus targets, Back / Esc leaves.
    /// </summary>
    [AddComponentMenu("Rage Room/Settings Screen (UI)")]
    public sealed class SettingsScreen : MonoBehaviour
    {
        public GameObject root;
        [Tooltip("On the root, so keys move focus only while the screen shows.")]
        public UiFocus focus;
        public UiButton[] tabButtons = new UiButton[0];
        public GameObject[] tabPages = new GameObject[0];
        public UiButton backButton;
        public List<SettingsRow> rows = new List<SettingsRow>();

        public SettingsTab ActiveTab { get; private set; }
        public SettingsRow FocusedRow { get; private set; }
        public SettingsTab? FocusedTabOrNull { get; private set; }

        /// <summary>The tab whose button has focus (the active tab if none does).</summary>
        public SettingsTab FocusedTab => FocusedTabOrNull ?? ActiveTab;

        /// <summary>Back / Esc was pressed here: the pause menu takes over.</summary>
        public event Action BackRequested;

        bool _wired;

        void Wire()
        {
            if (_wired) return;
            _wired = true;
            for (int i = 0; i < tabButtons.Length; i++)
            {
                SettingsTab tab = (SettingsTab)i;
                if (tabButtons[i] != null) tabButtons[i].Clicked += () => Show(tab);
            }
            AddMissingRows();
            var specs = new Dictionary<SettingsTab, RowSpec[]>();
            foreach (SettingsRow row in rows)
            {
                if (!specs.TryGetValue(row.tab, out RowSpec[] forTab)) specs[row.tab] = forTab = SettingsBindings.For(row.tab);
                foreach (RowSpec spec in forTab)
                    if (spec.id == row.rowId) row.Bind(spec);
                row.Changed += RefreshRows;
            }
            if (backButton != null) backButton.Clicked += () => BackRequested?.Invoke();
            if (focus != null) focus.Back += () => BackRequested?.Invoke();
        }

        void Awake() => Wire();

        void OnEnable() => OutputWatcher.Changed += RefreshRows; // headphones in or out: a row can depend on them
        void OnDisable() => OutputWatcher.Changed -= RefreshRows;

        /// <summary>
        /// A room built before a setting existed has no row for it: it gets a copy of a row of the same kind, below the last
        /// one of its page, where Create Test Room would put it.
        /// </summary>
        void AddMissingRows()
        {
            for (int t = 0; t < tabPages.Length; t++)
            {
                if (tabPages[t] == null) continue;
                var tab = (SettingsTab)t;
                foreach (RowSpec spec in SettingsBindings.For(tab))
                {
                    if (rows.Exists(r => r.tab == tab && r.rowId == spec.id)) continue;
                    SettingsRow model = rows.Find(r => System.Array.Exists(SettingsBindings.For(r.tab), s => s.id == r.rowId && s.kind == spec.kind));
                    List<SettingsRow> page = rows.FindAll(r => r.tab == tab);
                    if (model == null || page.Count < 2) continue;
                    Vector2 last = Place(page[page.Count - 1]), step = last - Place(page[page.Count - 2]);
                    SettingsRow row = Instantiate(model, tabPages[t].transform);
                    row.name = "Row " + spec.id;
                    row.tab = tab;
                    row.rowId = spec.id;
                    row.label.text = spec.label;
                    ((RectTransform)row.transform).anchoredPosition = last + step;
                    rows.Add(row);
                }
            }
        }

        static Vector2 Place(SettingsRow row) => ((RectTransform)row.transform).anchoredPosition;

        /// <summary>Show this tab's rows and put focus on its tab button.</summary>
        public void Show(SettingsTab tab)
        {
            Wire();
            ActiveTab = tab;
            for (int i = 0; i < tabPages.Length; i++)
                if (tabPages[i] != null) tabPages[i].SetActive(i == (int)tab);
            foreach (SettingsRow row in rows) row.Refresh();
            Register((int)tab);
        }

        void RefreshRows()
        {
            foreach (SettingsRow row in rows) row.Refresh();
            ApplyEnabled();
        }

        readonly List<(int id, SettingsRow row)> _rowIds = new List<(int, SettingsRow)>();

        void Register(int focusTab)
        {
            if (focus == null) return;
            focus.Clear();
            _rowIds.Clear();
            FocusedRow = null;
            FocusedTabOrNull = null;
            int toFocus = -1;
            for (int i = 0; i < tabButtons.Length; i++)
            {
                UiButton button = tabButtons[i];
                SettingsTab tab = (SettingsTab)i;
                int id = focus.Register(UiRects.InCanvas((RectTransform)button.transform), button.gameObject, on =>
                {
                    button.SetFocused(on);
                    if (on) { FocusedTabOrNull = tab; FocusedRow = null; }
                });
                if (i == focusTab) toFocus = id;
            }
            foreach (SettingsRow row in rows)
            {
                if (row.tab != ActiveTab) continue;
                if (row.minus != null) AddRowControl(row, row.minus);
                if (row.plus != null) AddRowControl(row, row.plus);
            }
            if (backButton != null)
                focus.Register(UiRects.InCanvas((RectTransform)backButton.transform), backButton.gameObject, on =>
                {
                    backButton.SetFocused(on);
                    if (on) { FocusedTabOrNull = null; FocusedRow = null; }
                });
            ApplyEnabled();
            if (toFocus >= 0) focus.Focus(toFocus);
        }

        void AddRowControl(SettingsRow row, UiButton button)
        {
            int id = focus.Register(UiRects.InCanvas((RectTransform)button.transform), button.gameObject, on =>
            {
                button.SetFocused(on);
                if (on) { FocusedRow = row; FocusedTabOrNull = null; }
            });
            _rowIds.Add((id, row));
        }

        void ApplyEnabled()
        {
            if (focus == null) return;
            // a row's two buttons share its id list entry order: enable by the row's own state
            foreach ((int id, SettingsRow row) in _rowIds) focus.SetEnabled(id, row.Interactable);
        }
    }
}
