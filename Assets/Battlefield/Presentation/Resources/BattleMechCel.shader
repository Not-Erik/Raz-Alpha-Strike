Shader "AlphaStrike/BattleMech Cel"
{
    Properties
    {
        [MainColor] _BaseColor ("Base color", Color) = (0.49, 0.56, 0.57, 1)
        [MainTexture] _BaseMap ("Base texture (sRGB)", 2D) = "white" {}
        [NoScaleOffset] _PaintMap ("Paint (sRGB RGB, coverage alpha)", 2D) = "black" {}
        _PaintStrength ("Paint strength", Range(0, 1)) = 0
        [NoScaleOffset] _AOMap ("Baked AO (linear)", 2D) = "white" {}
        _AOStrength ("AO strength", Range(0, 1)) = 0.30
        [NoScaleOffset] _RegionIdMap ("Region IDs (linear point)", 2D) = "black" {}
        [HideInInspector] _RegionPalette ("Region colors (sRGB)", 2D) = "black" {}
        [HideInInspector] _RegionPattern0 ("Primary pattern", 2D) = "white" {}
        [HideInInspector] _RegionPattern1 ("Secondary pattern", 2D) = "white" {}
        [HideInInspector] _RegionPattern2 ("Tertiary pattern", 2D) = "white" {}
        [HideInInspector] _PatternEnabled ("Armor pattern slots", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RegionsEnabled ("Region layers enabled", Float) = 0
        [HideInInspector] _RegionView ("Region visualization", Float) = 0
        _ShadowThreshold ("Shadow threshold", Range(0, 1)) = 0.26
        _LightThreshold ("Light threshold", Range(0, 1)) = 0.68
        [HDR] _EmissionColor ("Heat emission", Color) = (0, 0, 0, 1)
        [Toggle] _OutlineEnabled ("Outline enabled", Float) = 0
        _OutlineWidth ("Outline width (pixels)", Range(0, 3)) = 1
        _OutlineColor ("Outline color", Color) = (0.12, 0.14, 0.15, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _RegionPalette_TexelSize;
            float4x4 _PatternSpace;
            float4 _PatternEnabled;
            float4 _PatternTransform0;
            float4 _PatternTransform1;
            float4 _PatternTransform2;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _OutlineColor;
            half _PaintStrength;
            half _AOStrength;
            half _RegionsEnabled;
            half _RegionView;
            half _ShadowThreshold;
            half _LightThreshold;
            float _OutlineWidth;
            float _OutlineEnabled;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            float3 outlineNormalOS : TEXCOORD2;
        };
        ENDHLSL

        Pass
        {
            Name "CelForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CelVertex
            #pragma fragment CelFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_PaintMap); SAMPLER(sampler_PaintMap);
            TEXTURE2D(_AOMap); SAMPLER(sampler_AOMap);
            TEXTURE2D(_RegionIdMap); SAMPLER(sampler_RegionIdMap);
            TEXTURE2D(_RegionPalette); SAMPLER(sampler_RegionPalette);
            TEXTURE2D(_RegionPattern0);
            TEXTURE2D(_RegionPattern1);
            TEXTURE2D(_RegionPattern2);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 patternPosition : TEXCOORD5;
                float3 patternNormal : TEXCOORD6;
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    half3 vertexLight : TEXCOORD3;
                #endif
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord : TEXCOORD4;
                #endif
            };

            Varyings CelVertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.patternPosition = mul(_PatternSpace, float4(input.positionOS, 1)).xyz;
                output.patternNormal = mul((float3x3)_PatternSpace, input.normalOS);
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    output.vertexLight = VertexLighting(output.positionWS, output.normalWS);
                #endif
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    output.shadowCoord = GetShadowCoord(position);
                #endif
                return output;
            }

            float2 PatternVector(float2 position, float4 mapping)
            {
                return float2(mapping.x * position.x - mapping.y * position.y,
                              mapping.y * position.x + mapping.x * position.y);
            }

            half4 PatternSample(TEXTURE2D_PARAM(map, samplerMap), float2 position, float2 dx, float2 dy, float4 mapping)
            {
                return SAMPLE_TEXTURE2D_GRAD(map, samplerMap, PatternVector(position, mapping) + mapping.zw + 0.5,
                    PatternVector(dx, mapping), PatternVector(dy, mapping));
            }

            half4 Triplanar(TEXTURE2D_PARAM(map, samplerMap), float3 position, float3 dx, float3 dy, float3 weights, float4 mapping)
            {
                return PatternSample(TEXTURE2D_ARGS(map, samplerMap), position.zy, dx.zy, dy.zy, mapping) * weights.x
                    + PatternSample(TEXTURE2D_ARGS(map, samplerMap), position.xz, dx.xz, dy.xz, mapping) * weights.y
                    + PatternSample(TEXTURE2D_ARGS(map, samplerMap), position.xy, dx.xy, dy.xy, mapping) * weights.z;
            }

            half3 PatternColor(Varyings input, float id, half4 region, half3 solid)
            {
                // Select the mip from model-space gradients before branching on the region ID.
                float3 position = input.patternPosition;
                // A modest bias holds locally sharpened edges while retaining trilinear minification.
                float3 dx = ddx(position) * 0.8;
                float3 dy = ddy(position) * 0.8;
                float3 weight = abs(normalize(input.patternNormal));
                weight *= weight;
                weight *= weight;
                weight = weight * weight * weight;
                weight /= max(dot(weight, float3(1, 1, 1)), 1e-6);
                half4 sampled = half4(0, 0, 0, 0);
                if (id == 1 && _PatternEnabled.x > 0.5)
                    sampled = Triplanar(TEXTURE2D_ARGS(_RegionPattern0, sampler_LinearRepeat), position, dx, dy, weight, _PatternTransform0);
                else if (id == 2 && _PatternEnabled.y > 0.5)
                    sampled = Triplanar(TEXTURE2D_ARGS(_RegionPattern1, sampler_LinearRepeat), position, dx, dy, weight, _PatternTransform1);
                else if (id == 7 && _PatternEnabled.z > 0.5)
                    sampled = Triplanar(TEXTURE2D_ARGS(_RegionPattern2, sampler_LinearRepeat), position, dx, dy, weight, _PatternTransform2);
                half luminance = dot(sampled.rgb, half3(0.2126, 0.7152, 0.0722));
                half3 tinted = saturate(region.rgb * lerp(0.32h, 1.22h, luminance));
                return lerp(solid, lerp(sampled.rgb, tinted, region.a), sampled.a);
            }

            half3 DiffuseLight(half3 normalWS, Light light)
            {
                return light.color * (saturate(dot(normalWS, light.direction)) *
                    light.distanceAttenuation * light.shadowAttenuation);
            }

            half4 CelFragment(Varyings input) : SV_Target
            {
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    float4 shadowCoord = 0;
                #endif

                Light mainLight = GetMainLight(shadowCoord);
                half lightLevel = saturate(dot(normalWS, mainLight.direction)) * mainLight.shadowAttenuation;
                half low = min(_ShadowThreshold, _LightThreshold);
                half high = max(_ShadowThreshold, _LightThreshold);
                half band = 0.20h + 0.24h * step(low, lightLevel) + 0.34h * step(high, lightLevel);
                half3 lighting = max(half3(0.075h, 0.075h, 0.075h), band * mainLight.color);

                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    inputData.positionWS = input.positionWS;
                    #if USE_CLUSTER_LIGHT_LOOP
                        UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                            lighting += DiffuseLight(normalWS, GetAdditionalLight(lightIndex, input.positionWS, 1));
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(GetAdditionalLightsCount())
                        lighting += DiffuseLight(normalWS, GetAdditionalLight(lightIndex, input.positionWS, 1));
                    LIGHT_LOOP_END
                #elif defined(_ADDITIONAL_LIGHTS_VERTEX)
                    lighting += input.vertexLight;
                #endif

                half3 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(input.uv, _BaseMap)).rgb * _BaseColor.rgb;
                half4 paint = SAMPLE_TEXTURE2D(_PaintMap, sampler_PaintMap, input.uv);
                half3 albedo = lerp(baseColor, paint.rgb, saturate(paint.a * _PaintStrength));
                if (_RegionsEnabled > 0.5h)
                {
                    float id = min(_RegionPalette_TexelSize.z - 1.0,
                        round(SAMPLE_TEXTURE2D_LOD(_RegionIdMap, sampler_RegionIdMap, input.uv, 0).r * 255.0));
                    float column = (id + 0.5) * _RegionPalette_TexelSize.x;
                    bool highlightUnassigned = _RegionView >= 2.0h;
                    bool showLegend = _RegionView == 1.0h || _RegionView == 3.0h;
                    if (showLegend || (highlightUnassigned && id == 0))
                    {
                        albedo = SAMPLE_TEXTURE2D_LOD(_RegionPalette, sampler_RegionPalette, float2(column, 0.75), 0).rgb;
                        if (highlightUnassigned && id != 0)
                            albedo *= 0.65h;
                    }
                    else
                    {
                        half4 region = SAMPLE_TEXTURE2D_LOD(_RegionPalette, sampler_RegionPalette, float2(column, 0.25), 0);
                        baseColor = lerp(baseColor, region.rgb, region.a);
                        if (any(_PatternEnabled.xyz > 0.5))
                            baseColor = PatternColor(input, id, region, baseColor);
                        albedo = lerp(baseColor, paint.rgb, saturate(paint.a * _PaintStrength));
                    }
                }
                half ao = lerp(1.0h, SAMPLE_TEXTURE2D(_AOMap, sampler_AOMap, input.uv).r, _AOStrength);
                half3 emission = _RegionView > 0.0h ? 0 : _EmissionColor.rgb;
                return half4(albedo * lighting * ao + emission, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment

            float4 OutlineVertex(Attributes input) : SV_POSITION
            {
                if (_OutlineEnabled < 0.5 || _OutlineWidth <= 0)
                    return float4(2, 2, 2, 1);

                float3 directionOS = dot(input.outlineNormalOS, input.outlineNormalOS) > 0.01
                    ? input.outlineNormalOS : input.normalOS;
                float3 directionWS = TransformObjectToWorldNormal(directionOS);
                float4 clip = TransformObjectToHClip(input.positionOS);
                float4 directionCS = mul(GetWorldToHClipMatrix(), float4(directionWS, 0));
                float2 targetSize = GetScaledScreenParams().xy;
                float2 pixelNormal = (directionCS.xy * clip.w - clip.xy * directionCS.w) * targetSize;
                pixelNormal *= rsqrt(max(dot(pixelNormal, pixelNormal), 1e-12));
                clip.xy += pixelNormal * (2 * _OutlineWidth * clip.w / targetSize);
                return clip;
            }

            half4 OutlineFragment() : SV_Target { return half4(_OutlineColor.rgb, 1); }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            float4 ShadowVertex(Attributes input) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 directionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 directionWS = _LightDirection;
                #endif
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, directionWS)));
            }

            half4 ShadowFragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            float4 DepthVertex(Attributes input) : SV_POSITION { return TransformObjectToHClip(input.positionOS); }
            half DepthFragment(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };

            DepthNormalsVaryings DepthNormalsVertex(Attributes input)
            {
                DepthNormalsVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DepthNormalsFragment(DepthNormalsVaryings input) : SV_Target
            {
                return half4(PackNormalWSToTexture(normalize(input.normalWS)), 0);
            }
            ENDHLSL
        }
    }
}
