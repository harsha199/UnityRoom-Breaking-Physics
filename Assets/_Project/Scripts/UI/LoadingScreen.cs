using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The picture shown while a scene loads: a bar that fills as the load goes, and a short tip. Driven by <see cref="SceneLoader"/>.</summary>
    [AddComponentMenu("Rage Room/Loading Screen")]
    public sealed class LoadingScreen : MonoBehaviour
    {
        public GameObject root;
        [Tooltip("The bar's fill: a rectangle inside the track that stretches from the left edge.")]
        public RectTransform fill;
        public Text tip;

        /// <summary>The tips shown in turn; public so the checks can read every word a player sees.</summary>
        public static readonly string[] Tips =
        {
            "Hold to wind up, let go to swing. A harder swing breaks more.",
            "Hard things shatter, soft things tear. Try the katana on a pillow.",
            "A heavy weapon hits harder but takes longer to swing.",
            "Throw a stone at a window. Then try a bowling ball.",
            "Reset the room from the pause menu to put everything back.",
        };
        static int s_next;

        public bool IsShown { get; private set; }

        /// <summary>How full the bar is, 0 to 1. It only goes up while the screen is shown.</summary>
        public float Progress { get; private set; }

        void Awake()
        {
            if (root != null && !IsShown) root.SetActive(false);
        }

        public void Show()
        {
            IsShown = true;
            Progress = 0f;
            if (tip != null) tip.text = Tips[s_next++ % Tips.Length];
            if (root != null) root.SetActive(true);
            Apply();
        }

        public void SetProgress(float value)
        {
            Progress = Mathf.Max(Progress, Mathf.Clamp01(value));
            Apply();
        }

        public void Hide()
        {
            IsShown = false;
            if (root != null) root.SetActive(false);
        }

        void Apply()
        {
            if (fill != null) fill.anchorMax = new Vector2(Progress, 1f);
        }
    }
}
