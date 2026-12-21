Shader "AlphaStrike/Strategic Atlas"
{
    Properties
    {
        _WorldPerUi ("World units per UI unit", Float) = 1
        _Grid ("Grid material", Float) = 0
        _Pulse ("Invasion marker pulse", Float) = 0
        _Opacity ("Marker opacity", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _WorldPerUi;
                float _Grid;
                float _Pulse;
                float _Opacity;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 screenOffset : TEXCOORD0;
                half4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 world : TEXCOORD0;
                half4 color : COLOR;
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                world.xy += input.screenOffset * _WorldPerUi;
                output.positionCS = TransformWorldToHClip(world);
                output.world = world.xy;
                output.color = input.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                    output.color.rgb = SRGBToLinear(output.color.rgb);
                #endif
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                if (_Grid > .5)
                {
                    float q = input.world.x / 8.6602540378;
                    float r = input.world.y * .1 - q * .5;
                    float3 cube = float3(q, r, -q - r);
                    float3 cell = floor(cube + .5);
                    float3 error = abs(cell - cube);
                    if (error.x >= error.y && error.x >= error.z) cell.x = -cell.y - cell.z;
                    else if (error.y >= error.z) cell.y = -cell.x - cell.z;
                    float2 center = float2(cell.x * 8.6602540378, (cell.y + cell.x * .5) * 10);
                    float2 delta = abs(input.world - center);
                    float edge = abs(5 - max(delta.y, dot(delta, float2(.8660254038, .5))));
                    input.color.a *= 1 - smoothstep(_WorldPerUi * .22, _WorldPerUi * .70, edge);
                }
                input.color.a *= _Opacity * lerp(1, .76 + .24 * sin(_Time.y * 4), _Pulse);
                return input.color;
            }
            ENDHLSL
        }
    }
}
