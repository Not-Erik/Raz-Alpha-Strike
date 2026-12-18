Shader "AlphaStrike/StreetSurface"
{
    Properties
    {
        _Brush ("Paint texture", 2D) = "white" {}
        _Border ("Hex outline", 2D) = "white" {}
        _Street ("Show hex outline", Float) = 1
        _Condition ("Structural condition", Range(0, 1)) = 1
        _Selected ("Selected deck", Float) = 0
        _SelectionColor ("Selection color", Color) = (0.83, 0.64, 0.31, 1)
        _ZWrite ("Depth write", Float) = 0
        _Offset ("Depth bias", Float) = -3
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+3" }
        Pass
        {
            ZWrite [_ZWrite]
            Offset [_Offset], [_Offset]
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_Brush);
            SAMPLER(sampler_Brush);
            TEXTURE2D(_Border);
            SAMPLER(sampler_Border);
            CBUFFER_START(UnityPerMaterial)
                half _Street;
                half _Condition;
                half _Selected;
                half4 _SelectionColor;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 color : COLOR;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = (input.uv - 0.5) * 0.96 + 0.5;
                #ifdef UNITY_COLORSPACE_GAMMA
                output.color = input.color.rgb;
                #else
                output.color = SRGBToLinear(input.color.rgb);
                #endif
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half paint = SAMPLE_TEXTURE2D(_Brush, sampler_Brush, input.positionWS.xz * 0.43).r;
                half border = SAMPLE_TEXTURE2D(_Border, sampler_Border, input.uv).r;
                half face = lerp(0.62h, 1.0h, saturate(input.normalWS.y));
                half tone = lerp(0.77h, 1.0h, _Condition);
                half3 color = lerp(input.color, _SelectionColor.rgb, 0.6h * _Selected);
                return half4(color * paint * face * tone * lerp(1.0h, lerp(0.68h, 1.0h, border), _Street), 1);
            }
            ENDHLSL
        }
    }
}
