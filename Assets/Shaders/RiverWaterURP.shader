Shader "Custom/URP/RiverWaterURP"
{
    Properties
    {
        _ShallowColor("Shallow Water Color", Color) = (0.24, 0.56, 0.54, 0.68)
        _DeepColor("Deep Water Color", Color) = (0.09, 0.27, 0.34, 0.90)
        _FoamColor("Shoreline Foam Color", Color) = (0.86, 0.92, 0.90, 0.80)
        _FlowSpeed("Flow Speed", Float) = 0.55
        _WaveScale("Ripple Scale", Float) = 0.42
        _WaveStrength("Ripple Normal Strength", Range(0, 1)) = 0.28
        _SpecularPower("Sun Specular Power", Range(8, 256)) = 72
        _SpecularIntensity("Sun Specular Intensity", Range(0, 2)) = 0.75
        _FoamWidth("Bank Foam Width (UV)", Range(0.02, 0.35)) = 0.14
        _FresnelStrength("Sky Fresnel Strength", Range(0, 1)) = 0.45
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
                float2 uv         : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _FlowSpeed;
                float _WaveScale;
                float _WaveStrength;
                float _SpecularPower;
                float _SpecularIntensity;
                float _FoamWidth;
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
                // Two cross-flowing noise layers drifting downstream (-Z).
                float2 uvA = worldXZ * _WaveScale + float2(t * 0.12, t * _FlowSpeed);
                float2 uvB = worldXZ * (_WaveScale * 1.75) + float2(-t * 0.16, t * _FlowSpeed * 1.35);
                float nA = ValueNoise(uvA);
                float nB = ValueNoise(uvB);
                return nA * 0.6 + nB * 0.4;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Subtle vertical surface bobbing along the stream.
                float t = _Time.y;
                float bob = sin(posWS.z * 0.65 + t * 1.8) * cos(posWS.x * 0.85 - t * 1.2) * 0.025;
                posWS.y += bob;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float2 xz = IN.positionWS.xz;

                // Finite-difference ripple normal in world space.
                float eps = 0.18;
                float hC = RippleHeight(xz, t);
                float hX = RippleHeight(xz + float2(eps, 0.0), t);
                float hZ = RippleHeight(xz + float2(0.0, eps), t);

                float3 normalWS = normalize(float3(
                    (hC - hX) * _WaveStrength * 6.0,
                    1.0,
                    (hC - hZ) * _WaveStrength * 6.0
                ));

                // UV.x runs 0 -> 1 across river width (0 & 1 = banks, 0.5 = deep channel center).
                float edgeDist = min(IN.uv.x, 1.0 - IN.uv.x) * 2.0; // 0 at banks, 1 at center
                float depthFactor = smoothstep(0.08, 0.72, edgeDist);

                half4 waterBase = lerp(_ShallowColor, _DeepColor, depthFactor);

                // Subtle animated shimmer bands in the current.
                half currentHighlight = smoothstep(0.55, 0.82, hC) * 0.08;
                half3 albedo = waterBase.rgb + currentHighlight;

                // Soft organic shoreline foam near the banks (edgeDist near 0.._FoamWidth).
                float foamNoise = ValueNoise(xz * 0.75 + float2(0.0, t * _FlowSpeed * 0.6));
                float foamMask = (1.0 - smoothstep(0.02, _FoamWidth, edgeDist)) * smoothstep(0.32, 0.68, foamNoise);
                // Soft edge alpha fade right where water tucks under terrain banks.
                float bankFade = smoothstep(0.0, 0.09, edgeDist);

                // Lighting from URP Main Light + sky ambient reflection.
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);
                float3 viewDir = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float3 halfDir = normalize(lightDir + viewDir);

                half ndl = saturate(dot(normalWS, lightDir));
                half3 diffuseLight = mainLight.color * (0.45 + 0.55 * ndl) + SampleSH(normalWS) * 0.65;

                // Sun specular sparkle on ripples.
                half spec = pow(saturate(dot(normalWS, halfDir)), _SpecularPower) * _SpecularIntensity;
                half3 specColor = mainLight.color * spec;

                // Grazing-angle sky Fresnel tint.
                half fresnel = pow(1.0 - saturate(dot(normalWS, viewDir)), 3.0) * _FresnelStrength;
                half3 skyTint = SampleSH(reflect(-viewDir, normalWS)) * 1.15;

                half3 litWater = albedo * diffuseLight;
                litWater = lerp(litWater, skyTint, fresnel);
                litWater += specColor;

                half3 finalRGB = lerp(litWater, _FoamColor.rgb * diffuseLight, foamMask * _FoamColor.a);
                half finalAlpha = saturate(lerp(waterBase.a, 0.96, fresnel * 0.6 + foamMask * 0.45)) * bankFade;

                finalRGB = MixFog(finalRGB, IN.fogFactor);
                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
