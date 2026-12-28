// The safety visor's drops and shards (spec §6.14). Each quad bends the view behind it: the normal map says which way the
// glass tilts, and the colour is read from the camera's opaque texture, shifted by that tilt. A small bright rim is added
// where the surface faces the light. Needs the URP asset's Opaque Texture switched on (Tools > Rage Room > 1. Setup Project
// does that). Where it can't run, Visor.cs uses plain alpha-blended sprites instead.
Shader "RageRoom/VisorDrop"
{
    Properties
    {
        [MainTexture] _MainTex ("Alpha mask", 2D) = "white" {}
        [Normal] _NormalMap ("Normal map", 2D) = "bump" {}
        _Refraction ("Refraction", Range(0, 0.1)) = 0.02
        _Tint ("Tint", Color) = (1, 1, 1, 0.8)
        _Highlight ("Highlight", Range(0, 2)) = 0.6
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+100" "RenderType"="Transparent" }

        Pass
        {
            Name "VisorDrop"
            Tags { "LightMode"="UniversalForward" }

            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_MainTex);    SAMPLER(sampler_MainTex);
            TEXTURE2D(_NormalMap);  SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NormalMap_ST;
                float _Refraction;
                half4 _Tint;
                half _Highlight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                half3 n = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));
                float2 screenUV = input.screenPos.xy / input.screenPos.w;

                // the view behind the drop, bent by the way the glass tilts
                half3 scene = SampleSceneColor(screenUV + n.xy * _Refraction);
                half3 colour = scene * lerp(half3(1, 1, 1), _Tint.rgb, 0.5);

                // a bright rim where the surface faces the light (top left, towards the viewer)
                half facing = dot(normalize(half3(n.xy, 1.0h)), normalize(half3(-0.4h, 0.6h, 0.7h)));
                colour += saturate(facing - 0.75h) * 4.0h * _Highlight;

                return half4(colour, mask * _Tint.a);
            }
            ENDHLSL
        }
    }
}
