Shader "AlphaStrike/WaterSurface"
{
    Properties
    {
        _WaterColor ("Water Color", Color) = (0.51, 0.78, 0.90, 1)
        _Border ("Baked Hex Border", 2D) = "white" {}
        [PerRendererData] _Selected ("Selected water", Float) = 0
        _BaseMap ("Parallax albedo", 2D) = "white" {}
        _NormalMap ("Parallax normal", 2D) = "bump" {}
        _HeightMap ("Parallax height", 2D) = "gray" {}
        _Tiling ("World repetitions", Float) = 0.1283
        _NormalStrength ("Normal strength", Float) = 1
        _ParallaxDepth ("UV depth", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+1" "RenderType" = "Opaque" }
        Pass
        {
            ZWrite On
            Offset 0, -1
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Border);
            SAMPLER(sampler_Border);
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "ParallaxSampling.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _WaterColor;
                float _Tiling, _NormalStrength, _ParallaxDepth, _Selected;
            CBUFFER_END
            struct VertexInput { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float3 normalOS : NORMAL; };
            struct VertexOutput { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; half top : TEXCOORD2; };
            VertexOutput Vertex(VertexInput input)
            {
                VertexOutput output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.world = world;
                output.uv = input.uv;
                output.top = saturate(input.normalOS.y);
                return output;
            }
            half4 Fragment(VertexOutput input) : SV_Target
            {
                half border = SAMPLE_TEXTURE2D(_Border, sampler_Border, input.uv).r;
                half4 tinted = _WaterColor * border;
                if (input.top < .5h) return half4(tinted.rgb * .68h, tinted.a);
                if (_ParallaxDepth > 0)
                {
                    const half3 up = half3(0, 1, 0);
                    half3 relief;
                    half3 ripple = SampleTerrain(input.world, up, float3(1, 0, 0), float3(0, 0, 1),
                        input.world.xz * _Tiling, _ParallaxDepth, _NormalStrength, relief);
                    tinted.rgb *= .95h + ripple.g * .20h + dot(relief - up, half3(.35h, .75h, .4h)) * .55h;
                }
                half3 amber = half3(.8314h, .6392h, .3098h);
                #ifndef UNITY_COLORSPACE_GAMMA
                amber = SRGBToLinear(amber);
                #endif
                tinted.rgb = lerp(tinted.rgb, amber * border, _Selected * .6h);
                return tinted;
            }
            ENDHLSL
        }
    }
}
