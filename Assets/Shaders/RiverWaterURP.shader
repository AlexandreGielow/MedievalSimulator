Shader "Custom/URP/RiverWaterURP"
{
    Properties
    {
        _ShallowColor("Shallow Water Color", Color) = (0.14, 0.36, 0.34, 0.82)
        _DeepColor("Deep Water Color", Color) = (0.04, 0.16, 0.23, 0.97)
        _FoamColor("Shoreline Foam Color", Color) = (0.86, 0.92, 0.90, 0.72)
        _DepthFadeDistance("Depth Fade Distance (m)", Range(0.2, 6.0)) = 1.65
        _ShoreFoamDepth("Shore Foam Depth (m)", Range(0.05, 1.2)) = 0.30
        _FlowSpeed("Downstream Flow Speed", Float) = 1.35
        _StreakStrength("Current Flow Streak Strength", Range(0, 0.6)) = 0.24
        _WaveScale("Ripple Scale", Float) = 0.52
        _WaveStrength("Ripple Normal Strength", Range(0, 1)) = 0.34
        _SpecularPower("Sun Specular Power", Range(8, 256)) = 96
        _SpecularIntensity("Sun Specular Intensity", Range(0, 2)) = 0.85
        _FresnelStrength("Sky Reflection Strength", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "RiverWaterForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _DepthFadeDistance;
                float _ShoreFoamDepth;
                float _FlowSpeed;
                float _StreakStrength;
                float _WaveScale;
                float _WaveStrength;
                float _SpecularPower;
                float _SpecularIntensity;
                float _FresnelStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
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

            float RippleHeight(float2 worldXZ, float t)
            {
                // Dual-layer flowing ripples drifting downstream (+Z -> -Z).
                float2 uvA = worldXZ * _WaveScale + float2(sin(t * 0.25) * 0.15, t * _FlowSpeed);
                float2 uvB = worldXZ * (_WaveScale * 1.85) + float2(-t * 0.14, t * _FlowSpeed * 1.45);
                float nA = ValueNoise(uvA);
                float nB = ValueNoise(uvB);
                return nA * 0.62 + nB * 0.38;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Gentle surface undulation along the flowing water.
                float t = _Time.y;
                float bob = sin(posWS.z * 0.6 + t * (1.2 + _FlowSpeed)) * cos(posWS.x * 0.8 - t * 0.9) * 0.018;
                posWS.y += bob;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float2 xz = IN.positionWS.xz;

                // Real scene depth from URP _CameraDepthTexture for smooth shallow-to-deep transition & shore foam.
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = IN.screenPos.w;
                float waterDepth = max(0.0, sceneEyeDepth - surfaceEyeDepth);

                float depthT = saturate(waterDepth / max(0.1, _DepthFadeDistance));
                half4 waterBase = lerp(_ShallowColor, _DeepColor, smoothstep(0.0, 1.0, depthT));

                // Finite-difference flowing ripple normal in world space.
                float eps = 0.16;
                float hC = RippleHeight(xz, t);
                float hX = RippleHeight(xz + float2(eps, 0.0), t);
                float hZ = RippleHeight(xz + float2(0.0, eps), t);

                float3 normalWS = normalize(float3(
                    (hC - hX) * _WaveStrength * 6.5,
                    1.0,
                    (hC - hZ) * _WaveStrength * 6.5
                ));

                // Elongated downstream current streaks so the river visibly flows.
                float2 streakUV1 = float2(xz.x * 1.15, xz.y * 0.24 + t * _FlowSpeed * 1.65);
                float2 streakUV2 = float2(xz.x * 1.85 + 3.7, xz.y * 0.36 + t * _FlowSpeed * 2.15);
                float streakNoise = ValueNoise(streakUV1) * 0.65 + ValueNoise(streakUV2) * 0.35;
                float streakMask = smoothstep(0.60, 0.86, streakNoise) * _StreakStrength * smoothstep(0.15, 0.65, depthT);

                // Soft feathered shoreline foam right where water meets the pebble banks.
                float foamNoise = ValueNoise(xz * 0.85 + float2(0.0, t * _FlowSpeed * 0.8));
                float shoreMask = (1.0 - smoothstep(0.02, max(0.05, _ShoreFoamDepth), waterDepth));
                float foamMask = saturate(shoreMask * smoothstep(0.28, 0.72, foamNoise + 0.18));

                // Soft edge alpha feather only in the shallowest 10cm where water meets pebbles.
                float edgeAlpha = smoothstep(0.0, 0.12, waterDepth);

                // Main directional light + real Skybox/ReflectionProbe reflection.
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);
                float3 viewDir = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float3 halfDir = normalize(lightDir + viewDir);
                float3 reflectDir = reflect(-viewDir, normalWS);

                half ndl = saturate(dot(normalWS, lightDir));
                half3 diffuseLight = mainLight.color * (0.48 + 0.52 * ndl) + SampleSH(normalWS) * 0.55;

                // Sample skybox / reflection probe cubemap cleanly.
                half4 encodedEnv = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflectDir, 1.5);
                half3 skyReflect = DecodeHDREnvironment(encodedEnv, unity_SpecCube0_HDR);

                half spec = pow(saturate(dot(normalWS, halfDir)), _SpecularPower) * _SpecularIntensity;
                half3 specColor = mainLight.color * spec;

                half fresnel = pow(1.0 - saturate(dot(normalWS, viewDir)), 3.2) * _FresnelStrength;

                half3 albedo = waterBase.rgb + streakMask * half3(0.45, 0.55, 0.58);
                half3 litWater = albedo * diffuseLight;
                litWater = lerp(litWater, skyReflect, fresnel);
                litWater += specColor;

                half3 finalRGB = lerp(litWater, _FoamColor.rgb * diffuseLight, foamMask * _FoamColor.a);
                half finalAlpha = saturate(lerp(waterBase.a, 0.98, fresnel * 0.55 + foamMask * 0.5 + streakMask * 0.35)) * edgeAlpha;

                finalRGB = MixFog(finalRGB, IN.fogFactor);
                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
