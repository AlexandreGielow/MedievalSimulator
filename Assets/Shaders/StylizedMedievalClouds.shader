Shader "MedievalSimulator/StylizedMedievalClouds"
{
    Properties
    {
        _CloudColor ("Cloud Sunlit Color", Color) = (1.0, 0.985, 0.95, 1.0)
        _ShadowColor ("Cloud Underside Color", Color) = (0.76, 0.80, 0.86, 1.0)
        _CloudScale ("Cloud Scale", Range(0.5, 8.0)) = 2.6
        _CloudDensity ("Cloud Density", Range(0.1, 0.9)) = 0.48
        _CloudSoftness ("Edge Softness", Range(0.05, 0.5)) = 0.22
        _CloudOpacity ("Cloud Opacity", Range(0.0, 1.0)) = 0.82
        _WindOffset ("Wind Offset (XY)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-100"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "StylizedClouds"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 localDir : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CloudColor;
                half4 _ShadowColor;
                float _CloudScale;
                float _CloudDensity;
                float _CloudSoftness;
                float _CloudOpacity;
                float4 _WindOffset;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Lightweight 3-octave FBM for soft stylized medieval cloud puffs
            float fbmClouds(float2 p)
            {
                float v = 0.0;
                float amp = 0.55;
                v += amp * valueNoise(p);
                p = p * 2.03 + float2(17.1, 31.7);
                amp *= 0.5;
                v += amp * valueNoise(p);
                p = p * 2.01 + float2(43.2, 11.4);
                amp *= 0.5;
                v += amp * valueNoise(p);
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.localDir = normalize(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.localDir);
                float elev = saturate(dir.y);

                // Project dome onto a gently curved sky plane so clouds stay evenly proportioned overhead
                float2 skyUV = (dir.xz / (elev + 0.32)) * _CloudScale;

                float n1 = fbmClouds(skyUV + _WindOffset.xy);
                float n2 = fbmClouds(skyUV * 1.45 - _WindOffset.xy * 0.45 + float2(5.2, 9.8));
                float cloudField = n1 * 0.68 + n2 * 0.32;

                float threshold = 1.0 - _CloudDensity;
                float mask = smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, cloudField);

                // Subtle sunlit-top vs shaded-underside stylized painterly shading
                float shade = saturate((cloudField - threshold) * 2.2);
                half3 col = lerp(_ShadowColor.rgb, _CloudColor.rgb, smoothstep(0.0, 0.85, shade));

                // Smooth horizon fade so clouds blend seamlessly into atmospheric sky/fog
                float horizonFade = smoothstep(0.04, 0.30, elev);
                half alpha = (half)(mask * horizonFade * _CloudOpacity);

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
