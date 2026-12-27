Shader "Custom/URP/GroundAntiTile"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.62, 0.78, 0.50, 1)
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0, 2)) = 0.3
        _Smoothness("Smoothness", Range(0, 1)) = 0.1
        _Metallic("Metallic", Range(0, 1)) = 0.0

        [Header(Anti Tiling Dual Sample)]
        _SecondaryScale("Secondary UV Scale Ratio", Range(0.15, 0.95)) = 0.43
        _SecondaryRotation("Secondary UV Rotation (Deg)", Range(0, 180)) = 37.0
        _BlendNoiseScale("Layer Blend Noise Scale", Range(0.01, 0.3)) = 0.06

        [Header(World Space Macro Variation)]
        _MacroNoiseScale("Macro Tint Noise Scale", Range(0.01, 0.2)) = 0.045
        _MacroVariationStrength("Macro Variation Strength", Range(0, 0.5)) = 0.20
        _MacroTintA("Meadow Cool Tint", Color) = (0.86, 0.96, 0.80, 1)
        _MacroTintB("Meadow Warm Tint", Color) = (1.04, 1.02, 0.86, 1)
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
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float4 tangentWS   : TEXCOORD2;
                float2 uv          : TEXCOORD3;
                float  fogFactor   : TEXCOORD4;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                half   _Smoothness;
                half   _Metallic;
                float  _SecondaryScale;
                float  _SecondaryRotation;
                float  _BlendNoiseScale;
                float  _MacroNoiseScale;
                half   _MacroVariationStrength;
                half4  _MacroTintA;
                half4  _MacroTintB;
            CBUFFER_END

            // Smooth 2D value noise in world-space XZ to break up repetition cleanly.
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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

            float Fbm2(float2 p)
            {
                float n = ValueNoise2D(p) * 0.65;
                n += ValueNoise2D(p * 2.13 + float2(17.4, 9.2)) * 0.35;
                return n;
            }

            float2 RotateUV(float2 uv, float cosA, float sinA)
            {
                return float2(uv.x * cosA - uv.y * sinA, uv.x * sinA + uv.y * cosA);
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
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Layer A: primary tiled UV.
                float2 uvA = IN.uv;

                // Layer B: rotated + irrational scale ratio so repeating grid features never align.
                float rad = radians(_SecondaryRotation);
                float cosA = cos(rad);
                float sinA = sin(rad);
                float2 uvB = RotateUV(IN.uv * _SecondaryScale, cosA, sinA) + float2(0.37, 0.71);

                // Low-frequency world-space blend mask between Layer A and Layer B.
                float layerNoise = Fbm2(IN.positionWS.xz * _BlendNoiseScale);
                half layerBlend = smoothstep(0.22, 0.78, layerNoise);

                // Dual-sample Albedo.
                half3 albedoA = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvA).rgb;
                half3 albedoB = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvB).rgb;
                half3 blendedAlbedo = lerp(albedoA, albedoB, layerBlend);

                // Subtle low-frequency world-space meadow tint variation across the 100x100 valley.
                float macroNoise = Fbm2(IN.positionWS.xz * _MacroNoiseScale + float2(31.7, 54.1));
                half3 macroTint = lerp(_MacroTintA.rgb, _MacroTintB.rgb, smoothstep(0.2, 0.8, macroNoise));
                half3 tintedMacro = lerp(half3(1.0, 1.0, 1.0), macroTint, _MacroVariationStrength);

                half3 finalAlbedo = blendedAlbedo * _BaseColor.rgb * tintedMacro;

                // Dual-sample Normal Map (counter-rotate Layer B tangent normal XY to match UV rotation).
                half3 normalA = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvA), _BumpScale);
                half3 normalB = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvB), _BumpScale);
                normalB.xy = RotateUV(normalB.xy, cosA, -sinA);
                half3 finalNormalTS = normalize(lerp(normalA, normalB, layerBlend));

                // Transform tangent-space normal to world space.
                float3 N = normalize(IN.normalWS);
                float3 T = normalize(IN.tangentWS.xyz);
                float3 B = normalize(cross(N, T) * IN.tangentWS.w);
                float3 normalWS = normalize(finalNormalTS.x * T + finalNormalTS.y * B + finalNormalTS.z * N);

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
                surfaceData.normalTS = finalNormalTS;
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
