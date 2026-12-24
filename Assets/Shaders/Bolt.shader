// A lightning bolt: flat additive ribbon, beyond the reach of the fog.
Shader "Saltlight/Bolt"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One, Zero One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Salt.hlsl"
            float _BoltAlpha;
            float4 Vert(float4 vertex : POSITION) : SV_POSITION { return TransformWorldToHClip(vertex.xyz); }
            half4 Frag() : SV_Target { return half4(4.0, 4.4, 6.0, _BoltAlpha); }
            ENDHLSL
        }
    }
}
