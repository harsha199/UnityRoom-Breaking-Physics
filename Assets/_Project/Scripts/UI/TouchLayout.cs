using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Mirrors the touch controls left to right for left-handed players (GameSettings.LeftHanded): every button on the
    /// canvas swaps sides, exactly mirrored. The walking thumb swaps too (PlayerController reads the same setting).
    /// </summary>
    [AddComponentMenu("Rage Room/Touch Layout")]
    public sealed class TouchLayout : MonoBehaviour
    {
        struct Saved { public Vector2 anchorMin, anchorMax, pivot, position; }

        Saved[] _saved = new Saved[0];

        void Awake()
        {
            TouchControls.Build(transform); // first, so what it adds is mirrored too
            _saved = new Saved[transform.childCount];
            for (int i = 0; i < _saved.Length; i++)
            {
                var r = (RectTransform)transform.GetChild(i);
                _saved[i] = new Saved { anchorMin = r.anchorMin, anchorMax = r.anchorMax, pivot = r.pivot, position = r.anchoredPosition };
            }
            Apply(GameSettings.LeftHanded);
            GameSettings.Changed += OnChanged;
        }

        void OnDestroy() => GameSettings.Changed -= OnChanged;

        void OnChanged() => Apply(GameSettings.LeftHanded);

        /// <summary>Put the controls on the left-handed (mirrored) or the right-handed side.</summary>
        public void Apply(bool leftHanded)
        {
            for (int i = 0; i < _saved.Length && i < transform.childCount; i++)
            {
                var r = (RectTransform)transform.GetChild(i);
                Saved s = _saved[i];
                if (leftHanded)
                {
                    r.anchorMin = new Vector2(1f - s.anchorMax.x, s.anchorMin.y);
                    r.anchorMax = new Vector2(1f - s.anchorMin.x, s.anchorMax.y);
                    r.pivot = new Vector2(1f - s.pivot.x, s.pivot.y);
                    r.anchoredPosition = new Vector2(-s.position.x, s.position.y);
                }
                else
                {
                    r.anchorMin = s.anchorMin;
                    r.anchorMax = s.anchorMax;
                    r.pivot = s.pivot;
                    r.anchoredPosition = s.position;
                }
            }
        }
    }
}
