// Made with Amplify Shader Editor v1.9.8.1
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "Custom/BeechForest/TreeTrunk_BuiltIn"
{
	Properties
	{
		[Header(BASE COLOR)]_ColorBlend1("Color Blend", Color) = (1,1,1,0)
		[NoScaleOffset]_BaseColorMap("Base Color Map", 2D) = "white" {}
		_Brightness1("Brightness", Range( 0 , 2)) = 1
		[Header(NORMAL)][NoScaleOffset][Normal]_NormalMap("Normal Map", 2D) = "white" {}
		_NormalStrength("Normal Strength", Range( 0 , 2)) = 1
		[Header(METALLIC AO SMOOTHNESS)][NoScaleOffset]_MetallicRAOGSmoothnessA("Metallic(R) AO(G) Smoothness(A)", 2D) = "white" {}
		_MetallicStrength1("Metallic Strength", Range( 0 , 1)) = 0.5
		_OcclusionStrengthAO1("Occlusion Strength", Range( 0 , 2)) = 1
		_SmoothnessStrength1("Smoothness Strength", Range( 0 , 1)) = 0.5
		[Header(MASK)][NoScaleOffset]_MaskSeam("Mask(Seam)", 2D) = "white" {}
		[NoScaleOffset]_MaskDetail("Mask(Detail)", 2D) = "white" {}
		[NoScaleOffset]_DetailBaseColorMap("Detail Base Color Map", 2D) = "white" {}
		[NoScaleOffset][Normal]_DetailNormalMap("Detail Normal Map", 2D) = "white" {}
		_NormalStrength1("Detail Normal Strength", Range( 0 , 2)) = 1
		[NoScaleOffset]_DetailMetallicRAOGSmoothnessA("Detail Metallic(R) AO(G) Smoothness(A)", 2D) = "white" {}
		[Header(WET (SMOOTHNESS OVERLAY))]_WetPosition("Wet Position", Float) = 0
		_WetStrength("Wet Strength", Range( 0 , 1)) = 0
		_WetDarker("Wet Darker", Range( 0 , 1)) = 0
		[HideInInspector] _texcoord3( "", 2D ) = "white" {}
		[HideInInspector] _texcoord4( "", 2D ) = "white" {}
		[HideInInspector] _texcoord( "", 2D ) = "white" {}
		[HideInInspector] __dirty( "", Int ) = 1
	}

	SubShader
	{
		Tags{ "RenderType" = "Opaque"  "Queue" = "Geometry+0" }
		Cull Back
		CGPROGRAM
		#include "UnityStandardUtils.cginc"
		#pragma target 3.0
		#define ASE_VERSION 19801
		#pragma surface surf Standard keepalpha addshadow fullforwardshadows 
		struct Input
		{
			float2 uv4_texcoord4;
			float2 uv3_texcoord3;
			float2 uv_texcoord;
			float3 worldPos;
		};

		uniform sampler2D _DetailNormalMap;
		uniform float _NormalStrength1;
		uniform sampler2D _NormalMap;
		uniform float _NormalStrength;
		uniform sampler2D _MaskSeam;
		uniform sampler2D _MaskDetail;
		uniform half _OcclusionStrengthAO1;
		uniform half4 _ColorBlend1;
		uniform sampler2D _DetailBaseColorMap;
		uniform sampler2D _BaseColorMap;
		uniform half _Brightness1;
		uniform sampler2D _DetailMetallicRAOGSmoothnessA;
		uniform sampler2D _MetallicRAOGSmoothnessA;
		uniform float _WetDarker;
		uniform float _WetPosition;
		uniform float _WetStrength;
		uniform float _MetallicStrength1;
		uniform half _SmoothnessStrength1;

		void surf( Input i , inout SurfaceOutputStandard o )
		{
			float4 tex2DNode26 = tex2D( _MaskSeam, i.uv3_texcoord3 );
			float3 lerpResult34 = lerp( UnpackScaleNormal( tex2D( _NormalMap, i.uv3_texcoord3 ), _NormalStrength ) , UnpackScaleNormal( tex2D( _NormalMap, i.uv_texcoord ), _NormalStrength ) , tex2DNode26.rgb);
			float4 tex2DNode42 = tex2D( _MaskDetail, i.uv4_texcoord4 );
			float3 lerpResult44 = lerp( UnpackScaleNormal( tex2D( _DetailNormalMap, i.uv4_texcoord4 ), _NormalStrength1 ) , lerpResult34 , tex2DNode42.rgb);
			o.Normal = lerpResult44;
			float4 lerpResult25 = lerp( tex2D( _BaseColorMap, i.uv3_texcoord3 ) , tex2D( _BaseColorMap, i.uv_texcoord ) , tex2DNode26);
			float4 lerpResult43 = lerp( tex2D( _DetailBaseColorMap, i.uv4_texcoord4 ) , lerpResult25 , tex2DNode42);
			float4 temp_output_4_0 = ( float4( (_ColorBlend1).rgb , 0.0 ) * lerpResult43 * _Brightness1 );
			float4 tex2DNode52 = tex2D( _DetailMetallicRAOGSmoothnessA, i.uv4_texcoord4 );
			float4 tex2DNode29 = tex2D( _MetallicRAOGSmoothnessA, i.uv3_texcoord3 );
			float4 tex2DNode28 = tex2D( _MetallicRAOGSmoothnessA, i.uv_texcoord );
			float lerpResult30 = lerp( tex2DNode29.g , tex2DNode28.g , tex2DNode26.r);
			float lerpResult47 = lerp( tex2DNode52.g , lerpResult30 , tex2DNode42.r);
			float4 lerpResult6 = lerp( ( ( 1.0 - _OcclusionStrengthAO1 ) * temp_output_4_0 ) , temp_output_4_0 , lerpResult47);
			float3 ase_positionWS = i.worldPos;
			float3 ase_objectPosition = UNITY_MATRIX_M._m03_m13_m23;
			float Wet_Alpha79 = ( ( 1.0 - pow( saturate( ( ( ase_positionWS.y + -ase_objectPosition.y ) + ( 1.0 - _WetPosition ) ) ) , (0.0 + (2.77 - 0.0) * (1.0 - 0.0) / (1.0 - 0.0)) ) ) * _WetStrength );
			float4 lerpResult89 = lerp( lerpResult6 , ( _WetDarker * lerpResult6 ) , Wet_Alpha79);
			o.Albedo = lerpResult89.rgb;
			float lerpResult38 = lerp( tex2DNode29.r , tex2DNode28.r , tex2DNode26.r);
			float lerpResult45 = lerp( tex2DNode52.r , lerpResult38 , tex2DNode42.r);
			o.Metallic = ( _MetallicStrength1 * (lerpResult45).xxx ).x;
			float lerpResult39 = lerp( tex2DNode29.a , tex2DNode28.a , tex2DNode26.r);
			float lerpResult46 = lerp( tex2DNode52.a , lerpResult39 , tex2DNode42.r);
			o.Smoothness = ( ( _SmoothnessStrength1 * lerpResult46 ) + Wet_Alpha79 );
			o.Alpha = 1;
		}

		ENDCG
	}
	Fallback "Diffuse"
	// CustomEditor "AmplifyShaderEditor.MaterialInspector"
}
/*ASEBEGIN
Version=19801
Node;AmplifyShaderEditor.ObjectPositionNode;83;-3056,-2272;Inherit;False;0;4;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3
Node;AmplifyShaderEditor.NegateNode;82;-2800,-2304;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.WorldPosInputsNode;84;-3088,-2496;Inherit;True;0;4;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3
Node;AmplifyShaderEditor.RangedFloatNode;72;-2896,-2096;Inherit;False;Property;_WetPosition;Wet Position;15;1;[Header];Create;True;1;WET (SMOOTHNESS OVERLAY);0;0;False;0;False;0;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.OneMinusNode;73;-2640,-2096;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleAddOpNode;81;-2608,-2448;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.TexCoordVertexDataNode;18;-3616,320;Inherit;False;0;2;0;5;FLOAT2;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.TexCoordVertexDataNode;24;-3680,128;Inherit;False;2;2;0;5;FLOAT2;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.TexturePropertyNode;22;-4064,-768;Inherit;True;Property;_BaseColorMap;Base Color Map;1;1;[NoScaleOffset];Create;True;0;0;0;False;0;False;None;96a349b9fc2208e4da0d6447e84dfb25;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.SimpleAddOpNode;74;-2453.234,-2233.552;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;86;-2416,-1936;Inherit;False;Constant;_Float0;Float 0;19;0;Create;True;0;0;0;False;0;False;2.77;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;23;-3104,-928;Inherit;True;Property;_TextureSample1;Texture Sample 1;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;21;-3104,-720;Inherit;True;Property;_TextureSample0;Texture Sample 0;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.TexCoordVertexDataNode;41;-2240,-16;Inherit;False;3;2;0;5;FLOAT2;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.SamplerNode;26;-3104,192;Inherit;True;Property;_MaskSeam;Mask(Seam);9;2;[Header];[NoScaleOffset];Create;True;1;MASK;0;0;False;0;False;-1;None;95407c3778669a440a4ec8b6a072820d;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.TexturePropertyNode;48;-2224,-944;Inherit;True;Property;_DetailBaseColorMap;Detail Base Color Map;11;1;[NoScaleOffset];Create;True;0;0;0;False;0;False;None;None;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.SaturateNode;75;-2261.234,-2233.552;Inherit;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.TFHCRemapNode;85;-2240,-1936;Inherit;False;5;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;1;False;3;FLOAT;0;False;4;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.TexturePropertyNode;40;-4064,-224;Inherit;True;Property;_MetallicRAOGSmoothnessA;Metallic(R) AO(G) Smoothness(A);5;2;[Header];[NoScaleOffset];Create;True;1;METALLIC AO SMOOTHNESS;0;0;False;0;False;None;5e30e1ddae2b72745b6b6479f4219685;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.ColorNode;8;-720,-880;Half;False;Property;_ColorBlend1;Color Blend;0;1;[Header];Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;1,1,1,0;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.LerpOp;25;-2464,-736;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.SamplerNode;42;-1936,208;Inherit;True;Property;_MaskDetail;Mask(Detail);10;1;[NoScaleOffset];Create;True;0;0;0;False;0;False;-1;d7b54c322d2051e47b4d72fc7841a834;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;49;-1872,-944;Inherit;True;Property;_T_BeechBark_02_Basecolor;T_BeechBark_02_Basecolor;12;0;Create;True;0;0;0;False;0;False;-1;c4c20ce1c50fd6c49b7d1504bb1e57c6;c4c20ce1c50fd6c49b7d1504bb1e57c6;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.PowerNode;76;-2005.234,-2233.552;Inherit;True;False;2;0;FLOAT;0;False;1;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;28;-3104,-160;Inherit;True;Property;_TextureSample2;Texture Sample 2;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;29;-3104,-384;Inherit;True;Property;_TextureSample3;Texture Sample 3;11;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.TexturePropertyNode;51;-2368,-400;Inherit;True;Property;_DetailMetallicRAOGSmoothnessA;Detail Metallic(R) AO(G) Smoothness(A);14;1;[NoScaleOffset];Create;True;1;METALLIC AO SMOOTHNESS;0;0;False;0;False;None;None;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.SwizzleNode;9;-496,-880;Inherit;False;FLOAT3;0;1;2;3;1;0;COLOR;0,0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;3;-608,-624;Half;False;Property;_Brightness1;Brightness;2;0;Create;False;1;;0;0;False;0;False;1;1;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;2;-816,-160;Half;False;Property;_OcclusionStrengthAO1;Occlusion Strength;7;0;Create;False;0;0;0;False;0;False;1;0.15;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;43;-1536,-752;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.OneMinusNode;77;-1717.234,-2233.552;Inherit;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;80;-1589.234,-1977.552;Inherit;False;Property;_WetStrength;Wet Strength;16;0;Create;True;0;0;0;False;0;False;0;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;52;-1952,-400;Inherit;True;Property;_T_BeechBark_02_MaskMap;T_BeechBark_02_MaskMap;13;0;Create;True;0;0;0;False;0;False;-1;6321b8bdfad8b8d44a2ec61514b554a1;6321b8bdfad8b8d44a2ec61514b554a1;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;4;-304,-720;Inherit;False;3;3;0;FLOAT3;0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.OneMinusNode;7;-432,-128;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;30;-2464,-160;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;38;-2464,112;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.TexturePropertyNode;31;-4048,624;Inherit;True;Property;_NormalMap;Normal Map;3;3;[Header];[NoScaleOffset];[Normal];Create;True;1;NORMAL;0;0;False;0;False;None;3f4471f1bfc67d347926a9d68c3ff150;True;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.RangedFloatNode;19;-3488,832;Inherit;False;Property;_NormalStrength;Normal Strength;4;0;Create;False;0;0;0;False;0;False;1;0.256;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;39;-2464,352;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;78;-1253.234,-2233.552;Inherit;True;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;5;-192,-160;Inherit;False;2;2;0;FLOAT;0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.LerpOp;47;-1536,-144;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;32;-3104,720;Inherit;True;Property;_TextureSample4;Texture Sample 4;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.LerpOp;45;-1536,96;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;33;-3104,496;Inherit;True;Property;_TextureSample5;Texture Sample 4;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.TexturePropertyNode;53;-2256,496;Inherit;True;Property;_DetailNormalMap;Detail Normal Map;12;2;[NoScaleOffset];[Normal];Create;True;1;NORMAL;0;0;False;0;False;None;None;True;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.RangedFloatNode;55;-2240,768;Inherit;False;Property;_NormalStrength1;Detail Normal Strength;13;0;Create;False;0;0;0;False;0;False;1;0.34;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;46;-1536,336;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RegisterLocalVarNode;79;-901.2339,-2233.552;Inherit;False;Wet Alpha;-1;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;10;-864,272;Half;False;Property;_SmoothnessStrength1;Smoothness Strength;8;0;Create;False;0;0;0;False;0;False;0.5;0.554;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;6;80,-144;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.RangedFloatNode;91;48,-304;Inherit;False;Property;_WetDarker;Wet Darker;17;0;Create;True;0;0;0;False;0;False;0;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;34;-2464,672;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SwizzleNode;11;-944,112;Inherit;False;FLOAT3;0;1;2;3;1;0;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;12;-816,48;Inherit;False;Property;_MetallicStrength1;Metallic Strength;6;0;Create;False;0;0;0;False;0;False;0.5;0.5;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;54;-1920,496;Inherit;True;Property;_T_BeechBark_02_Normal;T_BeechBark_02_Normal;14;0;Create;True;0;0;0;False;0;False;-1;471cd1a15dbb9674cb50907cd5d2471b;471cd1a15dbb9674cb50907cd5d2471b;True;0;True;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;13;-560,304;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.GetLocalVarNode;87;-240,432;Inherit;False;79;Wet Alpha;1;0;OBJECT;;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;93;384,-304;Inherit;False;2;2;0;FLOAT;0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.GetLocalVarNode;94;368,-16;Inherit;False;79;Wet Alpha;1;0;OBJECT;;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;44;-1520,656;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;14;-528,64;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleAddOpNode;88;32,304;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;89;608,-144;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.StandardSurfaceOutputNode;0;896,80;Float;False;True;-1;2;AmplifyShaderEditor.MaterialInspector;0;0;Standard;Custom/BeechForest/TreeTrunk;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;Back;0;False;;0;False;;False;0;False;;0;False;;False;0;Opaque;0.5;True;True;0;False;Opaque;;Geometry;All;12;all;True;True;True;True;0;False;;False;0;False;;255;False;;255;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;False;2;15;10;25;False;0.5;True;0;0;False;;0;False;;0;0;False;;0;False;;0;False;;0;False;;0;False;0;0,0,0,0;VertexOffset;True;False;Cylindrical;False;True;Relative;0;;-1;-1;-1;-1;0;False;0;0;False;;-1;0;False;;0;0;0;False;0.1;False;;0;False;;False;17;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;3;FLOAT;0;False;4;FLOAT;0;False;5;FLOAT;0;False;6;FLOAT3;0,0,0;False;7;FLOAT3;0,0,0;False;8;FLOAT;0;False;9;FLOAT;0;False;10;FLOAT;0;False;13;FLOAT3;0,0,0;False;11;FLOAT3;0,0,0;False;12;FLOAT3;0,0,0;False;16;FLOAT4;0,0,0,0;False;14;FLOAT4;0,0,0,0;False;15;FLOAT3;0,0,0;False;0
WireConnection;82;0;83;2
WireConnection;73;0;72;0
WireConnection;81;0;84;2
WireConnection;81;1;82;0
WireConnection;74;0;81;0
WireConnection;74;1;73;0
WireConnection;23;0;22;0
WireConnection;23;1;24;0
WireConnection;21;0;22;0
WireConnection;21;1;18;0
WireConnection;26;1;24;0
WireConnection;75;0;74;0
WireConnection;85;0;86;0
WireConnection;25;0;23;0
WireConnection;25;1;21;0
WireConnection;25;2;26;0
WireConnection;42;1;41;0
WireConnection;49;0;48;0
WireConnection;49;1;41;0
WireConnection;76;0;75;0
WireConnection;76;1;85;0
WireConnection;28;0;40;0
WireConnection;28;1;18;0
WireConnection;29;0;40;0
WireConnection;29;1;24;0
WireConnection;9;0;8;0
WireConnection;43;0;49;0
WireConnection;43;1;25;0
WireConnection;43;2;42;0
WireConnection;77;0;76;0
WireConnection;52;0;51;0
WireConnection;52;1;41;0
WireConnection;4;0;9;0
WireConnection;4;1;43;0
WireConnection;4;2;3;0
WireConnection;7;0;2;0
WireConnection;30;0;29;2
WireConnection;30;1;28;2
WireConnection;30;2;26;0
WireConnection;38;0;29;1
WireConnection;38;1;28;1
WireConnection;38;2;26;0
WireConnection;39;0;29;4
WireConnection;39;1;28;4
WireConnection;39;2;26;0
WireConnection;78;0;77;0
WireConnection;78;1;80;0
WireConnection;5;0;7;0
WireConnection;5;1;4;0
WireConnection;47;0;52;2
WireConnection;47;1;30;0
WireConnection;47;2;42;0
WireConnection;32;0;31;0
WireConnection;32;1;18;0
WireConnection;32;5;19;0
WireConnection;45;0;52;1
WireConnection;45;1;38;0
WireConnection;45;2;42;0
WireConnection;33;0;31;0
WireConnection;33;1;24;0
WireConnection;33;5;19;0
WireConnection;46;0;52;4
WireConnection;46;1;39;0
WireConnection;46;2;42;0
WireConnection;79;0;78;0
WireConnection;6;0;5;0
WireConnection;6;1;4;0
WireConnection;6;2;47;0
WireConnection;34;0;33;0
WireConnection;34;1;32;0
WireConnection;34;2;26;0
WireConnection;11;0;45;0
WireConnection;54;0;53;0
WireConnection;54;1;41;0
WireConnection;54;5;55;0
WireConnection;13;0;10;0
WireConnection;13;1;46;0
WireConnection;93;0;91;0
WireConnection;93;1;6;0
WireConnection;44;0;54;0
WireConnection;44;1;34;0
WireConnection;44;2;42;0
WireConnection;14;0;12;0
WireConnection;14;1;11;0
WireConnection;88;0;13;0
WireConnection;88;1;87;0
WireConnection;89;0;6;0
WireConnection;89;1;93;0
WireConnection;89;2;94;0
WireConnection;0;0;89;0
WireConnection;0;1;44;0
WireConnection;0;3;14;0
WireConnection;0;4;88;0
ASEEND*/
//CHKSM=D2BE63DC489B64598B94ED26271F867A2401FD79