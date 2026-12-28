// What the character's skin and hair share: the same lights, shadows, probes and fog as URP Lit, with room for their own answer
// to one light. Define CHARACTER_DIRECT(light, data, info) before including this: the colour one light adds.
#ifndef RAGEROOM_CHARACTER_LIGHTING
#define RAGEROOM_CHARACTER_LIGHTING

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct CharacterVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half4 tangentWS : TEXCOORD3; // w: which way the bitangent goes
    half4 fogAndLight : TEXCOORD4;
    half4 color : TEXCOORD5;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct CharacterAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    half4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

CharacterVaryings CharacterVert(CharacterAttributes input)
{
    CharacterVaryings o;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, o);
    VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs n = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    o.positionCS = p.positionCS;
    o.positionWS = p.positionWS;
    o.uv = input.uv;
    o.normalWS = half3(n.normalWS);
    o.tangentWS = half4(n.tangentWS, input.tangentOS.w * GetOddNegativeScale());
    o.fogAndLight = half4(ComputeFogFactor(p.positionCS.z), VertexLighting(p.positionWS, n.normalWS));
    o.color = input.color;
    return o;
}

// Skin, hair and clothes define CHARACTER_SOFTEN (0..1): coloured light is pulled towards white of the same brightness, so a cyan
// lamp doesn't turn brown hair green or skin blue.
#ifndef CHARACTER_SOFTEN
#define CHARACTER_SOFTEN 0.0
#endif
half3 Softened(half3 light) { return lerp(light, Luminance(light).xxx, (half)CHARACTER_SOFTEN); }
Light Softened(Light light) { light.color = Softened(light.color); return light; }

// The arms you see in first person and the body's own, which only cast the shadow, lie in the same place to a millimetre: where
// the hidden one is on top it would put dark patches on the one you see. With CHARACTER_SHADOW_LIFT (m, 0 = off) shadow is
// looked for that much nearer to the light: her own hands and what they hold cast none on them, a wall or a shelf still does.
float3 ShadowPoint(float3 position, half3 toLight)
{
#ifdef CHARACTER_SHADOW_LIFT
    return position + toLight * CHARACTER_SHADOW_LIFT;
#else
    return position;
#endif
}

Light OtherLight(uint index, InputData inputData, AmbientOcclusionFactor ao)
{
    Light light = GetAdditionalLight(index, inputData, inputData.shadowMask, ao);
#ifdef CHARACTER_SHADOW_LIFT
    UNITY_BRANCH if (CHARACTER_SHADOW_LIFT > 0.0)
    {
        inputData.positionWS = ShadowPoint(inputData.positionWS, light.direction);
        light.shadowAttenuation = GetAdditionalLight(index, inputData, inputData.shadowMask, ao).shadowAttenuation;
    }
#endif
    return Softened(light);
}

InputData CharacterInput(CharacterVaryings input, half3 normalWS)
{
    InputData d = (InputData)0;
    d.positionWS = input.positionWS;
    d.positionCS = input.positionCS;
    d.normalWS = normalWS;
    d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    d.shadowCoord = float4(d.normalizedScreenSpaceUV, 0.0, 1.0);
#else
    d.shadowCoord = TransformWorldToShadowCoord(ShadowPoint(input.positionWS, half3(_MainLightPosition.xyz)));
#endif
    d.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogAndLight.x);
    d.vertexLighting = input.fogAndLight.yzw;
    d.bakedGI = SampleSH(normalWS);
    d.shadowMask = half4(1.0, 1.0, 1.0, 1.0);
    return d;
}

// Every light that reaches this point, answered by CHARACTER_DIRECT, plus the room's own light and reflections.
// (URP's light loop macros want the name inputData.)
half3 CharacterLight(InputData inputData, SurfaceData surface, CharacterInfo info)
{
    BRDFData brdf;
    half alpha = 1.0;
    InitializeBRDFData(surface.albedo, 0.0, half3(0.0, 0.0, 0.0), surface.smoothness, alpha, brdf);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData, surface);
    Light sun = Softened(GetMainLight(inputData, inputData.shadowMask, ao));
    half3 color = GlobalIllumination(brdf, brdf, 0.0, Softened(inputData.bakedGI), ao.indirectAmbientOcclusion, inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV) * info.ambient;
    color += CHARACTER_DIRECT(sun, inputData, brdf, info);
#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light other = OtherLight(lightIndex, inputData, ao);
        color += CHARACTER_DIRECT(other, inputData, brdf, info);
    }
    #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = OtherLight(lightIndex, inputData, ao);
        color += CHARACTER_DIRECT(light, inputData, brdf, info);
    LIGHT_LOOP_END
#endif
#if defined(_ADDITIONAL_LIGHTS_VERTEX)
    color += Softened(inputData.vertexLighting) * brdf.diffuse;
#endif
    return color;
}
#endif
