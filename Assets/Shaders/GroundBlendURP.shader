Shader "Custom/URP/GroundBlendURP"
{
    Properties
    {
        [Header(Layer A Grass)]
        _GrassMap("Grass Albedo", 2D) = "white" {}
        [Normal] _GrassNormal("Grass Normal", 2D) = "bump" {}
        _GrassTiling("Grass Tiling (XY)", Vector) = (10, 10, 0, 0)
        _GrassNormalScale("Grass Normal Scale", Range(0, 2)) = 0.3
        _GrassTint("Grass Tint", Color) = (0.66, 0.80, 0.52, 1)

        [Header(Layer B Forest Floor)]
        _RockMap("Forest Rock Albedo", 2D) = "white" {}
        [Normal] _RockNormal("Forest Rock Normal", 2D) = "bump" {}
        _RockTiling("Forest Rock Tiling (XY)", Vector) = (12, 12, 0, 0)
        _RockNormalScale("Forest Rock Normal Scale", Range(0, 2)) = 0.4
        _RockTint("Forest Rock Tint", Color) = (0.90, 0.88, 0.82, 1)

        [Header(World Space Noise Blend)]
        _BlendThreshold("Blend Threshold", Range(0, 1)) = 0.78
        _BlendSoftness("Blend Softness", Range(0.01, 0.5)) = 0.15
        _NoiseScale("Noise Scale", Float) = 0.06

        [Header(Surface)]
        _Smoothness("Smoothness", Range(0, 1)) = 0.1
        _Metallic("Metallic", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            TEXTURE2D(_GrassMap);
            SAMPLER(sampler_GrassMap);
            TEXTURE2D(_GrassNormal);
            SAMPLER(sampler_GrassNormal);

            TEXTURE2D(_RockMap);
            SAMPLER(sampler_RockMap);
            TEXTURE2D(_RockNormal);
            SAMPLER(sampler_RockNormal);

            CBUFFER_START(UnityPerMaterial)
                float4 _GrassTiling;
                half   _GrassNormalScale;
                half4  _GrassTint;

                float4 _RockTiling;
                half   _RockNormalScale;
                half4  _RockTint;

                float  _BlendThreshold;
                float  _BlendSoftness;
                float  _NoiseScale;

                half   _Smoothness;
                half   _Metallic;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float OrganicNoise(float2 p)
            {
                float n = ValueNoise2D(p) * 0.68;
                n += ValueNoise2D(p * 2.17 + float2(19.3, 7.1)) * 0.32;
                // Expand contrast slightly so [0..1] threshold spans the full range cleanly.
                return saturate((n - 0.5) * 1.48 + 0.5);
            }

            float2 Rotate2D(float2 v, float cosA, float sinA)
            {
                return float2(v.x * cosA - v.y * sinA, v.x * sinA + v.y * cosA);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.tangentWS = float4(normInputs.tangentWS, IN.tangentOS.w);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Layer A (Grass): standard tiling + subtle rotated anti-tile secondary mix.
                float2 grassUV = IN.uv * _GrassTiling.xy;
                float cosG = 0.7986355; // ~37 deg
                float sinG = 0.6018150;
                float2 grassUV2 = Rotate2D(grassUV * 0.47, cosG, sinG) + float2(0.37, 0.71);
                half grassSubBlend = smoothstep(0.25, 0.75, ValueNoise2D(IN.positionWS.xz * 0.085 + float2(5.2, 13.7)));

                half3 grassAlbedoA = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, grassUV).rgb;
                half3 grassAlbedoB = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, grassUV2).rgb;
                half3 grassAlbedo = lerp(grassAlbedoA, grassAlbedoB, grassSubBlend) * _GrassTint.rgb;

                half3 grassNormA = UnpackNormalScale(SAMPLE_TEXTURE2D(_GrassNormal, sampler_GrassNormal, grassUV), _GrassNormalScale);
                half3 grassNormB = UnpackNormalScale(SAMPLE_TEXTURE2D(_GrassNormal, sampler_GrassNormal, grassUV2), _GrassNormalScale);
                grassNormB.xy = Rotate2D(grassNormB.xy, cosG, -sinG);
                half3 grassNormalTS = normalize(lerp(grassNormA, grassNormB, grassSubBlend));

                // Layer B (Forest Floor / Rocky): rotated slightly (~23 deg) relative to grass so grids never align.
                float cosR = 0.9205049;
                float sinR = 0.3907311;
                float2 rockUV = Rotate2D(IN.uv * _RockTiling.xy, cosR, sinR) + float2(0.19, 0.63);

                half3 rockAlbedo = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, rockUV).rgb * _RockTint.rgb;
                half3 rockNormalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, rockUV), _RockNormalScale);
                rockNormalTS.xy = Rotate2D(rockNormalTS.xy, cosR, -sinR);

                // World-space XZ noise blend factor (~80% Grass / ~20% Forest Floor at 0.78 threshold).
                float blendNoise = OrganicNoise(IN.positionWS.xz * _NoiseScale);
                float edgeMin = saturate(_BlendThreshold - _BlendSoftness);
                float edgeMax = saturate(_BlendThreshold + _BlendSoftness);
                half rockFactor = smoothstep(edgeMin, max(edgeMin + 0.001, edgeMax), blendNoise);

                // Blend Albedo & Normal maps smoothly.
                half3 blendedAlbedo = lerp(grassAlbedo, rockAlbedo, rockFactor);
                half3 blendedNormalTS = normalize(lerp(grassNormalTS, rockNormalTS, rockFactor));

                // Subtle large-scale brightness variation (0.90 to 1.10) across world-space XZ.
                float macroNoise = ValueNoise2D(IN.positionWS.xz * 0.035 + float2(41.2, 23.8));
                half macroBrightness = lerp(0.90, 1.10, macroNoise);
                half3 finalAlbedo = blendedAlbedo * macroBrightness;

                // Transform tangent-space normal to world space.
                float3 N = normalize(IN.normalWS);
                float3 T = normalize(IN.tangentWS.xyz);
                float3 B = normalize(cross(N, T) * IN.tangentWS.w);
                float3 normalWS = normalize(blendedNormalTS.x * T + blendedNormalTS.y * B + blendedNormalTS.z * N);

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogFactor;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = finalAlbedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = blendedNormalTS;
                surfaceData.occlusion = 1.0;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthOnlyFragment(Varyings IN) : SV_Target
            {
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
