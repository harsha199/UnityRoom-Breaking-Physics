// The player's hair: strips that show a picture of strands. The shine is a band across the strands (Kajiya-Kay), not a spot: a
// pale one, and a wider one in the hair's own colour just below it; it slides over the head as you or the light move. Edges are
// cut out, softened by MSAA where the graphics level has it, and never blended, so there is no sorting and no flicker.
// Vertex colour: r = how open the strip lies (0 deep inside the hair), g = a number of its own for each strip.
Shader "RageRoom/Hair"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Strands (A: where they are)", 2D) = "white" {}
        [NoScaleOffset] _DataMap ("R: each strand's own number, G: its depth", 2D) = "gray" {}
        _BaseColor ("Hair colour (multiplies)", Color) = (1, 1, 1, 1)
        _Cutoff ("Cut", Range(0, 1)) = 0.38
        _Shine ("Silk highlight", Range(0, 2)) = 0.55
        _ShineWidth ("Its sharpness", Range(8, 400)) = 130
        _Tint ("Coloured highlight", Range(0, 4)) = 1.5
        _TintWidth ("Its sharpness", Range(4, 200)) = 28
        _Shift ("Where the bands sit", Range(-0.5, 0.5)) = -0.06
        _Jitter ("How ragged they are", Range(0, 0.6)) = 0.24
        _Through ("Light through the ends", Range(0, 2)) = 0.6
        _RootLight ("Least light at the roots", Range(0, 1)) = 0.55
        _Soften ("Coloured light pulled to white", Range(0, 1)) = 0.65
        _Knee ("Light above this counts little", Range(0.2, 8)) = 0.9
        _Above ("How little", Range(0, 1)) = 0.10
        [ToggleUI] _Cheap ("Low graphics level", Float) = 0
        [HideInInspector] _AlphaToMask ("", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" "IgnoreProjector"="True" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Cutoff, _Shine, _ShineWidth, _Tint, _TintWidth, _Shift, _Jitter, _Through, _RootLight, _Soften, _Cheap, _AlphaToMask, _Knee, _Above;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CharacterVert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #define _ALPHATEST_ON 1
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            struct CharacterInfo
            {
                half ambient;
                half open;   // how much light gets this deep into the hair
                half own;    // the strand's number, -0.5..0.5
                half along;  // 0 at the root, 1 at the tip
                half3 strand;
            };

            #define CHARACTER_DIRECT(light, data, brdf, info) HairDirect(light, data, brdf, info)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half Band(half3 strand, half3 h, half sharp)
            {
                half c = dot(strand, h), s = sqrt(saturate(1.0 - c * c));
                return smoothstep(-1.0, 0.0, c) * PositivePow(s, sharp);
            }

            half3 HairDirect(Light light, InputData data, BRDFData brdf, CharacterInfo info)
            {
                half3 l = light.direction, v = data.viewDirectionWS, n = data.normalWS;
                half lit = light.distanceAttenuation * light.shadowAttenuation;
                // a sun of 7 would bleach brown hair to blonde: beyond the knee light adds little, in dimmer light nothing changes
                half strength = Luminance(light.color) * light.distanceAttenuation;
                lit *= min(1.0, (_Knee + (strength - _Knee) * _Above) / max(strength, 1e-3));
                half nl = dot(n, l), wrap = saturate((nl + 0.35) / 1.8225);
                half3 color = brdf.diffuse * wrap;
                half3 h = SafeNormalize(l + v);
                half shift = _Shift + _Jitter * info.own, facing = saturate(nl * 2.5 + 0.35) * info.open;
                half shine = Band(normalize(info.strand + n * shift), h, _ShineWidth);
                color += shine * _Shine * 0.12 * facing;
                UNITY_BRANCH if (_Cheap < 0.5)
                {
                    half tint = Band(normalize(info.strand + n * (shift + 0.16)), h, _TintWidth);
                    color += brdf.diffuse * (tint * _Tint * facing);
                    half through = saturate(dot(v, -l));
                    through = through * through * through;
                    color += brdf.diffuse * (through * _Through * (0.3 + 0.7 * info.along) * info.open);
                }
                return color * light.color * lit;
            }

            #define CHARACTER_SOFTEN _Soften
            #include "CharacterLighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_DataMap);

            half4 Frag(CharacterVaryings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 strands = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half alpha = AlphaDiscard(strands.a, _Cutoff);
                half4 own = SAMPLE_TEXTURE2D(_DataMap, sampler_BaseMap, input.uv);
                half3 normal = normalize(input.normalWS);
                // the strands run down the picture: across the tangent
                half3 strand = normalize(cross(normal, input.tangentWS.xyz) * input.tangentWS.w);

                SurfaceData surface = (SurfaceData)0;
                half open = max(input.color.r, _RootLight);
                surface.albedo = strands.rgb * _BaseColor.rgb * (0.86 + 0.28 * input.color.g);
                surface.smoothness = 0.30;
                surface.occlusion = open * (0.45 + 0.55 * own.g);
                surface.normalTS = half3(0.0, 0.0, 1.0);
                surface.alpha = alpha;

                CharacterInfo info;
                info.ambient = 1.0;
                info.open = open * (0.35 + 0.65 * own.g);
                info.own = own.r - 0.5 + 0.35 * (input.color.g - 0.5);
                info.along = 1.0 - input.uv.y;
                info.strand = strand;
                InputData data = CharacterInput(input, normal);
                half3 color = CharacterLight(data, surface, info);
                return half4(MixFog(color, data.fogCoord), alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define CHARACTER_CUTOUT
            #include "CharacterPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #define CHARACTER_CUTOUT
            #include "CharacterPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #define CHARACTER_CUTOUT
            #include "CharacterPasses.hlsl"
            ENDHLSL
        }
    }
    Fallback Off
}
