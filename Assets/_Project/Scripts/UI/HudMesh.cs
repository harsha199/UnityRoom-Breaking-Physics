using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// A HUD drawing made of quads from the one HUD texture, so a whole view is one mesh and one draw call, with no
    /// objects made and no strings built while playing. Positions are canvas units from the middle of the screen.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))] // without it Unity draws nothing
    public abstract class HudMesh : MaskableGraphic
    {
        public Texture2D atlas;
        public Color pink = new Color(1f, 0.16f, 0.52f, 1f);
        public Color cyan = new Color(0.1f, 0.85f, 1f, 1f);

        VertexHelper _vh;
        readonly byte[] _digits = new byte[12];

        public override Texture mainTexture => atlas != null ? atlas : base.mainTexture;

        protected sealed override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            _vh = vh;
            Draw();
            _vh = null;
        }

        protected abstract void Draw();

        /// <summary>Canvas units per screen pixel, as the Canvas Scaler works it out (1920 x 1080, match 0.5).</summary>
        public static float UnitsPerPixel
        {
            get
            {
                float scale = Mathf.Sqrt(Mathf.Max(1, Screen.width) / 1920f * (Mathf.Max(1, Screen.height) / 1080f));
                return 1f / scale;
            }
        }

        public static Vector2 CanvasSize => new Vector2(Screen.width, Screen.height) * UnitsPerPixel;

        /// <summary>Room taken at the top and left by a notch or rounded corner, canvas units.</summary>
        protected static float TopInset => Mathf.Max(0f, Screen.height - Screen.safeArea.yMax) * UnitsPerPixel;
        protected static float LeftInset => Mathf.Max(0f, Screen.safeArea.xMin) * UnitsPerPixel;

        protected static Color Fade(Color c, float alpha)
        {
            c.a *= Mathf.Clamp01(alpha);
            return c;
        }

        /// <summary>A picture centred at a point, turned by 'degrees'.</summary>
        protected void Quad(in HudSprite sprite, Vector2 centre, float width, float height, Color color, float degrees = 0f)
        {
            if (color.a <= 0f) return;
            float r = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(r), sin = Mathf.Sin(r);
            Vector2 x = new Vector2(cos, sin) * (width * 0.5f), y = new Vector2(-sin, cos) * (height * 0.5f);
            int i = _vh.currentVertCount;
            Color32 c = color;
            Rect uv = sprite.uv;
            _vh.AddVert(centre - x - y, c, new Vector2(uv.xMin, uv.yMin));
            _vh.AddVert(centre - x + y, c, new Vector2(uv.xMin, uv.yMax));
            _vh.AddVert(centre + x + y, c, new Vector2(uv.xMax, uv.yMax));
            _vh.AddVert(centre + x - y, c, new Vector2(uv.xMax, uv.yMin));
            _vh.AddTriangle(i, i + 1, i + 2);
            _vh.AddTriangle(i + 2, i + 3, i);
        }

        /// <summary>Part of a circle of thickness 'thick', clockwise from the top.</summary>
        protected void Ring(Vector2 centre, float radius, float thick, float fill01, Color color)
        {
            const int Full = 36;
            float fill = Mathf.Clamp01(fill01) * Full;
            for (int k = 0; k < fill; k++)
            {
                float part = Mathf.Min(1f, fill - k);
                float a = (k + part * 0.5f) / Full * Mathf.PI * 2f;
                var at = centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius;
                Quad(HudAtlas.White, at, Mathf.PI * 2f * radius / Full * part + 1f, thick, color, -a * Mathf.Rad2Deg);
            }
        }

        /// <summary>
        /// A whole number with commas, 'height' tall. 'align' 0 starts at the point, 0.5 centres on it, 1 ends there.
        /// A prefix (the dollar or times sign) is drawn in front. Returns the width.
        /// </summary>
        protected float Number(int value, Vector2 at, float height, float align, Color color, HudSprite? prefix = null)
        {
            int count = 0;
            int v = Mathf.Max(0, value);
            do { _digits[count++] = (byte)(v % 10); v /= 10; } while (v > 0 && count < _digits.Length);

            float s = height / HudAtlas.D0.height;
            float digit = (HudAtlas.D0.width - 18f) * s, comma = (HudAtlas.Comma.width - 16f) * s;
            float sign = prefix.HasValue ? (prefix.Value.width - 16f) * s : 0f;
            float width = sign + count * digit + (count - 1) / 3 * comma;
            float x = at.x - width * align;
            if (prefix.HasValue)
            {
                HudSprite p = prefix.Value;
                Quad(p, new Vector2(x + sign * 0.5f, at.y), p.width * s, height, color);
                x += sign;
            }
            for (int i = count - 1; i >= 0; i--)
            {
                Quad(HudAtlas.Digits[_digits[i]], new Vector2(x + digit * 0.5f, at.y), HudAtlas.D0.width * s, height, color);
                x += digit;
                if (i > 0 && i % 3 == 0)
                {
                    Quad(HudAtlas.Comma, new Vector2(x + comma * 0.5f, at.y), HudAtlas.Comma.width * s, height, color);
                    x += comma;
                }
            }
            return width;
        }
    }
}
