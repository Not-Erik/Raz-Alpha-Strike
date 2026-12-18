Shader "AlphaStrike/WaterSurface"
{
    Properties
    {
        _WaterColor ("Water Color", Color) = (0.51, 0.78, 0.90, 1)
        _Border ("Baked Hex Border", 2D) = "white" {}
        _SurfacePattern ("Static Ripple Pattern", 2D) = "white" {}
        _PatternTiling ("Ripple Repetitions", Float) = 0.1283
        _PatternStrength ("Ripple Strength", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+1" "RenderType" = "Opaque" }
        Pass
        {
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Border);
            SAMPLER(sampler_Border);
            TEXTURE2D(_SurfacePattern); SAMPLER(sampler_SurfacePattern);
            CBUFFER_START(UnityPerMaterial)
                half4 _WaterColor;
                float _PatternTiling, _PatternStrength;
            CBUFFER_END
            struct VertexInput { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct VertexOutput { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 world : TEXCOORD1; };
            VertexOutput Vertex(VertexInput input)
            {
                VertexOutput output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.world = world.xz;
                output.uv = input.uv;
                return output;
            }
            half4 Fragment(VertexOutput input) : SV_Target
            {
                half4 tinted = _WaterColor * SAMPLE_TEXTURE2D(_Border, sampler_Border, input.uv);
                half light = SAMPLE_TEXTURE2D(_SurfacePattern, sampler_SurfacePattern, input.world * _PatternTiling).g;
                tinted.rgb *= 1 + _PatternStrength * (light - .46h);
                return tinted;
            }
            ENDHLSL
        }
    }
}
