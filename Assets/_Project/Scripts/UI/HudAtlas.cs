// Written by Tools/ContentGen/hud/make_atlas.py. Do not edit by hand.
using UnityEngine;

namespace RageRoom
{
    /// <summary>One picture in the HUD texture: where it is (UV) and its size in texels.</summary>
    public readonly struct HudSprite
    {
        public readonly Rect uv;
        public readonly float width, height;

        public HudSprite(float u, float v, float w, float h, int width, int height)
        {
            uv = new Rect(u, v, w, h);
            this.width = width;
            this.height = height;
        }
    }

    public static class HudAtlas
    {
        public static readonly HudSprite Plate = new HudSprite(0.003906f, 0.794922f, 0.742188f, 0.201172f, 760, 206);
        public static readonly HudSprite Glow = new HudSprite(0.750000f, 0.871094f, 0.125000f, 0.125000f, 128, 128);
        public static readonly HudSprite Disc = new HudSprite(0.878906f, 0.933594f, 0.062500f, 0.062500f, 64, 64);
        public static readonly HudSprite White = new HudSprite(0.947266f, 0.990234f, 0.003906f, 0.003906f, 8, 8);
        public static readonly HudSprite Edge = new HudSprite(0.957031f, 0.933594f, 0.007812f, 0.062500f, 8, 64);
        public static readonly HudSprite Segment = new HudSprite(0.968750f, 0.972656f, 0.027344f, 0.023438f, 28, 24);
        public static readonly HudSprite Slash = new HudSprite(0.003906f, 0.759766f, 0.250000f, 0.031250f, 256, 32);
        public static readonly HudSprite Hex = new HudSprite(0.257812f, 0.595703f, 0.195312f, 0.195312f, 200, 200);
        public static readonly HudSprite D0 = new HudSprite(0.457031f, 0.662109f, 0.089844f, 0.128906f, 92, 132);
        public static readonly HudSprite D1 = new HudSprite(0.550781f, 0.662109f, 0.063477f, 0.128906f, 65, 132);
        public static readonly HudSprite D2 = new HudSprite(0.618164f, 0.662109f, 0.084961f, 0.128906f, 87, 132);
        public static readonly HudSprite D3 = new HudSprite(0.707031f, 0.662109f, 0.086914f, 0.128906f, 89, 132);
        public static readonly HudSprite D4 = new HudSprite(0.797852f, 0.662109f, 0.090820f, 0.128906f, 93, 132);
        public static readonly HudSprite D5 = new HudSprite(0.892578f, 0.662109f, 0.085938f, 0.128906f, 88, 132);
        public static readonly HudSprite D6 = new HudSprite(0.003906f, 0.462891f, 0.088867f, 0.128906f, 91, 132);
        public static readonly HudSprite D7 = new HudSprite(0.096680f, 0.462891f, 0.076172f, 0.128906f, 78, 132);
        public static readonly HudSprite D8 = new HudSprite(0.176758f, 0.462891f, 0.090820f, 0.128906f, 93, 132);
        public static readonly HudSprite D9 = new HudSprite(0.271484f, 0.462891f, 0.088867f, 0.128906f, 91, 132);
        public static readonly HudSprite Dollar = new HudSprite(0.364258f, 0.462891f, 0.088867f, 0.128906f, 91, 132);
        public static readonly HudSprite Times = new HudSprite(0.457031f, 0.462891f, 0.087891f, 0.128906f, 90, 132);
        public static readonly HudSprite Comma = new HudSprite(0.548828f, 0.462891f, 0.045898f, 0.128906f, 47, 132);
        public static readonly HudSprite Dot = new HudSprite(0.598633f, 0.462891f, 0.045898f, 0.128906f, 47, 132);

        public static readonly HudSprite[] Digits = { D0, D1, D2, D3, D4, D5, D6, D7, D8, D9 };
    }
}
