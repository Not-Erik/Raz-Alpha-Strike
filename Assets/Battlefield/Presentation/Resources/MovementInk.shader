Shader "AlphaStrike/Movement Ink"
{
    Properties
    {
        _DashRepeat ("Dash repeat", Float) = 0
        _InkGain ("Ink gain", Float) = 1.1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _DashRepeat;
                float _InkGain;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (_DashRepeat > 0) clip(0.56 - frac(input.uv.x * _DashRepeat));
                #ifndef UNITY_COLORSPACE_GAMMA
                input.color.rgb = SRGBToLinear(input.color.rgb);
                #endif
                // Keep the palette color in mesh data. Brighten this shared unlit pass only.
                input.color.rgb = saturate(input.color.rgb * _InkGain);
                return input.color;
            }
            ENDHLSL
        }
    }
}
