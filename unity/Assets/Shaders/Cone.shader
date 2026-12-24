// The beam's volume: a unit cone sheared onto the lit pool, thick with drifting spray.
Shader "Saltlight/Cone"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+3" }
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

            float4x4 _Cone; // unit cone -> sea
            float4x4 _ConeInverse;
            float3 _Tint;
            float _Power;

            struct Varyings { float4 pos : SV_POSITION; float3 obj : TEXCOORD0; float3 normal : TEXCOORD1; float3 view : TEXCOORD2; };

            Varyings Vert(float4 vertex : POSITION, float3 normal : NORMAL)
            {
                float3 sea = mul(_Cone, float4(vertex.xyz, 1.0)).xyz;
                Varyings o;
                o.obj = vertex.xyz;
                o.normal = mul(normal, (float3x3)_ConeInverse); // inverse transpose: the cone is sheared
                o.view = ToSea(_WorldSpaceCameraPos) - sea;
                o.pos = TransformWorldToHClip(FromSea(sea));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float z = i.obj.z;
                // only the wall facing the camera counts, or the beam would be twice as bright
                float facing = max(dot(normalize(i.normal), normalize(i.view)), 0.0);
                float along = smoothstep(0.0, 0.05, z) * lerp(1.0, 0.4, z);
                float dust = 0.6 + 0.8 * Noise3(float3(i.obj.xy / max(z, 0.05) * 3.0, z * 9.0 - _SaltTime * 1.3));
                return half4(_Tint, saturate(SafePow(facing, 1.6) * along * dust * _Power));
            }
            ENDHLSL
        }
    }
}
