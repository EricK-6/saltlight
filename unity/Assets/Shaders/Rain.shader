// Thousands of rain streaks that catch fire inside the beam.
Shader "Saltlight/Rain"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One, Zero One
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Salt.hlsl"

            float3 _Origin, _Box, _Velocity, _Offset, _BeamColor;
            float4x4 _BeamInverse[2];
            float4 _BeamPower;

            struct Varyings { float4 pos : SV_POSITION; float2 fade : TEXCOORD0; }; // alpha, lit

            // vertex.xyz: the drop's place in the unit box; vertex.w: 0 at the head, 1 at the tail
            Varyings Vert(float4 vertex : POSITION, float tail : TEXCOORD0)
            {
                float3 cell = vertex.xyz + _Offset / _Box;
                float3 head = _Origin + frac(cell) * _Box;
                float lit = 0.0;
                for (int i = 0; i < 2; i++)
                {
                    float3 b = mul(_BeamInverse[i], float4(head, 1.0)).xyz;
                    float inside = step(0.02, b.z) * step(b.z, 1.0) * (1.0 - smoothstep(0.7 * b.z, max(b.z, 0.001), length(b.xy)));
                    lit += inside * _BeamPower[i] * (1.0 - b.z * 0.55);
                }
                float3 view = TransformWorldToView(FromSea(head - _Velocity * 0.03 * tail));
                float d = -view.z;
                Varyings o;
                o.fade = float2((1.0 - tail) * smoothstep(4.0, 12.0, d) * (1.0 - smoothstep(70.0, 130.0, d)), lit);
                o.pos = TransformWViewToHClip(view);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 col = float3(0.05, 0.06, 0.08) * (1.0 + _SaltFlash * 6.0 + _SaltDawn * 5.0) + _BeamColor * i.fade.y * 1.6;
                return half4(col, saturate(i.fade.x * (0.35 + i.fade.y)));
            }
            ENDHLSL
        }
    }
}
