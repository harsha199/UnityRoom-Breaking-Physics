// The character's shadow and depth passes. Define CHARACTER_CUTOUT (hair) to leave out the gaps between strands.
#ifndef RAGEROOM_CHARACTER_PASSES
#define RAGEROOM_CHARACTER_PASSES

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float3 _LightDirection, _LightPosition; // set by URP for the light being drawn

struct PassAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PassVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
};

#ifdef CHARACTER_CUTOUT
TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
void Cut(float2 uv) { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - _Cutoff); }
#else
void Cut(float2 uv) { }
#endif

PassVaryings ShadowVert(PassAttributes input)
{
    PassVaryings o;
    UNITY_SETUP_INSTANCE_ID(input);
    float3 position = TransformObjectToWorld(input.positionOS.xyz), normal = TransformObjectToWorldNormal(input.normalOS);
#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 light = normalize(_LightPosition - position);
#else
    float3 light = _LightDirection;
#endif
    o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(position, normal, light)));
    o.uv = input.uv;
    o.normalWS = half3(normal);
    return o;
}

half4 ShadowFrag(PassVaryings input) : SV_Target { Cut(input.uv); return 0; }

PassVaryings DepthVert(PassAttributes input)
{
    PassVaryings o;
    UNITY_SETUP_INSTANCE_ID(input);
    o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    o.uv = input.uv;
    o.normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
    return o;
}

half DepthFrag(PassVaryings input) : SV_Target { Cut(input.uv); return input.positionCS.z; }
half4 DepthNormalsFrag(PassVaryings input) : SV_Target { Cut(input.uv); return half4(NormalizeNormalPerPixel(input.normalWS), 0.0); }
#endif
