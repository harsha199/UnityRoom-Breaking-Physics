// The player's skin. Like URP Lit, but light goes a little way in: it wraps around the shape and turns red where it fades, and
// strong light from behind glows through ears, nostrils and between fingers (the mask's red says how thin the skin is there).
// Two highlights: a broad dull one and a small sharp one from the skin's oil. Forward (phones) and Forward+ (PC).
Shader "RageRoom/Skin"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Colour", 2D) = "white" {}
        [NoScaleOffset] [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap ("Mask (R thin, G open, A smooth)", 2D) = "gray" {}
        _BaseColor ("Skin tone (multiplies)", Color) = (1, 1, 1, 1)
        _BumpScale ("Relief", Range(0, 2)) = 1
        _Smoothness ("Smoothness", Range(0, 1.5)) = 1
        _Softness ("Light under the skin", Range(0, 1)) = 0.6
        _ScatterColor ("Its colour", Color) = (0.85, 0.25, 0.14, 1)
        _Glow ("Light through thin skin", Range(0, 2)) = 0.7
        _Oil ("Second highlight", Range(0, 1)) = 0.25
        _Soften ("Coloured light pulled to white", Range(0, 1)) = 0.65
        [HideInInspector] _ShadowLift ("Looks for shadow this far towards the light (m)", Float) = 0
        [ToggleUI] _Cheap ("Low graphics level", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _ScatterColor;
            half _BumpScale, _Smoothness, _Softness, _Glow, _Oil, _Soften, _Cheap;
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            struct CharacterInfo
            {
                half ambient;
                half thin;
                half3 smoothNormal; // without the pores: light under the skin doesn't see them
            };

            #define CHARACTER_DIRECT(light, data, brdf, info) SkinDirect(light, data, brdf, info)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half3 SkinDirect(Light light, InputData data, BRDFData brdf, CharacterInfo info)
            {
                half3 l = light.direction, v = data.viewDirectionWS;
                half fall = light.distanceAttenuation, lit = fall * light.shadowAttenuation;
                half sharp = dot(data.normalWS, l), blunt = dot(info.smoothNormal, l);
                // each colour of light spreads its own distance: red furthest
                half3 spread = _ScatterColor.rgb * (0.55 * _Softness);
                half3 nl = lerp(half3(sharp, sharp, sharp), half3(blunt, blunt, blunt), saturate(spread * 1.6));
                half3 wrap = saturate((nl + spread) / ((1.0 + spread) * (1.0 + spread)));
                // the spread light is under the surface, so a shadow's edge is soft and red too
                half3 shade = lerp(half3(light.shadowAttenuation, light.shadowAttenuation, light.shadowAttenuation), sqrt(max(light.shadowAttenuation, 1e-4)), spread * 0.6);
                half3 color = brdf.diffuse * wrap * shade * fall;
                half through = saturate(dot(v, -normalize(l + info.smoothNormal * 0.35)));
                through = through * through * through;
                color += brdf.diffuse * _ScatterColor.rgb * ((through * 1.4 + 0.25 * saturate(-blunt)) * info.thin * _Glow * lit); // none in shadow, or ears and eye corners glow red indoors
                half spec = DirectBRDFSpecular(brdf, data.normalWS, l, v);
                UNITY_BRANCH if (_Cheap < 0.5)
                {
                    BRDFData oil = brdf;
                    oil.perceptualRoughness = brdf.perceptualRoughness * 0.62;
                    oil.roughness = max(oil.perceptualRoughness * oil.perceptualRoughness, HALF_MIN_SQRT);
                    oil.roughness2 = max(oil.roughness * oil.roughness, HALF_MIN);
                    oil.normalizationTerm = oil.roughness * 4.0 + 2.0;
                    oil.roughness2MinusOne = oil.roughness2 - 1.0;
                    spec = lerp(spec, DirectBRDFSpecular(oil, data.normalWS, l, v), _Oil);
                }
                color += brdf.specular * (spec * saturate(sharp) * lit);
                return color * light.color;
            }

            #define CHARACTER_SOFTEN _Soften
            #define CHARACTER_SHADOW_LIFT _ShadowLift
            #include "CharacterLighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap);

            half4 Frag(CharacterVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, input.uv);
                half3 map = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                half3 plain = normalize(input.normalWS);
                half3 bitangent = input.tangentWS.w * cross(plain, input.tangentWS.xyz);
                half3 normal = normalize(map.x * input.tangentWS.xyz + map.y * bitangent + map.z * plain);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                surface.smoothness = saturate(mask.a * _Smoothness);
                surface.occlusion = mask.g;
                surface.normalTS = map;
                surface.alpha = 1.0;

                CharacterInfo info;
                info.ambient = 1.0;
                info.thin = mask.r;
                info.smoothNormal = normalize(lerp(normal, plain, 0.65));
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
