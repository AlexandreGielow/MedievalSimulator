// Made with Amplify Shader Editor v1.9.9.12
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "Custom/BeechForest/Simple_Lit_BuiltIn"
{
	Properties
	{
		[Header(BASE COLOR)] _ColorBlend1( "Color Blend", Color ) = ( 1, 1, 1, 0 )
		[NoScaleOffset] _BaseColorMap( "Base Color Map", 2D ) = "white" {}
		_Brightness1( "Brightness", Range( 0, 2 ) ) = 1
		[Header(NORMAL)][NoScaleOffset][Normal] _NormalMap( "Normal Map", 2D ) = "white" {}
		_NormalStrength( "Normal Strength", Range( 0, 2 ) ) = 1
		[Header(METALLIC AO SMOOTHNESS)][NoScaleOffset] _MetallicRAOGSmoothnessA( "Metallic(R) AO(G) Smoothness(A)", 2D ) = "white" {}
		_MetallicStrength1( "Metallic Strength", Range( 0, 1 ) ) = 0.5
		_OcclusionStrengthAO1( "Occlusion Strength", Range( 0, 2 ) ) = 1
		_SmoothnessStrength1( "Smoothness Strength", Range( 0, 1 ) ) = 0.5
		[HDR][Header(EMISSION)] _EmissiveColor( "Emissive Color", Color ) = ( 1, 1, 1, 0 )
		_EmissiveIntensity( "Emissive Intensity", Float ) = 0
		[NoScaleOffset] _EmissiveMap( "Emissive Map", 2D ) = "white" {}
		[Header(HEIGHT)][NoScaleOffset] _Heightmap( "Heightmap", 2D ) = "white" {}
		_ParallaxScale( "Parallax Scale", Range( 0, 0.1 ) ) = 0
		_ScaleOffset( "Scale / Offset", Vector ) = ( 1, 1, 0, 0 )
		[HideInInspector] _texcoord( "", 2D ) = "white" {}
		[HideInInspector] __dirty( "", Int ) = 1
	}

	SubShader
	{
		Tags{ "RenderType" = "Opaque"  "Queue" = "Geometry+0" "IsEmissive" = "true"  }
		Cull Back
		CGPROGRAM
		#include "UnityStandardUtils.cginc"
		#pragma target 3.0
		#define ASE_VERSION 19912
		#pragma surface surf Standard keepalpha addshadow fullforwardshadows 
		struct Input
		{
			float2 uv_texcoord;
			float3 worldPos;
		};

		uniform sampler2D _NormalMap;
		uniform float4 _ScaleOffset;
		uniform sampler2D _Heightmap;
		uniform half _ParallaxScale;
		uniform float _NormalStrength;
		uniform half _OcclusionStrengthAO1;
		uniform half4 _ColorBlend1;
		uniform sampler2D _BaseColorMap;
		uniform half _Brightness1;
		uniform sampler2D _MetallicRAOGSmoothnessA;
		uniform half4 _EmissiveColor;
		uniform half _EmissiveIntensity;
		uniform sampler2D _EmissiveMap;
		uniform float _MetallicStrength1;
		uniform half _SmoothnessStrength1;

		void surf( Input i , inout SurfaceOutputStandard o )
		{
			float2 temp_output_45_0 = ( ( i.uv_texcoord * (_ScaleOffset).xy ) + (_ScaleOffset).zw );
			float3 ase_positionWS = i.worldPos;
			float3 ase_viewVectorWS = ( ( unity_OrthoParams.w == 0 ) ? _WorldSpaceCameraPos - ase_positionWS : UNITY_MATRIX_V[ 2 ].xyz );
			float3 ase_viewDirWS = normalize( ase_viewVectorWS );
			float2 Offset57 = ( ( tex2D( _Heightmap, temp_output_45_0 ).r - 1 ) * ase_viewDirWS.xy * _ParallaxScale ) + temp_output_45_0;
			o.Normal = UnpackScaleNormal( tex2D( _NormalMap, Offset57 ), _NormalStrength );
			float4 temp_output_4_0 = ( float4( (_ColorBlend1).rgb , 0.0 ) * tex2D( _BaseColorMap, Offset57 ) * _Brightness1 );
			float4 tex2DNode29 = tex2D( _MetallicRAOGSmoothnessA, Offset57 );
			float4 lerpResult6 = lerp( ( ( 1.0 - _OcclusionStrengthAO1 ) * temp_output_4_0 ) , temp_output_4_0 , tex2DNode29.g);
			o.Albedo = lerpResult6.rgb;
			o.Emission = ( ( (_EmissiveColor).rgb * _EmissiveIntensity ) * (tex2D( _EmissiveMap, Offset57 )).rgb );
			o.Metallic = ( _MetallicStrength1 * tex2DNode29.r );
			o.Smoothness = ( _SmoothnessStrength1 * tex2DNode29.a );
			o.Alpha = 1;
		}

		ENDCG
	}
	Fallback Off
	// CustomEditor "AmplifyShaderEditor.MaterialInspector"
}
/*ASEBEGIN
Version=19912
{"type":"AmplifyShaderEditor.Vector4Node, AmplifyShaderEditor","id":41,"pos":[-2816,-336],"params":["Inherit","False","Property","_ScaleOffset","Scale / Offset","14","0","Create","False","0","0","0","False","0","False","Object","-1","","1,1,0,0","1,1,0,0","0","5","FLOAT4","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4"]}
{"type":"AmplifyShaderEditor.SwizzleNode, AmplifyShaderEditor","id":42,"pos":[-2560,-376],"params":["Inherit","False","FLOAT2","0","1","2","3","1","0","FLOAT4","0,0,0,0","False","1","FLOAT2","0"]}
{"type":"AmplifyShaderEditor.TexCoordVertexDataNode, AmplifyShaderEditor","id":50,"pos":[-2848,-456],"params":["Inherit","False","0","2","0","5","FLOAT2","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4"]}
{"type":"AmplifyShaderEditor.TexturePropertyNode, AmplifyShaderEditor","id":54,"pos":[-2352,-136],"params":["Inherit","True","Property","_Heightmap","Heightmap","12","2","[Header]","[NoScaleOffset]","Create","True","1","HEIGHT","0","0","False","0","False","","None","None","False","white","Auto","Texture2D","False","-1","0","2","SAMPLER2D","0","SAMPLERSTATE","1"]}
{"type":"AmplifyShaderEditor.SwizzleNode, AmplifyShaderEditor","id":43,"pos":[-2560,-296],"params":["Inherit","False","FLOAT2","2","3","2","3","1","0","FLOAT4","0,0,0,0","False","1","FLOAT2","0"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":44,"pos":[-2400,-456],"params":["Inherit","False","2","2","0","FLOAT2","0,0","False","1","FLOAT2","0,0","False","1","FLOAT2","0"]}
{"type":"AmplifyShaderEditor.ViewDirInputsCoordNode, AmplifyShaderEditor","id":55,"pos":[-1992,200],"params":["Inherit","False","World","False","0","4","FLOAT3","0","FLOAT","1","FLOAT","2","FLOAT","3"]}
{"type":"AmplifyShaderEditor.SamplerNode, AmplifyShaderEditor","id":53,"pos":[-2088,-136],"params":["Inherit","True","Property","_TextureSample0","Texture Sample 0","11","0","Create","True","0","0","0","False","0","False","","-1","None","None","True","0","False","white","Auto","False","Object","-1","Auto","Texture2D","False","8","0","SAMPLER2D","","False","1","FLOAT2","0,0","False","2","FLOAT","0","False","3","FLOAT2","0,0","False","4","FLOAT2","0,0","False","5","FLOAT","1","False","6","FLOAT","0","False","7","SAMPLERSTATE","","False","6","COLOR","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":52,"pos":[-2088,88],"params":["Half","False","Property","_ParallaxScale","Parallax Scale","13","0","Create","True","0","0","0","False","0","False","Object","-1","","0","0","0","0.1","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SimpleAddOpNode, AmplifyShaderEditor","id":45,"pos":[-2224,-400],"params":["Inherit","False","2","2","0","FLOAT2","0,0","False","1","FLOAT2","0,0","False","1","FLOAT2","0"]}
{"type":"AmplifyShaderEditor.ColorNode, AmplifyShaderEditor","id":8,"pos":[-344,-472],"params":["Half","False","Property","_ColorBlend1","Color Blend","0","1","[Header]","Create","False","1","BASE COLOR","0","0","False","0","False","Object","-1","","1,1,1,0","1,1,1,0","True","True","0","6","COLOR","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.TexturePropertyNode, AmplifyShaderEditor","id":22,"pos":[-1024,-232],"params":["Inherit","True","Property","_BaseColorMap","Base Color Map","1","1","[NoScaleOffset]","Create","True","0","0","0","False","0","False","","None","96a349b9fc2208e4da0d6447e84dfb25","False","white","Auto","Texture2D","False","-1","0","2","SAMPLER2D","0","SAMPLERSTATE","1"]}
{"type":"AmplifyShaderEditor.ParallaxMappingNode, AmplifyShaderEditor","id":57,"pos":[-1464,120],"params":["Inherit","False","Normal","4","0","FLOAT2","0,0","False","1","FLOAT","0","False","2","FLOAT","0","False","3","FLOAT3","0,0,0","False","1","FLOAT2","0"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":3,"pos":[-240,-152],"params":["Half","False","Property","_Brightness1","Brightness","2","0","Create","False","1","","0","0","False","0","False","Object","-1","","1","1","0","2","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SamplerNode, AmplifyShaderEditor","id":23,"pos":[-632,-232],"params":["Inherit","True","Property","_TextureSample1","Texture Sample 1","10","0","Create","True","0","0","0","False","0","False","","-1","None","None","True","0","False","white","Auto","False","Object","-1","Auto","Texture2D","False","8","0","SAMPLER2D","","False","1","FLOAT2","0,0","False","2","FLOAT","0","False","3","FLOAT2","0,0","False","4","FLOAT2","0,0","False","5","FLOAT","1","False","6","FLOAT","0","False","7","SAMPLERSTATE","","False","6","COLOR","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.SwizzleNode, AmplifyShaderEditor","id":9,"pos":[-56,-328],"params":["Inherit","False","FLOAT3","0","1","2","3","1","0","COLOR","0,0,0,0","False","1","FLOAT3","0"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":2,"pos":[-240,-8],"params":["Half","False","Property","_OcclusionStrengthAO1","Occlusion Strength","7","0","Create","False","0","0","0","False","0","False","Object","-1","","1","0.15","0","2","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.ColorNode, AmplifyShaderEditor","id":63,"pos":[-560,440],"params":["Half","False","Property","_EmissiveColor","Emissive Color","9","2","[HDR]","[Header]","Create","False","1","EMISSION","0","0","False","0","False","Object","-1","","1,1,1,0","1,1,1,0","True","True","0","6","COLOR","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.TexturePropertyNode, AmplifyShaderEditor","id":65,"pos":[-1032,664],"params":["Inherit","True","Property","_EmissiveMap","Emissive Map","11","1","[NoScaleOffset]","Create","True","0","0","0","False","0","False","","None","None","False","white","Auto","Texture2D","False","-1","0","2","SAMPLER2D","0","SAMPLERSTATE","1"]}
{"type":"AmplifyShaderEditor.OneMinusNode, AmplifyShaderEditor","id":7,"pos":[104,-8],"params":["Inherit","False","1","0","FLOAT","0","False","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":4,"pos":[128,-256],"params":["Inherit","False","3","3","0","FLOAT3","0,0,0","False","1","COLOR","0,0,0,0","False","2","FLOAT","0","False","1","COLOR","0"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":59,"pos":[-304,568],"params":["Half","False","Property","_EmissiveIntensity","Emissive Intensity","10","0","Create","False","1","","0","0","False","0","False","Object","-1","","0","0","0","0","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SwizzleNode, AmplifyShaderEditor","id":58,"pos":[-240,440],"params":["Inherit","False","FLOAT3","0","1","2","3","1","0","COLOR","0,0,0,0","False","1","FLOAT3","0"]}
{"type":"AmplifyShaderEditor.SamplerNode, AmplifyShaderEditor","id":64,"pos":[-632,664],"params":["Inherit","True","Property","_TextureSample2","Texture Sample 2","14","0","Create","True","0","0","0","False","0","False","","-1","None","None","True","0","False","white","Auto","False","Object","-1","Auto","Texture2D","False","8","0","SAMPLER2D","","False","1","FLOAT2","0,0","False","2","FLOAT","0","False","3","FLOAT2","0,0","False","4","FLOAT2","0,0","False","5","FLOAT","1","False","6","FLOAT","0","False","7","SAMPLERSTATE","","False","6","COLOR","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.TexturePropertyNode, AmplifyShaderEditor","id":40,"pos":[-1032,936],"params":["Inherit","True","Property","_MetallicRAOGSmoothnessA","Metallic(R) AO(G) Smoothness(A)","5","2","[Header]","[NoScaleOffset]","Create","True","1","METALLIC AO SMOOTHNESS","0","0","False","0","False","","None","5e30e1ddae2b72745b6b6479f4219685","False","white","Auto","Texture2D","False","-1","0","2","SAMPLER2D","0","SAMPLERSTATE","1"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":19,"pos":[-1024,352],"params":["Inherit","False","Property","_NormalStrength","Normal Strength","4","0","Create","False","0","0","0","False","0","False","Object","-1","","1","0.256","0","2","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.TexturePropertyNode, AmplifyShaderEditor","id":31,"pos":[-1016,104],"params":["Inherit","True","Property","_NormalMap","Normal Map","3","3","[Header]","[NoScaleOffset]","[Normal]","Create","True","1","NORMAL","0","0","False","0","False","","None","3f4471f1bfc67d347926a9d68c3ff150","True","white","Auto","Texture2D","False","-1","0","2","SAMPLER2D","0","SAMPLERSTATE","1"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":5,"pos":[336,-8],"params":["Inherit","False","2","2","0","FLOAT","0","False","1","COLOR","0,0,0,0","False","1","COLOR","0"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":10,"pos":[224,1032],"params":["Half","False","Property","_SmoothnessStrength1","Smoothness Strength","8","0","Create","False","0","0","0","False","0","False","Object","-1","","0.5","0.554","0","1","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.RangedFloatNode, AmplifyShaderEditor","id":12,"pos":[224,832],"params":["Inherit","False","Property","_MetallicStrength1","Metallic Strength","6","0","Create","False","0","0","0","False","0","False","Object","-1","","0.5","0.5","0","1","0","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SamplerNode, AmplifyShaderEditor","id":29,"pos":[-640,936],"params":["Inherit","True","Property","_TextureSample3","Texture Sample 3","11","0","Create","True","0","0","0","False","0","False","","-1","None","None","True","0","False","white","Auto","False","Object","-1","Auto","Texture2D","False","8","0","SAMPLER2D","","False","1","FLOAT2","0,0","False","2","FLOAT","0","False","3","FLOAT2","0,0","False","4","FLOAT2","0,0","False","5","FLOAT","1","False","6","FLOAT","0","False","7","SAMPLERSTATE","","False","6","COLOR","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":60,"pos":[-64,456],"params":["Inherit","False","2","2","0","FLOAT3","0,0,0","False","1","FLOAT","0","False","1","FLOAT3","0"]}
{"type":"AmplifyShaderEditor.SwizzleNode, AmplifyShaderEditor","id":61,"pos":[-240,664],"params":["Inherit","False","FLOAT3","0","1","2","3","1","0","COLOR","0,0,0,0","False","1","FLOAT3","0"]}
{"type":"AmplifyShaderEditor.SamplerNode, AmplifyShaderEditor","id":33,"pos":[-632,104],"params":["Inherit","True","Property","_TextureSample5","Texture Sample 4","12","0","Create","True","0","0","0","False","0","False","","-1","None","None","True","0","False","bump","Auto","True","Object","-1","Auto","Texture2D","False","8","0","SAMPLER2D","","False","1","FLOAT2","0,0","False","2","FLOAT","0","False","3","FLOAT2","0,0","False","4","FLOAT2","0,0","False","5","FLOAT","1","False","6","FLOAT","0","False","7","SAMPLERSTATE","","False","6","FLOAT3","0","FLOAT","1","FLOAT","2","FLOAT","3","FLOAT","4","FLOAT3","5"]}
{"type":"AmplifyShaderEditor.LerpOp, AmplifyShaderEditor","id":6,"pos":[608,-16],"params":["Inherit","False","3","0","COLOR","0,0,0,0","False","1","COLOR","0,0,0,0","False","2","FLOAT","0","False","1","COLOR","0"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":14,"pos":[608,832],"params":["Inherit","False","2","2","0","FLOAT","0","False","1","FLOAT","0","False","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":13,"pos":[608,1032],"params":["Inherit","False","2","2","0","FLOAT","0","False","1","FLOAT","0","False","1","FLOAT","0"]}
{"type":"AmplifyShaderEditor.SimpleMultiplyOpNode, AmplifyShaderEditor","id":62,"pos":[128,640],"params":["Inherit","False","2","2","0","FLOAT3","0,0,0","False","1","FLOAT3","0,0,0","False","1","FLOAT3","0"]}
{"type":"AmplifyShaderEditor.StandardSurfaceOutputNode, AmplifyShaderEditor","id":0,"pos":[896,80],"params":["Float","False","True","-1","2","AmplifyShaderEditor.MaterialInspector","0","0","Standard","Custom/BeechForest/Simple_Lit_BuiltIn","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","False","Back","0","False","","0","False","","False","0","False","","0","False","","False","0","0","False","","0","Opaque","0.5","True","True","0","False","Opaque","","Geometry","All","12","all","True","True","True","True","0","False","","False","0","False","","255","False","","255","False","","0","False","","0","False","","0","False","","0","False","","0","False","","0","False","","0","False","","0","False","","False","2","15","10","25","False","0.5","True","0","0","False","","0","False","","0","0","False","","0","False","","0","False","","0","False","","0","False","0","0,0,0,0","VertexOffset","True","False","Cylindrical","False","True","Relative","0","","-1","-1","-1","-1","0","False","0","0","False","","-1","0","False","","0","0","0","False","0.1","False","","0","False","","False","17","0","FLOAT3","0,0,0","False","1","FLOAT3","0,0,0","False","2","FLOAT3","0,0,0","False","3","FLOAT","0","False","4","FLOAT","0","False","5","FLOAT","0","False","6","FLOAT3","0,0,0","False","7","FLOAT3","0,0,0","False","8","FLOAT","0","False","9","FLOAT","0","False","10","FLOAT","0","False","13","FLOAT3","0,0,0","False","11","FLOAT3","0,0,0","False","12","FLOAT3","0,0,0","False","16","FLOAT4","0,0,0,0","False","14","FLOAT4","0,0,0,0","False","15","FLOAT3","0,0,0","False","0"]}
{"wire":[42,0,41,0]}
{"wire":[43,0,41,0]}
{"wire":[44,0,50,0]}
{"wire":[44,1,42,0]}
{"wire":[53,0,54,0]}
{"wire":[53,1,45,0]}
{"wire":[45,0,44,0]}
{"wire":[45,1,43,0]}
{"wire":[57,0,45,0]}
{"wire":[57,1,53,1]}
{"wire":[57,2,52,0]}
{"wire":[57,3,55,0]}
{"wire":[23,0,22,0]}
{"wire":[23,1,57,0]}
{"wire":[9,0,8,0]}
{"wire":[7,0,2,0]}
{"wire":[4,0,9,0]}
{"wire":[4,1,23,0]}
{"wire":[4,2,3,0]}
{"wire":[58,0,63,0]}
{"wire":[64,0,65,0]}
{"wire":[64,1,57,0]}
{"wire":[5,0,7,0]}
{"wire":[5,1,4,0]}
{"wire":[29,0,40,0]}
{"wire":[29,1,57,0]}
{"wire":[60,0,58,0]}
{"wire":[60,1,59,0]}
{"wire":[61,0,64,0]}
{"wire":[33,0,31,0]}
{"wire":[33,1,57,0]}
{"wire":[33,5,19,0]}
{"wire":[6,0,5,0]}
{"wire":[6,1,4,0]}
{"wire":[6,2,29,2]}
{"wire":[14,0,12,0]}
{"wire":[14,1,29,1]}
{"wire":[13,0,10,0]}
{"wire":[13,1,29,4]}
{"wire":[62,0,60,0]}
{"wire":[62,1,61,0]}
{"wire":[0,0,6,0]}
{"wire":[0,1,33,0]}
{"wire":[0,2,62,0]}
{"wire":[0,3,14,0]}
{"wire":[0,4,13,0]}
ASEEND*/
//CHKSM=7433797222CE983B748760EAF2A4D3D33DFA0024