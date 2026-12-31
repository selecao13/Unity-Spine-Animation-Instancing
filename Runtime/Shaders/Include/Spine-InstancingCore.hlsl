#ifndef SPINE_INSTANCING_CORE_INCLUDED
#define SPINE_INSTANCING_CORE_INCLUDED

TEXTURE2D(_AnimTex);
SAMPLER(sampler_AnimTex);
float4 _AnimTex_TexelSize;

TEXTURE2D(_UVTex);
SAMPLER(sampler_UVTex);

TEXTURE2D(_VertColorTex);
SAMPLER(sampler_VertColorTex);

float4 GetUV(uint vertexID, float frameIndex)
{
	int2 texcoord;
	texcoord.x = int(round(frameIndex));
	texcoord.y = vertexID;
	return LOAD_TEXTURE2D(_UVTex, texcoord);
}

half4 GetVertColor(uint vertexID, float frameIndex)
{
	int2 texcoord;
	texcoord.x = int(round(frameIndex));
	texcoord.y = vertexID;
	return LOAD_TEXTURE2D(_VertColorTex, texcoord);
}

float3 GetVertextPos(uint vertexID, float frameIndex, float preAniFrame, float transition)
{
	int prevFrame = int(frameIndex);
	int nextFrame = prevFrame + 1;
	// LOAD_TEXTURE2D takes integer pixel coordinates, while SAMPLE_TEXTURE2D needs normalized UVs
	// Conversion: (intCoord + 0.5) * texelSize.xy, the +0.5 offsets to the texel center
	float vid = (float)vertexID;
	float2 uvPrev = float2(prevFrame + 0.5, vid + 0.5) * _AnimTex_TexelSize.xy;
	float2 uvNext = float2(nextFrame + 0.5, vid + 0.5) * _AnimTex_TexelSize.xy;
	float4 localPosPev = SAMPLE_TEXTURE2D_LOD(_AnimTex, sampler_AnimTex, uvPrev, 0);
	float4 localPosNext = SAMPLE_TEXTURE2D_LOD(_AnimTex, sampler_AnimTex, uvNext, 0);
	float4 curPos = lerp(localPosPev, localPosNext, frameIndex - prevFrame);
	if (preAniFrame >= 0)
	{
		float2 uvPreAni = float2(preAniFrame + 0.5, vid + 0.5) * _AnimTex_TexelSize.xy;
		float4 preAnimPos = SAMPLE_TEXTURE2D_LOD(_AnimTex, sampler_AnimTex, uvPreAni, 0);
		curPos = lerp(curPos, preAnimPos, 1.0 - transition);
	}
	half visible = lerp(localPosPev.w, localPosNext.w, round(frameIndex) - prevFrame);
	curPos *= visible;
	return curPos.xyz;
}

#endif
