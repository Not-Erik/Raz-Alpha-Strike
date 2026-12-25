Shader "AlphaStrike/StreetSurface"
{
    Properties
    {
        _Brush ("Paint texture", 2D) = "white" {}
        _BaseMap ("Parallax albedo", 2D) = "white" {}
        _NormalMap ("Parallax normal", 2D) = "bump" {}
        _HeightMap ("Parallax height", 2D) = "gray" {}
        _Tiling ("World repetitions", Float) = 0.1283
        _NormalStrength ("Normal strength", Float) = 1
        _ParallaxDepth ("UV depth", Float) = 0
        _Border ("Hex outline", 2D) = "white" {}
        _Street ("Show hex outline", Float) = 1
        _Condition ("Structural condition", Range(0, 1)) = 1
        _Selected ("Selected deck", Float) = 0
        [PerRendererData] _DeckReach ("Deck movement highlight", Float) = 0
        _SelectionColor ("Selection color", Color) = (0.83, 0.64, 0.31, 1)
        _ZWrite ("Depth write", Float) = 0
        _Offset ("Depth bias", Float) = -3
        [PerRendererData] _CatalogRoad ("Use catalog road", Float) = 0
        [PerRendererData] _CatalogColor ("Catalog material color", Color) = (1,1,1,1)
        [PerRendererData] _CatalogHexOrigin ("Catalog hex center", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+3" }
        Pass
        {
            ZWrite [_ZWrite]
            Offset [_Offset], [_Offset]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_local_fragment _ TERRAIN_PARALLAX
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "ParallaxSampling.hlsl"
            TEXTURE2D(_Brush);
            SAMPLER(sampler_Brush);
            TEXTURE2D(_Border);
            SAMPLER(sampler_Border);
            CBUFFER_START(UnityPerMaterial)
                float _Tiling, _NormalStrength, _ParallaxDepth;
                half _Street;
                half _Condition;
                half _Selected;
                half _DeckReach;
                half4 _SelectionColor;
                half _CatalogRoad;
                half4 _CatalogColor;
                float4 _CatalogHexOrigin;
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
                #if defined(TERRAIN_PARALLAX)
                    const half3 up = half3(0, 1, 0);
                    half3 relief;
                    half3 paving = SampleTerrain(input.positionWS, up, float3(1, 0, 0), float3(0, 0, 1),
                        input.positionWS.xz * _Tiling, _ParallaxDepth, _NormalStrength, relief);
                    half paint = .88h + paving.g * .48h + dot(relief - up, half3(.35h, .75h, .4h)) * .35h;
                #else
                    half paint = SAMPLE_TEXTURE2D(_Brush, sampler_Brush, input.positionWS.xz * 0.43).r;
                #endif
                float2 catalogUV = (input.positionWS.xz - _CatalogHexOrigin.xz) * 0.48 + 0.5;
                half border = SAMPLE_TEXTURE2D(_Border, sampler_Border, lerp(input.uv, catalogUV, _CatalogRoad)).r;
                half face = lerp(0.62h, 1.0h, saturate(input.normalWS.y));
                half tone = lerp(0.77h, 1.0h, _Condition);
                half3 color = lerp(lerp(input.color, _CatalogColor.rgb, _CatalogRoad), _SelectionColor.rgb, 0.6h * _Selected);
                color *= paint * face * tone * lerp(1.0h, lerp(0.68h, 1.0h, border), _Street);
                if (_DeckReach > .5h && input.normalWS.y > .2h)
                {
                    float2 p = abs(input.positionWS.xz - TransformObjectToWorld(float3(0, 0, 0)).xz);
                    float radius = max(p.y, .8660254 * p.x + .5 * p.y);
                    bool outline = radius > .78;
                    bool crosshair = max(p.x, p.y) < .15 && min(p.x, p.y) < .035;
                    half3 amber = half3(.8314h, .6392h, .3098h);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    amber = SRGBToLinear(amber);
                    #endif
                    color = lerp(color, amber, outline || (_DeckReach < 1.5h && crosshair) ? .92h :
                        (_DeckReach < 1.5h ? .15h : 0));
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
