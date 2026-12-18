#ifndef ALPHA_STRIKE_PARALLAX_INCLUDED
#define ALPHA_STRIKE_PARALLAX_INCLUDED
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
TEXTURE2D(_HeightMap); SAMPLER(sampler_HeightMap);
TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

half3 SampleTerrain(float3 world, float3 normal, float3 tangent, float3 bitangent,
    float2 uv, float depth, float strength, out half3 relief)
{
    float3 view = GetWorldSpaceNormalizeViewDir(world);
    float height = SAMPLE_TEXTURE2D(_HeightMap, sampler_HeightMap, uv).r - .5;
    float2 travel = float2(dot(view, tangent), dot(view, bitangent)) / max(abs(dot(view, normal)), .4);
    uv += clamp(travel * (height * depth), -.025, .025);
    half3 detail = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));
    detail = normalize(half3(detail.xy * strength, max(detail.z, .01h)));
    relief = normalize(tangent * detail.x + bitangent * detail.y + normal * detail.z);
    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
}
#endif
