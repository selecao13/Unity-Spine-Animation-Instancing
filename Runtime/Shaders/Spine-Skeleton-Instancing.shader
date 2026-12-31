Shader "Spine/Skeleton-Instancing" {
	Properties{

		_Cutoff("Shadow alpha cutoff", Range(0,1)) = 0.1
		[NoScaleOffset] _MainTex("Main Texture", 2D) = "black" {}
		[Toggle(_STRAIGHT_ALPHA_INPUT)] _StraightAlphaInput("Straight Alpha Texture", Int) = 0
		[HideInInspector] _StencilRef("Stencil Reference", Float) = 1.0
		[HideInInspector][Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp("Stencil Comparison", Float) = 8 // Set to Always as default
		[Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("ZTest", Float) = 4 // default LEqual, matches the previous behavior

		[HideInInspector] _AnimTex("Animation Texture", 2D) = "black" {}
		[HideInInspector] _UVTex("UV Texture", 2D) = "black" {}
		[HideInInspector] _VertColorTex("Vertex Color Texture", 2D) = "black" {}

		// Outline properties are drawn via custom editor.
		[HideInInspector] _OutlineWidth("Outline Width", Range(0,8)) = 3.0
		[HideInInspector] _OutlineColor("Outline Color", Color) = (1,1,0,1)
		[HideInInspector] _OutlineReferenceTexWidth("Reference Texture Width", Int) = 1024
		[HideInInspector] _ThresholdEnd("Outline Threshold", Range(0,1)) = 0.25
		[HideInInspector] _OutlineSmoothness("Outline Smoothness", Range(0,1)) = 1.0
		[HideInInspector][MaterialToggle(_USE8NEIGHBOURHOOD_ON)] _Use8Neighbourhood("Sample 8 Neighbours", Float) = 1
		[HideInInspector] _OutlineOpaqueAlpha("Opaque Alpha", Range(0,1)) = 1.0
		[HideInInspector] _OutlineMipLevel("Outline Mip Level", Range(0,3)) = 0

		// Petrify effect
		[HideInInspector][Toggle(_USE_GRAY)]_IfGray("Enable Gray",float) = 0
		[HideInInspector][Toggle(_USE_STONE)]_IfStone("Enable Stone",float) = 0
		[HideInInspector]_StoneTex("Stone Texture",2D) = "black"{}
		[HideInInspector]_StoneFactor("Stone Factor",Range(0,1)) = 0
		[HideInInspector]_StoneUVScale("UV Scale",Range(0,1)) = 0.2
		[HideInInspector]_GrayBlend("Gray Blend",Range(0,1)) = 0
		[HideInInspector]_Progress("Progress",Range(0,1)) = 0
		[HideInInspector]_Gray("Gray",Range(0,1)) = 0
	}

	SubShader{
		Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }

		Fog { Mode Off }
		Cull Off
		ZWrite Off
		ZTest [_ZTest]
		Blend One OneMinusSrcAlpha
		Lighting Off

		Stencil {
			Ref[_StencilRef]
			Comp[_StencilComp]
			Pass Keep
		}

		Pass {
			Name "Normal"

			HLSLPROGRAM
			#define USE_URP

			#pragma multi_compile_instancing
			#pragma shader_feature _ _STRAIGHT_ALPHA_INPUT
			#pragma shader_feature _ _USE_STONE
			#pragma shader_feature _ _USE_GRAY
			#pragma multi_compile _ _UV_ANIM
			#pragma multi_compile _ _VERTEX_COLOR_ANIM
			#pragma vertex SpineInstanceVertex
			#pragma fragment frag

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.esotericsoftware.spine.spine-unity/Runtime/spine-unity/Shaders/CGIncludes/Spine-Common.cginc"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);

			// Petrify
			TEXTURE2D(_StoneTex);
			SAMPLER(sampler_StoneTex);

			#include "Include/Spine-Instancing.hlsl"

			half4 frag(Varyings i) : SV_Target
			{
				UNITY_SETUP_INSTANCE_ID(i);
				half4 texColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);

			#if defined(_USE_GRAY)
				half _Gray = UNITY_ACCESS_INSTANCED_PROP(Props, Gray);
				half3 gray = dot(texColor.rgb, half3(0.299, 0.587, 0.114));
				gray = lerp(texColor.rgb, gray, _Gray);// grayscale
				texColor.rgb = gray;
			#endif

			#if defined(_USE_STONE)
				// Petrify
				half _StoneFactor = UNITY_ACCESS_INSTANCED_PROP(Props, StoneFactor);
				half _StoneUVScale = UNITY_ACCESS_INSTANCED_PROP(Props, StoneUVScale);
				half _GrayBlend = UNITY_ACCESS_INSTANCED_PROP(Props, GrayBlend);
				half _Progress = UNITY_ACCESS_INSTANCED_PROP(Props, Progress);
				half4 stoneColor = SAMPLE_TEXTURE2D(_StoneTex, sampler_StoneTex, i.worldPosition.xy * _StoneUVScale * 2);
				half3 grayColor = dot(texColor.rgb, half3(0.299, 0.587, 0.114));
				grayColor = lerp(texColor.rgb, grayColor, _GrayBlend);
				// Gradient
				half dist = distance(half2(0.5, 0.5), i.uv.xy);
				half range = 1 - saturate(dist * (1 - _Progress) * 500);
				range = smoothstep(0, 0.4, range);
				// Petrify color
				stoneColor.rgb = lerp(grayColor, stoneColor.rgb, _StoneFactor);
				texColor.rgb = lerp(texColor.rgb, stoneColor.rgb, range);
			#endif
			#if defined(_STRAIGHT_ALPHA_INPUT)
				texColor.rgb *= texColor.a;
			#endif
				return texColor * i.vertexColor;
			}
			ENDHLSL
		}

		// Drawn only by SpineInstancingDepthFeature (ShaderTagId "SpineDepthOnly" + renderingLayerMask bit).
		Pass {
			Name "DepthOnly"
			Tags { "LightMode" = "SpineDepthOnly" }

			ColorMask 0
			ZWrite On
			ZTest LEqual
			Cull Off

			HLSLPROGRAM
			#define USE_URP

			#pragma multi_compile_instancing
			#pragma multi_compile _ _UV_ANIM
			#pragma multi_compile _ _VERTEX_COLOR_ANIM
			#pragma vertex SpineInstanceVertex
			#pragma fragment frag

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.esotericsoftware.spine.spine-unity/Runtime/spine-unity/Shaders/CGIncludes/Spine-Common.cginc"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);

			#include "Include/Spine-Instancing.hlsl"

			half4 frag(Varyings i) : SV_Target
			{
				UNITY_SETUP_INSTANCE_ID(i);
				half4 texColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
				texColor.a *= i.vertexColor.a;
				clip(texColor.a - 0.8);
				return 0;
			}
			ENDHLSL
		}
	}
	CustomEditor "SpineShaderWithOutlineGUI"
}
