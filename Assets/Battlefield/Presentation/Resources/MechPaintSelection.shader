Shader "AlphaStrike/Mech Paint Selection"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float3 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position); }
            half4 Frag() : SV_Target { return half4(1, .64, .14, .43); }
            ENDHLSL
        }
    }
}
