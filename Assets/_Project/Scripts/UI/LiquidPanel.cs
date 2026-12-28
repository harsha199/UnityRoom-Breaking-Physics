using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>A red tech frame with liquid flowing in it: one quad, drawn by the LiquidHud shader.</summary>
    [AddComponentMenu("Rage Room/Liquid Panel")]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LiquidPanel : MaskableGraphic
    {
        public enum Kind { Round, Panel, Tube }

        public static readonly Color Red = new Color(1f, 0.07f, 0.09f, 1f);

        Material _own; // its own, for its size and level: there are only a handful of these

        public float Level { get; private set; }

        /// <summary>Make one, centred on 'at' from 'anchor' of the parent. It never takes a touch.</summary>
        public static LiquidPanel Add(Transform parent, string name, Kind kind, Vector2 anchor, Vector2 at, Vector2 size, float level)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
            var panel = go.AddComponent<LiquidPanel>();
            panel.raycastTarget = false;
            Shader shader = Resources.Load<Shader>("LiquidHud");
            if (shader != null)
            {
                panel._own = new Material(shader);
                panel._own.SetFloat("_Kind", (float)kind);
                panel._own.SetVector("_Size", new Vector4(size.x, size.y, 0f, 0f));
                panel.material = panel._own;
            }
            panel.Level = -1f;
            panel.SetLevel(level);
            return panel;
        }

        public void SetLevel(float level)
        {
            level = Mathf.Clamp01(level);
            if (level == Level) return;
            Level = level;
            if (_own != null) _own.SetFloat("_Level", level);
        }

        protected override void OnDestroy()
        {
            if (_own != null) Destroy(_own);
            base.OnDestroy();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = ((RectTransform)transform).rect;
            Color32 c = color;
            vh.AddVert(new Vector2(r.xMin, r.yMin), c, new Vector2(-1f, -1f));
            vh.AddVert(new Vector2(r.xMin, r.yMax), c, new Vector2(-1f, 1f));
            vh.AddVert(new Vector2(r.xMax, r.yMax), c, new Vector2(1f, 1f));
            vh.AddVert(new Vector2(r.xMax, r.yMin), c, new Vector2(1f, -1f));
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }
    }
}
