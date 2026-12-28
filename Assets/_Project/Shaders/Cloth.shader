// The player's shirt, trousers, shoes and eyes: lit like URP Lit, with a small weave repeated over the cloth, and coloured light
// pulled towards white so a neon room doesn't recolour them (see CharacterLighting.hlsl).
Shader "RageRoom/Cloth"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Colour", 2D) = "white" {}
        [NoScaleOffset] [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        [NoScaleOffset] [Normal] _DetailNormalMap ("Weave", 2D) = "bump" {}
        _BaseColor ("Colour (multiplies)", Color) = (1, 1, 1, 1)
        _BumpScale ("Folds", Range(0, 2)) = 1
        _DetailNormalMapScale ("Weave strength", Range(0, 2)) = 0.55
        _WeaveTiling ("Weave repeats", Range(1, 200)) = 60
        _Smoothness ("Smoothness", Range(0, 1)) = 0.1
        _Soften ("Coloured light pulled to white", Range(0, 1)) = 0.65
        [HideInInspector] _ShadowLift ("Looks for shadow this far towards the light (m)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _BumpScale, _DetailNormalMapScale, _WeaveTiling, _Smoothness, _Soften;
            float _ShadowLift;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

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
            #pragma shader_feature_local_fragment _DETAIL_MULX2
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            struct CharacterInfo
            {
                half ambient;
            };

            #define CHARACTER_DIRECT(light, data, brdf, info) LightingPhysicallyBased(brdf, light, data.normalWS, data.viewDirectionWS)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #define CHARACTER_SOFTEN _Soften
            #define CHARACTER_SHADOW_LIFT _ShadowLift
            #include "CharacterLighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_DetailNormalMap); SAMPLER(sampler_DetailNormalMap);

            half4 Frag(CharacterVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half3 map = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
            #if defined(_DETAIL_MULX2)
                half3 weave = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, input.uv * _WeaveTiling), _DetailNormalMapScale);
                map = normalize(half3(map.xy + weave.xy, map.z));
            #endif
                half3 plain = normalize(input.normalWS);
                half3 bitangent = input.tangentWS.w * cross(plain, input.tangentWS.xyz);
                half3 normal = normalize(map.x * input.tangentWS.xyz + map.y * bitangent + map.z * plain);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                surface.smoothness = _Smoothness;
                surface.occlusion = 1.0;
                surface.normalTS = map;
                surface.alpha = 1.0;

                CharacterInfo info;
                info.ambient = 1.0;
                InputData data = CharacterInput(input, normal);
                half3 color = CharacterLight(data, surface, info);
                return half4(MixFog(color, data.fogCoord), 1.0);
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
            #include "CharacterPasses.hlsl"
            ENDHLSL
        }
    }
    Fallback Off
}
