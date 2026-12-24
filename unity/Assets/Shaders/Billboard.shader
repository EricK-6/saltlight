// Camera-facing quads: particles, the Gloam's eyes and soft glows, told apart by _Shape.
Shader "Saltlight/Billboard"
{
    Properties
    {
        [Enum(Particle,0,Eye,1,Glow,2)] _Shape ("Shape", Float) = 0
        [Enum(Additive,1,Normal,10)] _DstBlend ("Blend", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+4" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha [_DstBlend], Zero One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Salt.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Shape;
            float _DstBlend;
            CBUFFER_END

            struct Attributes { float3 centre : POSITION; float4 color : TEXCOORD0; float4 corner : TEXCOORD1; }; // corner: -0.5..0.5, size
            struct Varyings { float4 pos : SV_POSITION; float4 color : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                float3 view = TransformWorldToView(v.centre);
                float fog = FogClear(view.z);
                Varyings o;
                o.color = v.color;
                if (_Shape < 0.5) o.color.a *= fog;
                else if (_Shape < 1.5) o.color.rgb *= SafePow(fog, 0.6);
                else o.color.rgb = lerp(_SaltFogColor, v.color.rgb, fog);
                view.xy += v.corner.xy * v.corner.zw;
                o.uv = v.corner.xy;
                o.pos = TransformWViewToHClip(view);
                return o;
            }

            // the original's radial gradient: 1 at the centre, 0.55 at 18%, 0.12 at 45%, 0 at the rim
            float Glow(float r)
            {
                return r < 0.18 ? lerp(1.0, 0.55, r / 0.18) : r < 0.45 ? lerp(0.55, 0.12, (r - 0.18) / 0.27) : lerp(0.12, 0.0, saturate((r - 0.45) / 0.55));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float d = length(i.uv);
                if (_Shape < 0.5) return half4(i.color.rgb, saturate((1.0 - smoothstep(0.0, 0.5, d)) * i.color.a));
                if (_Shape > 1.5) return half4(i.color.rgb, saturate(Glow(d * 2.0) * i.color.a));
                float halo = 1.0 - smoothstep(0.05, 0.5, d);
                float core = 1.0 - smoothstep(0.0, 0.16, d);
                return half4(i.color.rgb * (halo * 0.5 + core * 2.2), halo);
            }
            ENDHLSL
        }
    }
}
