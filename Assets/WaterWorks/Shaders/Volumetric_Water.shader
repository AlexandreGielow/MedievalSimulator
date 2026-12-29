Shader "GapperGames/Volumetric_Water"
{
    Properties
    {
        _MainTex("Main Texture", 2D) = "white" {}
        [HDR] Albedo("Albedo", Color) = (0.18, 0.35, 0.42, 1)
        density("Density", Range(0, 1)) = 0.5
        pos("Position", Vector) = (0, 0, 0, 0)
        bounds("Bounds", Vector) = (5, 5, 5, 0)
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "WaterVolumePass"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 Albedo;
                float density;
                float4 pos;
                float4 bounds;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);

                // Apply subtle underwater tint only when camera is actually below water plane.
                float waterTopY = pos.y + bounds.y * 0.5;
                if (_WorldSpaceCameraPos.y < waterTopY)
                {
                    float submerge = saturate((waterTopY - _WorldSpaceCameraPos.y) * 0.35) * saturate(density);
                    col.rgb = lerp(col.rgb, Albedo.rgb, submerge * 0.65);
                }

                return col;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
