// Logs, their chips and the litter on the floor (RR-24). Every vertex says which bit of the tree it is: where it grew
// (TEXCOORD0.xyz, metres, the grain along y) and how deep under the bark (w). The surface follows from that alone: bark on the
// outside, a reddish inner bark, then pale fresh wood with growth rings wherever an axe has been; photographs of real log ends
// on the sawn faces. So wood that comes off looks like the hole it left, and nothing needs UVs.
// Lit like URP Lit (same light, shadow, probe and fog code), in both Forward (phones) and Forward+ (PC).
Shader "RageRoom/WoodLog"
{
    Properties
    {
        [NoScaleOffset] _BarkMap ("Bark", 2D) = "gray" {}
        [NoScaleOffset] [Normal] _BarkNormal ("Bark normal", 2D) = "bump" {}
        [NoScaleOffset] _WoodMap ("Fresh wood (grain up)", 2D) = "white" {}
        [NoScaleOffset] [Normal] _WoodNormal ("Fresh wood normal", 2D) = "bump" {}
        [NoScaleOffset] _EndMap ("Sawn ends: upper, lower", 2D) = "white" {}
        [Header(Linear multipliers)]
        _BarkTint ("Bark tint", Vector) = (0.62, 0.52, 0.42, 1)
        _WoodTint ("Fresh wood tint", Vector) = (0.78, 0.58, 0.36, 1)
        _EndTint ("Sawn end tint", Vector) = (0.94, 1.10, 0.84, 1)
        _InnerBarkTint ("Inner bark tint", Vector) = (1.0, 0.50, 0.30, 1)
        [Header(Old logs   patches are x size (1 per m)   y dark   z bare   w which)]
        _Old1Bark ("Old 1 bark (w: bark repeats around)", Vector) = (0.60, 0.55, 0.49, 3)
        _Old1Dark ("Old 1 dark patches", Vector) = (0.27, 0.22, 0.18, 1)
        _Old1Bare ("Old 1 bare grey wood", Vector) = (0.44, 0.41, 0.37, 1)
        _Old1End ("Old 1 sawn end", Vector) = (0.62, 0.66, 0.60, 1)
        _Old1Patch ("Old 1 patches", Vector) = (7, 0.42, 0.34, 3.1)
        _Old2Bark ("Old 2 bark (w: bark repeats around)", Vector) = (0.56, 0.42, 0.30, 4)
        _Old2Dark ("Old 2 dark patches", Vector) = (0.21, 0.17, 0.12, 1)
        _Old2Bare ("Old 2 bare grey wood", Vector) = (0.40, 0.41, 0.31, 1)
        _Old2End ("Old 2 sawn end", Vector) = (0.66, 0.60, 0.44, 1)
        _Old2Patch ("Old 2 patches", Vector) = (10, 0.50, 0.24, 8.7)
        [Header(Shape)]
        _BarkBump ("Bark relief", Range(0, 4)) = 2.2
        _WoodBump ("Fibre relief", Range(0, 4)) = 2.5
        _BarkDepth ("Bark thickness (m)", Range(0.0005, 0.02)) = 0.0025
        _InnerDepth ("Inner bark to (m)", Range(0.001, 0.03)) = 0.0055
        _RingSpacing ("Growth ring spacing (m)", Range(0.002, 0.03)) = 0.009
        _RingStrength ("Growth ring strength", Range(0, 1)) = 0.8
        _BarkTiles ("Bark repeats around", Range(1, 6)) = 1
        [HideInInspector] _Crack0A ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack0B ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack0C ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack1A ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack1B ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack1C ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack2A ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack2B ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack2C ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack3A ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack3B ("", Vector) = (0,0,0,0)
        [HideInInspector] _Crack3C ("", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // The same block in every pass, or the SRP Batcher leaves these out.
        CBUFFER_START(UnityPerMaterial)
            float4 _BarkTint, _WoodTint, _EndTint, _InnerBarkTint;
            float4 _Old1Bark, _Old1Dark, _Old1Bare, _Old1End, _Old1Patch, _Old2Bark, _Old2Dark, _Old2Bare, _Old2End, _Old2Patch;
            float4 _Crack0A, _Crack0B, _Crack0C, _Crack1A, _Crack1B, _Crack1C;
            float4 _Crack2A, _Crack2B, _Crack2C, _Crack3A, _Crack3B, _Crack3C;
            float _BarkBump, _WoodBump, _BarkDepth, _InnerDepth, _RingSpacing, _RingStrength, _BarkTiles;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float4 normalOS : NORMAL; // w: 1 on a sawn end, less 24/127 for each step of the log's look
            float4 wood : TEXCOORD0;
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BarkMap);    SAMPLER(sampler_BarkMap);
            TEXTURE2D(_BarkNormal);
            TEXTURE2D(_WoodMap);
            TEXTURE2D(_WoodNormal);
            TEXTURE2D(_EndMap);     SAMPLER(sampler_EndMap);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 wood : TEXCOORD0;
                float4 positionWS : TEXCOORD1; // w: the look, 0 = an ordinary log
                half4 normalWS : TEXCOORD2; // w: sawn end
                half4 fogAndLight : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(input.normalOS.xyz);
                o.positionCS = p.positionCS;
                float sawn = step(0.3, input.normalOS.w);
                o.positionWS = float4(p.positionWS, round((sawn - input.normalOS.w) * (127.0 / 24.0)));
                o.wood = input.wood;
                o.normalWS = half4(normal, sawn);
                o.fogAndLight = half4(ComputeFogFactor(p.positionCS.z), VertexLighting(p.positionWS, normal));
                return o;
            }

            // Tilts a normal by a normal map without tangents, from how the UVs run over the screen.
            float3 Tilt(float3 n, float3 dpx, float3 dpy, float2 uvx, float2 uvy, half3 map)
            {
                float3 py = cross(dpy, n), px = cross(n, dpx);
                float side = dot(dpx, py) < 0.0 ? -1.0 : 1.0; // screens count y up or down
                float3 t = (py * uvx.x + px * uvy.x) * side, b = (py * uvx.y + px * uvy.y) * side;
                float scale = rsqrt(max(max(dot(t, t), dot(b, b)), 1e-20));
                return normalize(t * (map.x * scale) + b * (map.y * scale) + n * map.z);
            }

            // Slow, smooth wandering, 0..1, without a noise texture.
            float Wander(float3 w)
            {
                return 0.5 + 0.25 * (sin(w.x * 41.0 + 1.3 * sin(w.y * 23.0)) + sin(w.z * 37.0 + 1.1 * sin(w.y * 31.0 + 2.0)));
            }

            // Where an old log has its patches, about 0..1: uneven blots, no texture. 'size' = how many there are to a metre.
            float Blots(float3 w, float size, float which)
            {
                float3 p = w * size + which * float3(1.7, 2.9, 4.3);
                float n = sin(p.x + 1.7 * sin(0.61 * p.y + which)) + sin(1.13 * p.z + 1.9 * sin(0.73 * p.x)) + sin(0.87 * p.y + 1.3 * sin(1.27 * p.z));
                p = p.zxy * 2.7 + 5.0;
                n += 0.5 * (sin(p.x + 1.4 * sin(0.8 * p.z)) + sin(p.y + 1.6 * sin(0.7 * p.x)));
                return saturate(0.5 + 0.17 * n);
            }

            // How far inside a crack this point is: x = the dark gap, y = the pale torn lips beside it.
            float2 Crack(float3 w, float pixel, float4 a, float4 b, float4 c)
            {
                if (a.w <= 0.0) return 0.0;
                float q = (w.y - c.x) / max(c.y - c.x, 1e-4);
                float along = dot(w.xz, b.xy), across = dot(w.xz, float2(-a.y, a.x));
                float open = smoothstep(0.0, 0.35, q) * smoothstep(0.0, 0.35, 1.0 - q) * step(b.z, along);
                float jag = 0.0035 * sin(w.y * 83.0 + across * 47.0) + 0.0016 * sin(w.y * 271.0 + across * 190.0) + 0.0008 * sin(w.y * 811.0 + across * 613.0);
                float d = abs(dot(w.xz, a.xy) - a.z + jag), width = a.w * open * (0.65 + 0.35 * sin(w.y * 157.0 + across * 71.0) + 0.2 * sin(across * 230.0));
                float soft = max(pixel, 0.0004);
                float gap = saturate((width - d) / soft + 0.5) * step(1e-5, open);
                float lips = saturate((2.6 * width - d) / (width + soft)) * step(1e-5, open);
                return float2(gap, lips);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 w = input.wood.xyz;
                float depth = input.wood.w, rho = length(w.xz), pixel = max(length(fwidth(w)), 1e-6);
                float3 positionWS = input.positionWS.xyz;
                float3 dpx = ddx(positionWS), dpy = ddy(positionWS), view = GetWorldSpaceNormalizeViewDir(positionWS);
                float3 smooth_ = normalize(input.normalWS.xyz);
                float3 face = cross(dpy, dpx); // the triangle's own normal: chopped wood is faceted
                face = dot(face, face) > 1e-24 ? normalize(face) : smooth_;
                if (dot(face, view) < 0.0) face = -face;
                // which way the surface looks in the tree: near 1 = across the grain (an end)
                float3 inTree = cross(ddy(w), ddx(w));
                float end = abs(inTree.y) * rsqrt(max(dot(inTree, inTree), 1e-24));
                float sawn = step(0.5, input.normalWS.w);

                // Around the log. atan2 jumps at the back: of two copies, one jump apart, take the one that is smooth here.
                float turn = atan2(w.z, w.x) * INV_TWO_PI, turnA = frac(turn), turnB = frac(turn + 0.5) - 0.5;
                turn = fwidth(turnA) <= fwidth(turnB) + 1e-5 ? turnA : turnB;

                // the old logs are thicker: the pictures go round them more often (but once round a twig, which says it grew 10 m up)
                float look = input.positionWS.w;
                bool second = look > 1.5;
                float around = look > 0.5 ? (w.y > 5.0 ? 1.0 : round(second ? _Old2Bark.w : _Old1Bark.w)) : 1.0;
                float2 barkUV = float2(turn * (look > 0.5 ? around : round(_BarkTiles)), w.y * 1.25);
                half3 bark = SAMPLE_TEXTURE2D(_BarkMap, sampler_BarkMap, barkUV).rgb;
                half high = bark.g;
                half3 barkMap = UnpackNormalScale(SAMPLE_TEXTURE2D(_BarkNormal, sampler_BarkMap, barkUV), _BarkBump);

                // fresh wood: the grain runs along the log; on a torn end you look down the fibres instead
                float2 along = float2(turn * 2.0 * around + rho * 1.7, w.y * 1.67), into = w.xz * 2.2;
                float2 woodUV = end > 0.8 ? into : along;
                float2 uvx = end > 0.8 ? ddx(into) : ddx(along), uvy = end > 0.8 ? ddy(into) : ddy(along);
                half3 wood = SAMPLE_TEXTURE2D_GRAD(_WoodMap, sampler_BarkMap, woodUV, uvx, uvy).rgb * (half3)_WoodTint.rgb;
                half3 woodMap = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_WoodNormal, sampler_BarkMap, woodUV, uvx, uvy), _WoodBump);

                // growth rings: a slow lightening and a sharp dark line, fading out before they are thinner than a pixel
                float phase = rho / _RingSpacing + 2.2 * Wander(w * float3(0.35, 0.35, 0.35));
                float ring = frac(phase);
                ring = ring * ring * ring * ring * ring;
                ring = lerp(ring, 0.17, saturate(pixel / _RingSpacing * 2.5));
                wood = lerp(wood, wood * half3(0.62, 0.40, 0.22), ring * _RingStrength);

                // an old log: greyer bark, dark damp blots, and grey bare wood where the bark has long gone
                half3 barkTint = (half3)_BarkTint.rgb, endTint = (half3)_EndTint.rgb;
                half3 barkSkin = bark * barkTint;
                if (look > 0.5)
                {
                    float4 blots = second ? _Old2Patch : _Old1Patch;
                    half3 weathered = dot(wood, half3(0.35, 0.45, 0.2)) * 2.2;
                    half damp = smoothstep(0.0, 0.14, blots.y - Blots(w, blots.x, blots.w) + 0.12 * (0.5 - high));
                    half bare = smoothstep(0.0, 0.07, blots.z - Blots(w.zyx, 0.7 * blots.x, blots.w + 4.0) + 0.16 * (0.5 - high));
                    barkTint = (half3)(second ? _Old2Bark.rgb : _Old1Bark.rgb);
                    endTint = (half3)(second ? _Old2End.rgb : _Old1End.rgb);
                    barkTint = lerp(barkTint, (half3)(second ? _Old2Dark.rgb : _Old1Dark.rgb), damp);
                    barkSkin = lerp(bark * barkTint, weathered * (half3)(second ? _Old2Bare.rgb : _Old1Bare.rgb), bare * (1.0 - 0.7 * damp));
                    endTint *= 1.0 - 0.35 * damp;
                }

                // the ragged edge of the bark: its high ridges reach further over the cut
                float ragged = depth - _BarkDepth * (0.5 + 1.4 * high);
                float edge = max(pixel, 0.0003);
                half onBark = 1.0 - saturate(ragged / edge + 0.5);
                half onInner = 1.0 - saturate((depth - _InnerDepth * (0.6 + 0.9 * high)) / edge + 0.5);
                half3 albedo = lerp(wood, bark * (half3)_InnerBarkTint.rgb, onInner);
                albedo = lerp(albedo, barkSkin, onBark);
                half smoothness = lerp(0.42, 0.14, onInner), occlusion = lerp(1.0, saturate(0.45 + 1.6 * high), onBark);

                // a sawn end is a photograph, fitted from its middle to the bark wherever that is
                float2 way = w.xz / max(rho, 1e-5);
                float2 endUV = 0.5 + 0.465 * way * (rho / max(rho + depth, 1e-4));
                endUV = float2(0.5 * endUV.x + (w.y > 0.0 ? 0.0 : 0.5), endUV.y);
                half3 photo = SAMPLE_TEXTURE2D(_EndMap, sampler_EndMap, endUV).rgb * endTint;
                half rim = 1.0 - saturate((depth - 0.004 * (0.6 + 0.8 * high)) / edge + 0.5);
                albedo = lerp(albedo, lerp(photo, bark * barkTint * 0.7, rim), sawn);
                smoothness = lerp(smoothness, 0.3, sawn);
                occlusion = lerp(occlusion, 1.0, sawn);

                float3 normal = Tilt(smooth_, dpx, dpy, ddx(barkUV), ddy(barkUV), barkMap);
                float3 torn = Tilt(normalize(lerp(smooth_, face, 0.8)), dpx, dpy, uvx, uvy, woodMap);
                normal = normalize(lerp(torn, normal, onInner));
                normal = normalize(lerp(normal, face, sawn));

                float2 crack = Crack(w, pixel, _Crack0A, _Crack0B, _Crack0C);
                crack = max(crack, Crack(w, pixel, _Crack1A, _Crack1B, _Crack1C));
                crack = max(crack, Crack(w, pixel, _Crack2A, _Crack2B, _Crack2C));
                crack = max(crack, Crack(w, pixel, _Crack3A, _Crack3B, _Crack3C));
                albedo = lerp(albedo, wood, crack.y * 0.4);
                albedo = lerp(albedo, half3(0.030, 0.016, 0.009), crack.x);
                occlusion *= 1.0 - 0.9 * crack.x;
                smoothness *= 1.0 - crack.x;

                InputData lighting = (InputData)0;
                lighting.positionWS = positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = normal;
                lighting.viewDirectionWS = view;
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                lighting.shadowCoord = float4(lighting.normalizedScreenSpaceUV, 0.0, 1.0);
            #else
                lighting.shadowCoord = TransformWorldToShadowCoord(positionWS);
            #endif
                lighting.fogCoord = InitializeInputDataFog(float4(positionWS, 1.0), input.fogAndLight.x);
                lighting.vertexLighting = input.fogAndLight.yzw;
                lighting.bakedGI = SampleSH(normal);
                lighting.shadowMask = half4(1.0, 1.0, 1.0, 1.0);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = smoothness;
                surface.occlusion = occlusion;
                surface.normalTS = half3(0.0, 0.0, 1.0);
                surface.alpha = 1.0;

                half4 color = UniversalFragmentPBR(lighting, surface);
                color.rgb = MixFog(color.rgb, lighting.fogCoord);
                return half4(color.rgb, 1.0);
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
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection, _LightPosition; // set by URP for the light being drawn

            float4 Vert(Attributes input) : SV_POSITION
            {
                float3 position = TransformObjectToWorld(input.positionOS.xyz), normal = TransformObjectToWorldNormal(input.normalOS.xyz);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 light = normalize(_LightPosition - position);
            #else
                float3 light = _LightDirection;
            #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(position, normal, light)));
            }

            half4 Frag() : SV_Target { return 0; }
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
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(Attributes input) : SV_POSITION { return TransformObjectToHClip(input.positionOS.xyz); }
            half Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }

        // For ambient occlusion on PC.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS.xyz);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target { return half4(NormalizeNormalPerPixel(input.normalWS), 0.0); }
            ENDHLSL
        }
    }
    Fallback Off
}
