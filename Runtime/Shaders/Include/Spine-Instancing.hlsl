#ifndef SPINE_INSTANCING_INCLUDED
#define SPINE_INSTANCING_INCLUDED

#include "Spine-InstancingCore.hlsl"

// Per-instance properties (written through MaterialPropertyBlock by AnimationState.Apply / SkeletonInstancing).
// Stone/Gray properties are kept instanced for compatibility with per-instance MaterialPropertyBlock overrides.
UNITY_INSTANCING_BUFFER_START(Props)
	UNITY_DEFINE_INSTANCED_PROP(float, FrameIndex)
	UNITY_DEFINE_INSTANCED_PROP(float, PreAnimIndex)
	UNITY_DEFINE_INSTANCED_PROP(float, TransitionProgress)
	UNITY_DEFINE_INSTANCED_PROP(float, FlipX)
	UNITY_DEFINE_INSTANCED_PROP(half, StoneFactor)
	UNITY_DEFINE_INSTANCED_PROP(half, StoneUVScale)
	UNITY_DEFINE_INSTANCED_PROP(half, GrayBlend)
	UNITY_DEFINE_INSTANCED_PROP(half, Progress)
	UNITY_DEFINE_INSTANCED_PROP(half, Gray)
UNITY_INSTANCING_BUFFER_END(Props)

struct Varyings
{
	float4 	pos 				: SV_POSITION;
	float2 	uv 					: TEXCOORD0;
	float3 	worldPosition 		: TEXCOORD1;
	half4  	vertexColor 		: COLOR;
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Attributes
{
	uint vertexID : SV_VertexID;
	float2 uv : TEXCOORD0;
	float2 uv2 : TEXCOORD1;
	half4 vertexColor : COLOR;
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

Varyings SpineInstanceVertex(Attributes v)
{
	Varyings o;
	UNITY_SETUP_INSTANCE_ID(v);
	UNITY_TRANSFER_INSTANCE_ID(v, o);

	float frameIndex = UNITY_ACCESS_INSTANCED_PROP(Props, FrameIndex);
	float preAniFrame = UNITY_ACCESS_INSTANCED_PROP(Props, PreAnimIndex);
	float transition = UNITY_ACCESS_INSTANCED_PROP(Props, TransitionProgress);
	float3 localPos = GetVertextPos(v.vertexID, frameIndex, preAniFrame, transition);

#if defined(_UV_ANIM)
	if (v.uv2.y > 0)
	{
		float4 uvData = GetUV(v.uv2.y, frameIndex);
		o.uv = uvData.xy;
		localPos.xy = uvData.zw;
	}
	else
	{
		o.uv = v.uv;
	}
#else
	o.uv = v.uv;
#endif
#if defined(_VERTEX_COLOR_ANIM)
	o.vertexColor = PMAGammaToTargetSpace(GetVertColor(v.uv2.x, frameIndex));
#else
	o.vertexColor = v.vertexColor;
#endif
	half flipX = UNITY_ACCESS_INSTANCED_PROP(Props, FlipX);
	localPos.x *= flipX;
	o.pos = TransformObjectToHClip(localPos.xyz);
	o.worldPosition = TransformObjectToWorld(localPos.xyz);
	return o;
}

#endif
