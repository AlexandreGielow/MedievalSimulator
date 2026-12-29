// Made with Amplify Shader Editor v1.9.8.1
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "Custom/BeechForest/Grass_BuiltIn"
{
	Properties
	{
		_Cutoff( "Mask Clip Value", Float ) = 0.61
		[Header(BASE COLOR)][NoScaleOffset]_BaseColorMap("Base Color Map", 2D) = "white" {}
		_Desaturate("Desaturate", Range( 0 , 1)) = 0
		_ColorBlend1("Color Blend 1", Color) = (1,1,1,0)
		_Brightness1("Brightness 1", Range( 0 , 4)) = 1
		_ColorBlend2("Color Blend 2", Color) = (1,1,1,0)
		_Brightness2("Brightness 2", Range( 0 , 4)) = 1
		_Transmission("Transmission", Float) = 0
		[Header(NORMAL)][NoScaleOffset][Normal]_NormalMap("Normal Map", 2D) = "bump" {}
		_NormalStrength("Normal Strength", Range( 0 , 2)) = 1
		[Header(METALLIC AO SMOOTHNESS)][NoScaleOffset]_MetallicRAOGSmoothnessA("Metallic(R) AO(G) Smoothness(A", 2D) = "white" {}
		_OcclusionStrengthAO("Occlusion Strength", Range( 0 , 2)) = 1
		_SmoothnessStrength("Smoothness Strength", Range( 0 , 1)) = 0.5
		[Header(WIND)]_WindGeneralMultiplier("Wind General Multiplier", Float) = 1
		_WindIntensity("Wind Intensity", Vector) = (12,4,0,0)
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

		uniform float4 _WindIntensity;
		uniform half _WindGeneralMultiplier;
		uniform sampler2D _NormalMap;
		uniform float _NormalStrength;
		uniform half _OcclusionStrengthAO;
		uniform half4 _ColorBlend2;
		uniform half _Brightness2;
		uniform half4 _ColorBlend1;
		uniform half _Brightness1;
		uniform sampler2D _MetallicRAOGSmoothnessA;
		uniform sampler2D _BaseColorMap;
		uniform float _Desaturate;
		uniform half _SmoothnessStrength;
		uniform float _Transmission;
		uniform float _Cutoff = 0.61;


		float3 mod2D289( float3 x ) { return x - floor( x * ( 1.0 / 289.0 ) ) * 289.0; }

		float2 mod2D289( float2 x ) { return x - floor( x * ( 1.0 / 289.0 ) ) * 289.0; }

		float3 permute( float3 x ) { return mod2D289( ( ( x * 34.0 ) + 1.0 ) * x ); }

		float snoise( float2 v )
		{
			const float4 C = float4( 0.211324865405187, 0.366025403784439, -0.577350269189626, 0.024390243902439 );
			float2 i = floor( v + dot( v, C.yy ) );
			float2 x0 = v - i + dot( i, C.xx );
			float2 i1;
			i1 = ( x0.x > x0.y ) ? float2( 1.0, 0.0 ) : float2( 0.0, 1.0 );
			float4 x12 = x0.xyxy + C.xxzz;
			x12.xy -= i1;
			i = mod2D289( i );
			float3 p = permute( permute( i.y + float3( 0.0, i1.y, 1.0 ) ) + i.x + float3( 0.0, i1.x, 1.0 ) );
			float3 m = max( 0.5 - float3( dot( x0, x0 ), dot( x12.xy, x12.xy ), dot( x12.zw, x12.zw ) ), 0.0 );
			m = m * m;
			m = m * m;
			float3 x = 2.0 * frac( p * C.www ) - 1.0;
			float3 h = abs( x ) - 0.5;
			float3 ox = floor( x + 0.5 );
			float3 a0 = x - ox;
			m *= 1.79284291400159 - 0.85373472095314 * ( a0 * a0 + h * h );
			float3 g;
			g.x = a0.x * x0.x + h.x * x0.y;
			g.yz = a0.yz * x12.xz + h.yz * x12.yw;
			return 130.0 * dot( m, g );
		}


		void vertexDataFunc( inout appdata_full v, out Input o )
		{
			UNITY_INITIALIZE_OUTPUT( Input, o );
			float3 ase_positionWS = mul( unity_ObjectToWorld, v.vertex );
			float4 appendResult65 = (float4(ase_positionWS.y , ase_positionWS.x , 0.0 , 0.0));
			float2 temp_cast_0 = (( 1.0 * 0.5 )).xx;
			float2 panner68 = ( 1.0 * _Time.y * temp_cast_0 + appendResult65.xy);
			float simplePerlin2D70 = snoise( panner68 );
			simplePerlin2D70 = simplePerlin2D70*0.5 + 0.5;
			v.vertex.xyz += ( ( ( ( ( ( sin( ( ( appendResult65 + simplePerlin2D70 ) * ( 2.0 * 2.0 ) ) ) * v.texcoord.xy.y ) * 0.1 ) * v.color.r ) * _WindIntensity ) * 0.05 ) * _WindGeneralMultiplier ).xyz;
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
			float2 uv_MetallicRAOGSmoothnessA30 = i.uv_texcoord;
			float4 tex2DNode30 = tex2D( _MetallicRAOGSmoothnessA, uv_MetallicRAOGSmoothnessA30 );
			float4 lerpResult358 = lerp( ( _ColorBlend2 * _Brightness2 ) , ( _ColorBlend1 * _Brightness1 ) , tex2DNode30.b);
			float2 uv_BaseColorMap2 = i.uv_texcoord;
			float4 tex2DNode2 = tex2D( _BaseColorMap, uv_BaseColorMap2 );
			float3 desaturateInitialColor16 = ( lerpResult358 * tex2DNode2 ).rgb;
			float desaturateDot16 = dot( desaturateInitialColor16, float3( 0.299, 0.587, 0.114 ));
			float3 desaturateVar16 = lerp( desaturateInitialColor16, desaturateDot16.xxx, _Desaturate );
			float3 lerpResult11 = lerp( ( ( 1.0 - _OcclusionStrengthAO ) * desaturateVar16 ) , desaturateVar16 , tex2DNode30.g);
			o.Albedo = lerpResult11;
			o.Smoothness = ( _SmoothnessStrength * tex2DNode30.a );
			float3 temp_cast_1 = (_Transmission).xxx;
			o.Transmission = temp_cast_1;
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
Node;AmplifyShaderEditor.WorldPosInputsNode;63;-3472,448;Inherit;True;0;4;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3
Node;AmplifyShaderEditor.RangedFloatNode;66;-3216,800;Inherit;False;Constant;_Float0;Float 0;17;0;Create;True;0;0;0;False;0;False;1;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;67;-3008,672;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0.5;False;1;FLOAT;0
Node;AmplifyShaderEditor.DynamicAppendNode;65;-2992,480;Inherit;False;FLOAT4;4;0;FLOAT;0;False;1;FLOAT;0;False;2;FLOAT;0;False;3;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.PannerNode;68;-2768,576;Inherit;True;3;0;FLOAT2;0,0;False;2;FLOAT2;0,0;False;1;FLOAT;1;False;1;FLOAT2;0
Node;AmplifyShaderEditor.NoiseGeneratorNode;70;-2496,576;Inherit;False;Simplex2D;True;False;2;0;FLOAT2;0,0;False;1;FLOAT;1;False;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;71;-2464,800;Inherit;False;Constant;_Float1;Float 1;17;0;Create;True;0;0;0;False;0;False;2;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleAddOpNode;69;-2240,480;Inherit;False;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;72;-2272,800;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;2;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;73;-1920,624;Inherit;True;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.TextureCoordinatesNode;76;-1632,912;Inherit;False;0;-1;2;3;2;SAMPLER2D;;False;0;FLOAT2;1,1;False;1;FLOAT2;0,0;False;5;FLOAT2;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.SinOpNode;74;-1584,608;Inherit;True;1;0;FLOAT4;0,0,0,0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;5;-2176,-976;Half;False;Property;_Brightness1;Brightness 1;4;0;Create;False;1;;0;0;False;0;False;1;1.2;0;4;0;1;FLOAT;0
Node;AmplifyShaderEditor.ColorNode;22;-2176,-1232;Half;False;Property;_ColorBlend1;Color Blend 1;3;0;Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;0.810953,0.9529411,0.9326572,1;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.RangedFloatNode;360;-2176,-1424;Half;False;Property;_Brightness2;Brightness 2;6;0;Create;False;1;;0;0;False;0;False;1;1.8;0;4;0;1;FLOAT;0
Node;AmplifyShaderEditor.ColorNode;359;-2176,-1680;Half;False;Property;_ColorBlend2;Color Blend 2;5;0;Create;False;1;BASE COLOR;0;0;False;0;False;1,1,1,0;1,1,1,1;True;True;0;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;75;-1296,624;Inherit;True;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;78;-1248,912;Inherit;False;Constant;_Float2;Float 2;17;0;Create;True;0;0;0;False;0;False;0.1;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;361;-1856,-1120;Inherit;False;2;2;0;COLOR;0,0,0,0;False;1;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;362;-1856,-1568;Inherit;False;2;2;0;COLOR;0,0,0,0;False;1;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.SamplerNode;30;-2176,0;Inherit;True;Property;_MetallicRAOGSmoothnessA;Metallic(R) AO(G) Smoothness(A;10;2;[Header];[NoScaleOffset];Create;True;1;METALLIC AO SMOOTHNESS;0;0;False;0;False;-1;None;d8771493d5a6c0a4690edbe62fe9471c;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.VertexColorNode;81;-960,912;Inherit;False;0;5;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;77;-976,624;Inherit;True;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.LerpOp;358;-1616,-1024;Inherit;False;3;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;2;FLOAT;0;False;1;COLOR;0
Node;AmplifyShaderEditor.SamplerNode;2;-2176,-800;Inherit;True;Property;_BaseColorMap;Base Color Map;1;2;[Header];[NoScaleOffset];Create;False;1;BASE COLOR;0;0;False;0;False;-1;None;8d7dcb5fd1f06c34ea661a4f229466a0;True;0;False;white;Auto;False;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;COLOR;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.RangedFloatNode;17;-736,-672;Inherit;False;Property;_Desaturate;Desaturate;2;0;Create;True;0;0;0;False;0;False;0;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;4;-928,-512;Half;False;Property;_OcclusionStrengthAO;Occlusion Strength;12;0;Create;False;0;0;0;False;0;False;1;0;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;6;-1424,-832;Inherit;False;2;2;0;COLOR;0,0,0,0;False;1;COLOR;0,0,0,0;False;1;COLOR;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;79;-688,624;Inherit;True;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.Vector4Node;83;-624,976;Inherit;False;Property;_WindIntensity;Wind Intensity;15;0;Create;True;0;0;0;False;0;False;12,4,0,0;20,4,0,0;0;5;FLOAT4;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4
Node;AmplifyShaderEditor.DesaturateOpNode;16;-400,-832;Inherit;False;2;0;FLOAT3;0,0,0;False;1;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.OneMinusNode;8;-528,-512;Inherit;False;1;0;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;82;-352,800;Inherit;False;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT4;0,0,0,0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;85;-288,976;Inherit;False;Constant;_Float3;Float 3;17;0;Create;True;0;0;0;False;0;False;0.05;0;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;10;-304,-512;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;34;-784,160;Half;False;Property;_SmoothnessStrength;Smoothness Strength;13;0;Create;False;0;0;0;False;0;False;0.5;1;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;84;-32,800;Inherit;False;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;88;-96,1136;Half;False;Property;_WindGeneralMultiplier;Wind General Multiplier;14;1;[Header];Create;False;1;WIND;0;0;False;0;False;1;0.4;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.RangedFloatNode;26;-2160,-160;Inherit;False;Property;_NormalStrength;Normal Strength;9;0;Create;False;0;0;0;False;0;False;1;0.777;0;2;0;1;FLOAT;0
Node;AmplifyShaderEditor.SwizzleNode;31;-928,-16;Inherit;False;FLOAT3;0;1;2;3;1;0;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.RangedFloatNode;32;-784,-80;Inherit;False;Property;_MetallicStrength;Metallic Strength;11;0;Create;False;0;0;0;False;0;False;0.5;0;0;1;0;1;FLOAT;0
Node;AmplifyShaderEditor.LerpOp;11;-32,-496;Inherit;False;3;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT;0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;33;-496,-64;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT3;0,0,0;False;1;FLOAT3;0
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;35;-496,176;Inherit;False;2;2;0;FLOAT;0;False;1;FLOAT;0;False;1;FLOAT;0
Node;AmplifyShaderEditor.SamplerNode;27;-2176,-384;Inherit;True;Property;_NormalMap;Normal Map;8;3;[Header];[NoScaleOffset];[Normal];Create;False;1;NORMAL;0;0;False;0;False;-1;None;22bfd5a1430f69741bf9664228c4c281;True;0;True;bump;Auto;True;Object;-1;Auto;Texture2D;8;0;SAMPLER2D;;False;1;FLOAT2;0,0;False;2;FLOAT;0;False;3;FLOAT2;0,0;False;4;FLOAT2;0,0;False;5;FLOAT;1;False;6;FLOAT;0;False;7;SAMPLERSTATE;;False;6;FLOAT3;0;FLOAT;1;FLOAT;2;FLOAT;3;FLOAT;4;FLOAT3;5
Node;AmplifyShaderEditor.SimpleMultiplyOpNode;86;272,800;Inherit;True;2;2;0;FLOAT4;0,0,0,0;False;1;FLOAT;0;False;1;FLOAT4;0
Node;AmplifyShaderEditor.RangedFloatNode;90;-704,384;Inherit;False;Property;_Transmission;Transmission;7;0;Create;True;0;0;0;False;0;False;0;1;0;0;0;1;FLOAT;0
Node;AmplifyShaderEditor.StandardSurfaceOutputNode;0;656,496;Float;False;True;-1;2;AmplifyShaderEditor.MaterialInspector;0;0;Standard;Custom/BeechForest/Grass;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;False;Off;0;False;;0;False;;False;0;False;;0;False;;False;0;Custom;0.61;True;True;0;True;Opaque;;AlphaTest;ForwardOnly;12;all;True;True;True;True;0;False;;False;0;False;;255;False;;255;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;0;False;;False;2;15;10;25;False;0.5;True;0;0;False;;0;False;;0;0;False;;0;False;;0;False;;0;False;;0;False;0;0,0,0,0;VertexOffset;True;False;Cylindrical;False;True;Relative;0;Standard;0;-1;-1;-1;0;True;0;0;False;;-1;0;False;;0;0;0;False;0.1;False;;0;False;;False;17;0;FLOAT3;0,0,0;False;1;FLOAT3;0,0,0;False;2;FLOAT3;0,0,0;False;3;FLOAT;0;False;4;FLOAT;0;False;5;FLOAT;0;False;6;FLOAT3;0,0,0;False;7;FLOAT3;0,0,0;False;8;FLOAT;0;False;9;FLOAT;0;False;10;FLOAT;0;False;13;FLOAT3;0,0,0;False;11;FLOAT3;0,0,0;False;12;FLOAT3;0,0,0;False;16;FLOAT4;0,0,0,0;False;14;FLOAT4;0,0,0,0;False;15;FLOAT3;0,0,0;False;0
WireConnection;67;0;66;0
WireConnection;65;0;63;2
WireConnection;65;1;63;1
WireConnection;68;0;65;0
WireConnection;68;2;67;0
WireConnection;70;0;68;0
WireConnection;69;0;65;0
WireConnection;69;1;70;0
WireConnection;72;0;71;0
WireConnection;73;0;69;0
WireConnection;73;1;72;0
WireConnection;74;0;73;0
WireConnection;75;0;74;0
WireConnection;75;1;76;2
WireConnection;361;0;22;0
WireConnection;361;1;5;0
WireConnection;362;0;359;0
WireConnection;362;1;360;0
WireConnection;77;0;75;0
WireConnection;77;1;78;0
WireConnection;358;0;362;0
WireConnection;358;1;361;0
WireConnection;358;2;30;3
WireConnection;6;0;358;0
WireConnection;6;1;2;0
WireConnection;79;0;77;0
WireConnection;79;1;81;1
WireConnection;16;0;6;0
WireConnection;16;1;17;0
WireConnection;8;0;4;0
WireConnection;82;0;79;0
WireConnection;82;1;83;0
WireConnection;10;0;8;0
WireConnection;10;1;16;0
WireConnection;84;0;82;0
WireConnection;84;1;85;0
WireConnection;31;0;30;1
WireConnection;11;0;10;0
WireConnection;11;1;16;0
WireConnection;11;2;30;2
WireConnection;33;0;32;0
WireConnection;33;1;31;0
WireConnection;35;0;34;0
WireConnection;35;1;30;4
WireConnection;27;5;26;0
WireConnection;86;0;84;0
WireConnection;86;1;88;0
WireConnection;0;0;11;0
WireConnection;0;1;27;0
WireConnection;0;4;35;0
WireConnection;0;6;90;0
WireConnection;0;10;2;4
WireConnection;0;11;86;0
ASEEND*/
//CHKSM=E6CEEA6613D88BB338C18E1AE669CE56E3B257FD