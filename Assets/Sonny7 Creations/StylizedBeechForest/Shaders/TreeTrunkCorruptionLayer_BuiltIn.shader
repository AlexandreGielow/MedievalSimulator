// Made with Amplify Shader Editor v1.9.8.1
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "Custom/BeechForest/TreeTrunkCorruptionLayer_BuiltIn"
{
	Properties
	{
		[Header(BASE COLOR)]_ColorBlend1("Color Blend", Color) = (1,1,1,0)
		[NoScaleOffset]_BaseColorMap("Base Color Map", 2D) = "white" {}
		_Brightness1("Brightness", Range( 0 , 2)) = 1
		_TopLayerBrightness("Top Layer Brightness", Range( 0 , 2)) = 1
		[Header(NORMAL)][NoScaleOffset][Normal]_NormalMap("Normal Map", 2D) = "white" {}
		_NormalStrength("Normal Strength", Range( 0 , 2)) = 1
		[Header(METALLIC AO SMOOTHNESS)][NoScaleOffset]_MetallicRAOGSmoothnessA("Metallic(R) AO(G) Smoothness(A)", 2D) = "white" {}
		_MetallicStrength1("Metallic Strength", Range( 0 , 1)) = 0.5
		_OcclusionStrengthAO1("Occlusion Strength", Range( 0 , 2)) = 1
		_SmoothnessStrength1("Smoothness Strength", Range( 0 , 1)) = 0.5
		[Header(MASK)][NoScaleOffset]_MaskSeam("Mask(Seam)", 2D) = "white" {}
		[Header(TOP LAYER BASE COLOR)]_TopLayerColor("Top Layer Color", Color) = (1,1,1,0)
		[NoScaleOffset]_TopLayerColorMap("Top Layer Color Map", 2D) = "white" {}
		[NoScaleOffset][Normal]_TopLayerNormalMap("Top Layer Normal Map", 2D) = "white" {}
		_TopLayerNormalStrength("Top Layer  Normal Strength", Range( 0 , 2)) = 1
		[NoScaleOffset]_TopLayerMetallicRAOGMaskBSmoothnessA("Top Layer Metallic(R) AO(G) Mask(B) Smoothness(A)", 2D) = "white" {}
		_TopLayerMetallicStrength("Top Layer Metallic Strength", Range( 0 , 1)) = 0.5
		_TopLayerOcclusionStrengthAO("Top Layer Occlusion Strength", Range( 0 , 2)) = 1
		_TopLayerSmoothnessStrength("Top Layer Smoothness Strength", Range( 0 , 1)) = 0.5
		_TopLayerWorldPosition("Top Layer World Position", Float) = 0
		[Header(WET (SMOOTHNESS OVERLAY))]_WetPosition("Wet Position", Float) = 0
		_WetStrength("Wet Strength", Range( 0 , 1)) = 0
		_WetDarker("Wet Darker", Range( 0 , 1)) = 0
		[HideInInspector] _texcoord( "", 2D ) = "white" {}
		[HideInInspector] _texcoord3( "", 2D ) = "white" {}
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
			float2 uv3_texcoord3;
			float2 uv_texcoord;
			float3 worldPos;
		};

		uniform sampler2D _NormalMap;
		uniform float _NormalStrength;
		uniform sampler2D _MaskSeam;
		uniform sampler2D _TopLayerNormalMap;
		uniform float _TopLayerNormalStrength;
		uniform float _TopLayerWorldPosition;
		uniform half4 _TopLayerColor;
		uniform half _OcclusionStrengthAO1;
		uniform half4 _ColorBlend1;
		uniform sampler2D _BaseColorMap;
		uniform half _Brightness1;
		uniform sampler2D _MetallicRAOGSmoothnessA;
		uniform half _TopLayerOcclusionStrengthAO;
		uniform sampler2D _TopLayerColorMap;
		uniform half _TopLayerBrightness;
		uniform sampler2D _TopLayerMetallicRAOGMaskBSmoothnessA;
		uniform float _WetDarker;
		uniform float _WetPosition;
		uniform float _WetStrength;
		uniform float _MetallicStrength1;
		uniform float _TopLayerMetallicStrength;
		uniform half _SmoothnessStrength1;
		uniform half _TopLayerSmoothnessStrength;

		void surf( Input i , inout SurfaceOutputStandard o )
		{
			float4 tex2DNode26 = tex2D( _MaskSeam, i.uv3_texcoord3 );
			float3 lerpResult34 = lerp( UnpackScaleNormal( tex2D( _NormalMap, i.uv3_texcoord3 ), _NormalStrength ) , UnpackScaleNormal( tex2D( _NormalMap, i.uv_texcoord ), _NormalStrength ) , tex2DNode26.rgb);
			float3 lerpResult180 = lerp( UnpackScaleNormal( tex2D( _TopLayerNormalMap, i.uv3_texcoord3 ), _TopLayerNormalStrength ) , UnpackScaleNormal( tex2D( _TopLayerNormalMap, i.uv_texcoord ), _TopLayerNormalStrength ) , tex2DNode26.rgb);
			float3 ase_positionWS = i.worldPos;
			float3 ase_objectPosition = UNITY_MATRIX_M._m03_m13_m23;
			float temp_output_107_0 = ( ase_positionWS.y + -ase_objectPosition.y );
			float temp_output_94_0 = (0.0 + (2.77 - 0.0) * (1.0 - 0.0) / (1.0 - 0.0));
			float Upper_Layer_Alpha67 = ( ( 1.0 - pow( saturate( ( temp_output_107_0 + ( 1.0 - _TopLayerWorldPosition ) ) ) , temp_output_94_0 ) ) * _TopLayerColor.a );
			float3 lerpResult44 = lerp( lerpResult34 , lerpResult180 , Upper_Layer_Alpha67);
			o.Normal = lerpResult44;
			float4 lerpResult25 = lerp( tex2D( _BaseColorMap, i.uv3_texcoord3 ) , tex2D( _BaseColorMap, i.uv_texcoord ) , tex2DNode26);
			float4 temp_output_4_0 = ( float4( (_ColorBlend1).rgb , 0.0 ) * lerpResult25 * _Brightness1 );
			float4 tex2DNode29 = tex2D( _MetallicRAOGSmoothnessA, i.uv3_texcoord3 );
			float4 tex2DNode28 = tex2D( _MetallicRAOGSmoothnessA, i.uv_texcoord );
			float lerpResult30 = lerp( tex2DNode29.g , tex2DNode28.g , tex2DNode26.r);
			float4 lerpResult6 = lerp( ( ( 1.0 - _OcclusionStrengthAO1 ) * temp_output_4_0 ) , temp_output_4_0 , lerpResult30);
			float4 lerpResult173 = lerp( tex2D( _TopLayerColorMap, i.uv3_texcoord3 ) , tex2D( _TopLayerColorMap, i.uv_texcoord ) , tex2DNode26);
			float4 temp_output_121_0 = ( _TopLayerColor * lerpResult173 * _TopLayerBrightness );
			float4 tex2DNode170 = tex2D( _TopLayerMetallicRAOGMaskBSmoothnessA, i.uv3_texcoord3 );
			float4 tex2DNode174 = tex2D( _TopLayerMetallicRAOGMaskBSmoothnessA, i.uv_texcoord );
			float lerpResult176 = lerp( tex2DNode170.g , tex2DNode174.g , tex2DNode26.r);
			float4 lerpResult139 = lerp( ( ( 1.0 - _TopLayerOcclusionStrengthAO ) * temp_output_121_0 ) , temp_output_121_0 , lerpResult176);
			float4 lerpResult43 = lerp( lerpResult6 , lerpResult139 , Upper_Layer_Alpha67);
			float Wet_Alpha159 = ( ( 1.0 - pow( saturate( ( temp_output_107_0 + ( 1.0 - _WetPosition ) ) ) , temp_output_94_0 ) ) * _WetStrength );
			float4 lerpResult166 = lerp( lerpResult43 , ( _WetDarker * lerpResult43 ) , Wet_Alpha159);
			o.Albedo = lerpResult166.rgb;
			float lerpResult38 = lerp( tex2DNode29.r , tex2DNode28.r , tex2DNode26.r);
			float lerpResult175 = lerp( tex2DNode170.r , tex2DNode174.r , tex2DNode26.r);
			float lerpResult45 = lerp( ( _MetallicStrength1 * lerpResult38 ) , ( _TopLayerMetallicStrength * lerpResult175 ) , Upper_Layer_Alpha67);
			o.Metallic = lerpResult45;
			float lerpResult39 = lerp( tex2DNode29.a , tex2DNode28.a , tex2DNode26.r);
			float lerpResult178 = lerp( tex2DNode170.a , tex2DNode174.a , tex2DNode26.r);
			float lerpResult46 = lerp( ( _SmoothnessStrength1 * lerpResult39 ) , ( _TopLayerSmoothnessStrength * lerpResult178 ) , Upper_Layer_Alpha67);
			o.Smoothness = ( lerpResult46 + Wet_Alpha159 );
			o.Alpha = 1;
		}

		ENDCG
	}
	Fallback "Diffuse"
	// CustomEditor "AmplifyShaderEditor.MaterialInspector"
}
/*ASEBEGIN
Version=19801
Node;AmplifyShaderEditor.ObjectPositionNode;105;-2432,-2096;Inherit;False;0;4;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3
Node;AmplifyShaderEditor.WorldPosInputsNode;80;-2464,-2320;Inherit;True;0;4;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3
Node;AmplifyShaderEditor.NegateNode;109;-2176,-2128;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;97;-2048,-2016;Inherit;False;Property;_TopLayerWorldPosition;Top Layer World Position;19;0;Create;True;0;0;0;False;0;False;0;1.24;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleAddOpNode;107;-1984,-2272;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.OneMinusNode;111;-1760,-2128;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleAddOpNode;92;-1520,-2272;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;98;-1520,-2016;Inherit;False;Constant;_Float0;Float 0;19;0;Create;True;0;0;0;False;0;False;2.77;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;147;-2000,-2800;Inherit;False;Property;_WetPosition;Wet Position;20;1;[Header];Create;True;1;WET (SMOOTHNESS OVERLAY);0;0;False;0;False;0;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SaturateNode;95;-1328,-2272;Inherit;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.TFHCRemapNode;94;-1344,-2016;Inherit;False;5;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;1;False;3;FLOAT;0;False;4;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.TexCoordVertexDataNode;24;-3680,128;Inherit;False;2;2;0;5;FLOAT2;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.TexCoordVertexDataNode;18;-3616,320;Inherit;False;0;2;0;5;FLOAT2;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.OneMinusNode;149;-1728,-2800;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.TexturePropertyNode;22;-4032,-1152;Inherit;True;Property;_BaseColorMap;Base Color Map;1;1;[NoScaleOffset];Create;True;0;0;0;False;0;False;None;d22e8572637dfd2469bed2bc7981804e;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.TexturePropertyNode;48;-1344,-1568;Inherit;True;Property;_TopLayerColorMap;Top Layer Color Map;12;1;[NoScaleOffset];Create;True;0;0;0;False;0;False;None;96a349b9fc2208e4da0d6447e84dfb25;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.PowerNode;96;-1072,-2272;Inherit;True;False;2;0;FLOAT;0;False;1;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;26;-3104,192;Inherit;True;Property;_MaskSeam;Mask(Seam);10;2;[Header];[NoScaleOffset];Create;True;1;MASK;0;0;False;0;False;-1;None;95407c3778669a440a4ec8b6a072820d;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleAddOpNode;150;-1488,-2832;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;21;-3072,-1088;Inherit;True;Property;_TextureSample0;Texture Sample 0;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.ColorNode;8;-2448,-1424;Half;False;Property;_ColorBlend1;Color Blend;0;1;[Header];Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;1,1,1,1;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;23;-3072,-1296;Inherit;True;Property;_TextureSample1;Texture Sample 1;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;172;-928,-1456;Inherit;True;Property;_TextureSample9;Texture Sample 1;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;168;-928,-1664;Inherit;True;Property;_TextureSample6;Texture Sample 1;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.TexturePropertyNode;51;-1584,-304;Inherit;True;Property;_TopLayerMetallicRAOGMaskBSmoothnessA;Top Layer Metallic(R) AO(G) Mask(B) Smoothness(A);15;1;[NoScaleOffset];Create;True;1;METALLIC AO SMOOTHNESS;0;0;False;0;False;None;5e30e1ddae2b72745b6b6479f4219685;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.OneMinusNode;133;-784,-2272;Inherit;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SaturateNode;152;-1296,-2832;Inherit;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.TexturePropertyNode;40;-4096,-224;Inherit;True;Property;_MetallicRAOGSmoothnessA;Metallic(R) AO(G) Smoothness(A);6;2;[Header];[NoScaleOffset];Create;True;1;METALLIC AO SMOOTHNESS;0;0;False;0;False;None;43ae63fac7fce044790b4b639f8d51e5;False;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.ColorNode;118;-208,-1632;Half;False;Property;_TopLayerColor;Top Layer Color;11;1;[Header];Create;False;1;TOP LAYER BASE COLOR;0;0;False;0;False;1,1,1,0;1,1,1,0.8;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.RangedFloatNode;136;96,-1600;Half;False;Property;_TopLayerOcclusionStrengthAO;Top Layer Occlusion Strength;17;0;Create;False;0;0;0;False;0;False;1;0.5;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;3;-2048,-912;Half;False;Property;_Brightness1;Brightness;2;0;Create;False;1;;0;0;False;0;False;1;1;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.SwizzleNode;9;-2128,-1280;Inherit;False;FLOAT3;0;1;2;3;1;0;COLOR;0,0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;2;-2064,-1408;Half;False;Property;_OcclusionStrengthAO1;Occlusion Strength;8;0;Create;False;0;0;0;False;0;False;1;0.15;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;120;0,-1264;Half;False;Property;_TopLayerBrightness;Top Layer Brightness;3;0;Create;False;1;;0;0;False;0;False;1;1;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;25;-2448,-1168;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.LerpOp;173;-496,-1456;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.SamplerNode;170;-1168,-400;Inherit;True;Property;_TextureSample7;Texture Sample 1;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;174;-1168,-192;Inherit;True;Property;_TextureSample10;Texture Sample 1;10;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.PowerNode;154;-1040,-2832;Inherit;True;False;2;0;FLOAT;0;False;1;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;28;-3104,-160;Inherit;True;Property;_TextureSample2;Texture Sample 2;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;29;-3104,-384;Inherit;True;Property;_TextureSample3;Texture Sample 3;11;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;131;288,-2272;Inherit;True;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;121;432,-1312;Inherit;False;3;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.OneMinusNode;137;400,-1504;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;4;-1792,-1184;Inherit;False;3;3;0;FLOAT3;0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.OneMinusNode;7;-1744,-1344;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.OneMinusNode;155;-752,-2832;Inherit;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;160;-624,-2576;Inherit;False;Property;_WetStrength;Wet Strength;21;0;Create;True;0;0;0;False;0;False;0;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.RegisterLocalVarNode;67;512,-2272;Inherit;False;Upper Layer Alpha;-1;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;30;-2464,-160;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;138;624,-1424;Inherit;False;2;2;0;FLOAT;0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;5;-1520,-1296;Inherit;False;2;2;0;FLOAT;0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.LerpOp;176;-544,-320;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;19;-3488,832;Inherit;False;Property;_NormalStrength;Normal Strength;5;0;Create;False;0;0;0;False;0;False;1;0.256;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.TexturePropertyNode;31;-4096,624;Inherit;True;Property;_NormalMap;Normal Map;4;3;[Header];[NoScaleOffset];[Normal];Create;True;1;NORMAL;0;0;False;0;False;None;facd2f1ee3befc44094eaa745c46036e;True;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.LerpOp;39;-2464,352;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;10;-2080,288;Half;False;Property;_SmoothnessStrength1;Smoothness Strength;9;0;Create;False;0;0;0;False;0;False;0.5;0.554;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;142;-208,544;Half;False;Property;_TopLayerSmoothnessStrength;Top Layer Smoothness Strength;18;0;Create;False;0;0;0;False;0;False;0.5;1;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;158;-288,-2832;Inherit;True;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.GetLocalVarNode;68;368,224;Inherit;False;67;Upper Layer Alpha;1;0;OBJECT;;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;139;800,-1328;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.LerpOp;6;-512,-1216;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.RangedFloatNode;55;-1360,1184;Inherit;False;Property;_TopLayerNormalStrength;Top Layer  Normal Strength;14;0;Create;False;0;0;0;False;0;False;1;0.5;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.TexturePropertyNode;53;-1344,880;Inherit;True;Property;_TopLayerNormalMap;Top Layer Normal Map;13;2;[NoScaleOffset];[Normal];Create;True;1;NORMAL;0;0;False;0;False;None;3f4471f1bfc67d347926a9d68c3ff150;True;white;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.LerpOp;178;-544,80;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;38;-2464,112;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;33;-3104,496;Inherit;True;Property;_TextureSample5;Texture Sample 4;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.RangedFloatNode;12;-2064,48;Inherit;False;Property;_MetallicStrength1;Metallic Strength;7;0;Create;False;0;0;0;False;0;False;0.5;0.5;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;140;-176,-192;Inherit;False;Property;_TopLayerMetallicStrength;Top Layer Metallic Strength;16;0;Create;False;0;0;0;False;0;False;0.5;0.413;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;13;-1696,336;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;143;144,400;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.RegisterLocalVarNode;159;64,-2832;Inherit;False;Wet Alpha;-1;True;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;43;1024,-1184;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.RangedFloatNode;164;1120,-1344;Inherit;False;Property;_WetDarker;Wet Darker;22;0;Create;True;0;0;0;False;0;False;0;1;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;32;-3104,720;Inherit;True;Property;_TextureSample4;Texture Sample 4;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;171;-992,880;Inherit;True;Property;_TextureSample8;Texture Sample 4;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;179;-992,1104;Inherit;True;Property;_TextureSample11;Texture Sample 4;12;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.LerpOp;175;-544,-112;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;34;-2464,704;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;14;-1776,64;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;46;1008,336;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.GetLocalVarNode;162;976,464;Inherit;True;159;Wet Alpha;1;0;OBJECT;;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;165;1424,-1312;Inherit;False;2;2;0;FLOAT;0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.GetLocalVarNode;167;1392,-1056;Inherit;False;159;Wet Alpha;1;0;OBJECT;;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;141;144,-144;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;180;-496,992;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.LerpOp;45;1008,128;Inherit;False;3;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;44;1024,736;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleAddOpNode;163;1248,336;Inherit;True;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;166;1664,-1184;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.StandardSurfaceOutputNode;0;2160,48;Float;False;True;-1;2;AmplifyShaderEditor.MaterialInspector;0;0;Standard;Custom/BeechForest/TreeTrunkCorruptionLayer;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;Back;0;False;;0;False;;False;0;False;;0;False;;False;0;Opaque;0.5;True;True;0;False;Opaque;;Geometry;All;12;all;True;True;True;True;0;False;;False;0;False;;255;False;;255;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;False;2;15;10;25;False;0.5;True;0;0;False;;0;False;;0;0;False;;0;False;;0;False;;0;False;;0;False;0;0,0,0,0;VertexOffset;True;False;Cylindrical;False;True;Relative;0;;-1;-1;-1;-1;0;False;0;0;False;;-1;0;False;;0;0;0;False;0.1;False;;0;False;;False;17;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;3;FLOAT;0;False;4;FLOAT;0;False;5;FLOAT;0;False;6;FLOAT3;0,0,0;False;7;FLOAT3;0,0,0;False;8;FLOAT;0;False;9;FLOAT;0;False;10;FLOAT;0;False;13;FLOAT3;0,0,0;False;11;FLOAT3;0,0,0;False;12;FLOAT3;0,0,0;False;16;FLOAT4;0,0,0,0;False;14;FLOAT4;0,0,0,0;False;15;FLOAT3;0,0,0;False;0
WireConnection;109;0;105;2
WireConnection;107;0;80;2
WireConnection;107;1;109;0
WireConnection;111;0;97;0
WireConnection;92;0;107;0
WireConnection;92;1;111;0
WireConnection;95;0;92;0
WireConnection;94;0;98;0
WireConnection;149;0;147;0
WireConnection;96;0;95;0
WireConnection;96;1;94;0
WireConnection;26;1;24;0
WireConnection;150;0;107;0
WireConnection;150;1;149;0
WireConnection;21;0;22;0
WireConnection;21;1;18;0
WireConnection;23;0;22;0
WireConnection;23;1;24;0
WireConnection;172;0;48;0
WireConnection;172;1;18;0
WireConnection;168;0;48;0
WireConnection;168;1;24;0
WireConnection;133;0;96;0
WireConnection;152;0;150;0
WireConnection;9;0;8;0
WireConnection;25;0;23;0
WireConnection;25;1;21;0
WireConnection;25;2;26;0
WireConnection;173;0;168;0
WireConnection;173;1;172;0
WireConnection;173;2;26;0
WireConnection;170;0;51;0
WireConnection;170;1;24;0
WireConnection;174;0;51;0
WireConnection;174;1;18;0
WireConnection;154;0;152;0
WireConnection;154;1;94;0
WireConnection;28;0;40;0
WireConnection;28;1;18;0
WireConnection;29;0;40;0
WireConnection;29;1;24;0
WireConnection;131;0;133;0
WireConnection;131;1;118;4
WireConnection;121;0;118;0
WireConnection;121;1;173;0
WireConnection;121;2;120;0
WireConnection;137;0;136;0
WireConnection;4;0;9;0
WireConnection;4;1;25;0
WireConnection;4;2;3;0
WireConnection;7;0;2;0
WireConnection;155;0;154;0
WireConnection;67;0;131;0
WireConnection;30;0;29;2
WireConnection;30;1;28;2
WireConnection;30;2;26;0
WireConnection;138;0;137;0
WireConnection;138;1;121;0
WireConnection;5;0;7;0
WireConnection;5;1;4;0
WireConnection;176;0;170;2
WireConnection;176;1;174;2
WireConnection;176;2;26;0
WireConnection;39;0;29;4
WireConnection;39;1;28;4
WireConnection;39;2;26;0
WireConnection;158;0;155;0
WireConnection;158;1;160;0
WireConnection;139;0;138;0
WireConnection;139;1;121;0
WireConnection;139;2;176;0
WireConnection;6;0;5;0
WireConnection;6;1;4;0
WireConnection;6;2;30;0
WireConnection;178;0;170;4
WireConnection;178;1;174;4
WireConnection;178;2;26;0
WireConnection;38;0;29;1
WireConnection;38;1;28;1
WireConnection;38;2;26;0
WireConnection;33;0;31;0
WireConnection;33;1;24;0
WireConnection;33;5;19;0
WireConnection;13;0;10;0
WireConnection;13;1;39;0
WireConnection;143;0;142;0
WireConnection;143;1;178;0
WireConnection;159;0;158;0
WireConnection;43;0;6;0
WireConnection;43;1;139;0
WireConnection;43;2;68;0
WireConnection;32;0;31;0
WireConnection;32;1;18;0
WireConnection;32;5;19;0
WireConnection;171;0;53;0
WireConnection;171;1;24;0
WireConnection;171;5;55;0
WireConnection;179;0;53;0
WireConnection;179;1;18;0
WireConnection;179;5;55;0
WireConnection;175;0;170;1
WireConnection;175;1;174;1
WireConnection;175;2;26;0
WireConnection;34;0;33;0
WireConnection;34;1;32;0
WireConnection;34;2;26;0
WireConnection;14;0;12;0
WireConnection;14;1;38;0
WireConnection;46;0;13;0
WireConnection;46;1;143;0
WireConnection;46;2;68;0
WireConnection;165;0;164;0
WireConnection;165;1;43;0
WireConnection;141;0;140;0
WireConnection;141;1;175;0
WireConnection;180;0;171;0
WireConnection;180;1;179;0
WireConnection;180;2;26;0
WireConnection;45;0;14;0
WireConnection;45;1;141;0
WireConnection;45;2;68;0
WireConnection;44;0;34;0
WireConnection;44;1;180;0
WireConnection;44;2;68;0
WireConnection;163;0;46;0
WireConnection;163;1;162;0
WireConnection;166;0;43;0
WireConnection;166;1;165;0
WireConnection;166;2;167;0
WireConnection;0;0;166;0
WireConnection;0;1;44;0
WireConnection;0;3;45;0
WireConnection;0;4;163;0
ASEEND*/
//CHKSM=E6943235F2F53918CBDC5A989E023A96973168CE