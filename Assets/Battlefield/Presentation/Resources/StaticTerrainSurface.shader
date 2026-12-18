Shader "AlphaStrike/Static Terrain Surface"
{
    Properties
    {
        _BaseMap ("Parallax albedo", 2D) = "white" {}
        _NormalMap ("Parallax normal", 2D) = "bump" {}
        _HeightMap ("Parallax height", 2D) = "gray" {}
        _Tiling ("World repetitions", Float) = 0.1283
        _NormalStrength ("Normal strength", Float) = 1
        _ParallaxDepth ("UV depth", Float) = 0
        _Wall ("Vertical projection", Float) = 0
        _BaseColor ("Surface Tint", Color) = (1,1,1,1)
        _Border ("Baked Hex Border", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "TerrainForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ParallaxSampling.hlsl"
            TEXTURE2D(_Border); SAMPLER(sampler_Border);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Tiling, _NormalStrength, _ParallaxDepth, _Wall;
            CBUFFER_END

            struct Input { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; float2 border:TEXCOORD2; half fog:TEXCOORD3; };
            Output Vertex(Input input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Output o;
                o.world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.border = input.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Fragment(Output input):SV_Target
            {
                float3 normal = normalize(input.normal);
                float3 tangent = _Wall > .5 ? normalize(cross(float3(0, 1, 0), normal)) : float3(1, 0, 0);
                float3 bitangent = _Wall > .5 ? float3(0, 1, 0) : float3(0, 0, 1);
                float2 uv = float2(dot(input.world, tangent), dot(input.world, bitangent)) * _Tiling;
                half3 relief;
                half3 albedo = SampleTerrain(input.world, normal, tangent, bitangent, uv, _ParallaxDepth, _NormalStrength, relief) * _BaseColor.rgb;
                half ink = SAMPLE_TEXTURE2D(_Border, sampler_Border, input.border).r;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.world));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(input.world);
                #endif
                Light sun = GetMainLight(shadowCoord);
                half visibility = lerp(1.0h, sun.shadowAttenuation, .65h);
                half diffuse = saturate(dot(normal, sun.direction) * .5h + .5h);
                half detailLight = clamp(dot(relief - normal, sun.direction) * .65h, -.16h, .16h);
                half3 light = .78h + .22h * diffuse * visibility * sun.color + detailLight * visibility;
                return half4(MixFog(albedo * ink * light, input.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
