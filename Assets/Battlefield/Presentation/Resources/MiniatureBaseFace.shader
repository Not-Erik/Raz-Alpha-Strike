Shader "AlphaStrike/MiniatureBaseFace"
{
    Properties
    {
        _Tint("Team tint", Color) = (.3,.45,.7,1)
        _Opacity("Opacity", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Opacity;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 edge = min(input.uv, 1 - input.uv);
                float inset = min(edge.x, edge.y);
                float face = smoothstep(-.012, .012, inset);
                // A tight falloff gives the face a soft halo on cameras without a bloom post pass.
                float bloom = .20 * smoothstep(-.16, 0, inset) * (1 - face);
                half3 tint = _Tint.rgb / max(.1h, max(_Tint.r, max(_Tint.g, _Tint.b)));
                half3 emission = tint * lerp(.83h, 1.18h, saturate(input.uv.y));
                return half4(emission, (face + bloom) * _Opacity);
            }
            ENDHLSL
        }
    }
}
