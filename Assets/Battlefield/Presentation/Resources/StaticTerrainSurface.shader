Shader "AlphaStrike/Static Terrain Surface"
{
    Properties
    {
        _BaseMap ("Terrain Texture", 2D) = "white" {}
        _BaseColor ("Surface Tint", Color) = (1,1,1,1)
        _Border ("Baked Hex Border", 2D) = "white" {}
        _Tiling ("World Repetitions", Float) = 0.1283
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "TerrainForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Border); SAMPLER(sampler_Border);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Tiling;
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
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.world.xz * _Tiling).rgb * _BaseColor.rgb;
                half ink = SAMPLE_TEXTURE2D(_Border, sampler_Border, input.border).r;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.world));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(input.world);
                #endif
                Light sun = GetMainLight(shadowCoord);
                half light = .36h * saturate(dot(normalize(input.normal), sun.direction)) * lerp(.4h, 1.0h, sun.shadowAttenuation);
                return half4(MixFog(albedo * ink * (.64h + sun.color * light), input.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
