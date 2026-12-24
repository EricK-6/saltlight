// The Gloam: void-black bodies with a cold rim, ember cracks when lit, and a noise dissolve.
Shader "Saltlight/Shade"
{
    Properties
    {
        _Rim ("Rim (linear)", Vector) = (0.2, 0.8, 1, 0)
        _Wobble ("Wobble", Float) = 1
        _Tail ("Tail sway", Float) = 0
        _Flap ("Wing flap", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "AlphaTest" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Salt.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Rim;
            float _Wobble, _Tail, _Flap;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _State) // burn, lit, seed, fade
            UNITY_INSTANCING_BUFFER_END(Props)

            static const float3 Ember = float3(1.4, 0.2728, 0.0381); // #ff7a2e * 1.4, linear

            struct Attributes { float3 pos : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 view : TEXCOORD1;
                float3 obj : TEXCOORD2;
                nointerpolation float4 state : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float4 state = UNITY_ACCESS_INSTANCED_PROP(Props, _State);
                float3 p = ToSea(v.pos);
                float t = _SaltTime + state.z * 17.0;
                Varyings o;
                o.obj = p;
                p += ToSea(v.normal) * (sin(p.y * 4.0 + t * 3.1) * 0.07 + sin(p.x * 5.0 - t * 2.3) * 0.05) * _Wobble;
                p.x += sin(t * 4.0 + p.z * 2.2) * max(p.z, 0.0) * 0.28 * _Tail;
                p.y += sin(t * 15.0) * abs(p.x) * 0.45 * _Flap;
                float3 world = TransformObjectToWorld(FromSea(p));
                o.normal = mul((float3x3)GetObjectToWorldMatrix(), v.normal);
                o.view = _WorldSpaceCameraPos - world;
                o.state = state;
                o.pos = TransformWorldToHClip(world);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float burnt = i.state.x, lit = i.state.y, seed = i.state.z, fade = i.state.w;
                float n = Noise3(i.obj * 3.2 + float3(0.0, _SaltTime * 0.9, seed * 10.0));
                float edge = fade * 1.08;
                clip(edge - n);
                float dist = length(i.view);
                float fr = SafePow(1.0 - abs(dot(normalize(i.normal), i.view / dist)), 2.2);
                float3 col = float3(0.004, 0.004, 0.007);
                col += _Rim.rgb * fr * (0.75 + 0.35 * sin(_SaltTime * 2.0 + seed * 6.0));
                float cracks = smoothstep(0.55, 0.8, Noise3(i.obj * 5.0 + float3(0.0, -_SaltTime * 1.6, seed * 3.0)));
                col = lerp(col, Ember * (fr * 1.6 + cracks * (0.6 + 2.5 * burnt)), lit);
                col += Ember * smoothstep(edge - 0.12, edge, n) * 3.0 * step(fade, 0.999);
                col += _SaltFlash * float3(0.04, 0.045, 0.06);
                return half4(ApplyFog(col, dist), 1.0);
            }
            ENDHLSL
        }
    }
}
