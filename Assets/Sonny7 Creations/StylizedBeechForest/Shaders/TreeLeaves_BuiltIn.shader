// Made with Amplify Shader Editor v1.9.8.1
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "Custom/BeechForest/TreeLeaves_BuiltIn"
{
	Properties
	{
		_Cutoff( "Mask Clip Value", Float ) = 0.58
		[Header(BASE COLOR)][NoScaleOffset]_BaseColorMap("Base Color Map", 2D) = "white" {}
		_Desaturate("Desaturate", Range( 0 , 1)) = 0
		_Brightness("Brightness", Range( 0 , 2)) = 1
		_Transmission("Transmission", Float) = 0.12
		[Header(COLOR MASKS)][NoScaleOffset]_ColorMasks("Color Masks", 2D) = "white" {}
		[Toggle]_SetColorOverlay("Set Color Overlay", Float) = 0
		_ColorBlend1("Twig Color Overlay", Color) = (1,1,1,0)
		_ColorBlend2("Leaves 1 Color Overlay", Color) = (1,1,1,0)
		_ColorBlend3("Leaves 2 Color Overlay", Color) = (1,1,1,0)
		[Header(NORMAL)][NoScaleOffset][Normal]_NormalMap("Normal Map", 2D) = "bump" {}
		_NormalStrength("Normal Strength", Range( 0 , 2)) = 1
		[Header(METALLIC AO SMOOTHNESS)][NoScaleOffset]_MetallicRAOGSmoothnessA("Metallic(R) AO(G) Smoothness(A", 2D) = "white" {}
		_MetallicStrength("Metallic Strength", Range( 0 , 1)) = 0.5
		_OcclusionStrengthAO("Occlusion Strength", Range( 0 , 2)) = 1
		_SmoothnessStrength("Smoothness Strength", Range( 0 , 1)) = 0.5
		[Header(Wind)][NoScaleOffset]_WindNormal("Wind Normal", 2D) = "bump" {}
		_TimeScale("Time Scale", Float) = 1
		_WindOverallIntensity("Wind Overall Intensity", Float) = 0.025
		_WindSecondaryIntensity("Wind Secondary Intensity", Float) = 0.5
		_TileScalePrimary("Tile Scale Primary", Float) = 55
		_TileScaleSecondary("Tile Scale Secondary", Float) = 20
		[HideInInspector] _texcoord( "", 2D ) = "white" {}
		[HideInInspector] __dirty( "", Int ) = 1
	}

	SubShader
	{
		Tags{ "RenderType" = "Opaque"  "Queue" = "AlphaTest+0" }
		Cull Off
		AlphaToMask On
		CGINCLUDE
		#include "UnityShaderVariables.cginc"
		#include "UnityStandardUtils.cginc"
		#include "UnityPBSLighting.cginc"
		#include "Lighting.cginc"
		#pragma target 3.0
		#define ASE_VERSION 19801
		struct Input
		{
			float3 worldPos;
			float2 uv_texcoord;
		};

		struct SurfaceOutputStandardCustom
		{
			half3 Albedo;
			half3 Normal;
			half3 Emission;
			half Metallic;
			half Smoothness;
			half Occlusion;
			half Alpha;
			half3 Transmission;
		};

		uniform sampler2D _WindNormal;
		uniform float _TimeScale;
		uniform float _TileScalePrimary;
		uniform float _TileScaleSecondary;
		uniform float _WindSecondaryIntensity;
		uniform float _WindOverallIntensity;
		uniform sampler2D _NormalMap;
		uniform float _NormalStrength;
		uniform half _OcclusionStrengthAO;
		uniform float _SetColorOverlay;
		uniform sampler2D _BaseColorMap;
		uniform half _Brightness;
		uniform half4 _ColorBlend1;
		uniform half4 _ColorBlend3;
		uniform half4 _ColorBlend2;
		uniform sampler2D _ColorMasks;
		uniform float _Desaturate;
		uniform sampler2D _MetallicRAOGSmoothnessA;
		uniform float _MetallicStrength;
		uniform half _SmoothnessStrength;
		uniform float _Transmission;
		uniform float _Cutoff = 0.58;

		void vertexDataFunc( inout appdata_full v, out Input o )
		{
			UNITY_INITIALIZE_OUTPUT( Input, o );
			float mulTime42 = _Time.y * _TimeScale;
			float3 ase_positionWS = mul( unity_ObjectToWorld, v.vertex );
			float2 temp_output_39_0 = (ase_positionWS).xz;
			float2 panner47 = ( mulTime42 * float2( 0.05,0.05 ) + ( temp_output_39_0 / _TileScalePrimary ));
			float3 tex2DNode49 = UnpackNormal( tex2Dlod( _WindNormal, float4( panner47, 0, 0.0) ) );
			float4 appendResult51 = (float4(tex2DNode49.r , tex2DNode49.g , 0.0 , 0.0));
			float2 panner45 = ( mulTime42 * float2( 0.05,0.05 ) + ( temp_output_39_0 / _TileScaleSecondary ));
			float3 tex2DNode46 = UnpackNormal( tex2Dlod( _WindNormal, float4( panner45, 0, 0.0) ) );
			float4 appendResult50 = (float4(tex2DNode46.r , tex2DNode46.g , 0.0 , 0.0));
			v.vertex.xyz += ( v.color.r * ( ( appendResult51 + ( appendResult50 * _WindSecondaryIntensity ) ) * _WindOverallIntensity ) ).xyz;
			v.vertex.w = 1;
		}

		inline half4 LightingStandardCustom(SurfaceOutputStandardCustom s, half3 viewDir, UnityGI gi )
		{
			half3 transmission = max(0 , -dot(s.Normal, gi.light.dir)) * gi.light.color * s.Transmission;
			half4 d = half4(s.Albedo * transmission , 0);

			SurfaceOutputStandard r;
			r.Albedo = s.Albedo;
			r.Normal = s.Normal;
			r.Emission = s.Emission;
			r.Metallic = s.Metallic;
			r.Smoothness = s.Smoothness;
			r.Occlusion = s.Occlusion;
			r.Alpha = s.Alpha;
			return LightingStandard (r, viewDir, gi) + d;
		}

		inline void LightingStandardCustom_GI(SurfaceOutputStandardCustom s, UnityGIInput data, inout UnityGI gi )
		{
			#if defined(UNITY_PASS_DEFERRED) && UNITY_ENABLE_REFLECTION_BUFFERS
				gi = UnityGlobalIllumination(data, s.Occlusion, s.Normal);
			#else
				UNITY_GLOSSY_ENV_FROM_SURFACE( g, s, data );
				gi = UnityGlobalIllumination( data, s.Occlusion, s.Normal, g );
			#endif
		}

		void surf( Input i , inout SurfaceOutputStandardCustom o )
		{
			float2 uv_NormalMap27 = i.uv_texcoord;
			o.Normal = UnpackScaleNormal( tex2D( _NormalMap, uv_NormalMap27 ), _NormalStrength );
			float2 uv_BaseColorMap2 = i.uv_texcoord;
			float4 tex2DNode2 = tex2D( _BaseColorMap, uv_BaseColorMap2 );
			float4 temp_output_6_0 = ( tex2DNode2 * _Brightness );
			float2 uv_ColorMasks18 = i.uv_texcoord;
			float4 tex2DNode18 = tex2D( _ColorMasks, uv_ColorMasks18 );
			float4 lerpResult24 = lerp( _ColorBlend3 , _ColorBlend2 , tex2DNode18.g);
			float4 lerpResult23 = lerp( _ColorBlend1 , lerpResult24 , tex2DNode18.r);
			float4 blendOpSrc14 = temp_output_6_0;
			float4 blendOpDest14 = lerpResult23;
			float3 desaturateInitialColor16 = (( _SetColorOverlay )?( ( saturate( ( blendOpSrc14 + blendOpDest14 ) )) ):( temp_output_6_0 )).rgb;
			float desaturateDot16 = dot( desaturateInitialColor16, float3( 0.299, 0.587, 0.114 ));
			float3 desaturateVar16 = lerp( desaturateInitialColor16, desaturateDot16.xxx, _Desaturate );
			float2 uv_MetallicRAOGSmoothnessA30 = i.uv_texcoord;
			float4 tex2DNode30 = tex2D( _MetallicRAOGSmoothnessA, uv_MetallicRAOGSmoothnessA30 );
			float3 lerpResult11 = lerp( ( ( 1.0 - _OcclusionStrengthAO ) * desaturateVar16 ) , desaturateVar16 , tex2DNode30.g);
			o.Albedo = lerpResult11;
			o.Metallic = ( _MetallicStrength * (tex2DNode30.r).xxx ).x;
			o.Smoothness = ( _SmoothnessStrength * tex2DNode30.a );
			float3 temp_cast_2 = (_Transmission).xxx;
			o.Transmission = temp_cast_2;
			o.Alpha = 1;
			clip( tex2DNode2.a - _Cutoff );
		}

		ENDCG
		CGPROGRAM
		#pragma surface surf StandardCustom keepalpha fullforwardshadows exclude_path:deferred vertex:vertexDataFunc 

		ENDCG
		Pass
		{
			Name "ShadowCaster"
			Tags{ "LightMode" = "ShadowCaster" }
			ZWrite On
			AlphaToMask Off
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma multi_compile_shadowcaster
			#pragma multi_compile UNITY_PASS_SHADOWCASTER
			#pragma skip_variants FOG_LINEAR FOG_EXP FOG_EXP2
			#include "HLSLSupport.cginc"
			#if ( SHADER_API_D3D11 || SHADER_API_GLCORE || SHADER_API_GLES || SHADER_API_GLES3 || SHADER_API_METAL || SHADER_API_VULKAN )
				#define CAN_SKIP_VPOS
			#endif
			#include "UnityCG.cginc"
			#include "Lighting.cginc"
			#include "UnityPBSLighting.cginc"
			struct v2f
			{
				V2F_SHADOW_CASTER;
				float2 customPack1 : TEXCOORD1;
				float3 worldPos : TEXCOORD2;
				float4 tSpace0 : TEXCOORD3;
				float4 tSpace1 : TEXCOORD4;
				float4 tSpace2 : TEXCOORD5;
				UNITY_VERTEX_INPUT_INSTANCE_ID
				UNITY_VERTEX_OUTPUT_STEREO
			};
			v2f vert( appdata_full v )
			{
				v2f o;
				UNITY_SETUP_INSTANCE_ID( v );
				UNITY_INITIALIZE_OUTPUT( v2f, o );
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO( o );
				UNITY_TRANSFER_INSTANCE_ID( v, o );
				Input customInputData;
				vertexDataFunc( v, customInputData );
				float3 worldPos = mul( unity_ObjectToWorld, v.vertex ).xyz;
				half3 worldNormal = UnityObjectToWorldNormal( v.normal );
				half3 worldTangent = UnityObjectToWorldDir( v.tangent.xyz );
				half tangentSign = v.tangent.w * unity_WorldTransformParams.w;
				half3 worldBinormal = cross( worldNormal, worldTangent ) * tangentSign;
				o.tSpace0 = float4( worldTangent.x, worldBinormal.x, worldNormal.x, worldPos.x );
				o.tSpace1 = float4( worldTangent.y, worldBinormal.y, worldNormal.y, worldPos.y );
				o.tSpace2 = float4( worldTangent.z, worldBinormal.z, worldNormal.z, worldPos.z );
				o.customPack1.xy = customInputData.uv_texcoord;
				o.customPack1.xy = v.texcoord;
				o.worldPos = worldPos;
				TRANSFER_SHADOW_CASTER_NORMALOFFSET( o )
				return o;
			}
			half4 frag( v2f IN
			#if !defined( CAN_SKIP_VPOS )
			, UNITY_VPOS_TYPE vpos : VPOS
			#endif
			) : SV_Target
			{
				UNITY_SETUP_INSTANCE_ID( IN );
				Input surfIN;
				UNITY_INITIALIZE_OUTPUT( Input, surfIN );
				surfIN.uv_texcoord = IN.customPack1.xy;
				float3 worldPos = IN.worldPos;
				half3 worldViewDir = normalize( UnityWorldSpaceViewDir( worldPos ) );
				surfIN.worldPos = worldPos;
				SurfaceOutputStandardCustom o;
				UNITY_INITIALIZE_OUTPUT( SurfaceOutputStandardCustom, o )
				surf( surfIN, o );
				#if defined( CAN_SKIP_VPOS )
				float2 vpos = IN.pos;
				#endif
				SHADOW_CASTER_FRAGMENT( IN )
			}
			ENDCG
		}
	}
	Fallback "Standard"
	// CustomEditor "AmplifyShaderEditor.MaterialInspector"
}
/*ASEBEGIN
Version=19801
Node;AmplifyShaderEditor.WorldPosInputsNode;36;-3456,656;Inherit;False;0;4;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3
Node;AmplifyShaderEditor.ComponentMaskNode;39;-3216,656;Inherit;False;True;False;True;True;1;0;FLOAT3;0,0,0;False;1;FLOAT2;0
Node;AmplifyShaderEditor.RangedFloatNode;37;-2864,736;Inherit;False;Property;_TimeScale;Time Scale;17;0;Create;True;0;0;0;False;0;False;1;1;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;38;-3152,960;Inherit;False;Property;_TileScaleSecondary;Tile Scale Secondary;21;0;Create;True;0;0;0;False;0;False;20;20;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.ColorNode;25;-1600,-1296;Half;False;Property;_ColorBlend3;Leaves 2 Color Overlay;9;0;Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;0.5566037,0.04988407,0.04988407,1;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.ColorNode;22;-1600,-1056;Half;False;Property;_ColorBlend2;Leaves 1 Color Overlay;8;0;Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;0.5188676,0.3103542,0.04650208,1;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SamplerNode;18;-2176,-1072;Inherit;True;Property;_ColorMasks;Color Masks;5;2;[Header];[NoScaleOffset];Create;True;1;COLOR MASKS;0;0;False;0;False;-1;None;7f02dac783efa274c98f34c466365989;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleDivideOpNode;40;-2800,944;Inherit;False;2;0;FLOAT2;0,0;False;1;FLOAT;0;False;1;FLOAT2;0
Node;AmplifyShaderEditor.SimpleTimeNode;42;-2704,736;Inherit;False;1;0;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;41;-3168,464;Inherit;False;Property;_TileScalePrimary;Tile Scale Primary;20;0;Create;True;0;0;0;False;0;False;55;55;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;5;-1728,-752;Half;False;Property;_Brightness;Brightness;3;0;Create;False;1;;0;0;False;0;False;1;1;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;2;-2176,-832;Inherit;True;Property;_BaseColorMap;Base Color Map;1;2;[Header];[NoScaleOffset];Create;False;1;BASE COLOR;0;0;False;0;False;-1;None;ba9abdec86b977943b695b263d8704e3;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.LerpOp;24;-1296,-1232;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.ColorNode;13;-1584,-1536;Half;False;Property;_ColorBlend1;Twig Color Overlay;7;0;Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;0,0,0,1;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleDivideOpNode;43;-2784,448;Inherit;False;2;0;FLOAT2;0,0;False;1;FLOAT;0;False;1;FLOAT2;0
Node;AmplifyShaderEditor.PannerNode;45;-2480,944;Inherit;False;3;0;FLOAT2;0,0;False;2;FLOAT2;0.05,0.05;False;1;FLOAT;1;False;1;FLOAT2;0
Node;AmplifyShaderEditor.TexturePropertyNode;44;-2176,624;Inherit;True;Property;_WindNormal;Wind Normal;16;2;[Header];[NoScaleOffset];Create;True;1;Wind;0;0;False;0;False;None;f73a8b65538c8b64c96e558c28d4d7c7;True;bump;Auto;Texture2D;-1;0;2;SAMPLER2D;0;SAMPLERSTATE;1
Node;AmplifyShaderEditor.LerpOp;23;-1136,-1536;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;6;-1424,-832;Inherit;False;2;2;0;COLOR;0,0,0,0;False;1;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.PannerNode;47;-2464,448;Inherit;False;3;0;FLOAT2;0,0;False;2;FLOAT2;0.05,0.05;False;1;FLOAT;1;False;1;FLOAT2;0
Node;AmplifyShaderEditor.SamplerNode;46;-1760,912;Inherit;True;Property;_TextureSample1;Texture Sample 1;4;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.BlendOpsNode;14;-976,-1024;Inherit;False;LinearDodge;True;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;1;False;1;COLOR;0
Node;AmplifyShaderEditor.RangedFloatNode;48;-1520,1152;Inherit;False;Property;_WindSecondaryIntensity;Wind Secondary Intensity;19;0;Create;True;0;0;0;False;0;False;0.5;0.5;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.DynamicAppendNode;50;-1408,944;Inherit;False;FLOAT4;4;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;3;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.SamplerNode;49;-1760,416;Inherit;True;Property;_TextureSample0;Texture Sample 0;7;0;Create;True;0;0;0;False;0;False;-1;None;None;True;0;False;white;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.ToggleSwitchNode;15;-720,-832;Inherit;False;Property;_SetColorOverlay;Set Color Overlay;6;0;Create;True;0;0;0;False;0;False;0;True;2;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.RangedFloatNode;17;-736,-672;Inherit;False;Property;_Desaturate;Desaturate;2;0;Create;True;0;0;0;False;0;False;0;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;4;-928,-512;Half;False;Property;_OcclusionStrengthAO;Occlusion Strength;14;0;Create;False;0;0;0;False;0;False;1;0.5;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.DynamicAppendNode;51;-1408,448;Inherit;False;FLOAT4;4;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;3;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;52;-1184,944;Inherit;False;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.DesaturateOpNode;16;-400,-832;Inherit;False;2;0;FLOAT3;0,0,0;False;1;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.OneMinusNode;8;-528,-512;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;30;-2176,0;Inherit;True;Property;_MetallicRAOGSmoothnessA;Metallic(R) AO(G) Smoothness(A;12;2;[Header];[NoScaleOffset];Create;True;1;METALLIC AO SMOOTHNESS;0;0;False;0;False;-1;cfa37c5e954232a49bd3f2d9dcff12ce;cfa37c5e954232a49bd3f2d9dcff12ce;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleAddOpNode;53;-1024,608;Inherit;False;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT4;0,0,0,0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;54;-944,752;Inherit;False;Property;_WindOverallIntensity;Wind Overall Intensity;18;0;Create;True;0;0;0;False;0;False;0.025;0.05;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;10;-304,-512;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;26;-2160,-160;Inherit;False;Property;_NormalStrength;Normal Strength;11;0;Create;False;0;0;0;False;0;False;1;0.5;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.SwizzleNode;31;-928,-16;Inherit;False;FLOAT3;0;1;2;3;1;0;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;32;-784,-80;Inherit;False;Property;_MetallicStrength;Metallic Strength;13;0;Create;False;0;0;0;False;0;False;0.5;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;34;-784,160;Half;False;Property;_SmoothnessStrength;Smoothness Strength;15;0;Create;False;0;0;0;False;0;False;0.5;0.35;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;55;-672,608;Inherit;False;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.VertexColorNode;56;-608,400;Inherit;False;0;5;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.LerpOp;11;-32,-496;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SamplerNode;27;-2176,-384;Inherit;True;Property;_NormalMap;Normal Map;10;3;[Header];[NoScaleOffset];[Normal];Create;False;1;NORMAL;0;0;False;0;False;-1;None;8d720d6d2a7c78741946b68487135317;True;0;True;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;33;-496,-64;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;35;-496,176;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;57;-384,592;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT4;0,0,0,0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;58;-352,-208;Inherit;False;Property;_Transmission;Transmission;4;0;Create;True;0;0;0;False;0;False;0.12;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.StandardSurfaceOutputNode;0;256,-384;Float;False;True;-1;2;AmplifyShaderEditor.MaterialInspector;0;0;Standard;Custom/BeechForest/TreeLeaves;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;Off;0;False;;0;False;;False;0;False;;0;False;;False;0;Custom;0.58;True;True;0;True;Opaque;;AlphaTest;ForwardOnly;12;all;True;True;True;True;0;False;;False;0;False;;255;False;;255;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;False;2;15;10;25;False;0.5;True;0;0;False;;0;False;;0;0;False;;0;False;;0;False;;0;False;;0;False;0;0,0,0,0;VertexOffset;True;False;Cylindrical;False;True;Relative;0;Standard;0;0;-1;-1;0;True;0;0;False;;-1;0;False;;0;0;0;False;0.1;False;;0;False;;False;17;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;3;FLOAT;0;False;4;FLOAT;0;False;5;FLOAT;0;False;6;FLOAT3;0,0,0;False;7;FLOAT3;0,0,0;False;8;FLOAT;0;False;9;FLOAT;0;False;10;FLOAT;0;False;13;FLOAT3;0,0,0;False;11;FLOAT3;0,0,0;False;12;FLOAT3;0,0,0;False;16;FLOAT4;0,0,0,0;False;14;FLOAT4;0,0,0,0;False;15;FLOAT3;0,0,0;False;0
WireConnection;39;0;36;0
WireConnection;40;0;39;0
WireConnection;40;1;38;0
WireConnection;42;0;37;0
WireConnection;24;0;25;0
WireConnection;24;1;22;0
WireConnection;24;2;18;2
WireConnection;43;0;39;0
WireConnection;43;1;41;0
WireConnection;45;0;40;0
WireConnection;45;1;42;0
WireConnection;23;0;13;0
WireConnection;23;1;24;0
WireConnection;23;2;18;1
WireConnection;6;0;2;0
WireConnection;6;1;5;0
WireConnection;47;0;43;0
WireConnection;47;1;42;0
WireConnection;46;0;44;0
WireConnection;46;1;45;0
WireConnection;14;0;6;0
WireConnection;14;1;23;0
WireConnection;50;0;46;1
WireConnection;50;1;46;2
WireConnection;49;0;44;0
WireConnection;49;1;47;0
WireConnection;15;0;6;0
WireConnection;15;1;14;0
WireConnection;51;0;49;1
WireConnection;51;1;49;2
WireConnection;52;0;50;0
WireConnection;52;1;48;0
WireConnection;16;0;15;0
WireConnection;16;1;17;0
WireConnection;8;0;4;0
WireConnection;53;0;51;0
WireConnection;53;1;52;0
WireConnection;10;0;8;0
WireConnection;10;1;16;0
WireConnection;31;0;30;1
WireConnection;55;0;53;0
WireConnection;55;1;54;0
WireConnection;11;0;10;0
WireConnection;11;1;16;0
WireConnection;11;2;30;2
WireConnection;27;5;26;0
WireConnection;33;0;32;0
WireConnection;33;1;31;0
WireConnection;35;0;34;0
WireConnection;35;1;30;4
WireConnection;57;0;56;1
WireConnection;57;1;55;0
WireConnection;0;0;11;0
WireConnection;0;1;27;0
WireConnection;0;3;33;0
WireConnection;0;4;35;0
WireConnection;0;6;58;0
WireConnection;0;10;2;4
WireConnection;0;11;57;0
ASEEND*/
//CHKSM=85D06A38D3755A056EA51D860C793DBDC41C1381