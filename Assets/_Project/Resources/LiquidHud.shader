// Red tech frames with liquid flowing in them. All of it is worked out here, so the HUD costs no CPU while it moves.
Shader "RageRoom/LiquidHud"
{
    Properties
    {
        _MainTex ("unused", 2D) = "white" {}
        _Size ("Size (canvas units)", Vector) = (100, 100, 0, 0)
        _Kind ("0 round, 1 panel, 2 tube", Float) = 0
        _Level ("Liquid level", Range(0, 1)) = 0.45
        _Red ("Colour", Color) = (1, 0.07, 0.09, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

            float4 _Size;
            float _Kind, _Level;
            fixed4 _Red;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float flow(float2 p, float t)
            {
                p *= 0.045;
                p += float2(sin(p.y * 1.3 + t), cos(p.x * 1.1 - t * 0.8)) * 0.9; // bend the lines: it swirls
                p += float2(sin(p.y * 2.1 - t * 1.4), sin(p.x * 1.7 + t * 1.1)) * 0.45;
                return 0.5 + 0.5 * sin(p.x * 1.6 + p.y * 1.2 + t * 0.6);
            }

            float lineAt(float d, float at, float width) { return saturate(1.0 - abs(d - at) + width * 0.5); }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 ext = _Size.xy * 0.5;
                float2 p = i.uv * ext; // uv runs -1..1
                float isRound = step(_Kind, 0.5);
                float2 q = abs(p) - ext;
                float chamfer = min(ext.x, ext.y) * 0.4;
                float d = lerp(max(max(q.x, q.y), (q.x + q.y + chamfer) * 0.7071), length(p) - ext.x, isRound);

                // the liquid: up to a level that sloshes (a tube fills from the left instead)
                float wave = sin(p.x * 0.07 + t * 2.3) * 3.0 + sin(p.x * 0.13 - t * 3.1) * 1.8;
                float surface = lerp(-ext.y, ext.y, _Level) + wave;
                float depth = surface - p.y;
                if (_Kind > 1.5) depth = lerp(-ext.x - 4.0, ext.x + 4.0, _Level) + sin(p.y * 0.55 + t * 4.0) * 2.0 - p.x;
                float inside = saturate(-d - (_Kind > 1.5 ? 2.0 : 11.0));
                float liquid = saturate(depth) * inside;
                float f = flow(p, t);

                float3 colour = float3(0.05, 0.0, 0.01);
                float alpha = saturate(-d) * (_Kind > 0.5 && _Kind < 1.5 ? 0.78 : 0.5); // dark glass, darker behind words
                float3 wet = _Red.rgb * (0.25 + 0.6 * f * f) + float3(1.0, 0.45, 0.35) * pow(f, 8.0) * 0.5;
                colour = lerp(colour, wet, liquid);
                alpha = lerp(alpha, _Kind > 1.5 ? 0.95 : 0.6, liquid);
                float crest = exp(-abs(depth) * 0.45) * inside * step(0.001, _Level);
                colour += float3(1.0, 0.4, 0.3) * crest;
                alpha = max(alpha, crest);

                // frame: two lines, turning dashes and thick arcs on the round ones, and a glint running round
                float turn = atan2(p.y, p.x) / 6.28318; // -0.5..0.5
                float edge = lineAt(d, -1.5, 2.0);
                float dash = step(frac((turn + t * 0.03) * 36.0), 0.65);
                float inner = lineAt(d, -8.0, 1.0) * lerp(0.6, dash, isRound);
                float arcs = isRound * lineAt(d, -4.5, 3.0) * step(frac((turn - t * 0.06) * 3.0), 0.28);
                float frame = max(max(edge, inner), arcs);
                float glint = pow(0.5 + 0.5 * cos((turn - t * 0.22) * 6.28318), 20.0);
                float3 rim = _Red.rgb + float3(0.5, 0.45, 0.4) * glint;
                colour = lerp(colour, rim, frame);
                alpha = max(alpha, frame);
                float glow = exp(-abs(d + 1.5) * 0.28) * 0.35;
                colour += _Red.rgb * glow * (1.0 - frame);
                alpha = max(alpha, glow) * step(d, 0.5);

                return fixed4(colour, alpha) * i.color;
            }
            ENDCG
        }
    }
}
