using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// The Credits page of the weapon menu: every model, texture and sound pack made by someone else, with who made it
    /// and the licence, a dozen to a page, and the Meta sound-pack line on the last. Paged rather than scrolled, so it
    /// works the same with a mouse and a thumb.
    /// </summary>
    [AddComponentMenu("Rage Room/Credits Panel (UI)")]
    public class CreditsPanel : MonoBehaviour
    {
        public const int PerPage = 12;

        public Credits credits;
        public GameObject root;

        [Tooltip("Hidden while the credits page is open (the weapon grid and the menu's own buttons), shown again when it closes.")]
        public GameObject[] hideWhileOpen = new GameObject[0];
        public Text body;
        public Text pageLabel;
        public UiClick previousButton, nextButton, closeButton;

        [Tooltip("On the page itself, so keys move between its buttons only while it shows; Back/Esc closes it.")]
        public UiFocus focus;

        /// <summary>The page opened / closed (the menu hides and shows its picker).</summary>
        public event System.Action Opened, Closed;

        public int Page { get; private set; }

        public int PageCount => credits == null ? 1 : Mathf.Max(1, (credits.entries.Length + PerPage - 1) / PerPage);

        /// <summary>Wire the buttons (called by the menu when the scene starts).</summary>
        public void Bind(UiClick open)
        {
            if (open != null) open.Clicked += Show;
            if (previousButton != null) previousButton.Clicked += () => GoTo(Page - 1);
            if (nextButton != null) nextButton.Clicked += () => GoTo(Page + 1);
            if (closeButton != null) closeButton.Clicked += Hide;
            if (root != null) root.SetActive(false);
        }

        public void Show()
        {
            SetHidden(true);
            if (root != null) root.SetActive(true);
            GoTo(0);
            if (focus != null)
            {
                focus.Clear();
                int previous = Register(previousButton), next = Register(nextButton), close = Register(closeButton);
                focus.Focus(PageCount > 1 ? next : close);
                if (PageCount <= 1) { focus.SetEnabled(previous, false); focus.SetEnabled(next, false); }
            }
            Opened?.Invoke();
        }

        int Register(UiClick button) => focus.Register(UiRects.InCanvas((RectTransform)button.transform), button.gameObject);

        public void Hide()
        {
            bool wasOpen = root != null && root.activeSelf;
            if (root != null) root.SetActive(false);
            SetHidden(false);
            if (wasOpen) Closed?.Invoke();
        }

        void SetHidden(bool hidden)
        {
            if (hideWhileOpen == null) return;
            foreach (GameObject go in hideWhileOpen)
                if (go != null) go.SetActive(!hidden);
        }

        public void GoTo(int page)
        {
            Page = Mathf.Clamp(page, 0, PageCount - 1);
            if (body != null) body.text = PageText(credits, Page);
            if (pageLabel != null) pageLabel.text = $"{Page + 1} / {PageCount}";
        }

        /// <summary>One page of the list: the entries, then on the last page the Meta line.</summary>
        public static string PageText(Credits credits, int page)
        {
            var text = new StringBuilder();
            if (credits != null)
            {
                int first = page * PerPage, last = Mathf.Min(credits.entries.Length, first + PerPage);
                for (int i = first; i < last; i++)
                {
                    Credits.Entry e = credits.entries[i];
                    text.Append(e.what).Append(" - ").Append(e.author).Append(" - ").Append(e.licence).Append('\n');
                    text.Append("   ").Append(e.source).Append("\n\n");
                }
                if (last >= credits.entries.Length) text.Append(Credits.MetaCreditLine);
            }
            return text.ToString();
        }

        /// <summary>The whole list as one text (every page, in order).</summary>
        public static string Compose(Credits credits)
        {
            int pages = credits == null ? 1 : Mathf.Max(1, (credits.entries.Length + PerPage - 1) / PerPage);
            var all = new StringBuilder();
            for (int p = 0; p < pages; p++) all.Append(PageText(credits, p));
            return all.ToString();
        }
    }
}
