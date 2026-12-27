Shader "Custom/URP/GrassWindURP"
{
    Properties
    {
        _RootColor("Root Color", Color) = (0.17, 0.28, 0.13, 1)
        _TipColor("Tip Color", Color) = (0.45, 0.58, 0.25, 1)
        _BendAmplitude("Wind Bend Amplitude", Range(0, 1.5)) = 0.42
        _WaveScale("Flutter Wave Scale", Range(0.05, 2.0)) = 0.32
        _GustWaveScale("Rolling Gust Wave Scale", Range(0.02, 0.5)) = 0.11
        _ColorVariation("World Color Variation", Range(0, 0.4)) = 0.16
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

            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile_instancing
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
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                float  gustAmount : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Global properties driven by WindManager.cs
            float4 _GlobalWindParams; // xy = normalized XZ dir, z = windStrength, w = gustStrength
            float  _GlobalWindTime;
            float4 _GlobalWindGust;   // x = gustFrequency, y = windSpeed

            CBUFFER_START(UnityPerMaterial)
                half4 _RootColor;
                half4 _TipColor;
                float _BendAmplitude;
                float _WaveScale;
                float _GustWaveScale;
                half  _ColorVariation;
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

                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), u.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), u.x),
                    u.y
                );
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 rootWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));

                // Anchor roots (uv.y == 0) firmly to the ground; tips bend quadratically.
                float h = saturate(IN.uv.y);
                float bendMask = h * h;

                float2 windDir = _GlobalWindParams.xy;
                if (dot(windDir, windDir) < 0.0001)
                {
                    windDir = float2(1.0, 0.35);
                }
                windDir = normalize(windDir);

                float windStrength = _GlobalWindParams.z;
                float gustStrength = _GlobalWindParams.w;
                float gustFreq = max(0.05, _GlobalWindGust.x);

                float alongWind = dot(rootWS.xz, windDir);
                float acrossWind = dot(rootWS.xz, float2(-windDir.y, windDir.x));

                // Fine local flutter + broad rolling gust wave sweeping across the clearing.
                float flutter = sin(alongWind * _WaveScale - _GlobalWindTime * 2.2 + acrossWind * 0.45);
                float gustPhase = alongWind * _GustWaveScale - _GlobalWindTime * gustFreq * 1.45
                                + sin(acrossWind * 0.09) * 1.6;
                float gustWave = sin(gustPhase) * 0.5 + 0.5;
                gustWave = gustWave * gustWave;

                float swayAmount = (flutter * 0.55 * windStrength + (0.35 * windStrength + gustWave * gustStrength))
                                   * _BendAmplitude * bendMask;

                // Slight cross-breeze sway so tufts don't move purely on 1 axis.
                float2 perpDir = float2(-windDir.y, windDir.x);
                float crossSway = cos(alongWind * _WaveScale * 1.3 - _GlobalWindTime * 1.7 + acrossWind * 0.6)
                                  * windStrength * 0.14 * _BendAmplitude * bendMask;

                positionWS.xz += windDir * swayAmount + perpDir * crossSway;
                positionWS.y -= abs(swayAmount) * 0.24 * h;

                OUT.positionWS = positionWS;
                OUT.positionCS = TransformWorldToHClip(positionWS);

                // Bias grass normals mostly upward for soft, cohesive RTS lighting from all camera angles.
                float3 worldNorm = TransformObjectToWorldNormal(IN.normalOS);
                OUT.normalWS = normalize(lerp(worldNorm, float3(0.0, 1.0, 0.0), 0.78));

                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                OUT.gustAmount = gustWave * bendMask;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float h = saturate(IN.uv.y);
                half3 baseCol = lerp(_RootColor.rgb, _TipColor.rgb, h);

                // Subtle world-space patch tint + bright sheen when rolling gusts catch blade tips.
                float patchNoise = ValueNoise2D(IN.positionWS.xz * 0.075);
                half variation = lerp(1.0 - _ColorVariation, 1.0 + _ColorVariation, patchNoise);
                baseCol *= variation;
                baseCol += half3(0.05, 0.06, 0.02) * saturate(IN.gustAmount);

                float3 normalWS = normalize(IN.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);

                // Main directional light with soft shadow reception.
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(normalWS, mainLight.direction) * 0.65 + 0.35);
                half shadow = lerp(0.55, 1.0, mainLight.shadowAttenuation);
                half3 lighting = mainLight.color * (ndotl * shadow * mainLight.distanceAttenuation);

                // Ambient sky/ground GI.
                lighting += SampleSH(normalWS) * 0.85;

                // Additional lights (e.g., cozy warm Campfire Point Light).
                #ifdef _ADDITIONAL_LIGHTS
                    InputData inputData = (InputData)0;
                    inputData.positionWS = IN.positionWS;
                    inputData.normalWS = normalWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, IN.positionWS);
                        half addNdotL = saturate(dot(normalWS, addLight.direction) * 0.5 + 0.5);
                        lighting += addLight.color * (addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation);
                    LIGHT_LOOP_END
                #endif

                // Subtle root ambient occlusion so tufts ground nicely into the terrain.
                half rootAO = lerp(0.68, 1.0, h);
                half3 finalColor = baseCol * lighting * rootAO;
                finalColor = MixFog(finalColor, IN.fogFactor);

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthOnlyVertex(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthOnlyFragment(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
