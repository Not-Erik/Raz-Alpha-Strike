Shader "AlphaStrike/WaterSurface"
{
    Properties
    {
        _WaterColor ("Water Color", Color) = (0.51, 0.78, 0.90, 1)
        _Border ("Baked Hex Border", 2D) = "white" {}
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
            CBUFFER_START(UnityPerMaterial)
                half4 _WaterColor;
            CBUFFER_END
            struct VertexInput { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct VertexOutput { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            VertexOutput Vertex(VertexInput input)
            {
                VertexOutput output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }
            half4 Fragment(VertexOutput input) : SV_Target
            {
                return _WaterColor * SAMPLE_TEXTURE2D(_Border, sampler_Border, input.uv);
            }
            ENDHLSL
        }
    }
}
